#nullable enable
using DocumentIA.Core.Models;
using DocumentIA.Data.Context;
using DocumentIA.Data.Entities;
using DocumentIA.Data.Repositories;
using DocumentIA.Functions.Activities;
using DocumentIA.Functions.Services.Abstractions;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Moq;

namespace DocumentIA.Tests.Unit.Activities;

/// <summary>
/// AB#101437: dos persistencias del mismo documento (mismo SHA256) que se solapan. Cada
/// actividad lleva su propio contexto, como en Durable, sobre la misma base SQLite (el
/// proveedor InMemory no aplica el indice unico ni cuenta filas afectadas). La segunda
/// persistencia se cuela entre la lectura y la escritura de la primera.
/// </summary>
public sealed class PersistirActivityConcurrenciaTests : IDisposable
{
    private const string Sha = "sha-concurrente";

    private readonly SqliteConnection _conn;
    private readonly DbContextOptions<DocumentIADbContext> _opciones;
    private readonly List<DocumentIADbContext> _contextos = new();

    public PersistirActivityConcurrenciaTests()
    {
        _conn = new SqliteConnection("DataSource=:memory:");
        _conn.Open();
        _opciones = new DbContextOptionsBuilder<DocumentIADbContext>().UseSqlite(_conn).Options;
        NuevoContexto().Database.EnsureCreated();
    }

    public void Dispose()
    {
        foreach (var ctx in _contextos)
        {
            ctx.Dispose();
        }

        _conn.Dispose();
    }

    private DocumentIADbContext NuevoContexto()
    {
        var ctx = new DocumentIADbContext(_opciones);
        _contextos.Add(ctx);
        return ctx;
    }

    private static PersistirInput NuevaEntrada() => new()
    {
        Salida = new ContratoSalida
        {
            Identificacion = new Identificacion
            {
                Documento = "doc.pdf",
                Guid = Guid.NewGuid().ToString(),
                Tipologia = "NDS",
                FechaProceso = DateTime.UtcNow
            },
            Integridad = new Integridad { SHA256 = Sha, MD5 = "md5", CRC32 = "AABBCCDD" },
            Resultado = new ResultadoFinal { Estado = "OK", ConfianzaGlobal = 0.9 }
        }
    };

    private static PersistirActivity CrearActividad(DocumentIADbContext ctx, IDocumentoRepository documentoRepo)
        => new(
            new Mock<ILogger<PersistirActivity>>().Object,
            documentoRepo,
            new DocumentoEjecucionRepository(ctx),
            new AuditoriaRepository(ctx),
            ctx,
            new Mock<ITelemetryService>().Object,
            new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["BlobRetention:DefaultDays"] = "90" })
                .Build());

    private Task PersistirSinInterferenciaAsync()
    {
        var ctx = NuevoContexto();
        return CrearActividad(ctx, new DocumentoRepository(ctx)).Run(NuevaEntrada());
    }

    /// <summary>
    /// Repositorio real al que, justo despues de su primera lectura por SHA256, se le
    /// adelanta otra persistencia completa del mismo documento.
    /// </summary>
    private IDocumentoRepository RepositorioAdelantadoTrasLaPrimeraLectura(DocumentIADbContext ctx)
    {
        var real = new DocumentoRepository(ctx);
        var adelantado = false;
        var mock = new Mock<IDocumentoRepository>();
        mock.Setup(r => r.GetBySHA256Async(It.IsAny<string>()))
            .Returns(async (string sha) =>
            {
                var documento = await real.GetBySHA256Async(sha);
                if (!adelantado)
                {
                    adelantado = true;
                    await PersistirSinInterferenciaAsync();
                }

                return documento;
            });
        mock.Setup(r => r.AddAsync(It.IsAny<DocumentoEntity>())).Returns((DocumentoEntity d) => real.AddAsync(d));
        mock.Setup(r => r.UpdateAsync(It.IsAny<DocumentoEntity>())).Returns((DocumentoEntity d) => real.UpdateAsync(d));
        return mock.Object;
    }

    [Fact]
    public async Task Run_ReprocesoSolapadoDelMismoDocumento_TerminaYRegistraSuEjecucion()
    {
        await PersistirSinInterferenciaAsync(); // el documento ya existe, con su resultado
        var ctx = NuevoContexto();
        var sut = CrearActividad(ctx, RepositorioAdelantadoTrasLaPrimeraLectura(ctx));

        await sut.Run(NuevaEntrada());

        var lectura = NuevoContexto();
        (await lectura.DocumentoEjecuciones.CountAsync()).Should().Be(3); // alta + adelantada + esta
        (await lectura.ResultadosProcesamiento.CountAsync()).Should().Be(1);
        (await lectura.Documentos.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task Run_AltaSolapadaDelMismoDocumento_TerminaSinDuplicarElDocumento()
    {
        var ctx = NuevoContexto();
        var sut = CrearActividad(ctx, RepositorioAdelantadoTrasLaPrimeraLectura(ctx));

        await sut.Run(NuevaEntrada());

        var lectura = NuevoContexto();
        (await lectura.Documentos.CountAsync()).Should().Be(1);
        (await lectura.DocumentoEjecuciones.CountAsync()).Should().Be(2);
        (await lectura.ResultadosProcesamiento.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task Run_FalloDeEscrituraPersistente_LanzaTrasTresIntentos()
    {
        var ctx = NuevoContexto();
        var mock = new Mock<IDocumentoRepository>();
        mock.Setup(r => r.GetBySHA256Async(Sha)).ReturnsAsync((DocumentoEntity?)null);
        mock.Setup(r => r.AddAsync(It.IsAny<DocumentoEntity>())).ThrowsAsync(new DbUpdateException("fallo"));
        var sut = CrearActividad(ctx, mock.Object);

        var act = () => sut.Run(NuevaEntrada());

        await act.Should().ThrowAsync<DbUpdateException>();
        mock.Verify(r => r.AddAsync(It.IsAny<DocumentoEntity>()), Times.Exactly(3));
        (await NuevoContexto().DocumentoEjecuciones.CountAsync()).Should().Be(0);
    }
}
