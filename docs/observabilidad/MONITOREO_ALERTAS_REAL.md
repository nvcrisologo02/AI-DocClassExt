# Monitoreo y Alertas — Configuración REAL

> Última revisión: 2026-12-11 (AB#101246, niveles y muestreo del worker aislado y cómo consultar sus trazas). Revisión previa: 2026-11-22 (AB#101447, contraste con el código de `DocumentIA.Functions`, los pipelines `azure-pipelines*.yml`, `create-monitor-alerts.ps1`, `create-db-capacity-alert.ps1` e INFRAESTRUCTURA_REAL_DESPLEGADA.md). Las alertas de memoria de PRO (AB#100815, develop dff86b1) están recogidas. El script gestiona 9 scheduled query rules (no 5). Se añade la telemetría de `AOAI.*`, `CU.RetryFailover`, `Classification.HybridTDN` y `Classification.Embeddings`. Modelo generativo por entorno: DEV `gpt-5.6-luna` (ADR-004, desde el 2026-11-20); PRE y PRO siguen en el deployment `gpt-4o-mini` (= gpt-4.1-mini) hasta la siguiente release. Estado vivo comprobado en Azure el 2026-11-23: las 9 scheduled query rules y las 3 alertas de métrica (`srbalertmemprodocai`, `srbalertcpuprodocai`, `srbalertstoprodocai`) están habilitadas, el action group `srbagoperprodocai` está habilitado con un receptor de correo, y PRO tiene dos workbooks («DocumentIA Libro - 29/5/2026» y «DocumentIA - CU Performance») y el dashboard «srbappiprodocai Dashboard».

**Estado:** ✅ Verificado en código (2026-06-10; contraste con el repo 2026-11-22); alertas de Azure Monitor y action group verificados en Azure (2026-08-04, AB#99083)  
**Fuente:** `src/backend/DocumentIA.Functions/` + `azure-pipelines*.yml` + `scripts/observability/create-monitor-alerts.ps1`  
**Producción:** SRBRGDOCSAIPROD

---

## 📋 Resumen Ejecutivo

### Application Insights
- **Component:** `srbappiprodocai`
- **Connection String:** `InstrumentationKey=c57c6166…` (recortada a propósito; el valor completo está en el Overview del recurso `srbappiprodocai`. Según Microsoft Learn la ikey no es un token de seguridad, pero permite enviar telemetría al recurso, por eso no se publica entera. Decisión AB#101451, 2026-11-25)
- **Estado:** ✅ Habilitado en producción
- **Sampling:** ✅ Habilitado en el host (20 events/sec, excludes "Request" type) y en el worker (adaptativo, 5 items/seg; trazas y excepciones excluidas). Ver «Worker aislado (Program.cs)»
- **Live Metrics:** ✅ Habilitado

### Eventos Telemetría Registrados
| Evento | Propiedad Clave | Métrica | Origen |
|--------|---|---|---|
| `DocumentProcessed` | Tipologia, EstadoFinal, UseFallbackLLM, NombreDocumento, EjecucionGuid | ver «Duraciones por Actividad» (`DocumentIA.Duracion.*`) | `PersistirActivity.cs` |
| `CU.CircuitOpen` | tipologia, modelKey, reason, failureThreshold, openUntilUtc | - | `AzureContentUnderstandingProvider.cs` |
| `CU.RetryFailover` | provider, operation, tipologia | - | `AzureContentUnderstandingProvider.cs` |
| `AOAI.RateLimitRetry` | circuitKey, attempt, delayMs, statusCode | - | `AzureOpenAIResilienceExecutor.cs` |
| `AOAI.CircuitOpen`, `AOAI.CircuitClosed`, `AOAI.CircuitRejected` | circuitKey | - | `AzureOpenAIResilienceExecutor.cs` |
| `Classification.HybridTDN` | tipologia, resultado | - | `HybridTdnClasificarProvider.cs` |
| `Classification.Embeddings` (solo DEV, en sombra) | tipologia, resultado | `Classification.Embeddings.LatenciaMs` | `EmbeddingsClasificarProvider.cs` |
| `CU.CircuitClosed` | tipologia, modelKey, reason | - | `AzureContentUnderstandingProvider.cs` |
| `CU.CircuitFailover` | tipologia, primaryModelKey, fallbackModelKey | - | `AzureContentUnderstandingProvider.cs` |
| `CU.CircuitRejected` | tipologia, modelKey | - | `AzureContentUnderstandingProvider.cs` |
| `CU.TransientError` | attempt, statusCode, tipologia | - | `AzureContentUnderstandingProvider.cs` |
| `CU.HardTimeout` | tipologia, modelKey, attempt, hardTimeoutSeconds | - | `AzureContentUnderstandingProvider.cs` |
| `Prompt.Trace` | provider, operation, tipologia, modelKey, deployment, systemPromptSha256, userPromptSha256 | systemPromptLength, userPromptLength | `PromptTraceTelemetryService.cs` |
| `BlobCleanupCycle` | source | lotes, blobs_procesados, blobs_eliminados, blobs_no_encontrados, blobs_error, bytes_liberados (`lotes` cuenta tambien la ultima consulta, aunque venga vacia; hasta 10 lotes de 1000 por ciclo, AB#100951) | `BlobCleanupTimerTrigger.cs` |

---

## 📊 Métricas Reales Registradas

### 1. CU (Content Understanding) — Subfases
```
CU.PrepareMs       → tiempo preparación request (ms)
CU.LimiterWaitMs   → tiempo espera en queue local (ms)
CU.AnalysisMs      → tiempo análisis en Azure CU (ms)
CU.ParseMs         → tiempo parsing resultado (ms)
CU.Attempts        → número intentos (con retries)
```

**Propiedades asociadas:** `Tipologia`, `ModelKey`

**Umbrales interpretados del código:**
- Si `CU.LimiterWaitMs` > 10 segundos → backpressure local (cola saturada)
- Si `CU.AnalysisMs` > 60 segundos → Azure CU lento o saturado
- Si `CU.Attempts` ≥ 4 → múltiples retries (revisar timeout o disponibilidad CU)

---

### 2. Duraciones por Actividad de Orquestación
```
DocumentIA.Duracion.Total          → ms totales documento
DocumentIA.Duracion.Clasificacion  → ms clasificación
DocumentIA.Duracion.Extraccion     → ms extracción
DocumentIA.Duracion.Validacion     → ms validación
DocumentIA.Duracion.GDC            → ms integración GDC
DocumentIA.Duracion.Integracion    → ms post-procesamiento
DocumentIA.Duracion.Persistencia   → ms guardado BD
```

**Propiedades asociadas:** `Tipologia`

**Contexto:** Registradas al finalizar cada documento en `PersistirActivity.cs`

---

### 3. Limpieza de Blobs
```
BlobCleanupCycle (evento)
├─ blobs_procesados    → cantidad revisadas
├─ blobs_eliminados     → cantidad eliminadas
├─ blobs_no_encontrados → fallos de acceso
├─ blobs_error          → excepciones durante eliminación
└─ bytes_liberados      → espacio liberado
```

**Programación:** Timer trigger CRON = `"0 0 3 * * *"` (3 AM UTC diario)

---

### 4. Prompts (Tracing Opcional)
```
Prompt.Trace (evento)
├─ provider              → "gpt" | "di" | ...
├─ operation             → "extraction" | "classification" | ...
├─ tipologia             → tipología documento
├─ modelKey              → modelo específico
├─ deployment            → deployment OpenAI (p. ej. "gpt-4o-mini" en PRE y PRO; DEV usa gpt-5.6-luna desde el 2026-11-20, ADR-004)
├─ systemPromptSha256    → hash sistema (privacidad)
├─ userPromptSha256      → hash usuario (privacidad)
├─ systemPromptSnippet   → (si IncludePromptText=true) primeros 20KB
└─ userPromptSnippet     → (si IncludePromptText=true) primeros 20KB
```

**Status en producción:**
- `PromptTracing__Enabled` = `true` ✅
- `PromptTracing__IncludePromptText` = `true` ✅ (no privacidad restringida)
- `PromptTracing__MaxPromptTextChars` = `20000` caracteres

---

## ⚙️ Configuración de Logging

### host.json (Durable Functions)
```json
{
  "logging": {
    "applicationInsights": {
      "samplingSettings": {
        "isEnabled": true,
        "maxTelemetryItemsPerSecond": 20,
        "excludedTypes": "Request"
      },
      "enableLiveMetricsFilters": true
    },
    "logLevel": {
      "default": "Warning",
      "Host.Results": "Information",
      "Function": "Information",
      "Host.Aggregator": "Warning",
      "Microsoft.Azure.Functions.Worker": "Warning",
      "Microsoft.DurableTask": "Warning"
    }
  }
}
```

**Efectos:**
- ✅ Logging de resultados = `Information` (errores + completados)
- ✅ Logging de función = `Information` (todo)
- ⚠️ Microsoft logs = `Warning` (solo errores serios)
- 🟡 Durable Tasks = `Warning` (no verbose)
- 🟡 Sampling = 20 events/sec (algunos eventos pueden omitirse en picos)

`host.json` solo gobierna lo que emite el host de Functions (`Function.*`, `Host.*`, `DurableTask.*`). La entrada `"DocumentIA": "Information"` que lleva el fichero real no tiene efecto sobre el código propio: en el modelo aislado los logs de `ILogger<T>` salen del worker directamente a Application Insights.

### Worker aislado (Program.cs)

El registro está en `DocumentIA.Functions/Services/WorkerApplicationInsightsExtensions.cs` (AB#101246) y lo cubre `WorkerApplicationInsightsExtensionsTests`.

| Aspecto | Comportamiento |
|---|---|
| Nivel de las categorías `DocumentIA.*` | `Information` o superior llega a Application Insights |
| Nivel del resto de categorías del worker (`Microsoft.*`, `Azure.*`, …) | `Warning` o superior (regla por defecto del SDK, se conserva) |
| Muestreo adaptativo del worker | 5 items/seg por instancia; `Trace` y `Exception` excluidos (no se muestrean); `Event` con su propio cupo de 5 items/seg; dependencias y el resto, muestreados |
| Consola / Log Stream | `Information` o superior de todas las categorías (sin cambios) |

Hasta el despliegue de AB#101246 el worker solo enviaba `Warning` o superior y muestreaba también trazas y excepciones. Estado por entorno: comprobado en DEV y PRE el 2026-12-11 que con la versión anterior llegan `Warning` y `Error` y ninguna `Information`; PRO no comprobado (requiere PIM).

**Cómo consultar las trazas del código propio**

- La categoría del worker va en `customDimensions.CategoryName`. `customDimensions.Category` solo lo rellena el host.
- Un `LogWarning(ex, …)` o `LogError(ex, …)` va a la tabla `exceptions` (mensaje en `customDimensions.FormattedMessage`), no a `traces`.
- `sdkVersion startswith "azurefunctions-netiso"` distingue lo que envía el worker de lo que envía el host (`azurefunctions: 4.x`).

```kusto
union traces, exceptions
| where timestamp > ago(1h)
| extend categoria = tostring(customDimensions.CategoryName)
| where categoria startswith "DocumentIA"
| extend mensaje = iff(itemType == "exception", tostring(customDimensions.FormattedMessage), message)
| project timestamp, itemType, severityLevel, categoria, mensaje, operation_Id
| order by timestamp desc
```

Volumen de trazas del worker por nivel, para vigilar la ingestión tras el cambio:

```kusto
traces
| where timestamp > ago(7d) and sdkVersion startswith "azurefunctions-netiso"
| summarize filas = count(), bytes = sum(_BilledSize) by bin(timestamp, 1d), severityLevel
| order by timestamp asc
```

---

## 🔴 Alertas Implementadas EN CÓDIGO

### Circuit Breaker — Azure Content Understanding

```csharp
// Configuración en producción (pipeline):
Extraction__AzureContentUnderstanding__EnableCircuitBreaker = true
Extraction__AzureContentUnderstanding__CircuitBreakerFailureThreshold = 5
Extraction__AzureContentUnderstanding__CircuitBreakerOpenSeconds = 45
```

**Comportamiento:**
1. Si 5 requests consecutivos a CU fallan → circuit abierto
2. Durante 45 segundos, rechaza nuevos requests (rápida respuesta sin timeout)
3. Emite evento `CU.CircuitOpen` con razón y timestamp apertura
4. Al timeout expirar, reintenta automáticamente (evento `CU.CircuitClosed`)

**Causa raíz posible:**
- Azure CU endpoint down o rate-limited
- Network connectivity issues
- Timeout de 90 segundos excedido

---

### Retry Policy — Azure Content Understanding

```csharp
// Configuración en producción:
Extraction__AzureContentUnderstanding__MaxRetries = 3
Extraction__AzureContentUnderstanding__InitialRetryDelayMs = 500
```

**Patrón:** Exponential backoff (500ms → 1000ms → 2000ms)

**Evento registrado:** `CU.TransientError` con:
- `attempt` = número de intento (1, 2, 3)
- `statusCode` = HTTP status si aplica
- `tipologia` = tipo documento

---

### Hard Timeout — Azure Content Understanding

```csharp
// Configuración en producción:
Extraction__AzureContentUnderstanding__HardTimeoutSeconds = 90
```

**Comportamiento:**
- Si CU tarda > 90 segundos → cancela request y falla actividad
- Emite evento `CU.HardTimeout` con:
  - `tipologia`, `modelKey`, `attempt`, `hardTimeoutSeconds`

**Típicamente causa:** CU saturado, API lento o red inestable

---

### Circuit Breaker — GDC (Document Management System)

```csharp
// Configuración en código (GdcSettings.cs):
CircuitBreakerFailures = 5
CircuitBreakerDurationMs = 30000 (30 seg)
ExponentialBackoff = true
```

**Evento:** Implícito en `Services/ResilientGdcService.cs` (sin TrackEvent explícito, solo logs)

**Razón:** GDC es legacy SOAP sobre HTTP Basic Auth + SSL bypass — muy propenso a fallos

---

## 📈 Workbooks y Consultas KQL Validadas

### Workbook Existente
**Ruta:** `docs/observabilidad/workbooks/documentia-cu-performance.workbook.json`

**Dashboards implementados:**
1. **Resumen CU (últimas 24h)** → eventos, promedio, P95, máximo por métrica
2. **P95 por subfase** → timechart de preparación, espera, análisis, parse
3. **Diagnóstico rápido** → compara espera vs análisis para identificar cuello de botella
4. **Top operaciones esperando** → lista docID con mayor LimiterWaitMs

**Estado:** ✅ Queries validadas, schema comprobado

---

### Script de Exportación
**Ruta:** `scripts/reports/export-cu-performance-insights.ps1`

**Uso:**
```powershell
# Exporta reportes de CU últimas 24h
.\export-cu-performance-insights.ps1 `
  -SubscriptionId "..." `
  -ResourceGroup "SRBRGDOCSAIPROD" `
  -AppInsightsName "srbappiprodocai" `
  -OutputDir ".\artifacts\reports\cu-performance"

# Rango específico
.\export-cu-performance-insights.ps1 `
  -SubscriptionId "..." `
  -ResourceGroup "SRBRGDOCSAIPROD" `
  -StartTime "2026-06-09T08:00:00Z" `
  -EndTime "2026-06-09T20:00:00Z"
```

**Salidas:** JSON + CSV con 4 queries pre-construidas

---

## 🔔 Alertas Implementadas en Azure Monitor (AB#99083, 2026-08-04)

**Estado:** ✅ 9 scheduled query rules en `create-monitor-alerts.ps1` (5 base verificadas en Azure el 2026-08-04 + 3 de fiabilidad AB#100181 + `srbalertoomprodocai`) + action group de correo asociado.
Las 3 reglas de fiabilidad existen en PRO según INFRAESTRUCTURA_REAL_DESPLEGADA.md («3 alertas de calidad»); su alta en Azure se comprobó el 2026-11-23 (`srbalertdupprodocai`, `srbalertexpprodocai` y `srbalertsctprodocai`, habilitadas).

| Regla | Condición | Ventana / Frecuencia | Sev |
|-------|-----------|----------------------|-----|
| `srbalerterrprodocai` | % de `DocumentProcessed` con `EstadoFinal` ∈ (Error, ERROR, Fallido) > 10% (mín. 5 docs) | 5 min / 5 min | 2 |
| `srbalertlatprodocai` | p95 de `DocumentIA.Duracion.Total` > 120 s | 15 min / 15 min | 2 |
| `srbalertfbkprodocai` | % de `DocumentProcessed` con `UseFallbackLLM=true` > 20% (mín. 5 docs) | 30 min / 15 min | 3 |
| `srbalertexcprodocai` | > 10 excepciones (cubre fallos GDC mientras no exista evento específico) | 5 min / 5 min | 2 |
| `srbalertidleprodocai` | 0 requests en horario laboral (L-V, evaluada 11:00-18:00 Europe/Madrid) | 180 min / 60 min | 2 |

Además existen 2 metric alerts previas de plataforma: `srbalertcpuprodocai` (CPU) y `srbalertmemprodocai` (memoria). Hasta el 2026-10-01 ninguna de las dos tenía action group (solo visibles en el portal); la de memoria se reconfiguró ese día (ver «Alertas de memoria» más abajo). La de CPU sigue sin action group.

**Criterios de diseño** (difieren del plan original 7.3.4 por alinearse a la telemetría real):
- El criterio de error es `EstadoFinal in (Error, ERROR, Fallido)` — no `!= "OK"` — para no contar REVISION como fallo.
- Las alertas de ratio exigen un mínimo de 5 documentos por ventana para evitar falsos positivos con volumen bajo.
- No existen los eventos `GdcUploadFailed` / `GptFallbackUsed` en el código; el fallback se mide con la dimensión `UseFallbackLLM` de `DocumentProcessed`.
- La alerta de inactividad se amplió de 60 a 180 min (2026-08-14): el filtro horario de la query aplica al momento de evaluación, no a la ventana, así que se evalúa desde las 11:00 para que las 3 h previas caigan enteras en jornada (8:00-18:00) y no salte de madrugada/primera hora sin tráfico. Trade-off: la última detección posible del día es ~17:xx; un tramo de silencio iniciado después de las 15:00 no alerta ese día.

**Gestión (script idempotente):** `scripts/observability/create-monitor-alerts.ps1` crea o actualiza las reglas. Re-ejecutable sin riesgo; parámetro `-ActionGroupId` para asociar el action group.

### Alertas de fiabilidad de resumen y persistencia (AB#100181, 2026-09-01)

Tres reglas nuevas en el mismo script idempotente, que vigilan los modos de fallo de INC1338832.
Los tres eran invisibles: no persistían o cerraban `OK`, y solo se detectaban buceando en App Insights.

| Regla | Condición | Ventana / Frecuencia | Sev |
|-------|-----------|----------------------|-----|
| `srbalertdupprodocai` | Trazas de reutilización por duplicado sin contrato histórico reutilizable | 60 min / 30 min | 3 |
| `srbalertexpprodocai` | Trazas de `ExpectedType` que no resuelve contra el catálogo de tipologías | 60 min / 30 min | 3 |
| `srbalertsctprodocai` | Trazas de clasificación sin contenido textual extraíble | 60 min / 30 min | 3 |

**Objetivo: quedar en silencio.** Tras desplegar AB#100177 (fallback de dedup), AB#100179 (validación
de `ExpectedType`) y AB#100180 (guarda de contenido + allowlist de extensiones), estas tres reglas no
deberían dispararse. Si saltan, el caso sigue ocurriendo por una vía no cubierta por los fixes:

- `srbalertdupprodocai`: quedan documentos cuyas ejecuciones históricas no tienen contrato serializado.
- `srbalertexpprodocai`: el canal de entrada (GDC) sigue enviando etiquetas de negocio en vez de códigos
  de tipología — es la señal que respalda la coordinación pendiente con el integrador (AB#100179).
- `srbalertsctprodocai`: siguen llegando documentos sin texto extraíble; revisar formato de origen y
  el estado de DI Layout.

Severidad 3 a propósito: son señales de calidad para revisar, no caídas de servicio.

**Aplicación en PRO:** requiere ejecutar el script con permisos de Monitoring Contributor
(`./scripts/observability/create-monitor-alerts.ps1 -ActionGroupId <id>`), no se despliega con el código.

> **Tildes en los predicados de texto (corregido 2026-09-08, AB#100242).** `contains` de KQL ignora
> mayúsculas pero **no** ignora tildes, y el script se mantiene en ASCII porque PowerShell 5.1
> corrompe los caracteres no ASCII de los argumentos que pasa a `az`. Dos predicados escritos sin
> tilde no casaban nunca con el mensaje real: `'no resuelve contra el catalogo'` (0 coincidencias en
> 30 días frente a 24 del texto real) y `'ejecucion con contrato serializado'`. Ninguna de las dos
> reglas estaba muerta del todo porque su segunda condición sí casaba (`'no resoluble'` y
> `'ejecuciones con salida serializada'`), lo que ocultó el fallo. Ambos pasan a `matches regex` con
> un comodín en la vocal acentuada (`'no resuelve contra el cat.logo'`). Al escribir un predicado
> nuevo sobre un mensaje con tildes, usar `matches regex` con comodín y comprobar que devuelve
> coincidencias antes de dar la regla por buena. Ojo: `matches regex` sí distingue mayúsculas.
>
> **Las reglas ya desplegadas conservan la query anterior** hasta que se vuelva a ejecutar el script.

### Alertas de memoria (AB#100815, 2026-10-01)

| Regla | Condición | Ventana / Frecuencia | Sev | Auto-resolución |
|-------|-----------|----------------------|-----|-----------------|
| `srbalertmemprodocai` (metric alert) | `MemoryWorkingSet` medio **por instancia** (dimensión `Instance = *`) > 2,25 GiB (2.415.919.104 bytes) | 5 min / 5 min | 2 | Sí |
| `srbalertoomprodocai` (scheduled query) | `exceptions \| where type == 'System.OutOfMemoryException'` con al menos una fila | 5 min / 5 min | 1 | No |

Las dos notifican al action group `srbagoperprodocai`.

**Por qué se cambió.** La configuración anterior de `srbalertmemprodocai` (media agregada entre instancias > 1 GiB, sin action group) era ruido: con 650-850 MB en reposo, cualquier carga moderada la disparaba (35 episodios entre el 12/09 y el 01/10) y no avisaba a nadie. Tampoco detectó los dos `OutOfMemoryException` del 30/09/2026, durante un lote de Batch con PDF de 15-60 MB (AB#100814). `srbalertexcprodocai` exige más de 10 excepciones en 5 minutos, así que un OOM aislado no la dispara.

**Criterio del umbral.** En EP1 cada instancia tiene 3,5 GB y el heap de .NET en contenedor topa por defecto en el 75 %. 2,25 GiB deja margen antes de ese techo. Simulado por instancia sobre el 12/09-01/10: 5 episodios, solo el 28/09 y el 30/09, los dos días de lote pesado. Evaluar por instancia importa: con escalado a varias instancias, la media agregada diluye la que está al límite.

**Gestión.** `srbalertoomprodocai` está en `scripts/observability/create-monitor-alerts.ps1` (regla 9, con `AutoMitigate = false`). `srbalertmemprodocai` es un metric alert y no lo gestiona el script: se cambió por ARM (PUT de `Microsoft.Insights/metricAlerts`) con los valores de la tabla.

**Limitación.** App Insights muestrea a 20 elementos/s y solo excluye `Request`. En un pico de carga puede descartarse algún OOM, así que la alerta de memoria por instancia hace de red de seguridad.

### Alerta de capacidad de la base de datos (AB#100171, 2026-09-02)

| Regla | Condición | Ventana / Frecuencia | Sev |
|-------|-----------|----------------------|-----|
| `srbalertstoprodocai` | `storage_percent` de la BD `DocumentIA` > 80% | 60 min / 30 min | 2 |

Existe para no repetir el episodio de agosto de 2026: la BD se llenó contra su límite de 2 GB
sin aviso previo y hubo que ampliar de urgencia. Con la ampliación a 20 GB y las optimizaciones
de AB#100165 el margen es amplio, pero el aviso al 80% da semanas de reacción en lugar de horas.

Es una **metric alert de plataforma** sobre el recurso SQL, no una scheduled query rule sobre
Application Insights: usa `az monitor metrics alert` en vez de `az monitor scheduled-query`, por
eso vive en su propio script `scripts/observability/create-db-capacity-alert.ps1` y no en
`create-monitor-alerts.ps1`.

Severidad 2 (no 3, como las de calidad): quedarse sin espacio en la BD detiene la persistencia
de ejecuciones, que es una caída de servicio con pérdida de trazabilidad.

**Aplicación en PRO:** requiere permisos de Monitoring Contributor y no se despliega con el
código: `./scripts/observability/create-db-capacity-alert.ps1 -ActionGroupId <id de srbagoperprodocai>`.

### Action group de avisos (correo)

- **Recurso:** `srbagoperprodocai` (short name `docaiops`), RG `SRBRGDOCSAIPROD`, ubicación Global.
- **Receptores actuales:** `ignacio.varas@sareb.es` (common alert schema activado). Decisión AB#101451 (2026-11-25): se mantiene aquí porque es el estado real del action group; el receptor debería pasar a un buzón compartido de operación, pendiente sin plazo (responsable: Ignacio Varas Crisologo).
- Asociado a las 9 scheduled query rules y a `srbalertmemprodocai` (memoria, desde el 2026-10-01); `srbalertcpuprodocai` sigue sin action group (AB#100815). La alerta de capacidad de BD recibe el action group con `-ActionGroupId`.

### Cómo dar de alta (o quitar) correos de aviso

Los destinatarios se gestionan **solo en el action group**; las alertas no se tocan.

**Opción A — Azure Portal (recomendada para operación):**
1. Portal → Azure Monitor → **Alerts** → **Action groups** → `srbagoperprodocai` → **Edit**.
2. En **Notifications**, añadir una fila *Email/SMS message/Push/Voice* → tipo **Email**, con nombre identificativo y la dirección.
3. Marcar *Enable the common alert schema* → **Yes**. Guardar.
4. El nuevo destinatario recibe un correo de confirmación de `azure-noreply@microsoft.com` (si la dirección es nueva para Azure, con validación OTP que debe completar antes de recibir avisos). Vigilar la cuarentena del filtro corporativo.
5. (Opcional) Probar con **Test** sobre el action group (sample type *Log alert V2*).

**Opción B — CLI:** el comando `az monitor action-group` falla tras el proxy corporativo (TLS); usar `az rest` contra ARM con el JSON completo de receptores (PUT reemplaza la lista entera — incluir siempre los receptores existentes):

```bash
az rest --method put \
  --url "https://management.azure.com/subscriptions/<subId>/resourceGroups/SRBRGDOCSAIPROD/providers/microsoft.insights/actionGroups/srbagoperprodocai?api-version=2023-01-01" \
  --body '{ "location": "Global", "properties": { "groupShortName": "docaiops", "enabled": true,
      "emailReceivers": [
        { "name": "ignacio", "emailAddress": "ignacio.varas@sareb.es", "useCommonAlertSchema": true },
        { "name": "nuevo",   "emailAddress": "nueva.persona@sareb.es", "useCommonAlertSchema": true }
      ] } }'
```

**Límites del servicio:** máx. 100 correos/hora por dirección y región (Azure suspende y avisa si se supera); hasta 1.000 receptores de email por action group.

---

## 🔧 Cómo Acceder a Monitoreo Real

### 1. Azure Portal → Application Insights
```
Recurso: srbappiprodocai
Ruta: Portal → "SRBRGDOCSAIPROD" RG → "Application Insights srbappiprodocai"
```

**Secciones útiles:**
- **Performance** → Duraciones P95/P99, dependencias
- **Failures** → Errores por tipo, stack traces
- **Logs** → KQL queries custom
- **Live Metrics** → Dashboards en vivo

### 2. Workbook Integrado
```
Acceso: Azure Portal → Application Insights "srbappiprodocai" 
       → "Workbooks" → Crear desde "Documentia CU Performance" (si importado)
```

### 3. Queries Manuales KQL
```kusto
// Últimas 24h — eventos CU
customMetrics
| where timestamp > ago(24h)
| where name startswith "CU."
| summarize eventos=count(), avg_ms=round(avg(value), 1), p95_ms=round(percentile(value, 95), 1) by name
| order by name asc

// Circuit breaker status
customEvents
| where timestamp > ago(24h)
| where name in ("CU.CircuitOpen", "CU.CircuitClosed")
| project timestamp, name, tostring(customDimensions["reason"]), tostring(customDimensions["openUntilUtc"])
| order by timestamp desc
```

### 4. Script PowerShell
```powershell
# Exporta reportes con queries pre-construidas
cd C:\Users\ubf0238\source\repos\DocumentIA\documento-ia-clasificacion-mvp
.\scripts\reports\export-cu-performance-insights.ps1 `
  -SubscriptionId "YOUR_SUBSCRIPTION_ID" `
  -ResourceGroup "SRBRGDOCSAIPROD" `
  -AppInsightsName "srbappiprodocai"
```

---

## 📝 Configuración por App (Referencia Rápida)

### Functions App (srbappprodocai)
| Setting | Valor | Propósito |
|---------|-------|----------|
| `APPLICATIONINSIGHTS_CONNECTION_STRING` | `InstrumentationKey=c57c6166...` | Conexión AppInsights |
| `Extraction__AzureContentUnderstanding__MaxConcurrentCalls` | `4` | Limiter local (no queue) |
| `Extraction__AzureContentUnderstanding__HardTimeoutSeconds` | `90` | Timeout máximo CU |
| `Extraction__AzureContentUnderstanding__EnableCircuitBreaker` | `true` | Protección ante fallos |
| `Extraction__AzureContentUnderstanding__CircuitBreakerFailureThreshold` | `5` | Fallos antes de abrir circuito |
| `Extraction__AzureContentUnderstanding__CircuitBreakerOpenSeconds` | `45` | Duración abierto |
| `PromptTracing__Enabled` | `true` | Registrar prompts a AppInsights |
| `PromptTracing__IncludePromptText` | `true` | Incluir full prompt (no hash solo) |
| `PromptTracing__MaxPromptTextChars` | `20000` | Truncar si > 20KB |

---

## 🚨 Cómo Diagnosticar Problemas

### Problema: CU lento (P95 > 60 seg)
```kusto
customMetrics
| where timestamp > ago(1h)
| where name == "CU.AnalysisMs"
| summarize max_ms=max(value), p95_ms=percentile(value, 95), count=count() by tostring(customDimensions["Tipologia"])
| order by p95_ms desc
```
**Acciones:**
- ¿Es toda tipología lenta o una específica?
- Si específica → revisar tamaño promedio documento
- Si todas → contactar Azure CU support

### Problema: Circuit breaker abierto
```kusto
customEvents
| where timestamp > ago(24h)
| where name == "CU.CircuitOpen"
| project timestamp, reason=tostring(customDimensions["reason"]), tipologia=tostring(customDimensions["tipologia"])
| order by timestamp desc
```
**Acciones:**
- Verificar status Azure CU endpoint
- Revisar network connectivity desde Functions
- Si persistente > 2h → escalar a Azure support

### Problema: Blobs no se limpian
```kusto
customEvents
| where timestamp > ago(24h)
| where name == "BlobCleanupCycle"
| project timestamp, 
          procesados=todint(customMeasurements["blobs_procesados"]),
          eliminados=todint(customMeasurements["blobs_eliminados"]),
          errores=todint(customMeasurements["blobs_error"])
| order by timestamp desc
```
**Acciones:**
- Si `errores > 0` → revisar Key Vault access permissions
- Si `procesados == 0` → revisar CRON schedule (3 AM UTC)
- Si datos obsoletos (> 3 días) → revisión manual

---

## 📞 Escalation

**Las alertas de Azure Monitor con action group (9 scheduled query rules, `srbalertmemprodocai` y la de capacidad de BD) notifican por correo a `srbagoperprodocai`; a partir del aviso, aplicar esta priorización:**

1. **P1 (Crítico):** CU circuit abierto > 30 min → contactar Azure CU support
2. **P2 (Alto):** P95 CU > 120 seg → revisar workbook + diagnosticar tipología
3. **P3 (Medio):** Blob cleanup errors → revisar permisos KeyVault
4. **P4 (Bajo):** Latencia GDC > 30 seg → revisar legacy system status

---

## 📚 Archivos Relacionados

| Archivo | Propósito |
|---------|----------|
| `src/backend/DocumentIA.Functions/Services/ApplicationInsightsTelemetryService.cs` | Wrapper TelemetryClient (TrackEvent, TrackMetric) |
| `src/backend/DocumentIA.Functions/Services/PromptTraceTelemetryService.cs` | Registra prompts con privacidad (SHA256 + truncate) |
| `src/backend/DocumentIA.Functions/host.json` | Logging config AppInsights (sampling, levels) |
| `src/backend/DocumentIA.Functions/appsettings.json` | Solo desarrollo local y herramientas: el host de Functions no lo carga; los valores efectivos los fija el pipeline como app settings |
| `docs/observabilidad/workbooks/documentia-cu-performance.workbook.json` | Dashboard interactivo AppInsights |
| `scripts/reports/export-cu-performance-insights.ps1` | Script exporta KQL queries a CSV/JSON |
| `scripts/observability/create-monitor-alerts.ps1` | Crea/actualiza las 9 scheduled query rules de Azure Monitor (idempotente, `-ActionGroupId` opcional) |
| `scripts/observability/create-db-capacity-alert.ps1` | Crea la alerta de capacidad de BD (`srbalertstoprodocai`, AB#100171) |
| `azure-pipelines.yml` / `azure-pipelines-functions.yml` | Config resiliencia (circuit breaker, retries, timeout) |

---

## ✅ Validación

- ✅ Events `CU.*` verificados en `AzureContentUnderstandingProvider.cs`
- ✅ Metrics `DocumentIA.Duracion.*` verificados en `PersistirActivity.cs`
- ✅ Event `Prompt.Trace` verificado en `PromptTraceTelemetryService.cs`
- ✅ Circuit breaker thresholds verificados en pipeline YAML
- ✅ Workbook queries verificadas en JSON schema
- ✅ Connection string verificada en `set-app-settings.ps1`
- ✅ 5 scheduled query rules y action group verificados en Azure el 2026-08-04 (`az monitor scheduled-query list`, `actions.actionGroups`); las 3 de fiabilidad, OOM, capacidad de BD, memoria y CPU verificadas en Azure el 2026-11-23 (9 scheduled query rules y 3 alertas de métrica, todas habilitadas)
- ✅ Queries de alerta validadas contra datos reales de App Insights (370 `DocumentProcessed` en 7 días, p95 duración 29,6 s)

**Última verificación:** 2026-11-23 (alertas, action group y workbooks en Azure, AB#101449); 2026-11-22 (contraste con el repositorio, AB#101447)
