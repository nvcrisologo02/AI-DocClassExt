using System.Net.Http.Headers;
using System.Text.Json;
using DocumentIA.Core.Configuration;
using DocumentIA.Core.Models;
using DocumentIA.Functions.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace DocumentIA.Functions.Services;

public class AzureDocumentIntelligenceLayoutMarkdownProvider : ILayoutMarkdownProvider
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly LayoutModelRegistryLoader _modelRegistryLoader;
    private readonly DocumentIntelligenceSourceResolver _sourceResolver;
    private readonly DocumentIntelligenceSettings _settings;
    private readonly ILogger<AzureDocumentIntelligenceLayoutMarkdownProvider> _logger;

    public AzureDocumentIntelligenceLayoutMarkdownProvider(
        IHttpClientFactory httpClientFactory,
        LayoutModelRegistryLoader modelRegistryLoader,
        DocumentIntelligenceSourceResolver sourceResolver,
        IOptions<DocumentIntelligenceSettings> settings,
        ILogger<AzureDocumentIntelligenceLayoutMarkdownProvider> logger)
    {
        _httpClientFactory = httpClientFactory;
        _modelRegistryLoader = modelRegistryLoader;
        _sourceResolver = sourceResolver;
        _settings = settings.Value;
        _logger = logger;
    }

    public virtual async Task<ExtraerMarkdownLayoutResultado> ExtraerMarkdownAsync(
        ExtraerMarkdownLayoutInput input,
        CancellationToken cancellationToken = default)
    {
        var model = _modelRegistryLoader.GetDefaultModel();

        if (string.IsNullOrWhiteSpace(model.Endpoint))
        {
            throw new InvalidOperationException("El modelo de layout no tiene Endpoint configurado en base de datos.");
        }

        if (!string.Equals(model.AuthMode, "DefaultAzureCredential", StringComparison.OrdinalIgnoreCase)
            && string.IsNullOrWhiteSpace(model.ApiKey))
        {
            throw new InvalidOperationException("El modelo de layout no tiene ApiKey configurado en base de datos (AuthMode=ApiKey).");
        }

        var apiVersion = string.IsNullOrWhiteSpace(model.ApiVersion) ? "2024-11-30" : model.ApiVersion;

        // Unica fuente de verdad de si el recorte de paginas aplica de verdad: se usa tanto
        // para construir la URL (pages=1-N) como para RangoAplicado en el resultado, para que
        // ambos no puedan divergir nunca (AB#100249, AB#100250).
        var rangoAplicado = CalcularRangoAplicado(input.NombreDocumento, input.PaginasSolicitadas);
        var analyzeUrl = BuildAnalyzeUrl(model.Endpoint, apiVersion, input.NombreDocumento, input.PaginasSolicitadas);

        // AB#100950: DI puede devolver el analisis en failed por un fallo suyo (InternalServerError)
        // con un documento valido. Se relanza el analisis completo; los errores del documento no.
        var intentosMax = 1 + Math.Max(0, _settings.LayoutReintentosFailed);
        for (var intento = 1; ; intento++)
        {
            JsonDocument finalResult;
            try
            {
                finalResult = await AnalizarUnaVezAsync(input, model, analyzeUrl, cancellationToken);
            }
            catch (LayoutAnalisisFallidoException ex) when (ex.EsErrorDeServicio && intento < intentosMax)
            {
                _logger.LogWarning(
                    "DI layout terminó en '{Codigo}', reintento {Intento}/{Max} para tipología {Tipologia}",
                    ex.CodigoServicio,
                    intento,
                    intentosMax - 1,
                    input.Tipologia);
                await Task.Delay(Math.Max(0, _settings.LayoutEsperaReintentoMs), cancellationToken);
                continue;
            }

            return ConstruirResultado(finalResult, input, rangoAplicado);
        }
    }

    /// <summary>
    /// Un intento de analisis: inicio y sondeo hasta succeeded. Lanza LayoutAnalisisFallidoException
    /// si DI termina en failed o canceled, con el error.code de la respuesta (AB#100950).
    /// </summary>
    private async Task<JsonDocument> AnalizarUnaVezAsync(
        ExtraerMarkdownLayoutInput input,
        LayoutModelConfig model,
        string analyzeUrl,
        CancellationToken cancellationToken)
    {
        var source = await _sourceResolver.ResolveAsync(
            input.BlobPath,
            base64Override: null,
            base64Entrada: input.DocumentoBase64,
            cancellationToken);

        using var client = _httpClientFactory.CreateClient();

        async Task<HttpResponseMessage> EnviarAsync(HttpContent contenido)
        {
            var peticion = new HttpRequestMessage(HttpMethod.Post, analyzeUrl)
            {
                Content = contenido
            };

            peticion.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            await DocumentIntelligenceAuthHelper.ApplyAuthAsync(peticion, model.AuthMode, model.ApiKey, cancellationToken);

            using (peticion)
            {
                return await client.SendAsync(peticion, cancellationToken);
            }
        }

        var startResponse = await EnviarAsync(source.CrearContenido());

        if (!startResponse.IsSuccessStatusCode)
        {
            var body = await startResponse.Content.ReadAsStringAsync(cancellationToken);

            // Red de seguridad: si el storage dejó de ser alcanzable para DI y el flag de
            // transporte inline no está activo, se reintenta empujando el documento.
            if (source.UsingUrlSource
                && !string.IsNullOrWhiteSpace(input.BlobPath)
                && (int)startResponse.StatusCode == 400
                && body.Contains("InvalidContent", StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogWarning(
                    "DI layout respondió InvalidContent con urlSource para BlobPath={BlobPath}. Reintentando con base64Source.",
                    input.BlobPath);

                var inline = await _sourceResolver.BuildInlineSourceAsync(input.BlobPath!, cancellationToken);
                startResponse.Dispose();
                startResponse = await EnviarAsync(inline.CrearContenido());

                if (!startResponse.IsSuccessStatusCode)
                {
                    body = await startResponse.Content.ReadAsStringAsync(cancellationToken);
                    var codigoReintento = (int)startResponse.StatusCode;
                    startResponse.Dispose();
                    throw new LayoutRequestException(codigoReintento, $"Error iniciando DI layout. Status={codigoReintento}. Body={body}");
                }
            }
            else
            {
                var codigo = (int)startResponse.StatusCode;
                startResponse.Dispose();
                throw new LayoutRequestException(codigo, $"Error iniciando DI layout. Status={codigo}. Body={body}");
            }
        }

        var operationLocation = startResponse.Headers.TryGetValues("operation-location", out var values)
            ? values.FirstOrDefault()
            : null;

        startResponse.Dispose();

        if (string.IsNullOrWhiteSpace(operationLocation))
        {
            throw new InvalidOperationException("La respuesta de DI layout no devolvió operation-location");
        }

        var deadline = DateTimeOffset.UtcNow.AddSeconds(Math.Max(10, model.TimeoutSeconds));
        JsonDocument? finalResult = null;

        while (DateTimeOffset.UtcNow < deadline)
        {
            await Task.Delay(Math.Max(250, model.PollIntervalMs), cancellationToken);

            using var pollRequest = new HttpRequestMessage(HttpMethod.Get, operationLocation);
            await DocumentIntelligenceAuthHelper.ApplyAuthAsync(pollRequest, model.AuthMode, model.ApiKey, cancellationToken);
            pollRequest.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            using var pollResponse = await client.SendAsync(pollRequest, cancellationToken);
            var pollBody = await pollResponse.Content.ReadAsStringAsync(cancellationToken);

            if (!pollResponse.IsSuccessStatusCode)
            {
                // El codigo viaja tipado: el resolutor decide con el si el fallo es transitorio (AB#100880).
                throw new LayoutRequestException((int)pollResponse.StatusCode, $"Error consultando DI layout. Status={(int)pollResponse.StatusCode}. Body={pollBody}");
            }

            var pollJson = JsonDocument.Parse(pollBody);
            var status = pollJson.RootElement.TryGetProperty("status", out var statusEl)
                ? statusEl.GetString() ?? string.Empty
                : string.Empty;

            if (status.Equals("succeeded", StringComparison.OrdinalIgnoreCase))
            {
                finalResult = JsonDocument.Parse(pollBody);
                break;
            }

            if (status.Equals("failed", StringComparison.OrdinalIgnoreCase) || status.Equals("canceled", StringComparison.OrdinalIgnoreCase))
            {
                var codigo = pollJson.RootElement.TryGetProperty("error", out var errorEl)
                    && errorEl.ValueKind == JsonValueKind.Object
                    && errorEl.TryGetProperty("code", out var codeEl)
                    && codeEl.ValueKind == JsonValueKind.String
                    && !string.IsNullOrWhiteSpace(codeEl.GetString())
                        ? codeEl.GetString()!
                        : status;

                throw new LayoutAnalisisFallidoException(codigo, $"DI layout terminó en estado '{status}'. Respuesta={pollBody}");
            }
        }

        if (finalResult is null)
        {
            throw new TimeoutException("Timeout esperando resultado de DI layout");
        }

        return finalResult;
    }

    private ExtraerMarkdownLayoutResultado ConstruirResultado(
        JsonDocument finalResult,
        ExtraerMarkdownLayoutInput input,
        bool rangoAplicado)
    {
        using (finalResult)
        {
            var analyzeResult = finalResult.RootElement.TryGetProperty("analyzeResult", out var analyzeResultEl)
                ? analyzeResultEl
                : finalResult.RootElement;

            string? markdown = null;
            if (analyzeResult.TryGetProperty("content", out var contentEl)
                && contentEl.ValueKind == JsonValueKind.String)
            {
                var content = contentEl.GetString();
                if (!string.IsNullOrWhiteSpace(content))
                {
                    markdown = content;
                }
            }

            var paginas = 0;
            if (analyzeResult.TryGetProperty("pages", out var pagesEl)
                && pagesEl.ValueKind == JsonValueKind.Array)
            {
                paginas = pagesEl.GetArrayLength();
            }

            _logger.LogInformation(
                "DI layout markdown completado para tipología {Tipologia}. Longitud={Length}, Páginas={Paginas}, Solicitadas={Solicitadas}",
                input.Tipologia,
                markdown?.Length ?? 0,
                paginas,
                input.PaginasSolicitadas?.ToString() ?? "todas");

            return new ExtraerMarkdownLayoutResultado
            {
                Modelo = "prebuilt-layout",
                Markdown = markdown,
                Paginas = paginas,
                RangoAplicado = rangoAplicado,
                // El layout se invoca desde cuatro puntos del orquestador y cada
                // llamada factura sus paginas por separado (AB#100229).
                Consumos =
                {
                    new ConsumoIA
                    {
                        Actividad = ActividadesIA.Layout,
                        Operacion = "layout.prebuilt-layout",
                        Proveedor = ProveedoresIA.DocumentIntelligence,
                        Modelo = "prebuilt-layout",
                        Paginas = paginas > 0 ? paginas : null
                    }
                }
            };
        }
    }

    /// <summary>
    /// URL de analyze. Con PaginasSolicitadas pide a DI solo las N primeras paginas del documento
    /// completo (pages=1-N), en lugar de depender de un base64 ya recortado en local. Solo para
    /// PDF y TIFF: es lo que documenta Document Intelligence; en Office las paginas son unidades
    /// sinteticas (3.000 caracteres, hoja, diapositiva) y se analiza el documento entero (AB#100249).
    /// </summary>
    internal static string BuildAnalyzeUrl(string endpoint, string apiVersion, string? nombreDocumento, int? paginasSolicitadas)
    {
        var url =
            $"{endpoint.TrimEnd('/')}/documentintelligence/documentModels/prebuilt-layout:analyze?outputContentFormat=markdown&api-version={Uri.EscapeDataString(apiVersion)}";

        if (CalcularRangoAplicado(nombreDocumento, paginasSolicitadas))
        {
            url += $"&pages=1-{paginasSolicitadas!.Value}";
        }

        return url;
    }

    internal static bool AdmiteRangoDePaginas(string? nombreDocumento)
    {
        var extension = Path.GetExtension(nombreDocumento ?? string.Empty);
        return extension.Equals(".pdf", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".tif", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".tiff", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Unica fuente de verdad de si el recorte de paginas aplica de verdad: hay paginas
    /// pedidas y el formato lo admite. La usan tanto BuildAnalyzeUrl (para pages=1-N) como
    /// ExtraerMarkdownAsync (para RangoAplicado en el resultado), de forma que no puedan
    /// divergir nunca (AB#100249, AB#100250).
    /// </summary>
    internal static bool CalcularRangoAplicado(string? nombreDocumento, int? paginasSolicitadas)
        => paginasSolicitadas is > 0 && AdmiteRangoDePaginas(nombreDocumento);
}
