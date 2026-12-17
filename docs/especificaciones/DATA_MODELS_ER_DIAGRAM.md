# Data Models & ER Diagram — DocumentIA

> Última revisión: 2026-11-27 (AB#101582, `ReleaseAplicada` aplicada en DEV). Revisión previa: 2026-11-26 (AB#101570, entidad `ReleaseAplicada` y migración `20261126190743_ReleaseAplicada`). Revisión previa: 2026-11-22 (AB#101447, contraste con las entidades EF, `DocumentIADbContext`, las 38 migraciones de entonces de `src/backend/DocumentIA.Data/Migrations/` y los scripts de `scripts/database/`). Ahora son 39 migraciones. Versión del esquema: 1.25 (`20261126190743_ReleaseAplicada`).

## 1. Introducción

La base de datos DocumentIA está diseñada para un sistema de **clasificación inteligente de documentos** que:

- **Ingesta**: Recibe documentos PDF, extrae contenido, calcula checksums (SHA256, MD5, CRC32)
- **Clasificación**: Asigna tipologías (TDN1/TDN2), confianza global, y categorización
- **Extracción**: Recupera campos específicos usando modelos de Document Intelligence (DI)
- **Validación**: Aplica reglas de negocio, corrige inconsistencias, reporta errores/warnings
- **Integración**: Envía resultados a sistemas externos (GDC, Asset Resolver)
- **Auditoría**: Registra todas las operaciones con trazabilidad completa

**Normalización**: 3NF con soporte para JSON configuracional y versionado

**ORM**: Entity Framework Core 8.0.1 (`DocumentIA.Data` en .NET 8; `DocumentIA.Functions` en .NET 10)

**Estrategia de Identidad**: Identity (1,1) en SQL Server

---

## 2. ER Diagram (Mermaid)

```mermaid
erDiagram
    DOCUMENTOS ||--|| RESULTADOS_PROCESAMIENTO : tiene
    DOCUMENTOS ||--o{ AUDITORIA : registra
    DOCUMENTOS ||--o{ DOCUMENTO_EJECUCIONES : contiene
    DOCUMENTO_EJECUCIONES |o--o{ DOCUMENTO_EJECUCIONES : reutiliza
    DOCUMENTO_EJECUCIONES ||--o{ PLUGIN_EJECUCIONES : ejecuta
    DOCUMENTO_EJECUCIONES ||--o{ VALIDACION_RESULTADOS : valida
    CATALOGO_TDN1 ||--o{ CATALOGO_TDN2 : agrupa

    DOCUMENTOS {
        int Id PK
        string Guid "GUID del documento en origen (sin índice único)"
        string NombreArchivo
        string SHA256 UK "Hash único para deduplicación"
        string MD5 "Hash de verificación"
        string CRC32 "Checksum rápido"
        long TamanoBytes
        string Estado "Pendiente|Procesando|OK|Error|BajaConfianza"
        string Tipologia "Código de tipología asignado"
        string Tdn1 "Clasificación nivel 1"
        string Tdn2 "Clasificación nivel 2"
        string Matricula "Identificador de bien inmueble"
        double ConfianzaGlobal
        int Paginas "Número de páginas"
        int PagesProcessed "Páginas procesadas exitosamente"
        string RutaBlobStorage "Ruta en Azure Blob Storage"
        string NormalizacionMarkdownCompressed "Markdown Base64+GZip (historico, escritura dual)"
        binary NormalizacionMarkdownGzip "Markdown GZip binario (AB#100169)"
        int MarkdownPaginas "Páginas cubiertas por el markdown (AB#100246)"
        bool MarkdownCompleto "Markdown de todas las páginas (AB#100246)"
        string EvidenceUri "URI para auditoría"
        string ClassifierVersion "Versión del clasificador"
        string DedupSha256 "Hash de deduplicación"
        string CorrelationId "ID para trazabilidad"
        string SubmittedBy "Usuario que envió"
        string IdGDC "ID en Gestión Documental Central"
        string IdActivo "ID del activo inmobiliario"
        datetime FechaCreacion
        datetime FechaProceso
        datetime FechaExpiracionBlob "Para políticas de retención"
        datetime FechaActualizacion
    }

    RESULTADOS_PROCESAMIENTO {
        int Id PK
        int DocumentoId FK "1:1 con Documentos"
        string ModeloClasificacion
        double ConfianzaClasificacion
        bool FallbackLLM
        string ModeloExtraccion
        bool LayoutEnabled
        string DatosExtraidosJson "Campos extraídos (JSON)"
        string NormalizacionesJson "Post-procesamiento (JSON)"
        string ValidacionesJson "Reglas aplicadas (JSON)"
        string InconsistenciasJson "Alertas encontradas (JSON)"
        string ModuloIntegracion "Sistema destino"
        string ResultadoIntegracion "OK|REVISION|ERROR"
        int TiempoNormalizacionMs
        int TiempoClasificacionMs
        int TiempoExtraccionMs
        int TiempoValidacionMs
        int TiempoIntegracionMs
        int TiempoTotalMs
        int NumeroEjecucion "Secuencial"
        int TotalPluginsEjecutados
        int TotalValidacionesAplicadas
        int TotalErroresValidacion
        int TotalWarningsValidacion
        double PorcentajeCompletitud
        datetime FechaCreacion
    }

    TIPOLOGIAS {
        int Id PK
        string Codigo UK "ej: tasacion"
        string Nombre
        string Version "Semantic versioning"
        bool Activa
        int Estado "Draft|Published|Retired"
        string ConfiguracionJson "Modelos, umbrales, reglas (JSON)"
        datetime FechaCreacion
        datetime FechaActualizacion
        datetime PublicadaEn
        string PublicadaPor
        string VersionPublicada
        string CreadoPor
    }

    AUDITORIA {
        int Id PK
        int DocumentoId FK
        string Accion "Ingesta|Clasificacion|Extraccion|Error"
        string Nivel "Info|Warning|Error"
        string Mensaje
        string DetallesJson
        string Usuario
        datetime FechaHora
    }

    DOCUMENTO_EJECUCIONES {
        int Id PK
        int DocumentoId FK
        string EjecucionGuid UK "UUID de ejecución"
        string InstanceId "ID de Durable Functions"
        string OperationId "W3C TraceId (App Insights operation_Id)"
        datetime FechaEjecucion
        string SubmittedBy "Solicitante (trazabilidad.submittedBy)"
        string Tipologia
        string EstadoFinal "OK|REVISION|ERROR"
        double ConfianzaGlobal
        string ModeloClasificacion
        double ConfianzaClasificacion
        bool UseFallbackLLM
        bool ClassificationOnly "Solo clasificación, sin extracción"
        string NivelClasificacion
        string IdActivo "Activo resuelto, normalizado (AB#100168)"
        bool ReutilizadaPorDuplicado "Petición servida con otro contrato (AB#100258)"
        int EjecucionOriginalId FK "Ejecución cuyo contrato se devolvió (autorreferencia)"
        string ClaveIntencion "Hash de la intención de la petición (AB#100930, ADR-003)"
        string ClaveIntencionJson "Componentes de la clave de intención"
        string MotivoReutilizacion "Por qué se reutilizó o no"
        string DatosOriginalesJson "Ya no se graba (AB#100166); historico intacto"
        string DatosFinalesJson "Ya no se graba (AB#100166); historico intacto"
        string ContratoSalidaCompletoJson "Contrato JSON sin timeline desde AB#100166"
        string ActivityTimelineJson "Timeline de actividades (fuente unica)"
        string AssetResolverResultJson "Resultados de Asset Resolver"
        int DuracionTotalMs
        int DuracionClasificacionMs
        int DuracionExtraccionMs
        int DuracionValidacionMs
        int DuracionIntegracionMs
        int DuracionGDCMs
        int DuracionPersistenciaMs
        int DuracionAssetResolverMs
        decimal CosteIAEur "Coste EUR de servicios de IA (AB#100232)"
        int TokensIA "Tokens de IA consumidos (AB#100232)"
        decimal CosteLayoutEur "Desglose por actividad (AB#100236)"
        decimal CosteClasificacionEur "Desglose por actividad (AB#100236)"
        decimal CosteExtraccionEur "Desglose por actividad (AB#100236)"
        decimal CostePromptEur "Desglose por actividad (AB#100236)"
        bool CosteEstimado "True si procede del relleno retroactivo (AB#100236)"
    }

    PLUGIN_EJECUCIONES {
        int Id PK
        int EjecucionId FK
        string PluginKey
        int Priority
        bool Success
        string Mensaje
        int StatusCode
        int DurationMs
        string Error
        string DatosEnriquecidosJson
        datetime FechaEjecucion
    }

    VALIDACION_RESULTADOS {
        int Id PK
        int EjecucionId FK
        string Campo
        string Severidad "Error|Warning|Info"
        string Mensaje
        string ValorOriginal
        string ValorEsperado
        bool Pasado
        datetime FechaValidacion
    }

    MODELO_CONFIGS {
        int Id PK
        int Tipo "Clasificacion|Extraccion|Prompt|Layout|Tarifas|Embeddings"
        string Key UK "ej: openai-gpt4-prod"
        string Provider "openai|local|custom"
        bool Activo
        string ConfiguracionJson
        datetime FechaCreacion
        datetime FechaActualizacion
        string CreadoPor
    }

    PLUGIN_TIPOLOGIA_CONFIGS {
        int Id PK
        string TipologiaCodigo UK
        string ConfiguracionJson
        int Estado "Draft|Published|Retired"
        datetime FechaCreacion
        datetime FechaActualizacion
        datetime PublicadaEn
        string PublicadaPor
    }

    TIPOLOGIA_CONFIG_AUDIT {
        int Id PK
        int TipologiaId "Referencia lógica a Tipologias, sin FK"
        string Accion "Created|Updated|Published|Retired"
        string Usuario
        datetime FechaHora
        string DetallesJson
    }

    CATALOGO_TDN1 {
        int Id PK
        string Codigo UK "ej: ACTE"
        string Nombre
        string Descripcion
        string TDN2_Prompt "Prompt personalizado para Phase 2"
    }

    CATALOGO_TDN2 {
        int Id PK
        string Codigo UK "ej: ACTE-01"
        string Nombre
        string Descripcion
        string CodigoTdn1
        int Tdn1Id FK
    }

    PROMPT_TEMPLATES {
        long Id PK
        string PromptKey "ej: summary.system"
        int Version
        string Content "Texto del prompt (hasta 16000)"
        bool IsActive "Una versión activa por clave"
        string Description
        datetime CreatedAtUtc
        string CreatedBy
        datetime UpdatedAtUtc
        string UpdatedBy
        datetime PublishedAtUtc
        string PublishedBy
    }

    RELEASE_APLICADA {
        int Id PK
        string Version "ej: v1.2.0"
        string Paso "Ruta del paso o __cierre__"
        string HashContenido "SHA-256 del contenido efectivo ejecutado"
        string Resultado "Aplicado o Revertido"
        string BuildId
        datetime FechaUtc
    }
```

> Las relaciones `Tipologias → TipologiaConfigAudit` y `ModeloConfigs → PluginTipologiaConfigs` que aparecían en versiones anteriores no existen como claves foráneas: la primera es un índice sobre `TipologiaId` sin FK y la segunda se resuelve por `TipologiaCodigo` (texto). `PromptTemplates` no tiene FK con ninguna tabla.

---

## 3. Descripción de Tablas

### 3.1 **Documentos** (Documentos)

**Propósito**: Registro central de todos los documentos procesados en el sistema.

**PK**: `Id`  
**Índices**:
- `IX_Documentos_SHA256` (UNIQUE) - Deduplicación
- `IX_Documentos_CorrelationId` - Trazabilidad
- `IX_Documentos_Estado` - Filtros de estado
- `IX_Documentos_FechaExpiracionBlob` - Políticas de retención
- `IX_Documentos_FechaExpiracionBlob_RutaBlobStorage` - Limpieza de blobs
- `IX_Documentos_MD5` (INCLUDE `SHA256`) - Deduplicación por MD5 sin recorrer la tabla (`20261005140618_IndiceDocumentosMD5`, AB#100863; en PRO con `scripts/database/indice-documentos-md5-pro.sql`, `ONLINE = ON`)

| Campo | Tipo | Restricciones | Descripción |
|-------|------|---------------|-------------|
| **Id** | INT | PK, Identity(1,1) | Identificador único |
| **Guid** | NVARCHAR(100) | NOT NULL | UUID del documento en sistema origen (sin índice único; la unicidad es por `SHA256`) |
| **NombreArchivo** | NVARCHAR(500) | NOT NULL | Nombre original del PDF |
| **SHA256** | NVARCHAR(64) | NOT NULL, UK | Hash para deduplicación |
| **MD5** | NVARCHAR(32) | NOT NULL | Hash de verificación rápida |
| **CRC32** | NVARCHAR(8) | NOT NULL | Checksum |
| **TamanoBytes** | BIGINT | NOT NULL | Tamaño en bytes |
| **Tipologia** | NVARCHAR(100) | NULL | Código tipología asignada |
| **Tdn1** | NVARCHAR(50) | NULL | Clasificación jerárquica nivel 1 |
| **Tdn2** | NVARCHAR(100) | NULL | Clasificación jerárquica nivel 2 |
| **Matricula** | NVARCHAR(50) | NULL | Identificador de bien inmueble (SAREB) |
| **Estado** | NVARCHAR(500) | NOT NULL | Estado actual (máx. 500 para errores complejos) |
| **ConfianzaGlobal** | FLOAT | NULL | Confianza agregada (0.0-1.0) |
| **Paginas** | INT | NOT NULL | Número total de páginas |
| **PagesProcessed** | INT | NOT NULL DEFAULT 0 | Páginas procesadas exitosamente |
| **RutaBlobStorage** | NVARCHAR(500) | NULL | URL en Azure Blob Storage |
| **NormalizacionMarkdownCompressed** | NVARCHAR(MAX) | NULL | Markdown normalizado como Base64 de GZip. **Forma histórica** (AB#100169): se sigue escribiendo en paralelo a la columna binaria para que revertir código o migración no pierda datos; su retirada es una fase posterior |
| **NormalizacionMarkdownGzip** | VARBINARY(MAX) | NULL | Markdown normalizado en GZip binario (AB#100169). Ocupa ~2,7× menos que la variante Base64; la lectura prueba esta columna primero y cae a la Base64. Histórico migrado con `scripts/database/migrar-markdown-a-binario.ps1`. La escritura dual sigue vigente el 2026-11-22 (`PersistirActivity` graba ambas columnas) |
| **MarkdownPaginas** | INT | NULL | Páginas cubiertas por el markdown persistido (`20260908135330_MarkdownCobertura`, AB#100246); NULL en el histórico hasta el backfill |
| **MarkdownCompleto** | BIT | NOT NULL DEFAULT 0 | 1 cuando el markdown cubre todas las páginas del documento (AB#100246) |
| **EvidenceUri** | NVARCHAR(500) | NULL | URI para auditoría externa |
| **ClassifierVersion** | NVARCHAR(50) | NULL | Versión del modelo de clasificación |
| **DedupSha256** | NVARCHAR(64) | NULL | Hash deduplicado (si aplica) |
| **CorrelationId** | NVARCHAR(100) | NOT NULL | ID de trazabilidad (W3C TraceId) |
| **SubmittedBy** | NVARCHAR(200) | NULL | Usuario que envió el documento |
| **IdGDC** | NVARCHAR(100) | NULL | ID en Gestión Documental Central |
| **IdActivo** | NVARCHAR(100) | NULL | ID del activo inmobiliario |
| **FechaCreacion** | DATETIME2 | NOT NULL | Timestamp de creación (UTC) |
| **FechaProceso** | DATETIME2 | NULL | Timestamp de procesamiento |
| **FechaExpiracionBlob** | DATETIME2 | NULL | Fecha de eliminación programada |
| **FechaActualizacion** | DATETIME2 | NULL | Última actualización |

**Navegación**: 
- → `ResultadosProcesamiento` (1:1)
- → `Auditoria` (1:N)
- → `DocumentoEjecuciones` (1:N)

**Ejemplo de datos**:
```json
{
  "Id": 101,
  "Guid": "d8f4c923-1b2a-49e7-a8c1-2d3e4f5a6b7c",
  "NombreArchivo": "tasacion_2026_01.pdf",
  "SHA256": "a1b2c3d4e5f6...",
  "Estado": "OK",
  "Tipologia": "tasacion",
  "Tdn1": "CERT",
  "Tdn2": "CERT-03",
  "ConfianzaGlobal": 0.92,
  "Paginas": 15,
  "CorrelationId": "550e8400-e29b-41d4-a716-446655440000",
  "FechaCreacion": "2026-06-10T14:23:45Z"
}
```

---

### 3.2 **ResultadosProcesamiento** (Resultados de Procesamiento)

**Propósito**: Almacena todos los resultados de extracción, validación e integración para cada documento.

**PK**: `Id`  
**FK**: `DocumentoId` → Documentos (1:1, Cascade Delete)  
**Índice**: `IX_ResultadosProcesamiento_DocumentoId` (UNIQUE)

| Campo | Tipo | Descripción |
|-------|------|-------------|
| **Id** | INT | PK |
| **DocumentoId** | INT | FK a Documentos |
| **ModeloClasificacion** | NVARCHAR(200) | Modelo usado (ej: gpt-4o-2024-08-06) |
| **ConfianzaClasificacion** | FLOAT | Confianza de tipología (0.0-1.0) |
| **FallbackLLM** | BIT | Si usó LLM como fallback |
| **ModeloExtraccion** | NVARCHAR(200) | Modelo Document Intelligence |
| **LayoutEnabled** | BIT | Si se usó análisis de layout |
| **DatosExtraidosJson** | NVARCHAR(MAX) | Campos extraídos (JSON) |
| **NormalizacionesJson** | NVARCHAR(MAX) | Transformaciones aplicadas (JSON) |
| **ValidacionesJson** | NVARCHAR(MAX) | Reglas de negocio aplicadas (JSON) |
| **InconsistenciasJson** | NVARCHAR(MAX) | Alertas y discrepancias (JSON) |
| **ModuloIntegracion** | NVARCHAR(200) | Sistema destino (GDC, Asset Resolver) |
| **ResultadoIntegracion** | NVARCHAR(50) | OK, REVISION, ERROR |
| **TiempoNormalizacionMs** | INT | Duración post-procesamiento |
| **TiempoClasificacionMs** | INT | Duración clasificación |
| **TiempoExtraccionMs** | INT | Duración extracción |
| **TiempoValidacionMs** | INT | Duración validación |
| **TiempoIntegracionMs** | INT | Duración integración |
| **TiempoTotalMs** | INT | Duración total end-to-end |
| **NumeroEjecucion** | INT | Número secuencial de intentos |
| **TotalPluginsEjecutados** | INT | Cantidad de plugins ejecutados |
| **TotalValidacionesAplicadas** | INT | Cantidad de reglas aplicadas |
| **TotalErroresValidacion** | INT | Cantidad de errores encontrados |
| **TotalWarningsValidacion** | INT | Cantidad de warnings |
| **PorcentajeCompletitud** | FLOAT | % de campos extraídos exitosamente |
| **FechaCreacion** | DATETIME2 | UTC |

**Ejemplo de JSON**:
```json
{
  "DatosExtraidosJson": {
    "Direccion": "Calle Principal 123, Madrid",
    "ValorCatastral": 450000,
    "Superficie": 125.5,
    "AnyoConstitucion": 1985
  },
  "NormalizacionesJson": {
    "Direccion": "normalizado a formato SAREB",
    "ValorCatastral": "convertido a EUR"
  },
  "ValidacionesJson": {
    "SuperficieRazonable": "PASS (100-200 m²)",
    "ValorCatastralVsAvaluo": "WARNING (diferencia >15%)"
  }
}
```

---

### 3.3 **Tipologias** (Tipologías de Documentos)

**Propósito**: Catálogo dinámico de tipologías, modelos y configuraciones.

**PK**: `Id`  
**Índices**:
- `IX_Tipologias_Codigo` (UNIQUE)

| Campo | Tipo | Descripción |
|-------|------|-------------|
| **Id** | INT | PK |
| **Codigo** | NVARCHAR(100) | Código único (ej: tasacion) |
| **Nombre** | NVARCHAR(200) | Nombre legible (ej: Tasación) |
| **Version** | NVARCHAR(50) | Semantic versioning (ej: 1.2.3) |
| **Activa** | BIT | Si está en uso |
| **Estado** | INT | Draft (0), Published (1), Retired (2) |
| **ConfiguracionJson** | NVARCHAR(MAX) | Configuración jerárquica (JSON) |
| **FechaCreacion** | DATETIME2 | Timestamp |
| **FechaActualizacion** | DATETIME2 | Última edición |
| **PublicadaEn** | DATETIME2 | Cuándo fue publicada |
| **PublicadaPor** | NVARCHAR(200) | Quién la publicó |
| **VersionPublicada** | NVARCHAR(50) | Versión publicada en producción |
| **CreadoPor** | NVARCHAR(200) | Creador original |

**Estructura de ConfiguracionJson** (v1.5+):
```json
{
  "classification": {
    "tdn1": "CERT",
    "tdn2": "CERT-03",
    "gptDescripcion": "Certificado de tipo X...",
    "enableRules": true
  },
  "extraction": {
    "modelKey": "openai-gpt4o-prod",
    "fields": [
      {"name": "direccion", "required": true, "type": "string"},
      {"name": "valoCatastral", "required": false, "type": "number"}
    ]
  },
  "confidenceConfig": {
    "clasifUmbralFallback": 0.75,
    "extracUmbralFallback": 0.80
  },
  "gdc": {
    "skipUpload": false,
    "matricula": "01234567",
    "tipoDocumento": "CERT",
    "subtipoDocumento": "CERT-03"
  },
  "promptConfig": {
    "enabled": true,
    "modelKey": "gpt4o-mini",
    "systemPrompt": "...",
    "temperature": 0.0,
    "contentMode": "markdown"
  }
}
```

---

### 3.4 **DocumentoEjecuciones** (Historial de Ejecuciones)

**Propósito**: Registra cada ejecución del pipeline con orquestación, duraciones por actividad, y estado detallado.

**PK**: `Id`  
**FK**: `DocumentoId` → Documentos (Cascade Delete); `EjecucionOriginalId` → DocumentoEjecuciones (autorreferencia, `ON DELETE NO ACTION`, creada `WITH NOCHECK` en PRO porque todas las filas previas tienen la columna a NULL; AB#100258)  
**Índices**:
- `IX_DocumentoEjecuciones_EjecucionGuid` (UNIQUE) - Deduplicación
- `IX_DocumentoEjecuciones_FechaEjecucion_Monitor` - Cubriente del Monitor Admin (AB#100185):
  clave `FechaEjecucion` + INCLUDE de las columnas escalares que usan los filtros, agregados
  y listado (17 en origen; 19 desde AB#100258, al incluir `ReutilizadaPorDuplicado` y
  `EjecucionOriginalId`; 26 desde AB#100662, al incluir las siete columnas de coste
  `CosteIAEur`, `CosteEstimado`, `CosteLayoutEur`, `CosteClasificacionEur`, `CosteExtraccionEur`,
  `CostePromptEur` y `TokensIA`, que agrega la sección /costes del Admin); sustituye al índice
  simple sobre `FechaEjecucion`. En PRO se recrea con `DROP_EXISTING = ON, ONLINE = ON` mediante
  un script propio por cambio (`scripts/database/indice-monitor-reutilizacion-pro.sql`,
  `scripts/database/indice-monitor-costes-pro.sql`), no con el script idempotente de EF (que lo
  reconstruiría sin `ONLINE`)
- `IX_DocumentoEjecuciones_EjecucionOriginalId` - Detalle "reutilizada N veces" y coste evitado (AB#100258)
- `IX_DocumentoEjecuciones_InstanceId_Reutilizadas` - Filtrado `WHERE ReutilizadaPorDuplicado = 1`;
  guarda de idempotencia de la traza de reutilización (AB#100258)
- `IX_DocumentoEjecuciones_IdActivo_DocumentoId` - Consulta por activo (AB#100168); sustituye a
  `IX_DocumentoEjecuciones_IdActivoNormalizado_DocumentoId`, que colgaba de una columna
  calculada sobre `DatosFinalesJson` (columna que dejó de grabarse)
- `IX_DocumentoEjecuciones_Documento_Clave` (`DocumentoId`, `ClaveIntencion`, `FechaEjecucion DESC`; INCLUDE
  `EjecucionGuid`, `Tipologia`, `EstadoFinal`, `ReutilizadaPorDuplicado`) - Búsqueda de la última ejecución
  reutilizable con la misma intención (`20261013092225_ClaveIntencionDedup`, AB#100930, ADR-003). En PRO con
  `scripts/database/indice-documento-clave-pro.sql`, que además añade las tres columnas
- `IX_DocumentoEjecuciones_DocumentoId` - Índice de la FK a Documentos, declarado explícito

| Campo | Tipo | Descripción |
|-------|------|-------------|
| **Id** | INT | PK |
| **DocumentoId** | INT | FK a Documentos |
| **EjecucionGuid** | NVARCHAR(36) | UUID único para deduplicación |
| **InstanceId** | NVARCHAR(200) | ID de Durable Functions (Azure) |
| **OperationId** | NVARCHAR(100) | W3C TraceId para App Insights |
| **FechaEjecucion** | DATETIME2 | Timestamp de inicio |
| **SubmittedBy** | NVARCHAR(200) | Solicitante de la ejecución (`trazabilidad.submittedBy`). NULL en ejecuciones anteriores a la migración `20260805100351_AgregarSubmittedByEjecucion`; las consultas del Monitor aplican fallback al `SubmittedBy` del documento |
| **Tipologia** | NVARCHAR(100) | Tipología procesada |
| **EstadoFinal** | NVARCHAR(50) | OK, REVISION, ERROR |
| **ConfianzaGlobal** | FLOAT | Confianza agregada final |
| **ModeloClasificacion** | NVARCHAR(200) | Modelo usado |
| **ConfianzaClasificacion** | FLOAT | Confianza de clasificación |
| **UseFallbackLLM** | BIT | Si se activó fallback |
| **ClassificationOnly** | BIT | Solo clasificación (sin extracción) |
| **NivelClasificacion** | NVARCHAR(20) | Level (ej: "Full") |
| **IdActivo** | NVARCHAR(100) | Activo resuelto en esta ejecución, normalizado en escritura (trim + mayúsculas). Sustituye a la columna calculada `IdActivoNormalizado` (AB#100168); el histórico se rellenó con `scripts/database/backfill-idactivo.ps1` |
| **ReutilizadaPorDuplicado** | BIT NOT NULL DEFAULT 0 | 1 = la fila registra una petición servida con el contrato de otra ejecución (deduplicación). No es una ejecución de IA: no tiene contrato ni coste propios y el Monitor, los agregados y el SP por IdActivo la excluyen por defecto (AB#100258) |
| **EjecucionOriginalId** | INT NULL | Ejecución cuyo contrato se devolvió. Solo informada cuando `ReutilizadaPorDuplicado = 1`. NULL en las reutilizaciones grabadas antes de la corrección `36dbd24` (AB#100258) |
| **DatosOriginalesJson** | NVARCHAR(MAX) | **Ya no se graba** (AB#100166): su contenido vive en el contrato (`$.DetalleEjecucion.Integracion.DatosOriginales`). NULL en filas nuevas; el histórico conserva sus valores |
| **DatosFinalesJson** | NVARCHAR(MAX) | **Ya no se graba** (AB#100166): su contenido vive en el contrato (`$.DatosExtraidos`). NULL en filas nuevas; el histórico conserva sus valores |
| **ContratoSalidaCompletoJson** | NVARCHAR(MAX) | Contrato de salida completo (v1.3+). Desde AB#100166 se persiste **sin** `$.DetalleEjecucion.Seguimiento.Actividades` (el timeline vive solo en su columna); los lectores que reconstruyen el contrato (detalle de Admin, flujo de duplicados) lo recomponen vía `ContratoTimelineRehidratador` |
| **ActivityTimelineJson** | NVARCHAR(MAX) | Timeline de actividades con duraciones. Fuente única del timeline desde AB#100166; la proyecta el listado del Monitor |
| **AssetResolverResultJson** | NVARCHAR(MAX) | Resultado de Asset Resolver |
| **DuracionTotalMs** | INT | Duración total end-to-end |
| **DuracionClasificacionMs** | INT | Clasificación |
| **DuracionExtraccionMs** | INT | Extracción |
| **DuracionValidacionMs** | INT | Validación |
| **DuracionIntegracionMs** | INT | Integración |
| **DuracionGDCMs** | INT | Envío a GDC |
| **DuracionPersistenciaMs** | INT | Persistencia en BD |
| **DuracionAssetResolverMs** | INT | Asset Resolver |
| **CosteIAEur** | DECIMAL(18,6) | Coste en euros de los servicios de IA de la ejecución (AB#100232). Solo servicios de IA: no incluye almacenamiento, cómputo ni red. NULL en ejecuciones anteriores a la funcionalidad; 0 cuando la ejecución no consumió IA. El desglose por llamada vive en el contrato, en `$.DetalleEjecucion.Costes` |
| **TokensIA** | INT | Tokens de IA consumidos: entrada + salida + contextualización (AB#100232). No suma cacheados ni razonamiento, que ya van dentro de entrada y salida |
| **CosteLayoutEur** | DECIMAL(18,6) | Coste de las llamadas a DI Layout (AB#100236). Las cuatro columnas de actividad suman `CosteIAEur`. NULL si la actividad no consumió |
| **CosteClasificacionEur** | DECIMAL(18,6) | Coste de la clasificación, incluidos los proveedores evaluados y descartados (AB#100236) |
| **CosteExtraccionEur** | DECIMAL(18,6) | Coste de la extracción, incluido el modelo generativo interno de Content Understanding (AB#100236) |
| **CostePromptEur** | DECIMAL(18,6) | Coste del prompt libre o resumen (AB#100236) |
| **CosteEstimado** | BIT NOT NULL DEFAULT 0 | True cuando el importe procede del relleno retroactivo `scripts/database/backfill-costes-estimados.ps1` y no de consumo medido. La sección de costes de Admin lo presenta aparte y lo excluye de los importes salvo que se pida (AB#100236) |
| **ClaveIntencion** | NVARCHAR(32) NULL | Hash de la intención de la petición (tipología esperada, instrucciones, modo) con la que se decide si una petición repetida puede reutilizar esta ejecución (`20261013092225_ClaveIntencionDedup`, AB#100930, [ADR-003](../decisiones/ADR-003-reutilizacion-duplicado-clave-intencion.md)). NULL en el histórico hasta `scripts/database/backfill-clave-intencion.ps1` (paso opcional del pipeline de migraciones) |
| **ClaveIntencionJson** | NVARCHAR(MAX) NULL | Componentes que formaron la clave, para auditar por qué dos peticiones coinciden o no |
| **MotivoReutilizacion** | NVARCHAR(40) NULL | Motivo de la decisión de reutilizar o de volver a procesar (AB#100930) |

**Navegación**:
- → `PluginEjecuciones` (1:N)
- → `ValidacionResultados` (1:N)

**Ejemplo de ActivityTimelineJson**:
```json
{
  "actividades": [
    {
      "nombre": "Clasificacion",
      "inicio": "2026-06-10T14:23:45.123Z",
      "fin": "2026-06-10T14:23:47.456Z",
      "duracionMs": 2333,
      "estado": "OK"
    },
    {
      "nombre": "Extraccion",
      "inicio": "2026-06-10T14:23:47.456Z",
      "fin": "2026-06-10T14:23:50.789Z",
      "duracionMs": 3333,
      "estado": "OK"
    },
    {
      "nombre": "Validacion",
      "inicio": "2026-06-10T14:23:50.789Z",
      "fin": "2026-06-10T14:23:51.123Z",
      "duracionMs": 334,
      "estado": "WARNING"
    }
  ]
}
```

---

### 3.5 **PluginEjecuciones** (Ejecución de Plugins)

**Propósito**: Registra la ejecución de cada plugin/enriquecimiento durante el procesamiento.

**PK**: `Id`  
**FK**: `EjecucionId` → DocumentoEjecuciones (Cascade Delete)  
**Índice**: `IX_PluginEjecuciones_EjecucionId_PluginKey` (Composite)

| Campo | Tipo | Descripción |
|-------|------|-------------|
| **Id** | INT | PK |
| **EjecucionId** | INT | FK a DocumentoEjecuciones |
| **PluginKey** | NVARCHAR(100) | Identificador del plugin |
| **Priority** | INT | Orden de ejecución |
| **Success** | BIT | Si ejecutó exitosamente |
| **Mensaje** | NVARCHAR(500) | Mensaje de resultado |
| **StatusCode** | INT | HTTP Status (ej: 200) |
| **DurationMs** | INT | Duración en ms |
| **Error** | NVARCHAR(MAX) | Stack trace si falla |
| **DatosEnriquecidosJson** | NVARCHAR(MAX) | Datos agregados por plugin |
| **FechaEjecucion** | DATETIME2 | Timestamp |

---

### 3.6 **ValidacionResultados** (Resultados de Validación)

**Propósito**: Detalla cada regla de validación aplicada y su resultado.

**PK**: `Id`  
**FK**: `EjecucionId` → DocumentoEjecuciones (Cascade Delete)  
**Índice**: `IX_ValidacionResultados_EjecucionId_Campo` (Composite)

| Campo | Tipo | Descripción |
|-------|------|-------------|
| **Id** | INT | PK |
| **EjecucionId** | INT | FK a DocumentoEjecuciones |
| **Campo** | NVARCHAR(200) | Nombre del campo validado |
| **Severidad** | NVARCHAR(50) | Error, Warning, Info |
| **Mensaje** | NVARCHAR(MAX) | Descripción de la regla |
| **ValorOriginal** | NVARCHAR(500) | Valor antes |
| **ValorEsperado** | NVARCHAR(500) | Valor correcto |
| **Pasado** | BIT | Si pasó la validación |
| **FechaValidacion** | DATETIME2 | Timestamp |

---

### 3.7 **Auditoria** (Audit Trail)

**Propósito**: Registro completo de todas las operaciones sobre un documento.

**PK**: `Id`  
**FK**: `DocumentoId` → Documentos (Cascade Delete)  
**Índice**: `IX_Auditoria_DocumentoId`

| Campo | Tipo | Descripción |
|-------|------|-------------|
| **Id** | INT | PK |
| **DocumentoId** | INT | FK a Documentos |
| **Accion** | NVARCHAR(100) | Ingesta, Clasificacion, Extraccion, Error |
| **Nivel** | NVARCHAR(50) | Info, Warning, Error |
| **Mensaje** | NVARCHAR(MAX) | Descripción |
| **DetallesJson** | NVARCHAR(MAX) | Contexto (JSON) |
| **Usuario** | NVARCHAR(200) | Quién ejecutó |
| **FechaHora** | DATETIME2 | Timestamp (UTC) |

---

### 3.8 **ModeloConfigs** (Configuración de Modelos)

**Propósito**: Registro central de todos los modelos de IA disponibles (clasificación, extracción, prompts).

**PK**: `Id`  
**Índice**: `IX_ModeloConfigs_Key` (UNIQUE)

| Campo | Tipo | Descripción |
|-------|------|-------------|
| **Id** | INT | PK |
| **Tipo** | INT | 0=Clasificacion, 1=Extraccion, 2=Prompt, 3=Layout, 4=Tarifas (fila única `tarifas.ia`, catálogo de precios por modelo físico), 5=Embeddings (fila única `clasificador.embeddings`: deployment, artefacto, modo y umbrales del clasificador por embeddings) |
| **Key** | NVARCHAR(200) | Identificador único (ej: openai-gpt4o-prod) |
| **Provider** | NVARCHAR(100) | openai, azure, local, custom |
| **Activo** | BIT | Si está habilitado |
| **ConfiguracionJson** | NVARCHAR(MAX) | Parámetros específicos (JSON) |
| **FechaCreacion** | DATETIME2 | Timestamp |
| **FechaActualizacion** | DATETIME2 | Última edición |
| **CreadoPor** | NVARCHAR(200) | Usuario |

---

### 3.9 **PluginTipologiaConfigs** (Configuración Plugins por Tipología)

**Propósito**: Mapeo dinámico de plugins a tipologías con configuración específica.

**PK**: `Id`  
**Índice**: `IX_PluginTipologiaConfigs_TipologiaCodigo` (UNIQUE)

| Campo | Tipo | Descripción |
|-------|------|-------------|
| **Id** | INT | PK |
| **TipologiaCodigo** | NVARCHAR(100) | Código de tipología |
| **ConfiguracionJson** | NVARCHAR(MAX) | Configuración de plugins (JSON) |
| **Estado** | INT | Draft (0), Published (1), Retired (2) |
| **FechaCreacion** | DATETIME2 | Timestamp |
| **FechaActualizacion** | DATETIME2 | Última edición |
| **PublicadaEn** | DATETIME2 | Cuándo fue publicada |
| **PublicadaPor** | NVARCHAR(200) | Quién la publicó |

---

### 3.10 **TipologiaConfigAudit** (Auditoría de Configuraciones)

**Propósito**: Registra cambios en configuraciones de tipologías.

**PK**: `Id`  
**Índices**:
- `IX_TipologiaConfigAudit_TipologiaId`
- `IX_TipologiaConfigAudit_FechaHora`

| Campo | Tipo | Descripción |
|-------|------|-------------|
| **Id** | INT | PK |
| **TipologiaId** | INT | ID de tipología modificada |
| **Accion** | NVARCHAR(100) | Created, Updated, Published, Retired |
| **Usuario** | NVARCHAR(200) | Quién hizo el cambio |
| **FechaHora** | DATETIME2 | Timestamp (UTC) |
| **DetallesJson** | NVARCHAR(MAX) | Cambios realizados (JSON diff) |

---

### 3.11 **CatalogoTdn1** (Catálogo TDN Nivel 1)

**Propósito**: Clasificación jerárquica nivel 1 (familias de documentos SAREB).

**PK**: `Id`  
**Índice**: `IX_CatalogoTdn1_Codigo` (UNIQUE)

| Campo | Tipo | Descripción |
|-------|------|-------------|
| **Id** | INT | PK |
| **Codigo** | NVARCHAR(10) | Código único (ej: ACTE, ACTR, CERT) |
| **Nombre** | NVARCHAR(200) | Nombre legible (ej: Actas de expropiación) |
| **Descripcion** | NVARCHAR(2000) | Descripción detallada |
| **TDN2_Prompt** | NVARCHAR(MAX) | Prompt personalizado para Phase 2 |

**Ejemplo**:
```
Id: 13
Codigo: CERT
Nombre: Certificados técnicos
Descripcion: "Documentos que acreditan y aseguran la veracidad de un hecho..."
TDN2_Prompt: NULL (usa prompt dinámico)
```

---

### 3.12 **CatalogoTdn2** (Catálogo TDN Nivel 2)

**Propósito**: Clasificación jerárquica nivel 2 (tipos específicos dentro de TDN1).

**PK**: `Id`  
**FK**: `Tdn1Id` → CatalogoTdn1 (Restrict Delete)  
**Índices**:
- `IX_CatalogoTdn2_Codigo` (UNIQUE)
- `IX_CatalogoTdn2_Tdn1Id`

| Campo | Tipo | Descripción |
|-------|------|-------------|
| **Id** | INT | PK |
| **Codigo** | NVARCHAR(15) | Código único (ej: CERT-03) |
| **Nombre** | NVARCHAR(200) | Nombre |
| **Descripcion** | NVARCHAR(2000) | Descripción |
| **CodigoTdn1** | NVARCHAR(10) | Código padre (ej: CERT) |
| **Tdn1Id** | INT | FK a CatalogoTdn1 |

**Ejemplo**:
```
Id: 121
Codigo: CERT-03
Nombre: "Certificado de habitabilidad"
CodigoTdn1: CERT
Tdn1Id: 13
```

---

### 3.13 **PromptTemplates** (Plantillas de prompt versionadas)

**Propósito**: Texto de los prompts de clasificación, resumen y clasificación restringida, versionado y editable desde el Admin sin redesplegar (`20260611075104_AddPromptTemplateEntity`; seeds `20260611180000_SeedInitialPrompts`, `20260615053434_AddSummaryPrompts` y `20260812065020_SeedRestrictedClassificationPrompts`). La fuente de verdad del texto en cada entorno es esta tabla, no el seed del repositorio.

**PK**: `Id` (BIGINT)  
**Índices**:
- `UQ_PromptTemplate_Key_Version` (UNIQUE: `PromptKey`, `Version`)
- `IX_PromptTemplate_Key_Active` (`PromptKey`, `IsActive`, filtrado `WHERE IsActive = 1`)

| Campo | Tipo | Descripción |
|-------|------|-------------|
| **Id** | BIGINT | PK, Identity |
| **PromptKey** | NVARCHAR(100) | Clave del prompt (ej: `summary.system`, `summary.user`) |
| **Version** | INT | Versión correlativa por clave |
| **Content** | NVARCHAR(MAX) | Texto del prompt (la entidad limita a 16.000 caracteres) |
| **IsActive** | BIT | Versión activa; una por clave |
| **Description** | NVARCHAR(500) | Descripción opcional |
| **CreatedAtUtc** / **CreatedBy** | DATETIME2 / NVARCHAR(100) | Alta |
| **UpdatedAtUtc** / **UpdatedBy** | DATETIME2 / NVARCHAR(100) | Última edición |
| **PublishedAtUtc** / **PublishedBy** | DATETIME2 / NVARCHAR(100) | Activación de la versión |

Sin claves foráneas. Gestión desde `Admin_*PromptTemplate*` y `Admin_ActivatePromptVersion` / `Admin_RollbackPromptVersion`.

### 3.14 **ReleaseAplicada** (Registro de pasos de release aplicados por entorno)

**Propósito**: Registra qué pasos del manifiesto `releases/<versión>/release.json` se han aplicado en el entorno (AB#101570, `20261126190743_ReleaseAplicada`). La escribe y la lee por SQL, con token de Entra, la pipeline Release; la aplicación (Functions y Admin) no la usa en ejecución. Existe como entidad EF para que la migración la cree en los tres entornos con el pipeline 807. Cada entorno tiene su propia tabla, en su BD.

**PK**: `Id` (INT, Identity)  
**Índices**:
- `IX_ReleaseAplicada_Version_Paso_Resultado` (`Version`, `Paso`, `Resultado`; no único)

| Campo | Tipo | Descripción |
|-------|------|-------------|
| **Id** | INT | PK, Identity |
| **Version** | NVARCHAR(32) | Versión de la release (ej: `v1.2.0`) |
| **Paso** | NVARCHAR(400) | Ruta del paso, o `__cierre__` para la fila de cierre de la release |
| **HashContenido** | NVARCHAR(64) | SHA-256 hexadecimal del contenido efectivo ejecutado: el SQL ya generado (con los `DECLARE` sustituidos) o el fichero `.ps1` más sus argumentos ya expandidos; vacío en la fila de cierre |
| **Resultado** | NVARCHAR(16) | `Aplicado` o `Revertido` |
| **BuildId** | NVARCHAR(32) | Identificador del run de la pipeline que lo registró |
| **FechaUtc** | DATETIME2 | Fecha y hora UTC del registro |

Sin claves foráneas.

---

## 4. Relaciones Principales

### 4.1 Diagrama de Relaciones Clave

```
Documentos (1) → (N) DocumentoEjecuciones
    ↓
    → (N) Auditoria
    → (1) ResultadosProcesamiento

DocumentoEjecuciones (1) → (N) PluginEjecuciones
    ↓
    → (N) ValidacionResultados

DocumentoEjecuciones (1) → (N) DocumentoEjecuciones (reutilizaciones, EjecucionOriginalId)

CatalogoTdn1 (1) → (N) CatalogoTdn2

Referencias lógicas sin FK: TipologiaConfigAudit.TipologiaId → Tipologias;
PluginTipologiaConfigs.TipologiaCodigo → Tipologias.Codigo; PromptTemplates y ReleaseAplicada sin relaciones
```

### 4.2 Cascadas de Eliminación

- `Documentos` → `ResultadosProcesamiento`: **CASCADE**
- `Documentos` → `Auditoria`: **CASCADE**
- `Documentos` → `DocumentoEjecuciones`: **CASCADE**
- `DocumentoEjecuciones` → `PluginEjecuciones`: **CASCADE**
- `DocumentoEjecuciones` → `ValidacionResultados`: **CASCADE**
- `CatalogoTdn1` → `CatalogoTdn2`: **RESTRICT** (no eliminar si hay hijos)
- `DocumentoEjecuciones` → `DocumentoEjecuciones` (`EjecucionOriginalId`): **NO ACTION** (autorreferencia; en PRO creada `WITH NOCHECK`)

---

## 5. Versionado & Evolución de Schema

### 5.1 Migrations Principales

| Versión | Fecha | Cambios |
|---------|-------|---------|
| **1.0** | 2026-01-30 | Inicial: Documentos, Tipologias, ResultadosProcesamiento, Auditoria |
| **1.1** | 2026-02-16 | Agregó DocumentoEjecuciones, PluginEjecuciones, ValidacionResultados |
| **1.2** | 2026-02-16 | Agregó campos de contrato de salida completo |
| **1.3** | 2026-02-27 | Agregó MD5 hash a Documentos |
| **1.4** | 2026-03-24 | Agregó seguimiento de orquestación (ActivityTimeline, duraciones por actividad) |
| **1.5** | 2026-03-27 | Agregó TipologiaConfigAudit, ModeloConfigs, PluginTipologiaConfigs |
| **1.6** | 2026-04-08 | Agregó NormalizacionMarkdownCompressed a Documentos |
| **1.7** | 2026-04-14 | Agregó AssetResolverResultJson, DuracionAssetResolverMs |
| **1.8** | 2026-05-05 | Agregó InstanceId, OperationId (Durable Functions, App Insights) |
| **1.9** | 2026-05-11 | Agregó ClassificationOnly flag |
| **1.10** | 2026-05-13 | Agregó TDN híbrido (Tdn1, Tdn2, Matricula, ClassifierVersion, etc) |
| **1.11** | 2026-05-14 | PromptGPT → nvarchar(max) (preparación para deprecación v2.0) |
| **1.12** | 2026-05-21 | Agregó CatalogoTdn1, CatalogoTdn2 |
| **1.13** | 2026-05-25 | Agregó NivelClasificacion |
| **1.14** | 2026-05-26 | Agregó FechaExpiracionBlob + políticas de retención |
| **1.15** | 2026-06-02 | Agregó TDN2_Prompt a CatalogoTdn1 |
| **1.15b** | 2026-06-05 | Retirada de las columnas legadas de Tipologias en tres migraciones: `v15_MarkPromptGPTObsolete` (solo datos del seed), `v20_DropPromptGPT` (elimina `PromptGPT`) y `v31_DropLegacyModelosUmbrales` (elimina `ModeloClasificacionDI`, `ModeloExtraccionDI`, `UmbralClasificacion` y `UmbralExtraccion`). La entidad conserva las propiedades como `[NotMapped][Obsolete]`. Sustituye al plan «v2.0» que figuraba en este historial |
| **1.15c** | 2026-06-11 | Agregó `PromptTemplates` con sus dos índices (`20260611075104_AddPromptTemplateEntity`) y el seed inicial de prompts (`20260611180000_SeedInitialPrompts`); `summary.system` y `summary.user` v1 el 2026-06-15 (`20260615053434_AddSummaryPrompts`) |
| **1.16** | 2026-08-05 | Agregó SubmittedBy a DocumentoEjecuciones (`20260805100351_AgregarSubmittedByEjecucion`). Aplicada en DEV y PRO |
| **1.16b** | 2026-08-12 | Seed de los prompts de clasificación restringida en `PromptTemplates` (`20260812065020_SeedRestrictedClassificationPrompts`); solo datos |
| **1.17** | 2026-09-02 | Release de rendimiento/almacenamiento: índice cubriente del Monitor (`20260902080254_IndiceCubrienteMonitorEjecuciones`, AB#100185); columna escalar `IdActivo` + SP por activo reescrito y retirada de `IdActivoNormalizado` (`20260902093812_IdActivoEscalarYSpPorIdActivo`, AB#100168); `Documentos.NormalizacionMarkdownGzip` con escritura dual (`20260902103313_MarkdownBinario`, AB#100169); `DatosFinalesJson`/`DatosOriginalesJson` dejan de grabarse y el contrato se persiste sin timeline (AB#100166/100167). Aplicadas en DEV (02/09) y en PRO (03/09, ventana manual única + backfills por lotes verificados: IdActivo tabla completa, markdown 64.466 filas con 0 discrepancias byte a byte) |
| **1.18** | 2026-09-07 | Agregó `CosteIAEur` y `TokensIA` a DocumentoEjecuciones (`20260907075128_AddCostesIAToEjecuciones`, AB#100232). Migración puramente aditiva, sin relleno retroactivo. Aplicada en DEV (07/09, script idempotente con token de Entra) y en PRO (20/09, script idempotente de EF acotado a las tres pendientes, ejecutado a mano con token de Entra) |
| **1.19** | 2026-09-07 | Agregó el desglose de coste por actividad (`CosteLayoutEur`, `CosteClasificacionEur`, `CosteExtraccionEur`, `CostePromptEur`) y `CosteEstimado` a DocumentoEjecuciones (`20260907103326_AddCostesPorActividadYEstimado`, AB#100236). Migración aditiva; el relleno retroactivo es un script aparte, por marca de agua, que se lanza a mano. Aplicada en DEV (07/09) junto con el catálogo de tarifas (`ModeloConfigs__bak_20260907_110931`) y en PRO (20/09, con el catálogo: `ModeloConfigs__bak_20260919_233435`) |
| **1.20** | 2026-09-08 | Cobertura del markdown persistido (`20260908135330_MarkdownCobertura`, AB#100246): `Documentos.MarkdownPaginas` (int, nulable) y `Documentos.MarkdownCompleto` (bit, default 0). Migración aditiva; el histórico nace con NULL/0 y lo corrige `scripts/database/backfill-markdown-cobertura.ps1` (caso seguro, por lotes). Aplicada en DEV (08/09) y en PRO (20/09) |
| **1.21** | 2026-09-11 | Traza de las reutilizaciones por duplicado (`20260911093509_ReutilizacionPorDuplicado`, AB#100258): `ReutilizadaPorDuplicado` y `EjecucionOriginalId` en DocumentoEjecuciones, FK autorreferenciada, índices `EjecucionOriginalId` e `InstanceId_Reutilizadas` (filtrado) y el índice cubriente del Monitor con 19 INCLUDE. Migración aditiva. Aplicada en DEV (11/09) con el script idempotente de EF; en PRO va por `scripts/database/indice-monitor-reutilizacion-pro.sql` (recrea el índice cubriente con `ONLINE = ON` y registra la migración) más `sp-obtener-ejecuciones-por-idactivo-reutilizaciones.sql` (SP, fuera de EF). Aplicada en PRO el 20/09 por esa vía (índice cubriente reconstruido en 30 s; 3,6 min el script completo) |
| **1.22** | 2026-09-20 | Índice cubriente del Monitor con las columnas de coste (`20260920063449_IndiceMonitorCostes`, AB#100662): recrea `IX_DocumentoEjecuciones_FechaEjecucion_Monitor` con 26 INCLUDE (19 previas + `CosteIAEur`, `CosteEstimado`, `CosteLayoutEur`, `CosteClasificacionEur`, `CosteExtraccionEur`, `CostePromptEur`, `TokensIA`). Solo índice, sin cambios de columnas ni datos. Motivo: los agregados de /costes hacían key lookup por fila y el de 90 días en PRO (67.928 filas, 19,5 s en frío) agotaba el timeout de 30 s de `Admin_GetCostes`. Aplicada el 20/09 en DEV (5,3 s; agregados de 90 días de 1,1 s a 40 ms), PRE (0,7 s) y PRO (34,1 s de rebuild ONLINE; los 5 agregados de 90 días de 7,3 s a 2,0 s en caliente, ninguno por encima de 0,7 s) con `scripts/database/indice-monitor-costes-pro.sql` (`ONLINE = ON`, registra la migración) |
| **1.23** | 2026-10-05 | Índice `IX_Documentos_MD5` con INCLUDE `SHA256` (`20261005140618_IndiceDocumentosMD5`, AB#100863): la deduplicación por MD5 recorría la tabla completa y agotaba el S0 de PRO. Solo índice. En PRO con `scripts/database/indice-documentos-md5-pro.sql` (`ONLINE = ON`, registra la migración) |
| **1.24** | 2026-10-13 | Clave de intención para la reutilización por duplicado (`20261013092225_ClaveIntencionDedup`, AB#100930, [ADR-003](../decisiones/ADR-003-reutilizacion-duplicado-clave-intencion.md)): `ClaveIntencion`, `ClaveIntencionJson` y `MotivoReutilizacion` en DocumentoEjecuciones e índice `IX_DocumentoEjecuciones_Documento_Clave`. Migración aditiva; el histórico se rellena con `scripts/database/backfill-clave-intencion.ps1` (paso opcional del pipeline `azure-pipelines-migrations.yml`). En PRO con `scripts/database/indice-documento-clave-pro.sql`; criterio de aceptación medido en PRO el 2026-11-18 (56 reutilizaciones, 0 anomalías). Aplicación en PRE no comprobada en la revisión del 2026-11-22 |
| **1.25** | 2026-11-26 | [ACTUAL] Tabla `ReleaseAplicada` con el índice `IX_ReleaseAplicada_Version_Paso_Resultado` (`20261126190743_ReleaseAplicada`, AB#101570): registro de los pasos de release aplicados por entorno, que lee y escribe la pipeline Release. Migración aditiva, sin tocar tablas existentes. Pendiente de aplicar en los tres entornos: DEV con el ensayo del pipeline 807 desde la rama de trabajo; PRE y PRO con la release v1.2.0 |
| ~~v2.0~~ | — | El plan de eliminar PromptGPT, ModeloClasificacionDI y UmbralClasificacion en una «v2.0» se ejecutó el 2026-06-05 (fila 1.15b) |

### 5.2 Cambios recientes (de más nuevo a más antiguo)

-6. **Registro de releases aplicadas** (2026-11-26, AB#101570)
   - Tabla `ReleaseAplicada` (`20261126190743_ReleaseAplicada`) para que la pipeline Release sepa qué pasos del manifiesto ya se aplicaron en cada entorno y no los repita
   - Solo la usa la pipeline por SQL; la aplicación no la lee. Sin claves foráneas
   - Migración aditiva, aplicada en DEV el 2026-11-27 (pipeline 807, run 80287; tabla vacía); pendiente en PRE y PRO

-5. **Clave de intención en la deduplicación** (2026-10-13, AB#100930, ADR-003)
   - Una petición repetida solo reutiliza una ejecución anterior si coincide su `ClaveIntencion` (tipología esperada, instrucciones y modo), no solo el SHA256
   - `ClaveIntencionJson` y `MotivoReutilizacion` dejan auditable la decisión; el índice `IX_DocumentoEjecuciones_Documento_Clave` sirve la búsqueda
   - El histórico se rellena por lotes con `backfill-clave-intencion.ps1`

-4. **Índice por MD5 en Documentos** (2026-10-05, AB#100863)
   - `IX_Documentos_MD5` evita el recorrido completo de la tabla en la deduplicación por MD5, que saturaba el S0 de PRO

-3. **Traza de las reutilizaciones por duplicado** (2026-09-11, AB#100258)
   - Cada petición servida por deduplicación deja su propia fila en `DocumentoEjecuciones` (`ReutilizadaPorDuplicado = 1`, `EjecucionOriginalId`), sin `ContratoSalidaCompletoJson` ni coste, con el `InstanceId`/`OperationId`/`SubmittedBy` de la llamada actual
   - Lectores directos de la tabla deben filtrar `ReutilizadaPorDuplicado = 0` si esperan contrato: `ObtenerUltimaEjecucionDuplicadoActivity` (solo candidatas con contrato), el Monitor (`EjecucionFiltro.Reutilizadas`, excluir por defecto), `postdeploy-db.ps1` y `backfill-markdown-cobertura.ps1` ya lo hacen
   - `sp_ObtenerDocumentoEjecucionesPorIdActivo` gana `@IncluirReutilizadas BIT = 0`: por defecto devuelve las mismas filas de siempre; con 1 entran las reutilizaciones y las dos columnas nuevas van al final del resultset
   - Índice cubriente del Monitor recreado con las dos columnas en INCLUDE; en PRO con `ONLINE = ON` por script, no por EF

-2. **Sección de costes en Admin y desglose por actividad** (2026-09-07, AB#100235)
   - Cuatro columnas de coste por actividad y `CosteEstimado` en `DocumentoEjecuciones`, para agregar desde Admin sin abrir el contrato JSON
   - Página `/costes`, sin entrada de menú, con los filtros del Monitor: totales, desglose por actividad, tipología y modelo, serie diaria y listado con coste
   - Relleno retroactivo estimado con `backfill-costes-estimados.ps1`, marcado y separado de lo medido. La factura del grupo de recursos mezcla desarrollo y preproducción, así que no es comparable con la suma de producción

-1. **Coste de IA por ejecución** (2026-09-07, AB#100224)
   - `CosteIAEur` y `TokensIA` en `DocumentoEjecuciones`, ambas nullable y aditivas
   - El desglose por llamada a servicio de IA viaja dentro del contrato ya persistido, en `$.DetalleEjecucion.Costes`; no necesita columna propia
   - El bloque se calcula y persiste siempre; solo se devuelve al llamador si la entrada trae `instrucciones.incluirCostes`
   - Las tarifas viven en `ModeloConfigs` con `Tipo=4` (Tarifas), clave `tarifas.ia`, y se resuelven por modelo físico y fecha de vigencia
   - Solo servicios de IA: no contabiliza almacenamiento, cómputo ni red

0. **SubmittedBy en DocumentoEjecuciones** (2026-08-05)
   - Asocia el solicitante (`trazabilidad.submittedBy`) a cada ejecución, no solo al documento
   - Sin cambios en los contratos de entrada/salida: el orquestador lo pasa a `PersistirActivity` vía el envoltorio interno `PersistirInput`
   - Las consultas del Monitor aplican `COALESCE` con el `SubmittedBy` del documento para el histórico

1. **TDN2_Prompt en CatalogoTdn1** (2026-06-02)
   - Permite prompts personalizados por familia TDN1 para Phase 2
   - Fallback: genera dinámicamente si NULL

2. **Retirada de PromptGPT y de los modelos y umbrales legados de Tipologias** (2026-06-05)
   - Su contenido vive en `ConfiguracionJson` (`promptConfig`, `classification`, `extraction`)
   - Las columnas se eliminaron ese mismo día (migraciones `v20_DropPromptGPT` y `v31_DropLegacyModelosUmbrales`); no hubo periodo de seis meses ni «v2.0»

3. **ActivityTimeline en DocumentoEjecuciones** (2026-03-24)
   - Tracking granular de duraciones por actividad (Clasificacion, Extraccion, Validacion, etc)
   - Facilita KQL queries en App Insights

4. **OperationId (W3C TraceId)** (2026-05-05)
   - Correlaciona trazas en App Insights
   - `operation_Id` en KQL

### 5.3 Soft Delete vs Hard Delete

**Política actual**: No se usa soft delete en schema. Las eliminaciones son:
- **Cascada**: Para entidades dependientes (DocumentoEjecuciones, PluginEjecuciones)
- **RESTRICT**: Para catálogos (CatalogoTdn2 no puede eliminarse si tiene referencias)
- **Audit via**: `TipologiaConfigAudit` registra cambios de estado (Draft → Published → Retired)

---

## 6. Queries Comunes

### 6.1 Listar últimos 10 documentos procesados

```sql
SELECT TOP 10
    d.Id,
    d.Guid,
    d.NombreArchivo,
    d.Tipologia,
    d.Tdn1,
    d.Tdn2,
    d.Estado,
    d.ConfianzaGlobal,
    d.FechaCreacion
FROM Documentos d
ORDER BY d.FechaCreacion DESC;
```

### 6.2 Buscar documentos por estado y rango de fecha

```sql
SELECT
    d.Id,
    d.NombreArchivo,
    d.Estado,
    d.Paginas,
    DATEDIFF(MINUTE, d.FechaCreacion, GETUTCDATE()) AS MinutosDesdeCreacion
FROM Documentos d
WHERE d.Estado IN ('OK', 'BajaConfianza')
  AND d.FechaCreacion BETWEEN DATEADD(DAY, -7, GETUTCDATE()) AND GETUTCDATE()
ORDER BY d.FechaCreacion DESC;
```

### 6.3 Análisis de confianza por tipología

```sql
SELECT
    d.Tipologia,
    COUNT(*) AS TotalDocumentos,
    AVG(d.ConfianzaGlobal) AS ConfianzaPromedio,
    MIN(d.ConfianzaGlobal) AS ConfianzaMinima,
    MAX(d.ConfianzaGlobal) AS ConfianzaMaxima,
    SUM(CASE WHEN d.ConfianzaGlobal < 0.75 THEN 1 ELSE 0 END) AS BajaConfianza
FROM Documentos d
WHERE d.Tipologia IS NOT NULL
GROUP BY d.Tipologia
ORDER BY TotalDocumentos DESC;
```

### 6.4 Tiempo promedio de procesamiento por actividad

```sql
SELECT
    JSON_VALUE(x.value, '$.nombre') AS Actividad,
    COUNT(*) AS Ejecuciones,
    AVG(CAST(JSON_VALUE(x.value, '$.duracionMs') AS INT)) AS DuracionPromedioMs,
    MIN(CAST(JSON_VALUE(x.value, '$.duracionMs') AS INT)) AS DuracionMinimaMs,
    MAX(CAST(JSON_VALUE(x.value, '$.duracionMs') AS INT)) AS DuracionMaximaMs
FROM DocumentoEjecuciones de
CROSS APPLY OPENJSON(de.ActivityTimelineJson, '$.actividades') x
WHERE de.FechaEjecucion >= DATEADD(DAY, -7, GETUTCDATE())
GROUP BY JSON_VALUE(x.value, '$.nombre')
ORDER BY AVG(CAST(JSON_VALUE(x.value, '$.duracionMs') AS INT)) DESC;
```

### 6.5 Errores y warnings de validación

```sql
SELECT
    d.Id,
    d.NombreArchivo,
    vr.Campo,
    vr.Severidad,
    vr.Mensaje,
    vr.ValorOriginal,
    vr.ValorEsperado,
    vr.FechaValidacion
FROM ValidacionResultados vr
JOIN DocumentoEjecuciones de ON de.Id = vr.EjecucionId
JOIN Documentos d ON d.Id = de.DocumentoId
WHERE vr.Severidad IN ('Error', 'Warning')
  AND vr.FechaValidacion >= DATEADD(DAY, -1, GETUTCDATE())
ORDER BY vr.FechaValidacion DESC;
```

### 6.6 Tipologías publicadas vs archivadas

```sql
SELECT
    t.Codigo,
    t.Nombre,
    t.Estado,
    CASE WHEN t.Estado = 1 THEN 'Publicada' WHEN t.Estado = 2 THEN 'Retirada' ELSE 'Borrador' END AS EstadoLegible,
    t.Version,
    t.VersionPublicada,
    t.PublicadaEn,
    t.PublicadaPor,
    (SELECT COUNT(*) FROM Documentos WHERE Tipologia = t.Codigo) AS TotalDocumentos
FROM Tipologias t
ORDER BY t.Estado DESC, t.FechaCreacion DESC;
```

### 6.7 KQL Equivalente: Análisis de orquestación en App Insights

```kusto
union requests, traces
| where operation_Id == "550e8400-e29b-41d4-a716-446655440000"
| extend DocumentoId = tostring(toint(extract(@'documentoId:(\d+)', 1, tostring(customDimensions))))
| summarize
    TotalDuration = max(duration),
    Stages = count_distinct(operation_ParentId),
    HasErrors = any(severityLevel > 1)
    by operation_Id, DocumentoId
| order by TotalDuration desc
```

### 6.8 Documentos próximos a expirar (retención)

```sql
SELECT
    d.Id,
    d.NombreArchivo,
    d.RutaBlobStorage,
    d.FechaExpiracionBlob,
    DATEDIFF(DAY, GETUTCDATE(), d.FechaExpiracionBlob) AS DiasRestantes
FROM Documentos d
WHERE d.RutaBlobStorage IS NOT NULL
  AND d.FechaExpiracionBlob IS NOT NULL
  AND d.FechaExpiracionBlob BETWEEN GETUTCDATE() AND DATEADD(DAY, 7, GETUTCDATE())
ORDER BY d.FechaExpiracionBlob ASC;
```

---

## 7. Notas de Arquitectura

### 7.1 Decisiones de Diseño

1. **JSON para Configuración Dinámica**
   - `Tipologias.ConfiguracionJson` permite evolución sin migrations
   - Versionado semántico integrado en JSON
   - Índices de búsqueda con JSON_VALUE/JSON_QUERY

2. **Índices Compuestos para Auditoría**
   - `(EjecucionId, Campo)` → Búsquedas rápidas por ejecución/campo
   - `(EjecucionId, PluginKey)` → Trazas de plugin por ejecución

3. **Cascada de Eliminación Limitada**
   - Protege integridad referencial
   - Auditoría completa via `TipologiaConfigAudit`

4. **OperationId (W3C TraceId)**
   - Correlaciona trazas de App Insights con datos BD
   - Essential para debugging end-to-end

5. **Soft State vs Hard Delete**
   - Tipologías: Estados (Draft → Published → Retired), no eliminación
   - Documentos: Retención con `FechaExpiracionBlob`

### 7.2 Consideraciones de Performance

- **DocumentoEjecuciones**: 10-50 registros por Documento (histórico)
- **PluginEjecuciones**: 5-20 registros por DocumentoEjecucion (plugins ejecutados)
- **ValidacionResultados**: 10-100 registros por DocumentoEjecucion (reglas aplicadas)
- **Particionamiento**: Considerar temporal por FechaCreacion para tablas >1M registros

### 7.3 Políticas de Retención

- **Documentos/Blobs**: `FechaExpiracionBlob` fija la fecha de borrado del blob, que ejecuta `BlobCleanupTimerTrigger` por lotes (`BlobRetention__BatchSize`); los días de retención se configuran por app setting y el histórico se ajustó a 2 días con `scripts/migrations/backfill-documentos-fecha-expiracion-blob-2-dias.sql` (AB#100868). El lote se acota en código a 1000 documentos, con hasta 10 lotes por ciclo, y los candidatos se proyectan sin cargar la entidad ni sus columnas de markdown (AB#100951)
- **Auditoria**: 1 año (legal requirement)
- **DocumentoEjecuciones**: 3 meses (debugging)
- **ModeloConfigs**: Perpetua (referencia histórica)

---

## 8. Vistas Recomendadas (Future)

Para simplificar queries complejas:

```sql
-- Vista: Último estado de cada documento
CREATE VIEW vw_DocumentoEstadoActual AS
SELECT
    d.*,
    rp.ConfianzaClasificacion,
    rp.TiempoTotalMs,
    de.InstanceId,
    de.ActivityTimelineJson
FROM Documentos d
LEFT JOIN ResultadosProcesamiento rp ON rp.DocumentoId = d.Id
LEFT JOIN (
    SELECT DocumentoId, InstanceId, ActivityTimelineJson,
           ROW_NUMBER() OVER (PARTITION BY DocumentoId ORDER BY FechaEjecucion DESC) AS rn
    FROM DocumentoEjecuciones
) de ON de.DocumentoId = d.Id AND de.rn = 1;

-- Vista: Errores de validación recientes
CREATE VIEW vw_ErroresValidacion AS
SELECT
    d.Id,
    d.NombreArchivo,
    vr.Campo,
    vr.Severidad,
    vr.Mensaje,
    de.FechaEjecucion
FROM ValidacionResultados vr
JOIN DocumentoEjecuciones de ON de.Id = vr.EjecucionId
JOIN Documentos d ON d.Id = de.DocumentoId
WHERE vr.Severidad = 'Error';
```

---

## Anexo: Mapeo EF Core → SQL Server

| EF Property | SQL Type | Constraints |
|-------------|----------|-------------|
| `int` (PK) | INT | Identity(1,1), NOT NULL |
| `string` + `[MaxLength(N)]` | NVARCHAR(N) | NOT NULL (si no nullable) |
| `string` + `[Column(TypeName = "nvarchar(max)")]` | NVARCHAR(MAX) | NULL by default |
| `double` | FLOAT | NULL by default |
| `bool` | BIT | NOT NULL; solo algunas columnas añadidas después (`CosteEstimado`, `MarkdownCompleto`, `ReutilizadaPorDuplicado`) llevan `DEFAULT 0` en la migración |
| `long` | BIGINT | NOT NULL |
| `DateTime` + `.UtcNow` | DATETIME2(7) | NOT NULL; el valor por defecto lo pone el cliente (C#), ninguna migración usa `GETUTCDATE()` |
| `DateTime?` | DATETIME2(7) | NULL |
| `Enum` (int backing) | INT | NOT NULL |

---

**Documento**: Data Models & ER Diagram — DocumentIA  
**Última actualización**: 2026-11-26 (AB#101570; anterior 2026-11-22, revisión AB#101447)  
**Versión BD**: 1.25 (`20261126190743_ReleaseAplicada`), pendiente de aplicar en DEV, PRE y PRO (DEV con el ensayo del pipeline 807 desde la rama; PRE y PRO con la release v1.2.0). Última versión aplicada en los tres entornos: 1.24 (`20261013092225_ClaveIntencionDedup`; PRE comprobado el 2026-11-23)  
**Status**: Production
