using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;
using DocumentIA.Core.Models;
using DocumentIA.Data.Repositories;
using DocumentIA.Data.Entities;
using DocumentIA.Data.Context;
using System;
using System.Text.Json;
using System.Threading.Tasks;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.ApplicationInsights;
using Microsoft.ApplicationInsights.DataContracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using DocumentIA.Core.Configuration;
using DocumentIA.Core.Services;
using DocumentIA.Functions.Services.Abstractions;

namespace DocumentIA.Functions.Activities
{
    public class PersistirActivity
    {
        private readonly ILogger<PersistirActivity> _logger;
        private readonly IDocumentoRepository _documentoRepo;
        private readonly IDocumentoEjecucionRepository _ejecucionRepo;
        private readonly IAuditoriaRepository _auditoriaRepo;
        private readonly DocumentIADbContext _context;
        private readonly ITelemetryService _telemetryService;
        private readonly IConfiguration _configuration;

        public PersistirActivity(
            ILogger<PersistirActivity> logger,
            IDocumentoRepository documentoRepo,
            IDocumentoEjecucionRepository ejecucionRepo,
            IAuditoriaRepository auditoriaRepo,
            DocumentIADbContext context,
            ITelemetryService telemetryService,
            IConfiguration configuration)
        {
            _logger = logger;
            _documentoRepo = documentoRepo;
            _ejecucionRepo = ejecucionRepo;
            _auditoriaRepo = auditoriaRepo;
            _context = context;
            _telemetryService = telemetryService;
            _configuration = configuration;
        }

        [Function(nameof(PersistirActivity))]
        public async Task Run([ActivityTrigger] PersistirInput input)
        {
            var salida = input.Salida;
            var submittedBy = input.SubmittedBy;

            var nombreArchivoPersistible = ResolveNombreArchivoPersistible(salida.Identificacion.Documento, salida.Identificacion.Guid);

            _logger.LogInformation("Persistiendo resultado para documento {Documento}",
                nombreArchivoPersistible);

            try
            {
                // AB#100258: una peticion servida con el contrato de otra ejecucion se
                // registra por su propia via: no reprocesa nada, asi que no puede tocar el
                // documento ni reescribir resultados, contrato o coste.
                if (input.Reutilizacion is { } reutilizacion)
                {
                    await PersistirReutilizacionAsync(salida, submittedBy, reutilizacion);
                    return;
                }

                var fechaExpiracionBlob = await ResolveFechaExpiracionBlobAsync(salida);

                // AB#101437: el documento y su resultado se persisten con reintento. Otra
                // ejecucion del mismo SHA256 puede dar de alta el documento o sustituir su
                // fila de ResultadosProcesamiento entre la lectura y la escritura de esta.
                async Task<DocumentoEntity> PersistirDocumentoYResultadoAsync()
                {
                    // 1. Obtener o crear documento base
                    var documento = await _documentoRepo.GetBySHA256Async(salida.Integridad.SHA256);

                    if (documento == null)
                    {
                        // AB#100254: el markdown del llamante (Instrucciones.Classification.Markdown)
                        // no se persiste nunca: es la regla 1 de la spec y gana solo para esa peticion.
                        // Si la fuente es "Caller" el alta nace sin markdown propio del documento.
                        var esMarkdownDelCaller = EsMarkdownDelCaller(salida);
                        var markdownParaPersistir = esMarkdownDelCaller ? null : salida.DetalleEjecucion.Postproceso?.Markdown;

                        documento = new DocumentoEntity
                        {
                            Guid = salida.Identificacion.Guid,
                            NombreArchivo = nombreArchivoPersistible,
                            SHA256 = salida.Integridad.SHA256,
                            MD5 = salida.Integridad.MD5,
                            CRC32 = salida.Integridad.CRC32,
                            TamanoBytes = salida.Integridad.TamanoBytes,
                            // Guardar la ruta del blob desde la primera persistencia para trazabilidad directa
                            RutaBlobStorage = salida.Integridad.RutaBlobStorage,
                            Tipologia = salida.Identificacion.Tipologia,
                            Estado = salida.Resultado.Estado,
                            ConfianzaGlobal = salida.Resultado.ConfianzaGlobal,
                            Paginas = salida.Identificacion.Paginas,
                            CorrelationId = salida.Identificacion.Guid,
                            // Solicitante del alta. En reprocesos no se toca: el documento conserva
                            // quien lo trajo por primera vez y cada reenvio queda en su ejecucion.
                            SubmittedBy = submittedBy,
                            // AB#100169: escritura dual mientras la vuelta atras deba ser posible.
                            // La columna binaria es la forma nueva; la Base64 se mantiene poblada
                            // para que revertir el codigo o la migracion no pierda ningun markdown.
                            NormalizacionMarkdownGzip = MarkdownCompression.Compress(markdownParaPersistir),
                            NormalizacionMarkdownCompressed = MarkdownCompression.CompressToBase64(markdownParaPersistir),
                            // AB#100254: cobertura del markdown de la ejecucion. NULL si no hay markdown
                            // (o si el unico markdown disponible es el del llamante, que no se persiste):
                            // asi la fila nace "sin markdown" y el resolutor la rellenara la proxima vez.
                            MarkdownPaginas = !string.IsNullOrWhiteSpace(markdownParaPersistir)
                                && salida.DetalleEjecucion.MarkdownPaginas > 0
                                ? (int?)salida.DetalleEjecucion.MarkdownPaginas
                                : null,
                            MarkdownCompleto = !string.IsNullOrWhiteSpace(markdownParaPersistir)
                                && salida.DetalleEjecucion.MarkdownCompleto,
                            // Registrar IdGDC e IdActivo si están disponibles
                            IdGDC = salida.Integridad.GestorDocumental,
                            IdActivo = salida.Integridad.IdActivo,
                            // === Campos TDN jerárquicos ===
                            Tdn1 = salida.Identificacion.Tdn1,
                            Tdn2 = salida.Identificacion.Tdn2,
                            Matricula = salida.Identificacion.Matricula,
                            EvidenceUri = salida.DetalleEjecucion.Clasificacion.EvidenceUri,
                            ClassifierVersion = salida.DetalleEjecucion.Clasificacion.ClassifierVersion,
                            PagesProcessed = salida.DetalleEjecucion.Clasificacion.PagesProcessed,
                            FechaCreacion = DateTime.UtcNow,
                            FechaProceso = salida.Identificacion.FechaProceso,
                            FechaExpiracionBlob = fechaExpiracionBlob
                        };

                        documento = await _documentoRepo.AddAsync(documento);
                        _logger.LogInformation("Nuevo documento creado ID={Id}", documento.Id);
                    }
                    else
                    {
                        if (string.IsNullOrWhiteSpace(documento.NombreArchivo))
                        {
                            documento.NombreArchivo = nombreArchivoPersistible;
                        }

                        documento.Estado = salida.Resultado.Estado;
                        documento.ConfianzaGlobal = salida.Resultado.ConfianzaGlobal;
                        documento.MD5 = salida.Integridad.MD5;
                        documento.TamanoBytes = salida.Integridad.TamanoBytes;
                        if (!string.IsNullOrWhiteSpace(salida.Integridad.RutaBlobStorage))
                        {
                            // Actualizar ruta solo cuando venga informada para no pisar con null/vacío
                            documento.RutaBlobStorage = salida.Integridad.RutaBlobStorage;
                        }
                        // Actualizar IdGDC/IdActivo si vienen informados
                        if (!string.IsNullOrWhiteSpace(salida.Integridad.GestorDocumental))
                        {
                            documento.IdGDC = salida.Integridad.GestorDocumental;
                        }

                        if (!string.IsNullOrWhiteSpace(salida.Integridad.IdActivo))
                        {
                            documento.IdActivo = salida.Integridad.IdActivo;
                        }

                        // === Actualizar campos TDN ===
                        if (!string.IsNullOrWhiteSpace(salida.Identificacion.Tdn1))
                            documento.Tdn1 = salida.Identificacion.Tdn1;
                        if (!string.IsNullOrWhiteSpace(salida.Identificacion.Tdn2))
                            documento.Tdn2 = salida.Identificacion.Tdn2;
                        if (!string.IsNullOrWhiteSpace(salida.Identificacion.Matricula))
                            documento.Matricula = salida.Identificacion.Matricula;
                        if (!string.IsNullOrWhiteSpace(salida.DetalleEjecucion.Clasificacion.EvidenceUri))
                            documento.EvidenceUri = salida.DetalleEjecucion.Clasificacion.EvidenceUri;
                        if (!string.IsNullOrWhiteSpace(salida.DetalleEjecucion.Clasificacion.ClassifierVersion))
                            documento.ClassifierVersion = salida.DetalleEjecucion.Clasificacion.ClassifierVersion;
                        if (salida.DetalleEjecucion.Clasificacion.PagesProcessed > 0)
                            documento.PagesProcessed = salida.DetalleEjecucion.Clasificacion.PagesProcessed;

                        // AB#100254: en la actualizacion no se asigna ninguna columna de markdown, y
                        // ademas DocumentoRepository.UpdateAsync las marca como no modificadas para que
                        // no viajen en el UPDATE: sin eso, Update() marca toda la entidad y el SaveChanges
                        // reescribia esas cuatro columnas con lo que se leyo al entrar en la actividad,
                        // revirtiendo la cobertura que otra ejecucion concurrente del mismo SHA256
                        // hubiera mejorado entretanto. Su unico escritor es MarkdownResolver, en el
                        // momento de obtener el markdown y con la regla de cobertura.
                        documento.FechaExpiracionBlob = fechaExpiracionBlob;
                        documento.FechaActualizacion = DateTime.UtcNow;
                        await _documentoRepo.UpdateAsync(documento);
                        _logger.LogInformation("Documento actualizado ID={Id}", documento.Id);
                    }

                    // 2. Crear registro en ResultadosProcesamiento (tabla principal de resultados)
                    var resultado = new ResultadoProcesamientoEntity
                    {
                        DocumentoId = documento.Id,

                        // Clasificación
                        ModeloClasificacion = salida.DetalleEjecucion.Clasificacion.Modelo,
                        ConfianzaClasificacion = salida.DetalleEjecucion.Clasificacion.Confianza,
                        FallbackLLM = salida.DetalleEjecucion.Clasificacion.FallbackLLM,

                        // Extracción
                        ModeloExtraccion = salida.DetalleEjecucion.Extraccion.Modelo,
                        LayoutEnabled = salida.DetalleEjecucion.Extraccion.LayoutEnabled,
                        DatosExtraidosJson = JsonSerializer.Serialize(salida.DatosExtraidos),

                        // Postproceso
                        NormalizacionesJson = salida.DetalleEjecucion.Postproceso?.Normalizaciones != null
                            ? JsonSerializer.Serialize(salida.DetalleEjecucion.Postproceso.Normalizaciones)
                            : null,
                        ValidacionesJson = salida.DetalleEjecucion.Postproceso?.Validaciones != null
                            ? JsonSerializer.Serialize(salida.DetalleEjecucion.Postproceso.Validaciones)
                            : null,
                        InconsistenciasJson = salida.DetalleEjecucion.Postproceso?.Inconsistencias != null
                            ? JsonSerializer.Serialize(salida.DetalleEjecucion.Postproceso.Inconsistencias)
                            : null,

                        // Integración
                        ModuloIntegracion = string.Join(",",
                            salida.DetalleEjecucion.Integracion?.Plugins?.Select(p => p.PluginKey) ?? Enumerable.Empty<string>()),
                        ResultadoIntegracion = salida.DetalleEjecucion.Integracion?.Estado ?? "DESCONOCIDO",

                        // Tiempos
                        TiempoNormalizacionMs = GetTiempoMs(salida.DetalleEjecucion.Extraccion.TiemposMs, "Normalize"),
                        TiempoClasificacionMs = GetTiempoMs(salida.DetalleEjecucion.Extraccion.TiemposMs, "Classify"),
                        TiempoExtraccionMs = GetTiempoMs(salida.DetalleEjecucion.Extraccion.TiemposMs, "Extract"),

                        FechaCreacion = DateTime.UtcNow
                    };

                    // Guardar ResultadosProcesamiento
                    _context.ResultadosProcesamiento.Add(resultado);
                    await _context.SaveChangesAsync();
                    _logger.LogInformation("Resultado procesamiento guardado ID={Id}", resultado.Id);
                    return documento;
                }

                var documentoPersistido = await ConReintentoAnteConflictoAsync(
                    PersistirDocumentoYResultadoAsync, salida.Integridad.SHA256);

                // 3. Crear registro de ejecucion con historico completo
                var markdownPostproceso = salida.DetalleEjecucion.Postproceso?.Markdown;
                if (salida.DetalleEjecucion.Postproceso != null)
                {
                    salida.DetalleEjecucion.Postproceso.Markdown = null;
                }

                // AB#100166: el timeline se guarda en su propia columna (ActivityTimelineJson,
                // que proyecta el listado del Monitor) y se poda del contrato para no grabarlo
                // dos veces. Se restaura despues: la respuesta al llamador no cambia.
                var actividadesSeguimiento = salida.DetalleEjecucion.Seguimiento?.Actividades;
                if (salida.DetalleEjecucion.Seguimiento != null)
                {
                    salida.DetalleEjecucion.Seguimiento.Actividades = new List<TrazaActividad>();
                }

                var desgloseCoste = CalculadoraCosteIA.DesglosarPorActividad(salida.DetalleEjecucion.Costes);

                var ejecucion = new DocumentoEjecucionEntity
                {
                    DocumentoId = documentoPersistido.Id,
                    EjecucionGuid = Guid.NewGuid().ToString(),
                    FechaEjecucion = DateTime.UtcNow,
                    InstanceId = salida.DetalleEjecucion.InstanceId,
                    OperationId = salida.DetalleEjecucion.OperationId,
                    Tipologia = salida.Identificacion.Tipologia,
                    SubmittedBy = submittedBy,
                    EstadoFinal = salida.Resultado.Estado,
                    ConfianzaGlobal = salida.Resultado.ConfianzaGlobal,
                    ModeloClasificacion = salida.DetalleEjecucion.Clasificacion.Modelo,
                    ConfianzaClasificacion = salida.DetalleEjecucion.Clasificacion.Confianza,
                    UseFallbackLLM = salida.DetalleEjecucion.Clasificacion.FallbackLLM,
                    ClassificationOnly = salida.DetalleEjecucion.ClassificationOnly,
                    NivelClasificacion = salida.DetalleEjecucion.NivelClasificacion,

                    // AB#100930: clave de intencion de la peticion y, si hubo duplicado sin
                    // historica compatible, por que no se reutilizo.
                    ClaveIntencion = salida.DetalleEjecucion.ClaveIntencion,
                    ClaveIntencionJson = salida.DetalleEjecucion.ClaveIntencionComponentes is { } componentes
                        ? ClaveIntencionBuilder.Serializar(componentes)
                        : null,
                    MotivoReutilizacion = salida.DetalleEjecucion.MotivoNoReutilizacion,

                    // AB#100168: normalizado en escritura (trim + mayusculas), igual que hacia
                    // la columna calculada, para que el filtro del SP siga comparando igual.
                    IdActivo = string.IsNullOrWhiteSpace(salida.Integridad.IdActivo)
                        ? null
                        : salida.Integridad.IdActivo.Trim().ToUpperInvariant(),

                    // NUEVO: Guardar respuesta completa para auditoria
                    ContratoSalidaCompletoJson = JsonSerializer.Serialize(salida, new JsonSerializerOptions
                    {
                        WriteIndented = false
                    }),

                    // Se serializa desde la variable capturada: en este punto la lista del
                    // contrato ya esta podada y serializarla daria un timeline vacio.
                    ActivityTimelineJson = actividadesSeguimiento != null
                        ? JsonSerializer.Serialize(actividadesSeguimiento)
                        : null,

                    // AB#100166: DatosOriginalesJson y DatosFinalesJson dejan de grabarse. Su
                    // contenido esta en el contrato ($.DetalleEjecucion.Integracion.DatosOriginales
                    // y $.DatosExtraidos). El historico conserva sus valores.
                    DatosOriginalesJson = null,
                    DatosFinalesJson = null,
                    DuracionTotalMs = salida.DetalleEjecucion.Seguimiento?.DuracionTotalMs ?? 0,
                    DuracionClasificacionMs = GetDuracionActividad(salida, "Clasificar"),
                    DuracionExtraccionMs = GetDuracionActividad(salida, "Extraer"),
                    DuracionValidacionMs = GetDuracionActividad(salida, "Validar"),
                    DuracionIntegracionMs = GetDuracionActividad(salida, "Integrar"),
                    DuracionGDCMs = GetDuracionActividad(salida, "SubirGDC"),
                    DuracionPersistenciaMs = GetDuracionActividad(salida, "Persistir"),
                    DuracionAssetResolverMs = GetDuracionActividad(salida, "ObtenerActivo"),

                    // AB#100232: coste y tokens de servicios de IA. Solo el agregado va a
                    // columna; el desglose por llamada ya viaja dentro del contrato
                    // serializado, en $.DetalleEjecucion.Costes.
                    CosteIAEur = salida.DetalleEjecucion.Costes?.CosteTotalEur,
                    TokensIA = salida.DetalleEjecucion.Costes?.TokensTotales,
                    // AB#100236: desglose por actividad en columnas escalares, para que Admin
                    // agregue sin abrir el contrato. Una ejecucion medida nunca es estimada.
                    CosteLayoutEur = desgloseCoste.LayoutEur,
                    CosteClasificacionEur = desgloseCoste.ClasificacionEur,
                    CosteExtraccionEur = desgloseCoste.ExtraccionEur,
                    CostePromptEur = desgloseCoste.PromptEur,
                    CosteEstimado = false,
                    AssetResolverResultJson = salida.DetalleEjecucion.AssetResolver is { Ejecutado: true }
                        ? JsonSerializer.Serialize(
                            salida.DetalleEjecucion.AssetResolver.Activos?.Select(a => new { a.IdActivo, a.FchCierre }),
                            new JsonSerializerOptions { WriteIndented = false })
                        : null
                };

                if (salida.DetalleEjecucion.Postproceso != null)
                {
                    salida.DetalleEjecucion.Postproceso.Markdown = markdownPostproceso;
                }

                if (salida.DetalleEjecucion.Seguimiento != null && actividadesSeguimiento != null)
                {
                    salida.DetalleEjecucion.Seguimiento.Actividades = actividadesSeguimiento;
                }

                // 3. Guardar detalle de cada plugin ejecutado
                if (salida.DetalleEjecucion.Integracion?.Plugins != null)
                {
                    foreach (var plugin in salida.DetalleEjecucion.Integracion.Plugins)
                    {
                        ejecucion.PluginsEjecutados.Add(new PluginEjecucionEntity
                        {
                            PluginKey = plugin.PluginKey,
                            Priority = plugin.Priority,
                            Success = plugin.Success,
                            Mensaje = plugin.Mensaje,
                            StatusCode = plugin.StatusCode,
                            DurationMs = plugin.DurationMs,
                            Error = plugin.Error,
                            DatosEnriquecidosJson = plugin.DatosEnriquecidos != null
                                ? JsonSerializer.Serialize(plugin.DatosEnriquecidos)
                                : null,
                            FechaEjecucion = DateTime.UtcNow
                        });

                        if (ejecucion.DuracionTotalMs <= 0)
                        {
                            ejecucion.DuracionTotalMs += plugin.DurationMs;
                        }
                    }
                }

                // 4. Guardar validaciones estructuradas
                if (salida.DetalleEjecucion.Postproceso?.Validaciones != null)
                {
                    foreach (var validacion in salida.DetalleEjecucion.Postproceso.Validaciones)
                    {
                        // Parsear formato "[Warning] Campo: Mensaje"
                        var match = Regex.Match(validacion, @"\[(\w+)\]\s+(\w+):\s+(.+)");
                        if (match.Success)
                        {
                            ejecucion.Validaciones.Add(new ValidacionResultadoEntity
                            {
                                Severidad = match.Groups[1].Value,
                                Campo = match.Groups[2].Value,
                                Mensaje = match.Groups[3].Value,
                                Pasado = false,
                                FechaValidacion = DateTime.UtcNow
                            });
                        }
                    }
                }

                // Guardar ejecucion con todas sus relaciones
                await _ejecucionRepo.AddAsync(ejecucion);

                // EP6-Fase C: emitir evento y métricas a Application Insights
                EmitirTelemetria(ejecucion, salida);

                _logger.LogInformation(
                    "Ejecucion guardada ID={Id}, Plugins={Plugins}, Validaciones={Validaciones}",
                    ejecucion.Id,
                    ejecucion.PluginsEjecutados.Count,
                    ejecucion.Validaciones.Count);

                // 5. Registrar auditoria
                await _auditoriaRepo.AddAsync(new AuditoriaEntity
                {
                    DocumentoId = documentoPersistido.Id,
                    Accion = "Procesamiento Completo",
                    Nivel = salida.Resultado.Estado == "OK" ? "Info" : "Warning",
                    Mensaje = $"Documento procesado con estado {salida.Resultado.Estado}",
                    DetallesJson = JsonSerializer.Serialize(new
                    {
                        EjecucionGuid = ejecucion.EjecucionGuid,
                        Confianza = salida.Resultado.ConfianzaGlobal
                    }),
                    FechaHora = DateTime.UtcNow
                });

                _logger.LogInformation("Persistencia completada exitosamente");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error durante la persistencia");
                throw;
            }
        }

        private const int MaxIntentosPersistencia = 3;

        /// <summary>
        /// AB#101437: repite la persistencia del documento y su resultado cuando otra ejecucion
        /// del mismo SHA256 se ha adelantado (fila sustituida o indice unico). Antes de repetir
        /// se vacia el tracker, para releer el estado real, y se espera un tiempo corto aleatorio
        /// para no volver a coincidir. Agotados los intentos, la excepcion sale tal cual.
        /// </summary>
        private async Task<DocumentoEntity> ConReintentoAnteConflictoAsync(
            Func<Task<DocumentoEntity>> persistir, string sha256)
        {
            for (var intento = 1; ; intento++)
            {
                try
                {
                    return await persistir();
                }
                catch (DbUpdateException ex) when (intento < MaxIntentosPersistencia)
                {
                    _logger.LogWarning(
                        ex,
                        "Conflicto al persistir el documento {Sha256} (intento {Intento} de {MaxIntentos}); se relee y se repite",
                        sha256,
                        intento,
                        MaxIntentosPersistencia);
                    _context.ChangeTracker.Clear();
                    await Task.Delay(Random.Shared.Next(50, 200));
                }
            }
        }

        /// <summary>
        /// AB#100258: registro de una peticion servida con el contrato de otra ejecucion.
        /// No toca Documentos (existe por definicion, y su markdown y su caducidad de blob
        /// son del original), no escribe ResultadosProcesamiento (nadie la lee y duplicaria
        /// los datos del original) y no escribe plugins ni validaciones (no se ejecutaron).
        /// El contrato no se reserializa: es el del original y se consulta alli.
        /// </summary>
        private async Task PersistirReutilizacionAsync(
            ContratoSalida salida, string? submittedBy, ReutilizacionInput reutilizacion)
        {
            var sha = !string.IsNullOrWhiteSpace(reutilizacion.Sha256)
                ? reutilizacion.Sha256
                : salida.Integridad.SHA256;

            var documento = await _documentoRepo.GetBySHA256Async(sha);
            if (documento is null)
            {
                _logger.LogError(
                    "Reutilizacion por duplicado sin documento para SHA256 {Sha256}: no se registra la traza",
                    sha);
                return;
            }

            var instanceId = salida.DetalleEjecucion.InstanceId;
            if (!string.IsNullOrWhiteSpace(instanceId))
            {
                // Durable no reejecuta la actividad en un replay, pero si la reintentara
                // tras un fallo posterior al commit habria dos filas. El InstanceId es la
                // clave natural de esta llamada.
                var yaRegistrada = await _context.DocumentoEjecuciones
                    .AsNoTracking()
                    .AnyAsync(e => e.InstanceId == instanceId && e.ReutilizadaPorDuplicado);

                if (yaRegistrada)
                {
                    _logger.LogInformation(
                        "Reutilizacion ya registrada para InstanceId {InstanceId}: no se duplica la fila",
                        instanceId);
                    return;
                }
            }
            else
            {
                // Sin InstanceId no hay clave natural para la guarda. Se inserta igual:
                // perder la traza es peor que arriesgar un duplicado que hoy no se produce.
                _logger.LogWarning(
                    "Reutilizacion por duplicado sin InstanceId: se registra sin guarda de idempotencia");
            }

            var original = await _ejecucionRepo.GetByGuidAsync(reutilizacion.EjecucionOriginalGuid);
            if (original is null)
            {
                _logger.LogWarning(
                    "No se localizo la ejecucion original {GuidOriginal}: la traza se registra sin vinculo",
                    reutilizacion.EjecucionOriginalGuid);
            }

            // AB#100930: una reutilizacion completada con prompt o resumen es la unica que tiene
            // contenido y coste propios: el contrato devuelto (con lo anadido) y lo que costo el
            // prompt. Sin completar sigue sin contrato ni coste, como hasta ahora.
            var completada = reutilizacion.Completada;
            var actividadesSeguimiento = salida.DetalleEjecucion.Seguimiento?.Actividades;
            var timelineJson = actividadesSeguimiento is { Count: > 0 }
                ? JsonSerializer.Serialize(actividadesSeguimiento)
                : null;

            string? contratoJson = null;
            if (completada)
            {
                // Mismo podado que el alta normal (AB#100166): el timeline va en su columna.
                if (salida.DetalleEjecucion.Seguimiento != null)
                {
                    salida.DetalleEjecucion.Seguimiento.Actividades = new List<TrazaActividad>();
                }

                contratoJson = JsonSerializer.Serialize(salida, new JsonSerializerOptions { WriteIndented = false });

                if (salida.DetalleEjecucion.Seguimiento != null && actividadesSeguimiento != null)
                {
                    salida.DetalleEjecucion.Seguimiento.Actividades = actividadesSeguimiento;
                }
            }

            var desgloseCoste = completada
                ? CalculadoraCosteIA.DesglosarPorActividad(salida.DetalleEjecucion.Costes)
                : null;

            var ejecucion = new DocumentoEjecucionEntity
            {
                DocumentoId = documento.Id,
                EjecucionGuid = Guid.NewGuid().ToString(),
                FechaEjecucion = DateTime.UtcNow,
                ReutilizadaPorDuplicado = true,
                EjecucionOriginalId = original?.Id,

                // Identidad de ESTA llamada.
                InstanceId = salida.DetalleEjecucion.InstanceId,
                OperationId = salida.DetalleEjecucion.OperationId,
                SubmittedBy = submittedBy,
                ClassificationOnly = salida.DetalleEjecucion.ClassificationOnly,
                NivelClasificacion = salida.DetalleEjecucion.NivelClasificacion,
                DuracionTotalMs = salida.DetalleEjecucion.Seguimiento?.DuracionTotalMs ?? 0,
                ActivityTimelineJson = timelineJson,

                // Copiado del contrato reutilizado, para que la fila sea legible sin join.
                // El EstadoFinal es el del original a proposito: la reutilizacion de un
                // ERROR tiene que seguir contando como error.
                Tipologia = salida.Identificacion.Tipologia,
                EstadoFinal = salida.Resultado.Estado,
                ConfianzaGlobal = salida.Resultado.ConfianzaGlobal,
                ConfianzaClasificacion = salida.DetalleEjecucion.Clasificacion.Confianza,
                ModeloClasificacion = salida.DetalleEjecucion.Clasificacion.Modelo,
                UseFallbackLLM = salida.DetalleEjecucion.Clasificacion.FallbackLLM,
                IdActivo = string.IsNullOrWhiteSpace(salida.Integridad.IdActivo)
                    ? null
                    : salida.Integridad.IdActivo.Trim().ToUpperInvariant(),

                ClaveIntencion = salida.DetalleEjecucion.ClaveIntencion,
                ClaveIntencionJson = salida.DetalleEjecucion.ClaveIntencionComponentes is { } componentes
                    ? ClaveIntencionBuilder.Serializar(componentes)
                    : null,
                MotivoReutilizacion = salida.DetalleEjecucion.MotivoReutilizacion,

                ContratoSalidaCompletoJson = contratoJson,
                CosteIAEur = completada ? salida.DetalleEjecucion.Costes?.CosteTotalEur : null,
                TokensIA = completada ? salida.DetalleEjecucion.Costes?.TokensTotales : null,
                CostePromptEur = desgloseCoste?.PromptEur,
                CosteEstimado = false
            };

            await _ejecucionRepo.AddAsync(ejecucion);

            await _auditoriaRepo.AddAsync(new AuditoriaEntity
            {
                DocumentoId = documento.Id,
                Accion = "REUTILIZACION_DUPLICADO",
                Nivel = "Info",
                Mensaje = "Peticion servida reutilizando una ejecucion anterior",
                DetallesJson = JsonSerializer.Serialize(new
                {
                    EjecucionGuid = ejecucion.EjecucionGuid,
                    EjecucionOriginalGuid = reutilizacion.EjecucionOriginalGuid,
                    InstanceId = salida.DetalleEjecucion.InstanceId
                }),
                FechaHora = DateTime.UtcNow
            });

            _logger.LogInformation(
                "Reutilizacion registrada: documento {DocumentoId}, original {GuidOriginal}",
                documento.Id,
                reutilizacion.EjecucionOriginalGuid);
        }

        private int? GetTiempoMs(Dictionary<string, int> tiempos, string clave)
        {
            if (tiempos == null || !tiempos.ContainsKey(clave))
                return null;

            return tiempos[clave];
        }

        /// <summary>
        /// AB#100254: el markdown del llamante (Instrucciones.Classification.Markdown) no se
        /// persiste nunca. Se compara contra el nombre del propio enum, no una constante suelta,
        /// para que renombrar FuenteMarkdown.Caller no deje la comparacion silenciosamente rota.
        /// Insensible a mayusculas y tolerante a null/vacio (sin fuente informada no hay nada que escribir).
        /// </summary>
        private static bool EsMarkdownDelCaller(ContratoSalida salida)
        {
            var fuente = salida.DetalleEjecucion.MarkdownFuente;
            return !string.IsNullOrWhiteSpace(fuente)
                && string.Equals(fuente, nameof(FuenteMarkdown.Caller), StringComparison.OrdinalIgnoreCase);
        }

        private static string ResolveNombreArchivoPersistible(string? nombreArchivo, string? guid)
        {
            if (!string.IsNullOrWhiteSpace(nombreArchivo))
            {
                return nombreArchivo;
            }

            var suffix = !string.IsNullOrWhiteSpace(guid)
                ? guid
                : Guid.NewGuid().ToString();

            return $"documento-{suffix}.pdf";
        }

        private int? GetDuracionActividad(ContratoSalida salida, string nombreActividad)
        {
            var actividad = salida.DetalleEjecucion.Seguimiento?.Actividades?
                .FirstOrDefault(a => string.Equals(a.Nombre, nombreActividad, StringComparison.Ordinal));

            if (actividad == null)
            {
                return null;
            }

            if (!actividad.FinUtc.HasValue || string.Equals(actividad.Estado, "Running", StringComparison.Ordinal))
            {
                return null;
            }

            return actividad.DuracionMs;
        }

        private void EmitirTelemetria(DocumentoEjecucionEntity ejecucion, ContratoSalida salida)
        {
            try
            {
                // T1 – TrackEvent "DocumentProcessed" con dimensiones clave
                var properties = new Dictionary<string, string>
                {
                    ["Tipologia"] = ejecucion.Tipologia ?? string.Empty,
                    ["EstadoFinal"] = ejecucion.EstadoFinal ?? string.Empty,
                    ["UseFallbackLLM"] = ejecucion.UseFallbackLLM.ToString(),
                    ["NombreDocumento"] = salida.Identificacion.Documento ?? string.Empty,
                    ["EjecucionGuid"] = ejecucion.EjecucionGuid
                };
                _telemetryService.TrackEvent("DocumentProcessed", properties);

                // T2 – TrackMetric duraciones por actividad
                TrackDuracion("Total", ejecucion.DuracionTotalMs, ejecucion.Tipologia);
                TrackDuracion("Clasificacion", ejecucion.DuracionClasificacionMs, ejecucion.Tipologia);
                TrackDuracion("Extraccion", ejecucion.DuracionExtraccionMs, ejecucion.Tipologia);
                TrackDuracion("Validacion", ejecucion.DuracionValidacionMs, ejecucion.Tipologia);
                TrackDuracion("GDC", ejecucion.DuracionGDCMs, ejecucion.Tipologia);
                TrackDuracion("Integracion", ejecucion.DuracionIntegracionMs, ejecucion.Tipologia);
                TrackDuracion("Persistencia", ejecucion.DuracionPersistenciaMs, ejecucion.Tipologia);
            }
            catch (Exception ex)
            {
                // La telemetría nunca debe bloquear el flujo principal
                _logger.LogWarning(ex, "Error al emitir telemetría a Application Insights");
            }
        }

        private void TrackDuracion(string actividad, int? duracionMs, string? tipologia)
        {
            if (!duracionMs.HasValue) return;
            _telemetryService.TrackMetric(
                $"DocumentIA.Duracion.{actividad}",
                duracionMs.Value,
                new Dictionary<string, string>
                {
                    ["Tipologia"] = tipologia ?? string.Empty
                });
        }

        private async Task<DateTime?> ResolveFechaExpiracionBlobAsync(ContratoSalida salida)
        {
            var retentionDays = await ResolveBlobRetentionDaysAsync(salida.Identificacion.Tipologia);

            if (!retentionDays.HasValue || retentionDays.Value == -1)
            {
                return null;
            }

            if (retentionDays.Value <= 0)
            {
                _logger.LogWarning(
                    "Valor de retención no válido ({RetentionDays}) para tipología {Tipologia}. Se conserva sin expiración.",
                    retentionDays.Value,
                    salida.Identificacion.Tipologia);
                return null;
            }

            var fechaBase = salida.Identificacion.FechaProceso;
            if (fechaBase == default)
            {
                fechaBase = DateTime.UtcNow;
            }

            if (fechaBase.Kind == DateTimeKind.Unspecified)
            {
                fechaBase = DateTime.SpecifyKind(fechaBase, DateTimeKind.Utc);
            }
            else
            {
                fechaBase = fechaBase.ToUniversalTime();
            }

            return fechaBase.AddDays(retentionDays.Value);
        }

        private async Task<int?> ResolveBlobRetentionDaysAsync(string? tipologia)
        {
            if (!string.IsNullOrWhiteSpace(tipologia))
            {
                var tipologiaEntity = await _context.Tipologias
                    .AsNoTracking()
                    .FirstOrDefaultAsync(t => t.Codigo == tipologia || t.Nombre == tipologia);

                if (!string.IsNullOrWhiteSpace(tipologiaEntity?.ConfiguracionJson))
                {
                    try
                    {
                        var config = JsonSerializer.Deserialize<TipologiaValidationConfig>(
                            tipologiaEntity.ConfiguracionJson,
                            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

                        if (config?.RetentionPolicy != null)
                        {
                            return config.RetentionPolicy.BlobRetentionDays;
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(
                            ex,
                            "No se pudo parsear ConfiguracionJson de tipología {Tipologia}. Se usará fallback global.",
                            tipologia);
                    }
                }
            }

            return _configuration.GetValue<int?>("BlobRetention:DefaultDays");
        }
    }
}
