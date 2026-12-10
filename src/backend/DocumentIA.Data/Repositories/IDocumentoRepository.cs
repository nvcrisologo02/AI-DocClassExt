using DocumentIA.Data.Entities;

namespace DocumentIA.Data.Repositories;

/// <summary>
/// Proyeccion minima del documento que coincide con un MD5: lo unico que necesita la
/// verificacion de duplicados previa a la descarga desde GDC (AB#100863).
/// </summary>
public sealed record DocumentoDuplicadoMd5(int Id, string SHA256);

/// <summary>
/// Proyeccion minima de un documento con blob vencido: lo unico que necesita la limpieza
/// nocturna. Cargar la entidad arrastraba los LOB de markdown y saturaba el S0 (AB#100951).
/// </summary>
public sealed record BlobExpirado(int Id, string RutaBlobStorage, long TamanoBytes, DateTime FechaExpiracionBlob);

/// <summary>
/// Las cuatro columnas de markdown persistido de un documento: lo unico que lee el resolutor de
/// markdown. Sin la entidad ni su Resultado (AB#100951).
/// </summary>
public sealed record MarkdownPersistido(byte[]? Gzip, string? Base64, int? Paginas, bool Completo);

public interface IDocumentoRepository
{
    Task<DocumentoEntity?> GetByIdAsync(int id);
    Task<DocumentoEntity?> GetByGuidAsync(string guid);
    Task<DocumentoEntity?> GetBySHA256Async(string sha256);

    /// <summary>
    /// Markdown persistido del documento, buscado por SHA256 y, si no se indica o no hay fila,
    /// por MD5. Una fila encontrada por SHA256 se devuelve aunque no tenga markdown. Null si no
    /// hay fila o no se indica ninguna clave (AB#100951).
    /// </summary>
    Task<MarkdownPersistido?> GetMarkdownPersistidoAsync(string? sha256, string? md5);

    /// <summary>
    /// Devuelve Id y SHA256 del documento con ese MD5 sin cargar la entidad ni su Resultado,
    /// o null si no existe. Resuelto en el indice IX_Documentos_MD5 (AB#100863).
    /// </summary>
    Task<DocumentoDuplicadoMd5?> GetDuplicadoByMD5Async(string md5);
    Task<DocumentoEntity?> GetByCorrelationIdAsync(string correlationId);
    Task<IEnumerable<DocumentoEntity>> GetAllAsync();
    Task<IEnumerable<DocumentoEntity>> GetByEstadoAsync(string estado);
    /// <summary>
    /// Documentos con blob y fecha de expiracion vencida, por orden de expiracion e Id, proyectados
    /// sin tracking ni columnas LOB (AB#100951). Con top menor o igual que 0 se usa 200. Con
    /// despuesDe, solo los posteriores a ese documento en ese orden: el ciclo de limpieza recorre
    /// asi cada fila una vez, aunque alguna falle y conserve la ruta.
    /// </summary>
    Task<IReadOnlyList<BlobExpirado>> GetDocumentosConBlobExpiradosAsync(int top, BlobExpirado? despuesDe = null);

    /// <summary>
    /// Anula la ruta del blob del documento con un UPDATE dirigido que no toca el resto de la fila.
    /// Devuelve las filas afectadas: 0 si no existe o ya no tenia ruta (AB#100951).
    /// </summary>
    Task<int> LimpiarRutaBlobAsync(int id);
    Task<DocumentoEntity> AddAsync(DocumentoEntity documento);
    Task UpdateAsync(DocumentoEntity documento);
    Task DeleteAsync(int id);
    Task<bool> ExistsBySHA256Async(string sha256);

    /// <summary>
    /// Escribe el markdown solo si mejora la cobertura persistida, o si se fuerza. Devuelve las
    /// filas afectadas: 0 cuando no hay fila para ese SHA256 o lo persistido ya es igual o mejor.
    /// Nunca degrada: un markdown de cobertura desconocida solo lo sustituye uno completo. La
    /// condicion va en el propio UPDATE para que dos ejecuciones concurrentes del mismo documento
    /// no se pisen (AB#100250).
    /// </summary>
    Task<int> ActualizarMarkdownSiMejoraAsync(
        string sha256, byte[] gzip, string base64, int paginas, bool completo, bool forzar);
}
