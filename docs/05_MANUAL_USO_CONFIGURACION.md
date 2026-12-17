# 5. Manual de Uso y Configuracion — DocumentIA

> Última revisión: 2026-11-25 (AB#101450, retirada de la referencia a `GptFallback:Enabled` en preguntas frecuentes; AB#101553, validación TLS del GDC contra la CA de SAREB; verificada en DEV el 2026-11-25; PRE y PRO con la siguiente release). Revisiones previas: 2026-11-22 (AB#101447, contraste con `ContratoEntrada`, `TipologiaValidationConfig`, `TipologiaConfigLoader`, `ClassificationLevelResolver`, los proveedores y `azure-pipelines.yml`)  
> Actualización anterior: 2026-06-05  
> Proyecto: AI DocClassExt — SAREB  
> **Reparto con otros documentos:** este manual manda en contrato de uso, `ConfiguracionJson`, modelos y alias de IA y retención; [MANUAL_CONFIGURACION.md](manuales/MANUAL_CONFIGURACION.md) manda en app settings por entorno; [FUENTE_VERDAD_CONFIGURACION.md](referencias/FUENTE_VERDAD_CONFIGURACION.md) fija qué manda entre BD y seeds. **Modelo generativo por entorno:** DEV usa `gpt-5.6-luna` desde el 2026-11-20 (ADR-004); PRE y PRO siguen con el deployment `gpt-4o-mini` (modelo gpt-4.1-mini) hasta la siguiente release. Los ejemplos con `gpt-4o-mini` describen PRE y PRO.  
> **Nota:** Versión v1.4+ con ConfiguracionJson refactorizado. 
> - Los cambios de v1.4-v1.5 (retirada de `PromptGPT`) se describen en la guía histórica `12_MIGRACION_PROMPTGPT_V1_4.md` de `docs/auxiliares/`, carpeta no versionada.
> - **Fase 3.1 (2026-06-05):** 4 columnas legacy retiradas. `ConfiguracionJson` es la única fuente de verdad.

> Alcance de este manual:
> - Parte A (usuario final): guia practica de uso, no tecnica.
> - Parte B (equipo tecnico): APIs, contratos y configuracion.
> 
> Si solo necesitas usar DocumentIA en tu operativa diaria, lee la Parte A.
> Para infraestructura y despliegue, ver `docs/infraestructura/INFRAESTRUCTURA_REAL_DESPLEGADA.md` y `docs/procedimientos/RELEASE_MANAGEMENT.md`.
> Para contrato HTTP detallado, ver `docs/contratos/CONTRATO_API_HTTP.md`.

---

## Parte A — Guia de uso para usuario final (no tecnico)

### A.1 Que es DocumentIA

DocumentIA es una herramienta que analiza documentos (normalmente PDF), identifica su tipologia y devuelve los datos clave de forma estructurada.

En terminos sencillos:
- Tu subes un documento.
- El sistema lo procesa automaticamente.
- Recibes un resultado con estado, nivel de confianza y campos extraidos.

### A.2 Para que te sirve en el dia a dia

- Reducir tareas manuales de lectura y copia de datos.
- Estandarizar como se registran documentos.
- Detectar rapidamente casos que necesitan revision humana.

### A.3 Antes de empezar

Confirma con tu responsable funcional:
- Que tipo de documentos puedes cargar.
- Desde que canal debes operar (aplicacion web, escritorio o integracion interna habilitada para tu area).
- Quien revisa incidencias cuando un documento queda en estado de error o revision.

### A.4 Flujo de uso recomendado

1. Preparar el documento
2. Cargar el documento
3. Esperar resultado
4. Revisar estado y confianza
5. Confirmar o escalar segun el caso

### A.5 Paso a paso

#### Paso 1: Preparar el archivo

Recomendaciones:
- Usa PDF legibles y completos.
- Evita escaneos borrosos, girados o cortados.
- Si el documento tiene muchas paginas, comprueba que todas pertenecen al mismo expediente.

#### Paso 2: Cargar el documento

Accion esperada:
- Selecciona el archivo en el canal habilitado.
- Inicia el procesamiento.

Buenas practicas:
- Carga un documento por operacion (salvo que tu procedimiento interno indique lo contrario).
- Usa nombres de archivo claros para facilitar trazabilidad.

#### Paso 3: Seguir el procesamiento

El procesamiento es asincrono. Eso significa que no termina al instante.

Durante este paso puedes ver estados intermedios como:
- Pendiente
- En proceso

Al finalizar, veras un estado final.

#### Paso 4: Interpretar el estado final

Estados habituales y accion recomendada:

| Estado | Que significa | Que hacer |
|---|---|---|
| `OK` | Documento procesado correctamente | Continuar flujo normal |
| `VALIDACION_CON_ERRORES` | Se extrajeron datos pero hay inconsistencias | Revisar campos marcados y corregir/confirmar |
| `BAJA_CONFIANZA_CLASIFICACION` | El sistema no reconoce bien el tipo de documento. También se da cuando solo identifica la familia (TDN1) o el documento queda como Desconocido y la confianza no llega al umbral | Revisar manualmente y, si procede, reenviar. En el caso de familia o Desconocido, reenviar con `forceReprocess = true`, porque si no se devuelve el mismo resultado |
| `DUPLICADO` | Solo con `Dedup__ModoEstricto = false`: el documento ya habia sido procesado y no hay ningun resultado anterior reutilizable (en modo estricto, el defecto, se procesa) | Usar resultado existente o seguir criterio de negocio |
| _(estado de la ejecucion anterior, normalmente `OK`)_ con `reutilizadaPorDuplicado = true` | El documento ya se habia procesado y se devuelve aquel resultado tal cual, sin volver a analizarlo. La respuesta indica en `mensajeReutilizacion` que se ha reutilizado | Tratarlo como el resultado original. Si se necesita reanalizar (por ejemplo, tras un cambio de configuracion), reenviar con `forceReprocess = true` |
| `SIN_CONTENIDO_DOCUMENTO` | El documento no tiene texto legible: el servicio de lectura respondio sin contenido | Comprobar si es un escaneado sin OCR o una pagina en blanco y pedir un documento legible. Si lo que fallo fue la lectura, el estado es `ERROR` o `PENDIENTE_REINTENTO` con `No se pudo obtener el texto del documento: <motivo>` |
| `ERROR` | El procesamiento no pudo completarse | Reintentar enviando el mismo documento: desde AB#100956 un reintento no reutiliza una ejecución en error y reprocesa (en versiones anteriores hacía falta `forceReprocess = true`). Si persiste, escalar a soporte |

#### Paso 5: Revisar confianza del resultado

DocumentIA informa un nivel de calidad global:

| EstadoCalidad | Significado operativo |
|---|---|
| `OK` | Resultado fiable para operativa normal |
| `REVISION` | Requiere validacion humana antes de cerrar |
| `ERROR` | No usar sin revision completa |

Regla simple para usuario:
- Si ves `OK`, continua.
- Si ves `REVISION`, valida campos criticos.
- Si ves `ERROR`, no cierres el caso sin soporte/revision.

### A.6 Casos frecuentes

#### Caso 1: Documento correcto y completo
- Resultado esperado: `OK`.
- Accion: continuar el expediente.

#### Caso 2: Documento con mala calidad
- Posible resultado: `VALIDACION_CON_ERRORES` o `BAJA_CONFIANZA_CLASIFICACION`.
- Accion: solicitar documento mas legible o revisar manualmente.

#### Caso 3: Documento repetido
- Resultado: el de la primera vez que se proceso (normalmente `OK`), marcado con `reutilizadaPorDuplicado = true`. Solo llega `DUPLICADO` si no habia ningun resultado anterior que devolver.
- Accion: usar resultado previo segun norma interna. La peticion repetida queda registrada en el Monitor como "Reutilizada", asi que operacion puede ver cuantas veces se ha reenviado un mismo documento.

#### Caso 4: Falla de proceso
- Resultado: `ERROR`.
- Accion: reintentar una vez y escalar si se repite.

### A.7 Checklist rapido para usuario

Antes de enviar:
- [ ] El PDF se ve bien y no esta incompleto.
- [ ] Corresponde al expediente correcto.
- [ ] El nombre del archivo es identificable.

Despues de procesar:
- [ ] Revisado el estado final.
- [ ] Revisado el estado de calidad.
- [ ] Si aplica, validados campos clave de negocio.
- [ ] Si hubo error, registrado/escalado segun procedimiento interno.

### A.8 Buenas practicas operativas

- Prioriza calidad de origen: mejor escaneo, mejor resultado.
- Evita cargar varias veces el mismo documento sin necesidad.
- Usa siempre el canal oficial definido para tu area.
- Ante duda funcional, valida con el responsable de proceso.

### A.9 Cuando escalar a soporte

Escala incidencia cuando:
- Hay errores repetidos con documentos correctos.
- Aparecen clasificaciones claramente incorrectas de forma recurrente.
- No se obtiene resultado tras un tiempo razonable de espera.

Incluye en la incidencia:
- Fecha y hora aproximada.
- Nombre del archivo (sin datos sensibles adicionales).
- Estado recibido.
- Breve descripcion del problema.

---

## Parte B — Referencia tecnica (API y configuracion)

> Esta parte esta orientada a perfiles tecnicos (integracion, soporte, operaciones).

## 5.1 Guia de la API REST

### 5.1.1 Informacion General

| Atributo | Valor |
|----------|-------|
| **Base URL (local)** | `http://localhost:7071` |
| **Base URL (Azure)** | `https://srbappprodocai.azurewebsites.net` |
| **Autenticacion** | Function Key via header `x-functions-key` o query `?code=<key>` |
| **Content-Type** | `application/json` |
| **Flujo** | Asincrono: POST devuelve 202 + statusQueryUri. Polling hasta Completed. |

### 5.1.2 Procesamiento de Documento

#### Request

```powershell
# PowerShell — envio basico
$pdfBytes = [IO.File]::ReadAllBytes("C:\docs\nota_simple.pdf")
$base64 = [Convert]::ToBase64String($pdfBytes)

$body = @{
    documento = @{
        name = "nota_simple.pdf"
        content = @{ base64 = $base64 }
    }
    trazabilidad = @{
        correlationId = [guid]::NewGuid().ToString()
        submittedBy = "mi-sistema"
    }
} | ConvertTo-Json -Depth 5

$response = Invoke-RestMethod -Method POST `
    -Uri "http://localhost:7071/api/IngestDocument" `
    -ContentType "application/json" `
    -Body $body
```

```bash
# curl — envio basico
curl -X POST http://localhost:7071/api/IngestDocument \
  -H "Content-Type: application/json" \
  -d '{
    "documento": {
      "name": "nota_simple.pdf",
      "content": { "base64": "<BASE64_PDF>" }
    },
    "trazabilidad": {
      "correlationId": "a1b2c3d4-...",
      "submittedBy": "mi-sistema"
    }
  }'
```

#### Response 202

```json
{
  "instanceId": "abc123def456ghi789",
  "statusQueryUri": "http://localhost:7071/runtime/webhooks/durabletask/instances/abc123def456ghi789",
  "correlationId": "a1b2c3d4-..."
}
```

#### Polling

```powershell
# Polling hasta completado
do {
    Start-Sleep -Seconds 2
    $status = Invoke-RestMethod $response.statusQueryUri
    $actividad = $status.customStatus.actividadActual
    $completadas = ($status.customStatus.actividadesCompletadas -join ", ")
    Write-Host "[$($status.runtimeStatus)] Actividad: $actividad | Completadas: $completadas"
} while ($status.runtimeStatus -in @("Running", "Pending"))

$status.output | ConvertTo-Json -Depth 10
```

### 5.1.3 Envio con Opciones Avanzadas

```powershell
# Saltar clasificacion (tipologia conocida)
$body = @{
    instrucciones = @{
        expectedType = "nota-simple"
        skipDuplicateCheck = $false
        forceReprocess = $false
    }
    documento = @{ name = "nota.pdf"; content = @{ base64 = $base64 } }
    trazabilidad = @{ submittedBy = "batch" }
} | ConvertTo-Json -Depth 5

# Forzar reproceso de documento duplicado
$body = @{
    instrucciones = @{ forceReprocess = $true }
    documento = @{ name = "nota.pdf"; content = @{ base64 = $base64 } }
} | ConvertTo-Json -Depth 5

# Omitir subida a GDC
$body = @{
    instrucciones = @{ skipGDCUpload = $true }
    documento = @{ name = "nota.pdf"; content = @{ base64 = $base64 } }
} | ConvertTo-Json -Depth 5

# ClassificationOnly (sin integrar por defecto)
$body = @{
  instrucciones = @{
    classificationOnly = $true
    maxPagesForClassificationOnly = 5
  }
  documento = @{ name = "nota.pdf"; content = @{ base64 = $base64 } }
  trazabilidad = @{ submittedBy = "batch"; idActivo = "ACTIVO-001" }
} | ConvertTo-Json -Depth 5

# Forzar procesado aunque el documento supere el límite de páginas configurado
# ⚠️  El llamador es responsable del coste adicional. Se registra traza de auditoría.
$body = @{
  instrucciones = @{
    forzarProcesadoSinLimitePaginas = $true
  }
  documento = @{ name = "contrato-largo.pdf"; content = @{ base64 = $base64 } }
  trazabilidad = @{ submittedBy = "admin"; motivo = "excepcion-aprobada" }
} | ConvertTo-Json -Depth 5

# Forzar resumen por defecto aunque el flujo DI/CU no necesite GPT
$body = @{
  instrucciones = @{
    forzarResumenPorDefecto = $true
  }
  documento = @{ name = "nota.pdf"; content = @{ base64 = $base64 } }
  trazabilidad = @{ submittedBy = "batch" }
} | ConvertTo-Json -Depth 5

# ClassificationOnly forzando Integrar (requiere idActivo)
$body = @{
  instrucciones = @{
    classificationOnly = $true
    executeIntegrarWhenClassificationOnly = $true
  }
  documento = @{ name = "nota.pdf"; content = @{ base64 = $base64 } }
  trazabilidad = @{ submittedBy = "batch"; idActivo = "ACTIVO-001" }
} | ConvertTo-Json -Depth 5

# Proveedor y umbral custom
$body = @{
    instrucciones = @{
        extraction = @{
            provider = "azure-content-understanding"
            umbralCompletitud = 0.8
        }
        classification = @{
            umbral = 0.7
        }
    }
    documento = @{ name = "nota.pdf"; content = @{ base64 = $base64 } }
} | ConvertTo-Json -Depth 5

# Activar resolucion de activo con IDUFIR override
$body = @{
    instrucciones = @{
        assetResolver = @{
            enabled = $true
            camposBusqueda = @{ idufir = "28077000012345" }
            camposSolicitados = @("ID_ACTIVO_SAREB", "ID_IDUFIR", "ID_REF_CATAST", "NOM_ACTIVO_GL")
        }
    }
    documento = @{ name = "nota.pdf"; content = @{ base64 = $base64 } }
} | ConvertTo-Json -Depth 5

  # Documento ya archivado en GDC (sin Base64)
  $body = @{
    documento = @{
      objectIdGDC = "4526609"
    }
    trazabilidad = @{ submittedBy = "batch" }
  } | ConvertTo-Json -Depth 5

# Clasificacion jerarquica GPT - solo nivel TDN1 (D2: fuerza provider="gpt" automaticamente)
$body = @{
  instrucciones = @{
    classification = @{
      nivelClasificacion = "TDN1"
    }
    classificationOnly = $true
  }
  documento = @{ name = "doc_desconocido.pdf"; content = @{ base64 = $base64 } }
  trazabilidad = @{ submittedBy = "batch-presort" }
} | ConvertTo-Json -Depth 5

# Clasificacion con markdown pre-procesado (gana siempre en MarkdownResolver, sin llamar a Layout)
$markdownTexto = "## Nota Simple\nFinca: 12345\n..."
$body = @{
  instrucciones = @{
    classification = @{
      nivelClasificacion = "TDN1_TDN2"
      markdown           = $markdownTexto
    }
  }
  documento = @{ name = "nota.pdf"; content = @{ base64 = $base64 } }
} | ConvertTo-Json -Depth 5
```

### 5.1.4 Consultar Tipologias Publicadas

```powershell
# Sin autenticacion (Anonymous)
Invoke-RestMethod http://localhost:7071/api/tipologias | ConvertTo-Json -Depth 5
```

---

## 5.2 Contrato de Entrada Detallado

### ContratoEntrada

| Campo | Tipo | Obligatorio | Descripcion |
|-------|------|-------------|------------|
| `instrucciones` | object | No | Opciones de procesamiento. Si no se envia, se usan defaults. |
| `instrucciones.expectedType` | string | No | Tipologia conocida (omite clasificacion). Ej: `"nota-simple"`, `"nota-simple@1.4"`. Vacio = clasificacion automatica. |
| `instrucciones.skipDuplicateCheck` | bool | No | `true` = no verificar duplicados. Default: `false`. |
| `instrucciones.forceReprocess` | bool | No | `true` = reprocesar aunque sea duplicado. Default: `false`. |
| `instrucciones.classificationOnly` | bool | No | `true` = ejecutar solo clasificación + resolución de tipología. Omite extracción/validación/asset resolver. |
| `instrucciones.executeIntegrarWhenClassificationOnly` | bool? | No | Solo aplica con `classificationOnly=true`. `null/false` = no integrar (default). `true` = ejecutar Integrar si hay `trazabilidad.idActivo`. |
| `instrucciones.maxPagesForClassificationOnly` | int | No | Solo aplica con `classificationOnly=true`. `0` = sin límite; `N > 0` = clasificar con las primeras N páginas. |
| `instrucciones.forzarResumenPorDefecto` | bool | No | Default `false`. Si no hubo llamada GPT previa que produzca `Resumen`, `true` fuerza una llamada dedicada de `PromptActivity` para generar el resumen por defecto. |
| `instrucciones.skipGDCUpload` | bool? | No | `null` = respetar config tipologia. `true` = no subir GDC. `false` = forzar subida. |
| `instrucciones.incluirCostes` | bool | No | Default `false`. `true` = la salida incluye `detalleEjecucion.costes` con el coste de IA de la ejecucion. El coste se calcula y se persiste siempre; este parametro solo decide si se devuelve. Ver [MANUAL_COSTES_IA.md](manuales/MANUAL_COSTES_IA.md). |
| `instrucciones.classification` | object | No | Config clasificacion para esta peticion. |
| `instrucciones.classification.provider` | string | No | `"auto"` (flujo por defecto `hybrid-rules-gpt-di`) / `"hybrid-tdn"` / `"gpt"` / `"azure-document-intelligence"` / `"rules"` / `"mock"`. Default: `"auto"`. |
| `instrucciones.classification.model` | string | No | Model key del registro de clasificación para la ruta GPT. `"auto"` = usar modelo fallback marcado con `useAsFallback=true`. Si se informa un model key válido de provider GPT/Azure OpenAI, se utiliza en esa petición. |
| `instrucciones.classification.umbral` | double? | No | Umbral confianza clasificacion (0.0-1.0). `null` = usar config tipologia/servidor. |
| `instrucciones.classification.nivelClasificacion` | string? | No | Nivel de clasificacion jerarquica. Valores: `"TDN1"` (solo nivel 1) \| `"TDN1_TDN2"` (dos fases; con guion bajo, cualquier otro valor devuelve `400`). Si se informa, fuerza automaticamente `provider="gpt"` (D2). Forma parte de la clave de deduplicacion. `null` = clasificacion completa por defecto. |
| `instrucciones.classification.markdown` | string? | No | Markdown pre-procesado del documento. Si se informa, gana siempre en `MarkdownResolver` (fuente `Caller`) y no se llama a Document Intelligence Layout. Util en integraciones batch que ya han extraido el markdown. Ver GUIA_CLASIFICACION_DOCUMENTOS.md §3.3. |
| `instrucciones.extraction` | object | No | Config extraccion para esta peticion. |
| `instrucciones.extraction.provider` | string | No | `"auto"` / `"azure-content-understanding"` / `"azure-cu"` / `"azure-document-intelligence"` / `"azure-di"` / `"azure-openai"` / `"gpt"` / `"mock"`. Con `"azure-openai"` se activa el modo GPT directo (sin CU). |
| `instrucciones.extraction.model` | string | No | Model key del registro. `"auto"` = usar config tipologia. |
| `instrucciones.extraction.umbral` | double? | No | Umbral legacy (aplica si no se informan los especificos). |
| `instrucciones.extraction.umbralCompletitud` | double? | No | Ratio minimo campos para NO activar fallback GPT (0.0-1.0). |
| `instrucciones.extraction.umbralConfianza` | double? | No | Confianza global minima de extraccion CU (0.0-1.0). |
| `instrucciones.assetResolver` | object | No | Configuracion de resolucion de activo para esta peticion. |
| `instrucciones.assetResolver.enabled` | bool? | No | `true` = forzar resolucion de activo. `false` = desactivar. `null` = respetar config tipologia. |
| `instrucciones.assetResolver.camposBusqueda` | object | No | Valores override de busqueda. |
| `instrucciones.assetResolver.camposBusqueda.idufir` | string? | No | Nombre del campo de DatosExtraidos cuyo valor se usara como IDUFIR. |
| `instrucciones.assetResolver.camposBusqueda.referenciaCatastral` | string? | No | Nombre del campo de DatosExtraidos cuyo valor se usara como Referencia Catastral.  |
| `instrucciones.assetResolver.camposSolicitados` | string[]? | No | Columnas de `DM_POSICION_AAII_TB` a retornar. Si `null`, usa config tipologia o default (`ID_ACTIVO_SAREB`). |
| `documento` | object | **Si** | Documento a procesar. |
| `documento.name` | string | No | Nombre del archivo con extension. Si viene vacio con `documento.objectIdGDC`, se intenta completar desde metadatos GDC. |
| `documento.content.base64` | string | Condicional | Requerido cuando NO se informa `documento.objectIdGDC`. |
| `documento.objectIdGDC` | string? | Condicional | ObjectId del documento ya archivado en GDC. Requerido cuando NO se informa `documento.content.base64`. |
| `trazabilidad` | object | No | Informacion de trazabilidad. |
| `trazabilidad.correlationId` | string | No | UUID de correlacion. Auto-generado si no se informa. |
| `trazabilidad.submittedBy` | string | No | Identificador del sistema/usuario que envia. Queda registrado en cada ejecucion y permite filtrar por solicitante en el Monitor del Admin. |
| `trazabilidad.idActivo` | string? | No | ID del activo inmobiliario. Puede ser resuelto por plugins. |

### Reglas de validacion de entrada

- `documento.objectIdGDC` y `documento.content.base64` son mutuamente excluyentes.
- Debe venir exactamente una fuente de documento: `objectIdGDC` o `content.base64`.
- Si se usa `documento.objectIdGDC`, el sistema fuerza `instrucciones.skipGDCUpload = true`.
- `instrucciones.classificationOnly=true` y `instrucciones.expectedType` informado son incompatibles (`400 Bad Request`).
- Un documento ya procesado solo reutiliza una ejecucion anterior con la misma **clave de intencion** (modo,
  `nivelClasificacion`, universo de tipologias, `expectedType` y modelo de clasificacion). Peticiones con el mismo
  documento pero distinto `nivelClasificacion` no reutilizan el resultado anterior. Ver la seccion `Dedup` de este
  manual y ADR-003.
- Si se informa `instrucciones.classification.nivelClasificacion`, el sistema fuerza `provider="gpt"` aunque se
  haya indicado otro proveedor en la peticion.
- En ruta `provider="gpt"` (directa o forzada por `nivelClasificacion`), `instrucciones.classification.model`
  se resuelve por petición. Solo se usa fallback cuando el valor viene vacío o `"auto"`.

### Resumen por defecto y ResultadoPrompt

- El resumen ejecutivo global se configura en `PromptDefaults` y se expone como `DatosExtraidos.Resumen`.
- El prompt propio de tipologia o prompt ad-hoc se expone como `DatosExtraidos.ResultadoPrompt`.
- En jerarquia GPT con `instrucciones.classification.nivelClasificacion = "TDN1"`, el resumen puede generarse ya en fase 1 y se devuelve igualmente en `DatosExtraidos.Resumen`.
- `forzarResumenPorDefecto=false` evita llamadas LLM extra cuando DI/CU ya han resuelto el documento sin GPT.
- `forzarResumenPorDefecto=true` fuerza una llamada dedicada si todavia no existe `Resumen`.
- Si esa llamada dedicada tambien debe ejecutar un prompt propio/ad-hoc, ambos prompts se combinan y se devuelven en campos separados.
- `promptConfig.enabled=true` con `systemPrompt` y `userPromptTemplate` vacios no dispara `ResultadoPrompt` por si solo.
- `promptConfig.modelKey` es opcional. Vacio (o ausente) significa heredar `PromptDefaults:ModelKey` del entorno; la peticion puede fijar otra clave y gana a ambas. Una tipologia solo debe informarlo si necesita un modelo distinto del entorno, y entonces la clave tiene que existir y estar activa en `ModeloConfigs`.
- `PromptDefaults:ModelKey` se fija por entorno (app setting `PromptDefaults__ModelKey`): desde la v1.2.0 los pipelines 799 y 802 fijan `prompt.gpt56-luna` en los tres entornos (DEV, PRE y PRO). No puede quedar vacio ni apuntar a una clave inexistente o inactiva: el prompt y el resumen fallan en cada llamada.
- Para cambiar de modelo o volver atras basta cambiar ese app setting. `ensure-app-settings.ps1` no sobrescribe claves que ya existen, asi que el cambio posterior se hace con `az functionapp config appsettings set`, ademas del valor del pipeline para que persista.
- Si la clasificacion se hizo con recorte real de paginas y el resumen sale de ese contexto, se anade la nota: `* Resumen basado en las primeras N paginas del documento`.
- En ejecucion completa (`classificationOnly=false`), extraccion y prompt libre se ejecutan con markdown del documento completo aunque la clasificacion haya usado recorte.

### Jerarquia de Umbrales

```
Extracción (completitud):
  instrucciones.extraction.umbralCompletitud
    ?? instrucciones.extraction.umbral
    ?? tipologia.confidenceConfig.extracUmbralFallbackCompletitud
    ?? tipologia.confidenceConfig.extracUmbralFallback
    ?? modelo.minFieldsRatio

Extracción (confianza):
  instrucciones.extraction.umbralConfianza
    ?? instrucciones.extraction.umbral
    ?? tipologia.confidenceConfig.extracUmbralFallbackConfianza
    ?? tipologia.confidenceConfig.extracUmbralFallback
    ?? modelo.minFieldsRatio

Clasificación:
  instrucciones.classification.umbral
    ?? tipologia.confidenceConfig.clasifUmbralFallback
    ?? modelo.fallbackThreshold
```

En cada capa (instrucciones/tipología), el umbral legado se usa solo cuando el específico de ese criterio es `null`.

---

## 5.3 Contrato de Salida Detallado

### ContratoSalida (output en statusQueryUri cuando runtimeStatus = Completed)

| Campo | Tipo | Descripcion |
|-------|------|------------|
| **identificacion** | | |
| `.documento` | string | Nombre del archivo procesado |
| `.guid` | string | UUID unico de esta ejecucion |
| `.tipologia` | string | Tipologia completa detectada (ej: `nota.simple.1_4`) |
| `.tipologiaFamilia` | string | Familia (ej: `nota-simple`) |
| `.tipologiaVersion` | string | Version (ej: `1.4`) |
| `.fechaProceso` | datetime | Timestamp UTC del procesamiento |
| `.paginas` | int | Numero de paginas del PDF |
| **integridad** | | |
| `.crc32` | string | Hash CRC32 del documento |
| `.sha256` | string | Hash SHA256 (usado para deduplicacion) |
| `.md5` | string | Hash MD5 (usado para GDC) |
| `.rutaBlobStorage` | string | Ruta del blob en Azure Storage |
| `.gestorDocumental` | string? | ObjectId en GDC (si se subio) |
| `.idActivo` | string? | IdActivo final (puede ser resuelto por plugin) |
| `.idActivoEntrada` | string? | IdActivo original de la peticion |
| `.idActivoCambiado` | bool | `true` si plugin cambio el IdActivo |
| **datosExtraidos** | Dictionary&lt;string, object&gt; | Campos extraidos del documento |
| **resultado** | | |
| `.estado` | string | Estado final: `OK`, `VALIDACION_CON_ERRORES`, `BAJA_CONFIANZA_CLASIFICACION`, `DUPLICADO`, `NO_CLASIFICADO`, `SIN_CONTENIDO_DOCUMENTO`, `PENDIENTE_REINTENTO`, `ERROR` |
| `.mensajeError` | string? | Detalle cuando estado = ERROR |
| `.confianzaGlobal` | double | MIN(clasif, extrac, validacion). Rango [0.0-1.0] |
| `.estadoCalidad` | string | `OK` (>=0.85), `REVISION` (>=0.70), `ERROR` (<0.70) |
| `.confianzaClasificacion` | double | Confianza de clasificacion |
| `.confianzaExtraccion` | double | Confianza de extraccion |
| `.confianzaValidacion` | double | Confianza de validacion |
| `.reutilizadaPorDuplicado` | bool | `true` si se reutilizo resultado anterior |
| `.mensajeReutilizacion` | string? | Mensaje si fue reutilizado |
| **detalleEjecucion** | | |
| `.instanceId` | string | Identificador de la orquestacion de **esta** llamada, tambien cuando la respuesta se sirve reutilizando otra ejecucion (desde AB#100258; antes llegaba el de la orquestacion historica) |
| `.operationId` | string | `operation_Id` de Application Insights de esta llamada |
| `.ejecucionOriginalGuid` | string? | Solo en respuestas reutilizadas: `EjecucionGuid` de la ejecucion cuyo contrato se devuelve. En una ejecucion normal se omite del JSON. Ver [MANUAL_DEDUPLICACION.md](manuales/MANUAL_DEDUPLICACION.md) |
| `.clasificacion` | object | Detalles de clasificacion (modelo, confianzas, fallback) |
| `.extraccion` | object | Detalles de extraccion (modelo, confianza por campo, fallback) |
| `.postproceso` | object | Normalizaciones, validaciones, inconsistencias, confianza validacion |
| `.integracion` | object | Plugins ejecutados, datos originales vs finales, IdActivo |
| `.assetResolver` | object? | Resultado de resolucion de activo: ejecutado, exitoso, activos encontrados, criterios, duracion. `null` si AssetResolver deshabilitado. |
| `.gdc` | object | Resultado subida GDC (exitoso, objectId, intentos, duracion) |
| `.seguimiento` | object | Timeline de actividades con estado y duracion por actividad |
| `.prompt` | object? | Resultado del prompt libre (si habilitado en tipologia) |
| `.costes` | object? | Coste de IA de la ejecucion. **Solo aparece si la peticion trae `instrucciones.incluirCostes=true`**; en caso contrario se omite del JSON. |

### detalleEjecucion.costes

Solo servicios de IA. No incluye almacenamiento, computo ni red.

| Campo | Tipo | Descripcion |
|-------|------|------------|
| `.version` | string | Version del formato del bloque |
| `.costeTotalEur` | decimal | Suma de los consumos tarifados, en euros |
| `.tokensTotales` | int | Tokens de todas las llamadas generativas |
| `.paginasTotales` | int | Paginas facturadas por los servicios documentales |
| `.tarifasCompletas` | bool | `false` si algun modelo consumido no tiene tarifa en el catalogo. El total es entonces parcial. |
| `.modelosSinTarifa` | string[] | Modelos consumidos sin precio, cuando `tarifasCompletas=false` |
| `.reutilizadaPorDuplicado` | bool | `true` si la ejecucion reutilizo un resultado anterior y no consumio IA propia |
| `.costeEjecucionOriginalEur` | decimal? | Coste de la ejecucion reutilizada. Es informativo: no se suma al total |
| `.consumos[]` | array | Una entrada por llamada a un servicio de IA |

Cada elemento de `consumos`:

| Campo | Tipo | Descripcion |
|-------|------|------------|
| `.actividad` | string | Actividad que hizo la llamada: `Layout`, `Clasificar`, `Extraer`, `Prompt` |
| `.operacion` | string | Operacion concreta dentro de la actividad, por ejemplo `classification.phase1`, `layout.prebuilt-layout`, `extraction.cu.modelo` |
| `.proveedor` | string | `AzureOpenAI`, `DocumentIntelligence`, `ContentUnderstanding` |
| `.modelo` | string | Modelo fisico consumido: nombre de deployment, analyzer, classifier o `prebuilt-layout` |
| `.tokensEntrada` | int? | Tokens de entrada. **Incluyen los cacheados** |
| `.tokensEntradaCache` | int? | Subconjunto de los anteriores servido desde cache, tarifado mas barato |
| `.tokensSalida` | int? | Tokens generados |
| `.tokensRazonamiento` | int? | Tokens de razonamiento, cuando el modelo los reporta |
| `.paginas` | int? | Paginas facturadas por esta llamada |
| `.costeEur` | decimal? | Coste de esta llamada. `null` si el modelo no tiene tarifa |
| `.tarifaAplicada` | string? | Identificador de la linea de tarifa usada, para poder auditar el importe |
| `.descartado` | bool | `true` si el resultado de esta llamada no se uso (fallback, descarte, evaluacion). **Cuenta igual en el total: se pago.** |

Ejemplo:

```json
"detalleEjecucion": {
  "costes": {
    "version": "1.0",
    "costeTotalEur": 0.014182,
    "tokensTotales": 8934,
    "paginasTotales": 3,
    "tarifasCompletas": true,
    "modelosSinTarifa": [],
    "reutilizadaPorDuplicado": false,
    "consumos": [
      {
        "actividad": "Layout",
        "operacion": "layout.prebuilt-layout",
        "proveedor": "DocumentIntelligence",
        "modelo": "prebuilt-layout",
        "paginas": 3,
        "costeEur": 0.012882,
        "tarifaAplicada": "prebuilt-layout@2026-09-01",
        "descartado": false
      },
      {
        "actividad": "Clasificar",
        "operacion": "classification.phase1",
        "proveedor": "AzureOpenAI",
        "modelo": "gpt-5-mini",
        "tokensEntrada": 7820,
        "tokensEntradaCache": 6144,
        "tokensSalida": 1114,
        "costeEur": 0.001300,
        "tarifaAplicada": "gpt-5-mini@2026-09-01",
        "descartado": false
      }
    ]
  }
}
```

---

## 5.10 Configuración de tipologías v1.2

La configuración JSON de tipologías pasa a estructura jerárquica para clasificación y metadatos GDC.

Campos nuevos recomendados:

- `gdc.skipUpload`
- `gdc.matricula`
- `gdc.tipoDocumento`
- `gdc.subtipoDocumento`
- `gdc.serie`
- `classification.tdn1`
- `classification.tdn2`
- `classification.gptDescripcion`
- `classification.enableRules`
- `classificationConfig.examplePhrases`
- `classificationConfig.disambiguationHints`

Ejemplo mínimo:

```json
{
  "tipologiaId": "nota-simple",
  "version": "1.4",
  "gdc": {
    "skipUpload": false,
    "tipoDocumento": "NOTS",
    "serie": "AI09"
  },
  "classification": {
    "tdn1": "ACTE",
    "tdn2": "ACTE01",
    "gptDescripcion": "Nota simple registral",
    "enableRules": true
  },
  "classificationConfig": {
    "examplePhrases": ["nota simple registral"],
    "disambiguationHints": ["no confundir con tasación"]
  }
}
```

### 5.10.1 Politica de retencion de blobs (EP9 simplificada)

La retencion del blob se usa como almacenamiento temporal. La fuente de verdad de negocio sigue siendo la BBDD.

Reglas de resolucion:

1. Si la tipologia define `retentionPolicy.blobRetentionDays`, ese valor tiene prioridad.
2. Si no lo define, se usa el app setting `BlobRetention__DefaultDays` de la Function App.
3. Si el valor final es `-1` (o no hay valor), no se programa expiracion (`FechaExpiracionBlob = null`).

Configuracion por tipologia (en `ConfiguracionJson`):

```json
{
  "tipologiaId": "nota-simple",
  "version": "1.4",
  "retentionPolicy": {
    "blobRetentionDays": 2
  }
}
```

Configuracion global en Functions (app settings de la Function App):

| App setting | Valor | Uso |
|---|---|---|
| `BlobRetentionCleanupCron` | `0 0 3 * * *` | Cron del `BlobCleanupTimerTrigger`. Sin el setting el host no indexa el trigger y no hay limpieza. |
| `BlobRetention__DefaultDays` | `2` | Dias de retencion por defecto. Sin el setting, `PersistirActivity` no pone `FechaExpiracionBlob` y nada caduca. |
| `BlobRetention__BatchSize` | `1000` en los tres entornos | Documentos por lote. El codigo acota el lote a 1000 (un valor heredado de 2000 o 5000 se trata como 1000) y encadena hasta 10 lotes por ciclo mientras vengan llenos, cada uno tras el ultimo documento visto para que una fila que falle no se repita ni frene el ciclo (AB#100951). Sin el setting, el codigo usa 200. |

`appsettings.json` de Functions no se carga en Azure: estos valores solo existen como app settings. Los crean los pipelines 802 y 799 (AB#100983) con `ensure-app-settings.ps1`, que no pisa un valor existente, y el contrato `scripts/config/azure-appsettings-contract.json` los exige.

Comportamiento de limpieza:

- La function `BlobCleanupTimerTrigger` elimina en lotes los documentos con `RutaBlobStorage` informada y `FechaExpiracionBlob <= UTC now`.
- En borrado correcto: auditoria `BlobEliminado`.
- Si no existe el blob: auditoria `BlobNoEncontrado` y se limpia `RutaBlobStorage` en BBDD. Solo ocurre cuando Storage confirma que el blob o su contenedor no existen.
- En error: auditoria `BlobEliminadoError` y el lote continua con el resto de documentos. Incluye el fallo al comprobar la existencia del blob (Storage no disponible, throttling, credencial o ruta mal formada): la ruta se conserva y el documento se reintenta en el ciclo siguiente.

### Migración de datos legacy en SQL Server

Para incluir histórico en la limpieza automática de blobs se usa el backfill por lotes `scripts/database/backfill-fecha-expiracion-blob.ps1` (marca de agua sobre `Id`, reanudable). El SQL `scripts/migrations/backfill-documentos-fecha-expiracion-blob-2-dias.sql` hace un único UPDATE en transacción y no es apto para bases S0.

Uso recomendado:

1. Desplegar con `BlobRetention__DefaultDays = 2` en la Function App.
2. Ejecutar el script con `-CountOnly` y revisar el número de candidatos.
3. Ejecutar el backfill real por lotes. `-HastaFechaUtc` se pasa sin sufijo `Z`: con `Z`, PowerShell la convierte a hora local y el corte se desplaza.
4. Comprobar que no quedan documentos con blob y sin `FechaExpiracionBlob`, y el siguiente ciclo `BlobCleanupCycle` en App Insights.

Detalles del backfill:

- Aplica a todas las tipologías.
- Solo afecta documentos con `RutaBlobStorage` informada y `FechaExpiracionBlob IS NULL`.
- Calcula `FechaExpiracionBlob = COALESCE(FechaProceso, FechaCreacion, SYSUTCDATETIME()) + 2 dias`.

### 5.10.2 Reutilizacion por duplicado (`Dedup`, AB#100930)

Un documento duplicado (mismo SHA256, o mismo checksum MD5 de GDC) solo reutiliza una ejecucion anterior si tiene la misma clave de intencion (modo, nivel, universo de tipologias, `expectedType` y modelo de clasificacion). Seccion `Dedup` de `appsettings.json` y, en Azure, app settings con doble guion bajo:

| App setting | Defecto | Que hace |
|---|---|---|
| `Dedup__ModoEstricto` | `true` | `true`: seleccion por clave de intencion; sin historica compatible el documento se procesa y `detalleEjecucion.motivoNoReutilizacion` dice por que. `false`: vuelta atras a la regla anterior (modo y nivel con fallback a la ultima ejecucion con contrato) y `DUPLICADO` vacio sin historica. La clave se calcula y persiste en ambos modos. |
| `Dedup__MaxCandidatas` | `5` | Ejecuciones con la misma clave que se examinan (segunda fase: modelo de extraccion y paginas) antes de rendirse. |
| `Dedup__MaxDerivacionAlVuelo` | `50` | Filas antiguas con contrato y sin clave que se derivan al vuelo por documento y peticion, mientras el backfill no las haya rellenado. |

`Dedup__ModoEstricto=true` lo crean los pipelines 802 (Functions) y 799 (completo) en la tarea "Set CU Resiliencia App Settings" (variable `dedupModoEstricto`), con `ensure-app-settings.ps1`: si el setting ya existe, se conserva el valor que tenga. Para volver atras se cambia a `false` a mano en la Function App; un redespliegue no lo pisa. `Dedup__MaxCandidatas` y `Dedup__MaxDerivacionAlVuelo` no los fija el pipeline: solo se crean si hace falta cambiar el defecto.

Cuando poner `Dedup__ModoEstricto = false`: solo como vuelta atras temporal, si un integrador depende de recibir `DUPLICADO` vacio o de que una misma peticion reciba siempre la ultima ejecucion aunque tuviera otra intencion. Se retira en la release siguiente a la validacion del modo estricto en PRO (ver `docs/manuales/MANUAL_DEDUPLICACION.md` §12).

`Classification:NivelClasificacionDefault` (`Classification__NivelClasificacionDefault`, defecto `TDN1_TDN2`) debe ser el mismo que asume el backfill del historico (`scripts/database/backfill-clave-intencion.ps1`, que usa `TDN1_TDN2` cuando el nivel viene vacio): si difieren, las claves de las filas antiguas no coincidirian con las de las peticiones nuevas y no se reutilizarian.

---

## 5.4 Interpretacion del Resultado

### Estados Finales

| Estado | Significado | Accion recomendada |
|--------|------------|-------------------|
| `OK` | Procesamiento completo, datos fiables | Consumir datos normalmente |
| `VALIDACION_CON_ERRORES` | Extraccion OK pero validacion detecto errores | Revisar `postproceso.inconsistencias`. Datos pueden requerir correccion manual. |
| `BAJA_CONFIANZA_CLASIFICACION` | IA no pudo clasificar con confianza suficiente | Verificar documento manualmente. Posible documento no soportado. |
| `DUPLICADO` | Solo con `Dedup__ModoEstricto = false`: documento ya procesado (SHA256 identico) **sin ninguna ejecucion anterior reutilizable**. En modo estricto (defecto) ese documento se procesa y el motivo va en `detalleEjecucion.motivoNoReutilizacion`. Cuando hay ejecucion con la misma intencion, el estado es el de aquella ejecucion con `resultado.reutilizadaPorDuplicado = true` y `detalleEjecucion.ejecucionOriginalGuid` informado | Consultar resultado anterior. Usar `forceReprocess=true` si se desea reprocesar. |
| `NO_CLASIFICADO` | No se identifico la tipologia del documento | Revisar el documento; si el tipo es conocido, reenviar con `expectedType`. Si la peticion pedia prompt o resumen, estos si vienen informados en `datosExtraidos`. |
| `SIN_CONTENIDO_DOCUMENTO` | El documento no tiene texto: Document Intelligence respondio sin contenido | El modelo no se invoca a proposito: es preferible un fallo explicito a un resumen inventado. Reservado al documento vacio de verdad; un fallo al obtener el texto cierra en `ERROR` o `PENDIENTE_REINTENTO` con el motivo en `mensajeError` (AB#100880). Ver `docs/guias/TROUBLESHOOTING_DIAGNOSTICO.md`. |
| `PENDIENTE_REINTENTO` | Cuota de Azure OpenAI agotada durante la clasificacion | Estado retriable: reencolar el documento mas tarde. No es un fallo del documento. |
| `ERROR` | Error en el procesamiento | Consultar `resultado.mensajeError` y `detalleEjecucion.seguimiento`. |

### EstadoCalidad

| EstadoCalidad | Rango ConfianzaGlobal | Significado |
|--------------|----------------------|------------|
| `OK` | >= 0.85 | Datos de alta confianza |
| `REVISION` | >= 0.70 y < 0.85 | Datos requieren revision humana |
| `ERROR` | < 0.70 | Datos no fiables |

### Indicadores de Fallback

| Campo | Valor | Significado |
|-------|-------|------------|
| `clasificacion.fallbackLLM` | `true` | Clasificacion fue hecha por GPT (DI tuvo baja confianza) |
| `extraccion.fallbackUsado` | `true` | Extracción complementada por GPT (CU tuvo baja completitud/confianza) |
| `extraccion.fallbackUsado` | `false` | Extracción directa GPT (`azure-openai`) o CU suficiente sin activar fallback |
| `clasificacion.fallbackRazon` | string | Motivo del fallback |
| `seguimiento.actividades[].fallbackActivado` | `true` | Actividad especifica uso fallback |

---

## 5.5 Configuracion de Validacion

> Los archivos `.validation.json` descritos aquí son la **estructura de referencia y de seed**. En runtime, la configuración se lee desde la columna `ConfiguracionJson` de la tabla `Tipologias` en BD.

### 5.5.1 Estructura del Archivo de Validacion (referencia / seed)

Archivo: `config/tipologias/{tipologia-codigo}.validation.json`

```json
{
  "tipologiaId": "nota.simple.1_4",
  "version": "1.4",
  "extraction": {
    "enabled": true,
    "provider": "azure-content-understanding",
    "modelKey": "nota.simple.1_4.azure-cu.sweden",
    "secondaryModelKey": "nota.simple.1_4.azure-cu.westeurope",
    "autoMapUnmappedFields": true,
    "fieldMappings": {}
  },
  "promptConfig": {
    "enabled": false,
    "modelKey": "",
    "systemPrompt": "",
    "userPromptTemplate": ""
  },
  "confidenceConfig": {
    "umbralOK": 0.85,
    "umbralRevision": 0.70
  },
  "fields": [
    {
      "name": "FincaRegistral",
      "type": "string",
      "required": true,
      "rules": [
        { "ruleType": "regex", "severity": "Warning", "parameters": { "pattern": "^\\d+$" } }
      ]
    },
    {
      "name": "IDUFIR_CRU",
      "type": "string",
      "required": false,
      "rules": [
        { "ruleType": "regex", "severity": "Error", "parameters": { "pattern": "^\\d{14}$" } }
      ]
    },
    { "name": "Titulares", "type": "array", "required": true, "rules": [] },
    { "name": "NIF_Titular", "type": "string", "required": false, "rules": [ { "ruleType": "nif", "severity": "Error" } ] },
    { "name": "ReferenciaCatastral", "type": "string", "required": false, "rules": [ { "ruleType": "catastral", "severity": "Warning" } ] },
    {
      "name": "FechaDocumento",
      "type": "date",
      "required": false,
      "rules": [
        { "ruleType": "date", "severity": "Error", "parameters": { "formats": ["dd/MM/yyyy", "yyyy-MM-dd"] } }
      ]
    }
  ]
}
```

> Estructura real (`TipologiaValidationConfig`, revisado 2026-11-22): la sección se llama `extraction` (no `extractionConfig`), `fields` es una lista de `{ name, type, required, rules[] }` y cada regla es `{ ruleType, severity, parameters }`; `required` es una propiedad del campo, no una regla, y no existe `message`. Los seeds de `src/backend/DocumentIA.Functions/config/tipologias/*.validation.json` siguen esta forma.

Campos relevantes de `extraction` (tipología):

| Campo | Tipo | Obligatorio | Notas |
|-------|------|-------------|-------|
| `enabled` | bool | No | Activa/desactiva extracción para la tipología. |
| `provider` | string | No | Proveedor de extracción. Recomendado: `azure-content-understanding`. |
| `modelKey` | string | Sí (si `enabled=true`) | Modelo principal de extracción (clave existente en `ModeloConfigs`). |
| `secondaryModelKey` | string | No | Modelo secundario para reparto round-robin y failover por circuit breaker. |
| `autoMapUnmappedFields` | bool | No | Mapea automáticamente los campos del analizador no declarados en `fieldMappings`. |
| `fieldMappings` | objeto | No | Correspondencia nombre del analizador → nombre del campo de salida. No existe `expectedFields`: los campos esperados son los de `fields`. |

> `modelKey` y `secondaryModelKey` deben apuntar a modelos de tipo extracción en BD (`ModeloConfigs`). Si no se define `secondaryModelKey`, no hay reparto round-robin ni failover entre réplicas.

### 5.5.2 Tipos de Regla Disponibles

Valores de `ruleType` que reconoce `TipologiaConfigLoader` (revisado 2026-11-22). El campo obligatorio se declara con `required: true` en el campo, no con una regla; los campos de tipo `boolean` y `array` los validan `BooleanValidator` y `ArrayValidator` por el `type` del campo.

| `ruleType` | `parameters` | Uso |
|------|-----------|-----|
| `regex` | `pattern` | Valor debe coincidir con expresion regular |
| `range` | `min`, `max` | Valor numerico en rango |
| `date` | `formats[]` | Fecha en alguno de los formatos indicados (`dd/MM/yyyy`, `yyyy-MM-dd`) |
| `minLength` / `maxLength` | `value` | Longitud minima o maxima de cadena (dos reglas) |
| `nif` | — | Validacion algoritmica NIF/NIE/CIF espanol |
| `enum` | `values[]` | Valor debe estar en lista permitida |
| `catastral` | — | Formato referencia catastral espanola (20 chars) |
| `address` | — | Estructura basica de direccion |

### 5.5.3 Severidades

| Severidad | Impacto en ConfianzaValidacion | Aparece en |
|-----------|-------------------------------|-----------|
| `Error` | Reduce confianza. Detiene validacion del campo. | `postproceso.inconsistencias` |
| `Warning` | Sin impacto en confianza. | `postproceso.validaciones` |
| `Info` | Sin impacto. Informativo. | `postproceso.validaciones` |

---

## 5.6 Checklist: Anadir Nueva Tipologia

> Los archivos JSON de `config/tipologias/` son **solo seed**. En runtime la Function App usa BD. El proceso recomendado crea la tipología directamente en BD via Admin API.

| # | Paso | Detalle | Verificacion |
|---|------|---------|-------------|
| 1 | Preparar configuracion de validacion | Definir campos y reglas para `Tipologias.ConfiguracionJson` en BD. Opcionalmente mantener `config/tipologias/{codigo}.validation.json` como seed/referencia | Configuracion valida, campos coinciden con modelo CU |
| 2 | Preparar configuracion de plugins (si aplica) | Definir `PluginTipologiaConfigs.ConfiguracionJson` en BD. Opcionalmente mantener `config/tipologias/{codigo}.plugins.json` como seed/referencia | Configuracion valida, pluginKeys correctos |
| 3 | Entrenar modelo CU (si extraccion custom) | Azure Content Understanding → crear analyzer con campos custom | Modelo publicado y accesible |
| 4 | Registrar modelo en BD | `POST /management/modelos` con `Key`, `Tipo` y `ConfiguracionJson` (ver §5.6.1 para el schema por tipo de proveedor) | 200 OK |
| 5 | Entrenar clasificador DI (si clasificacion custom) | Azure Document Intelligence → entrenar modelo custom | Modelo publicado |
| 6 | Crear tipologia via API (fuente de verdad) | `POST /management/tipologias` con codigo, nombre, version, umbrales y ConfiguracionJson | Estado = Draft |
| 7 | Publicar tipologia | `POST /management/tipologias/{id}/publicar` | Estado = Published |
| 8 | Verificar en catalogo | `GET /api/tipologias` debe incluir la nueva tipologia | Aparece en lista |
| 9 | Test de ingesta | Enviar documento de prueba con la nueva tipologia | Estado final = OK o REVISION |
| 10 | Comparar version vs base (A-2) | En detalle de tipologia: seleccionar versiones y revisar cambios | Diff revisado (added/removed/modified) |
| 11 | Revisar trazabilidad (A-3) | `GET /management/tipologias/{id}/audit` o vista de auditoria en Admin | Eventos registrados (usuario/accion/fecha) |

---

### 5.6.1a Crear una Nueva Tipologia Basada en una Existente

Objetivo: generar una nueva version o variante minimizando errores de copia manual.

#### Opcion A (recomendada): flujo Admin con export/import

1. Abrir la tipologia base en Admin.
2. Exportar ZIP (accion **Exportar**).
3. En listado de tipologias, usar **Importar ZIP** y cargar el archivo.
4. Editar la nueva tipologia importada en estado `Draft`:
   - `codigo` (si es nueva familia) o mantener familia y subir `version`.
   - `nombre` descriptivo.
   - `ConfiguracionJson` y plugins segun cambios requeridos.
5. Publicar cuando la comparacion de versiones y el test de ingesta sean correctos.

#### Opcion B: API directa (automatizacion)

Exportar base:

```powershell
$baseId = 1201
$headers = @{ "x-functions-key" = "<FUNCTION_KEY>" }

$export = Invoke-RestMethod \
  -Method Get \
  -Uri "http://localhost:7071/api/management/tipologias/$baseId/export" \
  -Headers $headers

$zipBase64 = $export.zipBase64
```

Importar como borrador:

```powershell
$body = @{ zipBase64 = $zipBase64 } | ConvertTo-Json

$import = Invoke-RestMethod \
  -Method Post \
  -Uri "http://localhost:7071/api/management/tipologias/import" \
  -Headers $headers \
  -ContentType "application/json" \
  -Body $body

$newId = $import.id
```

Actualizar metadatos/version:

```powershell
$tipologia = Invoke-RestMethod \
  -Method Get \
  -Uri "http://localhost:7071/api/management/tipologias/$newId" \
  -Headers $headers

$tipologia.version = "1.5"
$tipologia.nombre = "Nota simple v1.5"

Invoke-RestMethod \
  -Method Put \
  -Uri "http://localhost:7071/api/management/tipologias/$newId" \
  -Headers $headers \
  -ContentType "application/json" \
  -Body ($tipologia | ConvertTo-Json -Depth 20)
```

> Recomendacion: no publicar hasta revisar `GET /management/tipologias/{id}/diff/{otherId}` contra la version base y validar ingesta E2E.

---

### 5.6.1 Schema de ConfiguracionJson por Tipo de Proveedor

> Los parametros de conexion AI (apiKey, authMode, deploymentName, etc.) se almacenan **exclusivamente en BD** (tabla `ModeloConfigs`); no hay claves en `appsettings` para esos secretos. El `endpoint` puede venir explicito en la fila de BD (como hasta ahora) o, alternativamente, resolverse desde el mapa de alias de recurso en App Settings (ver 5.6.1b).
> La columna `ConfiguracionJson` del modelo contiene un objeto JSON cuya estructura depende del `provider`.

#### Proveedor `azure-document-intelligence` (Clasificacion)

```json
{
  "endpoint": "https://<nombre>.cognitiveservices.azure.com/",
  "apiKey": "<clave>",
  "authMode": "ApiKey",
  "apiVersion": "2024-11-30",
  "pollIntervalMs": 1000,
  "timeoutSeconds": 120,
  "isDefault": true,
  "fallbackThreshold": 0.6
}
```

| Campo | Tipo | Obligatorio | Notas |
|-------|------|-------------|-------|
| `endpoint` | string | Sí | URL base del servicio Azure DI |
| `apiKey` | string | Si `authMode=ApiKey` | API Key del servicio |
| `authMode` | string | Sí | `"ApiKey"` o `"DefaultAzureCredential"` (el único literal que activa la identidad administrada; cualquier otro valor se trata como ApiKey) |
| `apiVersion` | string | No | Default: `"2024-11-30"` |
| `pollIntervalMs` | int | No | ms entre sondeos de estado. Default: `1000` |
| `timeoutSeconds` | int | No | Timeout total. Default: `120` |
| `isDefault` | bool | No | Marca como modelo de clasificacion por defecto |
| `fallbackThreshold` | double | No | Confianza mínima DI para no activar fallback GPT |

#### Proveedor `azure-document-intelligence` (Extraccion)

```json
{
  "endpoint": "https://<nombre>.cognitiveservices.azure.com/",
  "apiKey": "<clave>",
  "authMode": "ApiKey",
  "apiVersion": "2024-11-30",
  "analyzerId": "<id-del-modelo-custom>",
  "pollIntervalMs": 1000,
  "timeoutSeconds": 120,
  "isDefault": false,
  "useAsFallback": false
}
```

#### Proveedor `azure-content-understanding` (Extraccion)

```json
{
  "endpoint": "https://<nombre>.cognitiveservices.azure.com/",
  "apiKey": "<clave>",
  "authMode": "ApiKey",
  "analyzerId": "<id-del-analyzer-CU>",
  "processingLocation": "westeurope",
  "contentType": "application/pdf",
  "timeoutSeconds": 120,
  "isDefault": true,
  "useAsFallback": false
}
```

| Campo | Tipo | Obligatorio | Notas |
|-------|------|-------------|-------|
| `analyzerId` | string | Sí | ID del analyzer publicado en Azure Content Understanding |
| `processingLocation` | string | No | Region de procesamiento. Ej: `"westeurope"` |
| `contentType` | string | No | Default: `"application/pdf"` |

#### Proveedor `azure-openai` (Extraccion / Prompt / Clasificacion)

```json
{
  "endpoint": "https://<nombre>.openai.azure.com/",
  "apiKey": "<clave>",
  "authMode": "ApiKey",
  "deploymentName": "gpt-4o-mini",
  "temperature": 0.0,
  "maxTokens": 4096,
  "timeoutSeconds": 120,
  "minFieldsRatio": 0.5,
  "isDefault": false,
  "useAsFallback": true
}
```

| Campo | Tipo | Obligatorio | Notas |
|-------|------|-------------|-------|
| `deploymentName` | string | Sí | Nombre del deployment en Azure OpenAI |
| `temperature` | double | No | Temperatura de generacion. Default: `0.0` |
| `maxTokens` | int | No | Tokens maximos de respuesta. Defaults de clase: 2000 en extraccion, 150 en clasificacion; en prompt y resumen manda `promptConfig.MaxTokens` |
| `reasoningEffort` | string | No | Solo modelos de razonamiento (familias `gpt-5*` y o-series): `none`, `minimal`, `low`, `medium`, `high`. Nulo o vacío = no se envía (comportamiento anterior). Con cualquier otro valor se registra un aviso en el log en todos los modelos, también en los clásicos, y no se envía. En modelos clásicos un valor válido se ignora. Cuando está informado y es válido, la llamada a un modelo de razonamiento envía `reasoning_effort` y, si hay límite de salida, `max_completion_tokens` (en lugar de `max_tokens`); a los modelos de razonamiento nunca se les envía `temperature`. El límite de salida depende de la operación: en clasificación es el mayor entre `maxTokens` del modelo y el que pide la fase; en prompt sale de `promptConfig.MaxTokens`, y en resumen de `max(resumenConfig.MaxTokens, promptConfig.MaxTokens)`. En prompt y resumen no se usa `maxTokens` del modelo. Aplica a clasificación y a prompt (incluido el resumen); la extracción con fallback GPT no lo usa. Ejemplo en DEV: filas `classification.gpt56-luna` y `prompt.gpt56-luna` (`scripts/migrations/gpt56-luna/`). |
| `promptCache` | objeto | No | Solo modelos de clasificación de la familia GPT-5.6 y posteriores; los anteriores responden HTTP 400 a estos campos, así que en ellos se omite o se deja con `enabled: false`. Campos: `enabled` (bool, por defecto `false`), `keyPrefix` (por defecto `documentia-clasif`), `breakpoint` (bool, por defecto `true`: marca como prefijo reutilizable el mensaje de sistema y el tramo estable del mensaje de usuario, lo anterior a `{DOCUMENT_TEXT}`), `ttl` (por defecto `30m`) y `mode` (`implicit` por defecto, o `explicit`; un valor desconocido se trata como `implicit`). Usar `explicit`: con `implicit`, GPT-5.6 escribe y cobra el prompt entero, documento incluido, en cada llamada. Las escrituras en caché se tarifican con `EurEscrituraCachePor1M` de la línea del catálogo `tarifas.ia`. Ejemplo en DEV, fila `classification.gpt56-luna`: `{"enabled":true,"keyPrefix":"documentia-clasif","breakpoint":true,"ttl":"30m","mode":"explicit"}` (script `03-dev-promptcache-on-gpt56-luna.sql`). |
| `minFieldsRatio` | double | No | Completitud minima para activar este modelo como fallback |
| `useAsFallback` | bool | No | `true` = actuar como fallback de extraccion GPT |

#### Proveedor `azure-document-intelligence-layout` (Layout)

```json
{
  "endpoint": "https://<nombre>.cognitiveservices.azure.com/",
  "apiKey": "<clave>",
  "authMode": "ApiKey",
  "apiVersion": "2024-11-30",
  "pollIntervalMs": 1000,
  "timeoutSeconds": 120,
  "isDefault": true
}
```

> **Nota sobre `authMode`:** Con `"DefaultAzureCredential"` el campo `apiKey` se ignora y la autenticacion se realiza via Managed Identity de la Function App (sin credenciales en BD).

### 5.6.1b Alias de recurso de IA (ResourceAlias)

Cada fila de `ModeloConfigs` puede indicar, ademas del `endpoint` explicito, un `resourceAlias` que identifica el recurso fisico de IA al que pertenece el modelo. El alias no sustituye al `endpoint`: es una via alternativa de resolucion, pensada para entornos donde el endpoint aun no se conoce en el momento de dar de alta el modelo o donde se quiere centralizar el recurso por entorno sin tocar BD.

| Alias | Servicio | App Setting |
|-------|----------|-------------|
| `openai_primary` | Azure OpenAI (extraccion GPT, prompts, clasificacion GPT) | `AI__Resources__openai_primary__Endpoint` |
| `cu_primary` | Azure Content Understanding (region principal) | `AI__Resources__cu_primary__Endpoint` |
| `cu_secondary` | Azure Content Understanding (region secundaria, claves de modelo terminadas en `-we`) | `AI__Resources__cu_secondary__Endpoint` |
| `di` | Azure Document Intelligence (clasificacion y layout) | `AI__Resources__di__Endpoint` |

Regla de resolucion: el `endpoint` explicito de la fila en BD siempre gana. Si la fila no trae `endpoint` y trae `resourceAlias`, el registro resuelve el endpoint desde `AI:Resources:<alias>:Endpoint`. Si el alias no tiene App Setting configurado en ese entorno, la carga del registro lanza `InvalidOperationException`.

El alta y la modificacion de modelos (incluido el `resourceAlias`) siguen siendo una operacion de datos via Admin API o directamente en BD, sin necesidad de despliegue.

El host de Functions no lee la seccion `AI` de `appsettings.json` (ese fichero solo documenta la forma del mapa); los valores tienen que llegar como App Settings en Azure y, en ejecucion local, como entradas `Values` de `local.settings.json` con la clave `AI__Resources__<alias>__Endpoint`.

Un App Setting presente pero con valor vacio cuenta como no mapeado: produce la misma `InvalidOperationException` que si el App Setting no existiera.

### 5.6.1c Clasificador por embeddings (`clasificador.embeddings`)

Fila unica de `ModeloConfigs` con `Tipo = 5` (Embeddings), `Key = clasificador.embeddings`
y `Provider = azure-openai` (AB#100779, ADR-002). Configura la primera etapa de
clasificacion: el clasificador A (regresion logistica sobre `text-embedding-3-large`),
que corre antes del GPT y, segun el modo, solo se persiste o contesta.

```json
{
  "DeploymentName": "text-embedding-3-large-030358",
  "ResourceAlias": "openai_primary",
  "AuthMode": "DefaultAzureCredential",
  "Artefacto": { "Container": "documentai", "BlobPath": "modelos/clasificador-embeddings/v1/clasificador-embeddings-v1.json" },
  "Modo": "sombra",
  "UmbralConfianza": 0.6,
  "Restringido": { "Modo": "sombra", "UmbralMasa": 0.5, "UmbralConfianzaCondicionada": 0.8 },
  "MaxChars": 24000,
  "TimeoutSeconds": 20
}
```

| Campo | Tipo | Obligatorio | Notas |
|-------|------|-------------|-------|
| `DeploymentName` | string | Si (modo distinto de off) | Deployment de embeddings del recurso Azure OpenAI del entorno |
| `ResourceAlias` / `Endpoint` | string | Uno de los dos | Misma resolucion que 5.6.1b. `openai_primary` esta verificado para DEV; antes de activar la fila en PRE o PRO confirmar que el alias existe en el mapa `AI__Resources__*` del entorno |
| `AuthMode` / `ApiKey` | string | `ApiKey` si `AuthMode=ApiKey` | Misma semantica que los modelos de clasificacion |
| `Artefacto.Container`, `Artefacto.BlobPath` | string | Si (modo distinto de off) | Blob con el modelo exportado (manifiesto mas pesos) en la cuenta de storage de documentos del entorno |
| `Modo` | string | No | `off` (defecto), `sombra` o `hibrido`, para peticiones sin restriccion |
| `UmbralConfianza` | double | No | En `hibrido`, A contesta si su confianza TDN1 alcanza el umbral. Defecto 0,6 |
| `Restringido.Modo` | string | No | Modo propio de las peticiones con `restriccionTipologias`. Defecto `sombra`. Una fila con `Modo = off` debe llevar tambien `Restringido.Modo = off`: el script 01 lo hace, pero una edicion manual desde el Admin que solo cambie `Modo` deja activo el modo restringido |
| `Restringido.UmbralMasa`, `Restringido.UmbralConfianzaCondicionada` | double | No | Umbrales del hibrido restringido. Defectos 0,5 y 0,8. Solo actuan con un modelo `calibrado = true` |
| `MaxChars` | int | No | Recorte del texto antes de la llamada, en caracteres (el tope real del deployment son 8.192 tokens; ver el reintento por mitades en Comportamiento). Defecto 24.000. El orquestador ya colapsa los espacios y recorta a 24.000 caracteres (`EmbeddingsClasificadorConfig.MaxCharsPorDefecto`) antes de llamar a la activity, para no duplicar el markdown completo en el historial Durable: `MaxChars` solo puede bajar ese tope, un valor mayor no tiene efecto |
| `TimeoutSeconds` | int | No | Tiempo maximo de la llamada de embeddings. Defecto 20. Un endpoint colgado cuesta `TimeoutSeconds` en cada ejecucion y no abre el circuito de resiliencia (solo lo abren los 429 y los fallos HTTP); si ocurre, bajar `TimeoutSeconds` o poner la fila en `off` hasta que el endpoint responda |

Comportamiento:

- Sin fila, fila inactiva, JSON invalido, alias sin mapear o configuracion incompleta: modo
  `off` con error en el log; nunca una excepcion. Los cambios entran en 5 minutos.
- `off`: no se llama al deployment ni se descarga el artefacto. `sombra`: A se calcula y se
  persiste en `DetalleEjecucion.Clasificacion.Embeddings` sin alterar el resultado. `hibrido`:
  A contesta (`Modelo = embeddings:<version>`, `ProveedorClasif = Embeddings`) cuando llega
  al umbral y el GPT contesta en el resto. `ExpectedType` sigue mandando.
- `DetalleEjecucion.Clasificacion.RamaClasificacion` indica quien contesto: `gpt`,
  `embeddings` o `expectedtype`.
- Cualquier fallo (artefacto, 429, timeout) deriva al GPT con `Error` en el bloque. Un 429 de
  embeddings no se reintenta ni produce `PENDIENTE_REINTENTO`.
- Excepcion (AB#101245): si el deployment rechaza la entrada por superar sus 8.192 tokens
  (HTTP 400 con `maximum input length`), el cliente reintenta con la primera mitad del texto,
  hasta tres veces, y deja un warning por recorte en el log del worker. Es el mismo tratamiento
  con el que se entrenaron v1 y v2 en el Batch. Agotados los recortes, deriva al GPT con `Error`.
- El consumo se registra como `classification.embeddings` con `Modelo` = nombre del
  deployment; el catalogo `tarifas.ia` necesita una linea por deployment
  (`scripts/migrations/clasificador-embeddings/02-tarifas-embeddings-deployments.sql`).
- Alta por entorno: `scripts/migrations/clasificador-embeddings/README.md`. Analisis de la
  sombra: `scripts/analysis/sombra-embeddings.sql`. Telemetria: evento
  `Classification.Embeddings` y metrica `Classification.Embeddings.LatenciaMs`.

### 5.6.2 Resiliencia ante 429 (rate limit) en Azure OpenAI

Ante errores `429 Too Many Requests` (cuota agotada) devueltos por Azure OpenAI, las llamadas de **clasificacion GPT** y de **prompts** pasan por un componente de resiliencia que reintenta la llamada de forma controlada y, si la cuota sigue agotada, corta el circuito para no seguir golpeando el servicio.

Aplica a: clasificacion GPT y prompts. Ambos comparten circuito cuando apuntan al mismo endpoint+deployment de Azure OpenAI (misma bolsa de cuota).

Mecanismo:

1. **Reintento in-call** ante 429/500/502/503/504, respetando el header `Retry-After` (o backoff exponencial si no viene), acotado por `MaxRetryDelaySeconds`.
2. **Circuit breaker con cooldown**: tras varios fallos consecutivos el circuito abre y las siguientes llamadas fallan rapido (sin reintentar) durante el cooldown; un exito lo cierra.

Configuracion global en Functions, seccion `AzureOpenAIResilience` (app settings `AzureOpenAIResilience__*`; el host en Azure no carga `appsettings.json`, los valores de abajo son los defaults de la clase):

```json
"AzureOpenAIResilience": {
  "EnableCircuitBreaker": true,
  "CircuitBreakerFailureThreshold": 5,
  "CircuitBreakerOpenSeconds": 45,
  "MaxRetries": 3,
  "InitialRetryDelayMs": 500,
  "MaxRetryDelaySeconds": 60
}
```

| Campo | Tipo | Default | Notas |
|-------|------|---------|-------|
| `EnableCircuitBreaker` | bool | `true` | Habilita el circuit breaker. Si `false`, solo aplica el reintento in-call. |
| `CircuitBreakerFailureThreshold` | int | `5` | Fallos consecutivos que abren el circuito. |
| `CircuitBreakerOpenSeconds` | int | `45` | Duracion del cooldown con el circuito abierto (fail-fast, sin reintentar). |
| `MaxRetries` | int | `3` | Reintentos adicionales tras el primer intento (`0` = sin reintentos). |
| `InitialRetryDelayMs` | int | `500` | Delay base del backoff exponencial. |
| `MaxRetryDelaySeconds` | int | `60` | Tope del delay entre reintentos (cap aplicado sobre `Retry-After`/backoff). |

**Rollback instantaneo** al comportamiento anterior: `MaxRetries: 0` + `EnableCircuitBreaker: false`.

> Si la cuota queda agotada tras agotar reintentos/cooldown, la clasificacion GPT termina en el estado `PENDIENTE_REINTENTO` (salida limpia, documento retriable). Ver documentacion funcional/troubleshooting para el detalle de este estado y como reencolar el documento.

---

## 5.7 Configuracion de Plugins

> Los archivos `.plugins.json` son **solo seed**. En runtime, los plugins se resuelven desde la tabla `PluginTipologiaConfigs` en BD. Para modificar plugins en produccion, usar `PUT /management/plugins-tipologias/{tipologiaCodigo}` y despues `POST .../publicar`.

### 5.7.1 Estructura del Archivo de Plugins (referencia / seed)

Archivo: `config/tipologias/{tipologia-codigo}.plugins.json`

```json
{
  "tipologiaCodigo": "nota.simple.1_4",
  "plugins": [
    {
      "pluginKey": "refCatExcel",
      "pluginType": "REST",
      "enabled": true,
      "priority": 1,
      "configuration": {
        "baseUrl": "https://api.ejemplo.com/catastro",
        "method": "POST",
        "headers": {
          "Authorization": "Bearer <TOKEN>"
        },
        "bodyTemplate": "{ \"referencia\": \"{ReferenciaCatastral}\" }",
        "responseMapping": {
          "idActivo": "$.result.idActivo",
          "direccionEnriquecida": "$.result.direccion"
        },
        "returnsIdActivo": true
      },
      "retryPolicy": {
        "maxRetries": 3,
        "initialDelayMs": 500
      }
    }
  ]
}
```

### 5.7.2 Tipos de Plugin

| Tipo | `pluginType` | Configuracion especifica |
|------|-------------|------------------------|
| **REST** | `"REST"` | `baseUrl`, `method`, `headers`, `bodyTemplate`, `responseMapping` |
| **SOAP** | `"SOAP"` | `endpoint`, `soapAction`, `requestTemplate`, `responseXPath` |
| **Custom** | `"Custom"` | `assemblyPath` (ruta DLL .NET), `className`, `methodName` |

### 5.7.3 Prioridades

- **Priority 1** (critico): Si falla, detiene toda la cadena de plugins.
- **Priority 2+** (no critico): Si falla, se registra warning y continua con el siguiente.
- Ejecucion en orden ascendente de prioridad.

### 5.7.4 Retry Policy

```json
"retryPolicy": {
  "maxRetries": 3,
  "initialDelayMs": 500
}
```

Backoff exponencial: `delay = initialDelayMs * 2^(attempt - 1)`
| Intento | Delay |
|---------|-------|
| 1 | 500ms |
| 2 | 1000ms |
| 3 | 2000ms |

---

## 5.7b Configuracion de AssetResolver (Resolucion de Activo)

### 5.7b.1 Descripcion

La actividad `ObtenerActivo` permite resolver automaticamente el `IdActivo` de un documento consultando las tablas `DM_POSICION_AAII_TB` y/o `DM_POSICION_AACC_TB` del plugin AssetResolver. Se ejecuta **entre Validar e Integrar** y es **opcional** (deshabilitada por defecto).

El AssetResolver soporta **cuatro criterios de busqueda** configurables:
- **IDUFIR**: busqueda exacta por codigo IDUFIR (columna `ID_IDUFIR`).
- **Referencia Catastral**: busqueda exacta por referencia (columna `ID_REF_CATAST`).
- **Direccion fuzzy**: busqueda fuzzy por direccion con scoring (columnas `DES_NOMBRE_VIA`, `NUM_VIA`, `DES_MUNICP`, `NUM_COD_POSTAL`).
- **Direccion tipificada**: busqueda exacta/parcial por campos de direccion estructurados (filtros AND independientes en BD).

Ver contrato funcional de precedencia en [ESPECIFICACION_PLUGIN_ASSETRESOLVER.md](especificaciones/ESPECIFICACION_PLUGIN_ASSETRESOLVER.md#13-contrato-funcional-de-precedencia-de-criterios-y-propagacion-de-idactivo).

Cada criterio se puede habilitar/deshabilitar independientemente, y los resultados se combinan segun un **modo de combinacion configurable** (AND u OR).

Ademas, cuando los datos extraidos contienen una **coleccion de objetos** (un array donde cada elemento representa un activo distinto, p.ej. `DireccionPropiedades`), el AssetResolver puede resolver **un activo por cada elemento** y devolver los resultados agrupados. Ver [5.7b.6b Resolucion Multi-Activo por Colecciones](#57b6b-resolucion-multi-activo-por-colecciones-grupos).

### 5.7b.2 Habilitacion por Precedencia

```
instrucciones.assetResolver.enabled        (peticion HTTP)
  ?? tipologia.assetResolver.enabled       (config tipologia en BD)
    ?? false                                (default: deshabilitado)
```

### 5.7b.3 Configuracion en Tipologia

En la tabla `Tipologias`, el campo `ConfiguracionJson` puede incluir una seccion `assetResolver`:

```json
{
  "assetResolver": {
    "enabled": true,
    "modoCombinacionCriterios": "OR",
    "busquedaIdufirHabilitada": true,
    "busquedaReferenciaCatastralHabilitada": true,
    "busquedaDireccionHabilitada": false,
    "AAII_Search": true,
    "AACC_Search": true,
    "camposSolicitados": ["#ALL#"],
    "mapeoIdufir": ["IDUFIR", "IDUFIR_CRU", "CRU"],
    "mapeoReferenciaCatastral": ["ReferenciaCatastral", "RefCatastral"],
    "mapeoDireccionCompleta": ["Localizacion", "Direccion"],
    "mapeoDireccionNombreVia": ["NombreVia", "Calle"],
    "mapeoDireccionNumero": ["NumeroVia", "Numero"],
    "mapeoDireccionMunicipio": ["Municipio", "Localidad"],
    "mapeoDireccionCodigoPostal": ["CodigoPostal", "CP"],
    "mapeoColeccionActivos": ["DireccionPropiedades"],
    "umbralScoreDireccion": 0.75
  }
}
```

| Campo | Tipo | Default | Descripcion |
|-------|------|---------|------------|
| `enabled` | bool | `false` | Activa/desactiva la resolucion de activo para esta tipologia. |
| `modoCombinacionCriterios` | string | `"OR"` | Como combinar resultados de multiples criterios: `AND` (interseccion) u `OR` (union). |
| `busquedaIdufirHabilitada` | bool | `true` | Si `true`, incluye IDUFIR como criterio de busqueda. |
| `busquedaReferenciaCatastralHabilitada` | bool | `true` | Si `true`, incluye Referencia Catastral como criterio. |
| `busquedaDireccionHabilitada` | bool | `false` | Si `true`, habilita busqueda fuzzy por direccion. |
| `AAII_Search` | bool | `true` | Si `true`, consulta el origen AAII (`DM_POSICION_AAII_TB`). |
| `AACC_Search` | bool | `true` | Si `true`, consulta el origen AACC (`DM_POSICION_AACC_TB`). |
| `busquedaDireccionTipificadaHabilitada` | bool | `false` | Si `true`, habilita busqueda por campos tipificados (AND en BD). Requiere que el request incluya el objeto `direccionTipificada`. |
| `camposSolicitados` | string[] | `null` | Columnas a retornar por origen consultado. `#ALL#` expande a todas las columnas del origen. |
| `mapeoIdufir` | string[] | `[]` | Claves de `DatosExtraidos` donde buscar el IDUFIR. |
| `mapeoReferenciaCatastral` | string[] | `[]` | Claves de `DatosExtraidos` donde buscar la Referencia Catastral. |
| `mapeoDireccionCompleta` | string[] | `[]` | Claves para direccion completa (ej. "CALLE MAYOR 1, MADRID"). Se parsea automaticamente. |
| `mapeoDireccionNombreVia` | string[] | `[]` | Claves para nombre de via. |
| `mapeoDireccionNumero` | string[] | `[]` | Claves para numero de via. |
| `mapeoDireccionMunicipio` | string[] | `[]` | Claves para municipio. |
| `mapeoDireccionCodigoPostal` | string[] | `[]` | Claves para codigo postal. |
| `mapeoColeccionActivos` | string[] | `[]` | Claves de `DatosExtraidos` que son colecciones (array de objetos) donde cada elemento representa un activo. Se expande a un grupo de criterios por elemento; las sub-propiedades se resuelven con los mismos `mapeo*` anteriores. Ver [5.7b.6b](#57b6b-resolucion-multi-activo-por-colecciones-grupos). |
| `umbralScoreDireccion` | double | `0.75` | Score minimo [0.0-1.0] para aceptar un match por direccion. |

### 5.7b.4 Logica de Deteccion de Criterios

La resolucion de valores para cada criterio sigue esta logica:

1. **Si el criterio esta deshabilitado** (`busquedaXxxHabilitada = false`): no se intenta detectar ni usar.
2. **Si hay mapeo explicito en tipologia** (ej. `mapeoIdufir: ["IDUFIR_CRU"]`): solo se busca en esas claves de `DatosExtraidos`.
3. **Si no hay mapeo pero el criterio esta habilitado**: se usan los aliases globales del plugin (`FieldAliases`).
4. **Override por instrucciones**: `instrucciones.assetResolver.camposBusqueda.idufir` tiene precedencia absoluta.

### 5.7b.5 Modo de Combinacion de Criterios

| Modo | Comportamiento |
|------|---------------|
| `OR` (default) | Union de resultados. Si IDUFIR encuentra activo A y Direccion encuentra activo B, ambos se incluyen. |
| `AND` | Interseccion de resultados. Solo devuelve activos que coincidan en **todos** los criterios resueltos. Si algun criterio devuelve 0 resultados, el resultado final es vacio. |

**Ejemplo AND**: Si `busquedaIdufirHabilitada = true` y `busquedaDireccionHabilitada = true`, y el IDUFIR resuelve activo 5 pero la direccion no coincide con activo 5, el resultado sera `Found = false`.

### 5.7b.6 Busqueda por Direccion

Cuando `busquedaDireccionHabilitada = true`, el servicio:

1. **Resuelve la direccion** desde `DatosExtraidos` usando los mapeos configurados.
2. Si se usa `mapeoDireccionCompleta`, **parsea automaticamente** la cadena:
   - Extrae codigo postal con regex `\b\d{5}\b`.
   - Extrae numero de via con regex.
   - Separa municipio y nombre de via por coma.
3. **Calcula score fuzzy** contra cada fila de `DM_POSICION_AAII_TB` usando pesos:
   - CodigoPostal: 30%
   - Municipio: 30%  
   - NombreVia: 30%
   - Numero: 10%
4. Solo incluye activos cuyo score >= `umbralScoreDireccion`.

**Respuesta enriquecida** en `criteriosUsados.direccion`:
```json
{
  "direccionCompleta": "CALLE MAYOR 1, 28013 MADRID",
  "nombreVia": "CALLE MAYOR",
  "numero": "1",
  "municipio": "MADRID",
  "codigoPostal": "28013",
  "direccionNormalizada": "calle mayor 1 madrid 28013",
  "score": 0.92,
  "candidatosEvaluados": 1523,
  "razon": "Match encontrado con score 0.92"
}
```

### 5.7b.6b Resolucion Multi-Activo por Colecciones (Grupos)

Cuando un documento describe **varios activos a la vez** (p.ej. un array `DireccionPropiedades` con N objetos, cada uno con su `ReferenciaCatastral` y/o `Direccion`), el AssetResolver puede resolver un activo por cada elemento en lugar de un unico activo por documento.

**Activacion**: declarar en `mapeoColeccionActivos` el/los nombres de campo de `DatosExtraidos` que son colecciones de activos. Se usa el **primer campo presente** cuyo valor sea un array de objetos no vacio.

**Como funciona**:

1. El backend recorre la coleccion y genera **un grupo de criterios por elemento**. Las sub-propiedades de cada objeto (`ReferenciaCatastral`, `Direccion`, …) se resuelven con los mismos `mapeoReferenciaCatastral`, `mapeoDireccion*`, `mapeoIdufir` ya configurados.
2. Cada grupo se resuelve de forma **aislada**, aplicando dentro de el el `modoCombinacionCriterios` (AND/OR) igual que en el modo clasico.
3. La respuesta incluye `activosPorGrupo` (detalle por elemento de entrada) **ademas** de la lista plana `activos`. La lista plana **no deduplica entre grupos**: si un mismo activo responde a dos elementos, aparece en ambos grupos y dos veces en la lista plana.

**Compatibilidad**: si no se declara `mapeoColeccionActivos`, o el campo no existe / no es un array de objetos, el comportamiento es identico al modo clasico (un unico grupo a partir de los campos planos de `DatosExtraidos`).

> Los overrides globales por instrucciones (`camposBusqueda.idufir`, `camposBusqueda.referenciaCatastral`) y la direccion tipificada **no aplican** en modo multi-grupo: cada grupo se resuelve exclusivamente por los `mapeo*`.

Detalle tecnico del contrato (`Grupos` / `ActivosPorGrupo`) en [ESPECIFICACION_PLUGIN_ASSETRESOLVER.md](especificaciones/ESPECIFICACION_PLUGIN_ASSETRESOLVER.md#54-grupos-de-criterios-multi-activo).

### 5.7b.7 Ejemplos de Configuracion por Caso de Uso

#### Solo IDUFIR (comportamiento clasico)
```json
{
  "assetResolver": {
    "enabled": true,
    "busquedaIdufirHabilitada": true,
    "busquedaReferenciaCatastralHabilitada": false,
    "busquedaDireccionHabilitada": false,
    "mapeoIdufir": ["IDUFIR_CRU", "IDUFIR"]
  }
}
```

#### Solo Direccion (sin IDUFIR ni RefCatastral)
```json
{
  "assetResolver": {
    "enabled": true,
    "busquedaIdufirHabilitada": false,
    "busquedaReferenciaCatastralHabilitada": false,
    "busquedaDireccionHabilitada": true,
    "mapeoDireccionCompleta": ["Localizacion"],
    "umbralScoreDireccion": 0.75
  }
}
```

#### Todos los criterios con AND (alta precision)
```json
{
  "assetResolver": {
    "enabled": true,
    "modoCombinacionCriterios": "AND",
    "busquedaIdufirHabilitada": true,
    "busquedaReferenciaCatastralHabilitada": true,
    "busquedaDireccionHabilitada": true,
    "mapeoIdufir": ["IDUFIR_CRU"],
    "mapeoReferenciaCatastral": ["ReferenciaCatastral"],
    "mapeoDireccionCompleta": ["Localizacion"],
    "umbralScoreDireccion": 0.8
  }
}
```

#### IDUFIR + Direccion como fallback (OR)
```json
{
  "assetResolver": {
    "enabled": true,
    "modoCombinacionCriterios": "OR",
    "busquedaIdufirHabilitada": true,
    "busquedaReferenciaCatastralHabilitada": false,
    "busquedaDireccionHabilitada": true,
    "mapeoIdufir": ["IDUFIR_CRU"],
    "mapeoDireccionCompleta": ["Localizacion"],
    "umbralScoreDireccion": 0.7
  }
}
```

#### Coleccion de activos (multi-activo por grupos)
Documento con un array `DireccionPropiedades` donde cada elemento trae `ReferenciaCatastral` y `Direccion`; se resuelve un activo por elemento y la respuesta incluye `activosPorGrupo`:
```json
{
  "assetResolver": {
    "enabled": true,
    "modoCombinacionCriterios": "OR",
    "mapeoColeccionActivos": ["DireccionPropiedades"],
    "busquedaReferenciaCatastralHabilitada": true,
    "mapeoReferenciaCatastral": ["ReferenciaCatastral"],
    "busquedaDireccionHabilitada": true,
    "mapeoDireccionCompleta": ["Direccion"],
    "camposSolicitados": ["DES_SERVICER"]
  }
}
```

### 5.7b.8 Configuracion del Plugin AssetResolver

> **Onboarding local**: copia `src/backend/DocumentIA.Functions/local.settings.template.json` como `local.settings.json` y rellena los valores marcados como `""`. El fichero `local.settings.json` está ignorado por Git y nunca se versiona.

El plugin corre como proceso independiente (puerto 5006 en local). Su conexion y autenticacion se configuran en `local.settings.json` (local) o Key Vault (produccion):

```json
{
  "AssetResolver:BaseUrl": "http://localhost:5006/",
  "AssetResolver:ApiKey": "dev-local-api-key-replace-in-prod"
}
```

El plugin lee las tablas `DM_POSICION_AAII_TB` y `DM_POSICION_AACC_TB` usando la connection string `AssetResolverDb`. En produccion, el App Setting `ConnectionStrings__AssetResolverDb` se resuelve desde Key Vault `srbkvprodocai` mediante el secret `user-ods-dwh`.

En produccion, la Function App `srbappprodocai` debe llamar al plugin con estos App Settings:

```json
{
  "AssetResolver__BaseUrl": "https://srbwebpluginassetresolver.azurewebsites.net/",
  "AssetResolver__ApiKey": "@Microsoft.KeyVault(VaultName=srbkvprodocai;SecretName=AssetResolverApiKey)"
}
```

El Web App `srbwebpluginassetresolver` valida el header `X-Api-Key` contra su setting `ApiKey`, que a su vez se resuelve desde el mismo secret `AssetResolverApiKey` en Key Vault.

### 5.7b.9 Alias de Campos Globales (FieldAliases)

El plugin define aliases globales en `appsettings.json` que se usan cuando no hay mapeo explicito en la tipologia:

```json
{
  "FieldAliases": {
    "Idufir": ["IDUFIR", "IDUFIR_CRU", "CRU", "CodigoRegistroUnico"],
    "ReferenciaCatastral": ["ReferenciaCatastral", "RefCatastral", "Catastral"],
    "DireccionCompleta": ["Localizacion", "Direccion", "DireccionCompleta", "Domicilio"]
  }
}
```

**Precedencia de aliases**: mapeos de tipologia > aliases globales del plugin.

### 5.7b.10 Resultado en ContratoSalida

Cuando AssetResolver se ejecuta, `detalleEjecucion.assetResolver` contiene:

| Campo | Tipo | Descripcion |
|-------|------|------------|
| `ejecutado` | bool | `true` si el paso se ejecuto (no fue skipped). |
| `exitoso` | bool | `true` si se encontro al menos un activo. |
| `activosEncontrados` | int | Numero de activos encontrados (tras deduplicacion). |
| `criteriosUsados` | object | Detalle de criterios: `idufir`, `referenciaCatastral`, `modoCombinacionCriterios`, `direccion`, `direccionTipificada`. |
| `activos` | array | Lista de `{ idActivo, fchCierre, camposSolicitados: {} }`. |
| `camposConError` | string[] | Columnas solicitadas que no existen en la tabla. |
| `mensaje` | string | Mensaje descriptivo del resultado. |
| `duracionMs` | long | Milisegundos de ejecucion. |
| `error` | string? | Detalle de error si fallo la llamada HTTP. |
| `criterioUtilizado` | string | Descripcion textual del criterio usado (ej. "Idufir OR Direccion"). |

### 5.7b.11 Propagacion del IdActivo

- Si se encuentra **exactamente 1 activo**, su `ID_ACTIVO_SAREB` se asigna como `IdActivo` y se propaga a Integracion y persistencia.
- Si hay **0 o multiples activos**, el IdActivo no se modifica en este paso.
- El IdActivo final (integridad) refleja: `AssetResolver (unico) ?? Plugin con returnsIdActivo ?? trazabilidad.idActivo de entrada`.

---

## 5.8 Codigos de Error y Troubleshooting

### 5.8.1 Codigos HTTP

| Codigo | Endpoint | Causa | Accion |
|--------|----------|-------|--------|
| 202 | POST /api/IngestDocument | Exito — procesamiento iniciado | Hacer polling en statusQueryUri |
| 400 | POST /api/IngestDocument | Body invalido o JSON malformado | Verificar estructura ContratoEntrada |
| 401 | Cualquiera | Function Key ausente o invalida | Incluir `x-functions-key` header |
| 404 | GET statusQueryUri | instanceId no encontrado | Verificar instanceId correcto |
| 500 | Cualquiera | Error interno no controlado | Consultar logs Function App |

### 5.8.2 Estados de Error en Resultado

| Estado resultado | Causa probable | Accion |
|-----------------|---------------|--------|
| `ERROR` con mensaje "No se ha podido identificar la tipologia" | Documento no coincide con ninguna tipologia publicada | Verificar tipologias publicadas. Verificar que el documento es un PDF valido. |
| `BAJA_CONFIANZA_CLASIFICACION` | IA no alcanzo el umbral de confianza | Revisar documento manualmente. Considerar ajustar umbrales o entrenar modelo. |
| `VALIDACION_CON_ERRORES` | Campos extraidos no pasan reglas de validacion | Revisar `postproceso.inconsistencias`. Datos pueden requerir correccion. |
| `ERROR` con timeout GDC | GDC no respondio en 120s | Verificar conectividad de red a GDC. Comprobar que `GDC:Endpoint` es accesible. |
| `runtimeStatus: Failed` | Excepcion no capturada en una actividad | Consultar logs App Insights. Error critico (BD no disponible, config incorrecta). |

### 5.8.3 FAQ y Troubleshooting

**P: El documento se clasifica como tipologia incorrecta.**
R: Verificar que el modelo DI esta entrenado con ejemplos suficientes del tipo documental. Revisar `clasificacion.confianzaDI` — si es baja, el fallback GPT puede suponer incorrectamente. Considerar usar `expectedType` para omitir clasificacion.

**P: La extraccion devuelve campos vacios.**
R: Verificar que el modelo CU tiene los campos correctos configurados. Revisar `fields` y `extraction.fieldMappings` en el JSON de validacion. Comprobar que el analyzer de CU esta publicado. Si la completitud es baja, revisar los umbrales de `confidenceConfig` de la tipología y que la fila de `ModeloConfigs` con `UseAsFallback = true` de tipo Extracción esté activa y apunte a un modelo existente.

**P: Error SSL al conectar con GDC.**
R: El certificado del GDC SINTWS lo emite la CA interna de SAREB, que el host Linux no trae de serie. Desde el despliegue de AB#101553 (verificado en DEV el 2026-11-25; PRE y PRO con la siguiente release) el handler valida la cadena contra `config/certs/sareb-ca-chain.pem` (raíz y emisora de SAREB, raíz válida hasta 2040-12-16), sin comprobación de revocación, y el pipeline fija `GDC__BypassSslValidation=false`. Si el GDC cambia de CA o el PEM se queda desactualizado, `GDC__TrustedRootCertificate` (PEM) sustituye al fichero sin desplegar. `GDC__BypassSslValidation=true` es solo un interruptor de emergencia (acepta cualquier certificado, aviso `[GDC] AVISO` al arrancar; el siguiente despliegue lo devuelve a `false`). Un fichero de confianza ausente o corrupto impide arrancar el host. Hasta el despliegue, los tres entornos siguen con `true`.

**P: Plugin custom (.dll) no se encuentra.**
R: Verificar que `assemblyPath` en el plugins.json apunta a la ruta correcta. En local: ruta absoluta a `plugins/SarebEnrichments.dll`. En Azure (deploy): ruta relativa `plugins/SarebEnrichments.dll` (el script `deploy-manual.ps1` ajusta automaticamente).

**P: Timeout en GDC (120s).**
R: La actividad `SubirGDCActivity` tiene un timeout hardcoded de 120s en el orchestrator. Si GDC es lento, el resultado se marca con `gdc.exitoso=false` y `gdc.mensaje="Timeout"`, pero el documento se persiste igualmente. Verificar estado de red hacia el host GDC del entorno (pro: `srbwidp05.sareb.srb:8090`, la replica; pre: `srbwidi03.sareb.srb:8090/sintws-162`; dev: `srbwidd03.sareb.srb:8090`).

**P: "Cold start" lento en Azure.**
R: Normal en Consumption Plan (2-10s). Para reducirlo: considerar Premium Plan con warm instances, o mantener un health check periodico.
**P: AssetResolver devuelve `Found=false` con mensaje "No se encontraron criterios".**
R: Ningun criterio habilitado pudo resolver un valor desde `DatosExtraidos`. Verificar que:
- Los mapeos (`mapeoIdufir`, `mapeoDireccionCompleta`, etc.) incluyen las claves exactas que devuelve el extractor.
- O bien que `instrucciones.assetResolver.camposBusqueda.idufir` contiene el valor override.

**P: Score de direccion siempre <= 0.3.**
R: Probable discrepancia entre la cadena de entrada y los datos en `DM_POSICION_AAII_TB`. Verificar el campo `criteriosUsados.direccion.direccionNormalizada` en la respuesta. Considerar reducir `umbralScoreDireccion` a `0.5` para diagnostico o usar `mapeoDireccionNombreVia` + `mapeoDireccionMunicipio` por separado en lugar de `mapeoDireccionCompleta`.

**P: AssetResolver encuentra N>1 activos y el IdActivo no se propaga.**
R: Por diseno. La propagacion automatica solo se produce con match unico (`Count=1`). Con multiples activos, el sistema es conservador y no sobreescribe el IdActivo. Los activos encontrados estan en `detalleEjecucion.assetResolver.activos` para revision manual.

**P: La busqueda tipificada no filtra aunque se informen campos.**
R: Verificar que `busquedaDireccionTipificadaHabilitada: true` en la config de tipologia O en `instrucciones.assetResolver`. El objeto `direccionTipificada` debe llegar en el request al plugin (el orquestador lo propaga desde `instrucciones.assetResolver.camposBusqueda.direccionTipificada`).
**P: Migraciones EF no se aplican.**
R: Verificar que `RunDatabaseMigrationsOnStartup=true` en la configuracion. Si falla, aplicar manualmente:
```powershell
dotnet ef database update --project ..\DocumentIA.Data --startup-project .
```

**P: AssetResolver no encuentra el activo aunque existe en la tabla.**
R: Verificar los alias de campos. El IDUFIR se busca en `DatosExtraidos` usando las claves definidas en `mapeoIdufir` (tipologia) o `FieldAliases` (plugin). Si el campo extraido tiene un nombre diferente (ej: `CRU` en vez de `IDUFIR_CRU`), añadir ese alias en la configuracion de tipologia o en `appsettings.json` del plugin.

**P: AssetResolver devuelve multiples activos y no resuelve IdActivo.**
R: La resolucion automatica requiere match unico. Si la tabla tiene multiples registros con el mismo IDUFIR (distintas `FCH_CIERRE_DT`), se retorna el mas reciente por activo pero pueden existir multiples activos. Revisar `detalleEjecucion.assetResolver.activos` para identificar el correcto manualmente.

**P: AssetResolver devuelve `camposConError`.**
R: Los campos solicitados (`camposSolicitados`) no existen como columnas en `DM_POSICION_AAII_TB`. Verificar los nombres de columna exactos (son sensibles a mayusculas/minusculas en la configuracion). Consultar el schema de la tabla en `docs/auxiliares/DM_Posicion_AAII_TB.sql`.

---

## 5.9 Aplicacion de Administracion (Admin Blazor)

La aplicacion de Administracion `DocumentIA.Admin` es una web Blazor Server accesible en produccion en la URL:

```
https://srbwebadminprodocai.azurewebsites.net
```

En desarrollo local se levanta con:

```powershell
dotnet run --launch-profile http
# Disponible en http://localhost:5000
```

La URL base y la Function Key que usa el Admin para hablar con la Function App se configuran por entorno; el `appsettings.json` del repositorio ya **no** trae la URL de produccion:

```json
"FunctionsAdminApi": {
  "BaseUrl": "",
  "FunctionKey": ""
}
```

Sin configuracion explicita, la aplicacion apunta a `localhost`. En Azure, el pipeline `azure-pipelines-admin.yml` fija `FunctionsAdminApi__BaseUrl` con el valor correcto de cada entorno (dev/pre/prod) al desplegar.

### 5.9.0 Aviso de entorno, modo solo lectura y auditoria

Un banner fijo en la parte superior de todas las paginas del Admin muestra contra que entorno se esta trabajando. No es un elemento cosmetico: condiciona como se interpreta cualquier cambio que se vaya a hacer.

| Situacion | Color | Texto |
|-----------|-------|------|
| Entorno identificado, no productivo | Azul | `Entorno backend: Development` (o el nombre que informe el backend) |
| Entorno de produccion | Rojo | `⛔ ENTORNO: PRODUCCIÓN` |
| Backend no accesible o no publica su entorno | Ambar | `⚠ Backend no accesible` / `⚠ Entorno del backend sin identificar` |

Un entorno sin identificar se trata siempre como advertencia (ambar), nunca como estado normal: el aviso solo tranquiliza cuando sabe de verdad contra que entorno se trabaja.

Si la sesion no tiene un usuario autenticado, el banner añade el sufijo `· solo lectura (sin usuario autenticado)`.

**Modo solo lectura sin usuario autenticado.** EasyAuth esta activo en los tres entornos (DEV desde 2026-08-06, PRE y PRO desde 2026-09-04), asi que este modo es hoy una salvaguarda: si el Admin no recibe identidad, todas las operaciones de escritura (crear, editar, publicar, retirar, activar, borrar tipologias, modelos, prompts o configuracion de plugins) se rechazan con el mensaje:

> «Modo solo lectura: no hay un usuario autenticado, así que no es posible registrar quién realiza el cambio. Active la autenticación del Admin (App Service Authentication) para poder modificar la configuración.»

Las consultas (listar, ver detalle, comparar versiones, auditoria) siguen funcionando con normalidad. La comprobacion vive en la capa de servicios del Admin (no en las paginas), para que ninguna vista pueda saltarsela por omision. En desarrollo local (`localhost`) esta restriccion no aplica. En cuanto se activa la autenticacion del entorno, el modo solo lectura se desactiva solo.

**Auditoria con usuario real.** El usuario que queda registrado en la auditoria de tipologias, plugins, modelos y prompts es el que informa la cabecera `X-MS-CLIENT-PRINCIPAL-NAME` inyectada por App Service Authentication. Sin autenticacion activa se registra `no-autenticado`; en desarrollo local, `dev-<usuario del sistema>`. Los literales antiguos `ADMIN-UI` y `admin` ya no se usan.

### 5.9.1 Seccion Tipologias

Permite ver, crear, editar, publicar y archivar tipologias. Cada tipologia dispone de cuatro pestanas de edicion:

| Pestana | Contenido |
|---------|----------|
| **Info** | Nombre, familia, descripcion, version, estado (Borrador/Publicada/Archivada). |
| **Config JSON** | JSON de configuracion completo (proveedor extraccion, clasificacion, campos esperados, umbrales). |
| **Validacion JSON** | JSON de reglas de validacion (tipos de regla, severidades, campos requeridos). |
| **Prompt** | Prompt GPT usado en extraccion o clasificacion por fallback. |

Ademas, en el detalle se incluyen capacidades EP5:

| Bloque | Objetivo |
|--------|----------|
| **Comparar versiones (A-2)** | Ver diferencias entre dos versiones de la misma familia. |
| **Auditoria (A-3)** | Revisar cambios por usuario/accion con timestamp UTC. El usuario es el real de la sesion (ver 5.9.0), no un literal generico. |

Publicar, retirar y pasar a borrador (draft) una tipologia muestran un dialogo de confirmacion con el impacto antes de ejecutar la accion.

### 5.9.1a Comparar Versiones con Filtro Rapido (A-2)

El comparador permite:

1. Seleccionar version izquierda y derecha.
2. Ejecutar **Comparar** para obtener resumen (`Total`, `Added`, `Removed`, `Modified`).
3. Aplicar **Filtro rapido por ChangeType**:
  - `Todos`
  - `Añadidos` (`added`)
  - `Eliminados` (`removed`)
  - `Modificados` (`modified`)
4. Expandir una fila con **Ver** para inspeccionar valores `Izquierda` y `Derecha`.

Endpoints implicados:

- `GET /management/tipologias/{id}/versions`
- `GET /management/tipologias/{id}/diff/{otherId}`

Notas operativas:

- El filtro actua en cliente sobre el resultado ya recibido del endpoint diff.
- Si el filtro no tiene resultados, se muestra el mensaje "No hay cambios para el filtro seleccionado".
- Al lanzar una nueva comparacion, el filtro vuelve a `Todos` para evitar confusiones.

### 5.9.2 Editor JSON — Modo Pantalla Completa

Todos los editores JSON del Admin (`Config JSON`, `Validacion JSON`, etc.) disponen de un boton **Maximizar / Minimizar** en la barra de herramientas del editor.

- **Maximizar**: expande el editor a pantalla completa (overlay fijo con `z-index: 2000`). El editor ocupa todo el viewport menos una franja para la barra de herramientas. Permite leer y editar JSONs extensos con comodidad.
- **Minimizar**: restaura el editor a su tamano original embebido en la pagina.

El boton se encuentra alineado a la derecha de la barra de modos (Arbol / Codigo / Vista / Texto). El editor refresca su layout al cambiar de modo para evitar artefactos visuales.

### 5.9.3 Seccion Modelos

Permite registrar y gestionar los modelos de IA disponibles (Azure Document Intelligence, Azure Content Understanding, Azure OpenAI) de los seis tipos de `TipoModelo` (Clasificacion, Extraccion, Prompt, Layout, Tarifas y Embeddings); el editor del Admin ofrece los cuatro primeros, y las filas de tarifas y del clasificador por embeddings se mantienen por script (`scripts/migrations/costes-ia/`, `scripts/migrations/clasificador-embeddings/`). Cada modelo tiene un `key` unico que se referencia desde el JSON de configuracion de las tipologias.

- **Editar** funciona igual para los cuatro tipos, incluidos los modelos de tipo Layout (antes de esta correccion, editar un modelo Layout creaba un duplicado en vez de actualizar el existente).
- **Borrar** es un desactivado logico (soft-delete: `Activo=false`), no un borrado fisico. El dialogo de confirmacion lo indica explicitamente: "Desactivar modelo".
- El **JSON de configuracion** que se ve y edita en el Admin trae los campos sensibles (claves cuyo nombre contiene `apikey`, `password`, `secret` o `accountkey`, de forma recursiva) enmascarados como `"***"`. Al guardar sin tocar esos campos, el valor enmascarado se conserva tal cual estaba en BD (round-trip seguro): no hace falta reintroducir la clave para guardar otros cambios. Si se sustituye `"***"` por un valor nuevo, ese valor pasa a ser el almacenado.
- El tipo **Tarifas** no es un modelo invocable: es el catalogo de precios de IA. Hay una unica fila, con clave `tarifas.ia`, cuyo JSON contiene una linea por modelo fisico y fecha de vigencia. Se edita como cualquier otro modelo, pero afecta al importe que se calcula en todas las ejecuciones posteriores. Ver [MANUAL_COSTES_IA.md](manuales/MANUAL_COSTES_IA.md) antes de tocarlo.

### 5.9.4 Seccion Configuracion Consulta

Vista consolidada, de solo consulta, del estado de configuracion del sistema: tipologias (totales y por estado), modelos, plugins e informacion del entorno de la Function App. Esta pantalla ya no muestra la cadena de conexion SQL del sistema.

### 5.9.5 Seccion Prompts de Clasificacion

Pagina `/admin/prompts` ("Gestión de Prompts de Clasificación"). Gestiona los prompts versionados que usa la clasificacion jerarquica GPT (placeholders como `{TDN1_CATALOG}`, `{TDN2_CATALOG}`, `{DOCUMENT_TEXT}`), independientes del prompt propio de cada tipologia (pestaña "Prompt" de 5.9.1).

- El listado muestra, por cada `PromptKey`: version, estado (**Activo** / **Draft**), descripcion, fecha de publicacion y tamaño.
- **La version activa es inmutable.** Pulsar "Editar" sobre un prompt cuya ultima version esta activa no la modifica: abre una nueva version en borrador con el mismo contenido, titulada "Nueva versión draft — `{clave}` v`{version}`". Los cambios se guardan en esa nueva version.
- **Activar** una version desactiva automaticamente la version activa anterior de la misma clave. Pide confirmacion, indicando que la version actual quedara desactivada.
- **Eliminar** solo esta disponible sobre versiones en borrador (no sobre la version activa) y pide confirmacion; la accion no se puede deshacer.
- El historial de versiones permite **Restaurar** (rollback) cualquier version anterior, que pasa a ser la activa.
- La validacion de contenido es solo de longitud (10-16000 caracteres); los placeholders no se validan automaticamente, para permitir iteracion flexible del prompt.

### 5.9.6 Plugins y catalogos TDN1/TDN2

Ademas de las secciones anteriores, el Admin incluye:

- **Plugins por tipologia** (`/plugins-tipologias`): editar la configuracion de plugins de una tipologia y **Publicar**/**Retirar** requieren confirmacion previa con el impacto de la accion.
- **Catalogo TDN1** (`/catalogotdn1`) y **Catalogo TDN2**: alta, edicion y borrado de los codigos de primer y segundo nivel usados por la clasificacion jerarquica GPT (ver 5.1.3 y RN7 en el analisis funcional). Borrar un codigo pide confirmacion ("Esta accion no se puede deshacer").

### 5.9.7 Seccion Costes

Pagina `/costes`. Entrada **Cuadro de costes** del menu de navegacion (AB#101127). Es la vista de coste de IA agregado y por ejecucion, con los mismos filtros del Monitor (rango de fechas, tipologia, estado, flujo, solicitante y busqueda libre).

- **Totales del periodo**: coste, tokens, paginas y numero de ejecuciones con coste.
- **Desglose** por actividad, por tipologia y por modelo, para ver donde se concentra el gasto.
- **Evolucion diaria** del coste en el rango seleccionado.
- **Listado de ejecuciones** con su coste, paginado, con enlace al detalle. El detalle muestra el desglose por llamada de esa ejecucion.
- **Ejecuciones estimadas**: las anteriores a la puesta en marcha de la medicion se rellenaron de forma retroactiva a partir de la volumetria persistida. Van marcadas y se pueden excluir con el conmutador de estimados. Son una estimacion, no facturacion.
- **Rango personalizado** (AB#100284): ademas de las ventanas relativas, el desplegable Rango ofrece *Personalizado* con dos fechas Desde/Hasta, inclusivas y en hora peninsular, precargadas con el mes en curso. Sirve para sacar el coste de un mes natural o de cualquier periodo cerrado. La misma opcion existe en el Monitor, donde ademas pausa el auto-refresco mientras el rango sea fijo.
- **Mes en curso** (AB#101128): opcion del desplegable Rango, tras *Ultimas 24 horas*. Va desde las 00:00 del dia 1 del mes en hora peninsular hasta ahora y se recalcula en cada consulta, asi que se actualiza sola al cambiar de mes. Costes arranca en *Mes en curso* y el Monitor en *Ultimas 24 horas*. Con *Mes en curso* el auto-refresco del Monitor no se pausa, porque no es un rango fijo.

Aviso de lectura: DEV y PRE usan sus propias cuentas de IA desde septiembre de 2026 y PRO las suyas; la suma de un entorno es una estimacion por tarifa de lista, no la factura. Hasta septiembre de 2026 los tres entornos compartian la cuenta de IA de produccion.

### 5.9.8 Reutilizaciones por duplicado en el Monitor

Desde AB#100258, cada peticion que el sistema resuelve devolviendo el resultado de una ejecucion anterior (deduplicacion por SHA256) queda registrada como una fila propia, y el Monitor (entrada **Monitor** del menu, ruta `/monitor-v2`; la ruta `/monitor` de la version anterior se conserva sin entrada de menu, AB#101127) la distingue:

- **Por defecto no se muestran** ni cuentan: quedan fuera del listado, de los KPIs, del histograma, de la matriz y de la seccion de costes, porque no son ejecuciones de IA. Las cifras que el Monitor mostraba antes no cambian.
- **Filtro "Reutilizadas"** con tres valores: *Excluir* (por defecto), *Incluir* y *Solo reutilizadas*.
- En el listado llevan el **badge "Reutilizada"**, y el boton del contrato JSON esta deshabilitado en esas filas con el texto "el contrato es el de la ejecucion #X", con enlace a la original.
- En el **detalle** de una reutilizacion aparece el banner "Servida reutilizando la ejecucion #X del <fecha>", ademas de sus datos propios (fecha, solicitante, `InstanceId`, `OperationId`, duracion real). En el detalle de la original, el bloque "Reutilizada N veces" lista las peticiones que la aprovecharon.
- Dos **KPIs** nuevos sobre la misma ventana: *peticiones servidas por reutilizacion* y *coste evitado* (suma del coste medido de las ejecuciones originales reutilizadas).

Detalle completo del mecanismo en [MANUAL_DEDUPLICACION.md](manuales/MANUAL_DEDUPLICACION.md).

---

## 5.10 Referencias

| Documento | Contenido |
|-----------|-----------|
| [03_DISENO_TECNICO_DETALLADO.md](03_DISENO_TECNICO_DETALLADO.md) | Contratos API completos con JSON de ejemplo |
| [INFRAESTRUCTURA_REAL_DESPLEGADA.md](infraestructura/INFRAESTRUCTURA_REAL_DESPLEGADA.md) | Infraestructura desplegada, app settings y secretos por entorno |
| [RELEASE_MANAGEMENT.md](procedimientos/RELEASE_MANAGEMENT.md) | Despliegue y release DEV → PRE → PRO |
| [CONTRATO_API_HTTP.md](contratos/CONTRATO_API_HTTP.md) | Contrato API original detallado |
| [CONFIANZA_AGREGADA.md](referencias/CONFIANZA_AGREGADA.md) | Logica de calculo de confianza |
| [MANUAL_COSTES_IA.md](manuales/MANUAL_COSTES_IA.md) | Coste de IA por ejecucion: que se mide, tarifas, consulta y relleno retroactivo |
| [MANUAL_DEDUPLICACION.md](manuales/MANUAL_DEDUPLICACION.md) | Deduplicacion por SHA256: flags, reutilizacion de ejecuciones, traza de las reutilizaciones y su visibilidad en el Monitor |
