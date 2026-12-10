using DocumentIA.Data.Context;
using DocumentIA.Data.Entities;
using DocumentIA.Data.Repositories;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace DocumentIA.Tests.Unit.Repositories;

/// <summary>
/// Limpieza de blobs sin materializar la entidad (AB#100951): los candidatos se proyectan a
/// Id, ruta y tamano, y la ruta se anula con un UPDATE dirigido. Va sobre SQLite en memoria
/// porque ExecuteUpdateAsync lanza con el proveedor InMemory.
/// </summary>
public sealed class DocumentoRepositoryBlobExpiradoTests : IDisposable
{
    private readonly SqliteConnection _conn;
    private readonly DocumentIADbContext _ctx;
    private readonly DocumentoRepository _repo;

    public DocumentoRepositoryBlobExpiradoTests()
    {
        _conn = new SqliteConnection("DataSource=:memory:");
        _conn.Open();
        var opciones = new DbContextOptionsBuilder<DocumentIADbContext>().UseSqlite(_conn).Options;
        _ctx = new DocumentIADbContext(opciones);
        _ctx.Database.EnsureCreated();
        _repo = new DocumentoRepository(_ctx);
    }

    public void Dispose()
    {
        _ctx.Dispose();
        _conn.Dispose();
    }

    private async Task<DocumentoEntity> SembrarAsync(string? ruta, DateTime? expiracion, long tamano = 10)
    {
        var sha = Guid.NewGuid().ToString("N");
        var doc = new DocumentoEntity
        {
            Guid = Guid.NewGuid().ToString(),
            NombreArchivo = "doc.pdf",
            SHA256 = sha,
            MD5 = "md5-" + sha,
            CRC32 = "AABBCCDD",
            Estado = "OK",
            TamanoBytes = tamano,
            RutaBlobStorage = ruta,
            FechaExpiracionBlob = expiracion,
            NormalizacionMarkdownGzip = new byte[] { 1, 2, 3 },
            MarkdownPaginas = 4,
            MarkdownCompleto = true
        };
        _ctx.Documentos.Add(doc);
        await _ctx.SaveChangesAsync();
        _ctx.ChangeTracker.Clear();
        return doc;
    }

    [Fact]
    public async Task GetDocumentosConBlobExpiradosAsync_DevuelveSoloVencidosConRutaEnOrden()
    {
        var ahora = DateTime.UtcNow;
        var b = await SembrarAsync("c/b.pdf", ahora.AddDays(-2), 20);
        var a = await SembrarAsync("c/a.pdf", ahora.AddDays(-3), 30);
        await SembrarAsync(null, ahora.AddDays(-4));
        await SembrarAsync("c/futuro.pdf", ahora.AddDays(1));

        var resultado = await _repo.GetDocumentosConBlobExpiradosAsync(10);

        resultado.Select(r => (r.Id, r.RutaBlobStorage, r.TamanoBytes)).Should().Equal(
            (a.Id, "c/a.pdf", 30L),
            (b.Id, "c/b.pdf", 20L));
    }

    [Fact]
    public async Task GetDocumentosConBlobExpiradosAsync_RespetaTop()
    {
        var ahora = DateTime.UtcNow;
        await SembrarAsync("c/1.pdf", ahora.AddDays(-3));
        await SembrarAsync("c/2.pdf", ahora.AddDays(-2));
        await SembrarAsync("c/3.pdf", ahora.AddDays(-1));

        var resultado = await _repo.GetDocumentosConBlobExpiradosAsync(2);

        resultado.Should().HaveCount(2);
    }

    [Fact]
    public async Task GetDocumentosConBlobExpiradosAsync_DespuesDe_SigueTrasElCursor()
    {
        // El backfill dejo muchas filas con la misma FechaExpiracionBlob: el desempate es el Id.
        var misma = DateTime.UtcNow.AddDays(-5);
        var d1 = await SembrarAsync("c/1.pdf", misma);
        var d2 = await SembrarAsync("c/2.pdf", misma);
        var d3 = await SembrarAsync("c/3.pdf", misma);
        var d4 = await SembrarAsync("c/4.pdf", misma.AddDays(1));

        var primero = await _repo.GetDocumentosConBlobExpiradosAsync(2);
        var segundo = await _repo.GetDocumentosConBlobExpiradosAsync(2, primero[^1]);

        primero.Select(r => r.Id).Should().Equal(d1.Id, d2.Id);
        segundo.Select(r => r.Id).Should().Equal(d3.Id, d4.Id);
    }

    [Fact]
    public async Task LimpiarRutaBlobAsync_SoloAnulaRutaYFecha()
    {
        var doc = await SembrarAsync("c/x.pdf", DateTime.UtcNow.AddDays(-1), 77);

        var filas = await _repo.LimpiarRutaBlobAsync(doc.Id);

        filas.Should().Be(1);
        var leido = await _ctx.Documentos.AsNoTracking().SingleAsync(d => d.Id == doc.Id);
        leido.RutaBlobStorage.Should().BeNull();
        leido.FechaActualizacion.Should().NotBeNull();
        leido.NormalizacionMarkdownGzip.Should().Equal(1, 2, 3);
        leido.MarkdownPaginas.Should().Be(4);
        leido.MarkdownCompleto.Should().BeTrue();
        leido.Estado.Should().Be("OK");
        leido.TamanoBytes.Should().Be(77);
    }

    [Fact]
    public async Task LimpiarRutaBlobAsync_RutaYaNula_DevuelveCero()
    {
        var doc = await SembrarAsync(null, DateTime.UtcNow.AddDays(-1));

        var filas = await _repo.LimpiarRutaBlobAsync(doc.Id);

        filas.Should().Be(0);
    }
}
