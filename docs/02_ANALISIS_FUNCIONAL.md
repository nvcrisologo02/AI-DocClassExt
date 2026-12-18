# 2. Analisis Funcional — DocumentIA

> Última revisión: 2026-11-22 (AB#101447, contraste con el orquestador, los triggers, el contrato de la API y los documentos 01, 03 y de infraestructura revisados el mismo día). El sistema está en operación desde julio de 2026 (v1.0.0 en PRO el 2026-10-08). Corregidos: fuente `blobPath` (blob-first), orden del pipeline, tipología no resuelta (`NO_CLASIFICADO`), `PENDIENTE_REINTENTO` por cuota (no se persiste), `nivelClasificacion` (`TDN1_TDN2`), formatos aceptados y tamaño, retención de blobs (implementada), región de la IA y plan de la Function App. Modelo generativo por entorno: DEV `gpt-5.6-luna` (ADR-004, desde el 2026-11-20); PRE y PRO `gpt-4o-mini` (= gpt-4.1-mini) hasta la siguiente release; las menciones a GPT-4o-mini describen PRE y PRO. Faltan como casos de uso los endpoints de markdown, el healthcheck y la limpieza de blobs, y los flujos `classificationOnly`, `restriccionTipologias`, `PAGINAS_EXCEDIDAS` y `EXTRACCION_INCOMPLETA` (los 10 estados están en CONTRATO_API_HTTP §5). Comprobado el 2026-11-23 (AB#101449) contra Azure DevOps, Azure, App Insights y BD: estado de los epics (la numeración EP de este documento no coincide con la de Azure DevOps), plan de hosting EP1, duración típica, umbrales por tipología (223 de 233 tipologías activas en DEV y 203 de 213 en PRE y PRO llevan `confidenceConfig`, todas con `clasifUmbralFallback` 0.85) y límite de tamaño de entrada; la cobertura de tests no se mide en el proyecto.
>
> Ultima actualizacion anterior: 2026-03-31  
> Proyecto: AI DocClassExt — SAREB

---

## 2.1 Descripcion del Problema de Negocio

SAREB (Sociedad de Gestion de Activos procedentes de la Reestructuracion Bancaria) gestiona una cartera de activos inmobiliarios que genera un volumen elevado de documentacion legal y tecnica: notas simples registrales, tasaciones, escrituras, certificados energeticos, contratos de arrendamiento, entre otros.

**Situacion actual (antes de DocumentIA):**
- La clasificacion documental es manual: un operador identifica el tipo de documento y lo archiva en el Gestor Documental Corporativo (GDC).
- La extraccion de datos clave (finca registral, titulares, cargas, valores de tasacion) se realiza manualmente o con plantillas rigidas.
- Los errores de clasificacion y extraccion generan reprocesos, retrasos y riesgos regulatorios.
- No existe validacion automatica de datos extraidos (NIF invalidos, fechas incoherentes, referencias catastrales erroneas).
- La trazabilidad end-to-end es limitada.

**Solucion DocumentIA:**
Un pipeline automatizado de IA que recibe un documento PDF, lo clasifica, extrae datos estructurados, los valida, los enriquece con fuentes externas, los archiva en GDC y persiste resultados con auditoria completa. Todo accesible via API REST para integracion con sistemas existentes de SAREB.

---

## 2.2 Actores del Sistema

```mermaid
flowchart LR
    subgraph Actores
        SCA["fa:fa-server Sistema Cliente API<br/>(Automatizacion interna SAREB)"]
        ADM["fa:fa-user-cog Administrador<br/>(Equipo tecnico / negocio)"]
        NEG["fa:fa-briefcase Negocio SAREB<br/>(Consumidor final de datos)"]
    end

    subgraph Sistemas
        DIA["DocumentIA"]
        GDC["GDC SINTWS<br/>(Gestor Documental)"]
        AI["Azure AI Services"]
        EXT["Sistemas Externos<br/>(Atlas, Catastro)"]
    end

    SCA -->|"Envia documentos"| DIA
    ADM -->|"Configura tipologias,<br/>modelos, plugins"| DIA
    DIA -->|"Datos estructurados<br/>+ confianza"| NEG
    DIA --> GDC
    DIA --> AI
    DIA --> EXT
```

| Actor | Tipo | Descripcion |
|-------|------|------------|
| **Sistema Cliente API** | Sistema | Cualquier sistema de SAREB que envie documentos al pipeline via `POST /api/IngestDocument`. Puede ser un proceso batch, un portal web o un flujo RPA. |
| **Administrador** | Persona | Miembro del equipo tecnico o de negocio que gestiona tipologias, modelos AI y plugins desde el portal Admin (Blazor) o directamente via API `/management/*`. |
| **Negocio SAREB** | Persona | Consumidor final de los datos extraidos y clasificados. No interactua directamente con DocumentIA; consume los resultados a traves de GDC, SQL o reportes. |
| **GDC SINTWS** | Sistema externo | Gestor Documental Corporativo de SAREB. Recibe documentos clasificados via SOAP. |
| **Azure AI Services** | Sistema externo | Proveedores de IA: Document Intelligence, Content Understanding, OpenAI. |
| **Plugins externos** | Sistema externo | Servicios REST/SOAP para enriquecimiento (catastro, atlas, Excel de referencias). |

---

## 2.3 Casos de Uso Principales

```mermaid
flowchart TB
    SCA["Sistema Cliente API"]
    ADM["Administrador"]

    subgraph DocumentIA["DocumentIA"]
        CU1["CU1: Ingestar documento<br/>para procesamiento"]
        CU2["CU2: Consultar estado<br/>de procesamiento"]
        CU3["CU3: Gestionar<br/>tipologias"]
        CU4["CU4: Gestionar<br/>modelos AI"]
        CU5["CU5: Configurar plugins<br/>por tipologia"]
        CU6["CU6: Consultar<br/>tipologias publicadas"]
        CU8["CU8: Gestionar prompts<br/>de clasificacion"]
    end

    SCA --> CU1
    SCA --> CU2
    SCA --> CU6
    ADM --> CU3
    ADM --> CU4
    ADM --> CU5
    ADM --> CU8
```

### CU1: Ingestar Documento para Procesamiento

| Campo | Detalle |
|-------|---------|
| **Actor principal** | Sistema Cliente API |
| **Precondicion** | Debe informarse exactamente una fuente de documento: `documento.content.base64` (Base64), `documento.blobPath` (documento ya subido a Blob, modo blob-first) **o** `documento.objectIdGDC` (documento ya archivado en GDC). Function Key valida (si endpoint protegido). |
| **Postcondicion** | Documento clasificado, datos extraidos, validados, enriquecidos, archivado en GDC, persistido en BD. |

**Flujo normal:**
1. Cliente envia `POST /api/IngestDocument` con documento en Base64, `blobPath` **o** `objectIdGDC`, e instrucciones opcionales.
2. Sistema genera `instanceId` y devuelve `statusQueryUri` para polling.
3. Orchestrator ejecuta pipeline: Calcular clave de intencion → Normalizar → Verificar duplicado (y seleccion de la ejecucion reutilizable) → Preparar documento para clasificacion → Subir blob → Clasificar (embeddings en sombra en DEV) → Resolver tipologia → [si se excede el limite de paginas, cierra en `PAGINAS_EXCEDIDAS`] → Extraer (+ markdown) → Prompt → Validar → ObtenerActivo → Integrar → Subir GDC → Persistir (21 activities; detalle en 03 §3.1).
4. Cliente consulta `statusQueryUri` hasta obtener estado `Completed`.
5. Respuesta final incluye: datos extraidos, confianza global, estado calidad, auditoria.

**Flujos alternativos:**

| Condicion | Comportamiento |
|-----------|---------------|
| Entrada por `objectIdGDC` con checksum existente en BD | Pre-dedupe por MD5 (metadata GDC) y retorno temprano con última ejecución si `forceReprocess=false`. |
| Entrada por `objectIdGDC` sin checksum/duplicado en BD | Descarga documento desde GDC y continúa pipeline normal. |
| Documento duplicado (SHA256 ya existe en BD) | Si `forceReprocess=false`: retorna resultado anterior cacheado con `ReutilizadaPorDuplicado=true` y **registra la peticion como ejecucion reutilizada** (fila propia sin contrato ni coste, vinculada a la original) para que sea visible en el Monitor (AB#100258). |
| ExpectedType informado | Omite clasificacion (confianza=1.0), usa la tipologia indicada directamente. |
| Confianza clasificacion < umbral | Estado final `BAJA_CONFIANZA_CLASIFICACION`. No extrae ni valida. Con tipologia de catalogo el contrato se devuelve pero no se persiste fila en `DocumentoEjecuciones`; con tipologia virtual TDN1 si se persiste. |
| Tipologia no resoluble | Estado final `NO_CLASIFICADO` (AB#100178; antes `ERROR` con mensaje "No se ha podido identificar la tipologia"). Si la peticion pidio prompt o resumen, se ejecutan igualmente antes de cerrar: no dependen de que el documento sea clasificable. |
| Documento en formato Office (XLSX, PPTX, DOCX) o imagen | Se procesa con normalidad. El recorte por paginas se omite (solo aplica a PDF) y el documento completo se envia a Document Intelligence Layout por `BlobPath`, que autodetecta el formato y devuelve markdown. En Office se extrae el texto embebido; **no** se hace OCR de imagenes incrustadas, por lo que una presentacion hecha de capturas de pantalla producira poco o ningun texto. |
| Prompt, resumen o clasificacion GPT solicitados y el documento no tiene texto (Document Intelligence responde sin contenido) | Estado final `SIN_CONTENIDO_DOCUMENTO`. No se invoca al modelo. Antes de esta guarda se le llamaba con el contenido vacio y devolvia respuestas del tipo "No has incluido el documento" que se persistian como resumen valido con confianza 1.0. |
| El texto del documento no se pudo obtener (timeout o error HTTP de Document Intelligence, formato rechazado, ejecucion sin blob ni base64) | Estado final `PENDIENTE_REINTENTO` si la causa es transitoria (timeout, 429, 5xx, o analisis de Document Intelligence terminado en `failed` o `canceled` por un fallo del servicio tras agotar los reintentos del proveedor, AB#100950) o `ERROR` en el resto, con `MensajeError = "No se pudo obtener el texto del documento: <motivo>"`. El documento puede tener contenido: la accion es reintentar o revisar la infraestructura, no reclamar al remitente (AB#100880). |
| Cuota de Azure OpenAI agotada durante la clasificacion GPT (limite de peticiones excedido, tras reintentos automaticos) | Estado final `PENDIENTE_REINTENTO`. Este desenlace no se persiste (AB#100178): el cliente recibe el contrato y no queda fila en `DocumentoEjecuciones`, asi que no es localizable desde el Monitor ni reencolable desde BD; el cliente reenvia la peticion. Solo el `PENDIENTE_REINTENTO` por texto no obtenido con causa transitoria (AB#100880) si se persiste. Desenlace limpio y retriable: el documento no se pierde ni queda en error definitivo, solo pospone la clasificacion para reprocesarse mas tarde. Operacion puede identificarlo y reencolar el documento; se distingue de `NO_CLASIFICADO` (documento genuinamente no clasificable) y de `ERROR` (fallo no recuperable). Ver RN3. |
| Cuota de Azure OpenAI agotada durante un prompt de enriquecimiento (no en la clasificacion) | El prompt devuelve un resultado degradado de forma controlada; no bloquea el pipeline ni marca el documento como `PENDIENTE_REINTENTO`. |
| Extraccion con baja completitud | Activa el fallback GPT (modelo generativo del entorno: `gpt-5.6-luna` en DEV, `gpt-4o-mini` en PRE y PRO) para campos faltantes. |
| Plugin critico (Priority=1) falla | Detiene cadena de plugins. Datos parciales se preservan. |
| AssetResolver habilitado y activo encontrado | `ObtenerActivoActivity` resuelve IdActivo desde `DM_POSICION_AAII_TB` antes de la integracion. |
| AssetResolver sin resultados | Paso se completa sin IdActivo; plugins posteriores pueden resolverlo. |
| GDC timeout (>120s) | Marca `Timeout` en SubirGDC, continua a persistencia. |
| Excepcion no controlada | Estado final `ERROR` con mensaje de excepcion. Persiste lo capturado hasta ese punto. |

### CU2: Consultar Estado de Procesamiento

| Campo | Detalle |
|-------|---------|
| **Actor principal** | Sistema Cliente API / Desktop |
| **Flujo** | `GET statusQueryUri` (Durable Functions built-in). Retorna `runtimeStatus` (Pending/Running/Completed/Failed) + `customStatus` con timeline de actividades. |
| **customStatus en Running** | `{ estado, actividadActual, actividadesTotales, actividadesCompletadas[], duracionTotalMs, actividades[{nombre, estado, duracionMs, fallbackActivado}] }` |

### CU3: Gestionar Tipologias

| Campo | Detalle |
|-------|---------|
| **Actor principal** | Administrador |
| **Precondicion** | Requiere usuario autenticado (ver RN8); sin autenticacion, el Admin opera en modo solo lectura y estas operaciones se rechazan. |
| **Endpoints** | `GET/POST/PUT /management/tipologias`, `POST .../publicar`, `POST .../retirar`, `POST .../draft` |
| **Ciclo de vida** | Draft → Published → Retired. Solo tipologias Published estan activas para clasificacion. Publicar, retirar y volver a borrador piden confirmacion explicita en el Admin. |
| **Datos gestionados** | Codigo, nombre, version, umbrales, modelos asociados, prompt GPT y `ConfiguracionJson` persistido en BD. Los JSON fisicos son seed/referencia, no fuente operativa. |

### CU4: Gestionar Modelos AI

| Campo | Detalle |
|-------|---------|
| **Actor principal** | Administrador |
| **Precondicion** | Requiere usuario autenticado (ver RN8); sin autenticacion, el Admin opera en modo solo lectura y estas operaciones se rechazan. |
| **Endpoints** | `GET /management/modelos/{tipo}`, `POST /management/modelos`, `PUT .../modelos/{id}`, `DELETE .../modelos/{id}` |
| **Tipos** | Clasificacion, Extraccion, Prompt, Layout |
| **Datos** | Key unica, provider, modelo, `ConfiguracionJson` en la tabla `ModeloConfigs`, activo/inactivo. Los campos sensibles del `ConfiguracionJson` (`apiKey`, `password`, `secret`, `accountKey`, de forma recursiva) se devuelven siempre enmascarados como `"***"` en todas las respuestas; al guardar, si el campo llega como `"***"` se conserva el valor almacenado (round-trip seguro), de forma que editar sin tocar la clave no la destruye. |
| **Baja** | `DELETE` es un soft-delete (`Activo=false`): el modelo no se borra fisicamente. Pide confirmacion ("Desactivar modelo"). |

### CU5: Configurar Plugins por Tipologia

| Campo | Detalle |
|-------|---------|
| **Actor principal** | Administrador |
| **Precondicion** | Requiere usuario autenticado (ver RN8); sin autenticacion, el Admin opera en modo solo lectura y estas operaciones se rechazan. |
| **Endpoints** | `GET/PUT /management/plugins-tipologias/{codigo}`, `POST .../publicar`, `POST .../retirar` |
| **Datos** | `ConfiguracionJson` en BD con array de plugins: pluginKey, pluginType (REST/SOAP/Custom), enabled, priority, configuration, retryPolicy. Publicar y retirar piden confirmacion explicita en el Admin. |

### CU6: Consultar Tipologias Publicadas

| Campo | Detalle |
|-------|---------|
| **Actor principal** | Sistema Cliente / Desktop / Batch |
| **Endpoint** | `GET /api/tipologias` (Anonymous) |
| **Respuesta** | Lista de tipologias publicadas. Cada item: `identificador` (`{codigo}@{version}`), `nombre` y `extraction` (booleano = `ConfiguracionJson.Extraction.Enabled`). |
| **Nota** | El campo `extraction` permite a los consumidores filtrar tipologias segun si tienen extraccion habilitada. El batch de extraccion (`DocumentIA.Batch`) solo muestra las que tienen `extraction: true`. Retrocompatible: clientes antiguos (Desktop) que solo leen `identificador`/`nombre` no se ven afectados. |

### CU7: Obtener Activo desde Documento

| Campo | Detalle |
|-------|---------|
| **Actor principal** | Sistema (automatico dentro del pipeline) |
| **Precondicion** | Documento extraido con datos que contienen IDUFIR o Referencia Catastral. AssetResolver habilitado en tipologia o instrucciones. |
| **Postcondicion** | Si se encuentra un activo unico, `IdActivo` queda resuelto y se propaga a Integracion y persistencia. |
| **Descripcion** | La actividad `ObtenerActivoActivity` consulta la tabla `DM_POSICION_AAII_TB` del plugin AssetResolver usando los datos extraidos (IDUFIR y/o Referencia Catastral). Los campos de busqueda se resuelven por alias configurables (mapeo en tipologia o configuracion global). |
| **Precedencia** | `instrucciones.assetResolver.enabled` > `tipologia.assetResolver.enabled` > deshabilitado (default) |
| **Resultado** | `detalleEjecucion.assetResolver` con activos encontrados, criterios usados, campos solicitados y duracion. |
| **Si no hay match** | `assetResolver.exitoso = false`, `activos = []`, pipeline continua sin IdActivo desde este paso. |
| **Si hay match multiple** | Se retornan todos los activos pero no se resuelve IdActivo automaticamente (requiere match unico). |

### CU8: Gestionar Prompts de Clasificacion

| Campo | Detalle |
|-------|---------|
| **Actor principal** | Administrador |
| **Precondicion** | Requiere usuario autenticado (ver RN8); sin autenticacion, el Admin opera en modo solo lectura y estas operaciones se rechazan. |
| **Endpoints** | `GET/POST /management/prompts`, `GET .../by-key/{promptKey}`, `PUT .../prompts/{id}`, `PUT .../prompts/{id}/activate`, `POST .../prompts/rollback`, `DELETE .../prompts/{id}` |
| **Datos gestionados** | `PromptTemplate` versionado por `promptKey` + `version` (estado Activo/Draft, contenido de 10 a 16000 caracteres, usuario y fecha de creacion/actualizacion/publicacion). Son los prompts que usa la clasificacion jerarquica GPT (TDN1/TDN2), independientes del prompt propio de cada tipologia (gestionado en CU3). |
| **Regla clave** | La version activa es inmutable (ver RN9): no admite `PUT`/`DELETE` directos (403 Forbidden). Editar un prompt activo desde el Admin crea una nueva version en borrador con el contenido copiado; al activarla, la version anterior pasa a Draft automaticamente. |
| **Postcondicion** | Como mucho una version activa por `promptKey`; la clasificacion GPT que referencia esa clave usa siempre el contenido de la version activa. |

### CU9: Monitorizar Ejecuciones (Monitor del Admin)

| Campo | Detalle |
|-------|---------|
| **Actor principal** | Administrador |
| **Endpoints** | `GET /management/ejecuciones` (listado paginado), `GET /management/ejecuciones/agregados` (KPIs + serie diaria), `GET /management/ejecuciones/{guid}/detalle` |
| **UI** | Pagina `/monitor-v2` del Admin, entrada **Monitor** del menu (AB#101127; la ruta `/monitor` de la version anterior se conserva sin entrada de menu): KPIs, lecturas de proceso y calidad, grafico de serie temporal, tabla paginada con fila desplegable y modal con el JSON completo del contrato de salida (copiar URL, copiar JSON, descargar). Cada ejecucion es enlazable por `/monitor-v2/{guid}`. |
| **Filtros** | Rango de fechas relativo (default: ultimos 7 dias), mes en curso (desde las 00:00 del dia 1 en hora peninsular hasta ahora, recalculado en cada consulta; AB#101128) o personalizado con Desde/Hasta inclusivos en hora peninsular (AB#100284; con rango fijo el auto-refresco se pausa), tipologia, estado, flujo, solicitante (`submittedby`, el `trazabilidad.submittedBy` de la peticion) y busqueda libre por nombre de documento o GUID. Un unico filtro gobierna KPIs, grafico y tabla; la consulta y los agregados se calculan en servidor. |
| **Nota** | El solicitante mostrado/filtrado usa `DocumentoEjecuciones.SubmittedBy` con fallback al `SubmittedBy` del documento (`COALESCE`), para cubrir ejecuciones anteriores a la migracion de 2026-08-05. |

---

### CU10: Conocer el Coste de IA de una Ejecucion

| Aspecto | Detalle |
|---------|---------|
| **Actor** | Responsable de operacion, analista de costes |
| **Objetivo** | Saber lo que ha costado procesar un documento y donde se va el gasto de IA |
| **Precondicion** | Catalogo de tarifas cargado (`ModeloConfigs`, `Tipo=4`, clave `tarifas.ia`) |
| **Flujo principal** | 1. Cada llamada a un servicio de IA registra su consumo (tokens o paginas) y el modelo fisico usado. <br/>2. La actividad correspondiente aplica la tarifa vigente en la fecha de la ejecucion. <br/>3. El orquestador acumula los consumos y calcula el agregado. <br/>4. `PersistirActivity` graba el total, los tokens y el desglose por actividad. <br/>5. Si la peticion trae `instrucciones.incluirCostes`, el bloque viaja en la respuesta. |
| **Flujo alternativo A** | Un modelo sin tarifa en el catalogo: el consumo se registra con sus cifras, el coste queda a nulo y el agregado se marca como incompleto indicando que modelos faltan. La ejecucion no falla. |
| **Flujo alternativo B** | Reutilizacion por duplicado: no hay consumo propio. El bloque llega a cero, marcado, con el coste de la ejecucion original aparte para no contar dos veces el mismo gasto. La fila de reutilizacion se graba con coste nulo, los agregados la excluyen y Admin muestra aparte el **coste evitado** (suma del coste medido de las originales reutilizadas). |
| **Postcondicion** | La ejecucion queda con su coste en BD y consultable desde la seccion `/costes` del Admin |
| **Alcance** | Solo servicios de IA. No incluye almacenamiento, computo ni red |

---

## 2.4 Reglas de Negocio Criticas

### RN1: Deduplicacion por SHA256 y clave de intencion

Regla vigente desde v1.1.0 (ADR-003, `docs/decisiones/ADR-003-reutilizacion-duplicado-clave-intencion.md`).

- Antes de procesar, se calcula SHA256 del documento y se busca en BD.
- Una ejecucion historica del mismo documento solo se reutiliza si tiene la misma **clave de intencion**: modo
  (`classificationOnly`), `nivelClasificacion`, universo de tipologias, `expectedType` y modelo de clasificacion
  efectivo. La identidad es exacta: una historica "mas completa" no sirve a una peticion "menor". Ademas debe cubrir
  al menos las paginas pedidas y usar el mismo modelo de extraccion.
- Una historica en estado de fallo (`ERROR`, `PENDIENTE_REINTENTO`, `SIN_CONTENIDO_DOCUMENTO` y variantes) nunca se
  reutiliza.
- Si no hay historica compatible, el documento **se procesa** como una ejecucion mas y
  `detalleEjecucion.motivoNoReutilizacion` dice por que (`sin-historica`, `clave-distinta`,
  `modelo-extraccion-distinto`, `paginas-insuficientes`, `contrato-invalido`, `historica-fallida`). En modo estricto
  (`Dedup__ModoEstricto = true`, el defecto) ya no se emite `DUPLICADO`.
- Si la historica sirve pero no trae el resumen o el prompt pedidos, se ejecuta solo ese paso sobre su markdown.
- Si existe y `forceReprocess=true`, se reprocesa completamente.
- `SkipDuplicateCheck=true` omite la verificacion (procesamiento incondicional).
- `Dedup__ModoEstricto = false` es solo vuelta atras temporal a la regla anterior (modo y nivel, con recurso a la
  ultima ejecucion con contrato y `DUPLICADO` vacio sin historica). Detalle en `docs/manuales/MANUAL_DEDUPLICACION.md`.
- **Toda peticion servida por reutilizacion deja traza propia** (AB#100258): una fila en `DocumentoEjecuciones` con
  `ReutilizadaPorDuplicado = 1`, sin contrato ni coste, vinculada por `EjecucionOriginalId` a la ejecucion reutilizada
  y con el `InstanceId`/`OperationId`/solicitante de la llamada actual. Su `EstadoFinal` es el de la original
  (reutilizar un `ERROR` sigue contando como error). Una reutilizacion nunca se reutiliza: no hay cadenas.
- Las reutilizaciones **no son ejecuciones de IA**: el Monitor, los KPIs y los costes las excluyen por defecto y las
  muestran aparte (recuento y coste evitado). El consumidor externo del procedimiento por IdActivo sigue recibiendo
  las mismas filas salvo que pida `@IncluirReutilizadas = 1`.
- Registrar la traza nunca puede convertir en error una peticion ya resuelta: si falla, se loguea y la respuesta
  reutilizada se devuelve igual.

### RN2: Umbrales de Confianza Configurables

La confianza se evalua en cascada con prioridad:

```
Instrucciones de la peticion (request)
  → Configuracion de la tipologia publicada en BD
    → Configuracion global del servidor (appsettings)
```

| Umbral | Significado | Default |
|--------|------------|---------|
| `clasifUmbralFallback` | Confianza minima de DI para NO activar fallback GPT en clasificacion | 0.6 (server) / 0.85 (tipologia) |
| `extracUmbralFallback` | Completitud minima de CU para NO activar fallback GPT en extraccion | 0.5 (`MinFieldsRatio` del modelo del registro) / sin default en la tipologia (`null`; las tipologias de Nota Simple en BD fijan 0.9) |
| `umbralOK` | Confianza global minima para estado calidad "OK" | 0.85 |
| `umbralRevision` | Confianza global minima para estado calidad "REVISION" (entre revision y error) | 0.70 |

Los campos de una tipologia pueden declarar `avoidConfidence: true`. Estos campos quedan fuera del calculo
del score de confianza de extraccion y de `CamposBajaConfianza`, pero siguen contando para completitud,
campos requeridos y `DatosExtraidos`. `MetricasDebug.ConfianzaPorCampo` mantiene la confianza original de
todos los campos, y `CamposExcluidosConfianza` lista los campos excluidos del score.

### RN3: Confianza Global

```
ConfianzaGlobal = MIN(ConfianzaClasificacion, ConfianzaExtraccion, ConfianzaValidacion)
```

| ConfianzaGlobal | EstadoCalidad |
|----------------|--------------|
| >= umbralOK (0.85) | `OK` |
| >= umbralRevision (0.70) | `REVISION` |
| < umbralRevision | `ERROR` |

**Excepcion — cuota de Azure OpenAI agotada:** cuando la clasificacion GPT no puede completarse por falta de cuota
(ver CU1), el resultado final es `Estado = PENDIENTE_REINTENTO` aunque `EstadoCalidad` se marque como `ERROR`
(confianzas a 0). Es un caso diferenciado: se trata como reintento pendiente, no como fallo definitivo, y la
agregacion de metricas no lo contabiliza como un error real de clasificacion.

### RN4: Severidades de Validacion

| Severidad | Impacto |
|-----------|---------|
| `Error` | Reduce ConfianzaValidacion. Se reporta en Inconsistencias. Detiene validacion del campo (por optimizacion). |
| `Warning` | Se reporta en Validaciones. No impide procesamiento. |
| `Info` | Informativo. No impacta confianza. |

Si hay errores de validacion, el estado final es `VALIDACION_CON_ERRORES` en lugar de `OK`.

### RN5: Ciclo de Vida de Tipologias

```mermaid
stateDiagram-v2
    [*] --> Draft : Crear nueva
    Draft --> Published : Publicar
    Published --> Retired : Retirar
    Retired --> Draft : Reactivar como borrador
    Published --> Draft : Despublicar
```

Solo las tipologias en estado `Published` son usadas por el pipeline de clasificacion y estan visibles en `GET /api/tipologias`.

### RN6: Plugins por Prioridad

- Los plugins se ejecutan en orden ascendente de prioridad (`Priority=1` primero).
- Si un plugin con `Priority=1` (critico) falla, se detiene la cadena completa.
- Plugins no criticos: error se loguea como warning, se continua con el siguiente.

### RN7: Clasificacion Jerarquica GPT (nivelClasificacion)

Cuando se informa `instrucciones.classification.nivelClasificacion` (`"TDN1"` o `"TDN1_TDN2"`, con guion bajo; cualquier otro valor devuelve 400):

1. **D2 — Force provider GPT**: el sistema fuerza `classification.provider = "gpt"` automaticamente, independientemente
   de lo que se haya indicado en la peticion o configuracion de tipologia.
2. **D1 — Clasificacion parcial (`clasificacionParcial = true`)**:
   - Si la clasificacion GPT retorna un **codigo TDN1 conocido** del catalogo: se asigna `identificacion.tdn1` y el
     **pipeline continua normalmente** (extraccion, validacion, plugins). Solo se establece el nivel TDN1 detectado.
   - Si la clasificacion GPT retorna una **tipologia no mapeada al catalogo** (`tipologia = "Desconocido"`):
     el pipeline **se detiene**, extraccion y validacion se omiten, `resultado.estado = "OK"`, y
     `identificacion.propuestaTipologia` contiene la propuesta libre del modelo.
3. **D4 — Markdown pre-procesado**: si se informa `instrucciones.classification.markdown`, ese texto gana
   siempre en `MarkdownResolver` (fuente `Caller`) y no se llama a Document Intelligence Layout. Util en
   integraciones batch que ya tienen el markdown extraido. Ver GUIA_CLASIFICACION_DOCUMENTOS.md §3.3.
4. **D7 — Clave de deduplicacion extendida**: el campo `nivelClasificacion` forma parte de la clave de deduplicacion.
   Desde v1.1.0 la clave es la clave de intencion de ADR-003 (modo, nivel, universo de tipologias, `expectedType` y
   modelo de clasificacion). Ver RN1.
5. **Confianza dinamica self-reported**: GPT reporta su propia certeza sobre cada clasificacion mediante un campo
   `confianza` (0.0-1.0) en el JSON de respuesta. El sistema extrae este valor y lo usa como `ConfianzaClasificacion`
   final. Si GPT no reporta confianza, se aplica fallback a 0.9 para mantener compatibilidad con versiones anteriores.
   Esta confianza se refleja en:
   - `output.DetalleEjecucion.Clasificacion.Confianza`
   - Logs: `ConfianzaSelfReported` vs `ConfianzaFinal`
   - Calculo de `ConfianzaGlobal` (ver RN3)
- Cada plugin puede devolver `DatosEnriquecidos` que se mergean acumulativamente en `DatosFinales`.
- Un plugin con `returnsIdActivo=true` puede resolver/sobreescribir el `IdActivo` del documento.

### RN7b: Resolucion de Activo (AssetResolver)

- La actividad `ObtenerActivo` se ejecuta entre Validar e Integrar, solo si esta habilitada.
- Habilitacion por precedencia: `instrucciones.assetResolver.enabled ?? tipologia.assetResolver.enabled ?? false`.
- **Tres criterios de busqueda independientes**, cada uno habilitado/deshabilitado por configuracion:
  - **IDUFIR** (`busquedaIdufirHabilitada`, default `true`): busqueda exacta en `DM_POSICION_AAII_TB.ID_IDUFIR`.
  - **Referencia Catastral** (`busquedaReferenciaCatastralHabilitada`, default `true`): busqueda exacta en `ID_REF_CATAST`.
  - **Direccion** (`busquedaDireccionHabilitada`, default `false`): busqueda fuzzy con scoring en columnas de direccion.
- **Modo de combinacion** (`modoCombinacionCriterios`): `OR` (union, default) o `AND` (interseccion de resultados).
- Los alias de campos se resuelven por precedencia: mapeos de la tipologia > configuracion global (`FieldAliases`).
- Si un criterio esta deshabilitado, no se intenta detectar ni usar, incluso si hay aliases globales.
- Si se encuentra exactamente 1 activo, su `ID_ACTIVO_SAREB` se asigna como `IdActivo` del documento.
- Si se encuentran 0 o multiples activos, no se resuelve IdActivo en este paso (puede ser resuelto por plugins posteriores).

### RN8: Modo de Acceso del Portal Admin (autenticacion y auditoria)

- Las operaciones de escritura del Admin (crear/editar/publicar/retirar/activar/eliminar tipologias, modelos, prompts y configuracion de plugins) requieren una identidad de usuario autenticada.
- La identidad se resuelve desde la cabecera `X-MS-CLIENT-PRINCIPAL-NAME`, inyectada por App Service Authentication (EasyAuth) cuando esta activa en el Admin desplegado en Azure.
- Estado el 2026-11-22: EasyAuth activo en el Admin de DEV, PRE y PRO (DEV desde el 2026-08-06; PRE y PRO desde el 2026-09-04), con acceso por grupo `GSEC-DocumentIA-Admin-<ENV>`.
- Si EasyAuth no estuviera activo, el Admin opera en **modo solo lectura**: las consultas siguen funcionando, pero cualquier escritura se rechaza, porque no hay forma de auditar quien realizo el cambio. En desarrollo local (`localhost`) esta restriccion no aplica: el usuario se identifica automaticamente con el usuario del sistema operativo (prefijo `dev-`).
- Sin identidad (entornos desplegados sin EasyAuth activo), la auditoria registra el usuario como `no-autenticado`. Los literales antiguos `ADMIN-UI`/`admin` ya no se usan.

### RN9: Versionado Inmutable de Prompts de Clasificacion

- Cada `PromptTemplate` (clave + version) tiene estado Activo o Draft. Solo puede existir una version activa por clave.
- Una version activa es **inmutable**: no admite `PUT`/`DELETE` directos (`403 Forbidden`). Para cambiar su contenido hay que crear una nueva version en borrador (con el contenido copiado) y activarla; al activarla, la version anterior pasa a Draft automaticamente.
- Activar una version y eliminar una version en borrador son operaciones que requieren confirmacion explicita en el Admin.
- La validacion de contenido es unicamente de longitud (10-16000 caracteres); los placeholders (`{TDN1_CATALOG}`, `{DOCUMENT_TEXT}`, etc.) no se validan automaticamente, para permitir iteracion flexible del prompt.

---

## 2.5 Glosario de Terminos del Dominio

| Termino | Definicion |
|---------|-----------|
| **Tipologia** | Tipo documental configurable (ej: nota-simple, tasacion, resumen-documental). Tiene codigo, version, umbrales y configuracion de extraccion/validacion/plugins. |
| **Nota Simple** | Extracto del Registro de la Propiedad que informa sobre la situacion juridica de una finca (titulares, cargas, dominio). Tipologia principal del sistema: `nota-simple@1.4`. |
| **Tasacion** | Informe de valoracion de un inmueble realizado por una sociedad de tasacion. |
| **Confianza** | Metrica [0.0-1.0] que indica el grado de certeza de la IA sobre su resultado. Se calcula por clasificacion, extraccion y validacion. |
| **ConfianzaAgregada / ConfianzaGlobal** | MIN(confianza clasificacion, confianza extraccion, confianza validacion). |
| **EstadoCalidad** | Clasificacion del resultado final: OK (>=0.85), REVISION (>=0.70), ERROR (<0.70). Umbrales configurables por tipologia. |
| **PENDIENTE_REINTENTO** | Estado final de un documento cuya clasificacion GPT se ha pospuesto porque la cuota de Azure OpenAI estaba agotada (limite de peticiones excedido) tras los reintentos automaticos. Es un desenlace limpio y retriable, no un fallo definitivo: el documento debe reprocesarse mas tarde. Se diferencia de `NO_CLASIFICADO` (el documento no encaja en ninguna tipologia) y de `ERROR` (fallo no recuperable). Operacion puede identificarlo y reencolar el documento; el Monitor del portal Admin lo muestra con un aviso visual. |
| **SIN_CONTENIDO_DOCUMENTO** | Estado final de un documento para el que se pidio una clasificacion GPT, un prompt o un resumen y Document Intelligence respondio sin texto: el documento no tiene contenido legible (escaneado sin OCR, pagina en blanco). El modelo no se invoca y no se persiste resumen: es preferible un fallo explicito a un resumen inventado sobre un documento que el sistema nunca llego a leer. Reservado al documento vacio de verdad: si fallo la obtencion del texto el estado es `ERROR` o `PENDIENTE_REINTENTO` con el motivo (AB#100880). |
| **CorrelationId** | UUID que vincula todas las operaciones de una misma peticion para trazabilidad end-to-end. Auto-generado si no se informa. |
| **IdActivo** | Identificador del activo inmobiliario de SAREB asociado al documento. Puede venir en la peticion o ser resuelto por un plugin de enriquecimiento. |
| **IdGDC** | Identificador del objeto en el Gestor Documental Corporativo tras la subida exitosa. |
| **Matricula** | Codigo de clasificacion GDC que define donde se archiva el documento (ej: `AI-01-NOTS-01`). |
| **Finca Registral** | Numero de inscripcion de una finca en el Registro de la Propiedad. Campo clave en Notas Simples. |
| **IDUFIR / CRU** | Codigo Registral Unico de 14 digitos que identifica una finca de forma univoca a nivel nacional. |
| **Referencia Catastral** | Codigo de 20 caracteres que identifica un inmueble en el Catastro. Validado por `CatastralReferenceValidator`. |
| **NIF/NIE/CIF** | Documentos de identidad fiscal espanoles. Validados algoritmicamente por `NifValidator`. |
| **GDC SINTWS** | Servicio SOAP del Gestor Documental Corporativo de SAREB (host prod: srbwidp04.sareb.srb:8090; dev: srbwidd03.sareb.srb:8090). |
| **Fallback** | Mecanismo automatico que redirige al proveedor alternativo (GPT) cuando el primario (DI/CU) tiene baja confianza o falla. |
| **Plugin** | Componente de integracion extensible (REST, SOAP o DLL .NET custom) que enriquece datos extraidos con fuentes externas. |
| **AssetResolver** | Plugin HTTP que consulta la tabla `DM_POSICION_AAII_TB` para resolver el activo inmobiliario (IdActivo). Soporta tres criterios: IDUFIR, Referencia Catastral y Direccion (fuzzy scoring). Criterios configurables con AND/OR. |
| **DM_POSICION_AAII_TB** | Tabla SQL Server con la posicion de activos AAII de SAREB (~160 columnas). PK compuesta: `(ID_ACTIVO_SAREB, FCH_CIERRE_DT)`. Campos clave de busqueda: `ID_IDUFIR` (14 chars), `ID_REF_CATAST` (32 chars). |
| **ObtenerActivoActivity** | Actividad del pipeline que invoca al AssetResolver via HTTP para resolver el activo asociado al documento. Se ejecuta entre Validar e Integrar. |
| **Circuit Breaker** | Patron de resiliencia que abre el circuito tras N fallos consecutivos, impidiendo nuevas llamadas hasta que se restablezca el servicio. |

---

## 2.6 Requisitos Funcionales

| ID | Requisito | Criterio de Aceptacion | Estado |
|----|-----------|----------------------|--------|
| RF01 | El sistema debe clasificar automaticamente el tipo documental de un PDF | Devuelve `TipologiaDetectada` con confianza >= 0.6. Soporta fallback a GPT si confianza DI baja. | DONE |
| RF02 | El sistema debe extraer campos estructurados de documentos clasificados | Devuelve `DatosExtraidos` como diccionario clave-valor. Campos alineados con configuracion de tipologia. | DONE |
| RF03 | El sistema debe detectar documentos duplicados por SHA256 | Si SHA256 existe en BD y `forceReprocess=false`, retorna resultado cacheado sin reprocesar. El contrato devuelto lleva el `instanceId`/`operationId` de la llamada actual y `detalleEjecucion.ejecucionOriginalGuid` apunta a la ejecucion reutilizada. | DONE |
| RF04 | El sistema debe validar datos extraidos contra reglas configurables | Ejecuta ValidationEngine con reglas JSON por tipologia. Devuelve errores/warnings/info. | DONE |
| RF05 | El sistema debe soportar multiples tipologias con configuracion independiente | Cada tipologia tiene su propia configuracion de extraccion, validacion, plugins y umbrales. | DONE |
| RF06 | El sistema debe subir documentos al GDC via SOAP | `SubirGDCActivity` envia documento al GDC con matricula y metadata. Soporta timeout de 120s. | DONE |
| RF07 | El sistema debe enriquecer datos via plugins configurables | PluginFactory crea REST/SOAP/Custom plugins. Ejecucion por prioridad con retry. | DONE |
| RF08 | El sistema debe persistir resultados y auditoria en BD | `PersistirActivity` guarda DocumentoEntity, ResultadoProcesamientoEntity, DocumentoEjecucionEntity, AuditoriaEntity. Cada ejecucion registra ademas el solicitante (`SubmittedBy` de la trazabilidad de entrada). | DONE |
| RF09 | El sistema debe exponer progreso de procesamiento en tiempo real | customStatus con timeline de actividades consultable via statusQueryUri. | DONE |
| RF10 | El sistema debe soportar gestion CRUD de tipologias via API | Endpoints `/management/tipologias` con ciclo Draft→Published→Retired. | DONE |
| RF11 | El sistema debe soportar gestion de modelos AI (clasificacion, extraccion, prompt, layout) | Endpoints `/management/modelos` con CRUD y activacion. | DONE |
| RF12 | El sistema debe ejecutar prompts libres configurables por tipologia y resumen por defecto controlado | PromptActivity con OpenAI, configurable via `promptConfig` en tipologia JSON. El resumen ejecutivo por defecto se devuelve en `Resumen`; el prompt propio/ad-hoc se mantiene en `ResultadoPrompt`. | DONE |
| RF13 | El sistema debe soportar versionado de tipologias | Resolucion `nota-simple` → default version, `nota-simple@1.4` → version especifica. | DONE |
| RF14 | El sistema debe calcular hashes SHA256, MD5 y CRC32 para integridad | NormalizarActivity calcula los tres hashes. SHA256 usado para deduplicacion, MD5 para GDC. | DONE |
| RF15 | El sistema debe proteger datos personales segun GDPR/LOPD | Masking de datos sensibles, cifrado en reposo, retencion configurable. | DESCARTADO (EP7 Removed) |
| RF16 | El sistema debe resolver el activo inmobiliario desde datos extraidos | `ObtenerActivoActivity` consulta `DM_POSICION_AAII_TB` via AssetResolver. Devuelve `IdActivo` si match unico. Habilitacion configurable por tipologia/instrucciones. | DONE |
| RF17 | El sistema debe permitir excluir campos del score de confianza de extraccion por tipologia | `avoidConfidence: true` en un campo lo excluye del score y de `CamposBajaConfianza`, manteniendo completitud y trazabilidad en `ConfianzaPorCampo`. | DONE |
| RF18 | El sistema debe permitir monitorizar ejecuciones desde el Admin | Monitor con consulta en servidor: KPIs, serie temporal diaria, paginacion, filtros (rango, tipologia, estado, flujo, solicitante, busqueda) y detalle enlazable por GUID con el contrato de salida completo. Ver CU9. | DONE |
| RF19 | El sistema debe registrar el coste economico y el consumo de tokens de cada llamada a un servicio de IA | Cada ejecucion persiste `CosteIAEur`, `TokensIA` y el desglose por actividad; el detalle por llamada viaja en el contrato. Solo servicios de IA. Ver CU10. | DONE |
| RF20 | El coste debe devolverse en la salida solo si el llamador lo pide | `instrucciones.incluirCostes` (defecto `false`). El bloque se calcula y persiste siempre; sin el parametro la salida es identica a la anterior a la funcionalidad. | DONE |
| RF21 | El sistema debe permitir consultar los costes agregados desde el Admin | Seccion `/costes`, entrada «Cuadro de costes» del menu (AB#101127), con los filtros del Monitor: totales del periodo, desglose por actividad, tipologia y modelo, evolucion diaria y listado con coste por ejecucion. | DONE |
| RF22 | Toda peticion servida por deduplicacion debe dejar traza propia y ser visible en el Monitor sin alterar las metricas de operacion | Fila en `DocumentoEjecuciones` con `ReutilizadaPorDuplicado = 1` y `EjecucionOriginalId`, sin contrato ni coste, idempotente por `InstanceId`. Monitor: excluidas por defecto, filtro tri-estado (excluir/incluir/solo), badge, detalle en ambos sentidos y KPIs de reutilizaciones y coste evitado. SP por IdActivo con `@IncluirReutilizadas` (defecto 0). Verificado en DEV con `run-validacion-dedup.ps1` (DUP-01..05). Ver RN1. | DONE |
| RF23 | El markdown persistido de un documento debe poder consultarse sin repetir el procesamiento | `GET /api/documentos/{sha256}/markdown` y `GET /api/ejecuciones/{guid}/markdown` (Function Key) sirven el texto de `Documentos.NormalizacionMarkdownGzip` con `ETag` de cobertura, `304` y entrega gzip sin recomprimir. Solo lectura de BD, sin Layout. Cubre el detalle del Monitor y las respuestas reutilizadas, que no llevan el markdown en el contrato. Se descarto un flag de entrada porque el markdown pesa cientos de KB y Durable serializa el output en Storage. Validado en DEV el 2026-10-16 (AB#100971). | DONE |

---

## 2.7 Requisitos No Funcionales

| ID | Categoria | Requisito | Criterio | Estado |
|----|-----------|-----------|----------|--------|
| RNF01 | Rendimiento | Pipeline completo en < 120s para un documento tipico | Medido por `DocumentIA.Duracion.Total`. GDC timeout 120s. | CUMPLIDO (PRO, 30 días hasta el 2026-11-23: 958 ejecuciones, mediana 21,7 s, percentil 90 42,3 s, máximo 164 s) |
| RNF02 | Disponibilidad | Function App con SLA >= 99.95% | Plan de App Service de la Function App (ver INFRAESTRUCTURA_REAL_DESPLEGADA.md; no es Consumption). Durable Functions tolerante a reinicios. | Plan EP1 (Elastic Premium) en DEV, PRE y PRO comprobado el 2026-11-23; la cifra de SLA es la que publica Microsoft para Functions en planes distintos de Consumption |
| RNF03 | Escalabilidad | Soportar procesamiento concurrente de multiples documentos | Durable Functions escala automaticamente. Sin estado compartido entre instancias. | CUMPLIDO |
| RNF04 | Seguridad | Autenticacion en todos los endpoints de gestion | `AuthorizationLevel.Function` (x-functions-key) en ingesta, markdown y `Admin_*`; `Anonymous` solo en `PostHealthcheck` y `GetTipologiasPublicadas`. Admin con EasyAuth y grupo de seguridad. Identidad administrada en uso para IA y Key Vault. | CUMPLIDO |
| RNF05 | Seguridad | Credenciales nunca en codigo fuente | API Keys en configuration/Key Vault. SSL bypass solo configurable explicitamente. | CUMPLIDO |
| RNF06 | Auditabilidad | Cada operacion registrada en tabla Auditoria | PersistirActivity escribe AuditoriaEntity con accion, nivel, mensaje, timestamp. | CUMPLIDO |
| RNF07 | Extensibilidad | Anadir nueva tipologia sin cambiar codigo | Registro/configuracion en BD via Admin portal o Admin API. JSON fisico solo como seed/plantilla. Sin recompilacion. | CUMPLIDO |
| RNF08 | Observabilidad | Telemetria en Application Insights | Structured logging + Application Insights SDK. Metricas custom por actividad. | CUMPLIDO |
| RNF09 | Resiliencia | Tolerancia a fallos en servicios externos | Circuit breaker + retry exponencial en plugins, GDC y llamadas a Azure OpenAI (clasificacion GPT y prompts). Ante cuota agotada, la clasificacion produce el desenlace limpio y retriable `PENDIENTE_REINTENTO` en vez de un error crudo. Fallback IA automatico. | CUMPLIDO |
| RNF10 | Mantenibilidad | Cobertura de tests unitarios >= 70% en modulos criticos | 191 ficheros de test (Unit, Admin, AssetResolver, E2E). Validacion, plugins, configuracion bien cubiertos. | Sin medición de cobertura: ni los pipelines ni el repo la recogen (comprobado el 2026-11-23) |

---

## 2.8 Mapeo de User Stories

### Epics y User Stories

| Epic | Nombre | Estado | User Stories |
|------|--------|--------|-------------|
| **EP1** | Ingesta y orquestacion | DONE | HU1, HU2 |
| **EP2** | Clasificacion y extraccion AI | DONE | HU3, HU4 |
| **EP3** | Validacion y motor de reglas | DONE (AB#98368, comprobado el 2026-11-23) | HU5, HU6 |
| **EP4** | Persistencia y auditoria | DONE | HU7 |
| **EP5** | Configuracion y tipologias | DONE (AB#98375, comprobado el 2026-11-23) | HU8, HU9, HU10 |
| **EP6** | Observabilidad y pruebas | DONE (AB#98406, comprobado el 2026-11-23) | HU11 |
| **EP7** | Proteccion de datos / GDPR | REMOVED (fuera de alcance actual) | HU12 |
| **EP8** | Mantenimiento Blob | IMPLEMENTADO (`BlobCleanupTimerTrigger`, AB#100868) | HU13 |
| **EP9** | GDC integracion completa | Sin epic propio en Azure DevOps (comprobado el 2026-11-23: ninguno de los 30 epics del proyecto es de GDC; el «EP 9» de Azure DevOps es AB#98692, mantenimiento de blobs, Done) | — |
| **EP10** | Resolucion de Activo | DONE | HU14 |

### Detalle de User Stories

| ID | Titulo | Descripcion | Criterio de Aceptacion | Estado |
|----|--------|------------|----------------------|--------|
| HU1 | Ingesta de documentos via API | Como sistema cliente, quiero enviar un documento via POST para que sea procesado automaticamente. | Endpoint acepta JSON con `documento.content.base64` o `documento.objectIdGDC`, devuelve `instanceId` y `statusQueryUri`. | DONE |
| HU2 | Seguimiento en tiempo real | Como usuario del Desktop, quiero ver el progreso del procesamiento con actividades en tiempo real. | customStatus muestra timeline con estado/duracion por actividad. Polling cada 2s. | DONE |
| HU3 | Clasificacion con fallback | Como sistema, quiero que la clasificacion use DI y si la confianza es baja, recurra a GPT. | Fallback automatico cuando confianza < umbral. Flag `FallbackLLM=true` en resultado. | DONE |
| HU4 | Extraccion multi-proveedor | Como sistema, quiero extraer campos usando CU con fallback a GPT si la completitud es baja. | ConfigurableExtraerDataProvider enruta segun config. Fallback automatico. | DONE |
| HU5 | Validacion por reglas | Como negocio, quiero que los datos extraidos se validen contra reglas de NIF, fechas, rangos, etc. | ValidationEngine con 11 tipos de regla. Severidades Error/Warning/Info. | DONE |
| HU6 | Configuracion de reglas JSON | Como administrador de tipologias, quiero definir reglas de validacion en JSON sin cambiar codigo. | Archivos `{tipologia}.validation.json` con campos, tipos de regla y severidades. | DONE |
| HU7 | Persistencia completa | Como sistema, quiero que cada procesamiento quede guardado en BD con auditoria. | Documentos, resultados, ejecuciones, plugins y validaciones persistidos. | DONE |
| HU8 | Gestion de tipologias | Como administrador de tipologias, quiero crear, editar, publicar y retirar tipologias desde un portal. | CRUD + lifecycle Draft→Published→Retired via API y Blazor Admin. | DONE |
| HU9 | Versionado de tipologias | Como administrador de tipologias, quiero manejar multiples versiones de una tipologia simultanamente. | Resolucion `familia@version`. Default version configurable. | DONE |
| HU10 | Configuracion de plugins | Como administrador de tipologias, quiero asignar y configurar plugins de integracion por tipologia. | Endpoints `/management/plugins-tipologias`. JSON con priority, retry, enabled. | DONE |
| HU11 | Observabilidad | Como operador, quiero metricas y logs en Application Insights para diagnosticar problemas. | Structured logging, telemetria AI SDK, metricas por actividad en seguimiento. | IN PROGRESS |
| HU12 | Proteccion GDPR | Como responsable de datos, quiero cifrado de datos sensibles y politica de retencion. | AES-256-GCM en campos PII, retencion configurable, masking en logs. | REMOVED (fuera de alcance actual) |
| HU13 | Mantenimiento blob | Como operador, quiero politicas de retencion de blobs para gestionar almacenamiento. | Retencion por temporizador (`BlobCleanupTimerTrigger`, cron `BlobRetentionCleanupCron`, parametrizable). Lifecycle rules de Storage comprobadas el 2026-11-23 en los tres entornos: `delete-temp` (prefijo `temp`, 7 días) y `documents-clasif-7d` (prefijo `documents-clasif/`, 7 días); no hay archivado por antigüedad. En PRO esa comprobación se hizo sobre `srbstgprodocai`, que la aplicación no usa: la regla `documents-clasif-7d` está en la cuenta real de los recortes (`srbstgproapppdocai`) desde el 2026-12-18 (AB#101780). | IMPLEMENTADO |
| HU14 | Resolucion de activo | Como sistema, quiero resolver automaticamente el IdActivo del documento consultando la tabla `DM_POSICION_AAII_TB` usando IDUFIR, Referencia Catastral y/o Direccion. | `ObtenerActivoActivity` busca en AssetResolver con tres criterios configurables (habilitar/deshabilitar cada uno). Soporta AND/OR. Si match unico, `IdActivo` se propaga. Ver [ESPECIFICACION_PLUGIN_ASSETRESOLVER.md](especificaciones/ESPECIFICACION_PLUGIN_ASSETRESOLVER.md). | DONE |

---

## 2.9 Restricciones del Sistema

| Restriccion | Detalle |
|------------|---------|
| **GDPR/LOPD** | Los documentos pueden contener datos personales (NIF, nombres, direcciones). Este requisito regulatorio se mantiene, pero su implementación funcional (EP7) queda fuera del alcance actual (`Removed` en ADO el 2026-05-26). |
| **Formatos aceptados** | PDF (el recorte por paginas solo aplica a PDF), XLSX, PPTX, DOCX e imagenes (sin OCR de imagenes incrustadas). Puede recibirse como Base64 sin saltos de línea (RFC 4648), por `documento.blobPath` o desde GDC vía `documento.objectIdGDC`. |
| **Tamaño maximo** | El base64 inline queda limitado por Durable Functions y Storage; para documentos grandes usar `documento.blobPath` (blob-first, implementado: el trigger vuelca el base64 a blob y lo pone a `null`). Límite de la plataforma: 210 MB por petición HTTP en el plan Premium (límites de servicio de Azure Functions, consultados el 2026-11-23). |
| **Timeouts** | GDC: 120s (hardcoded en orchestrator). Servicios AI: configurable por proveedor (DI: 120s, GPT: 30-60s, CU: configurable). |
| **Conectividad GDC** | Requiere acceso de red al host GDC del entorno (prod: `srbwidp04.sareb.srb:8090`; dev: `srbwidd03.sareb.srb:8090`). SSL bypass configurable para certificado CA corporativo no confiado en Linux. |
| **Region Azure** | Function App y mayoria de servicios en West Europe. En PRO, Azure OpenAI y CU primario en Sweden Central con CU secundario en West Europe; DEV y PRE tienen IA propia en West Europe (ver 01 e INFRAESTRUCTURA_REAL_DESPLEGADA.md). |
| **Plan de hosting** | Function App en plan de App Service (no Consumption; SKU EP1 Elastic Premium en DEV, PRE y PRO, comprobado el 2026-11-23). Timeout maximo por ejecucion segun `host.json`; el HTTP trigger responde 202 y el cliente hace polling. |
| **Idioma** | Documentos en espanol. Prompts GPT y reglas de validacion asumen idioma espanol. |

---

## 2.10 Referencias

| Documento | Contenido |
|-----------|-----------|
| [01_ARQUITECTURA_SISTEMA.md](01_ARQUITECTURA_SISTEMA.md) | Arquitectura tecnica, ADRs, despliegue |
| [03_DISENO_TECNICO_DETALLADO.md](03_DISENO_TECNICO_DETALLADO.md) | Diagramas de flujo, secuencia, modelo ER |
| [CAUSISTICAS_NOTA_SIMPLE_1_4.md](referencias/CAUSISTICAS_NOTA_SIMPLE_1_4.md) | Casuisticas especificas de Nota Simple 1.4 |
| [CONFIANZA_AGREGADA.md](referencias/CONFIANZA_AGREGADA.md) | Logica detallada de calculo de confianza |
| [TIPOLOGIAS_REFERENCIA.md](referencias/TIPOLOGIAS_REFERENCIA.md) | Catalogo de referencia de tipologias |
