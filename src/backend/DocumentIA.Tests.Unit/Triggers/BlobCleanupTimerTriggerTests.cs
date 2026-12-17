#nullable enable
using DocumentIA.Core.Services;
using DocumentIA.Data.Entities;
using DocumentIA.Data.Repositories;
using DocumentIA.Functions.Triggers;
using FluentAssertions;
using Microsoft.ApplicationInsights;
using Microsoft.ApplicationInsights.Extensibility;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Moq;

namespace DocumentIA.Tests.Unit.Triggers;

public class BlobCleanupTimerTriggerTests
{
    private readonly Mock<ILogger<BlobCleanupTimerTrigger>> _loggerMock = new();
    private readonly Mock<IDocumentoRepository> _documentoRepositoryMock = new();
    private readonly Mock<IBlobStorageService> _blobStorageServiceMock = new();
    private readonly Mock<IAuditoriaRepository> _auditoriaRepositoryMock = new();
    private static readonly DateTime Expira = new(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);

    private readonly TelemetryClient _telemetryClient;

    public BlobCleanupTimerTriggerTests()
    {
        _telemetryClient = new TelemetryClient(new TelemetryConfiguration { DisableTelemetry = true });

        _auditoriaRepositoryMock
            .Setup(r => r.AddAsync(It.IsAny<AuditoriaEntity>()))
            .Returns(Task.CompletedTask);

        _documentoRepositoryMock
            .Setup(r => r.LimpiarRutaBlobAsync(It.IsAny<int>()))
            .ReturnsAsync(1);
    }

    [Fact]
    public async Task Run_BlobNoExiste_LimpiaRutaYAuditaBlobNoEncontrado()
    {
        var candidato = new BlobExpirado(1, "documents/2026/05/file1.pdf", 100, Expira);
        DevuelveLotes(new[] { candidato });

        _blobStorageServiceMock
            .Setup(s => s.ExistsAsync(candidato.RutaBlobStorage))
            .ReturnsAsync(false);

        await CreateSut().Run(null);

        _documentoRepositoryMock.Verify(r => r.LimpiarRutaBlobAsync(1), Times.Once);
        _auditoriaRepositoryMock.Verify(r => r.AddAsync(It.Is<AuditoriaEntity>(a => a.DocumentoId == 1 && a.Accion == "BlobNoEncontrado" && a.Nivel == "Warning")), Times.Once);
    }

    [Fact]
    public async Task Run_BlobExisteYSeElimina_LimpiaRutaYAuditaBlobEliminado()
    {
        var candidato = new BlobExpirado(2, "documents/2026/05/file2.pdf", 250, Expira);
        DevuelveLotes(new[] { candidato });
        BlobsSeEliminan();

        await CreateSut().Run(null);

        _documentoRepositoryMock.Verify(r => r.LimpiarRutaBlobAsync(2), Times.Once);
        _auditoriaRepositoryMock.Verify(r => r.AddAsync(It.Is<AuditoriaEntity>(a => a.DocumentoId == 2 && a.Accion == "BlobEliminado" && a.Nivel == "Info")), Times.Once);
    }

    [Fact]
    public async Task Run_DeleteDevuelveFalse_AuditaErrorYNoLimpiaRuta()
    {
        var candidato = new BlobExpirado(3, "documents/2026/05/file3.pdf", 300, Expira);
        DevuelveLotes(new[] { candidato });

        _blobStorageServiceMock
            .Setup(s => s.ExistsAsync(candidato.RutaBlobStorage))
            .ReturnsAsync(true);
        _blobStorageServiceMock
            .Setup(s => s.DeleteDocumentAsync(candidato.RutaBlobStorage))
            .ReturnsAsync(false);

        await CreateSut().Run(null);

        _documentoRepositoryMock.Verify(r => r.LimpiarRutaBlobAsync(It.IsAny<int>()), Times.Never);
        _auditoriaRepositoryMock.Verify(r => r.AddAsync(It.Is<AuditoriaEntity>(a => a.DocumentoId == 3 && a.Accion == "BlobEliminadoError" && a.Nivel == "Error")), Times.Once);
    }

    [Fact]
    public async Task Run_ComprobacionDeExistenciaFalla_NoLimpiaRutaNiAuditaNoEncontradoYCuentaError()
    {
        var candidato = new BlobExpirado(4, "documents/2026/05/file4.pdf", 400, Expira);
        DevuelveLotes(new[] { candidato });

        _blobStorageServiceMock
            .Setup(s => s.ExistsAsync(candidato.RutaBlobStorage))
            .ThrowsAsync(new Azure.RequestFailedException(503, "ServerBusy"));

        await CreateSut().Run(null);

        _documentoRepositoryMock.Verify(r => r.LimpiarRutaBlobAsync(It.IsAny<int>()), Times.Never);
        _blobStorageServiceMock.Verify(s => s.DeleteDocumentAsync(It.IsAny<string>()), Times.Never);
        _auditoriaRepositoryMock.Verify(r => r.AddAsync(It.Is<AuditoriaEntity>(a => a.Accion == "BlobNoEncontrado")), Times.Never);
        _auditoriaRepositoryMock.Verify(r => r.AddAsync(It.Is<AuditoriaEntity>(a => a.DocumentoId == 4 && a.Accion == "BlobEliminadoError" && a.Nivel == "Error")), Times.Once);
        _loggerMock.Verify(
            l => l.Log(
                LogLevel.Information,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((estado, _) => estado.ToString()!.Contains("noEncontrados=0 errores=1")),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }

    [Fact]
    public async Task Run_BatchSizeMayorQueTope_PideMil()
    {
        // PRO conserva BlobRetention__BatchSize=5000: la pipeline no sobrescribe settings existentes.
        DevuelveLotes(Array.Empty<BlobExpirado>());

        await CreateSut("5000").Run(null);

        _documentoRepositoryMock.Verify(r => r.GetDocumentosConBlobExpiradosAsync(1000, null), Times.Once);
        _documentoRepositoryMock.Verify(r => r.GetDocumentosConBlobExpiradosAsync(It.Is<int>(n => n != 1000), It.IsAny<BlobExpirado?>()), Times.Never);
    }

    [Fact]
    public async Task Run_LoteLlenoSinErrores_PideOtroHastaLoteIncompleto()
    {
        DevuelveLotes(
            new[] { new BlobExpirado(1, "c/1.pdf", 1, Expira), new BlobExpirado(2, "c/2.pdf", 1, Expira) },
            new[] { new BlobExpirado(3, "c/3.pdf", 1, Expira) });
        BlobsSeEliminan();

        await CreateSut("2").Run(null);

        _documentoRepositoryMock.Verify(r => r.GetDocumentosConBlobExpiradosAsync(2, It.IsAny<BlobExpirado?>()), Times.Exactly(2));
        _documentoRepositoryMock.Verify(r => r.LimpiarRutaBlobAsync(It.IsAny<int>()), Times.Exactly(3));
    }

    [Fact]
    public async Task Run_LotesSiempreLlenos_ParaEnDiez()
    {
        var siguienteId = 0;
        _documentoRepositoryMock
            .Setup(r => r.GetDocumentosConBlobExpiradosAsync(It.IsAny<int>(), It.IsAny<BlobExpirado?>()))
            .ReturnsAsync(() =>
            {
                siguienteId++;
                return new[] { new BlobExpirado(siguienteId, $"c/{siguienteId}.pdf", 1, Expira) };
            });
        BlobsSeEliminan();

        await CreateSut("1").Run(null);

        _documentoRepositoryMock.Verify(r => r.GetDocumentosConBlobExpiradosAsync(1, It.IsAny<BlobExpirado?>()), Times.Exactly(10));
        _documentoRepositoryMock.Verify(r => r.LimpiarRutaBlobAsync(It.IsAny<int>()), Times.Exactly(10));
    }

    [Fact]
    public async Task Run_LoteConErrores_SigueTrasElUltimoVisto()
    {
        // Una fila que falla siempre (lease, inmutabilidad, 403) conserva la ruta. Cortar el ciclo
        // por ella dejaria la limpieza en un lote por noche; se sigue desde el ultimo documento
        // visto, asi que no se repite en el mismo ciclo ni bloquea el resto (AB#100951).
        var ok = new BlobExpirado(1, "c/ok.pdf", 1, Expira);
        var falla = new BlobExpirado(2, "c/falla.pdf", 1, Expira);
        DevuelveLotes(
            new[] { ok, falla },
            new[] { new BlobExpirado(3, "c/3.pdf", 1, Expira) });
        BlobsSeEliminan();
        _blobStorageServiceMock
            .Setup(s => s.DeleteDocumentAsync("c/falla.pdf"))
            .ReturnsAsync(false);

        await CreateSut("2").Run(null);

        _documentoRepositoryMock.Verify(r => r.GetDocumentosConBlobExpiradosAsync(2, null), Times.Once);
        _documentoRepositoryMock.Verify(r => r.GetDocumentosConBlobExpiradosAsync(2, falla), Times.Once);
        _documentoRepositoryMock.Verify(r => r.LimpiarRutaBlobAsync(It.IsAny<int>()), Times.Exactly(2));
        _documentoRepositoryMock.Verify(r => r.LimpiarRutaBlobAsync(2), Times.Never);
    }

    private void DevuelveLotes(params BlobExpirado[][] lotes)
    {
        var secuencia = _documentoRepositoryMock.SetupSequence(r => r.GetDocumentosConBlobExpiradosAsync(It.IsAny<int>(), It.IsAny<BlobExpirado?>()));
        foreach (var lote in lotes)
        {
            secuencia = secuencia.ReturnsAsync(lote);
        }

        secuencia.ReturnsAsync(Array.Empty<BlobExpirado>());
    }

    private void BlobsSeEliminan()
    {
        _blobStorageServiceMock
            .Setup(s => s.ExistsAsync(It.IsAny<string>()))
            .ReturnsAsync(true);
        _blobStorageServiceMock
            .Setup(s => s.DeleteDocumentAsync(It.IsAny<string>()))
            .ReturnsAsync(true);
    }

    private BlobCleanupTimerTrigger CreateSut(string batchSize = "200")
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["BlobRetention:BatchSize"] = batchSize
            })
            .Build();

        return new BlobCleanupTimerTrigger(
            _loggerMock.Object,
            _documentoRepositoryMock.Object,
            _blobStorageServiceMock.Object,
            _auditoriaRepositoryMock.Object,
            _telemetryClient,
            configuration);
    }
}
