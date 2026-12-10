# Contrato de la API HTTP — DocumentIA

> Última revisión: 2026-11-22 (AB#101447, contraste con los triggers HTTP, `ContratoEntrada`, `ContratoSalida` y las funciones `Admin_*`). El deployment generativo depende del entorno: DEV usa `gpt-5.6-luna` desde el 2026-11-20 (ADR-004) y PRE y PRO siguen con el deployment `gpt-4o-mini` (modelo gpt-4.1-mini) hasta la siguiente release; el pipeline fija `PromptDefaults__ModelKey` por entorno y las filas `UseAsFallback` de `ModeloConfigs` deciden el de clasificación y extracción.

## 1. Descripción

La Function HTTP de entrada para procesar documentos es `IngestDocument`; además existen `POST /api/healthcheck`, los `GET` de markdown (§4.ter), `GET /api/tipologias` y la Admin API `management/*` (§9). El procesamiento es **asíncrono** (Durable Functions): la petición `POST` devuelve inmediatamente un `202 Accepted` con un `instanceId`, y el cliente hace polling sobre la URL de estado para conocer el resultado final.

Este documento define el contrato formal de la API (campos, validaciones y semántica). Para guía de uso paso a paso y ejemplos operativos, ver `docs/05_MANUAL_USO_CONFIGURACION.md`.

---

## 2. Autenticación

La función usa `AuthorizationLevel.Function`. Se requiere incluir la **Function Key** en cada petición.

**Cabecera recomendada:**
```
x-functions-key: <function-key>
```

También se acepta como query parameter: `?code=<function-key>`

En local (con `func host start`), el nivel es `Anonymous` efectivamente — no se requiere clave.

---

## 3. Endpoint de ingesta

### `POST /api/IngestDocument`

#### Headers

| Header | Requerido | Valor |
|---|---|---|
| `Content-Type` | Sí | `application/json` o `multipart/form-data` |
| `x-functions-key` | Sí (producción) | Function Key |

#### Body — `ContratoEntrada`

```json
{
  "instrucciones": {
    "expectedType": "",
    "skipDuplicateCheck": false,
    "forceReprocess": false,
    "classificationOnly": false,
    "executeIntegrarWhenClassificationOnly": null,
    "maxPagesForClassificationOnly": 0,
    "skipGDCUpload": null,
    "incluirCostes": false,
    "classification": {
      "provider": "auto",
      "model": "auto",
      "nivelClasificacion": null,
      "markdown": null
    },
    "extraction": {
      "provider": "auto",
      "model": "auto"
    },
    "prompt": {
      "systemPrompt": "Eres un asistente experto en documentos inmobiliarios.",
      "userPromptTemplate": "Resume el siguiente documento en 3 puntos clave:\n\n{{CONTENT}}",
      "modelKey": "default.gpt4o-mini",
      "temperature": 0.2,
      "maxTokens": 800,
      "contentMode": "markdown"
    }
  },
  "documento": {
    "name": "nota_simple_finca_123.pdf",
    "objectIdGDC": null,
    "blobPath": null,
    "content": {
      "base64": "<contenido-en-base64>"
    }
  },
  "trazabilidad": {
    "correlationId": "a1b2c3d4-0000-0000-0000-000000000000",
    "submittedBy": "sistema-origen",
    "idActivo": null
  }
}
```

#### Descripción de campos

**`instrucciones`**

| Campo | Tipo | Descripción |
|---|---|---|
| `expectedType` | string | Si se especifica, usa este valor como tipología con confianza 1.0 y omite la clasificación con GPT. Ej: `"nota-simple"`. Vacío = clasificación automática. Si el clasificador por embeddings está activo en el entorno, se ejecuta igualmente en modo sombra para medición: no cambia la tipología, pero su consumo aparece en `costes.consumos` con actividad `Clasificar` (ver §6.bis). |
| `skipDuplicateCheck` | bool | `true` = omitir la verificación de duplicados por SHA256. Default: `false`. |
| `forceReprocess` | bool | `true` = aunque el documento sea duplicado, procesar igualmente (no reutilizar ejecución anterior). Default: `false`. |
| `classificationOnly` | bool | `true` = ejecutar solo clasificación/resolución de tipología. Omite `Extraer`, `Prompt`, `Validar` y `ObtenerActivo` (marcadas como `Skipped` en seguimiento). Default: `false`. |
| `executeIntegrarWhenClassificationOnly` | bool? | Solo aplica cuando `classificationOnly=true`. `null/false` = no ejecutar `Integrar`. `true` = ejecutar `Integrar` si hay `trazabilidad.idActivo`. |
| `maxPagesForClassificationOnly` | int | Solo aplica cuando `classificationOnly=true`. `0` = sin límite. `N > 0` = usa solo las primeras N páginas para clasificación. |
| `skipGDCUpload` | bool? | `null` = respetar la configuración de la tipología. `true` = no subir al GDC. `false` = forzar subida. |
| `incluirCostes` | bool | `true` = la salida incluye `detalleEjecucion.costes` con el consumo y el coste de los servicios de IA. Default: `false`. El bloque se calcula y persiste **siempre**; este parámetro solo decide si se devuelve. Cubre únicamente servicios de IA: no contabiliza almacenamiento, cómputo ni red. |
| `classification.provider` | string | `auto` \| `azure-document-intelligence` \| `gpt` \| `mock`. Si se informa `nivelClasificacion`, el sistema **fuerza automáticamente** `provider="gpt"` (D2). |
| `classification.model` | string | Reservado. Usar `"auto"`. El model key se resuelve desde la configuración de la tipología. |
| `classification.umbral` | double? | _(Opcional)_ Umbral de confianza para activar fallback GPT y para el check `BAJA_CONFIANZA_CLASIFICACION`. `[0.0–1.0]`. Si se omite (`null`), se aplica la jerarquía: tipología → configuración servidor. |
| `classification.nivelClasificacion` | string? | _(Opcional)_ Nivel jerárquico de clasificación deseado. Valores: `"TDN1"` (solo nivel 1) \| `"TDN1_TDN2"` (dos fases, nivel completo; con guion bajo, sin distinguir mayúsculas; cualquier otro valor devuelve `400`). `null` / vacío = clasificación completa por defecto. Si se informa, el proveedor se fuerza a `"gpt"` automáticamente y el campo forma parte de la clave de intención con la que se decide la reutilización por duplicado (ver §5, estado `DUPLICADO`). |
| `classification.markdown` | string? | _(Opcional)_ Markdown pre-procesado del documento aportado por el caller. Si se informa, gana siempre en `MarkdownResolver` (fuente `Caller`) y no se llama a Document Intelligence Layout ni se persiste. Útil para reutilizar texto ya extraído en integraciones batch. Ver GUIA_CLASIFICACION_DOCUMENTOS.md §3.3. |
| `extraction.provider` | string | `auto` \| `azure-content-understanding` \| `azure-cu` \| `azure-document-intelligence` \| `azure-di` \| `azure-openai` \| `gpt` \| `mock`. Si se especifica un valor distinto de `"auto"`, sobreescribe el proveedor configurado en la tipología para esta petición. Con `azure-openai` se activa extracción GPT directa (sin CU). |
| `extraction.model` | string | Model key del registro de modelos de extracción. Si se especifica un valor distinto de `"auto"`, sobreescribe el `modelKey` configurado en la tipología para esta petición. Debe coincidir con una clave publicada en `ModeloConfigs` (los JSON de modelos son solo seed/referencia). |
| `extraction.umbral` | double? | _(Opcional)_ Ratio mínimo de campos para considerar la extracción CU suficiente. `[0.0–1.0]`. Si se omite (`null`), se aplica la jerarquía: tipología → configuración servidor (`MinFieldsRatio`). |

**`instrucciones.prompt`** _(opcional)_

Permite ejecutar un prompt ad-hoc sobre el documento sin necesidad de configurar la tipología en base de datos. Si la tipología ya tiene `PromptConfig` definida, los campos informados en este objeto tienen **precedencia** sobre la configuración de tipología (merge campo a campo).

| Campo | Tipo | Validación | Descripción |
|---|---|---|---|
| `prompt.systemPrompt` | string? | ≤ 50000 chars | System message para el modelo. Si se omite, se usa el de la tipología o ninguno. |
| `prompt.userPromptTemplate` | string? | ≤ 50000 chars | Plantilla de usuario. Puede incluir `{{CONTENT}}` como marcador del contenido del documento. Si se omite, se usa el de la tipología. |
| `prompt.modelKey` | string? | Clave existente en registro de modelos | Modelo a usar. Si se omite, se usa el de la tipología o el default del sistema. |
| `prompt.temperature` | double? | `[0.0 – 2.0]` | Temperatura de generación. Si se omite, se usa la de la tipología o `0.0`. |
| `prompt.maxTokens` | int? | `[100 – 16384]` | Máximo de tokens en la respuesta. Si se omite, se usa el de la tipología o `2000`. |
| `prompt.contentMode` | string? | `"markdown"` \| `"vision"` | Cómo se envía el contenido al modelo. `markdown` = texto extraído; `vision` = imagen del documento. Si se omite, se usa el de la tipología o `"markdown"`. |

> **Nota:** Si la tipología tiene `PromptEnabled = false` y **no** existe `instrucciones.prompt` en la petición, el paso de prompt se omite. Si se envía `instrucciones.prompt`, el paso se ejecuta aunque la tipología no tenga `PromptConfig`.

> **Resultado:** El resultado del prompt se almacena en `DatosExtraidos["ResultadoPrompt"]` dentro del output final (la clave `PromptResult` que figuraba aquí no existe en el código).

**`instrucciones.assetResolver`** _(opcional)_

| Campo | Tipo | Descripción |
|---|---|---|
| `assetResolver.enabled` | bool? | `true` = forzar resolucion de activo via AssetResolver. `false` = desactivar. `null` = respetar config tipologia (default: deshabilitado). |
| `assetResolver.camposBusqueda` | object? | Override de valores de busqueda. Si se informa, sobreescribe los datos extraidos del documento. |
| `assetResolver.camposBusqueda.idufir` | string? | Nombre del campo de DatosExtraidos cuyo valor se usara como IDUFIR. |
| `assetResolver.camposBusqueda.referenciaCatastral` | string? | Nombre del campo de DatosExtraidos cuyo valor se usara como Referencia Catastral. |
| `assetResolver.camposSolicitados` | string[]? | Columnas de `DM_POSICION_AAII_TB` a retornar. Si `null`, usa config tipologia o default (`ID_ACTIVO_SAREB`). |

**`instrucciones.restriccionTipologias`** _(opcional)_

Restringe la clasificación a un conjunto acotado de tipologías candidatas. El clasificador solo puede devolver una tipología del conjunto o el centinela `"Desconocido"`; nunca fuerza el resultado a una tipología fuera de la lista. Aplica a todos los proveedores: DI, reglas e híbrido se validan por pertenencia en el router (la cadena continúa con el siguiente proveedor si el resultado queda fuera del conjunto); la vía GPT clasifica en **una única pasada en fase única** contra un catálogo plano con la `gptDescripcion` completa de cada tipología permitida (sin la jerarquía TDN1→TDN2 del flujo normal). El caller garantiza con esta restricción que el documento debería corresponder a una de las tipologías listadas; el modelo elige la más compatible por contenido y solo responde `"Desconocido"` si el contenido no guarda relación razonable con ninguna. Si `proponerSiDesconocido = true` y el resultado final es `"Desconocido"`, la propuesta informativa (`identificacion.propuestaTipologia`) se obtiene con el flujo jerárquico TDN1→TDN2 completo contra el catálogo entero (la misma pasada libre que se ejecuta sin restricción), no con el catálogo acotado. Los prompts de la fase única restringida (system/user) son editables desde el Admin — ver `PromptTemplates` con `PromptKey` `classification.restricted.system`/`classification.restricted.user` en el apartado [9.2.bis](#92bis-prompts-de-clasificación); la instrucción de formato de respuesta JSON no es editable (vive en código, es el contrato del parser). `null`/ausente = comportamiento actual sin restricción (retrocompatible total).

| Campo | Tipo | Descripción |
|---|---|---|
| `restriccionTipologias.codigos` | string[] | Códigos de tipología permitidos (columna `Codigo` de tipologías publicadas, ej. `"SERE-25"`, `"nota-simple"`). Comparación case-insensitive con trim; el backend los normaliza a la forma canónica de BD. |
| `restriccionTipologias.proponerSiDesconocido` | bool | `true` = si el resultado final es `"Desconocido"`, se ejecuta una única clasificación libre contra el catálogo completo y se devuelve como propuesta informativa en `identificacion.propuestaTipologia`, sin actuar sobre ella (se reutiliza sin llamada extra si algún proveedor de la cadena ya había propuesto un candidato fuera del conjunto con confianza suficiente). Default: `false`. |

Validaciones en el trigger HTTP (`400 Bad Request`):

- `restriccionTipologias.codigos` vacío o ausente.
- Ninguno de los códigos enviados corresponde a una tipología publicada (el mensaje de error detalla los códigos rechazados).
- `restriccionTipologias` combinada con `classification.nivelClasificacion = "TDN1"`: la restricción opera a granularidad de tipología (TDN2) y requiere `nivelClasificacion = "TDN1_TDN2"`.

Códigos inválidos **parciales** (algunos códigos válidos y otros no) no bloquean la petición: se descartan con aviso y se devuelven en la salida como `detalleEjecucion.clasificacion.restriccionTipologias.codigosIgnorados`.

`expectedType` sigue siendo un hint independiente y puede convivir con `restriccionTipologias` sin regla cruzada.

> **Aguas abajo con `"Desconocido"` por restricción:** mismo flujo que un documento sin clasificar — se permiten resumen documental y operaciones de prompt; no hay extracción específica de tipología, ni AssetResolver, ni subida a GDC, ni integración.

Ejemplo de petición con restricción:

```json
{
  "instrucciones": {
    "classification": { "nivelClasificacion": "TDN1_TDN2" },
    "restriccionTipologias": {
      "codigos": ["SERE-25", "nota-simple"],
      "proponerSiDesconocido": true
    }
  },
  "documento": {
    "name": "documento.pdf",
    "content": { "base64": "<contenido-en-base64>" }
  },
  "trazabilidad": {
    "correlationId": "a1b2c3d4-0000-0000-0000-000000000000",
    "submittedBy": "sistema-origen"
  }
}
```

Ejemplo de resultado `"Desconocido"` con propuesta informativa (`proponerSiDesconocido = true`):

```json
{
  "Identificacion": {
    "Tipologia": "Desconocido",
    "PropuestaTipologia": "escritura-compraventa"
  },
  "DetalleEjecucion": {
    "Clasificacion": {
      "TipologiaDetectada": "Desconocido",
      "Confianza": 0.0,
      "FallbackRazon": "fuera_de_conjunto_restringido",
      "RestriccionTipologias": {
        "Codigos": ["SERE-25", "NOTA-SIMPLE"],
        "CodigosIgnorados": null
      }
    }
  }
}
```

**`documento`**

| Campo | Tipo | Descripción |
|---|---|---|
| `name` | string | Nombre del fichero (con extensión). Recomendado; si llega vacío con `objectIdGDC`, se intenta completar desde metadatos de GDC. |
| `objectIdGDC` | string? | ObjectId del documento ya archivado en GDC. Si se informa, no debe enviarse `content.base64` ni `blobPath`. |
| `blobPath` | string? | Ruta `container/path` del documento ya subido a Blob Storage (modo blob-first). Si se informa, no debe enviarse `objectIdGDC`. |
| `content.base64` | string? | Contenido del documento codificado en Base64. Opcional cuando se informa `blobPath` u `objectIdGDC`. |

**`trazabilidad`**

| Campo | Tipo | Descripción |
|---|---|---|
| `correlationId` | string | ID de correlación para trazabilidad. Si no se envía, el sistema genera un UUID. |
| `submittedBy` | string | Identificador del sistema o usuario que envía el documento. Se persiste en el documento y en cada ejecución (`DocumentoEjecuciones.SubmittedBy`, desde 2026-08-05) y es filtrable en el Monitor del Admin. |
| `idActivo` | string? | ID del activo al que pertenece el documento. Opcional; puede ser resuelto por plugins. |

Reglas de validación de entrada:

- `documento.objectIdGDC` es excluyente con `documento.content.base64` y `documento.blobPath`.
- Debe enviarse al menos una fuente de documento: `objectIdGDC`, `blobPath` o `content.base64`.
- Si se usa `documento.objectIdGDC`, el backend fuerza `instrucciones.skipGDCUpload = true`.
- `classificationOnly=true` es incompatible con `expectedType` informado. El trigger HTTP devuelve `400`.

Modo multipart/blob-first:

- En `multipart/form-data` se esperan dos partes: `file` (binario) y `metadata` (JSON `ContratoEntrada`).
- El trigger sube el binario a Blob Storage antes de iniciar la orquestación y rellena hashes/tamaño precomputados.

---

#### Respuesta — `202 Accepted`

```json
{
  "instanceId": "abc123def456...",
  "statusQueryUri": "https://<host>/runtime/webhooks/durabletask/instances/abc123def456...",
  "correlationId": "a1b2c3d4-0000-0000-0000-000000000000"
}
```

| Campo | Descripción |
|---|---|
| `instanceId` | ID de la instancia de orquestación Durable. Usar para polling. |
| `statusQueryUri` | URL completa para consultar el estado de la instancia. **No incluye clave**: el llamador debe añadir la clave de sistema `durabletask_extension` (ver §4). |
| `correlationId` | Copia del `correlationId` enviado en la petición. |

#### Respuestas de error

Los errores del trigger de ingesta se devuelven como **texto plano** (no JSON, sin código de error ni `traceId`).

| Código | Causa |
|---|---|
| `400 Bad Request` | Multipart sin parte `file` o `metadata`. |
| `400 Bad Request` | JSON mal formado (`ContratoEntrada` no deserializable). |
| `400 Bad Request` | Extensión de fichero no soportada. |
| `400 Bad Request` | `content.base64` inválido. |
| `400 Bad Request` | Contrato de entrada inválido. |
| `400 Bad Request` | `classification.nivelClasificacion` inválido. |
| `400 Bad Request` | `instrucciones.prompt` fuera de rango o inválido. |
| `400 Bad Request` | `instrucciones.restriccionTipologias` inválida (`codigos` vacío, todos rechazados) o combinada con `nivelClasificacion = "TDN1"`. |
| `400 Bad Request` | `classificationOnly = true` junto con `expectedType`. |
| `400 Bad Request` | `maxPagesForClassificationOnly` < 0. |
| `400 Bad Request` | `documento` / `documento.content` inválido. |
| `400 Bad Request` | `objectIdGDC` junto con `base64` o `blobPath`, o ninguna de las tres fuentes informada. |
| `401 Unauthorized` | Function Key ausente o inválida (la genera el host). |
| `500 Internal Server Error` | `NivelClasificacionDefault` mal configurado en el servidor. |
| `500 Internal Server Error` | Excepción no controlada en el trigger. El cuerpo es `Error interno al procesar la solicitud. Indique este identificador al soporte: correlationId=<id>`; el detalle de la excepción queda solo en Application Insights, buscable por ese `correlationId` (el de `trazabilidad.correlationId` de la petición o uno generado si falló antes de leerla). |

No existen `403`, `409`, `413`, `415`, `422`, `429` ni `503` en este endpoint. Los duplicados, los límites de IA (429 de Azure OpenAI) y los errores de negocio **no** cambian el HTTP: se informan en `Resultado.Estado` del resultado final (ver §5).

---

## 4. Polling de estado

### `GET {statusQueryUri}`

La URL se obtiene del campo `statusQueryUri` del `202 Accepted` y llega **sin clave**. El sondeo requiere la **clave de sistema `durabletask_extension` del host**, no la Function Key de §2: con la Function Key la respuesta es `403`. Se envía como query parameter añadido a la URL: `{statusQueryUri}?code=<clave-durabletask_extension>`.

La clave de sistema se obtiene de `systemKeys.durabletask_extension` en la respuesta de `listKeys` del host (Azure Portal → Function App → *App keys* → *System keys*, o `POST .../host/default/listKeys` de ARM) y la entrega el equipo de DocumentIA por el mismo canal que la Function Key. Es un **segundo secreto** que el llamador debe custodiar. En local (`func host start`) no se requiere.

> **Convención de nombres** (verificado en runtime el 2026-10-05): el `output` del orquestador sale en **PascalCase** (`Resultado.Estado`, `EstadoCalidad`, `DetalleEjecucion.Seguimiento.Estado`), mientras que `customStatus` sale en **camelCase** (`actividadActual`, `actividadesCompletadas`). El sobre de Durable (`runtimeStatus`, `customStatus`, `output`, `instanceId`, `createdTime`, `lastUpdatedTime`) va en camelCase. Los ejemplos JSON de `output` de este documento usan PascalCase; en el texto y en las tablas, los nombres de campo del output pueden aparecer abreviados (p. ej. `resultado.estado`) y corresponden a la clave PascalCase equivalente.

`runtimeStatus` toma los valores `Pending`, `Running`, `Completed`, `Failed` y `Terminated`. Un **error de negocio termina con `runtimeStatus = Completed`** y `Resultado.Estado = ERROR`: el orquestador captura el núcleo del procesamiento. `Failed` solo aparece por input nulo, excepción en el preámbulo del orquestador o fallo de infraestructura; `Terminated` solo por intervención manual.

#### Estados intermedios (Running)

```json
{
  "name": "DocumentProcessOrchestrator",
  "instanceId": "abc123...",
  "runtimeStatus": "Running",
  "customStatus": {
    "version": "1.0",
    "estado": "Pending",
    "actividadActual": "Extraer",
    "actividadesTotales": 9,
    "actividadesCompletadas": ["Normalizar", "VerificarDuplicado", "SubirBlob", "Clasificar", "ResolverTipologia"],
    "duracionTotalMs": 4200,
    "actividades": [ { "nombre": "Clasificar", "estado": "Completed", "duracionMs": 1800 } ],
    "mensaje": null
  },
  "input": { ... },
  "output": null,
  "createdTime": "2026-03-27T10:00:00Z",
  "lastUpdatedTime": "2026-03-27T10:00:04Z"
}
```

Campos de `customStatus` (camelCase): `version`, `estado`, `actividadActual`, `actividadesTotales`, `actividadesCompletadas`, `duracionTotalMs`, `actividades[]` y `mensaje`. La forma exacta de cada elemento de `actividades[]` y del valor de `estado` durante la ejecución no se ha reverificado en runtime para este documento.

#### Estado final — Éxito

```json
{
  "runtimeStatus": "Completed",
  "output": {
    "Identificacion": {
      "Documento": "nota_simple_finca_123.pdf",
      "Guid": "xxxxxxxx-...",
      "Tipologia": "nota.simple.1_4",
      "TipologiaFamilia": "nota-simple",
      "TipologiaVersion": "1.4",
      "FechaProceso": "2026-03-27T10:00:10Z",
      "Paginas": 5,
      "PropuestaTipologia": null
    },
    "Integridad": {
      "CRC32": "a1b2c3d4",
      "SHA256": "abcdef...",
      "MD5": "fedcba...",
      "TamanoBytes": 933347,
      "RutaBlobStorage": "documents/nota_simple_finca_123.pdf",
      "GestorDocumental": "GDC",
      "IdActivo": "ACTIVO-001",
      "IdActivoEntrada": null,
      "IdActivoCambiado": false
    },
    "DatosExtraidos": {
      "FincaRegistral": "12345",
      "IDUFIR_CRU": "...",
      "Direccion": "Calle Mayor 1",
      "ReferenciaCatastral": "...",
      "FechaDocumento": "2026-01-15"
    },
    "Resultado": {
      "Estado": "OK",
      "MensajeError": null,
      "MotivoError": null,
      "ConfianzaGlobal": 0.92,
      "EstadoCalidad": "OK",
      "ConfianzaClasificacion": 0.95,
      "ConfianzaExtraccion": 0.91,
      "ConfianzaValidacion": 0.9,
      "ReutilizadaPorDuplicado": false,
      "MensajeReutilizacion": null
    },
    "DetalleEjecucion": {
      "InstanceId": "abc123def456...",
      "OperationId": "a1b2c3d4e5f6a1b2c3d4e5f6a1b2c3d4",
      "...": "..."
    }
  }
}
```

#### Estados de seguimiento (`DetalleEjecucion.Seguimiento`)

- `DetalleEjecucion.Seguimiento.Estado`: `Pending`, `Completed`, `Failed` o `PendienteReintento`.
- `DetalleEjecucion.Seguimiento.Actividades[].Estado`: `Pending`, `Running`, `Completed`, `Failed`, `Skipped` o `Timeout`.
- Estos estados conviven con `runtimeStatus = Completed`: un seguimiento en `Failed` o `PendienteReintento` no implica `runtimeStatus = Failed`. Los errores parciales no vuelven a la raíz de `Resultado` (no existen `Codigo`, `Warnings` ni `Error` ahí): viven en `DetalleEjecucion.MotivoErrorTipologia`, `DetalleEjecucion.Prompt.Error`, `DetalleEjecucion.GDC`, `DetalleEjecucion.Integracion.Estado` (OK/REVISION/ERROR) e `Integracion.Plugins[].Error`.

---

## 4.bis. Healthcheck

### `POST /api/healthcheck`

Endpoint de salud para probes/monitoring (Application Insights, balanceadores, Admin UI, Desktop). No requiere Function Key (`AuthorizationLevel.Anonymous`). Solo método `POST`.

#### Request

Sin body (o body vacío). Sin headers obligatorios.

#### Respuesta — `200 OK`

```json
{
  "ok": true,
  "status": "healthy",
  "timestamp": "2026-05-01T08:30:00Z",
  "components": {
    "functions":     { "status": "healthy", "message": "Running" },
    "assetResolver": { "status": "healthy", "message": "HTTP 200" },
    "gdc":           { "status": "healthy", "message": "Reachable (document not found)" },
    "modelProviders": {
      "status": "healthy",
      "classification": { "status": "healthy", "message": "Loader registered" },
      "extraction":     { "status": "healthy", "message": "Loader registered" },
      "prompt":         { "status": "healthy", "message": "Loader registered" }
    }
  }
}
```

| Campo | Descripción |
|---|---|
| `ok` | Booleano agregado. `false` solo si `status == "unhealthy"`. |
| `status` | Estado agregado: `"healthy"` \| `"degraded"` \| `"unhealthy"` \| `"unconfigured"`. Calculado por precedencia `unhealthy > degraded > unconfigured > healthy`. |
| `timestamp` | Timestamp UTC del muestreo. |
| `components.functions` | Salud del runtime Functions (siempre `healthy` si la respuesta sale). |
| `components.assetResolver` | Probe HTTP a `GET {AssetResolver:BaseUrl}/api/assets/ping` (timeout 8 s). |
| `components.gdc` | Probe SOAP `consultarObjetoExiste` con timeout de 30 s (corregido el 2026-11-22: antes decía 5 s); resultado cacheado 45 s con la clave `SystemHealthService:ComponentsHealth`. Detalle en [MANUAL_HEALTHCHECK.md](../manuales/MANUAL_HEALTHCHECK.md). |
| `components.gdc` | Probe SOAP a `consultarObjetoExiste` con `idObjeto=HEALTHCHECK_PROBE` y MD5 sintético (timeout 5 s). |
| `components.modelProviders.classification\|extraction\|prompt` | Verifica que el `*ModelRegistryLoader` esté registrado en DI. **Es un objeto único, no un array.** |

> **Cache**: el snapshot se cachea 45 s en `IMemoryCache` (clave `SystemHealthService:ComponentsHealthSnapshot`). Llamadas concurrentes en esa ventana devuelven el mismo resultado.

#### Respuesta — `503 Service Unavailable`

Mismo payload que `200 OK` pero con `status == "unhealthy"` y `ok: false`. Devuelto cuando alguno de los componentes críticos falla.

> **Compatibilidad legacy**: si la inyección de `ISystemHealthService` no está disponible (tests aislados), el endpoint responde con un payload mínimo `{ "ok": true, "timestamp": "..." }`. En producción siempre se devuelve el payload extendido.

> **Origen dual AAII / AACC**: el healthcheck no expone subcomponente específico para origen AACC. La consulta dual (`DM_POSICION_AAII_TB` + `DM_POSICION_AACC_TB`) se ejecuta dentro del componente `assetResolver`. Las precedencias y flags de habilitación se documentan en `docs/especificaciones/ESPECIFICACION_PLUGIN_ASSETRESOLVER.md`.

---

## 4.ter. Markdown del documento

### `GET /api/documentos/{sha256}/markdown` · `GET /api/ejecuciones/{guid}/markdown`

Devuelve el markdown persistido de un documento (AB#100968). Es la vía para obtenerlo fuera de la respuesta síncrona del ingest: el contrato que se persiste en `DocumentoEjecuciones` se guarda **sin** `detalleEjecucion.postproceso.markdown` (AB#100169), de modo que ni el detalle del Monitor ni una respuesta reutilizada por duplicado (§5, estado `DUPLICADO`) lo llevan. El texto vive comprimido en `Documentos.NormalizacionMarkdownGzip` con su cobertura, y este endpoint solo lo lee: **nunca llama a Document Intelligence Layout** ni escribe nada. Requiere Function Key (`AuthorizationLevel.Function`).

- `{sha256}`: `integridad.sha256` de cualquier respuesta del documento.
- `{guid}`: `identificacion.guid` de la respuesta o `EjecucionGuid` del Monitor. Resuelve la ejecución y sirve el markdown de su documento, también si la ejecución fue una reutilización.

#### Request

| Cabecera | Efecto |
|---|---|
| `Accept-Encoding: gzip` | La respuesta lleva `Content-Encoding: gzip` con los bytes almacenados tal cual, sin descomprimir ni recomprimir en el servidor. Es la forma recomendada: es la más barata para ambas partes. Sin esta cabecera se devuelve el texto plano. |
| `If-None-Match: <etag>` | Si coincide con el `ETag` actual, `304 Not Modified` sin cuerpo. |

#### Respuesta — `200 OK`

Cuerpo `text/markdown; charset=utf-8` con el markdown íntegro (comprimido o no según `Accept-Encoding`).

| Cabecera | Descripción |
|---|---|
| `ETag` | `"<sha256>-<paginas>-<completo|parcial>"`. Incluye la cobertura porque una ejecución posterior puede sustituir un recorte por el documento entero bajo el mismo SHA256; el validador deja de coincidir y el cliente recibe el texto nuevo. |
| `X-Markdown-Paginas` | Páginas que cubre el markdown. `0` si no se conoce. |
| `X-Markdown-Completo` | `true` si cubre el documento entero; `false` si es el recorte usado en clasificación. |

#### Otros códigos

| Código | Cuándo |
|---|---|
| `304 Not Modified` | `If-None-Match` coincide con el `ETag` actual. Lleva `ETag`, sin cuerpo. |
| `404 Not Found` | El SHA256 o el guid no existen, o el documento no tiene markdown persistido. Esto último ocurre cuando la única fuente fue `classification.markdown` del caller (que no se persiste, §3) o cuando Layout no devolvió texto. |
| `401 Unauthorized` | Function Key ausente o inválida. |

> **Por qué no un flag en el ingest.** Se descartó un `instrucciones.incluirMarkdown`: el markdown pesa cientos de KB y Durable serializa el output de la orquestación en Storage. Un GET aparte es aditivo, no cambia el contrato de salida y sirve igual para ejecuciones nuevas y reutilizadas. Consultar por `objectIdGDC` no está soportado: no es columna indexada.

---

## 5. Estados posibles en `resultado.estado`

Las cadenas son literales (no hay enum) y la clave real del JSON es `Resultado.Estado` (ver convención de nombres en §4). ¿Continúa el pipeline tras cada estado?: `OK` sí; `NO_CLASIFICADO` no; `SIN_CONTENIDO_DOCUMENTO` no; `PENDIENTE_REINTENTO` no; `VALIDACION_CON_ERRORES` sí; `BAJA_CONFIANZA_CLASIFICACION` no; `DUPLICADO` no (solo con `Dedup:ModoEstricto = false`, ver §5); `PAGINAS_EXCEDIDAS` no (retorna tras clasificar); `EXTRACCION_INCOMPLETA` estado de cierre tras la extracción; `ERROR` termina el procesamiento.

| Estado | Descripción |
|---|---|
| `OK` | Procesamiento completado correctamente. |
| `OK` _(clasificación parcial — tipología virtual)_ | Solo cuando `nivelClasificacion` activa clasificación GPT y el modelo no puede mapear a ningún código de catálogo. `identificacion.tipologia = "Desconocido"`, `identificacion.propuestaTipologia` contiene la propuesta libre del modelo. El pipeline se detiene: extracción y validación se omiten. **Si la petición incluye `instrucciones.prompt` o `forzarResumenPorDefecto`, el prompt y el resumen sí se ejecutan** antes de cerrar (ver nota más abajo). También llega a este estado cuando `instrucciones.restriccionTipologias` está activa y ningún proveedor de la cadena devuelve un código dentro del conjunto permitido; en ese caso `detalleEjecucion.clasificacion.fallbackRazon = "fuera_de_conjunto_restringido"` y, si `proponerSiDesconocido = true`, `identificacion.propuestaTipologia` lleva la clasificación libre informativa. |
| `NO_CLASIFICADO` | Clasificación parcial (`clasificacionParcial = true`) con código TDN1 conocido, pero `ResolverTipologiaActivity` no encontró la tipología completa TDN1/TDN2. `identificacion.tdn1` refleja el código TDN1 detectado. **El pipeline NO continúa**: retorna sin extracción ni validación. **Cuando el estado proviene de una tipología no resoluble o `Desconocido`, el prompt y el resumen se ejecutan igualmente si la petición los pidió**; `datosExtraidos.ResultadoPrompt` y/o `datosExtraidos.Resumen` vienen informados pese al `NO_CLASIFICADO`. |
| `SIN_CONTENIDO_DOCUMENTO` | Se solicitó una clasificación GPT, un prompt o un resumen y **el documento no tiene texto**: Document Intelligence Layout respondió sin contenido (escaneado sin OCR, página en blanco, imagen sin texto). El modelo **no se invoca** (antes se le llamaba con el hueco de contenido vacío y devolvía respuestas del tipo *"No has incluido el documento"* que se persistían como resumen válido). Va acompañado de la actividad `Prompt` en `Failed` y sin `Resumen` ni `ResultadoPrompt` en `datosExtraidos`. En la ruta de clasificación `MensajeError` es `"Sin contenido del documento: no se puede clasificar ni generar resumen."`; en la ruta de prompt `MensajeError` queda nulo. **Desde AB#100880 este estado se reserva al documento vacío de verdad**: si lo que falló fue la obtención del texto (timeout o error de Document Intelligence, formato rechazado, sin origen del documento) la ejecución cierra en `ERROR` o `PENDIENTE_REINTENTO` con el motivo en `mensajeError` (ver tabla de motivos más abajo). |
| `PENDIENTE_REINTENTO` | La clasificación GPT se pospuso porque la cuota de Azure OpenAI quedó agotada (`429 Too Many Requests`) tras agotar los reintentos y/o con el circuito abierto. Es un estado **retriable**: el documento debe reencolarse/reprocesarse más tarde, no representa un fallo definitivo. Va acompañado de `estadoCalidad = "ERROR"`, confianzas a `0` y `mensajeError` con el detalle (p. ej. `"Clasificación pospuesta: cuota de Azure OpenAI agotada (429). Reintentar más tarde."`). No debe confundirse con `NO_CLASIFICADO` (documento genuinamente no clasificable). **También** cuando no se pudo obtener el texto del documento por una causa transitoria (timeout de Document Intelligence Layout, `429` o `5xx`): `mensajeError = "No se pudo obtener el texto del documento: LayoutTimeout: ... . Reintentar más tarde."`. A diferencia del caso de cuota, este sí se persiste (AB#100880). |
| `VALIDACION_CON_ERRORES` | Extracción completada pero alguna regla de validación no se cumplió. Los datos se devuelven. |
| `BAJA_CONFIANZA_CLASIFICACION` | La confianza de clasificación está por debajo del umbral. El orquestador **retorna sin extraer** (no se devuelven datos extraídos) y `EstadoCalidad` queda vacío. |
| `DUPLICADO` | Solo con `Dedup:ModoEstricto = false` (modo de vuelta atrás). En modo estricto (defecto) el documento duplicado sin ejecución reutilizable **se procesa** y `resultado.estado` es el del procesamiento; `detalleEjecucion.motivoNoReutilizacion` indica por qué no se reutilizó. Cuando sí hay una ejecución reutilizable, `resultado.estado` es el de aquella ejecución (normalmente `OK`), `resultado.reutilizadaPorDuplicado = true`, `resultado.mensajeReutilizacion` lo indica y `detalleEjecucion.ejecucionOriginalGuid` apunta a la ejecución cuyo contrato se devuelve (§6). **Regla de selección (AB#100930):** se reutiliza la última ejecución del mismo documento con contrato y con la misma **clave de intención**, que compara cinco componentes: modo (`solo-clasificacion` o `completo`), nivel de clasificación, universo de tipologías (sin restricción o el conjunto efectivo de `restriccionTipologias`), `expectedType` y modelo de clasificación efectivo. Sobre la candidata se comprueban además el modelo de extracción (en modo completo, el persistido debe coincidir con el que la tipología publicada usaría hoy) y la cobertura de páginas: una petición que pide más páginas de las que procesó la candidata no la reutiliza, y una que pide menos recibe la histórica. Si la candidata más reciente no pasa la segunda fase se examinan las siguientes con la misma clave (hasta `Dedup:MaxCandidatas`). Ya no existe el fallback a «la última con contrato». |
| `ERROR` | Error irrecuperable durante el procesamiento (clasificación fallida, excepción no controlada). Consultar `mensajeError`. **También** cuando no se pudo obtener el texto del documento por una causa no transitoria (p. ej. `"No se pudo obtener el texto del documento: LayoutError (HTTP 401): LayoutRequestException: ..."`): el documento puede tener contenido; lo que falló es la infraestructura o el formato (AB#100880, ver tabla de motivos más abajo). |
| `PAGINAS_EXCEDIDAS` | El documento supera el límite de páginas configurado. Tras clasificar, el orquestador fija `EstadoCalidad = "REVISION"`, `ConfianzaExtraccion = 0`, `Integracion.Estado = OK` (mensaje "Omitido: límite de páginas excedido") y GDC `Skipped`, persiste y **retorna sin extraer ni validar**. Ver `docs/especificaciones/ESPECIFICACION_LIMITE_PAGINAS_DOCUMENTO.md`. |
| `EXTRACCION_INCOMPLETA` | Estado de cierre: se fija cuando hubo fallback de extracción (p. ej. tras `CuExtraccionException`) o timeout propio y cero campos útiles (excluyendo `Paginas` y Markdown). `MensajeError` = "Fallback de extracción sin datos. Razón: {FallbackRazon}". |

> **Ejemplo — `PENDIENTE_REINTENTO`** (extracto de `Resultado`):
> ```json
> {
>   "Resultado": {
>     "Estado": "PENDIENTE_REINTENTO",
>     "MensajeError": "Clasificación pospuesta: cuota de Azure OpenAI agotada (429). Reintentar más tarde.",
>     "EstadoCalidad": "ERROR",
>     "ConfianzaClasificacion": 0,
>     "ConfianzaExtraccion": 0,
>     "ConfianzaValidacion": 0
>   }
> }
> ```

> **Ejemplo — `SIN_CONTENIDO_DOCUMENTO`** (ruta de clasificación; extracto de `Resultado`):
> ```json
> {
>   "Resultado": {
>     "Estado": "SIN_CONTENIDO_DOCUMENTO",
>     "MensajeError": "Sin contenido del documento: no se puede clasificar ni generar resumen."
>   }
> }
> ```
> En la ruta de prompt el estado es el mismo pero `MensajeError` queda nulo.

> **Ejemplo — fallo al obtener el texto** (ruta de clasificación; extracto de `Resultado`):
> ```json
> {
>   "Resultado": {
>     "Estado": "PENDIENTE_REINTENTO",
>     "MensajeError": "No se pudo obtener el texto del documento: LayoutTimeout: TimeoutException: Timeout esperando resultado de DI layout. Reintentar más tarde.",
>     "MotivoError": "LayoutTimeout",
>     "EstadoCalidad": "ERROR"
>   }
> }
> ```

> **Motivos de fallo al obtener el texto (AB#100880).** Cuando una guarda de contenido salta, el resolutor de markdown informa del motivo y el orquestador decide el cierre con él. `SIN_CONTENIDO_DOCUMENTO` queda reservado al documento vacío de verdad; el resto cierra en `ERROR` o `PENDIENTE_REINTENTO` con `mensajeError = "No se pudo obtener el texto del documento: <motivo>[ (HTTP <código>) | (<código de servicio>)]: <tipo de excepción>: <mensaje>"` y `motivoError` con solo la primera parte (`<motivo>[ (...)]`, p. ej. `LayoutError (InternalServerError)`; nulo en `SIN_CONTENIDO_DOCUMENTO` y en ejecuciones anteriores a AB#100950). En la ruta de clasificación `detalleEjecucion.clasificacion.fallbackRazon` lleva el mismo texto; en la ruta de prompt lo lleva `detalleEjecucion.prompt.error`. Todos los casos se persisten.
>
> | Motivo | Significado | `resultado.estado` | Acción recomendada |
> |---|---|---|---|
> | `DocumentoSinTexto` | Document Intelligence Layout respondió y no había texto | `SIN_CONTENIDO_DOCUMENTO` | Revisar el documento: escaneado sin OCR, página en blanco o imagen sin texto |
> | `LayoutTimeout` | Layout no respondió en `TimeoutSeconds` (o el cliente HTTP agotó el suyo) | `PENDIENTE_REINTENTO` | Reintentar más tarde; si se repite con documentos grandes, revisar el timeout de layout |
> | `LayoutError` con HTTP `429`, `500`, `502`, `503` o `504` | Document Intelligence saturado o caído | `PENDIENTE_REINTENTO` | Reintentar más tarde; revisar la salud del recurso |
> | `LayoutError` con código de servicio (`InternalServerError`, `ServiceUnavailable`, `Timeout`, `TooManyRequests`, `canceled`) | Document Intelligence devolvió el análisis en `failed` o `canceled` por un fallo suyo, y el proveedor agotó sus reintentos (`DocumentIntelligence:LayoutReintentosFailed`, AB#100950) | `PENDIENTE_REINTENTO` | Reintentar más tarde; si se repite con el mismo documento, abrir caso con el código de `mensajeError` |
> | `LayoutError` con otro código (`400`, `401`, `403`...) o sin código | Petición rechazada (contenido no descargable, credenciales, red) | `ERROR` | Revisar infraestructura y configuración: el documento no es el problema |
> | `FormatoNoSoportado` | Document Intelligence rechaza el formato (HTTP `415`) | `ERROR` | Convertir el documento a un formato soportado |
> | `SinFuente` | La ejecución no tenía `blobPath` ni base64 con los que llamar a Layout | `ERROR` | Revisar la subida a blob y la petición de ingesta |

> **Prompt y resumen no dependen de la clasificación.** Si la petición informa `instrucciones.prompt`
> o `instrucciones.forzarResumenPorDefecto`, el prompt y el resumen se ejecutan aunque el documento
> no llegue a clasificarse. El estado sigue reflejando el resultado de la clasificación
> (`NO_CLASIFICADO`, confianzas a `0`): no se está clasificando el documento, se está respondiendo a
> lo que la petición pidió.
>
> El contenido para el prompt se resuelve en cascada: markdown de extracción → markdown de layout
> pre-clasificación → **extracción bajo demanda vía Document Intelligence Layout**, que cubre el caso
> de tipologías con `expectedType` que no ejecutan ninguno de los dos pasos anteriores. Si tras esa
> cascada sigue sin haber texto, la ejecución no invoca al modelo a ciegas: cierra en
> `SIN_CONTENIDO_DOCUMENTO` si el documento está vacío, o en `ERROR` / `PENDIENTE_REINTENTO` si falló
> la obtención del texto (tabla de motivos de este apartado).

---

## 6. `detalleEjecucion` — estructura completa

| Campo | Descripción |
|---|---|
| `detalleEjecucion.instanceId` | ID de la instancia de orquestación Durable Functions. Permite hacer polling de estado y localizar la ejecución en Azure Portal. Desde AB#100258 es siempre el de **esta** llamada, también cuando la respuesta se sirve reutilizando otra ejecución (antes llegaba el de la orquestación histórica y no coincidía con el `instanceId` devuelto al arrancar). |
| `detalleEjecucion.operationId` | `operation_Id` de Application Insights (W3C TraceId). Usar en KQL: `union traces,requests,exceptions \| where operation_Id == "<operationId>"` para obtener la traza completa. Ídem: el de esta llamada, también en respuestas reutilizadas. |
| `detalleEjecucion.ejecucionOriginalGuid` | **Solo en respuestas reutilizadas** (`resultado.reutilizadaPorDuplicado = true`): `EjecucionGuid` de la ejecución cuyo contrato se devuelve. En una ejecución normal es `null` y **se omite del JSON**. Es el identificador con el que localizar la ejecución original en el Monitor de Admin (AB#100258). |
| `detalleEjecucion.classificationOnly` | Refleja el valor de `instrucciones.classificationOnly` de la petición original. |
| `detalleEjecucion.nivelClasificacion` | Nivel de clasificación usado en la petición (`"TDN1"`, `"TDN1_TDN2"` o `null`). Es uno de los componentes de la clave de intención. |
| `detalleEjecucion.claveIntencion` | _(AB#100930)_ string, 32 caracteres hexadecimales. Clave de intención de la petición (hash de modo, nivel, universo, `expectedType` y modelo de clasificación). Se informa siempre, también con `Dedup:ModoEstricto = false`. En una respuesta reutilizada es la de la petición, que por definición es la de la ejecución original. |
| `detalleEjecucion.claveIntencionComponentes` | _(AB#100930)_ objeto `{ modo, nivel, universo, expectedType, modeloClasificacion }` con los componentes que dieron la clave: `modo` = `solo-clasificacion` \| `completo`; `universo` = `*` sin restricción o los códigos efectivos en mayúsculas, ordenados y separados por coma; `modeloClasificacion` = deployment GPT, id de clasificador de Document Intelligence o `expectedtype-input` cuando se informa `expectedType`. |
| `detalleEjecucion.motivoReutilizacion` | _(AB#100930)_ **Solo en respuestas reutilizadas**: `clave-igual`. En el resto se omite del JSON. |
| `detalleEjecucion.motivoNoReutilizacion` | _(AB#100930)_ **Solo tras detectar un duplicado sin reutilizarlo** (la ejecución siguió el flujo normal): `sin-historica` (ninguna ejecución con contrato), `clave-distinta` (hay ejecuciones, ninguna con la misma intención), `modelo-extraccion-distinto` (la tipología usa hoy otro modelo de extracción), `paginas-insuficientes` (la histórica procesó menos páginas de las pedidas), `historica-fallida` (todas las ejecuciones con esa intención terminaron en estado de fallo; el documento se ha reprocesado) o `contrato-invalido` (la fila original no tiene contrato legible). En el resto se omite del JSON. |
| `detalleEjecucion.prompt.plantillaHash` | _(AB#100930)_ SHA-256 truncado (16 hex) del prompt ad hoc de la petición (sistema, plantilla de usuario y modelo). Permite saber si una histórica ya ejecutó el mismo prompt. Se omite con el prompt de la tipología. |
| `detalleEjecucion.prompt.omitido` | _(AB#100930)_ `markdown-insuficiente` cuando una reutilización no pudo completar el prompt porque la histórica no tiene markdown guardado o no cubre las páginas pedidas; la respuesta se devuelve sin el prompt y no se reprocesa el documento. Se omite si el prompt se ejecutó. |
| `detalleEjecucion.runTipologia` | Clave de tipología usada en la ejecución. |
| `detalleEjecucion.clasificacion.modelo` | Modelo de clasificación usado. |
| `detalleEjecucion.clasificacion.confianza` | Confianza final (DI o GPT si hubo fallback). |
| `detalleEjecucion.clasificacion.confianzaDI` | Confianza bruta de DI. |
| `detalleEjecucion.clasificacion.confianzaGPT` | Confianza de GPT fallback (0 si no se activó). |
| `detalleEjecucion.clasificacion.proveedorClasif` | `"Reglas"` \| `"DocumentIntelligence"` \| `"HybridTDN"` \| `"GPT4oMini"` \| `"Embeddings"` \| `"None"`. `GPT4oMini` es el literal histórico de la rama GPT y **no indica el modelo efectivo** (en DEV es gpt-5.6-luna); el deployment real va en `detalleEjecucion.modeloLLMUsado` y en `costes.consumos[].modelo`. |
| `detalleEjecucion.clasificacion.ramaClasificacion` | `"gpt"` \| `"embeddings"` \| `"expectedtype"`: qué rama fijó la tipología (ADR-002). |
| `detalleEjecucion.clasificacion.embeddings` | _(ADR-002)_ Resultado del clasificador por embeddings cuando la fila `clasificador.embeddings` no está en `off`: `versionModelo`, `modo`, `modoRestringido`, `tdn1`, `tdn2`, `tipologia`, `confianza`, `top3`, `decision` (`Omitido` \| `DerivarGpt` \| `Contesta`), `motivo`, `restringido`, `latenciaMs`, `error`, `deployment`. En DEV (sombra) se informa sin alterar el resultado; en PRE y PRO no se emite. |
| `detalleEjecucion.clasificacion.detalleProveedores[]` | Propuestas de cada proveedor evaluado: `proveedor`, `tipologia`, `confianza`, `motivoDescarte`. |
| `detalleEjecucion.clasificacion.{tdn1Detectado, tdn2Detectado, propuestaTipologia, clasificacionParcial, rateLimitExcedido, sinContenido, causaSinContenido, umbralFallbackAplicado}` | Detalle de la clasificación jerárquica, de la tipología virtual, del 429 y de la guarda de contenido (ver GUIA_CLASIFICACION_DOCUMENTOS.md). |
| `detalleEjecucion.clasificacion.fallbackLLM` | `true` si se usó GPT fallback. |
| `detalleEjecucion.clasificacion.fallbackRazon` | Motivo del fallback. `"fuera_de_conjunto_restringido"` cuando la clasificación se degrada a `"Desconocido"` por `instrucciones.restriccionTipologias`. |
| `detalleEjecucion.clasificacion.restriccionTipologias` | Eco de la restricción aplicada (`null` si la petición no traía `instrucciones.restriccionTipologias`). `{ codigos, codigosIgnorados }` con los códigos efectivos y los descartados por no publicados. |
| `detalleEjecucion.costes` | Consumo y coste de servicios de IA de la ejecución. **Solo presente si la petición trae `instrucciones.incluirCostes = true`**; en caso contrario la propiedad se omite del JSON. Ver sección 6.bis. |
| `detalleEjecucion.extraccion.proveedorExtrac` | `"AzureContentUnderstanding"` \| `"DocumentIntelligence"` \| `"GPT4oMini"` \| `"none"`. `GPT4oMini` es el literal histórico de la extracción GPT y no indica el modelo efectivo. |
| `detalleEjecucion.extraccion.confianzaExtraccion` | Confianza de extracción. |
| `detalleEjecucion.extraccion.fallbackUsado` | `true` si se usó GPT fallback en extracción. |
| `detalleEjecucion.extraccion.modelKeyEfectivo` | Model key realmente utilizado en ejecución (incluye selección round-robin/failover si aplica). |
| `detalleEjecucion.extraccion.endpointEfectivo` | Endpoint efectivo del modelo usado en extracción. |
| `detalleEjecucion.extraccion.processingLocationEfectiva` | Processing location efectiva del modelo de extracción. |
| `detalleEjecucion.postproceso.normalizaciones` | Lista de transformaciones aplicadas. |
| `detalleEjecucion.postproceso.validaciones` | Lista de reglas de validación ejecutadas. |
| `detalleEjecucion.postproceso.inconsistencias` | Lista de inconsistencias detectadas. |
| `detalleEjecucion.markdownFuente` | De dónde salió el markdown usado en la ejecución: `Layout` (extraído ahora con Document Intelligence Layout, con consumo `Layout` en costes), `BaseDatos` (reutilizado de una ejecución anterior del mismo contenido, localizado por SHA-256 y, si no, por MD5; sin consumo `Layout`), `Caller` (aportado en la petición), `CacheEjecucion` (ya resuelto en un paso anterior de la misma ejecución) o `Clasificador` / `Extraccion` / `Normalizacion` (texto obtenido como subproducto de ese paso). `null` si la ejecución no usó markdown. Es independiente de `resultado.reutilizadaPorDuplicado`, que solo indica la reutilización de la ejecución completa: con `markdownFuente = BaseDatos` el resto de pasos (clasificación, prompt, resumen) se ejecutan igualmente. |
| `detalleEjecucion.markdownPaginas` | Páginas que cubre el markdown usado. `0` si no se conoce. |
| `detalleEjecucion.markdownCompleto` | `true` si el markdown usado cubre el documento entero. |
| `detalleEjecucion.postproceso.markdown` | Markdown del documento usado en la ejecución (cobertura en `detalleEjecucion.markdownPaginas` y `markdownCompleto`). **Solo viaja en la respuesta síncrona de una ejecución nueva**: no se persiste en el contrato (AB#100169), el detalle del Monitor no lo muestra y una respuesta reutilizada por duplicado llega con `null`. Para obtenerlo después, o en una reutilización, usar `GET /api/documentos/{sha256}/markdown` (§4.ter). |
| `detalleEjecucion.integracion.plugins` | Lista de plugins ejecutados con su resultado individual. |
| `detalleEjecucion.assetResolver` | Resultado de resolucion de activo. `null` si AssetResolver deshabilitado. |
| `detalleEjecucion.assetResolver.ejecutado` | `true` si el paso se ejecuto. |
| `detalleEjecucion.assetResolver.exitoso` | `true` si se encontro al menos un activo. |
| `detalleEjecucion.assetResolver.activosEncontrados` | Numero de activos encontrados. |
| `detalleEjecucion.assetResolver.criteriosUsados` | `{ idufir, referenciaCatastral }` — valores usados para la busqueda. |
| `detalleEjecucion.assetResolver.activos` | Array de `{ idActivo, fchCierre, camposSolicitados }`. |
| `detalleEjecucion.assetResolver.duracionMs` | Milisegundos de ejecucion. |
| `detalleEjecucion.assetResolver.error` | Detalle de error si fallo la llamada. |
| `detalleEjecucion.gdc.exitoso` | `true` si la operación GDC fue satisfactoria (subida OK/AlreadyExists o subida omitida intencionalmente con `Skipped`). |
| `detalleEjecucion.gdc.objectId` | ID del objeto creado en el GDC. |
| `detalleEjecucion.gdc.yaExistia` | `true` si el documento ya existía en GDC. |
| `detalleEjecucion.gdc.mensaje` | Estado textual del paso GDC: `OK`, `AlreadyExists`, `Skipped`, `Timeout`, etc. |
| `detalleEjecucion.seguimiento` | Timeline de actividades con tiempos individuales. |

---

## 6.bis. `detalleEjecucion.costes` — consumo y coste de IA

Solo aparece cuando la petición incluye `instrucciones.incluirCostes = true`. El bloque se calcula y se persiste siempre, con independencia del parámetro: lo que este decide es únicamente si viaja en la respuesta. Una petición que no lo pida recibe exactamente la misma salida que antes de existir la funcionalidad.

Cubre **solo servicios de IA**. No contabiliza Blob Storage, SQL, Functions ni ninguna otra infraestructura.

```json
"Costes": {
  "Version": "1.0",
  "Consumos": [
    {
      "Actividad": "Clasificar",
      "Operacion": "classification.phase1",
      "Proveedor": "AzureOpenAI",
      "Modelo": "gpt-5.6-luna",
      "TokensEntrada": 12480,
      "TokensEntradaCache": 7200,
      "TokensEscrituraCache": 0,
      "TokensSalida": 310,
      "TokensRazonamiento": 0,
      "CosteEur": 0.001542,
      "TarifaAplicada": "gpt-5.6-luna@2026-11-17",
      "Descartado": false
    },
    {
      "Actividad": "Extraer",
      "Operacion": "extraction.cu.servicio",
      "Proveedor": "ContentUnderstanding",
      "Modelo": "CU_NS_1.4_2",
      "Paginas": 10,
      "TokensContextualizacion": 10000,
      "CosteEur": 0.056,
      "TarifaAplicada": "CU_NS_1.4_2@2026-04-01"
    }
  ],
  "CosteTotalEur": 0.060312,
  "TokensTotales": 22790,
  "PaginasTotales": 10,
  "TarifasCompletas": true,
  "ModelosSinTarifa": [],
  "ReutilizadaPorDuplicado": false
}
```

### Campos

| Campo | Descripción |
|---|---|
| `costes.consumos[]` | Una entrada por llamada a un servicio de IA. Incluye las de proveedores evaluados y **descartados**: esas llamadas también se han pagado. |
| `consumos[].actividad` | `"Clasificar"` \| `"Extraer"` \| `"Prompt"` \| `"Layout"`. |
| `consumos[].operacion` | Punto concreto de consumo, por ejemplo `"classification.phase1"`, `"layout.prebuilt-layout"` o `"extraction.cu.modelo"`. |
| `consumos[].proveedor` | `"AzureOpenAI"` \| `"DocumentIntelligence"` \| `"ContentUnderstanding"`. |
| `consumos[].modelo` | Modelo físico consumido: nombre de despliegue, identificador de clasificador, `"prebuilt-layout"` o identificador de analizador. Es la clave con la que se resuelve la tarifa. |
| `consumos[].tokensEntrada` | Tokens de entrada totales, **con los cacheados incluidos**, tal como los devuelve la API del proveedor. |
| `consumos[].tokensEntradaCache` | Tokens de entrada servidos desde caché. Es un **subconjunto** de `tokensEntrada`, no un sumando: el sistema resta esa parte y le aplica su precio reducido. |
| `consumos[].tokensEscrituraCache` | Tokens escritos en la caché de prompt (GPT-5.6 con caché explícita, AB#101428). Es un **recargo aparte**: no se resta de `tokensEntrada` y se tarifa con `EurEscrituraCachePor1M`; si la tarifa no lo tiene, `tarifaAplicada` lleva el sufijo `\|sin-precio-escritura`. |
| `consumos[].tokensSalida` | Tokens de salida totales, con los de razonamiento incluidos. |
| `consumos[].tokensRazonamiento` | Subconjunto informativo de `tokensSalida`. |
| `consumos[].tokensContextualizacion` | Tokens de contextualización facturados por Content Understanding. |
| `consumos[].paginas` | Páginas facturadas por los servicios que facturan por página. |
| `consumos[].costeEur` | Coste de esa llamada. `null` cuando el modelo no tiene tarifa en el catálogo. |
| `consumos[].tarifaAplicada` | Línea de tarifa usada, con su fecha de vigencia. |
| `consumos[].descartado` | `true` cuando el resultado de esa llamada se descartó (proveedor no satisfactorio, fallback). El coste se contabiliza igual. |
| `costes.costeTotalEur` | Suma de los costes con tarifa conocida. |
| `costes.tokensTotales` | Entrada + salida + contextualización. **No** suma aparte cacheados ni razonamiento, que ya están contenidos en entrada y salida. |
| `costes.paginasTotales` | Suma de páginas facturadas. |
| `costes.tarifasCompletas` | `false` si algún modelo consumido no tiene tarifa aplicable: el total es incompleto. |
| `costes.modelosSinTarifa` | Modelos consumidos sin línea de tarifa. |
| `costes.reutilizadaPorDuplicado` | `true` cuando la petición se resolvió reutilizando una ejecución anterior. |
| `costes.costeEjecucionOriginalEur` | Solo en reutilización: coste de la ejecución original, a título informativo. |

### Notas

- **Una tarifa que falta nunca hace fallar una ejecución.** El consumo se registra igual con sus tokens y páginas, el coste queda a `null` y `tarifasCompletas` pasa a `false`. Es preferible a devolver una cifra inventada.
- **La reutilización por duplicado no repite la IA de la ejecución original.** El bloque llega marcado como reutilizado; el coste de la ejecución original va aparte, para que sumar costes sobre el histórico no cuente dos veces el mismo gasto. Una reutilización que completa resumen o prompt sí tiene coste: el del prompt, y `costes.reutilizadaPorDuplicado` sigue a `true`.
- **Una llamada combinada genera un único consumo.** Cuando una sola invocación al modelo resuelve extracción y resumen a la vez, se ha pagado una vez.
- **El coste es una estimación** basada en un catálogo de tarifas mantenido a mano. No sustituye a la facturación real y conviene contrastarlo periódicamente.
- El agregado también se persiste en las columnas `CosteIAEur` y `TokensIA` de `DocumentoEjecuciones`, para poder explotarlo sin abrir el contrato.

## 7. Ejemplo completo de invocación (PowerShell)

```powershell
$body = @{
    instrucciones = @{
        expectedType      = ""
        skipDuplicateCheck = $false
        forceReprocess    = $false
      classificationOnly = $false
      executeIntegrarWhenClassificationOnly = $null
        skipGDCUpload     = $null
        classification    = @{ provider = "auto"; model = "auto" }
        extraction        = @{ provider = "auto"; model = "auto" }
    }
    documento = @{
        name    = "nota_simple.pdf"
        content = @{ base64 = [Convert]::ToBase64String([IO.File]::ReadAllBytes("C:\docs\nota_simple.pdf")) }
    }
    trazabilidad = @{
        correlationId = [guid]::NewGuid().ToString()
        submittedBy   = "test-script"
        idActivo      = "ACTIVO-001"
    }
} | ConvertTo-Json -Depth 10

$response = Invoke-RestMethod `
    -Method POST `
    -Uri "http://localhost:7071/api/IngestDocument" `
    -Headers @{ "Content-Type" = "application/json" } `
    -Body $body

$instanceId = $response.instanceId
Write-Host "Instancia iniciada: $instanceId"

# Polling: clave de sistema durabletask_extension, no la Function Key (ver §4).
# En local no hace falta clave.
$durableKey = $env:DOCUMENTIA_DURABLE_KEY
do {
    Start-Sleep -Seconds 3
    $status = Invoke-RestMethod -Uri "$($response.statusQueryUri)?code=$durableKey"
    Write-Host "Estado: $($status.runtimeStatus)"
} while ($status.runtimeStatus -in @("Pending", "Running"))

$status.output.resultado
```

---

## 8. Notas de integración

- El documento puede enviarse en Base64 (RFC 4648, sin saltos de línea) o por referencia `objectIdGDC`.
- El `correlationId` debe ser único por petición para facilitar trazabilidad en logs.
- Si `expectedType` está presente, el sistema omite la clasificación con GPT y usa el valor proporcionado con confianza 1.0. El clasificador por embeddings, si está activo en el entorno, se ejecuta en sombra y su consumo aparece en costes (ver §3).
- El markdown de un documento ya procesado se reutiliza aunque la ejecución no se reutilice: dos peticiones con el mismo contenido (mismo SHA-256 o, si no, mismo MD5), aunque lleguen con distinto `objectIdGDC`, comparten el markdown y la segunda no consume Layout. Se identifica con `detalleEjecucion.markdownFuente = "BaseDatos"` (ver §6). Con `forceReprocess = true` se vuelve a extraer.
- Las peticiones con `skipDuplicateCheck = false` (default) comparan el SHA256 del documento contra la base de datos interna. La reutilización exige la misma intención: se devuelve la última ejecución del documento con la misma clave de intención (ver §5, estado `DUPLICADO`); sin ella, el documento se descarga y procesa. La respuesta reutilizada no lleva `detalleEjecucion.postproceso.markdown`; se obtiene con el GET de §4.ter.
- Cuando el documento llega por `objectIdGDC`, además de la deduplicación por SHA256 existe la **reutilización por checksum MD5 de GDC**: si el checksum ya fue procesado, se devuelve la última ejecución con la misma intención; sin ella, el documento se descarga y procesa. El mensaje es `Resultado.MensajeReutilizacion` = "Documento ya procesado previamente (checksum GDC)...". Ver [MANUAL_DEDUPLICACION.md](../manuales/MANUAL_DEDUPLICACION.md).
- **Toda petición servida por reutilización queda registrada** (AB#100258) como una ejecución propia en la base de datos, sin contrato propio y con coste cero salvo el del prompt o resumen que complete (AB#100930), vinculada a la original y visible en el Monitor de Admin. Para el llamador el cambio es **aditivo**: el único campo nuevo (`detalleEjecucion.ejecucionOriginalGuid`) solo aparece en respuestas reutilizadas, y lo único que cambia de valor es `detalleEjecucion.instanceId` / `operationId` en esas respuestas, que pasan a ser los de la llamada actual. `statusQueryUri`, los estados y el resto del contrato no cambian. Ver [MANUAL_DEDUPLICACION.md](../manuales/MANUAL_DEDUPLICACION.md).
- **Aviso de cambio de contrato (AB#100930):** `resultado.estado = "DUPLICADO"` deja de emitirse en modo estricto (`Dedup:ModoEstricto = true`, el defecto): un documento duplicado sin ejecución con la misma intención se procesa y devuelve el estado del procesamiento, con `detalleEjecucion.motivoNoReutilizacion` informado. Los integradores que dependan de un `DUPLICADO` con contrato vacío deben tratar la respuesta como una procesada normal. Además, una petición que cambia modo, nivel, restricción de tipologías, `expectedType` o modelo, o que pide más páginas, ya no recibe la ejecución anterior sino un reproceso. El resto de campos del contrato no cambia; los campos nuevos de `detalleEjecucion` son aditivos. Desplegado en PRO con la release v1.1.0 (2026-10-16); el criterio de aceptación de AB#100930 se midió en PRO el 2026-11-18 (56 reutilizaciones, 0 anomalías). El interruptor `Dedup:ModoEstricto` sigue en el código y en el pipeline; su retirada está pendiente de decidir.
- Si `skipGDCUpload=true` (o se fuerza automáticamente por entrada `objectIdGDC`), el paso GDC finaliza como `Skipped` y se reporta como exitoso (`detalleEjecucion.gdc.exitoso=true`).
- Si se envía `instrucciones.prompt`, la validación ocurre en el trigger HTTP (respuesta `400` inmediata si inválido). No es necesario esperar al resultado de la orquestación para detectar errores de prompt.
- En `classificationOnly=true`, `Integrar` solo se ejecuta con `executeIntegrarWhenClassificationOnly=true` y `trazabilidad.idActivo` informado.

### Endpoints externos GDC consumidos

El backend consume un único endpoint configurable `GDC:Endpoint` de SINTWS `IDocService` y ejecuta sobre él las operaciones SOAP:

- `searchEntities` (deduplicación previa a subida)
- `create` (alta documental)
- `get` (metadatos/descarga por `objectIdGDC`)

---

## 9. Endpoints Admin de configuración dinámica

Estos endpoints gestionan configuración de tipologías, modelos y plugins en base de datos. Todos son `AuthorizationLevel.Function`, salvo `GET /api/tipologias` (§9.5), que es anónimo.

**Formato del cuerpo de error:** los endpoints admin devuelven `{ "error": "..." }`; el grupo de Prompts (§9.2.bis) devuelve `{ "message", "errors", "timestampUtc" }`. Códigos habituales de admin: `200`, `201`, `204`, `400`, `404` y `409`.

### 9.1 Tipologías

El identificador de ruta es el `Id` numérico (`{id:int}`), no el código.

| Método | Ruta | Descripción | Códigos |
|---|---|---|---|
| `GET` | `/api/management/tipologias` | Lista tipologías/versiones con estado. | 200 |
| `GET` | `/api/management/tipologias/{id}` | Obtiene una tipología por Id. | 200, 404 |
| `POST` | `/api/management/tipologias` | Crea una tipología nueva. | 201, 400, 409 (código ya existente) |
| `PUT` | `/api/management/tipologias/{id}` | Edita la tipología. | 200, 400, 404, 409 (solo editable en `Draft` o `Retired`) |
| `POST` | `/api/management/tipologias/{id}/publicar` | Publica (`Published`) la tipología. Revalida configuración y modelos. | 200, 400, 404 |
| `POST` | `/api/management/tipologias/{id}/retirar` | Retira (`Retired`) la tipología. | 200, 404 |
| `POST` | `/api/management/tipologias/{id}/draft` | Devuelve la tipología a `Draft`. | 200, 404 |
| `GET` | `/api/management/tipologias/{id}/audit` | Auditoría de la tipología. | 200, 404 |
| `GET` | `/api/management/tipologias/{id}/versions` | Versiones de la familia. | 200, 404 |
| `GET` | `/api/management/tipologias/{id}/diff/{otherId}` | Compara dos versiones de la misma familia. | 200, 400, 404 |
| `GET` | `/api/management/tipologias/{id}/export` | Exporta la tipología (ZIP). | 200, 404 |
| `POST` | `/api/management/tipologias/import` | Importa un paquete ZIP en Base64. | 201, 400, 409 |

### 9.2 Modelos

| Método | Ruta | Descripción |
|---|---|---|
| `GET` | `/api/management/modelos/{tipo}` | Lista modelos del tipo indicado (`clasificacion`, `extraccion`, `prompt`, `layout`, `tarifas`, `embeddings`); un tipo no reconocido devuelve `400`. |
| `POST` | `/api/management/modelos` | Crea un modelo nuevo. |
| `PUT` | `/api/management/modelos/{id}` | Actualiza un modelo existente. |
| `DELETE` | `/api/management/modelos/{id}` | Desactiva el modelo (soft-delete, `Activo=false`). Responde `200` con la entidad. |

**Enmascarado de secretos y round-trip:** en todas las respuestas anteriores (GET/POST/PUT/DELETE), `ConfiguracionJson` sale con los valores de las propiedades sensibles enmascarados como `"***"`. Se considera sensible cualquier propiedad cuyo nombre contenga (sin distinguir mayúsculas) `apikey`, `password`, `secret` o `accountkey`, aplicado recursivamente en objetos y arrays anidados. En escritura (`POST`/`PUT`), si una propiedad sensible llega con el valor exacto `"***"`, se conserva el valor previamente almacenado para esa misma ruta del JSON; esto permite editar un modelo (p. ej. cambiar el proveedor) sin reenviar la clave real y sin destruirla. Para sustituir un secreto basta con enviar el valor nuevo en claro en lugar de `"***"`.

### 9.2.bis Prompts de clasificación

| Método | Ruta | Descripción |
|---|---|---|
| `GET` | `/api/management/prompts` | Lista todas las plantillas (todas las versiones, con `IsActive`). |
| `GET` | `/api/management/prompts/{id}` | Obtiene una plantilla por Id. |
| `GET` | `/api/management/prompts/by-key/{promptKey}` | Lista las versiones de una `PromptKey`. |
| `POST` | `/api/management/prompts` | Crea una nueva versión en borrador (`IsActive=false`). |
| `PUT` | `/api/management/prompts/{id}` | Actualiza una versión en borrador. |
| `PUT` | `/api/management/prompts/{id}/activate` | Activa la versión indicada; desactiva la versión activa anterior de la misma `PromptKey`. |
| `POST` | `/api/management/prompts/rollback` | Reactiva una versión anterior (`PromptKey` + `TargetVersion`); desactiva la versión activa actual. |
| `DELETE` | `/api/management/prompts/{id}` | Elimina físicamente una versión en borrador. |

**Formato de error:** este grupo devuelve `{ "message", "errors", "timestampUtc" }` y no `{ "error" }`. Códigos: `200`, `201`, `204`, `400`, `403`, `404`, `409` (activar una versión ya activa, rollback a una versión ya activa) y `500` (fallo al actualizar con `PUT`).

**Inmutabilidad de la versión activa:** `PUT` y `DELETE` devuelven **`403 Forbidden`** si la versión (`IsActive=true`) está activa. El flujo correcto para cambiar el contenido de un prompt en producción es: crear una nueva versión borrador (`POST`) con el contenido deseado y activarla (`PUT .../activate`); la versión anterior se desactiva automáticamente y sigue disponible para rollback. `DELETE` sobre una versión en borrador (`IsActive=false`) es un borrado físico (no soft-delete) y responde `204 No Content`.

**Validación de contenido:** solo se valida la longitud de `Content` (mínimo 10, máximo 16000 caracteres). Los placeholders (`{CONTEXT_PROMPT}`, `{TDN1_CATALOG}`, `{TDN2_CATALOG}`, `{TDN1_CODE}`, `{DOCUMENT_TEXT}`, `{campo}`, `{contenido}`) **no se validan en backend**; es flexibilidad deliberada para permitir edición iterativa de prompts sin bloquear por nombres de placeholder. Detalle completo en [ESPECIFICACION_PROMPTS_CONFIGURABLES.md](../especificaciones/ESPECIFICACION_PROMPTS_CONFIGURABLES.md).

### 9.2.ter Configuración efectiva

| Método | Ruta | Descripción |
|---|---|---|
| `GET` | `/api/management/configuration` | Diagnóstico de configuración efectiva del Function App (valores enmascarados, entorno, orígenes de configuración). |

El campo `environment` de la respuesta se resuelve con esta precedencia: app setting **`EnvironmentName`** (nuevo; lo despliega el pipeline por entorno: `Development`/`Preproduction`/`Production`) → `AZURE_FUNCTIONS_ENVIRONMENT` → `DOTNET_ENVIRONMENT` → `"Unknown"`. No se usa `AZURE_FUNCTIONS_ENVIRONMENT` como fuente principal: en un Function App desplegado, esa variable también cambia el comportamiento del host (fallback a base de datos InMemory y omisión de validación de certificados TLS cuando vale `"Development"`), efecto no deseado en un entorno real.

### 9.3 Plugins por tipología

| Método | Ruta | Descripción |
|---|---|---|
| `GET` | `/api/management/plugins-tipologias` | Lista configuraciones de plugins por tipología. |
| `GET` | `/api/management/plugins-tipologias/{tipologiaCodigo}` | Obtiene configuración de una tipología. |
| `PUT` | `/api/management/plugins-tipologias/{tipologiaCodigo}` | Crea/actualiza borrador (`Draft`) de plugins. |
| `POST` | `/api/management/plugins-tipologias/{tipologiaCodigo}/publicar` | Publica (`Published`) la configuración de plugins. |
| `POST` | `/api/management/plugins-tipologias/{tipologiaCodigo}/retirar` | Retira (`Retired`) la configuración de plugins. |

### 9.4 Validaciones relevantes

- `PUT` de tipologías y plugins valida que el JSON sea deserializable.
- `POST publicar` vuelve a validar antes de promover a `Published`.
- Si un recurso no existe, la API devuelve `404 Not Found`.
- Si el JSON es inválido, la API devuelve `400 Bad Request` con detalle en `error` (en Prompts, en `message`/`errors`).
- `POST publicar` de tipologías devuelve `400` (no `409`) cuando la configuración o los modelos no son válidos.

### 9.5 Otros endpoints

Solo se listan ruta, método, autenticación y códigos; los cuerpos no se documentan aquí.

| Método | Ruta | Auth | Códigos |
|---|---|---|---|
| `GET` | `/api/tipologias` (listado público de tipologías) | Anónimo | 200 (500 del host ante excepción) |
| `GET` | `/api/documentos/{sha256}/markdown` (§4.ter) | Function | 200, 304, 404 |
| `GET` | `/api/ejecuciones/{guid}/markdown` (§4.ter) | Function | 200, 304, 404 |
| `GET` | `/api/management/catalogotdn1` | Function | 200 |
| `GET` | `/api/management/catalogotdn1/{id}` | Function | 200, 404 |
| `POST` | `/api/management/catalogotdn1` | Function | 201, 400, 409 |
| `PUT` | `/api/management/catalogotdn1/{id}` | Function | 200, 400, 404, 409 |
| `DELETE` | `/api/management/catalogotdn1/{id}` | Function | 204, 404, 409 (tiene TDN2 asociados) |
| `GET` | `/api/management/catalogotdn2` | Function | 200 |
| `GET` | `/api/management/catalogotdn2/{id}` | Function | 200, 404 |
| `GET` | `/api/management/catalogotdn2/by-tdn1/{codigoTdn1}` | Function | 200, 400 |
| `POST` | `/api/management/catalogotdn2` | Function | 201, 400, 409 |
| `PUT` | `/api/management/catalogotdn2/{id}` | Function | 200, 400, 404, 409 |
| `DELETE` | `/api/management/catalogotdn2/{id}` | Function | 204, 404 |
| `GET` | `/api/management/ejecuciones` | Function | 200 |
| `GET` | `/api/management/ejecuciones/{guid}/detalle` | Function | 200, 404 |
| `GET` | `/api/management/ejecuciones/costes` | Function | 200 |
| `GET` | `/api/management/ejecuciones/agregados` | Function | 200 |

Las rutas de tipologías (`draft`, `audit`, `versions`, `diff`, `export`, `import`) están en §9.1.

