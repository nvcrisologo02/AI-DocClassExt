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
        var candidato = new BlobExpirado(1, "documents/2026/05/file1.pdf", 100);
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
        var candidato = new BlobExpirado(2, "documents/2026/05/file2.pdf", 250);
        DevuelveLotes(new[] { candidato });
        BlobsSeEliminan();

        await CreateSut().Run(null);

        _documentoRepositoryMock.Verify(r => r.LimpiarRutaBlobAsync(2), Times.Once);
        _auditoriaRepositoryMock.Verify(r => r.AddAsync(It.Is<AuditoriaEntity>(a => a.DocumentoId == 2 && a.Accion == "BlobEliminado" && a.Nivel == "Info")), Times.Once);
    }

    [Fact]
    public async Task Run_DeleteDevuelveFalse_AuditaErrorYNoLimpiaRuta()
    {
        var candidato = new BlobExpirado(3, "documents/2026/05/file3.pdf", 300);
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
    public async Task Run_BatchSizeMayorQueTope_PideMil()
    {
        // PRO conserva BlobRetention__BatchSize=5000: la pipeline no sobrescribe settings existentes.
        DevuelveLotes(Array.Empty<BlobExpirado>());

        await CreateSut("5000").Run(null);

        _documentoRepositoryMock.Verify(r => r.GetDocumentosConBlobExpiradosAsync(1000), Times.Once);
        _documentoRepositoryMock.Verify(r => r.GetDocumentosConBlobExpiradosAsync(It.Is<int>(n => n != 1000)), Times.Never);
    }

    [Fact]
    public async Task Run_LoteLlenoSinErrores_PideOtroHastaLoteIncompleto()
    {
        DevuelveLotes(
            new[] { new BlobExpirado(1, "c/1.pdf", 1), new BlobExpirado(2, "c/2.pdf", 1) },
            new[] { new BlobExpirado(3, "c/3.pdf", 1) });
        BlobsSeEliminan();

        await CreateSut("2").Run(null);

        _documentoRepositoryMock.Verify(r => r.GetDocumentosConBlobExpiradosAsync(2), Times.Exactly(2));
        _documentoRepositoryMock.Verify(r => r.LimpiarRutaBlobAsync(It.IsAny<int>()), Times.Exactly(3));
    }

    [Fact]
    public async Task Run_LotesSiempreLlenos_ParaEnDiez()
    {
        var siguienteId = 0;
        _documentoRepositoryMock
            .Setup(r => r.GetDocumentosConBlobExpiradosAsync(It.IsAny<int>()))
            .ReturnsAsync(() =>
            {
                siguienteId++;
                return new[] { new BlobExpirado(siguienteId, $"c/{siguienteId}.pdf", 1) };
            });
        BlobsSeEliminan();

        await CreateSut("1").Run(null);

        _documentoRepositoryMock.Verify(r => r.GetDocumentosConBlobExpiradosAsync(1), Times.Exactly(10));
        _documentoRepositoryMock.Verify(r => r.LimpiarRutaBlobAsync(It.IsAny<int>()), Times.Exactly(10));
    }

    [Fact]
    public async Task Run_LoteConErrores_NoPideOtroLote()
    {
        // Las filas con error conservan la ruta y saldrian otra vez las primeras del lote siguiente.
        DevuelveLotes(
            new[] { new BlobExpirado(1, "c/ok.pdf", 1), new BlobExpirado(2, "c/falla.pdf", 1) },
            new[] { new BlobExpirado(3, "c/3.pdf", 1) });
        BlobsSeEliminan();
        _blobStorageServiceMock
            .Setup(s => s.DeleteDocumentAsync("c/falla.pdf"))
            .ReturnsAsync(false);

        await CreateSut("2").Run(null);

        _documentoRepositoryMock.Verify(r => r.GetDocumentosConBlobExpiradosAsync(It.IsAny<int>()), Times.Once);
    }

    private void DevuelveLotes(params BlobExpirado[][] lotes)
    {
        var secuencia = _documentoRepositoryMock.SetupSequence(r => r.GetDocumentosConBlobExpiradosAsync(It.IsAny<int>()));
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
