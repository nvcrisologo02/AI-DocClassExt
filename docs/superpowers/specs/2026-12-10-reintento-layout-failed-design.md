# Reintento ante Layout `failed` y salida en PENDIENTE_REINTENTO (AB#100950) — diseño corto

Fecha: 2026-12-10 · Línea: core · Rama: `bugfix/100950-reintento-layout-di-failed` (worktree `documento-ia-backlog`, desde develop f04f3a08) · Tamaño: cambio pequeño.

## Problema y causa raíz

En PRO, 29 ejecuciones en 7 días acabaron en ERROR porque Document Intelligence devolvió el análisis `prebuilt-layout` en estado `failed` con `error.code = InternalServerError`, que es un fallo del servicio y no del documento.

- `AzureDocumentIntelligenceLayoutMarkdownProvider` (sondeo, líneas 157-160) lanza `InvalidOperationException` ante `failed` o `canceled`, sin reintentar y sin leer `error.code`.
- `CausaSinContenido.DesdeExcepcion` lo trata como `LayoutError` sin `CodigoHttp`, de modo que `EsTransitoria` vale false y el orquestador cierra en ERROR.
- Desde que se abrió el bug, un LayoutError con HTTP 429 o 5xx ya es transitorio. El hueco que queda es el `failed` que llega dentro de un 200 del sondeo.
- `Recortar` limita `Detalle` a 300 caracteres, así que `MensajeError` sale truncado desde el origen. Además, el Monitor no recibe el Motivo.

## Diseño

Commit 1: reintento y estado final.

1. Nueva excepción `LayoutAnalisisFallidoException` en Core, con `CodigoServicio` (el `error.code` de DI, o el estado si no lo hay) y `EsErrorDeServicio`. Son de servicio `InternalServerError`, `ServiceUnavailable`, `Timeout`, `TooManyRequests` y el estado `canceled`; el resto (`InvalidRequest`, `InvalidContent`, `InvalidArgument`…) es error del documento.
2. Proveedor: ante `failed` o `canceled` se lee `error.code`. Si es de servicio y quedan intentos, se espera y se relanza el análisis completo (POST y sondeo) con su propio plazo. Si no es de servicio, o se agotan los intentos, se lanza `LayoutAnalisisFallidoException`. Cada reintento deja un `LogWarning` con el código y el número de intento.
3. Configuración en `DocumentIntelligenceSettings` (sección `DocumentIntelligence`): `LayoutReintentosFailed` (2 por defecto, 0 lo desactiva) y `LayoutEsperaReintentoMs` (2000 por defecto). Con estos valores por defecto no hace falta ningún app setting nuevo; se documentan en `docs/manuales/MANUAL_CONFIGURACION.md` §9, que es donde viven los ajustes `DocumentIntelligence__*` (nota de implementación: la primera versión de este diseño apuntaba a `FUENTE_VERDAD_CONFIGURACION.md`, que no trata app settings).
4. `CausaSinContenido` incorpora `CodigoServicio` (string?). `DesdeExcepcion` mapea la nueva excepción a `LayoutError` con ese código. `EsTransitoria` suma `LayoutError` con código de servicio. `Describir()` produce `LayoutError (InternalServerError): …`.
5. Resultado: con los reintentos agotados, la ejecución acaba en PENDIENTE_REINTENTO por la ruta que ya existe (`ResolverCierreSinContenido`). Un `failed` por error del documento sigue terminando en ERROR.

Commit 2: Monitor.

6. `Resultado` del contrato incorpora `MotivoError` (string?, por ejemplo `LayoutError (InternalServerError)`), que rellena el orquestador cuando cierra por causa sin contenido. Se expone en `EjecucionesAdminFunction`.
7. `MaxDetalle` pasa de 300 a 2000 caracteres, para que el mensaje lleve el cuerpo de DI completo.
8. `EjecucionDetalle.razor` muestra `MotivoError` como etiqueta y `MensajeError` completo en un `<details>` plegado. Las ejecuciones antiguas, sin `MotivoError`, siguen mostrando el mensaje como hasta ahora.

## Tests (TDD)

- Unit, proveedor con `HttpMessageHandler` falso: `failed` + InternalServerError y luego `succeeded` devuelve markdown con 2 POST; `failed` + InternalServerError repetido agota los intentos y lanza la excepción con código de servicio; `failed` + InvalidContent no reintenta (1 POST); con `LayoutReintentosFailed = 0` no hay reintento.
- Unit, modelo: `DesdeExcepcion` y `EsTransitoria` según el código de servicio; texto de `Describir()`.
- Unit, orquestador: causa con código de servicio → PENDIENTE_REINTENTO, y `MotivoError` relleno.
- Admin: el detalle con `MotivoError` muestra la etiqueta y el desplegable; sin él, el mensaje plano.

## Fuera de alcance y riesgos

- Clasificación con DI (`AzureDocumentIntelligenceClasificarProvider`, línea 119): tiene el mismo patrón, pero no forma parte del bug. Se anota como posible WI, sin crearlo.
- Coste: un reintento vuelve a facturar las páginas de Layout. Con 2 intentos como máximo y unos 4 casos al día, es despreciable.
- Latencia: hasta 2 × (espera + análisis) más por cada llamada a Layout. Con un `failed` persistente, el Layout previo a la clasificación y el salvavidas de `HybridTdnClasificarProvider.EnsureMarkdownContextAsync` llaman los dos, así que salen hasta 6 análisis por ejecución (antes 2) y, en el peor caso, unos 6 min dentro de `ClasificarActivity` con `TimeoutSeconds = 120`. Queda por debajo del `functionTimeout` por defecto (30 min). Evitar la segunda tanda (que el salvavidas no llame a Layout si ya hay una causa de fallo) queda como mejora posible, fuera de esta rama.
- Validación en DEV simulando el `failed` y comprobación en PRO tras la release (criterio 5 del bug): no se hace en esta rama.

## Impacto documental previsto

Técnica: `docs/manuales/MANUAL_CONFIGURACION.md` y `docs/guias/PERFORMANCE_TUNING.md` (dos claves nuevas), `docs/contratos/CONTRATO_API_HTTP.md` y `docs/03_DISENO_TECNICO_DETALLADO.md` (`MotivoError` y el motivo nuevo). Funcional: `docs/02_ANALISIS_FUNCIONAL.md`, si describe los estados ante fallo de Layout (se comprueba al cerrar). Arquitectura y explotación: ninguno previsto (`TROUBLESHOOTING_DIAGNOSTICO.md` se revisa al cerrar).
