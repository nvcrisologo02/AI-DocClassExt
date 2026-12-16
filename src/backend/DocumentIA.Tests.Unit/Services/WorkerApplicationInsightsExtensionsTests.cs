#nullable enable
using DocumentIA.Functions.Services;
using FluentAssertions;
using Microsoft.ApplicationInsights.Channel;
using Microsoft.ApplicationInsights.DataContracts;
using Microsoft.ApplicationInsights.Extensibility;
using Microsoft.ApplicationInsights.WindowsServer.TelemetryChannel;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace DocumentIA.Tests.Unit.Services;

/// <summary>
/// Prueba el registro real de Application Insights del worker (AB#101246): qué niveles de
/// ILogger llegan al canal de telemetría y qué tipos quedan fuera del muestreo adaptativo.
/// </summary>
public class WorkerApplicationInsightsExtensionsTests
{
    private sealed class CanalEnMemoria : ITelemetryChannel
    {
        public List<ITelemetry> Enviados { get; } = new();
        public bool? DeveloperMode { get; set; }
        public string EndpointAddress { get; set; } = string.Empty;
        public void Send(ITelemetry item) { lock (Enviados) { Enviados.Add(item); } }
        public void Flush() { }
        public void Dispose() { }
    }

    private static (ServiceProvider Proveedor, CanalEnMemoria Canal) Construir()
    {
        var canal = new CanalEnMemoria();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ApplicationInsights:ConnectionString"] = "InstrumentationKey=00000000-0000-0000-0000-000000000000",
            })
            .Build();

        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddSingleton<ITelemetryChannel>(canal);
        services.AddWorkerApplicationInsights();
        // Mismo registro de logging que Program.cs.
        services.AddLogging(builder => builder.SetMinimumLevel(LogLevel.Information));

        return (services.BuildServiceProvider(), canal);
    }

    private static List<TraceTelemetry> Trazas(CanalEnMemoria canal)
    {
        lock (canal.Enviados) { return canal.Enviados.OfType<TraceTelemetry>().ToList(); }
    }

    [Fact]
    public async Task Information_de_una_categoria_DocumentIA_llega_a_application_insights()
    {
        var (proveedor, canal) = Construir();
        await using var _ = proveedor;
        var logger = proveedor.GetRequiredService<ILoggerFactory>()
            .CreateLogger("DocumentIA.Functions.Services.Ejemplo");

        logger.LogInformation("traza informativa propia");

        Trazas(canal).Should().ContainSingle(t => t.Message == "traza informativa propia")
            .Which.SeverityLevel.Should().Be(SeverityLevel.Information);
    }

    [Fact]
    public async Task Information_de_categorias_ajenas_no_llega_pero_su_warning_si()
    {
        var (proveedor, canal) = Construir();
        await using var _ = proveedor;
        var logger = proveedor.GetRequiredService<ILoggerFactory>()
            .CreateLogger("Microsoft.EntityFrameworkCore.Query");

        logger.LogInformation("ruido de framework");
        logger.LogWarning("aviso de framework");

        var trazas = Trazas(canal);
        trazas.Should().NotContain(t => t.Message == "ruido de framework");
        trazas.Should().ContainSingle(t => t.Message == "aviso de framework");
    }

    [Fact]
    public async Task Debug_de_una_categoria_DocumentIA_no_llega()
    {
        var (proveedor, canal) = Construir();
        await using var _ = proveedor;
        var logger = proveedor.GetRequiredService<ILoggerFactory>()
            .CreateLogger("DocumentIA.Functions.Services.Ejemplo");

        logger.LogDebug("detalle de depuracion");

        Trazas(canal).Should().NotContain(t => t.Message == "detalle de depuracion");
    }

    [Fact]
    public async Task El_muestreo_adaptativo_excluye_trazas_y_excepciones_y_mantiene_los_eventos_aparte()
    {
        var (proveedor, _) = Construir();
        await using var __ = proveedor;
        var configuracion = proveedor.GetRequiredService<TelemetryConfiguration>();

        var muestreos = configuracion.DefaultTelemetrySink.TelemetryProcessors
            .OfType<AdaptiveSamplingTelemetryProcessor>()
            .ToList();

        muestreos.Should().HaveCount(2, "se conserva el reparto por defecto: eventos por un lado y el resto por otro");
        var general = muestreos.Single(m => string.IsNullOrEmpty(m.IncludedTypes));
        general.ExcludedTypes.Split(';').Should().Contain(new[] { "Event", "Trace", "Exception" });
        muestreos.Single(m => !string.IsNullOrEmpty(m.IncludedTypes))
            .IncludedTypes.Should().Be("Event");
    }
}
