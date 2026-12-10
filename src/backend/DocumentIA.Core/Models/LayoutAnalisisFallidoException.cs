namespace DocumentIA.Core.Models;

/// <summary>
/// Document Intelligence Layout devolvio el analisis en estado failed o canceled (AB#100950).
/// Conserva el error.code de DI para distinguir un fallo del servicio, que merece reintento, de
/// un documento que DI no puede analizar. Hereda de InvalidOperationException para no romper a
/// quien ya capturaba ese tipo.
/// </summary>
public class LayoutAnalisisFallidoException : InvalidOperationException
{
    private static readonly HashSet<string> CodigosDeServicio = new(StringComparer.OrdinalIgnoreCase)
    {
        "InternalServerError",
        "ServiceUnavailable",
        "Timeout",
        "TooManyRequests",
        "canceled"
    };

    /// <summary>error.code de la respuesta de DI o, si no lo trae, el estado del analisis.</summary>
    public string CodigoServicio { get; }

    /// <summary>El fallo es del servicio, no del documento: se puede reintentar.</summary>
    public bool EsErrorDeServicio => EsCodigoDeServicio(CodigoServicio);

    public LayoutAnalisisFallidoException(string codigoServicio, string message)
        : base(message)
    {
        CodigoServicio = codigoServicio;
    }

    public static bool EsCodigoDeServicio(string? codigo)
        => !string.IsNullOrWhiteSpace(codigo) && CodigosDeServicio.Contains(codigo);
}
