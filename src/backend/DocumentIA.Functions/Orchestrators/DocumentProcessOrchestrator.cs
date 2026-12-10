using Microsoft.Azure.Functions.Worker;
using Microsoft.DurableTask;
using Microsoft.Extensions.Logging;
using DocumentIA.Core.Models;
using DocumentIA.Core.Configuration;
using DocumentIA.Core.Services;
using DocumentIA.Functions.Activities;
using DocumentIA.Functions.Services;
using DocumentIA.Functions.Services.Classification;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;

namespace DocumentIA.Functions.Orchestrators;

public class DocumentProcessOrchestrator
{
    private readonly ExtractionModelRegistryLoader _extractionModelRegistryLoader;
    private readonly ClassificationPreparationSettings _classificationPreparationSettings;
    private readonly PipelineSettings _pipelineSettings;

    public DocumentProcessOrchestrator(
        ExtractionModelRegistryLoader extractionModelRegistryLoader,
        IOptions<ClassificationPreparationSettings> classificationPreparationSettings,
        IOptions<PipelineSettings> pipelineSettings)
    {
        _extractionModelRegistryLoader = extractionModelRegistryLoader;
        _classificationPreparationSettings = classificationPreparationSettings.Value;
        _pipelineSettings = pipelineSettings.Value;
    }

    internal static ObtenerActivoInput BuildObtenerActivoInput(
        ContratoEntrada entrada,
        ContratoSalida salida,
        ResolvedTipologia tipologiaResuelta)
    {
        // Resolver campos de búsqueda: Instrucciones > auto-detección
        var idufirCampo = entrada.Instrucciones.AssetResolver?.CamposBusqueda?.Idufir;
        var idufirOverride = idufirCampo != null && salida.DatosExtraidos.TryGetValue(idufirCampo, out var idufirVal)
            ? idufirVal?.ToString()
            : null;

        var refCatastralCampo = entrada.Instrucciones.AssetResolver?.CamposBusqueda?.ReferenciaCatastral;
        var refCatastralOverride = refCatastralCampo != null && salida.DatosExtraidos.TryGetValue(refCatastralCampo, out var refCatVal)
            ? refCatVal?.ToString()
            : null;

        // Resolver campos solicitados: Instrucciones > Tipología > solo obligatorios
        var camposSolicitados = entrada.Instrucciones.AssetResolver?.CamposSolicitados
            ?? tipologiaResuelta.AssetResolverCamposSolicitados;
        var modoCombinacionCriterios = tipologiaResuelta.AssetResolverModoCombinacionCriterios;

        // Aliases desde tipología para auto-detección en DatosExtraidos
        var mapeoIdufir = tipologiaResuelta.AssetResolverMapeoIdufir;
        var mapeoRefCatastral = tipologiaResuelta.AssetResolverMapeoReferenciaCatastral;

        // Flags de habilitación por criterio
        var busquedaIdufirHabilitada = tipologiaResuelta.AssetResolverBusquedaIdufirHabilitada;
        var busquedaReferenciaCatastralHabilitada = tipologiaResuelta.AssetResolverBusquedaReferenciaCatastralHabilitada;

        // Búsqueda por dirección como criterio adicional
        var busquedaDireccionHabilitada = tipologiaResuelta.AssetResolverBusquedaDireccionHabilitada;
        var mapeoDireccionCompleta = tipologiaResuelta.AssetResolverMapeoDireccionCompleta;
        var mapeoDireccionNombreVia = tipologiaResuelta.AssetResolverMapeoDireccionNombreVia;
        var mapeoDireccionNumero = tipologiaResuelta.AssetResolverMapeoDireccionNumero;
        var mapeoDireccionMunicipio = tipologiaResuelta.AssetResolverMapeoDireccionMunicipio;
        var mapeoDireccionCodigoPostal = tipologiaResuelta.AssetResolverMapeoDireccionCodigoPostal;
        var umbralScoreDireccion = tipologiaResuelta.AssetResolverUmbralScoreDireccion;
        var mapeoColeccionActivos = tipologiaResuelta.AssetResolverMapeoColeccionActivos;

        return new ObtenerActivoInput
        {
            CorrelationId = entrada.Trazabilidad.CorrelationId,
            Tipologia = salida.Identificacion.Tipologia,
            DatosExtraidos = salida.DatosExtraidos,
            CamposSolicitados = camposSolicitados,
            IdufirOverride = idufirOverride,
            ReferenciaCatastralOverride = refCatastralOverride,
            ModoCombinacionCriterios = modoCombinacionCriterios,
            MapeoIdufir = mapeoIdufir?.ToList() ?? new List<string>(),
            MapeoReferenciaCatastral = mapeoRefCatastral?.ToList() ?? new List<string>(),
            BusquedaIdufirHabilitada = busquedaIdufirHabilitada,
            BusquedaReferenciaCatastralHabilitada = busquedaReferenciaCatastralHabilitada,
            BusquedaDireccionHabilitada = busquedaDireccionHabilitada,
            MapeoDireccionCompleta = mapeoDireccionCompleta ?? new(),
            MapeoDireccionNombreVia = mapeoDireccionNombreVia ?? new(),
            MapeoDireccionNumero = mapeoDireccionNumero ?? new(),
            MapeoDireccionMunicipio = mapeoDireccionMunicipio ?? new(),
            MapeoDireccionCodigoPostal = mapeoDireccionCodigoPostal ?? new(),
            UmbralScoreDireccion = umbralScoreDireccion,
            MapeoColeccionActivos = mapeoColeccionActivos?.ToList() ?? new List<string>()
        };
    }
    [Function("DocumentProcessOrchestrator")]
    public async Task<ContratoSalida> RunOrchestrator(
        [OrchestrationTrigger] TaskOrchestrationContext context)
    {
        var entrada = context.GetInput<ContratoEntrada>();
        if (entrada == null)
        {
            throw new ArgumentNullException(nameof(entrada), "Contrato de entrada no puede ser nulo");
        }

        var salida = await RunOrchestratorCore(context, entrada);

        // El desglose por llamada solo debe verse en DetalleEjecucion.Costes, que es
        // lo que respeta IncluirCostes. La lista de ResultadoClasificacion viaja en el
        // contrato de salida y llega ya tarificada desde la actividad, asi que dejarla
        // colaria los importes por la puerta de atras. Se vacia aqui y no en el cuerpo
        // porque hay salidas tempranas (rate limit, sin contenido) que retornan antes.
        if (salida.DetalleEjecucion.Clasificacion is not null)
        {
            salida.DetalleEjecucion.Clasificacion.Consumos = new List<ConsumoIA>();
        }

        // El bloque de costes se calcula y persiste siempre; este parametro solo
        // decide si se devuelve al llamador. Anularlo lo omite del JSON de salida.
        // Se aplica aqui, en un unico punto, porque el cuerpo tiene quince salidas
        // distintas y la regla no puede depender de acordarse en cada una (AB#100231).
        if (!entrada.Instrucciones.IncluirCostes)
        {
            salida.DetalleEjecucion.Costes = null;
        }

        return salida;
    }

    private async Task<ContratoSalida> RunOrchestratorCore(
        TaskOrchestrationContext context,
        ContratoEntrada entrada)
    {
        var logger = context.CreateReplaySafeLogger<DocumentProcessOrchestrator>();

        logger.LogInformation($"Iniciando procesamiento para documento: {entrada.Documento.Name}");
        logger.LogInformation(
            "Entrada recibida: ObjectIdGDC={ObjectIdGDC} | BlobPath={BlobPath}",
            entrada.Documento.ObjectIdGDC ?? "(null)",
            entrada.Documento.BlobPath ?? "(null)");

        var salida = new ContratoSalida
        {
            Identificacion = new Identificacion
            {
                Documento = entrada.Documento.Name,
                FechaProceso = context.CurrentUtcDateTime
            },
            Integridad = new Integridad()
        };

        var inicioOrquestacion = context.CurrentUtcDateTime;
        // Poblar identificadores de correlación (instanceId es determinista y replay-safe)
        salida.DetalleEjecucion.InstanceId = context.InstanceId;
        salida.DetalleEjecucion.OperationId = entrada.Trazabilidad.OperationId;

        // Solicitante de esta ejecucion concreta; no forma parte del contrato de salida,
        // viaja solo en el input interno de PersistirActivity.
        var submittedByEjecucion = string.IsNullOrWhiteSpace(entrada.Trazabilidad.SubmittedBy)
            ? null
            : entrada.Trazabilidad.SubmittedBy;

        var entradaPorObjectIdGdc = !string.IsNullOrWhiteSpace(entrada.Documento.ObjectIdGDC);
        var actividadesNegocio = new List<string>();
        if (entradaPorObjectIdGdc)
        {
            actividadesNegocio.AddRange(new[] { "ObtenerMetadatosGDC", "VerificarDuplicadoPreGDC", "ObtenerDocumentoGDC" });
        }

        actividadesNegocio.AddRange(new[] { "Clasificar", "Extraer", "Validar", "ObtenerActivo", "Integrar", "SubirGDC", "Persistir" });

        var seguimiento = salida.DetalleEjecucion.Seguimiento;
        seguimiento.Estado = "Pending";
        seguimiento.ActividadActual = string.Empty;
        seguimiento.ActividadesTotales = actividadesNegocio.Count;
        seguimiento.Actividades.Clear();
        seguimiento.ActividadesCompletadas.Clear();

        foreach (var actividad in actividadesNegocio)
        {
            seguimiento.Actividades.Add(new TrazaActividad
            {
                Nombre = actividad,
                Estado = "Pending"
            });
        }

        TrazaActividad ObtenerTraza(string nombre) =>
            seguimiento.Actividades.First(a => string.Equals(a.Nombre, nombre, StringComparison.Ordinal));

        void PublicarEstado(string estado, string actividadActual, string? mensaje = null)
        {
            seguimiento.Estado = estado;
            seguimiento.ActividadActual = actividadActual;
            seguimiento.DuracionTotalMs = (int)Math.Max(0, (context.CurrentUtcDateTime - inicioOrquestacion).TotalMilliseconds);

            context.SetCustomStatus(new
            {
                version = seguimiento.Version,
                estado = seguimiento.Estado,
                actividadActual = seguimiento.ActividadActual,
                actividadesTotales = seguimiento.ActividadesTotales,
                actividadesCompletadas = seguimiento.ActividadesCompletadas,
                duracionTotalMs = seguimiento.DuracionTotalMs,
                actividades = seguimiento.Actividades.Select(a => new
                {
                    nombre = a.Nombre,
                    estado = a.Estado,
                    duracionMs = a.DuracionMs,
                    mensaje = a.Mensaje,
                    fallbackActivado = a.FallbackActivado,
                    fallbackRazon = a.FallbackRazon
                }).ToList(),
                mensaje
            });
        }

        void MarcarInicioActividad(string nombre)
        {
            var traza = ObtenerTraza(nombre);
            traza.Estado = "Running";
            traza.Mensaje = null;
            traza.FallbackActivado = false;
            traza.FallbackRazon = null;
            traza.InicioUtc = context.CurrentUtcDateTime;
            traza.FinUtc = null;
            traza.DuracionMs = 0;

            PublicarEstado("Running", nombre);
        }

        void MarcarFinActividad(
            string nombre,
            string estado,
            string? mensaje = null,
            bool fallbackActivado = false,
            string? fallbackRazon = null)
        {
            var traza = ObtenerTraza(nombre);
            traza.FinUtc = context.CurrentUtcDateTime;

            if (traza.InicioUtc == default)
            {
                traza.InicioUtc = traza.FinUtc.Value;
            }

            traza.DuracionMs = (int)Math.Max(0, (traza.FinUtc.Value - traza.InicioUtc).TotalMilliseconds);
            traza.Estado = estado;
            traza.Mensaje = mensaje;
            traza.FallbackActivado = fallbackActivado;
            traza.FallbackRazon = fallbackRazon;

            if ((estado == "Completed" || estado == "Skipped" || estado == "Timeout") &&
                !seguimiento.ActividadesCompletadas.Contains(nombre))
            {
                seguimiento.ActividadesCompletadas.Add(nombre);
            }

            PublicarEstado("Running", string.Empty, mensaje);
        }

        void MarcarActividadOmitida(string nombre, string mensaje)
        {
            if (!seguimiento.Actividades.Any(a => string.Equals(a.Nombre, nombre, StringComparison.Ordinal)))
            {
                return;
            }

            MarcarInicioActividad(nombre);
            MarcarFinActividad(nombre, "Skipped", mensaje);
        }

        void RegistrarModeloLlm(string? modelo)
        {
            if (!string.IsNullOrWhiteSpace(modelo))
            {
                salida.DetalleEjecucion.ModeloLLMUsado = modelo;
            }
        }

        async Task<T> EjecutarPasoNegocio<T>(string nombre, Func<Task<T>> accion)
        {
            MarcarInicioActividad(nombre);

            try
            {
                var resultado = await accion();
                MarcarFinActividad(nombre, "Completed");
                return resultado;
            }
            catch (Exception ex)
            {
                MarcarFinActividad(nombre, "Failed", ex.Message);
                throw;
            }
        }

        async Task EjecutarPasoNegocioSinResultado(string nombre, Func<Task> accion)
        {
            MarcarInicioActividad(nombre);

            try
            {
                await accion();
                MarcarFinActividad(nombre, "Completed");
            }
            catch (Exception ex)
            {
                MarcarFinActividad(nombre, "Failed", ex.Message);
                throw;
            }
        }

        // AB#100258: registra la peticion servida con el contrato de otra ejecucion. Antes
        // de persistir corrige la identidad del contrato: hasta ahora devolvia el InstanceId
        // y el OperationId de la orquestacion historica junto al seguimiento de la llamada
        // actual, y ese desajuste impedia ir de la respuesta del cliente a la llamada que la
        // produjo. El puente hacia la original pasa a ser EjecucionOriginalGuid.
        //
        // No usa EjecutarPasoNegocioSinResultado a proposito: aquel relanza, y un fallo
        // escribiendo la traza no puede convertir en error una peticion ya resuelta.
        async Task RegistrarReutilizacionAsync(ContratoSalida reutilizada, string sha256, bool completada = false)
        {
            // El guid de la fila reutilizada lo trae ObtenerUltimaEjecucionDuplicadoActivity
            // en DetalleEjecucion.EjecucionOriginalGuid. No sirve Identificacion.Guid: ese es
            // el guid del Documento, y PersistirActivity busca por EjecucionGuid, asi que con
            // el la original no se localizaba nunca y la traza quedaba sin EjecucionOriginalId.
            var guidOriginal = reutilizada.DetalleEjecucion.EjecucionOriginalGuid ?? string.Empty;
            if (string.IsNullOrWhiteSpace(guidOriginal))
            {
                logger.LogWarning(
                    "La ejecucion reutilizada no trae EjecucionOriginalGuid: la traza se registrara sin vinculo a la original");
            }

            reutilizada.DetalleEjecucion.InstanceId = context.InstanceId;
            reutilizada.DetalleEjecucion.OperationId = entrada.Trazabilidad.OperationId;

            // El contrato reutilizado llega con el seguimiento de la ejecucion historica
            // (ObtenerUltimaEjecucionDuplicadoActivity lo rehidrata desde su
            // ActivityTimelineJson). Si se persistiera asi, la fila guardaria la duracion y
            // el timeline de aquella ejecucion, que es justo lo contrario de lo que se
            // quiere medir: cuanto tarda servir una respuesta reutilizada. Se sustituye por
            // el seguimiento de esta llamada antes de persistir.
            reutilizada.DetalleEjecucion.Seguimiento = seguimiento;

            // Lo mismo con el flujo pedido: el fallback de AB#100177 puede reutilizar una
            // ejecucion con otro ClassificationOnly o NivelClasificacion, y la fila debe
            // describir lo que pidio el cliente, no lo que hizo la original.
            reutilizada.DetalleEjecucion.ClassificationOnly = entrada.Instrucciones.ClassificationOnly;
            reutilizada.DetalleEjecucion.NivelClasificacion = entrada.Instrucciones.Classification.NivelClasificacion;

            // MarcarInicioActividad publica estado y, de paso, recalcula
            // seguimiento.DuracionTotalMs, que es lo que la actividad persiste.
            MarcarInicioActividad("Persistir");
            try
            {
                await context.CallActivityAsync(
                    "PersistirActivity",
                    new PersistirInput
                    {
                        Salida = reutilizada,
                        SubmittedBy = submittedByEjecucion,
                        Reutilizacion = new ReutilizacionInput
                        {
                            EjecucionOriginalGuid = guidOriginal,
                            Sha256 = sha256,
                            Completada = completada
                        }
                    });
                MarcarFinActividad("Persistir", "Completed", "Reutilizacion registrada");
            }
            catch (Exception ex)
            {
                logger.LogError(
                    ex,
                    "No se pudo registrar la reutilizacion por duplicado. Se devuelve la respuesta igualmente.");
                MarcarFinActividad("Persistir", "Failed", ex.Message);
            }
        }

        // AB#100245: cache de markdown de la ejecucion. Unica portadora de la cobertura. Se deriva
        // de resultados de actividad, asi que es replay-safe. datosNormalizados["Markdown"] se
        // sigue rellenando porque las actividades lo leen de ahi.
        ResultadoMarkdown? markdownEjecucion = null;

        // Necesidades que el resolutor ya no pudo cubrir en esta ejecucion: no se le vuelve a
        // pedir lo mismo (pagaria Layout dos veces para fallar dos, AB#100029). Un fallo con
        // documento completo invalida cualquier peticion posterior.
        var necesidadesSinResultado = new HashSet<NecesidadMarkdown>();

        // Por que el ultimo intento del resolutor no trajo texto (AB#100880). Viaja en los inputs de
        // clasificacion y prompt para que sus guardas la propaguen, y decide el cierre cuando una
        // guarda salta: SIN_CONTENIDO_DOCUMENTO solo si el documento esta vacio de verdad.
        CausaSinContenido? causaSinMarkdown = null;

        // La ruta de prompt cierra en SIN_CONTENIDO_DOCUMENTO, ERROR o PENDIENTE_REINTENTO sin
        // retornar; los cierres OK posteriores no deben pisar ese estado.
        var cierrePorFaltaDeTexto = false;

        // Cierre cuando una guarda de contenido salta. La causa la trae el proveedor; si no la
        // conoce, vale la del ultimo intento del resolutor en esta ejecucion. Mensaje nulo = el
        // documento esta vacio de verdad y cada ruta conserva su mensaje de siempre.
        // Motivo: etiqueta del error para el Monitor; nula si el documento esta vacio (AB#100950).
        (string Estado, string? Mensaje, string EstadoSeguimiento, string? Motivo) ResolverCierreSinContenido(CausaSinContenido? causaProveedor)
        {
            var causa = causaProveedor ?? causaSinMarkdown;
            if (causa is null || causa.EsDocumentoSinTexto)
            {
                return ("SIN_CONTENIDO_DOCUMENTO", null, "Failed", null);
            }

            if (causa.EsTransitoria)
            {
                return ("PENDIENTE_REINTENTO", $"{causa.MensajeObtencionFallida()}. Reintentar más tarde.", "PendienteReintento", causa.Etiqueta());
            }

            return ("ERROR", causa.MensajeObtencionFallida(), "Failed", causa.Etiqueta());
        }

        // Declarado aqui y asignado en el Paso 1 para que las funciones locales anteriores al
        // Paso 1 (prompt libre, resumen combinado) puedan capturarlo.
        var datosNormalizados = new Dictionary<string, object>();

        // Paginas del recorte de clasificacion: es la necesidad de clasificacion y resumen.
        var maxPaginasClasificacion = entrada.Instrucciones.ClassificationOnly &&
            entrada.Instrucciones.MaxPagesForClassificationOnly > 0
            ? entrada.Instrucciones.MaxPagesForClassificationOnly
            : ResolveMaxPaginasClasificacion(entrada.Instrucciones.ExpectedType);

        // Consumo de servicios de IA de toda la ejecucion. Se acumula segun llegan los
        // resultados de actividad, incluidos los de proveedores evaluados y descartados:
        // esas llamadas tambien se han pagado. Declarada aqui porque las funciones locales
        // solo capturan variables ya declaradas en su punto de definicion (AB#100231).
        var consumosIA = new List<ConsumoIA>();

        // Recalcula el agregado en cada acumulacion. El cuerpo persiste desde nueve
        // puntos distintos; manteniendo el bloque siempre al dia, todos graban el
        // valor correcto sin tener que agregar cada uno por su cuenta.
        void AcumularConsumos(List<ConsumoIA>? consumos)
        {
            if (consumos is null || consumos.Count == 0)
            {
                return;
            }

            consumosIA.AddRange(consumos);
            salida.DetalleEjecucion.Costes = CalculadoraCosteIA.Agregar(consumosIA);
        }

        // El bloque existe desde el principio, aunque la ejecucion no llegue a consumir
        // IA (por ejemplo clasificacion forzada por ExpectedType). Asi una ejecucion sin
        // gasto persiste un cero explicito, distinguible de las ejecuciones anteriores a
        // esta funcionalidad, que quedan a nulo.
        salida.DetalleEjecucion.Costes = CalculadoraCosteIA.Agregar(consumosIA);

        void RegistrarMarkdownResuelto(ResultadoMarkdown resultado, string origen)
        {
            if (!resultado.TieneContenido)
            {
                return;
            }

            salida.DetalleEjecucion.MarkdownGenerado = true;
            salida.DetalleEjecucion.OrigenMarkdown = origen;
            salida.DetalleEjecucion.MarkdownPaginas = resultado.Paginas;
            salida.DetalleEjecucion.MarkdownCompleto = resultado.Completo;
            salida.DetalleEjecucion.MarkdownFuente = resultado.Fuente.ToString();
        }

        ContextoMarkdown BuildContextoMarkdown() => new()
        {
            Sha256 = salida.Integridad.SHA256,
            Md5 = salida.Integridad.MD5,
            BlobPath = !string.IsNullOrWhiteSpace(salida.Integridad.RutaBlobStorage)
                ? salida.Integridad.RutaBlobStorage
                : entrada.Documento.BlobPath,
            DocumentoBase64 = entrada.Documento.Content.Base64,
            NombreDocumento = entrada.Documento.Name,
            Tipologia = salida.Identificacion.Tipologia,
            // Paginas del DOCUMENTO, nunca las del recorte: el resolutor infiere de aqui si un
            // markdown parcial cubre el documento entero. Si se colase PaginasIncluidas se
            // declararia completo un texto truncado (AB#100245).
            TotalPaginas = salida.Identificacion.Paginas,
            ForceReprocess = entrada.Instrucciones.ForceReprocess,
            MarkdownCaller = entrada.Instrucciones.Classification.Markdown,
            CacheEjecucion = markdownEjecucion
        };

        // Unico punto que sustituye la cache de markdown de la ejecucion. Mantiene atados el texto,
        // datosNormalizados["Markdown"] y la cobertura publicada: no se puede mover uno sin mover
        // los otros. Ademas la cobertura nunca se degrada dentro de la ejecucion (regla 7): solo se
        // adopta lo que mejora lo que ya habia, porque con Layout caido el respaldo de base de
        // datos puede traer una pagina donde la cache ya tenia tres (AB#100252).
        // ganaSiempre es solo para el markdown del llamante, que manda por la regla 1.
        bool AdoptarMarkdown(ResultadoMarkdown candidato, string origenTraza, bool ganaSiempre = false)
        {
            if (!candidato.TieneContenido)
            {
                return false;
            }

            if (!ganaSiempre && !candidato.MejoraA(markdownEjecucion))
            {
                logger.LogInformation(
                    "Markdown de {Origen} descartado ({Paginas} paginas, completo={Completo}): la cache ya cubre mas.",
                    origenTraza,
                    candidato.Paginas,
                    candidato.Completo);
                return false;
            }

            markdownEjecucion = candidato;
            datosNormalizados["Markdown"] = candidato.Markdown!;
            RegistrarMarkdownResuelto(candidato, origenTraza);
            return true;
        }

        // Unico punto que publica el markdown en el contrato (AB#100252). El texto y su cobertura
        // salen del MISMO ResultadoMarkdown -la cache de la ejecucion, unica portadora de la
        // cobertura-, de modo que es imposible devolver al llamante, o persistir en la fila del
        // documento, un texto con una cobertura que no es la suya. Antes el texto se congelaba
        // antes del Paso 4.5 y la cobertura se publicaba despues: un recorte de tres paginas
        // salia declarado completo y envenenaba la fila del SHA256 de forma permanente.
        void PublicarMarkdown(InformacionPostproceso postproceso)
        {
            if (markdownEjecucion is not { TieneContenido: true })
            {
                postproceso.Markdown = null;
                return;
            }

            postproceso.Markdown = markdownEjecucion.Markdown;

            // Se reafirma la cobertura del texto que se publica sin reescribir el origen: quien lo
            // obtuvo ya lo registro y pisarlo aqui dejaria la traza incoherente.
            RegistrarMarkdownResuelto(
                markdownEjecucion,
                salida.DetalleEjecucion.OrigenMarkdown ?? markdownEjecucion.Fuente.ToString());

            if (!postproceso.Normalizaciones.Contains("Markdown"))
            {
                postproceso.Normalizaciones.Add("Markdown");
            }
        }

        // Unica puerta al markdown desde el orquestador (AB#100252). Si la cache cubre la
        // necesidad se usa tal cual, sin recortar (regla 7); si no, se pide al resolutor.
        async Task<ResultadoMarkdown> AsegurarMarkdownAsync(NecesidadMarkdown necesidad, string origenTraza)
        {
            if (markdownEjecucion is not null && markdownEjecucion.Cubre(necesidad))
            {
                return markdownEjecucion;
            }

            if (necesidadesSinResultado.Contains(necesidad)
                || necesidadesSinResultado.Any(n => n.DocumentoCompleto))
            {
                return markdownEjecucion ?? new ResultadoMarkdown { Fuente = FuenteMarkdown.Ninguna, CausaSinContenido = causaSinMarkdown };
            }

            ResultadoMarkdown? resultado = null;
            try
            {
                resultado = await context.CallActivityAsync<ResultadoMarkdown>(
                    "ObtenerMarkdownActivity",
                    new ObtenerMarkdownInput { Necesidad = necesidad, Contexto = BuildContextoMarkdown() });
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "No se pudo resolver markdown ({Origen}). Se continua con lo que haya.", origenTraza);
                resultado = new ResultadoMarkdown { Fuente = FuenteMarkdown.Ninguna, CausaSinContenido = CausaSinContenido.DesdeExcepcion(ex) };
            }

            resultado ??= new ResultadoMarkdown { Fuente = FuenteMarkdown.Ninguna };
            AcumularConsumos(resultado.Consumos);

            if (!resultado.TieneContenido)
            {
                causaSinMarkdown = resultado.CausaSinContenido ?? causaSinMarkdown;

                // Observabilidad: que un paso siga adelante sin el markdown que declaro necesitar
                // (o con uno mas corto) tiene que verse en el log; es la diferencia entre "el
                // prompt corrio sobre el documento" y "corrio sobre el recorte" (AB#100245).
                logger.LogWarning(
                    "El resolutor no devolvio markdown para {Origen} (completo={Completo}, paginasMinimas={Paginas}). "
                    + "El paso continua con lo que haya en cache y la necesidad no se reintenta. Causa={Causa}",
                    origenTraza,
                    necesidad.DocumentoCompleto,
                    necesidad.PaginasMinimas,
                    causaSinMarkdown?.Describir() ?? "no informada");

                necesidadesSinResultado.Add(necesidad);
                return markdownEjecucion ?? resultado;
            }

            AdoptarMarkdown(resultado, origenTraza);

            // Solo se rellenan las paginas del documento cuando el markdown cubre el documento
            // entero: con un recorte pages=1-N, N son las paginas leidas, no las del documento.
            if (salida.Identificacion.Paginas <= 0 && resultado.Completo && resultado.Paginas > 0)
            {
                salida.Identificacion.Paginas = resultado.Paginas;
            }

            // Se devuelve la mayor cobertura disponible, no necesariamente lo que acaba de llegar:
            // si el resolutor cayo al respaldo de base de datos y trajo menos de lo que ya habia,
            // el paso sigue con lo bueno (regla 7).
            return markdownEjecucion ?? resultado;
        }

        // El texto aportado es en realidad el markdown del llamante, entero o recortado por la
        // ventana de clasificacion (DocumentWindowExtractor corta con Substring, asi que el
        // recorte es un prefijo exacto). Funcion pura sobre las instrucciones de entrada.
        bool EsRebotoDelMarkdownDelCaller(string? texto)
        {
            var markdownCaller = entrada.Instrucciones.Classification.Markdown;
            if (string.IsNullOrWhiteSpace(markdownCaller) || string.IsNullOrWhiteSpace(texto))
            {
                return false;
            }

            return markdownCaller.StartsWith(texto, StringComparison.Ordinal);
        }

        // Markdown que trajo otra actividad (clasificador DI/CU, extraccion CU): se escribe en la
        // fila del documento. La cache de la ejecucion la gobierna AdoptarMarkdown y la fila se
        // gobierna aqui; son decisiones distintas y no deben encadenarse. Lo que decide si merece
        // la pena escribir es la cobertura de la FILA, y esa comparacion la hace
        // ActualizarMarkdownSiMejoraAsync en el WHERE del propio UPDATE: por eso se persiste
        // aunque el aportado no mejore la cache -si tampoco mejora la fila, el UPDATE afecta a 0
        // filas y no cambia nada. Encadenarlo a la cache dejaba sin markdown la fila del SHA256
        // cuando la peticion traia markdown del llamante (AB#100252).
        async Task PersistirMarkdownAportadoAsync(ResultadoMarkdown aportado)
        {
            if (!aportado.TieneContenido || string.IsNullOrWhiteSpace(salida.Integridad.SHA256))
            {
                return;
            }

            // Misma regla que el resolutor: solo se escribe lo que tiene cobertura afirmable. De
            // un texto del que no se sabe cuantas paginas cubre se puede tirar en esta ejecucion,
            // pero persistirlo escribiria una cifra que nadie ha comprobado, y con ForceReprocess
            // pisaria ademas la cobertura buena que ya hubiera en la fila (AB#100250).
            if (!aportado.Completo && aportado.Paginas <= 0)
            {
                logger.LogWarning(
                    "Markdown aportado por {Fuente} sin cobertura afirmable: se usa en la ejecucion pero no se persiste.",
                    aportado.Fuente);
                return;
            }

            // Regla 5: el markdown del llamante no se persiste NUNCA, tampoco cuando vuelve
            // rebotado por otra actividad. El clasificador por reglas devuelve en ContentExtraido
            // la ventana que leyo de datosNormalizados, que es el texto del llamante recortado; su
            // cobertura seria la que declara el llamante, no una que este servicio haya
            // comprobado.
            if (EsRebotoDelMarkdownDelCaller(aportado.Markdown))
            {
                logger.LogInformation(
                    "Markdown aportado por {Fuente} no se persiste: es el markdown del llamante (regla 5).",
                    aportado.Fuente);
                return;
            }

            try
            {
                aportado.Persistido = await context.CallActivityAsync<bool>(
                    "PersistirMarkdownActivity",
                    new PersistirMarkdownInput
                    {
                        Sha256 = salida.Integridad.SHA256,
                        Markdown = aportado.Markdown,
                        Paginas = aportado.Paginas,
                        Completo = aportado.Completo,
                        Forzar = entrada.Instrucciones.ForceReprocess
                    });
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "No se pudo persistir el markdown aportado por {Fuente}.", aportado.Fuente);
            }
        }

        async Task EjecutarPromptLibreAsync(
            NecesidadMarkdown necesidadMarkdown,
            string? markdownParaPrompt,
            Dictionary<string, object> datosExtraidos,
            string? resultadoPromptCombinado = null,
            string? resumenCombinado = null,
            bool forzarResumenPorDefecto = false)
        {
            // Siempre se le pide al resolutor la necesidad de este paso, tambien cuando el llamador
            // ya trae texto: ese texto puede ser el recorte de clasificacion y el prompt libre
            // necesita el documento entero. Quien decide si hace falta llamar a Layout es Cubre; si
            // la cache ya sirve, no hay actividad. El resolutor propaga el markdown a
            // datosNormalizados y a la cache, y su guarda de necesidades sin resultado evita
            // reintentar una peticion que ya fallo con el mismo input (AB#100029, AB#100252).
            var resuelto = await AsegurarMarkdownAsync(necesidadMarkdown, "LayoutBajoDemandaPrompt");
            if (resuelto.TieneContenido)
            {
                markdownParaPrompt = resuelto.Markdown;
            }

            var promptInput = new PromptActivityInput
            {
                Tipologia = salida.Identificacion.Tipologia,
                MarkdownExtraido = markdownParaPrompt,
                DocumentoBase64 = entrada.Documento.Content.Base64,
                DatosExtraidos = datosExtraidos,
                ResultadoPromptCombinado = resultadoPromptCombinado,
                ResumenCombinado = resumenCombinado,
                ForzarResumenPorDefecto = forzarResumenPorDefecto,
                Prompt = entrada.Instrucciones.Prompt,
                CausaSinMarkdown = string.IsNullOrWhiteSpace(markdownParaPrompt) ? causaSinMarkdown : null
            };

            // No se usa EjecutarPasoNegocio: marca "Completed" en cuanto la actividad devuelve sin
            // excepción y añade "Prompt" a ActividadesCompletadas. Como la guarda de contenido
            // devuelve un resultado con error en lugar de lanzar, marcarla después como "Failed"
            // sobrescribiría el estado pero no la quitaría de esa lista. El estado se decide una vez.
            MarcarInicioActividad("Prompt");

            PromptResultado resultadoPrompt;
            try
            {
                resultadoPrompt = await context.CallActivityAsync<PromptResultado>("PromptActivity", promptInput);
                AcumularConsumos(resultadoPrompt.Consumos);
            }
            catch (Exception ex)
            {
                MarcarFinActividad("Prompt", "Failed", ex.Message);
                throw;
            }

            if (resultadoPrompt.SinContenido)
            {
                MarcarFinActividad("Prompt", "Failed", resultadoPrompt.Error);

                // AB#100880: documento vacio de verdad -> SIN_CONTENIDO_DOCUMENTO (MensajeError se
                // conserva); fallo al obtener el texto -> ERROR o PENDIENTE_REINTENTO con el motivo.
                var cierre = ResolverCierreSinContenido(resultadoPrompt.CausaSinContenido);
                cierrePorFaltaDeTexto = true;
                salida.Resultado.Estado = cierre.Estado;
                salida.Resultado.MotivoError = cierre.Motivo;
                if (cierre.Mensaje is not null)
                {
                    salida.Resultado.MensajeError = cierre.Mensaje;
                }

                salida.DetalleEjecucion.Prompt = new ResultadoPromptEjecucion
                {
                    Modelo = resultadoPrompt.Modelo,
                    TiempoMs = resultadoPrompt.TiempoMs,
                    CombinedWithFallback = resultadoPrompt.CombinedWithFallback,
                    Error = resultadoPrompt.Error
                };

                logger.LogError(
                    "Prompt abortado por falta de contenido del documento. Tipología={Tipologia}, Estado={Estado}, Causa={Causa}",
                    salida.Identificacion.Tipologia,
                    cierre.Estado,
                    (resultadoPrompt.CausaSinContenido ?? causaSinMarkdown)?.Describir() ?? "no informada");

                return;
            }

            MarcarFinActividad("Prompt", "Completed");

            if (!string.IsNullOrWhiteSpace(resultadoPrompt.Resultado))
            {
                salida.DatosExtraidos["ResultadoPrompt"] = resultadoPrompt.Resultado;
            }

            // El resumen del prompt pasa por el mismo helper que el del clasificador: desde
            // AB#100245 el resumen forzado se hace sobre el recorte por diseno, asi que es
            // justamente este el que mas necesita el aviso de "primeras N paginas".
            AplicarResumenCombinado(resultadoPrompt.Resumen, marcarResumenParcial: true);

            salida.DetalleEjecucion.Prompt = new ResultadoPromptEjecucion
            {
                Modelo = resultadoPrompt.Modelo,
                TiempoMs = resultadoPrompt.TiempoMs,
                CombinedWithFallback = resultadoPrompt.CombinedWithFallback,
                Error = resultadoPrompt.Error,
                PlantillaHash = PromptPlantillaHash.Calcular(entrada.Instrucciones.Prompt)
            };
            RegistrarModeloLlm(resultadoPrompt.Modelo);

            if (resultadoPrompt.CombinedWithFallback)
            {
                var trazaPrompt = ObtenerTraza("Prompt");
                trazaPrompt.Mensaje = "Resultado reutilizado de llamada combinada con un paso GPT previo";
                PublicarEstado("Running", string.Empty, trazaPrompt.Mensaje);
            }
        }

        void AplicarResumenCombinado(string? resumen, bool marcarResumenParcial = false)
        {
            if (string.IsNullOrWhiteSpace(resumen))
            {
                return;
            }

            var resumenAjustado = resumen;
            if (marcarResumenParcial)
            {
                // El sufijo depende de la cobertura del markdown realmente usado, no del recorte
                // del paso 2.7: con el completo disponible no seria verdad (AB#100245).
                // Si el resolutor devolvio un parcial sin numero de paginas (Paginas = 0), se cae de
                // vuelta a las del recorte: es mejor aproximacion que perder el aviso.
                var paginasMarkdown = markdownEjecucion is { Paginas: > 0 }
                    ? markdownEjecucion.Paginas
                    : salida.DetalleEjecucion.PaginasIncluidas;
                var markdownCubreTodo = markdownEjecucion?.Completo ?? false;
                var paginasDocumento = salida.Identificacion.Paginas;

                if (!markdownCubreTodo &&
                    paginasMarkdown > 0 &&
                    paginasDocumento > 0 &&
                    paginasMarkdown < paginasDocumento)
                {
                    var sufijoResumenParcial = $"* Resumen basado en las primeras {paginasMarkdown} paginas del documento";
                    if (!resumenAjustado.Contains(sufijoResumenParcial, StringComparison.OrdinalIgnoreCase))
                    {
                        resumenAjustado = resumenAjustado.TrimEnd() + Environment.NewLine + sufijoResumenParcial;
                    }
                }
            }

            salida.DatosExtraidos["Resumen"] = resumenAjustado;
        }

        void FinalizarSeguimiento(string estado, string? mensaje = null)
        {
            PublicarEstado(estado, string.Empty, mensaje);
        }

        async Task EjecutarSubidaGdcAsync(string? idActivo, bool skipGdc)
        {
            if (!skipGdc)
            {
                if (!string.IsNullOrWhiteSpace(idActivo))
                {
                    MarcarInicioActividad("SubirGDC");
                    logger.LogInformation("Paso 7: Intentando subir a GDC IdActivo={IdActivo}", idActivo);

                    var subirInput = new SubirGDCActivity.SubirGDCActivityInput
                    {
                        Tipologia = salida.Identificacion.Tipologia,
                        Input = new SubirGDCInput
                        {
                            IdActivo = idActivo,
                            ContenidoBase64 = entrada.Documento.Content.Base64,
                            BlobPath = !string.IsNullOrWhiteSpace(salida.Integridad.RutaBlobStorage)
                                ? salida.Integridad.RutaBlobStorage
                                : entrada.Documento.BlobPath,
                            NombreArchivo = entrada.Documento.Name,
                            SHA256 = salida.Integridad.SHA256,
                            MD5 = salida.Integridad.MD5,
                            CorrelationId = entrada.Trazabilidad.CorrelationId ?? string.Empty
                        }
                    };

                    const int GdcActivityTimeoutSeconds = 120;
                    using var cts = new System.Threading.CancellationTokenSource();
                    var activityTask = context.CallActivityAsync<ResultadoGDC>(
                        "SubirGDCActivity",
                        subirInput);
                    var timeoutTask = context.CreateTimer(
                        context.CurrentUtcDateTime.AddSeconds(GdcActivityTimeoutSeconds),
                        cts.Token);

                    var winner = await Task.WhenAny(activityTask, timeoutTask);
                    ResultadoGDC? resultadoGdc;
                    if (winner == timeoutTask)
                    {
                        logger.LogWarning(
                            "SubirGDCActivity timeout after {TimeoutSeconds}s for IdActivo={IdActivo}",
                            GdcActivityTimeoutSeconds,
                            idActivo);
                        resultadoGdc = new ResultadoGDC { Exitoso = false, Mensaje = "Timeout" };
                        MarcarFinActividad("SubirGDC", "Timeout", "Timeout en SubirGDCActivity");
                    }
                    else
                    {
                        cts.Cancel();
                        resultadoGdc = await activityTask;
                        MarcarFinActividad("SubirGDC", "Completed", resultadoGdc?.Mensaje);
                    }

                    salida.DetalleEjecucion.GDC = resultadoGdc ?? new ResultadoGDC();

                    if (resultadoGdc != null && resultadoGdc.Exitoso && !string.IsNullOrWhiteSpace(resultadoGdc.ObjectId))
                    {
                        salida.Integridad.GestorDocumental = resultadoGdc.ObjectId;
                    }
                }
                else
                {
                    logger.LogInformation("Omitiendo subida a GDC: IdActivo no disponible");
                    MarcarActividadOmitida("SubirGDC", "IdActivo no disponible");
                }
            }
            else
            {
                logger.LogInformation(
                    "SkipGDCUpload activo (fuente={Fuente}); se omite subida a GDC",
                    entrada.Instrucciones.SkipGDCUpload.HasValue ? "instrucciones" : "config-tipologia");
                MarcarActividadOmitida("SubirGDC", "SkipGDCUpload activo");
                salida.DetalleEjecucion.GDC = new ResultadoGDC { Exitoso = true, Mensaje = "Skipped" };
            }
        }

        PublicarEstado("Running", string.Empty);

        try
        {
            salida.DetalleEjecucion.ClassificationOnly = entrada.Instrucciones.ClassificationOnly;
            salida.DetalleEjecucion.NivelClasificacion = entrada.Instrucciones.Classification.NivelClasificacion;

            // AB#100930: la clave de intencion identifica "la misma peticion" para la
            // reutilizacion por duplicado y se persiste en toda ejecucion, tambien sin duplicado
            // y tambien con el interruptor en modo legado. Se calcula en actividad porque el
            // registro de modelos lee BD. Un resultado nulo solo ocurre en tests sin la actividad
            // configurada: la ejecucion sigue y la seleccion estricta no reutiliza.
            var claveIntencion = await context.CallActivityAsync<ClaveIntencion?>(
                "CalcularClaveIntencionActivity",
                entrada.Instrucciones);
            salida.DetalleEjecucion.ClaveIntencion = claveIntencion?.Clave;
            salida.DetalleEjecucion.ClaveIntencionComponentes = claveIntencion?.Componentes;

            // Necesidad de paginas de la peticion (spec AB#100930, seccion 10): modo completo o
            // sin limite de paginas piden el documento entero; solo clasificacion, el recorte.
            var necesidadDedup = !entrada.Instrucciones.ClassificationOnly || entrada.Instrucciones.ForzarProcesadoSinLimitePaginas
                ? NecesidadMarkdown.Completo()
                : NecesidadMarkdown.Paginas(maxPaginasClasificacion);

            ObtenerUltimaEjecucionDuplicadoInput BuildDuplicadoInput(string sha256) => new()
            {
                SHA256 = sha256,
                ClassificationOnly = entrada.Instrucciones.ClassificationOnly,
                NivelClasificacion = entrada.Instrucciones.Classification.NivelClasificacion,
                ClaveIntencion = claveIntencion?.Clave,
                DocumentoCompleto = necesidadDedup.DocumentoCompleto,
                PaginasMinimas = necesidadDedup.PaginasMinimas,
                ExtraccionModelKeyPedido = string.IsNullOrWhiteSpace(entrada.Instrucciones.Extraction.Model)
                    || entrada.Instrucciones.Extraction.Model.Equals("auto", StringComparison.OrdinalIgnoreCase)
                    ? null
                    : entrada.Instrucciones.Extraction.Model
            };

            // AB#100930 (spec, seccion 4): la historica sirve pero puede faltarle el resumen o el
            // prompt que pide esta peticion. Se ejecuta solo ese paso sobre el markdown guardado
            // de la historica; sin markdown que cubra, no se reprocesa el documento por un prompt.
            // Devuelve true si PromptActivity llego a ejecutarse con resultado.
            async Task<bool> CompletarReutilizacionAsync(ContratoSalida reutilizada, string sha256)
            {
                var hashPedido = PromptPlantillaHash.Calcular(entrada.Instrucciones.Prompt);
                var esNivelTdn1Peticion = string.Equals(
                    entrada.Instrucciones.Classification.NivelClasificacion,
                    ClassificationLevelResolver.LevelTdn1,
                    StringComparison.OrdinalIgnoreCase);

                var pideResumen = (entrada.Instrucciones.ForzarResumenPorDefecto || esNivelTdn1Peticion)
                    && !reutilizada.DatosExtraidos.ContainsKey("Resumen");

                var promptHistorico = reutilizada.DetalleEjecucion.Prompt;
                var pidePrompt = entrada.Instrucciones.Prompt is not null
                    && !(promptHistorico is { Error: null, Omitido: null }
                        && string.Equals(promptHistorico.PlantillaHash, hashPedido, StringComparison.Ordinal));

                if (!pideResumen && !pidePrompt)
                {
                    return false;
                }

                // Regla 6 (AB#100245): un prompt ad hoc lee el documento entero; el resumen por
                // defecto se conforma con el recorte de clasificacion.
                var necesidad = pidePrompt
                    ? NecesidadMarkdown.Completo()
                    : NecesidadMarkdown.Paginas(maxPaginasClasificacion);

                ResultadoMarkdown markdown;
                try
                {
                    markdown = await context.CallActivityAsync<ResultadoMarkdown>(
                        "ObtenerMarkdownActivity",
                        new ObtenerMarkdownInput
                        {
                            Necesidad = necesidad,
                            Contexto = new ContextoMarkdown
                            {
                                Sha256 = sha256,
                                Md5 = salida.Integridad.MD5,
                                NombreDocumento = entrada.Documento.Name,
                                Tipologia = reutilizada.Identificacion.Tipologia,
                                SoloPersistido = true
                            }
                        }) ?? new ResultadoMarkdown { Fuente = FuenteMarkdown.Ninguna };
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "No se pudo leer el markdown histórico para completar la reutilización");
                    markdown = new ResultadoMarkdown { Fuente = FuenteMarkdown.Ninguna };
                }

                if (!markdown.Cubre(necesidad))
                {
                    reutilizada.DetalleEjecucion.Prompt = new ResultadoPromptEjecucion
                    {
                        Omitido = MarkdownResolver.MarkdownInsuficiente,
                        PlantillaHash = hashPedido
                    };
                    logger.LogInformation(
                        "Reutilización sin completar: el markdown histórico no cubre (completo={Completo}, paginas={Paginas})",
                        necesidad.DocumentoCompleto, necesidad.PaginasMinimas);
                    return false;
                }

                if (!seguimiento.Actividades.Any(a => string.Equals(a.Nombre, "Prompt", StringComparison.Ordinal)))
                {
                    seguimiento.ActividadesTotales++;
                    seguimiento.Actividades.Add(new TrazaActividad { Nombre = "Prompt", Estado = "Pending" });
                }

                MarcarInicioActividad("Prompt");
                PromptResultado resultadoPrompt;
                try
                {
                    resultadoPrompt = await context.CallActivityAsync<PromptResultado>("PromptActivity", new PromptActivityInput
                    {
                        Tipologia = reutilizada.Identificacion.Tipologia,
                        MarkdownExtraido = markdown.Markdown,
                        DatosExtraidos = reutilizada.DatosExtraidos,
                        ForzarResumenPorDefecto = pideResumen,
                        Prompt = pidePrompt ? entrada.Instrucciones.Prompt : null
                    });
                }
                catch (Exception ex)
                {
                    // Un fallo del prompt no convierte en error una reutilizacion ya resuelta.
                    MarcarFinActividad("Prompt", "Failed", ex.Message);
                    logger.LogWarning(ex, "PromptActivity falló al completar la reutilización; se devuelve la histórica sin completar");
                    reutilizada.DetalleEjecucion.Prompt = new ResultadoPromptEjecucion { Error = ex.Message, PlantillaHash = hashPedido };
                    return false;
                }

                if (resultadoPrompt.SinContenido || resultadoPrompt.Error is not null)
                {
                    MarcarFinActividad("Prompt", "Failed", resultadoPrompt.Error);
                    reutilizada.DetalleEjecucion.Prompt = new ResultadoPromptEjecucion
                    {
                        Modelo = resultadoPrompt.Modelo,
                        TiempoMs = resultadoPrompt.TiempoMs,
                        Error = resultadoPrompt.Error,
                        PlantillaHash = hashPedido
                    };
                    return false;
                }

                MarcarFinActividad("Prompt", "Completed", "Reutilización completada");

                if (pidePrompt && !string.IsNullOrWhiteSpace(resultadoPrompt.Resultado))
                {
                    reutilizada.DatosExtraidos["ResultadoPrompt"] = resultadoPrompt.Resultado;
                }

                if (pideResumen && !string.IsNullOrWhiteSpace(resultadoPrompt.Resumen))
                {
                    reutilizada.DatosExtraidos["Resumen"] = resultadoPrompt.Resumen;
                }

                reutilizada.DetalleEjecucion.Prompt = new ResultadoPromptEjecucion
                {
                    Modelo = resultadoPrompt.Modelo,
                    TiempoMs = resultadoPrompt.TiempoMs,
                    CombinedWithFallback = resultadoPrompt.CombinedWithFallback,
                    PlantillaHash = hashPedido
                };

                // El unico coste de IA de la reutilizacion es este prompt (spec, seccion 4). El de
                // la original sigue informativo.
                var costeOriginal = reutilizada.DetalleEjecucion.Costes?.CosteEjecucionOriginalEur;
                var costes = CalculadoraCosteIA.Agregar(resultadoPrompt.Consumos);
                costes.ReutilizadaPorDuplicado = true;
                costes.CosteEjecucionOriginalEur = costeOriginal;
                reutilizada.DetalleEjecucion.Costes = costes;

                return true;
            }

            // Unico punto de reutilizacion para las dos ramas de duplicado (SHA256 y MD5 de GDC).
            // Devuelve la salida reutilizada lista para responder, o null con Reprocesar: en modo
            // estricto el llamador sigue el flujo normal con MotivoNoReutilizacion informado; en
            // modo legado la rama SHA256 devuelve DUPLICADO vacio como hasta ahora (AB#100178),
            // salvo que todas las historicas esten en estado de fallo (AB#100956), que reprocesa.
            async Task<(ContratoSalida? Reutilizada, bool Reprocesar)> IntentarReutilizarAsync(
                string sha256,
                string mensajeEstricto,
                string mensajeLegado)
            {
                var resultado = await context.CallActivityAsync<ObtenerUltimaEjecucionDuplicadoResultado?>(
                    "ObtenerUltimaEjecucionDuplicadoActivity",
                    BuildDuplicadoInput(sha256));

                if (resultado?.Salida is not { } reutilizada)
                {
                    var reprocesar = resultado is null
                        || resultado.ModoEstricto
                        || resultado.MotivoNoReutilizacion == MotivosReutilizacion.HistoricaFallida;
                    if (reprocesar && resultado is not null)
                    {
                        salida.DetalleEjecucion.MotivoNoReutilizacion = resultado.MotivoNoReutilizacion;
                        logger.LogInformation(
                            "Duplicado sin histórica compatible ({Motivo}): se procesa el documento",
                            resultado.MotivoNoReutilizacion);
                    }

                    return (null, reprocesar);
                }

                if (reutilizada.Integridad.TamanoBytes <= 0 && salida.Integridad.TamanoBytes > 0)
                {
                    reutilizada.Integridad.TamanoBytes = salida.Integridad.TamanoBytes;
                }

                reutilizada.Resultado.ReutilizadaPorDuplicado = true;
                reutilizada.Resultado.MensajeReutilizacion = resultado.ModoEstricto ? mensajeEstricto : mensajeLegado;
                reutilizada.DetalleEjecucion.ClaveIntencion = claveIntencion?.Clave;
                reutilizada.DetalleEjecucion.ClaveIntencionComponentes = claveIntencion?.Componentes;
                reutilizada.DetalleEjecucion.Costes = new CostesIA
                {
                    ReutilizadaPorDuplicado = true,
                    CosteEjecucionOriginalEur = reutilizada.DetalleEjecucion.Costes?.CosteTotalEur
                };

                var completada = await CompletarReutilizacionAsync(reutilizada, sha256);
                await RegistrarReutilizacionAsync(reutilizada, sha256, completada);

                FinalizarSeguimiento("Completed", "Documento duplicado detectado. Devolviendo la ejecución con la misma intención");
                reutilizada.DetalleEjecucion.Seguimiento = salida.DetalleEjecucion.Seguimiento;
                return (reutilizada, true);
            }

            logger.LogInformation(
                "Canal de entrada: entradaPorObjectIdGdc={EntradaPorObjectIdGdc} | ObjectIdGDC={ObjectIdGDC}",
                entradaPorObjectIdGdc,
                entrada.Documento.ObjectIdGDC ?? "(null)");

            if (entradaPorObjectIdGdc)
            {
                entrada.Instrucciones.SkipGDCUpload = true;

                GdcDocumentoMetadatos? metadatosGdc = null;

                MarcarInicioActividad("ObtenerMetadatosGDC");
                try
                {
                    metadatosGdc = await context.CallActivityAsync<GdcDocumentoMetadatos>(
                        "ObtenerMetadatosDocumentoGDCActivity",
                        entrada.Documento.ObjectIdGDC);
                    MarcarFinActividad("ObtenerMetadatosGDC", "Completed", string.IsNullOrWhiteSpace(metadatosGdc?.MD5)
                        ? "Metadatos recuperados sin checksum"
                        : "Metadatos recuperados");
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "No se pudieron recuperar metadatos desde GDC. Se continúa con descarga directa.");
                    MarcarFinActividad("ObtenerMetadatosGDC", "Skipped", "Metadatos no disponibles");
                }

                if (entrada.Instrucciones.SkipDuplicateCheck)
                {
                    MarcarInicioActividad("VerificarDuplicadoPreGDC");
                    MarcarFinActividad("VerificarDuplicadoPreGDC", "Skipped", "SkipDuplicateCheck activo");
                }
                else if (!string.IsNullOrWhiteSpace(metadatosGdc?.MD5))
                {
                    var duplicadoPorMd5 = await EjecutarPasoNegocio(
                        "VerificarDuplicadoPreGDC",
                        () => context.CallActivityAsync<VerificarDuplicadoMd5Result>(
                            "VerificarDuplicadoPorMD5Activity",
                            metadatosGdc.MD5));

                    if (duplicadoPorMd5.Existe && !entrada.Instrucciones.ForceReprocess && !string.IsNullOrWhiteSpace(duplicadoPorMd5.SHA256))
                    {
                        logger.LogWarning("Documento duplicado detectado por MD5 GDC. Buscando ejecución con la misma intención");

                        var (reutilizadaGdc, _) = await IntentarReutilizarAsync(
                            duplicadoPorMd5.SHA256,
                            "Documento ya procesado previamente (checksum GDC). Se reutiliza la última ejecución con la misma intención.",
                            "Documento ya procesado previamente (checksum GDC). Se reutiliza la última ejecución.");
                        if (reutilizadaGdc is not null)
                        {
                            return reutilizadaGdc;
                        }

                        // Sin historica compatible se descarga el documento y se sigue (spec, seccion 3).
                    }
                }
                else
                {
                    MarcarInicioActividad("VerificarDuplicadoPreGDC");
                    MarcarFinActividad("VerificarDuplicadoPreGDC", "Skipped", "Checksum MD5 no disponible en metadatos GDC");
                }

                var documentoGdc = await EjecutarPasoNegocio(
                    "ObtenerDocumentoGDC",
                    () => context.CallActivityAsync<ObtenerDocumentoGDCResult>(
                        "ObtenerDocumentoGDCActivity",
                        entrada.Documento.ObjectIdGDC));

                // Blob-first: ObtenerDocumentoGDCActivity sube el documento al blob y devuelve BlobPath.
                // Usar BlobPath + hashes pre-computados en lugar de Base64 (que es null para ahorrar memoria).
                if (!string.IsNullOrWhiteSpace(documentoGdc.BlobPath))
                {
                    entrada.Documento.BlobPath = documentoGdc.BlobPath;
                    entrada.Documento.PreComputedSHA256 = documentoGdc.PreComputedSHA256;
                    entrada.Documento.PreComputedMD5 = documentoGdc.PreComputedMD5;
                    entrada.Documento.PreComputedTamañoBytes = documentoGdc.PreComputedTamañoBytes;
                    logger.LogInformation($"Documento GDC subido al blob: BlobPath='{documentoGdc.BlobPath}', SHA256='{documentoGdc.PreComputedSHA256}', TamañoBytes={documentoGdc.PreComputedTamañoBytes}");
                }
                else
                {
                    // Fallback: si no hay BlobPath, usar Base64 (caso legacy o error)
                    entrada.Documento.Content.Base64 = documentoGdc.Base64;
                    logger.LogWarning($"BlobPath no disponible, usando Base64 (legacy): Base64Length={documentoGdc.Base64?.Length ?? 0}");
                }

                if (string.IsNullOrWhiteSpace(entrada.Documento.Name))
                {
                    entrada.Documento.Name = !string.IsNullOrWhiteSpace(documentoGdc.NombreArchivo)
                        ? documentoGdc.NombreArchivo
                        : metadatosGdc?.NombreArchivo ?? string.Empty;
                }

                if (!string.IsNullOrWhiteSpace(entrada.Documento.Name))
                {
                    salida.Identificacion.Documento = entrada.Documento.Name;
                }
            }

            // 1. Normalizacion y calculo de hashes
            logger.LogInformation("Paso 1: Normalizando documento");
            datosNormalizados = await context.CallActivityAsync<Dictionary<string, object>>(
                "NormalizarActivity",
                entrada);

            salida.Integridad.SHA256 = datosNormalizados["SHA256"].ToString() ?? "";
            salida.Integridad.MD5 = datosNormalizados["MD5"].ToString() ?? "";
            salida.Integridad.CRC32 = datosNormalizados["CRC32"].ToString() ?? "";
            salida.Integridad.TamanoBytes = ObtenerEntero(datosNormalizados, "TamañoBytes");
            if (salida.Integridad.TamanoBytes == 0)
            {
                salida.Integridad.TamanoBytes = ObtenerEntero(datosNormalizados, "TamanoBytes");
            }
            salida.Integridad.RutaBlobStorage = null;
            salida.Identificacion.Paginas = ObtenerEntero(datosNormalizados, "Paginas");

            // La normalizacion puede traer markdown (flujo legado y tests): entra en la cache
            // como completo para conservar el comportamiento actual, que lo daba por suficiente.
            if (datosNormalizados.TryGetValue("Markdown", out var markdownNormalizadoObj)
                && markdownNormalizadoObj is string markdownNormalizadoTexto
                && !string.IsNullOrWhiteSpace(markdownNormalizadoTexto))
            {
                AdoptarMarkdown(
                    new ResultadoMarkdown
                    {
                        Markdown = markdownNormalizadoTexto,
                        Paginas = salida.Identificacion.Paginas,
                        // La normalizacion convierte el documento entero, pero sin saber cuantas
                        // paginas tiene no se puede afirmar esa cobertura. Declararla igualmente
                        // la escribiria en BD como completa por el alta de PersistirActivity y
                        // dejaria la fila bloqueada para siempre (AB#100252).
                        Completo = salida.Identificacion.Paginas > 0,
                        Fuente = FuenteMarkdown.Normalizacion
                    },
                    "Normalizacion");
            }

            // 2. Verificar duplicados (si esta habilitado)
            if (!entrada.Instrucciones.SkipDuplicateCheck)
            {
                logger.LogInformation("Paso 2: Verificando duplicados");
                var esDuplicado = await context.CallActivityAsync<bool>(
                    "VerificarDuplicadoActivity",
                    salida.Integridad.SHA256);

                if (esDuplicado && !entrada.Instrucciones.ForceReprocess)
                {
                    logger.LogWarning("Documento duplicado detectado. Buscando ejecución con la misma intención");

                    var (reutilizadaSha, reprocesar) = await IntentarReutilizarAsync(
                        salida.Integridad.SHA256,
                        "Documento ya procesado previamente. Se reutiliza la última ejecución con la misma intención.",
                        "Documento ya procesado previamente. Se reutiliza la última ejecución.");
                    if (reutilizadaSha is not null)
                    {
                        return reutilizadaSha;
                    }

                    if (!reprocesar)
                    {
                        // Regla anterior (Dedup:ModoEstricto=false): DUPLICADO vacio persistido (AB#100178).
                        salida.Resultado.Estado = "DUPLICADO";
                        salida.Resultado.ReutilizadaPorDuplicado = true;
                        salida.Resultado.MensajeReutilizacion = "Documento duplicado detectado sin ejecución histórica reutilizable.";

                        await EjecutarPasoNegocioSinResultado(
                            "Persistir",
                            () => context.CallActivityAsync(
                                "PersistirActivity",
                                new PersistirInput { Salida = salida, SubmittedBy = submittedByEjecucion }));

                        FinalizarSeguimiento("Completed", "Documento detectado como duplicado");
                        return salida;
                    }

                    // Sin historica compatible (modo estricto, o historica fallida en cualquier modo): el documento se procesa como uno nuevo
                    // y la ejecucion persiste con MotivoNoReutilizacion (spec AB#100930, seccion 3).
                }
            }

            logger.LogInformation("Paso 2.5: Subiendo documento a blob storage");
            var blobPath = await context.CallActivityAsync<string>(
                "SubirBlobActivity",
                new SubirBlobInput
                {
                    ContenidoBase64 = entrada.Documento.Content.Base64,
                    NombreArchivo = entrada.Documento.Name,
                    Contenedor = "documents",
                    BlobPath = entrada.Documento.BlobPath
                });

            if (!string.IsNullOrWhiteSpace(blobPath))
            {
                salida.Integridad.RutaBlobStorage = blobPath;
            }

            var blobPathDocumento = !string.IsNullOrWhiteSpace(blobPath)
                ? blobPath
                : entrada.Documento.BlobPath;

            // AB#100814: la clasificacion recibe una ruta de blob, nunca base64. Por defecto, el
            // documento original; la preparacion la sustituye por la del recorte si lo hay.
            var docClasif = new PrepararDocumentoClasificacionResultado
            {
                BlobPathClasificacion = blobPathDocumento,
                TotalPaginas = salida.Identificacion.Paginas,
                CharsTextoNativo = 0,
                PaginasIncluidas = salida.Identificacion.Paginas,
                RecorteAplicado = false
            };
            string? base64LegadoClasif = null;

            salida.DetalleEjecucion.RecorteAplicado = docClasif.RecorteAplicado;
            salida.DetalleEjecucion.PaginasIncluidas = docClasif.PaginasIncluidas;

            if (_classificationPreparationSettings.Enabled)
            {
                try
                {
                    logger.LogInformation(
                        "Paso 2.7: Preparando documento para clasificación. MaxPaginas={MaxPaginas}",
                        maxPaginasClasificacion);

                    var docClasifResult = await context.CallActivityAsync<PrepararDocumentoClasificacionResultado>(
                        "PrepararDocumentoClasificacionActivity",
                        new PrepararDocumentoClasificacionInput
                        {
                            NombreDocumento = entrada.Documento.Name,
                            MaxPaginasClasificacion = maxPaginasClasificacion,
                            BlobPath = blobPathDocumento
                        });

                    docClasif = docClasifResult ?? docClasif;
                    if (string.IsNullOrWhiteSpace(docClasif.BlobPathClasificacion))
                    {
                        // AB#100814: compatibilidad con instancias en vuelo: la salida antigua de Preparar trae
                        // base64 y no ruta; se reenvia una sola vez para que terminen como antes. Retirar junto
                        // con los campos [Obsolete].
#pragma warning disable CS0618
                        base64LegadoClasif = string.IsNullOrEmpty(docClasif.DocumentoBase64Clasif)
                            ? null
                            : docClasif.DocumentoBase64Clasif;
#pragma warning restore CS0618
                        docClasif.BlobPathClasificacion = blobPathDocumento;
                    }

                    if (salida.Identificacion.Paginas <= 0 && docClasif.TotalPaginas > 0)
                    {
                        salida.Identificacion.Paginas = docClasif.TotalPaginas;
                    }

                    logger.LogInformation(
                        "Documento preparado para clasificación: totalPaginas={TotalPaginas}, paginasIncluidas={PaginasIncluidas}, charsTextoNativo={CharsTextoNativo}, recorteAplicado={RecorteAplicado}",
                        docClasif.TotalPaginas,
                        docClasif.PaginasIncluidas,
                        docClasif.CharsTextoNativo,
                        docClasif.RecorteAplicado);

                    salida.DetalleEjecucion.RecorteAplicado = docClasif.RecorteAplicado;
                    salida.DetalleEjecucion.PaginasIncluidas = docClasif.PaginasIncluidas > 0
                        ? docClasif.PaginasIncluidas
                        : (docClasif.TotalPaginas > 0 ? docClasif.TotalPaginas : salida.Identificacion.Paginas);
                }
                catch (Exception exPrep)
                {
                    logger.LogWarning(
                        exPrep,
                        "PrepararDocumentoClasificacionActivity falló. Se usará documento completo para clasificación.");
                }
            }

            // AB#100179: ExpectedType debe ser un código de tipología del catálogo. El canal GDC
            // envía etiquetas de negocio en texto libre ("Otros", "Ficha técnica", ...) que no
            // resuelven y, con el atajo, acababan en NO_CLASIFICADO con Confianza=1.0 sin haber
            // clasificado. "Desconocido" se respeta: es un valor intencional (monitor / e2e).
            //
            // AB#100217: la validación va ANTES del Paso 2.8. Su guarda mira ExpectedType para
            // decidir si extrae markdown, así que validando después una etiqueta descartada dejaba
            // al clasificador sin texto: el mismo documento enviado sin ExpectedType sí se habría
            // OCR-eado. Anulándolo aquí, el Paso 2.8 lo ve ya vacío y el flujo es idéntico al de
            // una petición sin etiqueta.
            // Declarada fuera del bloque: la decision de anticipar el documento completo la
            // necesita despues, ya con el ExpectedType validado.
            ResolvedTipologia? expectedTypeResuelto = null;
            if (!string.IsNullOrWhiteSpace(entrada.Instrucciones.ExpectedType)
                && !string.Equals(entrada.Instrucciones.ExpectedType, "Desconocido", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    expectedTypeResuelto = await context.CallActivityAsync<ResolvedTipologia>(
                        "ResolverTipologiaActivity",
                        entrada.Instrucciones.ExpectedType);
                }
                catch (Exception exExpectedType)
                {
                    // Si la resolución falla no se decide aquí: se conserva ExpectedType y la
                    // resolución posterior (que ya trata KeyNotFoundException) marca NO_CLASIFICADO.
                    logger.LogWarning(
                        exExpectedType,
                        "Paso 2.75: no se pudo validar ExpectedType '{ExpectedType}'. Se conserva y decide la resolución posterior.",
                        entrada.Instrucciones.ExpectedType);
                }

                // AB#100242: no se puede usar IsDefault como señal de "no resuelve". Solo el fallback
                // por KeyNotFoundException de ResolverTipologiaActivity lo emplea con ese sentido; en
                // una tipología que sí resuelve significa "es la versión por defecto de su familia",
                // y descartaba ExpectedType válidos ("resumen.documental" era el único del catálogo
                // con isDefault=true, y sus peticiones de solo resumen acababan sin resumen). La
                // marca real de ese fallback es la tipología centinela "Desconocido", el mismo
                // criterio que aplica la resolución posterior a la clasificación.
                if (EsTipologiaCentinelaDesconocido(expectedTypeResuelto))
                {
                    logger.LogWarning(
                        "Paso 2.75: ExpectedType '{ExpectedType}' no resuelve contra el catálogo de tipologías. Se ignora y se clasifica normalmente.",
                        entrada.Instrucciones.ExpectedType);
                    entrada.Instrucciones.ExpectedType = string.Empty;
                }
            }

            // Regla 7 (AB#100245): si la peticion ya declara que necesitara el documento completo,
            // se extrae una sola vez y todas las actividades lo usan tal cual. Se decide aqui,
            // con el ExpectedType ya validado, y se ejecuta despues de D4 para que el markdown
            // del caller siga ganando.
            var tipologiaAnticipada = string.IsNullOrWhiteSpace(entrada.Instrucciones.ExpectedType)
                ? null
                : expectedTypeResuelto;
            // La parte de prompt espeja promptActivoEnPeticion; la de extraccion espeja la guarda
            // del Paso 3.5 (ExtractionEnabled + proveedor efectivo), no solo el proveedor de la
            // tipologia: sin ExtractionEnabled se pagaba un Layout completo que nadie consumia, y
            // sin el override de instrucciones no se anticipaba una extraccion GPT forzada por la
            // peticion sobre una tipologia CU, que acababa pagando Layout dos veces.
            var necesitaCompletoAnticipado = entrada.Instrucciones.Prompt is not null
                || (tipologiaAnticipada is not null
                    && ((tipologiaAnticipada.PromptEnabled && tipologiaAnticipada.PromptHasDefinition)
                        || (tipologiaAnticipada.ExtractionEnabled
                            && IsGptDirectProvider(ResolveExtractionProviderEfectivo(
                                entrada.Instrucciones.Extraction.Provider,
                                tipologiaAnticipada.ExtractionProvider)))));

            // D4: markdown del caller. Gana durante toda la ejecucion y no se persiste (regla 5).
            if (!string.IsNullOrWhiteSpace(entrada.Instrucciones.Classification.Markdown))
            {
                AdoptarMarkdown(
                    new ResultadoMarkdown
                    {
                        Markdown = entrada.Instrucciones.Classification.Markdown,
                        Paginas = salida.Identificacion.Paginas,
                        Completo = true,
                        Fuente = FuenteMarkdown.Caller
                    },
                    "InstruccionesCallerPreClasificacion",
                    ganaSiempre: true);
                logger.LogInformation(
                    "Paso 2.8 omitido: markdown inyectado desde instrucciones del caller ({Len} chars)",
                    entrada.Instrucciones.Classification.Markdown.Length);
            }

            if (necesitaCompletoAnticipado && markdownEjecucion is null)
            {
                logger.LogInformation("Paso 2.76: la peticion necesitara el documento completo; se extrae una sola vez.");
                await AsegurarMarkdownAsync(NecesidadMarkdown.Completo(), "LayoutDocumentoCompletoAnticipado");
            }

            // 2.8: Asegurar contexto textual para clasificacion. DI y CU generan su propio texto;
            // el resto necesita markdown previo y se lo pide al resolutor (cache > BD > Layout
            // del recorte). Si ya hay uno mayor (anticipado, caller), se usa tal cual (AB#100245).
            if (string.IsNullOrWhiteSpace(entrada.Instrucciones.ExpectedType)
                && !ClasificacionProviderGeneraMarkdownPropio(entrada.Instrucciones.Classification.Provider))
            {
                logger.LogInformation(
                    "Paso 2.8: Asegurando markdown para clasificacion ({Paginas} paginas, provider={Provider})",
                    maxPaginasClasificacion,
                    entrada.Instrucciones.Classification.Provider ?? "auto");
                await AsegurarMarkdownAsync(NecesidadMarkdown.Paginas(maxPaginasClasificacion), "LayoutPreClasificacion");
            }

            // 3.0 Clasificador por embeddings (AB#100779): secuencial y previo al GPT. En modo
            // sombra solo calcula y persiste; en hibrido contesta cuando su confianza llega al
            // umbral. La activity nunca lanza, pero el try/catch cubre fallos de infraestructura
            // Durable: nada de lo que haga A puede tumbar el flujo actual.
            ResultadoEmbeddings? resultadoEmbeddings = null;
            var textoEmbeddings = TextoClasificacionResolver.Preprocesar(
                TextoClasificacionResolver.Obtener(datosNormalizados),
                EmbeddingsClasificadorConfig.MaxCharsPorDefecto);
            if (!string.IsNullOrWhiteSpace(textoEmbeddings))
            {
                try
                {
                    resultadoEmbeddings = await context.CallActivityAsync<ResultadoEmbeddings>(
                        "ClasificarEmbeddingsActivity",
                        new ClasificarEmbeddingsInput
                        {
                            Texto = textoEmbeddings,
                            ExpectedTypeInformado = !string.IsNullOrWhiteSpace(entrada.Instrucciones.ExpectedType),
                            RestriccionCodigos = entrada.Instrucciones.RestriccionTipologias?.Codigos,
                            NivelClasificacion = entrada.Instrucciones.Classification.NivelClasificacion,
                            InstanceId = context.InstanceId
                        });
                }
                catch (Exception exEmbeddings)
                {
                    logger.LogWarning(exEmbeddings, "Paso 3.0: ClasificarEmbeddingsActivity fallo. Se sigue con el flujo actual.");
                }

                if (resultadoEmbeddings is not null)
                {
                    AcumularConsumos(resultadoEmbeddings.Consumos);
                    resultadoEmbeddings.Consumos = null;

                    if (string.Equals(resultadoEmbeddings.Decision, DecisionesEmbeddings.Omitido, StringComparison.Ordinal))
                    {
                        // Modo off o sin texto: el bloque no se persiste (spec seccion 4).
                        resultadoEmbeddings = null;
                    }
                }
            }

            // Las funciones locales solo capturan variables ya declaradas en su punto de
            // definicion (AB#100231): esta va despues de resultadoEmbeddings.
            void AdjuntarEmbeddings(ResultadoClasificacion destino, string rama)
            {
                destino.RamaClasificacion = rama;
                if (resultadoEmbeddings is null)
                {
                    return;
                }

                destino.Embeddings = resultadoEmbeddings;
                destino.DetalleProveedores.Add(new PropuestaProveedor
                {
                    Proveedor = ResultadoEmbeddings.Proveedor,
                    Tipologia = resultadoEmbeddings.Tipologia,
                    Confianza = resultadoEmbeddings.Confianza,
                    MotivoDescarte = rama == RamasClasificacion.Embeddings ? null : resultadoEmbeddings.Motivo
                });
            }

            // Guarda propia frente a ExpectedType: el caller manda aunque el proveedor contestase.
            var embeddingsContesta = resultadoEmbeddings is not null
                && string.Equals(resultadoEmbeddings.Decision, DecisionesEmbeddings.Contesta, StringComparison.Ordinal)
                && string.IsNullOrWhiteSpace(entrada.Instrucciones.ExpectedType);

            // 3. Clasificacion
            ResultadoClasificacion resultadoClasificacion;
            if (embeddingsContesta)
            {
                MarcarInicioActividad("Clasificar");
                logger.LogInformation(
                    "Paso 3: clasificado por embeddings ({Tipologia}, confianza {Confianza:F3}, motivo {Motivo})",
                    resultadoEmbeddings!.Tipologia, resultadoEmbeddings.Confianza, resultadoEmbeddings.Motivo);

                var esDesconocido = string.Equals(resultadoEmbeddings.Tipologia, "Desconocido", StringComparison.OrdinalIgnoreCase);
                resultadoClasificacion = new ResultadoClasificacion
                {
                    Modelo = $"embeddings:{resultadoEmbeddings.VersionModelo}",
                    Clasificador = ResultadoEmbeddings.Proveedor,
                    ProveedorClasif = ResultadoEmbeddings.Proveedor,
                    Confianza = resultadoEmbeddings.Confianza,
                    FallbackLLM = false,
                    TipologiaDetectada = resultadoEmbeddings.Tipologia,
                    Tdn2Detectado = esDesconocido ? null : resultadoEmbeddings.Tdn2,
                    PropuestaTipologia = esDesconocido ? resultadoEmbeddings.Restringido?.PrediccionSinRestringir ?? string.Empty : string.Empty,
                    RestriccionTipologias = entrada.Instrucciones.RestriccionTipologias is { Codigos.Count: > 0 } restriccion
                        ? new RestriccionTipologiasAplicada { Codigos = restriccion.Codigos, CodigosIgnorados = restriccion.CodigosIgnorados }
                        : null
                };
                AdjuntarEmbeddings(resultadoClasificacion, RamasClasificacion.Embeddings);
                MarcarFinActividad("Clasificar", "Completed", "Clasificacion por embeddings");
            }
            else if (!string.IsNullOrWhiteSpace(entrada.Instrucciones.ExpectedType))
            {
                MarcarInicioActividad("Clasificar");
                logger.LogInformation("Paso 3: Clasificación omitida por ExpectedType={ExpectedType}", entrada.Instrucciones.ExpectedType);
                resultadoClasificacion = new ResultadoClasificacion
                {
                    Modelo = "expectedtype-input",
                    Confianza = 1.0,
                    FallbackLLM = false,
                    TipologiaDetectada = entrada.Instrucciones.ExpectedType
                };
                AdjuntarEmbeddings(resultadoClasificacion, RamasClasificacion.ExpectedType);
                MarcarFinActividad("Clasificar", "Completed", "Clasificación por ExpectedType");
            }
            else
            {
                logger.LogInformation("Paso 3: Clasificando documento");
                MarcarInicioActividad("Clasificar");

                // Umbral de fallback DI→GPT: instrucciones ?? config servidor
                // (tipología no conocida todavía en este punto)
                var umbralClasifFallback = entrada.Instrucciones.Classification.Umbral;

                try
                {
                    resultadoClasificacion = await context.CallActivityAsync<ResultadoClasificacion>(
                        "ClasificarActivity",
                        new ClasificacionInput
                        {
                            Entrada = entrada,
                            DatosNormalizados = datosNormalizados,
                            UmbralFallbackEfectivo = umbralClasifFallback,
                            BlobPathClasificacion = docClasif.BlobPathClasificacion,
                            DocumentoBase64Override = base64LegadoClasif,
                            CharsTextoNativo = docClasif.CharsTextoNativo,
                            TotalPaginas = docClasif.TotalPaginas,
                            GenerarResumenPorDefecto = true,
                            CausaSinMarkdown = markdownEjecucion is { TieneContenido: true } ? null : causaSinMarkdown
                        });
                    AcumularConsumos(resultadoClasificacion.Consumos);
                    AdjuntarEmbeddings(resultadoClasificacion, RamasClasificacion.Gpt);

                    if (resultadoClasificacion.RateLimitExcedido)
                    {
                        MarcarFinActividad(
                            "Clasificar",
                            "Failed",
                            "Rate limit 429: clasificación pospuesta");

                        const string mensajeReintento =
                            "Clasificación pospuesta: cuota de Azure OpenAI agotada (429). Reintentar más tarde.";

                        logger.LogWarning(
                            "Clasificación pospuesta por rate limit (429). Documento marcado PENDIENTE_REINTENTO.");

                        salida.DetalleEjecucion.Clasificacion = resultadoClasificacion;
                        salida.Resultado.Estado = "PENDIENTE_REINTENTO";
                        salida.Resultado.MensajeError = mensajeReintento;
                        salida.Resultado.EstadoCalidad = "ERROR";
                        salida.Resultado.ConfianzaGlobal = 0;
                        salida.Resultado.ConfianzaClasificacion = 0;

                        FinalizarSeguimiento("PendienteReintento", mensajeReintento);

                        // Decisión AB#100178: PENDIENTE_REINTENTO no se persiste. Es un estado
                        // transitorio de rate limit y el cliente reenvía la misma petición;
                        // persistir aquí generaría una fila por cada reintento.
                        return salida;
                    }

                    if (resultadoClasificacion.SinContenido)
                    {
                        // AB#100880: documento vacio de verdad -> SIN_CONTENIDO_DOCUMENTO; fallo al
                        // obtener el texto -> ERROR, o PENDIENTE_REINTENTO si la causa es transitoria.
                        var cierre = ResolverCierreSinContenido(resultadoClasificacion.CausaSinContenido);
                        var mensajeSinContenido = cierre.Mensaje
                            ?? "Sin contenido del documento: no se puede clasificar ni generar resumen.";

                        MarcarFinActividad("Clasificar", "Failed", mensajeSinContenido);

                        logger.LogWarning(
                            "Clasificacion abortada sin texto del documento. Estado={Estado}, Causa={Causa}",
                            cierre.Estado,
                            (resultadoClasificacion.CausaSinContenido ?? causaSinMarkdown)?.Describir() ?? "no informada");

                        salida.DetalleEjecucion.Clasificacion = resultadoClasificacion;
                        salida.Resultado.Estado = cierre.Estado;
                        salida.Resultado.MensajeError = mensajeSinContenido;
                        salida.Resultado.MotivoError = cierre.Motivo;
                        salida.Resultado.EstadoCalidad = "ERROR";
                        salida.Resultado.ConfianzaGlobal = 0;
                        salida.Resultado.ConfianzaClasificacion = 0;

                        // AB#100180: se persiste (mismo criterio que la guarda de prompt AB#100027).
                        // Tambien en PENDIENTE_REINTENTO: aqui el cliente no reenvia solo, como en el
                        // 429, y la ejecucion debe seguir visible en el Monitor (AB#100880).
                        await EjecutarPasoNegocioSinResultado(
                            "Persistir",
                            () => context.CallActivityAsync(
                                "PersistirActivity",
                                new PersistirInput { Salida = salida, SubmittedBy = submittedByEjecucion }));

                        FinalizarSeguimiento(cierre.EstadoSeguimiento, mensajeSinContenido);
                        return salida;
                    }

                    var mensajeClasificacion = resultadoClasificacion.FallbackLLM
                        ? $"Fallback Azure OpenAI activado ({resultadoClasificacion.FallbackRazon ?? "sin razon informada"})"
                        : (!string.IsNullOrWhiteSpace(resultadoClasificacion.FallbackRazon)
                            && resultadoClasificacion.FallbackRazon.StartsWith("fallback_attempt_failed:", StringComparison.OrdinalIgnoreCase)
                            ? $"Fallback Azure OpenAI intentado pero no aplicado ({resultadoClasificacion.FallbackRazon})"
                            : null);

                    MarcarFinActividad(
                        "Clasificar",
                        "Completed",
                        mensajeClasificacion,
                        resultadoClasificacion.FallbackLLM,
                        resultadoClasificacion.FallbackRazon);
                }
                catch (Exception ex)
                {
                    MarcarFinActividad("Clasificar", "Failed", ex.Message);

                    // Si la clasificación falló porque no se pudo identificar la tipología,
                    // terminar el proceso ahí sin intentar extraer ni validar
                    if (ex.Message.Contains("No se ha podido identificar la tipologia"))
                    {
                        const string mensajeTipologiaNoIdentificada = "no clasificable: no se ha podido identificar la tipologia del documento";

                        logger.LogWarning(
                            "Clasificación falló: no se pudo identificar la tipología. Terminando procesamiento.");

                        salida.DetalleEjecucion.Clasificacion = new ResultadoClasificacion
                        {
                            // El fallo de la actividad solo trae el mensaje, no el deployment, y el
                            // orquestador no puede leer el registro de modelos (E/S): no consta.
                            Modelo = string.Empty,
                            Confianza = 0,
                            ConfianzaDI = 0,
                            ConfianzaGPT = 0,
                            ProveedorClasif = "GPT4oMini",
                            FallbackLLM = true,
                            FallbackRazon = "fallback_unclassified",
                            TipologiaDetectada = "Desconocido"
                        };
                        AdjuntarEmbeddings(salida.DetalleEjecucion.Clasificacion, RamasClasificacion.Gpt);
                        salida.DetalleEjecucion.MotivoErrorTipologia = mensajeTipologiaNoIdentificada;
                        RegistrarModeloLlm(salida.DetalleEjecucion.Clasificacion.Modelo);

                        salida.Resultado.Estado = "NO_CLASIFICADO";
                        salida.Resultado.MensajeError = mensajeTipologiaNoIdentificada;
                        salida.Resultado.ConfianzaGlobal = 0;
                        salida.Resultado.EstadoCalidad = "ERROR";
                        salida.Resultado.ConfianzaClasificacion = 0;
                        salida.Resultado.ConfianzaExtraccion = 0;
                        salida.Resultado.ConfianzaValidacion = 0;
                        salida.DetalleEjecucion.Postproceso.Inconsistencias.Add(
                            $"Error: {mensajeTipologiaNoIdentificada}");

                        FinalizarSeguimiento("Failed", mensajeTipologiaNoIdentificada);
                        return salida;
                    }

                    throw;
                }
            }

            // El clasificador DI/CU trae su propio texto: entra en la cache solo si no habia nada
            // -la cache la sigue gobernando AdoptarMarkdown- y se persiste con la misma regla que
            // el de Layout AUNQUE no llegue a entrar en la cache (AB#100253, AB#100252). Con
            // markdown del llamante la cache ya esta ocupada y ese texto no se persiste (regla 5),
            // asi que encadenar la escritura a la adopcion dejaba la fila del SHA256 sin markdown.
            if (!string.IsNullOrWhiteSpace(resultadoClasificacion.ContentExtraido))
            {
                var paginasClasificador = resultadoClasificacion.PagesProcessed > 0
                    ? resultadoClasificacion.PagesProcessed
                    : salida.DetalleEjecucion.PaginasIncluidas;

                var markdownClasificador = new ResultadoMarkdown
                {
                    Markdown = resultadoClasificacion.ContentExtraido,
                    Paginas = paginasClasificador,
                    Completo = paginasClasificador > 0
                        && salida.Identificacion.Paginas > 0
                        && paginasClasificador >= salida.Identificacion.Paginas,
                    Fuente = FuenteMarkdown.Clasificador
                };

                if (markdownEjecucion is null && AdoptarMarkdown(markdownClasificador, "Clasificacion"))
                {
                    logger.LogInformation(
                        "Markdown del clasificador propagado ({Len} chars, {Paginas} paginas)",
                        resultadoClasificacion.ContentExtraido.Length,
                        paginasClasificador);
                }

                await PersistirMarkdownAportadoAsync(markdownClasificador);
            }
            if (resultadoClasificacion.FallbackLLM)
            {
                RegistrarModeloLlm(resultadoClasificacion.Modelo);
            }
            resultadoClasificacion.ContentExtraido = null; // limpiar: no exponer en respuesta

            salida.DetalleEjecucion.Clasificacion = resultadoClasificacion;

            // Propagar el TDN2 elegido en Phase 2 (aunque no exista tipología publicada que lo
            // mapee) para que PersistirActivity lo guarde en Documentos.Tdn2 y en el contrato.
            if (!string.IsNullOrWhiteSpace(resultadoClasificacion.Tdn2Detectado))
            {
                salida.Identificacion.Tdn2 = resultadoClasificacion.Tdn2Detectado;
            }

            if (resultadoClasificacion.ClasificacionParcial)
            {
                var tipologiaParcial = resultadoClasificacion.TipologiaDetectada ?? string.Empty;
                var esTipologiaVirtual = string.Equals(
                    resultadoClasificacion.FallbackRazon,
                    "Tipologia Virtual",
                    StringComparison.OrdinalIgnoreCase);
                var esTdn1ExtraidoDePropuesta = string.Equals(
                    resultadoClasificacion.FallbackRazon,
                    "tdn1_extraido_de_propuesta",
                    StringComparison.OrdinalIgnoreCase);
                var esGlobalFallbackFinal = string.Equals(
                    resultadoClasificacion.FallbackRazon,
                    "global_fallback_final",
                    StringComparison.OrdinalIgnoreCase);
                var esGlobalFallbackBajaConfianza = string.Equals(
                    resultadoClasificacion.FallbackRazon,
                    "global_fallback_baja_confianza",
                    StringComparison.OrdinalIgnoreCase);
                var esFase2SinTdn2Parseable = string.Equals(
                    resultadoClasificacion.FallbackRazon,
                    GptHierarchicalClassificationParser.Phase2ParsingErrorReason,
                    StringComparison.OrdinalIgnoreCase);
                var esVirtual = string.IsNullOrWhiteSpace(tipologiaParcial)
                    || string.Equals(tipologiaParcial, "Desconocido", StringComparison.OrdinalIgnoreCase)
                    || esTipologiaVirtual
                    || esTdn1ExtraidoDePropuesta
                    || esGlobalFallbackFinal
                    || esGlobalFallbackBajaConfianza
                    || esFase2SinTdn2Parseable;

                if (esVirtual)
                {
                    // Tipología virtual: GPT identificó familia TDN1 pero no puede mapearla al catálogo,
                    // o se extrajo TDN1 de propuesta sin código de catálogo completo.
                    // El pipeline se detiene aquí y persiste, con PropuestaTipologia accesible en la salida.
                    // Estado=OK, o BAJA_CONFIANZA_CLASIFICACION si la confianza no alcanza el umbral
                    // (instrucciones ?? proveedor ?? 0.6; no hay tipología de catálogo) (AB#101435).
                    salida.Identificacion.Tipologia = tipologiaParcial;
                    salida.Identificacion.TipologiaFamilia = tipologiaParcial;

                    // Familia informada por la clasificación: los modelos que escriben el TDN2 en propuesta
                    // dejarían Tdn1 = Tdn2 si se derivara de la tipología virtual.
                    if (!string.IsNullOrWhiteSpace(resultadoClasificacion.Tdn1Detectado))
                    {
                        salida.Identificacion.Tdn1 = resultadoClasificacion.Tdn1Detectado;
                    }
                    // Asignar Tdn1 si hay código válido (para todos los casos virtuales)
                    else if (!string.IsNullOrWhiteSpace(tipologiaParcial)
                        && !string.Equals(tipologiaParcial, "Desconocido", StringComparison.OrdinalIgnoreCase))
                    {
                        salida.Identificacion.Tdn1 = tipologiaParcial;
                    }

                    salida.Identificacion.TipologiaVersion = string.Empty;
                    salida.Identificacion.TipologiaNombre = resultadoClasificacion.PropuestaTipologia ?? string.Empty;
                    salida.Identificacion.PropuestaTipologia = resultadoClasificacion.PropuestaTipologia;
                    salida.DetalleEjecucion.RunTipologia = tipologiaParcial;

                    salida.DetalleEjecucion.Extraccion = new ResultadoExtraccion
                    {
                        Modelo = "skipped",
                        LayoutEnabled = false,
                        FallbackUsado = false,
                        FallbackRazon = null,
                        ConfianzaExtraccion = 0,
                        ProveedorExtrac = "none",
                        ConfianzaPorCampo = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase),
                        CamposConDuda = new List<string>(),
                        TiemposMs = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
                    };

                    salida.DatosExtraidos = new Dictionary<string, object>();

                    // Propagar ResumenCombinado de clasificación a DatosExtraidos si existe
                    if (!string.IsNullOrWhiteSpace(resultadoClasificacion.ResumenCombinado))
                    {
                        salida.DatosExtraidos["Resumen"] = resultadoClasificacion.ResumenCombinado;
                        logger.LogInformation(
                            "ResumenCombinado de clasificación propagado a DatosExtraidos para tipología virtual");
                    }

                    var mensajeNormalizacion = esFase2SinTdn2Parseable
                        ? $"Tipología parcial TDN1: Phase 2 no devolvió TDN2 parseable para familia '{tipologiaParcial}'. Pipeline detenido."
                        : esTdn1ExtraidoDePropuesta
                        ? $"Tipología parcial TDN1: se extrajo código '{tipologiaParcial}' de propuesta. Pipeline detenido sin clasificación TDN2."
                        : esGlobalFallbackFinal
                        ? $"Tipología parcial TDN1: GlobalFallback identificó familia '{tipologiaParcial}' sin TDN2. Pipeline detenido."
                        : esGlobalFallbackBajaConfianza
                        ? $"Tipología parcial TDN1: GlobalFallback identificó familia '{tipologiaParcial}' con confianza baja. Pipeline detenido."
                        : "Tipología virtual TDN1: GPT no resolvió código de catálogo. Pipeline detenido con PropuestaTipologia.";

                    salida.DetalleEjecucion.Postproceso = new InformacionPostproceso
                    {
                        Normalizaciones = new List<string>
                        {
                            mensajeNormalizacion
                        },
                        Validaciones = new List<string>(),
                        Inconsistencias = new List<string>(),
                        ConfianzaValidacion = 1.0
                    };

                    // Conservar el markdown ya extraido (paso 2.8 / normalizacion) para que
                    // PersistirActivity lo comprima en Documentos.NormalizacionMarkdownCompressed,
                    // igual que en la ruta normal de ClassificationOnly. Sale por PublicarMarkdown
                    // como el resto: la cache de la ejecucion es el unico portador del texto y de
                    // su cobertura, asi que ese par no se puede desacoplar editando este punto
                    // (AB#100252). Aqui el prompt y la extraccion estan omitidos y la cobertura ya
                    // no puede avanzar: publica exactamente lo mismo que la asignacion directa.
                    PublicarMarkdown(salida.DetalleEjecucion.Postproceso);

                    var motivoOmision = esFase2SinTdn2Parseable
                        ? $"Tipología parcial TDN1 sin TDN2 parseable: {tipologiaParcial}"
                        : esTdn1ExtraidoDePropuesta
                        ? $"Tipología parcial TDN1: {tipologiaParcial}"
                        : esGlobalFallbackFinal
                        ? $"GlobalFallback TDN1: {tipologiaParcial}"
                        : esGlobalFallbackBajaConfianza
                        ? $"GlobalFallback TDN1 baja confianza: {tipologiaParcial}"
                        : "Tipología virtual: sin código de catálogo";

                    MarcarActividadOmitida("ResolverTipologia", motivoOmision);
                    MarcarActividadOmitida("Extraer", motivoOmision);
                    MarcarActividadOmitida("Prompt", motivoOmision);
                    MarcarActividadOmitida("Validar", motivoOmision);
                    MarcarActividadOmitida("ObtenerActivo", motivoOmision);
                    MarcarActividadOmitida("Integrar", motivoOmision);
                    MarcarActividadOmitida("SubirGDC", motivoOmision);

                    var confidenceCfgVirtual = new ConfidenceConfig();
                    var umbralBajaConfianzaVirtual = entrada.Instrucciones.Classification.Umbral
                        ?? resultadoClasificacion.UmbralFallbackAplicado
                        ?? 0.6;
                    var esBajaConfianzaVirtual = resultadoClasificacion.Confianza < umbralBajaConfianzaVirtual;
                    if (esBajaConfianzaVirtual)
                    {
                        logger.LogWarning(
                            "Confianza de clasificacion baja en tipologia virtual: {Confianza} (umbral: {Umbral})",
                            resultadoClasificacion.Confianza,
                            umbralBajaConfianzaVirtual);
                    }

                    salida.Resultado.Estado = esBajaConfianzaVirtual ? "BAJA_CONFIANZA_CLASIFICACION" : "OK";
                    salida.Resultado.ConfianzaGlobal = RedondearSalida(
                        ConfidenceCalculator.Global(resultadoClasificacion.Confianza, null, 1.0));
                    salida.Resultado.EstadoCalidad = ConfidenceCalculator.EstadoCalidad(
                        salida.Resultado.ConfianzaGlobal,
                        confidenceCfgVirtual);
                    salida.Resultado.ConfianzaClasificacion = RedondearSalida(resultadoClasificacion.Confianza);
                    salida.Resultado.ConfianzaExtraccion = 0;
                    salida.Resultado.ConfianzaValidacion = 1.0;

                    await EjecutarPasoNegocioSinResultado(
                        "Persistir",
                        () => context.CallActivityAsync(
                            "PersistirActivity",
                            new PersistirInput { Salida = salida, SubmittedBy = submittedByEjecucion }));

                    var mensajeFinal = esFase2SinTdn2Parseable
                        ? $"Tipología parcial TDN1: '{tipologiaParcial}' sin TDN2 parseable en Phase 2"
                        : esTdn1ExtraidoDePropuesta
                        ? $"Tipología parcial TDN1: '{tipologiaParcial}' extraído de propuesta, sin TDN2"
                        : esGlobalFallbackFinal
                        ? $"Tipología parcial TDN1: GlobalFallback identificó '{tipologiaParcial}' sin TDN2"
                        : esGlobalFallbackBajaConfianza
                        ? $"Tipología parcial TDN1: GlobalFallback identificó '{tipologiaParcial}' con confianza baja"
                        : "Tipología virtual TDN1: propuesta sin código de catálogo";

                    FinalizarSeguimiento(
                        "Completed",
                        esBajaConfianzaVirtual ? $"{mensajeFinal}. Clasificación por debajo de umbral" : mensajeFinal);
                    return salida;
                }

                // Clasificación parcial con código TDN1 conocido: asignar Tdn1 y continuar pipeline.
                // nivelClasificacion=TDN1 no implica ClassificationOnly; el pipeline sigue normalmente.
                salida.Identificacion.Tdn1 = tipologiaParcial;
            }

            var tipologiaEntrada = resultadoClasificacion.TipologiaDetectada ?? "Desconocida";

            // Salidas tempranas sin tipología resuelta: la petición puede pedir igualmente prompt
            // ad-hoc o resumen por defecto. Se ejecuta con el markdown que haya dejado el Paso 2.8.
            // El estado sigue siendo NO_CLASIFICADO: no se está clasificando, se responde a lo pedido.
            async Task EjecutarPromptEnSalidaTempranaAsync()
            {
                var forzarResumen = entrada.Instrucciones.ForzarResumenPorDefecto
                    && !salida.DatosExtraidos.ContainsKey("Resumen");

                if (entrada.Instrucciones.Prompt is null && !forzarResumen)
                {
                    return;
                }

                var markdownDisponible = datosNormalizados.TryGetValue("Markdown", out var markdownSalidaTempranaObj)
                    && markdownSalidaTempranaObj is string markdownSalidaTemprana
                    && !string.IsNullOrWhiteSpace(markdownSalidaTemprana)
                    ? markdownSalidaTemprana
                    : null;

                // La actividad "Prompt" solo se registra en el seguimiento en el camino normal
                // (Paso 4.5). En una salida temprana aún no existe: sin este alta, ObtenerTraza("Prompt")
                // lanzaría por no encontrar coincidencia y EjecutarPromptLibreAsync nunca llegaria a invocar PromptActivity.
                if (!seguimiento.Actividades.Any(a => string.Equals(a.Nombre, "Prompt", StringComparison.Ordinal)))
                {
                    seguimiento.ActividadesTotales++;
                    seguimiento.Actividades.Add(new TrazaActividad { Nombre = "Prompt", Estado = "Pending" });
                }

                try
                {
                    await EjecutarPromptLibreAsync(
                        // Un prompt ad hoc lee el documento entero; un resumen por defecto se
                        // conforma con el recorte de clasificacion (regla 6, AB#100245).
                        entrada.Instrucciones.Prompt is not null
                            ? NecesidadMarkdown.Completo()
                            : NecesidadMarkdown.Paginas(maxPaginasClasificacion),
                        markdownDisponible,
                        new Dictionary<string, object>(),
                        resultadoClasificacion.ResultadoPromptCombinado,
                        resultadoClasificacion.ResumenCombinado,
                        forzarResumen);
                }
                catch (Exception exPromptSalidaTemprana)
                {
                    logger.LogWarning(
                        exPromptSalidaTemprana,
                        "No se pudo ejecutar el prompt en salida temprana sin tipología resuelta. Se continúa con el cierre de la ejecución.");
                }
            }

            ResolvedTipologia tipologiaResuelta;
            var esNivelTdn1 =
                string.Equals(
                    entrada.Instrucciones.Classification.NivelClasificacion,
                    ClassificationLevelResolver.LevelTdn1,
                    StringComparison.OrdinalIgnoreCase);
            var omitirResolucionTipologiaPorTdn1ClasificacionOnly =
                esNivelTdn1 &&
                (!string.IsNullOrWhiteSpace(salida.Identificacion.Tdn1)
                    || !string.IsNullOrWhiteSpace(resultadoClasificacion.TipologiaDetectada));

            if (omitirResolucionTipologiaPorTdn1ClasificacionOnly)
            {
                if (string.IsNullOrWhiteSpace(salida.Identificacion.Tdn1))
                {
                    salida.Identificacion.Tdn1 = resultadoClasificacion.TipologiaDetectada;
                }

                var tdn1Value = string.IsNullOrWhiteSpace(salida.Identificacion.Tdn1)
                    ? "Desconocido"
                    : salida.Identificacion.Tdn1;

                tipologiaResuelta = new ResolvedTipologia(
                    RequestedValue: tdn1Value,
                    TipologiaId: tdn1Value,
                    Version: "N/A",
                    TechnicalKey: tdn1Value,
                    IsDefault: true,
                    SkipGDCUpload: true,
                    PromptEnabled: false,
                    ExtractionEnabled: false,
                    ConfidenceConfig: new ConfidenceConfig(),
                    ExtractionProvider: string.Empty,
                    AssetResolverEnabled: false,
                    PromptHasDefinition: false);

                logger.LogInformation(
                    "Nivel TDN1: se usa familia TDN1 '{Tdn1}' como tipología virtual sin resolver tipología técnica.",
                    tdn1Value);
            }
            else
            {

                try
                {
                    tipologiaResuelta = await context.CallActivityAsync<ResolvedTipologia>(
                        "ResolverTipologiaActivity",
                        tipologiaEntrada);
                }
                catch (Exception ex) when (
                    ex is KeyNotFoundException ||
                    ex.InnerException is KeyNotFoundException ||
                    ex is TaskFailedException && ex.Message.Contains("No existe la tipologia"))
                {
                    const string mensajeTipologiaNoIdentificada = "no clasificable: no se ha podido identificar la tipologia del documento";

                    logger.LogWarning(
                        ex,
                        "La clasificación devolvió una tipología no resoluble: {TipologiaDetectada}",
                        tipologiaEntrada);

                    salida.DetalleEjecucion.RunTipologia = tipologiaEntrada;
                    salida.DetalleEjecucion.MotivoErrorTipologia = ex.Message;
                    salida.Resultado.Estado = "NO_CLASIFICADO";
                    salida.Resultado.MensajeError = mensajeTipologiaNoIdentificada;
                    salida.Resultado.ConfianzaGlobal = 0;
                    salida.Resultado.EstadoCalidad = "ERROR";
                    salida.Resultado.ConfianzaClasificacion = RedondearSalida(resultadoClasificacion.Confianza);
                    salida.Resultado.ConfianzaExtraccion = 0;
                    salida.Resultado.ConfianzaValidacion = 0;
                    salida.DetalleEjecucion.Postproceso.Inconsistencias.Add($"Error: {mensajeTipologiaNoIdentificada}");

                    await EjecutarPromptEnSalidaTempranaAsync();

                    // AB#100178: toda salida temprana se persiste (antes solo SIN_CONTENIDO_DOCUMENTO;
                    // las NO_CLASIFICADO desaparecían de DocumentoEjecuciones y del monitor).
                    await EjecutarPasoNegocioSinResultado(
                        "Persistir",
                        () => context.CallActivityAsync(
                            "PersistirActivity",
                            new PersistirInput { Salida = salida, SubmittedBy = submittedByEjecucion }));

                    FinalizarSeguimiento("Failed", mensajeTipologiaNoIdentificada);
                    return salida;
                }
            }

            var esTipologiaNoClasificable = string.Equals(tipologiaResuelta.TechnicalKey, "Desconocido", StringComparison.OrdinalIgnoreCase)
                || string.Equals(tipologiaResuelta.TipologiaId, "Desconocido", StringComparison.OrdinalIgnoreCase)
                || string.Equals(tipologiaResuelta.RequestedValue, "Desconocido", StringComparison.OrdinalIgnoreCase);

            if (esTipologiaNoClasificable)
            {
                const string mensajeTipologiaNoIdentificada = "no clasificable: tipologia desconocida";

                salida.DetalleEjecucion.RunTipologia = tipologiaResuelta.TechnicalKey;
                salida.DetalleEjecucion.MotivoErrorTipologia = mensajeTipologiaNoIdentificada;
                salida.DetalleEjecucion.Postproceso = new InformacionPostproceso
                {
                    Normalizaciones = new List<string>(),
                    Markdown = null,
                    Validaciones = new List<string>(),
                    Inconsistencias = new List<string> { $"Error: {mensajeTipologiaNoIdentificada}" }
                };

                salida.Identificacion.Tipologia = tipologiaResuelta.TechnicalKey;
                salida.Identificacion.TipologiaFamilia = tipologiaResuelta.TipologiaId;
                salida.Identificacion.TipologiaVersion = tipologiaResuelta.Version;
                salida.Resultado.Estado = "NO_CLASIFICADO";
                salida.Resultado.MensajeError = mensajeTipologiaNoIdentificada;
                salida.Resultado.ConfianzaGlobal = 0;
                salida.Resultado.EstadoCalidad = "ERROR";
                salida.Resultado.ConfianzaClasificacion = RedondearSalida(resultadoClasificacion.Confianza);
                salida.Resultado.ConfianzaExtraccion = 0;
                salida.Resultado.ConfianzaValidacion = 0;

                await EjecutarPromptEnSalidaTempranaAsync();

                // AB#100178: toda salida temprana se persiste (antes solo SIN_CONTENIDO_DOCUMENTO;
                // las NO_CLASIFICADO desaparecían de DocumentoEjecuciones y del monitor).
                await EjecutarPasoNegocioSinResultado(
                    "Persistir",
                    () => context.CallActivityAsync(
                        "PersistirActivity",
                        new PersistirInput { Salida = salida, SubmittedBy = submittedByEjecucion }));

                FinalizarSeguimiento("Completed", mensajeTipologiaNoIdentificada);
                return salida;
            }

            salida.Identificacion.Tipologia = tipologiaResuelta.TechnicalKey;
            salida.Identificacion.TipologiaFamilia = tipologiaResuelta.TipologiaId;
            salida.Identificacion.TipologiaVersion = tipologiaResuelta.Version;
            salida.Identificacion.TipologiaNombre = tipologiaResuelta.TipologiaNombre;

            // TDN de la tipología resuelta de catálogo. Los caminos parciales (Tdn1) y el
            // Tdn2Detectado de Fase 2 (Tdn2) tienen precedencia si ya los informaron.
            if (string.IsNullOrWhiteSpace(salida.Identificacion.Tdn1)
                && !string.IsNullOrWhiteSpace(tipologiaResuelta.Tdn1))
            {
                salida.Identificacion.Tdn1 = tipologiaResuelta.Tdn1;
            }

            if (string.IsNullOrWhiteSpace(salida.Identificacion.Tdn2)
                && !string.IsNullOrWhiteSpace(tipologiaResuelta.Tdn2))
            {
                salida.Identificacion.Tdn2 = tipologiaResuelta.Tdn2;
            }

            salida.DetalleEjecucion.RunTipologia = tipologiaResuelta.TechnicalKey;
            var promptActivoEnPeticion = (tipologiaResuelta.PromptEnabled && tipologiaResuelta.PromptHasDefinition)
                || entrada.Instrucciones.Prompt != null;
            var resumenCombinadoClasificacion = resultadoClasificacion.ResumenCombinado;
            if (!string.IsNullOrWhiteSpace(resumenCombinadoClasificacion))
            {
                AplicarResumenCombinado(resumenCombinadoClasificacion, marcarResumenParcial: true);
            }

            var forzarResumenDedicado = (entrada.Instrucciones.ForzarResumenPorDefecto || esNivelTdn1) &&
                !salida.DatosExtraidos.ContainsKey("Resumen");

            if (promptActivoEnPeticion || forzarResumenDedicado)
            {
                seguimiento.ActividadesTotales++;
                seguimiento.Actividades.Add(new TrazaActividad { Nombre = "Prompt", Estado = "Pending" });
            }

            var resultadoPromptCombinadoClasificacion = entrada.Instrucciones.Prompt != null
                ? resultadoClasificacion.ResultadoPromptCombinado
                : null;

            // Verificar umbral de confianza: instrucciones ?? tipología ?? config servidor
            var umbralBajaConfianza = entrada.Instrucciones.Classification.Umbral
                ?? tipologiaResuelta.ConfidenceConfig?.ClasifUmbralFallback
                ?? resultadoClasificacion.UmbralFallbackAplicado
                ?? 0.6;

            if (resultadoClasificacion.Confianza < umbralBajaConfianza)
            {
                salida.Resultado.Estado = "BAJA_CONFIANZA_CLASIFICACION";
                logger.LogWarning($"Confianza de clasificacion baja: {resultadoClasificacion.Confianza} (umbral: {umbralBajaConfianza})");

                FinalizarSeguimiento("Completed", "Clasificación por debajo de umbral");
                return salida;
            }

            if (entrada.Instrucciones.ClassificationOnly)
            {
                logger.LogInformation("ClassificationOnly activo. Se omiten extracción, prompt, validación y asset resolver.");
                var classificationOnlyTdn1SoloFamilia = esNivelTdn1;

                salida.DetalleEjecucion.Extraccion = new ResultadoExtraccion
                {
                    Modelo = "skipped",
                    LayoutEnabled = false,
                    FallbackUsado = false,
                    FallbackRazon = null,
                    ConfianzaExtraccion = 0,
                    ProveedorExtrac = "none",
                    ConfianzaPorCampo = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase),
                    CamposConDuda = new List<string>(),
                    TiemposMs = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
                };

                salida.DatosExtraidos = new Dictionary<string, object>();
                AplicarResumenCombinado(resumenCombinadoClasificacion, marcarResumenParcial: true);
                salida.DetalleEjecucion.Postproceso = new InformacionPostproceso
                {
                    Normalizaciones = new List<string>
                    {
                        "ClassificationOnly activo: extracción, prompt, validación y asset resolver omitidos"
                    },
                    Validaciones = new List<string>(),
                    Inconsistencias = new List<string>(),
                    ConfianzaValidacion = 1.0
                };

                // El texto publicado y la cobertura publicada salen del mismo sitio (AB#100252).
                PublicarMarkdown(salida.DetalleEjecucion.Postproceso);
                var markdownClasificacion = salida.DetalleEjecucion.Postproceso.Markdown;

                var forzarResumenDedicadoClassificationOnly =
                    (entrada.Instrucciones.ForzarResumenPorDefecto || classificationOnlyTdn1SoloFamilia) &&
                    !salida.DatosExtraidos.ContainsKey("Resumen");

                if (forzarResumenDedicadoClassificationOnly && string.IsNullOrWhiteSpace(markdownClasificacion))
                {
                    // Regla 6 (AB#100245): el resumen forzado va con el recorte, igual que la
                    // clasificacion. Solo sube a documento completo si la propia peticion trae un
                    // prompt, que si lo necesita entero. Si ya hay un completo en cache, Cubre lo
                    // devuelve tal cual, sin recortarlo y sin pagar otra llamada.
                    var necesidadResumen = promptActivoEnPeticion
                        ? NecesidadMarkdown.Completo()
                        : NecesidadMarkdown.Paginas(maxPaginasClasificacion);
                    await AsegurarMarkdownAsync(necesidadResumen, "LayoutResumenClassificationOnly");
                    PublicarMarkdown(salida.DetalleEjecucion.Postproceso);
                    markdownClasificacion = salida.DetalleEjecucion.Postproceso.Markdown;
                }

                if (promptActivoEnPeticion || forzarResumenDedicadoClassificationOnly)
                {
                    logger.LogInformation("ClassificationOnly activo con prompt habilitado. Ejecutando PromptActivity.");
                    await EjecutarPromptLibreAsync(
                        // Con prompt activo se necesita el documento entero; el resumen forzado
                        // sigue con el recorte de clasificacion (regla 6, AB#100245).
                        promptActivoEnPeticion
                            ? NecesidadMarkdown.Completo()
                            : NecesidadMarkdown.Paginas(maxPaginasClasificacion),
                        markdownClasificacion,
                        salida.DatosExtraidos,
                        resultadoPromptCombinadoClasificacion,
                        resumenCombinadoClasificacion,
                        forzarResumenDedicadoClassificationOnly);

                    // El prompt puede haber subido la cobertura (recorte -> documento entero): se
                    // vuelve a publicar para que el texto devuelto y su cobertura sigan siendo los
                    // mismos que se persisten (AB#100252).
                    PublicarMarkdown(salida.DetalleEjecucion.Postproceso);
                }

                MarcarActividadOmitida("Extraer", "ClassificationOnly activo");
                MarcarActividadOmitida("Validar", "ClassificationOnly activo");
                MarcarActividadOmitida("ObtenerActivo", "ClassificationOnly activo");

                if (classificationOnlyTdn1SoloFamilia)
                {
                    // En clasificación TDN1 solo-familia no existe tipología técnica completa para integraciones/GDC.
                    // Se limita el flujo a clasificación + resumen + persistencia.
                    MarcarActividadOmitida("Integrar", "ClassificationOnly TDN1: solo familia");
                    MarcarActividadOmitida("SubirGDC", "ClassificationOnly TDN1: solo familia");
                    salida.DetalleEjecucion.Integracion = new ResultadoIntegracion
                    {
                        Tipologia = salida.Identificacion.Tipologia,
                        Estado = "OK",
                        Mensaje = "ClassificationOnly TDN1: integración omitida",
                        Timestamp = context.CurrentUtcDateTime,
                        DatosOriginales = new Dictionary<string, object>(),
                        DatosFinales = new Dictionary<string, object>(),
                        IdActivoEntrada = null,
                        IdActivoResuelto = null,
                        IdActivoCambiado = false
                    };
                    salida.DetalleEjecucion.GDC = new ResultadoGDC
                    {
                        Exitoso = true,
                        Mensaje = "Skipped"
                    };
                }
                else
                {

                    var ejecutarIntegracionClasificacion =
                        entrada.Instrucciones.ExecuteIntegrarWhenClassificationOnly == true &&
                        !string.IsNullOrWhiteSpace(entrada.Trazabilidad.IdActivo);

                    if (ejecutarIntegracionClasificacion)
                    {
                        logger.LogInformation("ClassificationOnly activo con integración habilitada. Ejecutando Integrar.");

                        var resultadoIntegracionClasificacion = await EjecutarPasoNegocio(
                            "Integrar",
                            () => context.CallActivityAsync<DocumentIA.Core.Models.ResultadoIntegracion>(
                                "IntegrarActivity",
                                new DocumentIA.Core.Models.IntegrarInput
                                {
                                    Tipologia = salida.Identificacion.Tipologia,
                                    DocumentoId = salida.Identificacion.Guid,
                                    DatosExtraidos = new Dictionary<string, object>(),
                                    IdActivo = entrada.Trazabilidad.IdActivo,
                                    Metadata = new Dictionary<string, object>
                                    {
                                        ["correlationId"] = entrada.Trazabilidad.CorrelationId,
                                        ["submittedBy"] = entrada.Trazabilidad.SubmittedBy
                                    }
                                }));

                        salida.DetalleEjecucion.Integracion = resultadoIntegracionClasificacion;
                        salida.Integridad.IdActivoEntrada = resultadoIntegracionClasificacion.IdActivoEntrada;
                        salida.Integridad.IdActivo = resultadoIntegracionClasificacion.IdActivoResuelto ?? entrada.Trazabilidad.IdActivo;
                        salida.Integridad.IdActivoCambiado = resultadoIntegracionClasificacion.IdActivoCambiado;
                    }
                    else
                    {
                        var mensajeIntegracion = entrada.Instrucciones.ExecuteIntegrarWhenClassificationOnly == true
                            ? "ClassificationOnly sin IdActivo"
                            : "ClassificationOnly activo";

                        MarcarActividadOmitida("Integrar", mensajeIntegracion);
                        salida.DetalleEjecucion.Integracion = new ResultadoIntegracion
                        {
                            Tipologia = salida.Identificacion.Tipologia,
                            Estado = "OK",
                            Mensaje = mensajeIntegracion,
                            Timestamp = context.CurrentUtcDateTime,
                            DatosOriginales = new Dictionary<string, object>(),
                            DatosFinales = new Dictionary<string, object>(),
                            IdActivoEntrada = string.IsNullOrWhiteSpace(entrada.Trazabilidad.IdActivo)
                                ? null
                                : entrada.Trazabilidad.IdActivo.Trim(),
                            IdActivoResuelto = string.IsNullOrWhiteSpace(entrada.Trazabilidad.IdActivo)
                                ? null
                                : entrada.Trazabilidad.IdActivo.Trim(),
                            IdActivoCambiado = false
                        };
                        salida.Integridad.IdActivoEntrada = salida.DetalleEjecucion.Integracion.IdActivoEntrada;
                        salida.Integridad.IdActivo = salida.DetalleEjecucion.Integracion.IdActivoResuelto;
                        salida.Integridad.IdActivoCambiado = false;
                    }

                    await EjecutarSubidaGdcAsync(
                        salida.Integridad.IdActivo,
                        entrada.Instrucciones.SkipGDCUpload ?? tipologiaResuelta.SkipGDCUpload);
                }

                var tipologiaNoClasificable = string.Equals(entrada.Instrucciones.ExpectedType, "Desconocido", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(tipologiaResuelta.TechnicalKey, "Desconocido", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(tipologiaResuelta.TipologiaId, "Desconocido", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(tipologiaResuelta.RequestedValue, "Desconocido", StringComparison.OrdinalIgnoreCase);

                if (tipologiaNoClasificable)
                {
                    const string mensajeTipologiaNoIdentificada = "no clasificable: tipologia desconocida";

                    salida.Resultado.Estado = "NO_CLASIFICADO";
                    salida.Resultado.MensajeError = mensajeTipologiaNoIdentificada;
                    salida.Resultado.ConfianzaGlobal = 0;
                    salida.Resultado.EstadoCalidad = "ERROR";
                    salida.Resultado.ConfianzaClasificacion = 0;
                    salida.Resultado.ConfianzaExtraccion = 0;
                    salida.Resultado.ConfianzaValidacion = 0;
                    salida.DetalleEjecucion.Postproceso.Inconsistencias.Add(mensajeTipologiaNoIdentificada);

                    // AB#100178: persistir también esta salida temprana (antes desaparecía).
                    await EjecutarPasoNegocioSinResultado(
                        "Persistir",
                        () => context.CallActivityAsync(
                            "PersistirActivity",
                            new PersistirInput { Salida = salida, SubmittedBy = submittedByEjecucion }));

                    FinalizarSeguimiento("Completed", mensajeTipologiaNoIdentificada);
                    return salida;
                }

                var confidenceCfgClassificationOnly = tipologiaResuelta.ConfidenceConfig ?? new ConfidenceConfig();
                // El estado de fallo por falta de contenido no debe ser pisado por el cierre OK.
                if (!cierrePorFaltaDeTexto)
                {
                    salida.Resultado.Estado = "OK";
                }
                salida.Resultado.ConfianzaGlobal = RedondearSalida(
                    ConfidenceCalculator.Global(resultadoClasificacion.Confianza, null, 1.0));
                salida.Resultado.EstadoCalidad = ConfidenceCalculator.EstadoCalidad(
                    salida.Resultado.ConfianzaGlobal,
                    confidenceCfgClassificationOnly);
                salida.Resultado.ConfianzaClasificacion = RedondearSalida(resultadoClasificacion.Confianza);
                salida.Resultado.ConfianzaExtraccion = 0;
                salida.Resultado.ConfianzaValidacion = 1.0;

                logger.LogInformation("Paso 8: Persistiendo resultados (classificationOnly)");
                await EjecutarPasoNegocioSinResultado(
                    "Persistir",
                    () => context.CallActivityAsync(
                        "PersistirActivity",
                        new PersistirInput { Salida = salida, SubmittedBy = submittedByEjecucion }));

                FinalizarSeguimiento("Completed", "ClassificationOnly completado");
                return salida;
            }

            // ─────────────────────────────────────────────────────────────────────────
            // Paso 3.9 — Validación del límite de páginas (tras clasificación, antes de extracción)
            // ─────────────────────────────────────────────────────────────────────────
            var maxPaginasEfectivo = tipologiaResuelta.MaxPaginasDocumento > 0
                ? tipologiaResuelta.MaxPaginasDocumento
                : _pipelineSettings.MaxPaginasDocumento;

            var paginasDocumento = salida.Identificacion.Paginas;
            var limitePaginasActivo = maxPaginasEfectivo > 0;
            var documentoSuperaLimite = limitePaginasActivo && paginasDocumento > maxPaginasEfectivo;
            var forzarSinLimite = entrada.Instrucciones.ForzarProcesadoSinLimitePaginas;

            if (documentoSuperaLimite && !forzarSinLimite)
            {
                var origenLimite = tipologiaResuelta.MaxPaginasDocumento > 0 ? "tipología" : "global";
                logger.LogWarning(
                    "Paso 3.9: Documento bloqueado por límite de páginas. Páginas={Paginas}, Límite={Limite} (origen={OrigenLimite}), Documento={Documento}",
                    paginasDocumento, maxPaginasEfectivo, origenLimite, entrada.Documento.Name);

                var mensajePaginasExcedidas =
                    $"El documento no ha sido procesado porque supera el límite de páginas configurado. " +
                    $"Páginas del documento: {paginasDocumento}. Límite configurado: {maxPaginasEfectivo}. " +
                    $"Para forzar el procesado use ForzarProcesadoSinLimitePaginas = true en la solicitud.";

                MarcarActividadOmitida("Extraer", $"Límite de páginas excedido ({paginasDocumento}/{maxPaginasEfectivo})");
                MarcarActividadOmitida("Prompt", $"Límite de páginas excedido ({paginasDocumento}/{maxPaginasEfectivo})");
                MarcarActividadOmitida("Validar", "Límite de páginas excedido");
                MarcarActividadOmitida("ObtenerActivo", "Límite de páginas excedido");
                MarcarActividadOmitida("Integrar", "Límite de páginas excedido");
                MarcarActividadOmitida("SubirGDC", "Límite de páginas excedido");

                salida.DetalleEjecucion.Extraccion = new ResultadoExtraccion
                {
                    Modelo = "skipped",
                    LayoutEnabled = false,
                    FallbackUsado = false,
                    FallbackRazon = null,
                    ConfianzaExtraccion = 0,
                    ProveedorExtrac = "none",
                    ConfianzaPorCampo = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase),
                    CamposConDuda = new List<string>(),
                    TiemposMs = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
                };
                salida.DatosExtraidos = new Dictionary<string, object>();
                salida.DetalleEjecucion.Postproceso = new InformacionPostproceso
                {
                    Normalizaciones = new List<string>(),
                    Markdown = null,
                    Validaciones = new List<string>(),
                    Inconsistencias = new List<string> { mensajePaginasExcedidas },
                    ConfianzaValidacion = 1.0
                };
                salida.DetalleEjecucion.Integracion = new ResultadoIntegracion
                {
                    Tipologia = salida.Identificacion.Tipologia,
                    Estado = "OK",
                    Mensaje = "Omitido: límite de páginas excedido",
                    Timestamp = context.CurrentUtcDateTime,
                    DatosOriginales = new Dictionary<string, object>(),
                    DatosFinales = new Dictionary<string, object>()
                };
                salida.DetalleEjecucion.GDC = new ResultadoGDC { Exitoso = true, Mensaje = "Skipped" };

                salida.Resultado.Estado = "PAGINAS_EXCEDIDAS";
                salida.Resultado.MensajeError = mensajePaginasExcedidas;
                salida.Resultado.ConfianzaGlobal = RedondearSalida(resultadoClasificacion.Confianza);
                salida.Resultado.EstadoCalidad = "REVISION";
                salida.Resultado.ConfianzaClasificacion = RedondearSalida(resultadoClasificacion.Confianza);
                salida.Resultado.ConfianzaExtraccion = 0;
                salida.Resultado.ConfianzaValidacion = 1.0;

                await EjecutarPasoNegocioSinResultado(
                    "Persistir",
                    () => context.CallActivityAsync(
                        "PersistirActivity",
                        new PersistirInput { Salida = salida, SubmittedBy = submittedByEjecucion }));

                FinalizarSeguimiento("Completed", mensajePaginasExcedidas);
                return salida;
            }

            if (forzarSinLimite && limitePaginasActivo)
            {
                logger.LogWarning(
                    "[AVISO] Límite de páginas omitido por ForzarProcesadoSinLimitePaginas=true. " +
                    "Documento: {Documento}. Páginas: {Paginas}. Límite configurado: {Limite}.",
                    entrada.Documento.Name, paginasDocumento, maxPaginasEfectivo);
            }

            // Aqui vivia la regeneracion incondicional a documento completo cuando el markdown de
            // preclasificacion venia recortado: pagaba un Layout entero aunque ningun paso
            // posterior necesitase mas que el recorte. Se retira (AB#100245): quien necesita el
            // documento completo lo declara por su cuenta (Paso 3.5 para extraccion GPT-directo,
            // prompt libre en el Paso 4.5) y el resolutor decide si hace falta llamar a Layout.

            resultadoClasificacion.Confianza = RedondearSalida(resultadoClasificacion.Confianza);
            resultadoClasificacion.ConfianzaDI = RedondearSalida(resultadoClasificacion.ConfianzaDI);
            resultadoClasificacion.ConfianzaGPT = RedondearSalida(resultadoClasificacion.ConfianzaGPT);

            ExtraccionResultado resultadoExtraccion;
            if (tipologiaResuelta.ExtractionEnabled)
            {
                // 4. Extraccion
                logger.LogInformation("Paso 4: Extrayendo datos");

                // Umbral de fallback CU→GPT: instrucciones ?? tipología ?? config servidor
                var minFieldsRatioFallback = ResolveExtractionFallbackMinFieldsRatio();
                var umbralExtracFallback = entrada.Instrucciones.Extraction.Umbral
                    ?? tipologiaResuelta.ConfidenceConfig?.ExtracUmbralFallback
                    ?? minFieldsRatioFallback;

                // Capa instrucciones para extracción:
                // - Si hay umbral específico, se usa ese valor.
                // - Si falta el específico, usa instrucciones.extraction.umbral (legado de la misma capa).
                var umbralExtracCompletitudRequest = entrada.Instrucciones.Extraction.UmbralCompletitud
                    ?? entrada.Instrucciones.Extraction.Umbral;
                var umbralExtracConfianzaRequest = entrada.Instrucciones.Extraction.UmbralConfianza
                    ?? entrada.Instrucciones.Extraction.Umbral;
                // Provider y model override: instrucciones ?? null (tipología se aplica en el proveedor)
                var providerEfectivo = string.IsNullOrWhiteSpace(entrada.Instrucciones.Extraction.Provider)
                    || entrada.Instrucciones.Extraction.Provider.Equals("auto", StringComparison.OrdinalIgnoreCase)
                    ? null
                    : entrada.Instrucciones.Extraction.Provider;

                var modelKeyEfectivo = string.IsNullOrWhiteSpace(entrada.Instrucciones.Extraction.Model)
                    || entrada.Instrucciones.Extraction.Model.Equals("auto", StringComparison.OrdinalIgnoreCase)
                    ? null
                    : entrada.Instrucciones.Extraction.Model;

                // Paso 3.5: si el proveedor es GPT-directo y no hay markdown previo de clasificación, extraerlo con DI Layout.
                // Misma precedencia que la anticipacion del Paso 2.76 (AB#100252): ambos puntos
                // comparten ResolveExtractionProviderEfectivo para no poder divergir.
                var providerParaMarkdown = ResolveExtractionProviderEfectivo(
                    entrada.Instrucciones.Extraction.Provider,
                    tipologiaResuelta.ExtractionProvider);
                // Paso 3.5: la extraccion GPT-directo lee el documento entero. Ya no se comprueba
                // si datosNormalizados trae markdown: lo que habia podia ser el recorte de
                // clasificacion, y el resolutor es quien sabe si lo que hay cubre la necesidad
                // (AB#100245). Si la anticipacion del Paso 2.76 ya lo saco, esto no llama a nada.
                if (IsGptDirectProvider(providerParaMarkdown))
                {
                    await AsegurarMarkdownAsync(NecesidadMarkdown.Completo(), "LayoutPrevioExtraccion");
                }

                resultadoExtraccion = await EjecutarPasoNegocio(
                    "Extraer",
                    () => context.CallActivityAsync<ExtraccionResultado>(
                        "ExtraerActivity",
                        new ExtraccionInput
                        {
                            Entrada = entrada,
                            Tipologia = salida.Identificacion.Tipologia,
                            DatosNormalizados = datosNormalizados,
                            UmbralFallbackEfectivo = umbralExtracFallback,
                            UmbralFallbackEfectivoCompletitud = umbralExtracCompletitudRequest,
                            UmbralFallbackEfectivoConfianza = umbralExtracConfianzaRequest,
                            ProviderEfectivo = providerEfectivo,
                            ModelKeyEfectivo = modelKeyEfectivo,
                            GenerarResumenPorDefecto = !salida.DatosExtraidos.ContainsKey("Resumen")
                        }));
                AcumularConsumos(resultadoExtraccion.Consumos);

                // El markdown que devuelve la extraccion entra en la cache y se persiste, pero su
                // cobertura se calcula, no se asume: los proveedores GPT-directo y el configurable
                // devuelven en MarkdownExtraido el mismo texto que se les paso, asi que si el Paso
                // 3.5 no consiguio el completo, lo que vuelve es el recorte. Declararlo completo lo
                // escribiria en BD como documento entero y envenenaria el SHA256 para todas las
                // ejecuciones futuras (AB#100245). Misma regla que el bloque del clasificador.
                var markdownExtraccion = resultadoExtraccion.MarkdownExtraido;
                var extraccionAportaTextoNuevo = !string.IsNullOrWhiteSpace(markdownExtraccion)
                    && !string.Equals(markdownExtraccion, markdownEjecucion?.Markdown, StringComparison.Ordinal);

                if (extraccionAportaTextoNuevo)
                {
                    var paginasExtraccion = resultadoExtraccion.Paginas;

                    var markdownDeLaExtraccion = new ResultadoMarkdown
                    {
                        Markdown = markdownExtraccion,
                        Paginas = paginasExtraccion,
                        Completo = paginasExtraccion > 0
                            && salida.Identificacion.Paginas > 0
                            && paginasExtraccion >= salida.Identificacion.Paginas,
                        Fuente = FuenteMarkdown.Extraccion
                    };

                    // La cache solo se sustituye si el aportado la mejora y no la habia ya
                    // completa; la escritura en la fila va aparte, por su propia cobertura.
                    if ((markdownEjecucion is null || !markdownEjecucion.Completo)
                        && AdoptarMarkdown(markdownDeLaExtraccion, "Extraccion"))
                    {
                        logger.LogInformation(
                            "Markdown de la extraccion propagado ({Len} chars, {Paginas} paginas, completo={Completo})",
                            markdownExtraccion!.Length,
                            paginasExtraccion,
                            markdownDeLaExtraccion.Completo);
                    }

                    await PersistirMarkdownAportadoAsync(markdownDeLaExtraccion);
                }

                if (resultadoExtraccion.FallbackUsado)
                {
                    var trazaExtraccion = ObtenerTraza("Extraer");
                    trazaExtraccion.FallbackActivado = true;
                    trazaExtraccion.FallbackRazon = resultadoExtraccion.FallbackRazon;
                    trazaExtraccion.Mensaje = $"Fallback extracción activado ({resultadoExtraccion.FallbackRazon ?? "sin razon informada"})";
                    PublicarEstado("Running", string.Empty, trazaExtraccion.Mensaje);
                }
            }
            else
            {
                logger.LogInformation("Paso 4: Extracción omitida para tipología {Tipologia} (Extraction.Enabled=false)", salida.Identificacion.Tipologia);
                MarcarInicioActividad("Extraer");
                MarcarFinActividad("Extraer", "Skipped", "Extracción deshabilitada en configuración de tipología");

                resultadoExtraccion = new ExtraccionResultado
                {
                    Proveedor = "none",
                    Modelo = "disabled",
                    LayoutEnabled = false,
                    DatosExtraidos = new Dictionary<string, object>()
                };
            }

            // Ultimo sitio donde puede aparecer markdown fuera del resolutor: flujos legados que lo
            // dejan en DatosExtraidos. Entra en la cache por AdoptarMarkdown -sin cobertura, que es
            // lo unico que se puede afirmar de el- en lugar de publicarse por su cuenta: el texto
            // que se devuelve y se persiste sale siempre de la cache (AB#100252).
            if (markdownEjecucion is not { TieneContenido: true }
                && resultadoExtraccion.DatosExtraidos.TryGetValue("Markdown", out var markdownExtraido)
                && markdownExtraido is string markdownDetectado
                && !string.IsNullOrWhiteSpace(markdownDetectado))
            {
                AdoptarMarkdown(
                    new ResultadoMarkdown
                    {
                        Markdown = markdownDetectado,
                        Paginas = 0,
                        Completo = false,
                        Fuente = FuenteMarkdown.Extraccion
                    },
                    "MarkdownEnDatosExtraidos");
            }

            if (markdownEjecucion is { TieneContenido: true })
            {
                // No se vuelve a registrar el origen aqui: ya quedo registrado en el momento de
                // obtener el markdown. Registrarlo de nuevo lo pisaba con "MarkdownPrevio", un
                // valor que solo decia "ya estaba" y que dejaria la traza incoherente con
                // MarkdownFuente (AB#100252).
                logger.LogInformation(
                    "Markdown de extracción preparado para normalización y fallbacks ({Length} caracteres)",
                    markdownEjecucion.Markdown!.Length);
            }
            else if (promptActivoEnPeticion
                || (entrada.Instrucciones.ForzarResumenPorDefecto && !salida.DatosExtraidos.ContainsKey("Resumen")))
            {
                // Sin markdown de ninguna fuente y con prompt o resumen por delante: se pide lo que
                // ese paso necesite. Si nada lo necesita, no se paga Layout (AB#100245). La guarda
                // del resumen espeja la del Paso 4.5 (forzarResumenDedicado): si ya hay resumen, ese
                // paso no se ejecutara y pagar Layout por el seria tirar el dinero.
                var necesidadFallback = promptActivoEnPeticion
                    ? NecesidadMarkdown.Completo()
                    : NecesidadMarkdown.Paginas(maxPaginasClasificacion);
                var resuelto = await AsegurarMarkdownAsync(necesidadFallback, "FallbackLayout");

                if (resuelto.TieneContenido)
                {
                    resultadoExtraccion.MarkdownExtraido = resuelto.Markdown;
                }
            }

            // Texto de trabajo de los pasos que siguen. Es siempre el de la cache, es decir el de
            // mayor cobertura disponible; nunca se publica por su cuenta.
            var markdownNormalizacion = markdownEjecucion?.Markdown;

            // El markdown no debe formar parte de DatosExtraidos de salida.
            resultadoExtraccion.DatosExtraidos.Remove("Markdown");
            salida.DatosExtraidos = resultadoExtraccion.DatosExtraidos;
            AplicarResumenCombinado(resultadoExtraccion.ResumenCombinado ?? resumenCombinadoClasificacion);

            // Prioridad para páginas:
            // 1) valor explícito devuelto por el proveedor de extracción
            // 2) metadato presente en DatosExtraidos
            // 3) heurística previa de normalización
            if (resultadoExtraccion.Paginas > 0)
            {
                salida.Identificacion.Paginas = resultadoExtraccion.Paginas;
            }
            else if (salida.Identificacion.Paginas <= 0)
            {
                var paginasDesdeExtraccion = ObtenerEntero(salida.DatosExtraidos, "Paginas");
                if (paginasDesdeExtraccion <= 0)
                {
                    paginasDesdeExtraccion = ObtenerEntero(salida.DatosExtraidos, "NumeroPaginas");
                }
                if (paginasDesdeExtraccion <= 0)
                {
                    paginasDesdeExtraccion = ObtenerEntero(salida.DatosExtraidos, "NumPaginas");
                }
                if (paginasDesdeExtraccion <= 0)
                {
                    paginasDesdeExtraccion = ObtenerEntero(salida.DatosExtraidos, "pageCount");
                }
                if (paginasDesdeExtraccion <= 0)
                {
                    paginasDesdeExtraccion = ObtenerEntero(salida.DatosExtraidos, "pages");
                }

                salida.Identificacion.Paginas = paginasDesdeExtraccion;
            }

            salida.DetalleEjecucion.Extraccion = new ResultadoExtraccion
            {
                Modelo = resultadoExtraccion.Modelo,
                ModelKeyEfectivo = resultadoExtraccion.ModelKeyEfectivo,
                EndpointEfectivo = resultadoExtraccion.EndpointEfectivo,
                ProcessingLocationEfectiva = resultadoExtraccion.ProcessingLocationEfectiva,
                LayoutEnabled = resultadoExtraccion.LayoutEnabled,
                FallbackUsado = resultadoExtraccion.FallbackUsado,
                FallbackRazon = resultadoExtraccion.FallbackRazon,
                ConfianzaExtraccion = RedondearSalida(resultadoExtraccion.ConfianzaExtraccion),
                ProveedorExtrac = resultadoExtraccion.ProveedorExtrac,
                ConfianzaPorCampo = resultadoExtraccion.MetricasDebug?.ConfianzaPorCampo
                    .ToDictionary(kvp => kvp.Key, kvp => RedondearSalida(kvp.Value), StringComparer.OrdinalIgnoreCase)
                    ?? new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase),
                CamposConDuda = resultadoExtraccion.MetricasDebug?.CamposBajaConfianza
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(k => k, StringComparer.OrdinalIgnoreCase)
                    .ToList()
                    ?? new List<string>(),
                TiemposMs = resultadoExtraccion.TiemposMs
            };

            // 4.5 Prompt libre (si la tipología lo tiene habilitado, o si la petición trae instrucciones de prompt ad-hoc)
            forzarResumenDedicado = entrada.Instrucciones.ForzarResumenPorDefecto &&
                !salida.DatosExtraidos.ContainsKey("Resumen");

            if (promptActivoEnPeticion || forzarResumenDedicado)
            {
                var markdownParaPrompt = resultadoExtraccion.MarkdownExtraido;
                if (string.IsNullOrWhiteSpace(markdownParaPrompt) && !string.IsNullOrWhiteSpace(markdownNormalizacion))
                {
                    markdownParaPrompt = markdownNormalizacion;
                }

                logger.LogInformation("Paso 4.5: Ejecutando prompt libre de tipología");
                await EjecutarPromptLibreAsync(
                    // Con prompt activo se necesita el documento entero; el resumen forzado sigue
                    // con el recorte de clasificacion (regla 6, AB#100245).
                    promptActivoEnPeticion
                        ? NecesidadMarkdown.Completo()
                        : NecesidadMarkdown.Paginas(maxPaginasClasificacion),
                    markdownParaPrompt,
                    resultadoExtraccion.DatosExtraidos,
                    resultadoExtraccion.ResultadoPromptCombinado ?? resultadoPromptCombinadoClasificacion,
                    resultadoExtraccion.ResumenCombinado ?? resumenCombinadoClasificacion,
                    forzarResumenDedicado);
            }

            // 5. Validacion - ACTUALIZADO PARA USAR MOTOR DE VALIDACION
            logger.LogInformation("Paso 5: Validando datos extraidos con motor de reglas");
            var validacionInput = new ValidacionInput
            {
                Tipologia = salida.Identificacion.Tipologia,
                DatosExtraidos = salida.DatosExtraidos.ToDictionary(
                    kvp => kvp.Key,
                    kvp => (object?)kvp.Value)
            };

            var resultadoValidacion = await EjecutarPasoNegocio(
                "Validar",
                () => context.CallActivityAsync<DetalleValidacion>(
                    "ValidarActivity",
                    validacionInput));

            // Convertir DetalleValidacion a InformacionPostproceso
            salida.DetalleEjecucion.Postproceso = new InformacionPostproceso
            {
                Normalizaciones = new List<string>
                {
                    $"Aplicadas {resultadoValidacion.ReglasAplicadas} reglas de validacion"
                },
                Validaciones = resultadoValidacion.Validaciones
                    .Where(v => v.Severidad == "Warning" || v.Severidad == "Info")
                    .Select(v => $"[{v.Severidad}] {v.Campo}: {v.Mensaje}")
                    .ToList(),
                Inconsistencias = resultadoValidacion.Validaciones
                    .Where(v => v.Severidad == "Error")
                    .Select(v => $"[ERROR] {v.Campo}: {v.Mensaje}")
                    .ToList()
            };

            var confianzaValidacionRedondeada = RedondearSalida(resultadoValidacion.ConfianzaValidacion);
            salida.DetalleEjecucion.Postproceso.ConfianzaValidacion = confianzaValidacionRedondeada;

            // Agregar metadata de validacion
            salida.DetalleEjecucion.Postproceso.Normalizaciones.Add(
                $"Confianza de validacion: {confianzaValidacionRedondeada:P0}");

            // Se publica aqui, despues del Paso 4.5: si el prompt subio la cobertura del recorte al
            // documento entero, lo que sale al contrato y a la fila es ese texto con esa cobertura,
            // no el que hubiera antes del prompt (AB#100252).
            PublicarMarkdown(salida.DetalleEjecucion.Postproceso);

            if (resultadoValidacion.Errores > 0)
            {
                // Resumen agregado para facilitar consulta rápida en auditoría/persistencia
                salida.DetalleEjecucion.Postproceso.Inconsistencias.Add(
                    $"Total de errores de validacion: {resultadoValidacion.Errores}");
            }

            // Si hay errores de validacion, registrar pero continuar procesando
            bool conErroresValidacion = false;
            if (resultadoValidacion.Errores > 0)
            {
                conErroresValidacion = true;
                logger.LogWarning($"Documento tiene {resultadoValidacion.Errores} errores de validacion, continuando con procesamiento");
            }

            // Paso 5.5: ObtenerActivo (opcional — controlado por Instrucciones/Tipología)
            var assetResolverEnabled = entrada.Instrucciones.AssetResolver?.Enabled
                ?? tipologiaResuelta.AssetResolverEnabled;

            string? idActivoDesdeAssetResolver = null;

            if (assetResolverEnabled)
            {
                logger.LogInformation("Paso 5.5: Obteniendo activo desde AssetResolver");

                var obtenerActivoInput = BuildObtenerActivoInput(entrada, salida, tipologiaResuelta);

                var resultadoAssetResolver = await EjecutarPasoNegocio(
                    "ObtenerActivo",
                    () => context.CallActivityAsync<ResultadoAssetResolver>(
                        nameof(ObtenerActivoActivity),
                        obtenerActivoInput));

                salida.DetalleEjecucion.AssetResolver = resultadoAssetResolver;

                // Resolución de IdActivo: solo si un único activo encontrado
                if (resultadoAssetResolver.Exitoso && resultadoAssetResolver.Count == 1)
                {
                    idActivoDesdeAssetResolver = resultadoAssetResolver.Activos[0].IdActivo;
                    logger.LogInformation(
                        "AssetResolver resolvió un único activo: IdActivo={IdActivo}",
                        idActivoDesdeAssetResolver);
                }
                else if (resultadoAssetResolver.Count > 1)
                {
                    logger.LogWarning(
                        "AssetResolver encontró {Count} activos. No se sobreescribe IdActivo.",
                        resultadoAssetResolver.Count);
                }
            }
            else
            {
                MarcarInicioActividad("ObtenerActivo");
                MarcarFinActividad("ObtenerActivo", "Skipped", "AssetResolver no habilitado");
            }

            // Paso 6: Integrar con sistemas externos (ENRIQUECIMIENTO)
            logger.LogInformation("Paso 6: Integrando con sistemas externos");
            var integrarInput = new DocumentIA.Core.Models.IntegrarInput
            {
                Tipologia = salida.Identificacion.Tipologia,
                DocumentoId = salida.Identificacion.Guid,
                DatosExtraidos = salida.DatosExtraidos, // Pasar datos extraidos
                IdActivo = idActivoDesdeAssetResolver ?? entrada.Trazabilidad.IdActivo, // AssetResolver > Entrada
                Metadata = new Dictionary<string, object>
                {
                    ["correlationId"] = entrada.Trazabilidad.CorrelationId,
                    ["submittedBy"] = entrada.Trazabilidad.SubmittedBy
                }
            };

            var resultadoIntegracion = await EjecutarPasoNegocio(
                "Integrar",
                () => context.CallActivityAsync<DocumentIA.Core.Models.ResultadoIntegracion>(
                    "IntegrarActivity",
                    integrarInput));

            salida.DetalleEjecucion.Integracion = resultadoIntegracion;

            // IMPORTANTE: Reemplazar datos extraidos con datos enriquecidos
            if (resultadoIntegracion.Estado == "OK" && resultadoIntegracion.DatosFinales.Count > 0)
            {
                salida.DatosExtraidos = resultadoIntegracion.DatosFinales; // Usar datos enriquecidos
                logger.LogInformation("Datos enriquecidos: {Count} campos totales", resultadoIntegracion.DatosFinales.Count);
            }

            // Resolver IdActivo: primero lo devuelto por plugins, luego el original de entrada
            salida.Integridad.IdActivoEntrada = resultadoIntegracion.IdActivoEntrada;
            salida.Integridad.IdActivo = resultadoIntegracion.IdActivoResuelto
                ?? entrada.Trazabilidad.IdActivo;
            salida.Integridad.IdActivoCambiado = resultadoIntegracion.IdActivoCambiado;

            if (salida.Integridad.IdActivoCambiado)
            {
                logger.LogWarning(
                    "Se detectó cambio de IdActivo entre entrada y salida. Entrada={IdActivoEntrada}, Salida={IdActivo}",
                    salida.Integridad.IdActivoEntrada,
                    salida.Integridad.IdActivo);
            }

            if (!string.IsNullOrWhiteSpace(salida.Integridad.IdActivo))
                logger.LogInformation("IdActivo resuelto para GDC: {IdActivo}", salida.Integridad.IdActivo);
            else
                logger.LogWarning("IdActivo no disponible tras integración. La subida a GDC será omitida si aplica.");

            // 7. Subida a GDC (opcional)
            // Prioridad: Instrucciones.SkipGDCUpload (si viene informado) > tipologiaResuelta.SkipGDCUpload (config de tipología)
            await EjecutarSubidaGdcAsync(
                salida.Integridad.IdActivo,
                entrada.Instrucciones.SkipGDCUpload ?? tipologiaResuelta.SkipGDCUpload);

            // Resultado final
            var camposUtilesExtraccion = resultadoExtraccion.DatosExtraidos.Keys.Count(
                k => !string.Equals(k, "Paginas", StringComparison.OrdinalIgnoreCase)
                  && !string.Equals(k, "Markdown", StringComparison.OrdinalIgnoreCase));

            // El estado de fallo por falta de contenido no debe ser pisado por los estados de cierre.
            if (!cierrePorFaltaDeTexto)
            {
                // AB#100130 (Fix 2): el camino GPT directo (sin CU) fija FallbackUsado=false siempre;
                // si esa extraccion agota su propio timeout, ExtraccionTimeoutPropio=true la marca
                // igual que el camino con fallback, para no dejar pasar en silencio un Estado="OK"
                // con extraccion vacia.
                if ((resultadoExtraccion.FallbackUsado || resultadoExtraccion.ExtraccionTimeoutPropio) && camposUtilesExtraccion == 0)
                {
                    salida.Resultado.Estado = "EXTRACCION_INCOMPLETA";
                    salida.Resultado.MensajeError =
                        $"Fallback de extracción sin datos. Razón: {resultadoExtraccion.FallbackRazon}";
                    logger.LogWarning(
                        "Fallback de extracción sin datos para {Documento}. Razón: {Razon}",
                        entrada.Documento.Name,
                        resultadoExtraccion.FallbackRazon);
                }
                else if (conErroresValidacion)
                {
                    salida.Resultado.Estado = "VALIDACION_CON_ERRORES";
                    logger.LogWarning("Procesamiento completado con errores de validacion");
                }
                else
                {
                    salida.Resultado.Estado = "OK";
                    logger.LogInformation($"Procesamiento completado exitosamente para {entrada.Documento.Name}");
                }
            }

            // Confianza global = MIN(Clasif, Extrac, Valid)
            // AB#100130: si la extracción GPT agotó su propio timeout, NO se realizó (no es que se
            // realizó con confianza 0). Se excluye del cálculo igual que cuando Extraction.Enabled es
            // false, en vez de forzar ConfianzaGlobal=0 y EstadoCalidad="ERROR" artificialmente.
            var confClasif = resultadoClasificacion.Confianza;
            var confExtrac = tipologiaResuelta.ExtractionEnabled && !resultadoExtraccion.ExtraccionTimeoutPropio
                ? resultadoExtraccion.ConfianzaExtraccion
                : (double?)null;
            var confValid = resultadoValidacion.ConfianzaValidacion;
            var confidenceCfg = tipologiaResuelta.ConfidenceConfig ?? new ConfidenceConfig();

            salida.Resultado.ConfianzaGlobal = RedondearSalida(ConfidenceCalculator.Global(confClasif, confExtrac, confValid));
            salida.Resultado.EstadoCalidad = ConfidenceCalculator.EstadoCalidad(salida.Resultado.ConfianzaGlobal, confidenceCfg);
            salida.Resultado.ConfianzaClasificacion = RedondearSalida(confClasif);
            salida.Resultado.ConfianzaExtraccion = RedondearSalida(confExtrac ?? 0.0);
            salida.Resultado.ConfianzaValidacion = confianzaValidacionRedondeada;
            salida.DetalleEjecucion.Postproceso.ConfianzaValidacion = confianzaValidacionRedondeada;

            logger.LogInformation(
                "ConfGlobal={Global:F3} \u2192 {EstadoCalidad} (Clasif:{Clasif:F3}, Extrac:{Extrac:F3}, Valid:{Valid:F3})",
                salida.Resultado.ConfianzaGlobal,
                salida.Resultado.EstadoCalidad,
                confClasif,
                confExtrac ?? 0.0,
                confValid);

            // 8. Persistencia
            logger.LogInformation("Paso 8: Persistiendo resultados");
            await EjecutarPasoNegocioSinResultado(
                "Persistir",
                () => context.CallActivityAsync(
                    "PersistirActivity",
                    new PersistirInput { Salida = salida, SubmittedBy = submittedByEjecucion }));

            FinalizarSeguimiento("Completed");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error durante el procesamiento");
            salida.Resultado.Estado = "ERROR";
            salida.Resultado.MensajeError = ex.Message;
            // AB#100950: la etiqueta de un cierre por falta de texto anterior no describe esta excepcion.
            salida.Resultado.MotivoError = null;
            salida.DetalleEjecucion.Postproceso.Inconsistencias.Add($"Error: {ex.Message}");
            FinalizarSeguimiento("Failed", ex.Message);
        }

        return salida;
    }

    private static int ObtenerEntero(IDictionary<string, object> values, string key)
    {
        if (!values.TryGetValue(key, out var raw) || raw == null)
        {
            return 0;
        }

        return raw switch
        {
            int i => i,
            long l when l <= int.MaxValue && l >= int.MinValue => (int)l,
            decimal d => (int)d,
            double db => (int)db,
            float f => (int)f,
            string s when int.TryParse(s, out var parsed) => parsed,
            JsonElement json when json.ValueKind == JsonValueKind.Number && json.TryGetInt32(out var parsedInt) => parsedInt,
            JsonElement json when json.ValueKind == JsonValueKind.Number && json.TryGetInt64(out var parsedLong) && parsedLong <= int.MaxValue && parsedLong >= int.MinValue => (int)parsedLong,
            JsonElement json when json.ValueKind == JsonValueKind.String && int.TryParse(json.GetString(), out var parsedString) => parsedString,
            _ => 0
        };
    }

    private static double RedondearSalida(double value)
    {
        return Math.Round(value, 3, MidpointRounding.AwayFromZero);
    }

    private double ResolveExtractionFallbackMinFieldsRatio()
    {
        try
        {
            return _extractionModelRegistryLoader.GetFallbackModel().MinFieldsRatio;
        }
        catch (KeyNotFoundException)
        {
            return 0.5;
        }
    }

    private int ResolveMaxPaginasClasificacion(string? tipologia)
    {
        var defaultPages = Math.Max(1, _classificationPreparationSettings.MaxPaginasClasificacionDefault);

        if (!string.IsNullOrWhiteSpace(tipologia) &&
            _classificationPreparationSettings.OverridesPorTipologia.TryGetValue(tipologia, out var perTipologia) &&
            perTipologia > 0)
        {
            return perTipologia;
        }

        var familia = !string.IsNullOrWhiteSpace(tipologia)
            ? tipologia.Split('.', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()
            : null;

        if (!string.IsNullOrWhiteSpace(familia) &&
            _classificationPreparationSettings.OverridesPorFamilia.TryGetValue(familia, out var perFamilia) &&
            perFamilia > 0)
        {
            return perFamilia;
        }

        return defaultPages;
    }

    /// <summary>
    /// Indica si una tipología resuelta es en realidad el centinela "Desconocido" que
    /// <see cref="Activities.ResolverTipologiaActivity"/> devuelve cuando la entrada no existe en el
    /// catálogo (degradación de KeyNotFoundException). Es la única señal fiable de "no resuelve":
    /// IsDefault no lo es, porque en una tipología que sí resuelve significa "versión por defecto de
    /// la familia" (AB#100242). No se mira RequestedValue: conserva el valor pedido por el caller,
    /// que en este caso es precisamente la etiqueta que no resolvió.
    /// </summary>
    private static bool EsTipologiaCentinelaDesconocido(ResolvedTipologia? tipologia)
        => tipologia is not null
           && (string.Equals(tipologia.TechnicalKey, "Desconocido", StringComparison.OrdinalIgnoreCase)
               || string.Equals(tipologia.TipologiaId, "Desconocido", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Proveedor de extraccion efectivo: el override de <c>Instrucciones.Extraction.Provider</c>
    /// gana salvo que venga vacio o como "auto", en cuyo caso manda el de la tipologia. Es la
    /// precedencia del Paso 4 y la unica que puede decidir si la extraccion necesitara markdown.
    /// Vive aqui, en un solo sitio, porque la usan dos puntos que no pueden divergir: la
    /// anticipacion del documento completo (Paso 2.76) y el Layout previo a extraccion
    /// (Paso 3.5). Es una funcion pura: no toca servicios ni estado (AB#100252).
    /// </summary>
    private static string? ResolveExtractionProviderEfectivo(string? providerInstrucciones, string? providerTipologia)
        => string.IsNullOrWhiteSpace(providerInstrucciones)
           || providerInstrucciones.Equals("auto", StringComparison.OrdinalIgnoreCase)
            ? providerTipologia
            : providerInstrucciones;

    private static bool IsGptDirectProvider(string? provider) =>
        !string.IsNullOrWhiteSpace(provider) &&
        (provider.Equals("azure-openai", StringComparison.OrdinalIgnoreCase) ||
         provider.Equals("openai", StringComparison.OrdinalIgnoreCase) ||
         provider.Equals("gpt", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Devuelve true para los providers de clasificación que generan su propio markdown
    /// durante la ejecución (DI y CU). Estos no necesitan que el orquestador pre-extraiga
    /// markdown vía DI Layout antes del paso de clasificación.
    /// </summary>
    private static bool ClasificacionProviderGeneraMarkdownPropio(string? provider)
    {
        if (string.IsNullOrWhiteSpace(provider)) return false;
        return provider.ToLowerInvariant() switch
        {
            "di" or "azure-di" or "azure-document-intelligence" => true,
            "cu" or "azure-content-understanding" or "content-understanding" => true,
            _ => false
        };
    }
}
