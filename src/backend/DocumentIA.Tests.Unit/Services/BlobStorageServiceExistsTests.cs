#nullable enable
using Azure;
using Azure.Storage.Blobs;
using DocumentIA.Core.Services;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;

namespace DocumentIA.Tests.Unit.Services;

/// <summary>
/// ExistsAsync solo responde «no existe» cuando Storage lo confirma; un fallo de la comprobación
/// se propaga para que la limpieza no anule la ruta de un blob que sigue ahí (AB#101669).
/// </summary>
public class BlobStorageServiceExistsTests
{
    private const string Ruta = "documents/2026/05/file1.pdf";

    private readonly Mock<BlobServiceClient> _serviceClientMock = new();
    private readonly Mock<BlobContainerClient> _containerClientMock = new();
    private readonly Mock<BlobClient> _blobClientMock = new();
    private readonly Mock<ILogger<BlobStorageService>> _loggerMock = new();

    public BlobStorageServiceExistsTests()
    {
        _serviceClientMock
            .Setup(s => s.GetBlobContainerClient("documents"))
            .Returns(_containerClientMock.Object);

        _containerClientMock
            .Setup(c => c.GetBlobClient("2026/05/file1.pdf"))
            .Returns(_blobClientMock.Object);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ExistsAsync_StorageResponde_DevuelveLoQueDiceStorage(bool existe)
    {
        _blobClientMock
            .Setup(b => b.ExistsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Response.FromValue(existe, Mock.Of<Response>()));

        var resultado = await CreateSut().ExistsAsync(Ruta);

        resultado.Should().Be(existe);
    }

    [Fact]
    public async Task ExistsAsync_FalloDeStorage_PropagaLaExcepcionYLaRegistra()
    {
        _blobClientMock
            .Setup(b => b.ExistsAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new RequestFailedException(503, "ServerBusy"));

        var accion = () => CreateSut().ExistsAsync(Ruta);

        (await accion.Should().ThrowAsync<RequestFailedException>())
            .Which.Status.Should().Be(503);

        _loggerMock.Verify(
            l => l.Log(
                LogLevel.Error,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((estado, _) => estado.ToString()!.Contains(Ruta)),
                It.IsAny<RequestFailedException>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }

    [Fact]
    public async Task ExistsAsync_RutaSinContenedor_NoLaDaPorInexistente()
    {
        var accion = () => CreateSut().ExistsAsync("ruta-sin-barra.pdf");

        await accion.Should().ThrowAsync<Exception>();
    }

    private BlobStorageService CreateSut() => new(_serviceClientMock.Object, _loggerMock.Object);
}
