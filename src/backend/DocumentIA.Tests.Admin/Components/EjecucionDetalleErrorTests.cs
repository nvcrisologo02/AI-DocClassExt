using Bunit;
using DocumentIA.Admin.Components.Monitor;
using DocumentIA.Admin.Services;
using FluentAssertions;

namespace DocumentIA.Tests.Admin.Components;

/// <summary>
/// AB#100950: un fallo al obtener el texto tiene que leerse en el Monitor como lo que es: el motivo
/// como etiqueta y el mensaje completo, sin truncar, en un desplegable.
/// </summary>
public class EjecucionDetalleErrorTests : TestContext
{
    private const string Mensaje =
        "No se pudo obtener el texto del documento: LayoutError (InternalServerError): LayoutAnalisisFallidoException: DI layout terminó en estado 'failed'. Reintentar más tarde.";

    [Fact]
    public void Detalle_ConMotivoError_MuestraEtiquetaYMensajeEnDesplegable()
    {
        var detalle = new EjecucionDetalleDto
        {
            Id = 1,
            EjecucionGuid = "g",
            Resultado = new ResultadoDetalleDto
            {
                Estado = "PENDIENTE_REINTENTO",
                MensajeError = Mensaje,
                MotivoError = "LayoutError (InternalServerError)"
            }
        };

        var cut = RenderComponent<EjecucionDetalle>(p => p.Add(c => c.Detalle, detalle));

        cut.FindAll("span.badge").Select(b => b.TextContent.Trim())
            .Should().Contain("LayoutError (InternalServerError)");
        var desplegable = cut.Find("details");
        desplegable.QuerySelector("summary")!.TextContent.Trim().Should().Be("Ver mensaje completo");
        desplegable.TextContent.Should().Contain(Mensaje);
    }

    [Fact]
    public void Detalle_SinMotivoError_MuestraMensajePlano()
    {
        var detalle = new EjecucionDetalleDto
        {
            Id = 1,
            EjecucionGuid = "g",
            Resultado = new ResultadoDetalleDto { Estado = "ERROR", MensajeError = "Error antiguo" }
        };

        var cut = RenderComponent<EjecucionDetalle>(p => p.Add(c => c.Detalle, detalle));

        cut.FindAll("details").Should().BeEmpty();
        cut.FindAll("div.text-danger").Select(d => d.TextContent.Trim()).Should().Contain("Error antiguo");
    }
}
