# Troubleshooting & Diagnóstico — DocumentIA

> Última revisión: 2026-11-25 (AB#101450, retirada de los app settings heredados sin efecto). Revisión previa: 2026-11-22 (AB#101447, contraste con `src/backend/DocumentIA.Functions` y `DocumentIA.Data`, `azure-pipelines.yml`, CONTRATO_API_HTTP.md §5 e INFRAESTRUCTURA_REAL_DESPLEGADA.md). Corregidos eventos y métricas inexistentes (`DocumentIngestedSuccessfully`, `ClassificationFailed`, `Activity.*`; `DocumentProcessed` es evento, no métrica), las dimensiones de los eventos CU (`modelKey`, `reason`, `tipologia` en minúscula), las consultas SQL (`Documentos` no guarda el estado final ni el contrato: están en `DocumentoEjecuciones`), la ruta `POST /api/IngestDocument` y el setting `SqlConnectionStringOptions` (no existe). Los settings `Classification__GptFallback__*` y la conexión `Extraction__AzureContentUnderstanding__*` se retiraron en AB#101450 (no se leían en código: la conexión, el modelo y los umbrales de IA salen de `ModeloConfigs` por alias e identidad administrada). `PENDIENTE_REINTENTO` por 429 de Azure OpenAI no se persiste (AB#100178). Cada entorno tiene su IA propia desde septiembre de 2026 (DEV luna desde el 2026-11-20, ADR-004; PRE y PRO `gpt-4o-mini`). Los valores que fija `azure-pipelines.yml` se restablecen en cada despliegue. Valores de `ModeloConfigs.Tipo` comprobados en BD el 2026-11-23: 0 a 5 en los tres entornos (0 clasificación, 1 extracción, 2 prompt, 3 layout, 4 tarifas, 5 embeddings). Los comandos `az` de este documento no se han ejecutado en la revisión.

**Última actualización:** 2026-11-25  
**Público objetivo:** Operadores, DevOps, Soporte 2º nivel

---

## 1. Diagnóstico Rápido — Decision Tree

```
¿Está el servicio levantado?
├─ NO → Ver sección 4.1 (Health checks)
└─ SÍ
    ├─ ¿Llega la petición al API?
    │  ├─ NO → Firewall / Networking (ver 4.2)
    │  └─ SÍ
    │      ├─ ¿Retorna HTTP 4xx?
    │      │  └─ Validar payload (schema, tipología, campos requeridos)
    │      └─ ¿Retorna HTTP 5xx?
    │         └─ Ver logs en AppInsights (sección 3.1)
    │
    ├─ ¿Inicia la orquestación?
    │  ├─ NO → Function App issue (logs en AppInsights)
    │  └─ SÍ
    │      ├─ ¿Completa con éxito (runtimeStatus = Completed)?
    │      │  ├─ SÍ → Revisar resultado y confianza (sección 2.1)
    │      │  └─ NO → Ver estado en customStatus (sección 2.2)
    │      │
    │      ├─ ¿runtimeStatus = Running?
    │      │  ├─ >10 min? → Timeout de activity (ver 2.3)
    │      │  └─ Normal → Esperar o revisar logs
    │      │
    │      ├─ ¿runtimeStatus = Failed?
    │      │  └─ Poco frecuente: solo input nulo, excepción en el preámbulo del orquestador o fallo de
    │      │     infraestructura. Revisar la excepción de la instancia (sección 3.1)
    │      │
    │      ├─ ¿runtimeStatus = Completed pero Resultado.Estado = ERROR (u otro estado de fallo)?
    │      │  └─ Es lo habitual en un fallo de activity: el orquestador captura la excepción y la devuelve
    │      │     en Resultado.Estado/MensajeError. Revisar DetalleEjecucion.Seguimiento.Actividades (sección 3.2)
    │      │
    │      └─ ¿runtimeStatus = Terminated?
    │         └─ Orquestación cancelada (revisar instancia en Durable Monitor)
    │
    └─ Si el resultado llegó pero está mal → Ver casos prácticos (sección 2)
```

---

## 2. Casos Prácticos Comunes

### CASO 1: Clasificación devuelve confianza muy baja (< 0.3)

**Síntomas:**
- Resultado completa sin error
- `Identificacion.Tipologia` detectada, pero `ConfianzaGlobal` está por debajo del umbral configurado
- `EstadoCalidad = "REVISION"` o `"ERROR"`
- `ConfianzaClasificacion` baja (ej., 0.25)

**Causas posibles:**
1. Documento ambiguo o de baja calidad
2. Fallback GPT no está habilitado o falló
3. Todos los providers devuelven confianza baja
4. Umbral de tipología muy estricto

**Diagnóstico:**

1. **Revisar el documento:**
   ```powershell
   # Obtener metadata del documento procesado
   $operationId = "guid-from-response"
   $kql = @"
   // DocumentIngestedSuccessfully no existe; el evento real es DocumentProcessed (Tipologia, EstadoFinal, UseFallbackLLM, NombreDocumento, EjecucionGuid)
   customEvents
   | where name == "DocumentProcessed"
   | where tostring(customDimensions["EjecucionGuid"]) == "$ejecucionGuid"
   | project timestamp, Documento=customDimensions["NombreDocumento"],
             Tipologia=customDimensions["Tipologia"],
             EstadoFinal=customDimensions["EstadoFinal"],
             Fallback=customDimensions["UseFallbackLLM"]
   "@
   # La confianza (ConfianzaGlobal, ConfianzaClasificacion, ModeloClasificacion) se consulta en SQL: DocumentoEjecuciones 
   # Ejecutar en Log Analytics (app insights)
   ```

2. **Revisar scores de cada provider:**
   ```kusto
   traces
   | where timestamp > ago(1h)
   | where operation_Id == "operationId-aqui"
   | where message contains "Confianza" or message contains "Confidence"
   | project timestamp, provider=customDimensions["provider"], 
             confidence=tostring(customDimensions["confidence"]),
             message
   | order by timestamp asc
   ```

3. **Revisar configuración de tipología:**
   - ¿`confidenceConfig.clasifUmbralFallback` está muy alto (> 0.9)?
   - ¿La tipología tiene desactivado el fallback en `confidenceConfig`? (`Classification__GptFallback__*` ya no existe, retirado en AB#101450)

**Solución paso a paso:**

1. **Si es un documento legítimo de baja confianza:**
   - Bajar `umbralOK` en `confidenceConfig` de la tipología
   - O bajar `umbralFallbackCompletitud`/`umbralConfianza` para este caso

2. **Si debería haber fallback GPT:**
   - El fallback GPT y sus umbrales salen de la configuración de la tipología (`confidenceConfig`) y del alias GPT en `ModeloConfigs`; `Classification__GptFallback__*` ya no existe (retirado en AB#101450)
   - Comprobar `UseFallbackLLM` y `FallbackRazon` en `DetalleEjecucion.Clasificacion` de la ejecución
   - Revisar logs: ¿hay exception en la llamada a GPT?

3. **Si la tipología es muy restrictiva:**
   - Revisar `confidenceConfig` en la configuración de tipología
   - Ajustar pesos de confianza si es necesario

---

### CASO 2: Activity timeout en orquestación

**Síntomas:**
- `runtimeStatus = "Running"` después de > 5 minutos
- `customStatus.actividadActual` congelada en una actividad
- Activity nunca pasa a estado `Completed`
- Posible `"Timeout"` en `DetalleEjecucion.Seguimiento.Actividades[x].Mensaje`

**Causas posibles:**
1. Azure Content Understanding muy lento (> 90 segundos: `cuHardTimeoutSeconds=90` en el pipeline; el default de código es 300 s)
2. Plugin REST/SOAP colgado indefinidamente
3. SQL Server no responde
4. Resource contention o saturación

**Diagnóstico:**

1. **Identificar qué activity está colgada:**
   ```powershell
   $instanceId = "instance-id-from-orchestration"
   
   # Desde Desktop App o via API status endpoint
   $statusUri = "https://srbappprodocai.azurewebsites.net/runtime/webhooks/durableTask/instances/$instanceId"   # DEV: srbappdevdocai · PRE: srbapppredocai
   $status = Invoke-RestMethod -Uri $statusUri -Method Get -Headers @{
       "x-functions-key" = "function-key"
   }
   
   $currentActivity = $status.customStatus.actividadActual
   Write-Host "Activity congelada: $currentActivity"
   ```

2. **Revisar logs de la activity:**
   ```kusto
   traces
   | where operation_Id == "operation-id"
   | where operation_Name contains "Activity"  // ej., "ClasificarActivity", "ExtraerActivity"
   | project timestamp, operation_Name, message, severityLevel
   | order by timestamp desc
   | take 50
   ```

3. **Revisar métricas de CU (si está en ExtraerActivity):**
   ```kusto
   customMetrics
   | where timestamp > ago(30m)
   | where name in ("CU.AnalysisMs", "CU.LimiterWaitMs")
   | where tostring(customDimensions["Tipologia"]) == "tipologia-aqui"
   | summarize p95_analysis=percentile(value, 95), 
             p95_wait=percentile(value, 95) 
             by name
   ```

**Solución paso a paso:**

1. **Si es ExtraerActivity (CU):**
   - Verificar que `MaxConcurrentCalls` no sea muy bajo (4 en el pipeline; el default de código es 2)
   - Aumentar `HardTimeoutSeconds` si documentos complejos necesitan más tiempo
   - Revisar si hay circuit breaker abierto: ¿`EnableCircuitBreaker=true` y hay muchas fallas?

2. **Si es plugin (IntegrarActivity):**
   - Revisar `retryPolicy.timeoutSeconds` en configuración de plugin
   - Verificar que el endpoint del plugin esté accesible
   - Aumentar timeout del plugin si es necesario

3. **Si es GDC (SubirGDCActivity):**
   - `GDC__TimeoutSeconds` es 60 s en el pipeline (el default de código es 30 s)
   - Verificar conectividad a GDC (firewall, endpoint)
   - Revisar si SOAP está respondiendo lentamente

4. **Opción nuclear:** Cancelar la orquestación y reintentar:
   ```powershell
   # Terminar instancia por la API de Durable (el comando `az functionapp durable ...` no consta en el repo)
   Invoke-RestMethod -Method Post `
     -Uri "https://srbappprodocai.azurewebsites.net/runtime/webhooks/durableTask/instances/<instance-id>/terminate?reason=operador" `
     -Headers @{ "x-functions-key" = "<function-key>" }
   ```

---

### CASO 3: Plugin falla repetidamente (ej., Azure CU 429)

**Síntomas:**
- `ExtraerActivity` retorna error `429 Too Many Requests` o `503 Service Unavailable`
- `ModelKey` marcado en circuit breaker
- Otros documentos de la misma tipología también fallan
- Métricas de CU muestran `Attempts > 1` repetidamente

**Causas posibles:**
1. Rate limiting de Azure Content Understanding activado
2. Cuota de CU agotada
3. Token de autenticación expirado
4. Endpoint CU saturado

**Diagnóstico:**

1. **Revisar pattern de errores en AppInsights:**
   ```kusto
   customEvents
   | where timestamp > ago(6h)
   | where name == "CU.TransientError" or name == "CU.CircuitOpen"
   | extend statusCode = tostring(customDimensions["statusCode"]),
           attempt = tostring(customDimensions["attempt"]),
           tipologia = tostring(customDimensions["tipologia"])   // en los eventos CU la clave va en minúscula
   | summarize ErrorCount=count() by bin(timestamp, 5m), statusCode, tipologia
   | order by timestamp desc
   ```

2. **Revisar cuota y uso de CU:**
   ```powershell
   # En Azure Portal: ir a la resource CU → Metrics
   # Buscar métrica "Total Requests" vs "Throttled Requests"
   # Si Throttled > 0, hay rate limiting
   ```

3. **Verificar la autenticación a CU:**
   La conexión a CU sale de `ModeloConfigs` por alias (`cu_primary` / `cu_secondary`) con identidad administrada; `Extraction__AzureContentUnderstanding__ApiKey`/`AuthMode` ya no existen (retirados en AB#101450; la ApiKey se purgó en PRO el 2026-10-08). Comprobar el rol RBAC de la MI de la Function App sobre el recurso de CU del entorno (INFRAESTRUCTURA_REAL_DESPLEGADA.md).

**Solución paso a paso:**

1. **Reducir concurrencia temporal:**
   ```powershell
   az functionapp config appsettings set `
     --resource-group "SRBRGDOCSAIPROD" `
     --name "srbappprodocai" `
     --settings "Extraction__AzureContentUnderstanding__MaxConcurrentCalls=2"
   ```

2. **Aumentar backoff de reintentos:**
   ```powershell
   # Cambiar InitialRetryDelayMs a 1500 (default 500)
   az functionapp config appsettings set `
     --resource-group "SRBRGDOCSAIPROD" `
     --name "srbappprodocai" `
     --settings "Extraction__AzureContentUnderstanding__InitialRetryDelayMs=1500"
   ```

3. **Habilitar secondary model (si existe):**
   - Si tipología tiene `secondaryModelKey`, el sistema hace round-robin automáticamente
   - Verificar en base de datos: tabla `Tipologias`, campo `ConfiguracionJson` → `extraction.secondaryModelKey` (pertenece a `TipologiaValidationConfig`, no a `ModeloConfigs`; inferido de la clase, sin lectura de BD)

4. **Escalar Azure CU:**
   - Si la cuota está agotada, contactar a Azure support
   - Opción: usar GPT fallback como proveedor principal temporalmente

---

### CASO 4: Documento rechazado como duplicado (debería procesarse)

**Síntomas:**
- Resultado devuelve `ReutilizadaPorDuplicado = true`
- `DetalleEjecucion.Seguimiento.Actividades` contiene `VerificarDuplicadoActivity: Completed`
- Documento no fue procesado, solo retorna resultado anterior

**Causas posibles:**
1. SHA256 del documento coincide con uno anterior
2. Detección de duplicado funcionando correctamente, pero cliente quiere forzar reprocess
3. Hash collision (muy raro, pero posible)

**Diagnóstico:**

1. **Obtener SHA256 del documento actual:**
   ```powershell
   $base64Doc = "... content.Base64 ..."   # vía legada: lo habitual es blobPath; descargar el blob y calcular el hash sobre sus bytes
   $bytes = [Convert]::FromBase64String($base64Doc)
   $sha256 = ([System.Security.Cryptography.HashAlgorithm]::Create("SHA256")).
             ComputeHash($bytes) | ForEach-Object { $_.ToString("x2") } | Join-String
   Write-Host "SHA256 del documento: $sha256"
   ```

2. **Buscar en base de datos si existe:**
   ```sql
   -- Documentos no guarda el estado final ni el contrato: están en DocumentoEjecuciones
   SELECT d.Id, d.NombreArchivo, d.SHA256, d.FechaProceso, e.EjecucionGuid, e.EstadoFinal, e.FechaEjecucion
   FROM Documentos d
   JOIN DocumentoEjecuciones e ON e.DocumentoId = d.Id
   WHERE d.SHA256 = 'sha256-aqui'
   ORDER BY e.FechaEjecucion DESC
   ```

3. **Revisar si es falso positivo:**
   - Comparar documentos byte a byte (¿son idénticos o solo similares?)
   - Si son similares pero no idénticos, hash colls muy raro; revisar SQL

**Solución paso a paso:**

1. **Si debería reprocessarse (incluir `forceReprocess = true`):**
   ```json
   {
     "documento": { "name": "...", "content": { "base64": "..." } },
     "instrucciones": {
       "forceReprocess": true
     }
   }
   ```

2. **Si fue un falso positivo (hash collis):**
   - Investigar el documento anterior en BD
   - Evaluar si necesita reprocess manual

3. **Si se desea ignorar el duplicado anterior:**
   No se marca nada en BD (`Obsoleto` no es un estado y `FechaModificacion` no es columna de `Documentos`). Se fuerza el reproceso con `forceReprocess` en `instrucciones` o se espera a que la clave de intención sea distinta (AB#100930). No eliminar físicamente salvo instrucción explícita.

**¿Por qué no se reutilizó? (AB#100930)**

Desde AB#100930 un duplicado solo reutiliza una ejecución anterior del mismo documento con la **misma intención** (modo, nivel, universo de tipologías, `expectedType` y modelo de clasificación). Si el documento esperado como reutilizado se ha procesado de nuevo, o el resultado reutilizado no es el que se esperaba:

1. Leer el motivo en la respuesta (`detalleEjecucion.motivoNoReutilizacion`; en una reutilización, `detalleEjecucion.motivoReutilizacion = "clave-igual"`) o, en el Monitor de Admin, el campo «Motivo» del detalle de la ejecución (`MotivoReutilizacion`). El Monitor también permite filtrar por motivo (filtro «Motivo dedup»; para `clave-igual` hay que incluir las reutilizaciones en el selector).
2. Comparar `detalleEjecucion.claveIntencionComponentes` de la petición con los de la ejecución original (ambos visibles en el detalle del Monitor): el componente que difiere explica `clave-distinta`.
3. Aplicar la tabla:

| Motivo | Causa | Acción |
|---|---|---|
| `clave-distinta` | Hay ejecuciones del documento, pero ninguna con la misma intención: la petición cambió modo (`classificationOnly`), nivel, restricción de tipologías (`restriccionTipologias`), `expectedType` o el modelo de clasificación efectivo. | Si el cambio es voluntario, es el comportamiento esperado (se reprocesa). Si no, unificar los parámetros entre llamadas. |
| `modelo-extraccion-distinto` | La tipología de la histórica usa hoy otro modelo de extracción que el persistido, o ya no está publicada/activa, o la petición fija otro `extraction.model`. Con la extracción desactivada en la tipología no aplica: el modelo esperado es vacío (hasta v1.1.0 estas tipologías reprocesaban si conservaban `modelKey`, AB#100988). | Esperado tras cambiar el modelo de la tipología. Si no se esperaba, revisar la configuración publicada de la tipología y `instrucciones.extraction.model`. |
| `paginas-insuficientes` | La petición pide más páginas de las que procesó la histórica (p. ej. histórica con recorte de `maxPagesForClassificationOnly` frente a una petición del documento completo). | Pedir un número de páginas menor o igual que el de la histórica, o aceptar el reproceso. |
| `contrato-invalido` | La fila original no tiene contrato legible (JSON vacío o corrupto, o estado `DUPLICADO` heredado). | Revisar la fila original en `DocumentoEjecuciones` (Monitor o SQL). El reproceso deja una ejecución válida para las siguientes peticiones. |
| `historica-fallida` | Todas las ejecuciones del documento con esa intención terminaron en `ERROR`, `PENDIENTE_REINTENTO` o `SIN_CONTENIDO_DOCUMENTO`: no hay resultado útil que servir (AB#100956). | Esperado: el reenvío reprocesa sin `forceReprocess`. Si el reproceso vuelve a fallar, la causa está en el documento o en la lectura (ver `mensajeError`), no en la deduplicación. |
| `sin-historica` | Primera ejecución útil del documento: no hay ninguna ejecución anterior con contrato. | Ninguna; es el caso normal de un documento nuevo en su primera repetición. |

Si `motivoNoReutilizacion` no aparece y el documento sí se reutilizó con otra intención, comprobar `Dedup__ModoEstricto` en la function app: con `false` rige la regla anterior (modo y nivel con fallback a la última con contrato) y se vuelve a emitir `DUPLICADO` cuando no hay histórica (ver MANUAL_DEDUPLICACION §12). La única excepción del modo legado es `historica-fallida`, que reprocesa en ambos modos.

**¿Por qué una reutilización tiene coste? (AB#100930)**

Una reutilización normalmente no repite la IA de la original. Si `costes.reutilizadaPorDuplicado = true` pero `costeTotalEur` > 0, la reutilización **completó un resumen o un prompt** que la histórica no traía: ejecutó solo `PromptActivity` sobre el markdown guardado. Se comprueba con la actividad `Prompt` en `detalleEjecucion.seguimiento` y con `detalleEjecucion.prompt` (`plantillaHash`). Si la histórica no tenía markdown que cubriese las páginas, no completa y `detalleEjecucion.prompt.omitido = "markdown-insuficiente"` (sin coste).

---

### CASO 5: Error de acceso a Azure Storage

**Síntomas:**
- `SubirBlobActivity` o similar retorna error `AuthenticationFailed` / `Forbidden`
- SAS token expirado o credenciales inválidas
- RBAC roles insuficientes
- Mensajes como: `"Access denied to container 'documents'"`

**Diagnóstico:**

1. **Verificar RBAC de Managed Identity:**
   ```powershell
   $principalId = (az functionapp identity show `
     --resource-group "SRBRGDOCSAIPROD" `
     --name "srbappprodocai" `
     --query "principalId" -o tsv)
   
   # Listar role assignments en Storage Account
   az role assignment list `
     --scope "/subscriptions/sub-id/resourceGroups/SRBRGDOCSAIPROD/providers/Microsoft.Storage/storageAccounts/srbstgprodocai" `
     --query "[?principalId=='$principalId']" -o table
   ```

2. **Verificar Key Vault references:**
   ```powershell
   # Verificar que `AzureStorageConnectionString` esté resuelto
   az functionapp config appsettings list `
     --resource-group "SRBRGDOCSAIPROD" `
     --name "srbappprodocai" `
     | Select-String "AzureStorageConnectionString" -A 2
   
   # Debería mostrar estado "Resolved"
   ```

3. **Revisar logs:**
   ```kusto
   traces
   | where timestamp > ago(1h)
   | where severityLevel >= 2  // Warnings + Errors
   | where message contains "Blob" or message contains "Storage"
   | project timestamp, message, customDimensions
   ```

**Solución paso a paso:**

1. **Si faltan RBAC roles:**
   ```powershell
   $principalId = (az functionapp identity show `
     --resource-group "SRBRGDOCSAIPROD" `
     --name "srbappprodocai" `
     --query "principalId" -o tsv)
   
   # Asignar rol "Storage Blob Data Contributor"
   az role assignment create `
     --role "Storage Blob Data Contributor" `
     --assignee-object-id $principalId `
     --scope "/subscriptions/.../resourceGroups/SRBRGDOCSAIPROD/providers/Microsoft.Storage/storageAccounts/srbstgprodocai"
   ```

2. **Si connection string está expirada:**
   - Regenerar en Azure Storage → Access keys
   - Actualizar en Key Vault (a 2026-11-23 las 12 referencias a Key Vault de la Function App de PRO están en estado «Resolved»)

3. **Verificar firewall de Storage:**
   - Portal → Storage Account → Networking
   - ¿Virtual network rules permiten la Function App?
   - ¿"Allow access from" está en "Selected networks"?

---

### CASO 6: Base de datos connection timeout

**Síntomas:**
- `PersistirActivity` falla con `"timeout expired"` o `"connection pool exhausted"`
- `ValidarActivity` o `ResolverTipologiaActivity` no obtiene configuración de BD
- Múltiples documentos fallan simultáneamente

**No confundir con el conflicto por documento repetido (AB#101437):** el aviso `Conflicto al persistir el documento {Sha256} (intento N de 3); se relee y se repite` aparece cuando dos ejecuciones del mismo documento persisten a la vez. Es esperado y se resuelve solo con el reintento; como lleva excepción, se consulta en `exceptions` (`customDimensions.CategoryName == "DocumentIA.Functions.Activities.PersistirActivity"`). Solo es incidencia si la ejecución termina en ERROR con `The database operation was expected to affect 1 row(s), but actually affected 0 row(s)`, que indica tres intentos agotados.

**Diagnóstico:**

1. **Verificar connectivity básica:**
   ```powershell
   $sqlServer = "srbsqlprodocai.database.windows.net"
   $database = "DocumentIA"
   
   # Test DNS resolution
   [System.Net.Dns]::GetHostAddresses($sqlServer)
   
   # Test port 1433
   Test-NetConnection -ComputerName $sqlServer -Port 1433 -InformationLevel Verbose
   ```

2. **Verificar connection pool:** el código no emite ninguna métrica de pool (`DbPool`); usar `exceptions` filtrando `SqlException` y los tiempos de `DocumentIA.Duracion.Persistencia` en `customMetrics`.

3. **Revisar logs de SQL:**
   ```sql
   -- En Azure Portal → SQL Database → Query editor (o SSMS)
   SELECT 
     name, 
     COUNT(*) as connections,
     status
   FROM sys.dm_exec_connections
   GROUP BY name, status
   ORDER BY COUNT(*) DESC
   ```

**Solución paso a paso:**

1. **Aumentar tamaño del connection pool:** los parámetros (`Connection Timeout=30;Max Pool Size=100;`) van dentro del secreto `SqlConnectionString` de Key Vault que referencia el app setting; el setting `SqlConnectionStringOptions` no existe en código y el host no carga `appsettings.json`.

2. **Verificar firewall de SQL:**
   ```powershell
   # Portal → SQL Server → Firewall rules
   # ¿Está abierto a IP de Function App?
   
   # Permitir Azure services
   az sql server firewall-rule create `
     --resource-group "SRBRGDOCSAIPROD" `
     --server "srbsqlprodocai" `
     --name "AllowAzureServices" `
     --start-ip-address "0.0.0.0" `
     --end-ip-address "0.0.0.0"
   ```
   > No es un paso por defecto: con SQL por private endpoint en PRO no aplica (comprobado el 2026-11-23: el servidor SQL de PRO tiene el acceso público deshabilitado y un private endpoint, igual que PRE; en DEV el acceso público sigue habilitado). El pipeline 807 ya ofrece `addTransientFirewallRule` para su propio agente.

3. **Escalar SQL:**
   - Si la carga es muy alta, aumentar DTU o vCores
   - Portal → SQL Database → Scale → ajustar tier

---

### CASO 7: Documentos en `PENDIENTE_REINTENTO` / latencia alta en clasificación GPT (429 Azure OpenAI)

**Síntomas:**
- Documentos terminan con `Estado = "PENDIENTE_REINTENTO"` y `EstadoCalidad = "ERROR"`
- `MensajeError = "Clasificación pospuesta: cuota de Azure OpenAI agotada (429). Reintentar más tarde."`
- Confianzas de clasificación a 0
- Latencias altas en `ClasificarActivity` o en ejecución de prompts bajo carga
- Prompts (enriquecimiento) devuelven `PromptResultado.Error` con prefijo `rate_limit_exhausted:` (no bloqueante, no escala el documento)

**Causas posibles:**
1. Rate limiting (429) de Azure OpenAI por cuota/TPM del deployment agotada
2. Picos de carga concurrente sobre el mismo endpoint/deployment (clasificación GPT y prompts comparten la misma cuota cuando apuntan al mismo recurso)
3. Circuit breaker abierto tras varios fallos consecutivos: el cooldown está activo y las llamadas se rechazan rápido sin reintentar

**Diagnóstico:**

1. **Revisar reintentos y apertura de circuito en AppInsights:**
   ```kusto
   customEvents
   | where name in ("AOAI.RateLimitRetry", "AOAI.CircuitOpen", "AOAI.CircuitRejected", "AOAI.CircuitClosed")
   | where timestamp > ago(6h)
   | project timestamp, name, circuitKey=tostring(customDimensions["circuitKey"]),
             attempt=tostring(customDimensions["attempt"]),
             delayMs=tostring(customDimensions["delayMs"]),
             statusCode=tostring(customDimensions["statusCode"])
   | order by timestamp desc
   ```
   Ver el catálogo completo de queries en [OBSERVABILIDAD_KQL.md](../observabilidad/OBSERVABILIDAD_KQL.md).

2. **Diferenciar el estado del documento:**
   - `PENDIENTE_REINTENTO` → cuota de Azure OpenAI agotada tras reintentos/cooldown; estado limpio y retriable, no es un fallo del documento
   - `NO_CLASIFICADO` → documento genuinamente no clasificable; no confundir con rate limit
   - `SIN_CONTENIDO_DOCUMENTO` → Document Intelligence respondió sin texto: el documento está vacío de verdad; no es un problema de clasificación ni de cuota. Si lo que falló fue la obtención del texto, el estado es `ERROR` o `PENDIENTE_REINTENTO` con `MensajeError` que empieza por `No se pudo obtener el texto del documento:` (ver el caso correspondiente más abajo)
   - `PAGINAS_EXCEDIDAS` → el documento supera `maxPages`; cierra con `EstadoCalidad = "REVISION"` y no extrae (ver [ESPECIFICACION_LIMITE_PAGINAS_DOCUMENTO.md](../especificaciones/ESPECIFICACION_LIMITE_PAGINAS_DOCUMENTO.md)); no es un fallo ni un 429
   - `EXTRACCION_INCOMPLETA` → falló Content Understanding, se usó el fallback y no se obtuvo ningún campo útil; `MensajeError` indica la razón del fallback
   - `DetalleEjecucion.Seguimiento.Estado = "PendienteReintento"` → estado de seguimiento que acompaña a `Resultado.Estado = "PENDIENTE_REINTENTO"`; la instancia sigue en `runtimeStatus = Completed`

3. **Revisar cuota y uso del deployment en Azure Portal:**
   - Azure OpenAI resource → deployment usado por clasificación/prompts → Metrics → comparar `Rate Limit Requests` / uso de TPM vs límite asignado

**Solución paso a paso:**

1. **El cliente reenvía la petición** de los documentos que recibieron `PENDIENTE_REINTENTO` cuando la cuota se haya recuperado: por 429 el estado va solo en la respuesta y no se persiste (AB#100178), así que no hay filas que reprocesar
2. **Revisar y, si procede, ampliar la cuota/TPM** del deployment de Azure OpenAI en Azure Portal (o repartir carga entre deployments)
3. **Ajustar los app settings `AzureOpenAIResilience__*`** (el host no carga `appsettings.json`; el pipeline no los fija, rigen los defaults de código: reintentos 3, umbral 5, apertura 45 s; ver manual de configuración): `MaxRetries`, `InitialRetryDelayMs`, `MaxRetryDelaySeconds`, `CircuitBreakerFailureThreshold`, `CircuitBreakerOpenSeconds`
4. **Rollback si es necesario:** `MaxRetries: 0` + `EnableCircuitBreaker: false` desactiva el reintento/circuito y vuelve al comportamiento anterior (sin estado retriable: el error del SDK ante 429 acaba como `Resultado.Estado = "ERROR"` con `runtimeStatus = Completed`, no como HTTP 429 ni como `Failed`)
5. Los prompts con `rate_limit_exhausted:` no requieren acción sobre el documento (degradado no bloqueante); revisar solo si el volumen es alto y afecta a la calidad del enriquecimiento

---

### CASO 8: Réplica de analizador CU a West Europe falla — `"has not granted the necessary permissions"`

**Síntomas:**

- Al replicar un analizador de Content Understanding de Sweden Central → West Europe con `scripts/deployment/copy-cu-analyzer.ps1` (cross-resource), el paso `:copy` falla con:
  ```
  NotFound / ModelNotFound: The resource '.../upe48-mm2avmdm-swedencentral' has not granted
  the necessary permissions for the source analyzer '<id>' to copy to the target resource.
  ```
- El paso `grantCopyAuthorization` responde `200` (parece OK) pero el copy falla igualmente.

**Causa (verificado 2026-07-17):**

- **La Copy API cross-resource NO funciona en este entorno.** El `grantCopyAuthorization` devuelve un cuerpo **sin el campo `source`** (stub), el `:copy` no valida la autorización, y el flujo con token (`:getCopyAuthorization`) da `404`.
- **No es (solo) permisos.** Se descartó por orden: casing del RG, propagación (reintentos), analizadores referenciados, permisos del usuario (tiene `Cognitive Services User` en ambos), e incluso tras **conceder `Cognitive Services User` a la identidad administrada del destino sobre el origen** (el requisito del *pull* cross-resource) el error persiste. Probable limitación de servicio con analizadores **project-scoped de Foundry**.

**Solución (método operativo):**

1. **Replicar reconstruyendo/reentrenando** en el destino, no copiando:
   ```powershell
   ./scripts/deployment/recreate-cu-analyzer.ps1 `
       -SourceAnalyzerId <id> -ResourceGroup SRBRGDOCSAIPROD -SyncDefaults
   ```
   Hace `PUT create-or-replace` en el destino y reentrena desde el blob de datos etiquetados (`knowledgeSources`).
2. **Prerrequisito:** la identidad administrada del destino (`srbaisrv-westeurope`) necesita **`Storage Blob Data Reader`** sobre `srbstgproapppdocai` (ya concedido). Si el build acaba en `failed`, revisar ese rol.
3. **Validar** el analizador reconstruido con documentos de prueba antes de repuntar `modelKey` en `ModeloConfigs`: es equivalente funcional, no un snapshot bit a bit.
4. Si se necesita el snapshot exacto vía Copy API, **abrir caso de soporte Azure** con la evidencia (grant sin `source`, `:getCopyAuthorization` → 404).

> Detalle completo: `docs/guias/GUIA_EXTRACCION_AZURE_CONTENT_UNDERSTANDING.md` §12 (aviso al inicio + §12.2b).

---

### Caso: ejecución en `SIN_CONTENIDO_DOCUMENTO`

**Síntoma:** el documento cierra en `SIN_CONTENIDO_DOCUMENTO`, sin `Resumen` ni `ResultadoPrompt`, con la actividad `Prompt` (o `Clasificar`) en `Failed`.

**Qué significa:** se pidió una clasificación GPT, un prompt o un resumen y Document Intelligence Layout **respondió sin texto**: el documento no tiene contenido legible (escaneado sin OCR, página en blanco, imagen sin texto). **Es un fallo deliberado**: antes de existir esta guarda se llamaba al modelo con el contenido vacío y respondía cosas como *"No has incluido el documento"*, que se persistían como resumen válido con confianza 1.0.

Desde AB#100880 este estado **se reserva al documento vacío de verdad**. Si lo que falló fue la obtención del texto (timeout o error HTTP de Document Intelligence, formato rechazado, ejecución sin blob ni base64) la ejecución cierra en `ERROR` o `PENDIENTE_REINTENTO`: ver el caso siguiente.

**Diagnóstico:**

1. Comprobar `detalleEjecucion.markdownGenerado = false` y que la traza del resolutor no registra ningún fallo de layout:
   ```kql
   traces
   | where operation_Id == "<operationId>"
   | where message has "Layout fallo para" or message has "Sin BlobPath ni base64"
   ```
   Si aparece alguna de esas trazas, el estado debería haber sido `ERROR` o `PENDIENTE_REINTENTO`; revisar la versión desplegada.
2. Abrir el documento: si es un escaneado sin capa de texto, una página en blanco o una imagen, el estado es correcto y la acción es del remitente (reenviar con OCR o un documento legible).

**Qué NO es:** no es un problema de clasificación (`NO_CLASIFICADO`), ni de cuota de Azure OpenAI (`PENDIENTE_REINTENTO` por 429), ni de infraestructura de Document Intelligence (eso cierra en `ERROR` o `PENDIENTE_REINTENTO` con el motivo). El modelo ni siquiera llegó a invocarse.

### Caso: ejecución en `ERROR` o `PENDIENTE_REINTENTO` con "No se pudo obtener el texto del documento"

**Síntoma:** `Resultado.Estado` es `ERROR` o `PENDIENTE_REINTENTO`, `MensajeError` empieza por `No se pudo obtener el texto del documento:` y sigue con el motivo, el código HTTP si lo hubo y el tipo de excepción. `detalleEjecucion.clasificacion.fallbackRazon` (ruta de clasificación) o `detalleEjecucion.prompt.error` (ruta de prompt) llevan el mismo texto. La ejecución está persistida y visible en el Monitor.

**Qué significa:** el documento probablemente **sí tiene contenido**; lo que falló es la obtención del texto vía Document Intelligence Layout. Hasta AB#100880 estos casos cerraban en `SIN_CONTENIDO_DOCUMENTO` y el operador descartaba el documento o reclamaba al remitente. Casos reales: timeout de layout a los 120 s con un PDF de 123 páginas (DEV, 27/08), `400 InvalidContent` *"Could not download the file from the given URL"* (DEV, agosto), `401 PermissionDenied` del DI (DEV, julio; histórico hasta el 2026-09-22, cuando DEV pasó a resolver su propio DI por alias), reciclado del worker durante el layout.

**Acción por motivo:**

| Motivo en `MensajeError` | Estado | Acción |
|---|---|---|
| `LayoutTimeout` | `PENDIENTE_REINTENTO` | Reintentar más tarde. Si se repite con documentos grandes, subir `TimeoutSeconds` del modelo de layout en `ModeloConfigs` |
| `LayoutError (HTTP 429)` o `(HTTP 5xx)` | `PENDIENTE_REINTENTO` | Reintentar más tarde; revisar la salud y cuota del recurso de Document Intelligence |
| `LayoutError (HTTP 400)` con `InvalidContent` | `ERROR` | DI no pudo descargar el blob (SAS, red, Private Link) o el contenido está corrupto: ver runbook de incidentes, caso 5 |
| `LayoutError (HTTP 401)` o `(HTTP 403)` | `ERROR` | Credenciales o rol del recurso de DI; revisar `ModeloConfigs` del entorno y el endpoint efectivo (histórico: hasta el 2026-09-22 el layout de dev apuntaba al DI de PRO; ahora cada entorno resuelve su DI por alias) |
| `LayoutError (InternalServerError)`, `(ServiceUnavailable)`, `(Timeout)`, `(TooManyRequests)` o `(canceled)` | `PENDIENTE_REINTENTO` | DI devolvió el análisis en `failed` o `canceled` por un fallo suyo y el proveedor agotó sus reintentos (`DocumentIntelligence__LayoutReintentosFailed`, AB#100950): reintentar más tarde; si se repite, revisar la salud del recurso de DI |
| `LayoutError (<otro código>)`, p. ej. `(InvalidContent)` en un análisis `failed` | `ERROR` | El documento no se puede analizar: no se reintenta; revisar el contenido |
| `LayoutError` sin código | `ERROR` | Excepción no HTTP (DNS, configuración del modelo de layout): el tipo de excepción va en el mensaje |
| `FormatoNoSoportado` | `ERROR` | DI rechaza el formato (HTTP 415): convertir el documento a un formato soportado |
| `SinFuente` | `ERROR` | La ejecución no tenía `blobPath` ni base64: revisar la subida a blob y la petición |

**Traza:**
```kql
traces
| where timestamp > ago(24h)
| where message has "Layout fallo para" or message has "Clasificacion abortada sin texto" or message has "Prompt abortado por falta de contenido"
| project timestamp, operation_Id, message
| order by timestamp desc
```

**Reintento:** la ejecución se persistió con el estado de fallo; para reprocesar, reenviar la misma petición (el markdown ya persistido de una ejecución anterior, si lo hubiera, se reutiliza antes de volver a llamar a layout).

### Caso: el coste de IA sale a cero o incompleto

**Síntoma:** la salida trae `detalleEjecucion.costes` con `costeTotalEur` a cero, o con `tarifasCompletas` en falso y modelos listados en `modelosSinTarifa`. En el Admin, la sección `/costes` muestra ejecuciones sin importe.

**Qué significa:** el cálculo no falla nunca una ejecución. Un coste ausente es un dato que falta, no un error de procesamiento. Las causas, por orden de probabilidad:

1. **Falta el catálogo de tarifas en ese entorno.** Es el caso más común tras un despliegue nuevo. Comprobar que existe la fila:
   ```sql
   SELECT ModelKey, LEN(ConfiguracionJson) AS Tamano, Activo
   FROM ModeloConfigs WHERE Tipo = 4;
   ```
   Si no devuelve nada, cargar `scripts/migrations/costes-ia/01-seed-tarifas-ia.sql` (la fila `Tipo = 4`, `tarifas.ia`, existe en DEV, PRE y PRO a 2026-11-23).
2. **El modelo consumido no está en el catálogo.** El propio bloque lo dice en `modelosSinTarifa`. Ocurre al dar de alta un deployment o un analyzer nuevo sin añadir su línea de precio. La tarifa se resuelve por **modelo físico** (nombre de deployment, analyzer, classifier o `prebuilt-layout`), no por la fila de configuración que lo invoca.
3. **La tarifa existe pero su fecha de vigencia es posterior a la ejecución.** Cada línea lleva `vigenteDesde`; una ejecución se tarifa con lo que se facturaba entonces. Si se dio de alta el precio hoy, las ejecuciones de ayer siguen sin tarifa. Es el comportamiento correcto: añadir una línea con vigencia anterior si se quiere cubrirlas.
4. **Caché del catálogo.** Se recarga cada cinco minutos. Tras editar las tarifas hay que esperar antes de dar por malo el resultado.
5. **La ejecución no consumió IA.** Una reutilización por duplicado llega a cero, marcada con `reutilizadaPorDuplicado`, y el coste de la ejecución original va aparte. Una clasificación resuelta por reglas del clasificador híbrido tampoco gasta IA. Ninguno de los dos es un fallo.
6. **JSON del catálogo inválido.** El cargador es tolerante: ante un JSON que no parsea deja el catálogo vacío en silencio, sin romper nada. Un catálogo entero sin efecto, con la fila presente en base de datos, apunta aquí. Validar el JSON antes de guardarlo desde el Admin.

**Verificación:** `pwsh .\scripts\testing\test-costes-ia.ps1 -Environment <env>` comprueba de una pasada el cálculo, las tarifas completas, el cuadre del desglose y la visibilidad condicionada al parámetro.

**Qué NO es:** que la suma de un entorno no cuadre con la factura de su grupo de recursos no es un defecto. Desde septiembre de 2026 cada entorno factura su propia cuenta de IA (`srbaisrv01<env>docai`, `srbaisrv02<env>docai`, `srbdi<env>docai`; PRO por alias desde el 2026-10-08), así que el aviso anterior sobre «la misma cuenta de IA de producción» queda superado; las diferencias con la factura suelen venir de consumo sin medir o de tarifas desactualizadas (la causa concreta se determina caso a caso contra la factura; no se ha hecho en la revisión). Ver [MANUAL_COSTES_IA.md](../manuales/MANUAL_COSTES_IA.md).

### Caso: el AssetResolver falla en todas las llamadas o su health da `Timeout`

**Síntoma:** el healthcheck de las Functions marca `assetResolver: Timeout`, o todas las llamadas al AssetResolver fallan y su log muestra un error de cadena de conexión del tipo `Keyword not supported: '...;trustservercertificate'`.

**Qué comprobar,** por este orden (visto en PRE el 2026-12-10 al corregir AB#100906):

1. **Contraseña con `;` en la cadena de conexión.** El Web App lee la cadena de `ConnectionStrings__AssetResolverDb`, que es una referencia a Key Vault al secreto `user-ods-dwh` (el pipeline `deploy-assetresolver.yml` la fija en cada despliegue; repuntarla a mano a otro secreto no dura). Si la contraseña contiene `;`, tiene que ir entre comillas simples dentro del secreto (`Password='abc;def'`). Sin comillas, el `;` corta el valor y el resto se interpreta como una clave más, de ahí el `Keyword not supported`.
2. **Referencia a Key Vault sin refrescar.** Tras crear o cambiar el secreto, el Web App sigue con el valor anterior hasta que se refrescan sus referencias. Se fuerza con un `POST` de ARM sobre el Web App a `config/configreferences/appsettings/refresh` y se comprueba que la referencia queda en `status=Resolved` con un `GET` a `config/configreferences/appsettings`.
3. **Arranque lento tras reiniciar.** Con `alwaysOn=false` el Web App tarda unos 6 minutos en atender después de un reinicio o de un cambio de app settings, y entretanto el health devuelve `Timeout`. Esperar ese tiempo antes de dar el cambio por fallido.

**Verificación:** una llamada real a través de las Functions del entorno (el paso S3 del smoke post-despliegue llama a `GetAAIIInfo`). Desde un puesto local el Web App de PRE no responde (timeout), así que probarlo directamente desde fuera de la red no sirve como diagnóstico.

---

## 3. Debugging Profundo

### 3.1 Seguimiento de logs en Application Insights

**¿Dónde buscar traces?**

1. **Por Orchestration Instance ID:**
   ```kusto
   traces
   | where operation_Id == "instance-id-aqui"
   | order by timestamp asc
   | project timestamp, message, severityLevel, operation_Name
   ```

2. **Por Documento:**
   ```kusto
   traces
   | where customDimensions["DocumentName"] == "documento.pdf"
   | order by timestamp asc
   ```

3. **Por Tipología:**
   ```kusto
   traces
   | where customDimensions["Tipologia"] == "nota-simple"
   | where timestamp > ago(24h)
   | summarize Count=count(), Errors=countif(severityLevel >= 3) by operation_Name
   ```

4. **Por categoría del código propio (`DocumentIA.*`):** la categoría del worker va en `customDimensions.CategoryName` (no en `Category`, que solo rellena el host), y los avisos registrados con excepción están en `exceptions`, no en `traces` (AB#101246).
   ```kusto
   union traces, exceptions
   | where timestamp > ago(1h)
   | where tostring(customDimensions.CategoryName) startswith "DocumentIA"
   | extend mensaje = iff(itemType == "exception", tostring(customDimensions.FormattedMessage), message)
   | project timestamp, itemType, severityLevel, tostring(customDimensions.CategoryName), mensaje
   | order by timestamp desc
   ```
   Desde AB#101246 las categorías `DocumentIA.*` llegan desde `Information`; el resto del worker, desde `Warning`. Detalle en [MONITOREO_ALERTAS_REAL.md](../observabilidad/MONITOREO_ALERTAS_REAL.md), «Worker aislado (Program.cs)».

**Filtrar por severity:**
- Level 0-1: Verbose/Info (ruido, ignorar normalmente)
- Level 2: Warning (revisar si hay patrón)
- Level 3+: Error (crítico, investigar)

### 3.2 customStatus & Timeline

El orquestador publica `customStatus` en tiempo real. Estructura:

```json
{
  "version": "1.0",
  "estado": "Running",
  "actividadActual": "ClasificarActivity",
  "actividadesTotales": 8,  // ejemplo ilustrativo: el orquestador invoca 21 activities
  "actividadesCompletadas": ["ObtenerMetadatosGDC", "VerificarDuplicado"],
  "duracionTotalMs": 5234,
  "actividades": [
    {
      "nombre": "Clasificar",
      "estado": "Running",
      "duracionMs": 3100,
      "mensaje": null,
      "fallbackActivado": false
    },
    {
      "nombre": "Extraer",
      "estado": "Pending",
      "duracionMs": 0,
      "mensaje": null,
      "fallbackActivado": false
    }
  ],
  "mensaje": null
}
```

**Cómo leerlo:**
1. `estado = "Running"` → Pipeline en marcha
2. `actividadActual` → Activity actual (debería avanzar cada 30s)
3. Si `duracionMs` > timeout esperado de activity → investigar

### 3.3 Local Debugging

**Setup inicial:**

```powershell
# Activar virtual environment Python (para tests)
& .\.venv\Scripts\Activate.ps1

# Instalar Azure Functions Core Tools
npm install -g azure-functions-core-tools@4

# Activar Azurite (local storage) en otra terminal
azurite --silent --location .\__blobstorage__

# En la primera terminal, arrancar Functions
cd src/backend/DocumentIA.Functions
func start --build

# En tercera terminal, ejecutar smoke tests
.\tests\api-tests\test-ingest-notasimple1-4-classify.ps1 -HostUrl "http://localhost:7071"
```

**Breakpoints en VS Code:**

1. Abrir `.vscode/launch.json`
2. Verificar que esté la configuración de Functions:
   ```json
   {
     "name": "Attach to Functions",
     "type": "coreclr",
     "request": "attach",
     "processId": "${command:pickProcess}",
     "preLaunchTask": "func: host start",
     "postDebugTask": "func: host stop"
   }
   ```
3. Presionar F5 o `Debug → Start Debugging`
4. Poner breakpoints en activity functions (ej., `ClasificarActivity.cs`)

**Mock servers locales:**

```powershell
# Arrancar mock servers (REST/SOAP para plugins)
cd scripts\Mock\ Servers
.\start-mock-servers.ps1

# En otra terminal, test
curl http://localhost:8080/

# Parar
.\stop-mock-servers.ps1
```

### 3.4 Performance Profiling

**Identificar cuellos de botella:**

```kusto
customMetrics
| where timestamp > ago(24h)
| where name in ("CU.PrepareMs", "CU.LimiterWaitMs", "CU.AnalysisMs", "CU.ParseMs")
| extend tipologia = tostring(customDimensions["Tipologia"])
| summarize
    p50=percentile(value, 50),
    p95=percentile(value, 95),
    p99=percentile(value, 99)
  by name, tipologia
| order by p99 desc
```

**Si `LimiterWaitMs` es alto:** Backpressure, aumentar `MaxConcurrentCalls`  
**Si `AnalysisMs` es alto:** Azure CU lento, revisar payload o cuota  
**Si `ParseMs` es alto:** Parsing de resultado lento (raro, revisar documento)

---

## 4. Herramientas de Diagnóstico

### 4.1 KQL Queries (guardadas en Log Analytics)

**Q1: Últimas ejecuciones fallidas (últimas 24h)**
```kusto
// ClassificationFailed no existe; el evento real es DocumentProcessed
customEvents
| where name == "DocumentProcessed"
| where timestamp > ago(24h)
| where customDimensions["EstadoFinal"] in ("ERROR", "Error", "Fallido")
| project timestamp, Documento=customDimensions["NombreDocumento"],
          Tipologia=customDimensions["Tipologia"],
          EjecucionGuid=customDimensions["EjecucionGuid"]
| order by timestamp desc
| take 50
```

**Q2: Ejecuciones por tipología y estado final (7 días)**
```kusto
// DocumentProcessed es un evento sin valor de confianza; la confianza media se consulta en SQL (DocumentoEjecuciones.ConfianzaGlobal)
customEvents
| where name == "DocumentProcessed"
| where timestamp > ago(7d)
| summarize Total=count() by tipologia=tostring(customDimensions["Tipologia"]), estado=tostring(customDimensions["EstadoFinal"])
| order by Total desc
```

**Q3: Duración por fase (últimas 24h)**
```kusto
// No hay métricas Activity.*; las fases son DocumentIA.Duracion.{Total|Clasificacion|Extraccion|Validacion|GDC|Integracion|Persistencia}
customMetrics
| where name startswith "DocumentIA.Duracion."
| where timestamp > ago(24h)
| extend activity=replace_regex(name, @"DocumentIA\.Duracion\.", "")
| summarize
    Llamadas=count(),
    DuracionPromedio=avg(value),
    P95=percentile(value, 95),
    Max=max(value)
  by activity
| order by P95 desc
```

**Q4: Errores transitorios por proveedor (últimas 6h)**
```kusto
// Las dimensiones Provider/ErrorCode no existen; se usan los eventos reales de CU y de Azure OpenAI
customEvents
| where name in ("CU.TransientError", "AOAI.RateLimitRetry")
| where timestamp > ago(6h)
| summarize ErrorCount=count() by name, statusCode=tostring(customDimensions["statusCode"])
| order by ErrorCount desc
```

**Q5: Circuit breaker eventos (CU)**
```kusto
customEvents
| where name in ("CU.CircuitOpen", "CU.CircuitClosed", "CU.CircuitFailover")
| where timestamp > ago(24h)
| project timestamp, name, ModelKey=customDimensions["modelKey"], Razon=customDimensions["reason"]   // en los eventos CU las claves van en minúscula
| order by timestamp desc
```

### 4.2 PowerShell Scripts de Health Check

**check-service-health.ps1** (bloque ilustrativo: no existe como fichero en `scripts/`; con identidad administrada preferir `--auth-mode login` en vez de leer claves de Storage):
```powershell
param(
    [string]$ResourceGroup = "SRBRGDOCSAIPROD",
    [string]$FunctionApp = "srbappprodocai",
    [string]$ApiUrl = "https://srbappprodocai.azurewebsites.net"
)

Write-Host "`n=== DocumentIA Health Check ===" -ForegroundColor Cyan

# 1. Function App status
Write-Host "`n[1/5] Function App status..." -ForegroundColor Yellow
$funcStatus = az functionapp show -g $ResourceGroup -n $FunctionApp --query "state" -o tsv
Write-Host "State: $funcStatus" -ForegroundColor $(if ($funcStatus -eq "Running") { "Green" } else { "Red" })

# 2. HTTP endpoint
Write-Host "`n[2/5] HTTP endpoint..." -ForegroundColor Yellow
try {
    $health = Invoke-RestMethod -Method POST -Uri "$ApiUrl/api/healthcheck" -ErrorAction Stop
    Write-Host "✓ API responding" -ForegroundColor Green
} catch {
    Write-Host "✗ API not responding: $($_.Exception.Message)" -ForegroundColor Red
}

# 3. Database connectivity
Write-Host "`n[3/5] Database connectivity..." -ForegroundColor Yellow
$sqlServer = az sql server show -g $ResourceGroup --query "fullyQualifiedDomainName" -o tsv
Write-Host "Testing $sqlServer..."
$connTest = Test-NetConnection -ComputerName $sqlServer -Port 1433 -InformationLevel Quiet
Write-Host "Port 1433: $(if ($connTest) { 'Open' } else { 'Closed' })" -ForegroundColor $(if ($connTest) { "Green" } else { "Red" })

# 4. Storage connectivity
Write-Host "`n[4/5] Storage connectivity..." -ForegroundColor Yellow
$storageAccount = "srbstgprodocai"
$storageKey = az storage account keys list -g $ResourceGroup -n $storageAccount --query "[0].value" -o tsv
$context = New-AzStorageContext -StorageAccountName $storageAccount -StorageAccountKey $storageKey
$containers = Get-AzStorageContainer -Context $context -ErrorAction SilentlyContinue
Write-Host "Containers found: $($containers.Count)" -ForegroundColor Green

# 5. AppInsights
Write-Host "`n[5/5] Application Insights..." -ForegroundColor Yellow
$appInsights = az monitor app-insights component show -g $ResourceGroup -n "srbappiprodocai" --query "appId" -o tsv
Write-Host "AppId: $appInsights" -ForegroundColor Green

Write-Host "`n=== Check Complete ===" -ForegroundColor Cyan
```

### 4.3 REST Client Testing

**health.http:**
```http
POST https://srbappprodocai.azurewebsites.net/api/healthcheck

###

GET https://srbappprodocai.azurewebsites.net/runtime/webhooks/durableTask/instances/{{orchestrationId}}
x-functions-key: {{functionKey}}

###

POST https://srbappprodocai.azurewebsites.net/api/IngestDocument
x-functions-key: {{functionKey}}
Content-Type: application/json

{
  "documento": {
    "name": "test.pdf",
    "content": {
      "base64": "JVBERi0xLjQKJeLj..."
    }
  },
  "instrucciones": {
    "classification": {
      "umbral": 0.6
    }
  }
}
```

---

## 5. Escalation Path

| Issue Type | Responsable | Tickets/Logs a Adjuntar | SLA |
|---|---|---|---|
| **HTTP 5xx / Function crash** | Dev Backend | - Exceptions en AppInsights traces<br>- Orchestration Instance ID<br>- Documento (Base64 si < 1MB) | 1h |
| **Timeout > 10 min** | Dev Backend + CU Team | - customStatus timeline<br>- Logs de activity<br>- Métricas CU (P95 ms) | 4h |
| **Rate limiting CU (429)** | CU Team / Azure Support | - Timestamp de error<br>- Cuota actual vs límite<br>- Pattern de requests | 2h |
| **Rate limiting Azure OpenAI (429) / `PENDIENTE_REINTENTO`** | Dev Backend / Azure Support | - Eventos `AOAI.RateLimitRetry` / `AOAI.CircuitOpen`<br>- `circuitKey` afectado<br>- Cuota/TPM del deployment | 2h |
| **Storage / Blob access denied** | Infra / RBAC | - Error exact + timestamp<br>- Logs Azure Storage<br>- Role assignments | 2h |
| **SQL connection timeout** | Database Admin | - SQL logs<br>- Connection pool stats<br>- DTU / CPU usage | 4h |
| **Documento duplicado por error** | Dev Backend | - Documento<br>- SHA256<br>- BD audit trail | Normal |
| **Baja confianza sistemática** | ML / Classification | - Muestras de tipología<br>- Historial de confianzas<br>- Configuración de umbral | 1 día |
| **Plugin falla** | Plugin Owner | - Logs del plugin<br>- Requests/responses<br>- Configuración de retry | 4h |

**Logs obligatorios en ticket:**
- Operation ID / Instance ID
- Timestamp exact (UTC)
- Nombre de documento
- Tipología
- Error message / exception
- KQL query utilizada

---

## 6. FAQ — Preguntas Comunes

**¿Cómo veo el resultado de un documento ya procesado?**
```powershell
# Opción 1: Por instance ID
$instanceId = "..."
$statusUri = "https://func-app.azurewebsites.net/runtime/webhooks/durableTask/instances/$instanceId"
$status = Invoke-RestMethod -Uri $statusUri -Method Get -Headers @{"x-functions-key"="key"}
$status.output | ConvertTo-Json

# Opción 2: Desde BD
SELECT e.DocumentoId, d.SHA256, e.ContratoSalidaCompletoJson FROM DocumentoEjecuciones e JOIN Documentos d ON d.Id = e.DocumentoId WHERE d.SHA256='...'
```

**¿Cómo fuerzo reprocesamiento?**
```json
{
  "instrucciones": {
    "forceReprocess": true,
    "classification": { "umbral": 0.5 }
  }
}
```

**¿Cuál es el timeout máximo?**
- Activity individual: sin timeout propio: `host.json` no fija `functionTimeout` (rige el del plan Premium, 30 min por defecto) y en el orquestador solo consta `GdcActivityTimeoutSeconds = 120` (comprobado el 2026-11-23)
- Orchestration total: ~7 días (limit Durable Functions)
- SubirGDC: 120 s de activity; `GDC__TimeoutSeconds=60` en el pipeline
- CU hard timeout: 90 s (pipeline; default de código 300 s)

**¿Cómo veo si CU circuit breaker está abierto?**
```kusto
customEvents
| where name == "CU.CircuitOpen"
| where timestamp > ago(1h)
| extend modelKey=tostring(customDimensions["modelKey"]), reason=tostring(customDimensions["reason"])
| distinct modelKey, reason
```

**¿Cómo aumento concurrent requests?**
```powershell
az functionapp config appsettings set \
  --resource-group SRBRGDOCSAIPROD \
  --name srbappprodocai \
  --settings \
    "Extraction__AzureContentUnderstanding__MaxConcurrentCalls=8" \
    "Extraction__AzureContentUnderstanding__InitialRetryDelayMs=1000"
```
> El pipeline restablece estos valores (4 y 500) en el siguiente despliegue.

**¿Cómo me entero de un outage?**
- Status Page de Azure (https://status.azure.com)
- Alerts en Portal de SQL / CU / OpenAI
- Durable Monitor: ver si hay instancias terminadas sin razón

---

## 7. Referencias

| Documento | Contenido |
|---|---|
| [01_ARQUITECTURA_SISTEMA.md](../01_ARQUITECTURA_SISTEMA.md) | Diagrama de despliegue, componentes principales |
| [03_DISENO_TECNICO_DETALLADO.md](../03_DISENO_TECNICO_DETALLADO.md) | Configuración detallada, endpoints |
| [05_MANUAL_USO_CONFIGURACION.md](../05_MANUAL_USO_CONFIGURACION.md) | App settings, secretos, tipologías |
| [especificaciones/CONFIANZA_AGREGADA.md](../referencias/CONFIANZA_AGREGADA.md) | Cálculo de confianza, umbrales |
| [manuales/MANUAL_COSTES_IA.md](../manuales/MANUAL_COSTES_IA.md) | Coste de IA: qué se mide, catálogo de tarifas, sección de Admin |
| [observabilidad/CU_RENDIMIENTO_INSIGHTS.md](../observabilidad/CU_RENDIMIENTO_INSIGHTS.md) | KQL queries para CU performance |

---

**Historial de cambios:**

| Fecha | Cambio |
|---|---|
| 2026-06-10 | Versión inicial con 6 casos, KQL queries, scripts PowerShell |
| 2026-07-13 | Añadido CASO 7: rate limiting (429) de Azure OpenAI en clasificación GPT/prompts y estado `PENDIENTE_REINTENTO` |
| 2026-09-07 | Añadido el caso de coste de IA a cero o incompleto (catálogo de tarifas, vigencia, caché) |
| 2026-10-06 | Corregido el árbol de diagnóstico por `runtimeStatus` (los fallos de activity acaban en `Completed` + `ERROR`); añadidos `PAGINAS_EXCEDIDAS`, `EXTRACCION_INCOMPLETA` y `PendienteReintento`; aclarado el rollback de `MaxRetries: 0` |
| 2026-10-07 | AB#100880: `SIN_CONTENIDO_DOCUMENTO` reservado al documento vacío de verdad; nuevo caso para `ERROR` / `PENDIENTE_REINTENTO` con "No se pudo obtener el texto del documento" y acción por motivo |
| 2026-11-22 | AB#101447: revisión contra código y pipelines (eventos, métricas, SQL, settings heredados sin efecto, `PENDIENTE_REINTENTO` por 429 no persistido, IA por entorno) |
