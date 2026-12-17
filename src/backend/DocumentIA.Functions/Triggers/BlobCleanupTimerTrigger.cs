using DocumentIA.Core.Services;
using DocumentIA.Data.Entities;
using DocumentIA.Data.Repositories;
using Microsoft.ApplicationInsights;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace DocumentIA.Functions.Triggers;

public class BlobCleanupTimerTrigger
{
    /// <summary>
    /// Tope del lote, aunque BlobRetention:BatchSize diga mas. La pipeline no sobrescribe settings
    /// existentes, asi que PRO conserva 5000 y DEV/PRE 2000; el tope vive aqui para no depender
    /// de ella (AB#100951).
    /// </summary>
    public const int MaxBatchSize = 1000;

    /// <summary>
    /// Lotes como maximo por ciclo: con lotes de 1000, hasta 10.000 blobs por noche.
    /// </summary>
    public const int MaxLotesPorCiclo = 10;

    private const int BatchSizePorDefecto = 200;

    private readonly ILogger<BlobCleanupTimerTrigger> _logger;
    private readonly IDocumentoRepository _documentoRepository;
    private readonly IBlobStorageService _blobStorageService;
    private readonly IAuditoriaRepository _auditoriaRepository;
    private readonly TelemetryClient _telemetryClient;
    private readonly IConfiguration _configuration;

    public BlobCleanupTimerTrigger(
        ILogger<BlobCleanupTimerTrigger> logger,
        IDocumentoRepository documentoRepository,
        IBlobStorageService blobStorageService,
        IAuditoriaRepository auditoriaRepository,
        TelemetryClient telemetryClient,
        IConfiguration configuration)
    {
        _logger = logger;
        _documentoRepository = documentoRepository;
        _blobStorageService = blobStorageService;
        _auditoriaRepository = auditoriaRepository;
        _telemetryClient = telemetryClient;
        _configuration = configuration;
    }

    [Function(nameof(BlobCleanupTimerTrigger))]
    public async Task Run([TimerTrigger("%BlobRetentionCleanupCron%")] TimerInfo? timerInfo)
    {
        var configurado = _configuration.GetValue<int?>("BlobRetention:BatchSize") ?? BatchSizePorDefecto;
        var batchSize = Math.Clamp(configurado <= 0 ? BatchSizePorDefecto : configurado, 1, MaxBatchSize);

        var procesados = 0;
        var eliminados = 0;
        var noEncontrados = 0;
        var errores = 0;
        long bytesLiberados = 0;
        var lotes = 0;
        IReadOnlyList<BlobExpirado> lote;
        BlobExpirado? ultimoVisto = null;

        // Se encadenan lotes mientras vengan llenos, cada uno a partir del ultimo documento visto:
        // las filas que fallan conservan la ruta y, sin el cursor, saldrian otra vez las primeras
        // en cada lote. Asi cada fila se intenta una vez por ciclo y una fila que falle siempre no
        // frena el resto; se reintenta en el ciclo siguiente.
        do
        {
            lote = await _documentoRepository.GetDocumentosConBlobExpiradosAsync(batchSize, ultimoVisto);
            lotes++;
            if (lote.Count > 0)
            {
                ultimoVisto = lote[^1];
            }

            foreach (var documento in lote)
            {
                procesados++;

                try
                {
                    var ruta = documento.RutaBlobStorage;
                    var existe = await _blobStorageService.ExistsAsync(ruta);

                    if (!existe)
                    {
                        await _documentoRepository.LimpiarRutaBlobAsync(documento.Id);

                        await AddAuditoriaAsync(
                            documento.Id,
                            "BlobNoEncontrado",
                            "Warning",
                            $"Blob no encontrado en almacenamiento. Ruta original: {ruta}");

                        noEncontrados++;
                        continue;
                    }

                    var eliminado = await _blobStorageService.DeleteDocumentAsync(ruta);
                    if (eliminado)
                    {
                        await _documentoRepository.LimpiarRutaBlobAsync(documento.Id);

                        await AddAuditoriaAsync(
                            documento.Id,
                            "BlobEliminado",
                            "Info",
                            $"Blob eliminado correctamente: {ruta}");

                        eliminados++;
                        bytesLiberados += Math.Max(documento.TamanoBytes, 0);
                        continue;
                    }

                    await AddAuditoriaAsync(
                        documento.Id,
                        "BlobEliminadoError",
                        "Error",
                        $"No se pudo eliminar el blob: {ruta}");
                    errores++;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error limpiando blob para documento {DocumentoId}", documento.Id);

                    await AddAuditoriaAsync(
                        documento.Id,
                        "BlobEliminadoError",
                        "Error",
                        $"Excepción durante limpieza de blob: {ex.Message}");

                    errores++;
                }
            }
        }
        while (lote.Count == batchSize && lotes < MaxLotesPorCiclo);

        if (lotes == MaxLotesPorCiclo && lote.Count == batchSize)
        {
            _logger.LogWarning(
                "BlobCleanup alcanzo el tope de {MaxLotes} lotes de {Batch}; el resto se recoge en el siguiente ciclo",
                MaxLotesPorCiclo,
                batchSize);
        }

        _logger.LogInformation(
            "Ciclo BlobCleanup completado. lotes={Lotes} procesados={Procesados} eliminados={Eliminados} noEncontrados={NoEncontrados} errores={Errores} bytesLiberados={BytesLiberados}",
            lotes,
            procesados,
            eliminados,
            noEncontrados,
            errores,
            bytesLiberados);

        _telemetryClient.TrackEvent(
            "BlobCleanupCycle",
            new Dictionary<string, string>
            {
                ["source"] = "BlobCleanupTimerTrigger"
            },
            new Dictionary<string, double>
            {
                ["lotes"] = lotes,
                ["blobs_procesados"] = procesados,
                ["blobs_eliminados"] = eliminados,
                ["blobs_no_encontrados"] = noEncontrados,
                ["blobs_error"] = errores,
                ["bytes_liberados"] = bytesLiberados
            });
    }

    private Task AddAuditoriaAsync(int documentoId, string accion, string nivel, string mensaje)
    {
        return _auditoriaRepository.AddAsync(new AuditoriaEntity
        {
            DocumentoId = documentoId,
            Accion = accion,
            Nivel = nivel,
            Mensaje = mensaje,
            FechaHora = DateTime.UtcNow
        });
    }
}
