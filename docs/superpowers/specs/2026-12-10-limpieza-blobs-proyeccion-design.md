# Limpieza de blobs sin cargar la entidad Documentos (AB#100951) · diseño corto

Fecha: 2026-12-10 · Bug AB#100951 (P1) · Rama `bugfix/100951-limpieza-blobs-proyeccion` · Tamaño: cambio pequeño.

## Problema

`BlobCleanupTimerTrigger` (03:00 UTC, 04:00 en Madrid) pide los candidatos con
`DocumentoRepository.GetDocumentosConBlobExpiradosAsync`, que materializa la entidad entera con
tracking, incluidos los LOB de markdown (`NormalizacionMarkdownGzip` y `NormalizacionMarkdownCompressed`).
En PRO, con lotes de 5000 sobre un S0, eso dio 329 s y 13.727 lecturas físicas (Query Store, 14/10).
Además vació la caché y provocó timeouts en `GetByMD5Async` del `MarkdownResolver`, que trae
`Include(Resultado)` aunque solo usa las cuatro columnas de markdown. Cada documento limpiado se
guarda con `UpdateAsync(entidad)`, que reescribe toda la fila.

## Estado medido (2026-12-10, solo lectura)

- El atraso histórico (71.776 filas del backfill del 9/10) se vació el 9/11: 5000 por noche del 12/10 al 8/11.
- Desde el 10/11, el ciclo procesa entre 0 y 50 documentos por noche, con picos de 1.561 (4/12), 2.171 (7/12) y 539 (8/12).
- Hoy hay 44 documentos con blob en PRO y ninguno vencido.
- `ensure-app-settings.ps1` no sobrescribe un setting que ya existe. PRO conserva `BlobRetention__BatchSize=5000` y DEV y PRE `2000`, cambie lo que cambie en `entorno.yml`.

## Diseño

1. **Candidatos proyectados.**
   - `GetDocumentosConBlobExpiradosAsync(int top)` pasa a devolver `IReadOnlyList<BlobExpirado>`, un record nuevo en `DocumentIA.Data` con `Id`, `RutaBlobStorage` y `TamanoBytes`.
   - La consulta usa `AsNoTracking`, con el mismo filtro, ordenada por `FechaExpiracionBlob` y despues por `Id`, y admite un cursor opcional (`despuesDe`) que devuelve solo los documentos posteriores en ese orden.
   - No carga LOB ni `Include`.
   - `Id`, `RutaBlobStorage` y `FechaExpiracionBlob` salen del índice `(FechaExpiracionBlob, RutaBlobStorage)`. `TamanoBytes` añade un key lookup sobre columnas de fila, sin páginas LOB.
2. **Escritura dirigida.**
   - `LimpiarRutaBlobAsync(int id)` hace `ExecuteUpdateAsync` sobre `RutaBlobStorage = null` y `FechaActualizacion = UtcNow`, filtrando por `Id` y por `RutaBlobStorage != null`.
   - El trigger deja de llamar a `UpdateAsync(entidad)`.
   - El proveedor InMemory no soporta `ExecuteUpdate`; se prueba con SQLite, como `ActualizarMarkdownSiMejoraAsync` (AB#100250).
3. **Lotes acotados en código.**
   - El trigger usa `Math.Clamp(BlobRetention:BatchSize, 1, 1000)`, con 200 por defecto si falta o es menor o igual que 0, como hoy.
   - El trigger encadena lotes mientras el anterior venga lleno, hasta 10 lotes por ciclo (constante en código).
   - Si se alcanza el tope de lotes y el último venía lleno, se registra un aviso. Lo que quede se recoge la noche siguiente.
   - Cada lote se pide a partir del ultimo documento visto. Las filas con error conservan la ruta pero no se repiten en el mismo ciclo ni lo cortan; se reintentan en el ciclo siguiente. Decision tomada en la revision final: cortar el ciclo por un error dejaba la limpieza en un lote por noche si una fila fallaba siempre.
   - Telemetría: se mantiene el evento `BlobCleanupCycle` con sus métricas y se añade `lotes`.
   - El tope en código hace que el valor vigente en los app settings (5000 o 2000) deje de importar, sin depender de la pipeline.
4. **Configuración alineada.**
   - `entorno.yml` pasa a `1000` en DEV, PRE y PRO, para los entornos nuevos.
   - El contrato admite `["1000", "2000", "5000"]` para no romper la validación de los entornos que ya tienen valor.
   - `set-app-settings.ps1` pasa a `1000`.
   - No se fuerza el valor en los "settings decisivos": no hace falta, por el tope en código.
5. **Resolutor de markdown.**
   - `GetMarkdownPersistidoAsync(string? sha256, string? md5)` devuelve un record `MarkdownPersistido` con `NormalizacionMarkdownGzip`, `NormalizacionMarkdownCompressed`, `MarkdownPaginas` y `MarkdownCompleto`.
   - Busca primero por SHA256 y, si no lo encuentra, por MD5, igual que el orden actual de `BuscarFilaAsync`. No incluye `Resultado`.
   - `GetBySHA256Async` y `GetByMD5Async` no cambian para el resto de llamadores, que sí usan la entidad. `GetByMD5Async` se queda sin uso: se elimina de la interfaz si nadie más lo llama.

## Fuera de alcance

- Índices nuevos o migraciones: el índice existente basta para la proyección.
- Bajar de tier el S0 o cambiar el cron.
- El orden de las operaciones en el blob (existe, borrar, auditar).

## Pruebas (Unit)

- Repositorio con InMemory: la proyección devuelve solo vencidos con ruta, en orden, respetando `top`.
- Repositorio con SQLite: `LimpiarRutaBlobAsync` pone a null la ruta y no toca las columnas de markdown. `GetMarkdownPersistidoAsync` prefiere SHA256 y usa MD5 como respaldo.
- Trigger con mocks:
  - Cuatro casos de lotes: el tope de 1000 con `BatchSize=5000`; el encadenado de lotes llenos que para con uno incompleto; el tope de 10 lotes con su aviso; un lote con errores sigue a partir del ultimo documento visto sin repetir la fila que fallo.
  - Los casos actuales (no encontrado, eliminado, error) adaptados a `BlobExpirado` y `LimpiarRutaBlobAsync`.
- `MarkdownResolverTests` adaptados al método nuevo.

## Verificación y despliegue

- Build sin warnings nuevos, Unit en verde y `dotnet format --verify-no-changes` limpio.
- No va en la v1.2.0, que se despliega en PRO el 2026-12-10 por la tarde. Va en la release siguiente.
- Criterio 5 del bug, tras desplegar en PRO: una semana de Query Store sin ejecuciones de más de 30 s entre las 03:00 y las 03:30 UTC (04:00-04:30 en Madrid), y ningún "Failed executing DbCommand" por MD5 en la hora siguiente.

## Impacto documental previsto

- Técnica: `docs/05_MANUAL_USO_CONFIGURACION.md` y `docs/manuales/MANUAL_CONFIGURACION.md` (BatchSize y tope).
- Arquitectura: `docs/infraestructura/INFRAESTRUCTURA_REAL_DESPLEGADA.md` (tabla de settings).
- Funcional: ninguno; el comportamiento visible no cambia.
- Explotación: se revisa en el cierre si el runbook menciona el lote de 5000.
