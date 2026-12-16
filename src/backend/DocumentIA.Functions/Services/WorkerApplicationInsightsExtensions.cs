using Microsoft.ApplicationInsights.Extensibility;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.ApplicationInsights;

namespace DocumentIA.Functions.Services;

/// <summary>
/// Registro de Application Insights en el worker aislado. Vive fuera de Program.cs para poder
/// probar el filtro de niveles y el muestreo sin arrancar el host.
/// </summary>
public static class WorkerApplicationInsightsExtensions
{
    /// <summary>Prefijo de las categorías de ILogger del código propio.</summary>
    public const string CategoriaPropia = "DocumentIA";

    // Mismo objetivo que trae el SDK por defecto, por instancia.
    private const double MaxItemsPorSegundo = 5;

    public static IServiceCollection AddWorkerApplicationInsights(this IServiceCollection services)
    {
        // El muestreo adaptativo por defecto se desactiva aquí y se vuelve a montar más abajo
        // con las trazas y las excepciones fuera.
        services.AddApplicationInsightsTelemetryWorkerService(options => options.EnableAdaptiveSampling = false);
        services.ConfigureFunctionsApplicationInsights();

        // host.json no gobierna los logs del worker: el SDK añade una regla que corta en Warning
        // todo lo que va a Application Insights. Se conserva para el resto de categorías y se
        // baja a Information solo para el código propio (AB#101246).
        services.Configure<LoggerFilterOptions>(options => options.Rules.Add(new LoggerFilterRule(
            typeof(ApplicationInsightsLoggerProvider).FullName,
            CategoriaPropia,
            LogLevel.Information,
            filter: null)));

        // Mismo reparto que el SDK (eventos por un lado, el resto por otro), pero sin muestrear
        // trazas ni excepciones: un aviso suelto no debe perderse en un pico de dependencias.
        services.Configure<TelemetryConfiguration>(configuration =>
        {
            var cadena = configuration.DefaultTelemetrySink.TelemetryProcessorChainBuilder;
            cadena.UseAdaptiveSampling(MaxItemsPorSegundo, excludedTypes: "Event;Trace;Exception");
            cadena.UseAdaptiveSampling(MaxItemsPorSegundo, includedTypes: "Event");
            cadena.Build();
        });

        return services;
    }
}
