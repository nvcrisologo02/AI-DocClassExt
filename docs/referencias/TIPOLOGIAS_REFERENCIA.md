# Referencia de Tipologías

> Última revisión: 2026-12-17 (AB#101773, altas «solo clasificación» `cncv.17`, `cncv.30`, `comu.03`, `docj.03`, `plao.32` y `sere.20` en DEV con `scripts/database/seed-tipologias-ab101773.sql`, todas ya en `CatalogoTdn2`: DEV pasa a 245 tipologías activas, 240 publicadas; PRE y PRO siguen en 239 hasta la siguiente release; antes 2026-12-04, AB#101605, altas `comu.46` y `cncv.58` en DEV y ampliación de los `TDN2_Prompt` de DOCN, SERE, LIPR y ESIN frente al cuadro de clasificación del GDC del 19.05.2026, con respaldo en `CatalogoTdn1_TDN2Prompt_bak_20261204`; antes 2026-11-25, AB#101564, y contraste del 2026-11-22, AB#101447, en solo lectura con la BD de DEV y PRO (`Tipologias`, `ModeloConfigs`, `PluginTipologiaConfigs`) e `infra/ai/`). Catálogo en BD: 239 tipologías activas en DEV, PRE y PRO, alineados el 2026-12-04 (AB#101608, sin release: altas por clave natural con los scripts de ConfigSeed a mano y `update-tdn2-prompts-ab101605-pre.sql` / `-pro.sql` para los prompts). Las 26 que hasta esa fecha solo estaban en DEV eran las altas «solo clasificación» (AB#101074), `fiav.06` (AB#100780), `comu.46` y `cncv.58` (AB#101605, `scripts/database/seed-tipologias-ab101605.sql`, matrícula y serie reales del cuadro), `cerj.71`, `doct.15`, `esin.02` y `esin.45` (AB#101564, `scripts/database/seed-tipologias-ab101564.sql`; CERJ-71 es además fila nueva de `CatalogoTdn2`, dada de alta en PRO por clave natural el 2026-12-04) y 4 sin identificar. Este documento detalla solo un subconjunto (Nota Simple 1.0 a 1.4, tasación, resumen documental e IBI); la Nota Simple vigente es `nota.simple` 1.5 (default de la familia `nota.simple`, analyzer `CU_NS_1.5_0`) y existen `nota.simple_bal` 1.5, `nota.simple.ggaa.bal` 1.6 (`CU_NS_1.6_0_GGAA`), `nots.01` y `nots.02`. La Nota Simple 1.4 tiene `promptConfig.enabled=false` en BD. Modelo generativo: DEV `gpt-5.6-luna` (ADR-004, desde el 2026-11-20); PRE y PRO `gpt-4o-mini` (= gpt-4.1-mini). PRE y PRO consultados el 2026-12-04: 239 tipologías activas, las mismas que DEV, con `promptConfig.enabled=false` y `modelKey` `default.gpt4o-mini` en las notas simples (PRO lleva además `promptConfig.modelKey = default.gpt4o-mini` en 199 tipologías comunes que DEV y PRE no tienen: deriva previa, no corregida); clasificador DI vigente `DocumentAICC_v1` (`default.azure-di`) en DEV y PRO. Las reglas campo a campo y el contenido de los plugins en BD no se han contrastado uno a uno.

> Esta referencia debe contrastarse con BBDD antes de tomar decisiones operativas. La fuente de verdad runtime es `Tipologias`, `ModeloConfigs` y `PluginTipologiaConfigs`; los JSON fisicos del repositorio son seed o referencia historica y pueden estar desactualizados.

## 1. Tipologías documentadas en este fichero (subconjunto del catálogo en BD)

> El catálogo real tiene 245 tipologías activas en DEV (lectura del 2026-12-17, tras AB#101773) y 239 en PRE y PRO (lectura del 2026-12-04, tras AB#101605 y AB#101608). Esta tabla solo detalla las familias históricas; para el resto, consultar la BD o el Admin.

| Familia (`tipologiaId`) | Versión | Clave técnica | Default | GDC Tipo | GDC Subtipo | Skip GDC | Extracción (proveedor) | Prompt |
|---|---|---|---|---|---|---|---|---|
| `nota-simple` | 1.0 | `nota.simple.1_0` | No | NOTS | NOTS01 | No | — | — |
| `nota-simple` | 1.2 | `nota.simple.1_2` | No | NOTS | NOTS01 | No | — | — |
| `nota-simple` | 1.3 | `nota.simple.1_3` | No | NOTS | NOTS01 | No | — | — |
| `nota-simple` | **1.4** | `nota.simple.1_4` | **Sí** (de la familia `nota-simple`) | NOTS | NOTS01 | No | CU (`nota.simple.1_4.azure-cu`, analyzer `CU_NS_1.4_3`) | No (`promptConfig.enabled=false` en BD; el texto del prompt sigue configurado con `default.gpt4o-mini`) |
| `nota.simple` | **1.5** | `nota.simple` | **Sí** (de la familia `nota.simple`) | NOTS | NOTS01 | No | CU (`nota.simple.1_5.azure-cu`, secundario `...azure-cu-we`, analyzer `CU_NS_1.5_0`) | No (`promptConfig.enabled=false` en DEV, PRE y PRO; `modelKey` `default.gpt4o-mini` en PRE y PRO; comprobado el 2026-11-23) |
| `nota.simple` | 1.5 | `nota.simple_bal` | No | — | — | — | CU (`nota.simple.1_5.azure-cu-we`, secundario `nota.simple.1_5.azure-cu`) | No (`promptConfig.enabled=false` en los tres entornos; comprobado el 2026-11-23) |
| `nota.simple` | 1.6 | `nota.simple.ggaa.bal` | No | — | — | — | CU (`nota.simple.1_6_GGAA.azure-cu`, analyzer `CU_NS_1.6_0_GGAA`, secundario `...azure-cu-we`) | No (`promptConfig.enabled=false` en los tres entornos; comprobado el 2026-11-23) |
| `nots` | 1.0 | `nots.01`, `nots.02` | — | — | — | — | CU propia (`nots.01.1_0.azure-cu`, `nots.02.1_0.azure-cu`) | No (`promptConfig.enabled=false` en los tres entornos; comprobado el 2026-11-23) |
| `tasacion` | 1.0 | `tasacion` | Sí | — | — | **Sí** | — | No |
| `resumen-documental` | 1.0 | `resumen.documental` | Sí | — | — | **Sí** | Disabled (mock) | Sí (vision, gpt4o-mini) |
| `IBI` ★ | 1.0 | `IBI` | — | — | — | No | CU (`nota.simple.1_4.azure-cu`) | — |
| `IBI` ★ | 1.1 | `IBI_1.1` | — | — | — | No | GPT directo (`azure-openai`; modelo `default.gpt56-luna_ex` en DEV, `default.gpt4o-mini_ex` en PRE y PRO) | — |

> **Cédula:** la operatividad no se determina por la existencia de un fichero `.plugins.json`, sino por el estado publicado en BD. Validar `Tipologias` y `PluginTipologiaConfigs` antes de concluir si esta disponible.
>
> ★ **`IBI` / `IBI_1.1`** (dos filas en BD; el código ya no es `ibi`): tipología almacenada exclusivamente en base de datos (sin fichero `.validation.json` en disco). Usa `extraction.provider = "azure-openai"` → `GptDirectExtraerDataProvider`. El modelo de extracción se define en la tabla `ModeloConfigs` (key `default.gpt4o-mini_ex`).

---

## 2. Resolución de tipología (`TipologiaVersionResolver`)

El resolver carga tipologías exclusivamente desde base de datos:

1. **Base de datos** — tabla `Tipologias` (`ConfiguracionJson`) vía `TipologiaVersionResolver`.

Nota: la ruta legacy por ficheros `*.validation.json` no se usa en runtime de producción.

Admite tres formas de referencia:

| Formato de entrada | Resultado |
|---|---|
| `nota-simple` | Versión marcada `isDefault: true` dentro de la familia (v1.4; la familia `nota.simple` tiene su propio default, v1.5) |
| `nota-simple@1.3` | Versión exacta 1.3 |
| `nota.simple.1_3` | Clave técnica directa (código en BD / nombre de archivo de seed sin extensión) |

**Errores que puede lanzar:**

- `KeyNotFoundException` — familia o versión no registrada → en el orquestador termina en `ERROR` con `MensajeError`.
- `InvalidOperationException` — múltiples versiones `isDefault` en la misma familia, o familia con varias versiones y ninguna default.

---

## 3. Pipeline de clasificación

### 3.1 Flujo normal

```
ContratoEntrada.Instrucciones.ExpectedType
    └─ informado ── clasificación directa (confianza = 1.0, modelo = "expectedtype-input")
    └─ vacío ─────▶ ClasificarActivity
                        └─ Proveedor DI (AzureDocumentIntelligence)
                               ├─ resultado = RESTO  ─────────────────────▶ ⚠ Fallback GPT obligatorio (§3.2)
                               ├─ confianza < 0.85   ─────────────────────▶ ⚠ Fallback GPT (§3.2)
                               └─ confianza ≥ 0.85  ─────────────────────▶ ✓ Clasificación OK
```

### 3.2 Fallback GPT

`ConfigurableClasificarDataProvider` activa el fallback GPT (`GptClasificarDataProvider`) en dos casos:

| Motivo | `FallbackRazon` registrada | Descripción |
|---|---|---|
| DI devuelve `RESTO` | `resto_classification:{confianza}` | Azure DI no reconoce el documento y lo clasifica como resto; el fallback es **obligatorio** independientemente de la confianza. |
| Confianza DI < `clasifUmbralFallback` | `low_confidence:{confianza}` | Confianza insuficiente para aceptar el resultado DI. |
| Error en proveedor DI | _(varía)_ | Excepción en llamada a DI; si hay resultado DI parcial, se intenta GPT. |

**Catálogo TDN2 de la fase 2 (`ClassificationTipologiaPromptBuilder.BuildTdn2CatalogByFamilia`).** Si la fila de `CatalogoTdn1` de la familia tiene texto en `TDN2_Prompt`, ese texto se usa tal cual como `{TDN2_CATALOG}` del prompt de fase 2 y no se le añade ninguna lista; el modelo solo puede devolver los TDN2 escritos en él. El catálogo dinámico (tipologías publicadas de la familia más `CatalogoTdn2`) solo se genera cuando el campo está vacío. Las 60 familias tienen `TDN2_Prompt`, idéntico en DEV, PRE y PRO desde el 2026-12-04 (AB#101605 en DEV con `scripts/database/update-tdn2-prompts-ab101605.sql`; AB#101608 en PRE y PRO con `update-tdn2-prompts-ab101605-pre.sql` y `-pro.sql`, que unen ese script y su complemento); los 1186 TDN2 del cuadro del GDC tienen entrada con nombre y definición en el prompt de su familia, tras añadir a DOCN, SERE, LIPR y ESIN una sección «RESTO DEL CATÁLOGO (glosario GDC 19.05.2026)» con los que faltaban (SERE-01 y SERE-94, que el prompt solo citaba como rango, entran con `update-tdn2-prompts-ab101605-complemento-sere.sql`). Las equivalencias escritas en los prompts (TASA-11 → TASA-09, ACTT-04 → ACTT-02, CERJ-63 → CERJ-06, CERA-36 → CERA-34) impiden que el modelo devuelva el código absorbido aunque exista tipología para él.

### 3.3 Resultado GPT no clasificable → NO_CLASIFICADO

Si GPT devuelve `"Desconocido"` o confianza < 0.3, `GptClasificarDataProvider` lanza:

```
InvalidOperationException: "No se ha podido identificar la tipologia del documento..."
```

El orquestador captura esta excepción y **termina el proceso en estado `NO_CLASIFICADO`** (cierre controlado):

- No se ejecutan `ExtraerActivity`, `ValidarActivity`, `IntegrarActivity` ni `PersistirActivity`.
- La salida incluye en `Resultado`:
  - `Estado = "NO_CLASIFICADO"`
  - `MensajeError = "Documento no clasificable con confianza suficiente"`
  - `ConfianzaGlobal = 0`, `EstadoCalidad = "WARNING"`, `ConfianzaClasificacion = 0`
- La salida incluye en `DetalleEjecucion.Clasificacion`:
  - `TipologiaDetectada = "Desconocido"`, `FallbackLLM = true`, `FallbackRazon = "fallback_unclassified"`, `Confianza = 0`
- `DetalleEjecucion.Postproceso.Inconsistencias` recoge un aviso funcional (no error técnico).

### 3.4 Diagrama clasificación

```mermaid
flowchart TD
    A[ClasificarActivity] --> B{ExpectedType\ninformado?}
    B -- Sí --> OK1["✓ OK\n(confianza=1.0)"]
    B -- No --> DI["Azure DI\nClasificarActivity"]
    DI --> DR{Resultado DI}
    DR -- "RESTO\n(cualquier confianza)" --> GPT
    DR -- "Confianza < 0.85" --> GPT
    DR -- "Error DI" --> GPT
    DR -- "Confianza ≥ 0.85\n(no RESTO)" --> OK2["✓ OK"]
    GPT["Fallback GPT\n(GptClasificarDataProvider)"]
    GPT --> GR{Resultado GPT}
    GR -- "Tipología válida\nconfianza ≥ 0.3" --> OK3["✓ OK\n(FallbackLLM=true)"]
    GR -- "Desconocido\no confianza < 0.3" --> NC["⚠ NO_CLASIFICADO\nMensajeError funcional\nFin proceso controlado"]

    style NC fill:#FFB74D,stroke:#EF6C00,color:#fff
    style OK1 fill:#81C784,stroke:#2E7D32,color:#fff
    style OK2 fill:#81C784,stroke:#2E7D32,color:#fff
    style OK3 fill:#81C784,stroke:#2E7D32,color:#fff
```

---

## 4. Tipología: `nota-simple`

**Descripción:** Nota simple registral española. Documento oficial del Registro de la Propiedad que certifica la situación jurídica de una finca: titular dominical, cargas, hipotecas, servidumbres y gravámenes.

**Código GDC:** `NOTS / NOTS01` — Serie `AI01` — Matrícula MGDC: `AI-01-NOTS-01`

**Versión activa (default):** 1.4 para la familia `nota-simple`. La Nota Simple operativa más reciente es `nota.simple` 1.5 (analyzer `CU_NS_1.5_0`); existe también la 1.6 GGAA (`nota.simple.ggaa.bal`, `CU_NS_1.6_0_GGAA`).

### 4.1 Historial de versiones

| Versión | Clave técnica | Default | Principales diferencias |
|---|---|---|---|
| 1.0 | `nota.simple.1_0` | No | Campos mínimos (`superficie`, `FechaDocumento`, `NIF`). Sin extracción CU ni prompt. |
| 1.2 | `nota.simple.1_2` | No | Introduce `FincaRegistral`, `RegistroPropiedad` (required), `IDUFIR_CRU`. Sin CU. |
| 1.3 | `nota.simple.1_3` | No | `RegistroPropiedad` pasa a optional. Añade plugins (mock REST, SOAP catastro, custom Sareb). |
| **1.4** | `nota.simple.1_4` | **Sí** | Extracción real con Azure Content Understanding. Añade `Registrador`, `CodigoPostal`, `Provincia`, `Municipio`. Plugin de enriquecimiento en producción (`refCatExcel`). Genera resumen GPT. |

### 4.2 Campos de validación principales (versión 1.4; la tipología tiene 28 campos en BD, entre ellos TipologiaInmueble, superficies, Anejos, Titular, NIF, Cargas, VPO y ArrendamientosInscritos)

| Campo | Tipo | Obligatorio | Regla | Severidad |
|---|---|---|---|---|
| `FincaRegistral` | string | Sí | minLength=1, maxLength=30 | Error |
| `RegistroPropiedad` | string | No | minLength=3, maxLength=120 | Error |
| `MunicipioRegistro` | string | No | maxLength=80 | Warning |
| `IDUFIR_CRU` | string | No | regex `^[0-9]{14}$` | Warning |
| `Registrador` | string | No | minLength=3, maxLength=120 | Error |
| `FechaDocumento` | date | Sí | formatos `dd/MM/yyyy`/`yyyy-MM-dd`, no futura | Error |
| `NumeroAsientoPresentacion` | string | No | maxLength=40 | Warning |
| `Direccion` | string | No | address (min=6, max=160, número+municipio+provincia) | Warning |
| `ReferenciaCatastral` | string | No | catastral | Warning |
| `CodigoPostal` | string | No | regex `^[0-9]{5}$` | Warning |
| `Provincia` | string | No | maxLength=50 | Warning |
| `Municipio` | string | No | — | Warning |

### 4.3 Configuración de confianza (v1.4)

| Parámetro | Valor |
|---|---|
| `clasifUmbralFallback` | 0.85 |
| `extracUmbralFallback` / `extracUmbralFallbackCompletitud` / `extracUmbralFallbackConfianza` | 0.9 |
| `extracWeightCampos` | 0.5 |
| `extracWeightRequeridos` | 0.3 |
| `extracWeightWarnings` | 0.2 |
| `umbralOK` | 0.85 |
| `umbralRevision` | 0.70 |

### 4.4 Extracción (v1.4)

- **Proveedor:** `azure-content-understanding`
- **Model key:** `nota.simple.1_4.azure-cu` (analyzer `CU_NS_1.4_3`)
- **autoMapUnmappedFields:** `true`
- **fieldMappings:** vacíos (mapeo automático sin alias explícitos)

### 4.5 Prompt (v1.4)

- **Modelo:** `default.gpt4o-mini` (`contentMode: markdown`)
- **maxTokens:** 1600 · **temperature:** 0.0
- Genera resumen ejecutivo en 4 apartados: objetivo, datos clave, riesgos/alertas, acciones recomendadas.

### 4.6 Plugins

#### Versión 1.3 (`nota.simple.1_3.plugins.json`)

| Prioridad | Clave | Tipo | Habilitado | Descripción |
|---|---|---|---|---|
| 1 | `mock-enrichment` | REST | Sí | `http://localhost:8080/` — enriquecimiento mock (development) |
| 2 | `mock-soap-catastro` | SOAP | Sí | `http://localhost:8081` — consulta referencia catastral mock, `returnsIdActivo=true` |
| 3 | `sareb-business-rules` | custom | Sí | DLL `SarebEnrichments.dll` → `Sareb.Enrichments.NotaSimpleEnricher`, `returnsIdActivo=true` |
| 4 | `httpbin-test` | REST | **No** | httpbin.org/post — solo pruebas |

#### Versión 1.4 (`nota.simple.1_4.plugins.json`)

| Prioridad | Clave | Tipo | Habilitado | Descripción |
|---|---|---|---|---|
| 1 | `refCatExcel` | REST | Sí | `http://localhost:8082/enriquecer` — enriquecimiento con referencia catastral, `returnsIdActivo=true` |

> El plugin `refCatExcel` tiene `priority=1`, por lo que un fallo crítico en este plugin terminará el proceso en `ERROR` (sin continuar a Persistir).

---

## 5. Tipología: `tasacion`

**Descripción:** Informe de tasación inmobiliaria. Documento técnico que certifica el valor de mercado de un inmueble.

**GDC:** no se sube (`skipGDCUpload: true`). Matrícula MGDC: `TASACION`.

**Versión activa:** 1.0 (única)

### 5.1 Campos de validación

| Campo | Tipo | Obligatorio | Regla | Severidad |
|---|---|---|---|---|
| `ValorTasado` | decimal | Sí | rango [1.000 – 2.000.000] | Error |
| `FechaDocumento` | date | Sí | formatos `dd/MM/yyyy`/`yyyy-MM-dd`, no futura | Error |
| `Direccion` | string | No | address (min=6, max=160) | _(sin severity explícita)_ |
| `NIF` | string | No | nif | Warning |
| `ReferenciaCatastral` | string | No | catastral | Warning |

### 5.2 Extracción y prompt

- Extracción: **no configurada** (sin bloque `extraction` en el JSON).
- Prompt: `enabled: false`.

### 5.3 Plugins (`tasacion.plugins.json`)

| Prioridad | Clave | Tipo | Habilitado | Descripción |
|---|---|---|---|---|
| 2 | `httpbin-test` | REST | Sí | `https://httpbin.org/post` — integración de prueba con retry |

> Sin plugin crítico (prioridad 1), por lo que un fallo en este plugin no corta el pipeline.

---

## 6. Tipología: `resumen-documental`

**Descripción:** Tipología genérica orientada a generar un resumen estandarizado del documento de entrada.

**GDC:** no se sube (`skipGDCUpload: true`). Sin código GDC ni matrícula.

**Versión activa:** 1.0 (única)

### 6.1 Campos y extracción

- **Campos:** ninguno (array vacío — no hay validación de campos extraídos).
- **Extracción:** `enabled: false` con provider `mock`.

### 6.2 Prompt

- **Modelo:** `default.gpt4o-mini` · **contentMode:** `vision` (envía imagen del documento)
- **maxTokens:** 600 · **temperature:** 0.0
- Misma estructura de resumen ejecutivo (objetivo, datos clave, riesgos, acciones).

### 6.3 Plugins

Sin archivo `resumen.documental.plugins.json` — no se ejecuta ningún plugin de integración.

---

## 7. Clasificador Azure DI

Modelo configurado en `config/classification/models.json`:

| Clave | Proveedor | Classifier ID | API Version |
|---|---|---|---|
| `default.azure-di` | `azure-document-intelligence` | `DocumentAICC_v0` | `2024-11-30` |

La etiqueta `RESTO` es el valor que Azure DI asigna cuando no puede clasificar el documento en ninguna de las clases entrenadas. Este valor dispara siempre el fallback GPT.

---

## 8. Gestión de errores de tipología en el orquestador

| Situación | Excepción | Resultado final |
|---|---|---|
| GPT devuelve Desconocido o confianza < 0.3 | `InvalidOperationException` | `Estado=NO_CLASIFICADO`, `MensajeError` funcional |
| Familia o versión no registrada en resolver | `KeyNotFoundException` (envuelta en `TaskFailedException`) | `Estado=NO_CLASIFICADO`, `MensajeError` funcional |
| Excepción genérica en cualquier activity | `Exception` | `Estado=ERROR`, `MensajeError = ex.Message` |

El campo `Resultado.MensajeError` está definido en `ContratoSalida.ResultadoFinal` y puede poblarse tanto en `ERROR` como en `NO_CLASIFICADO`.

---

## 9. Añadir una nueva tipología

1. Crear/editar registro en `Tipologias` con `ConfiguracionJson` válido.
2. Usar la estructura de configuración recomendada («v1.2» es la versión de la estructura JSON, no una tipología: `Gdc.*`, `Classification.*`, `extraction`, `fields[]`; las propiedades de raíz `SkipGDCUpload`, `GdcTipoDocumento`, `GdcSerie`, `Tdn1` y `GptDescripcion` están `[Obsolete]`, aunque la BD aún guarda filas con ese formato):
  - `gdc.*` para metadatos de subida GDC.
  - `classification.*` para TDN y prompt descriptivo.
  - `classificationConfig.examplePhrases` / `classificationConfig.disambiguationHints` para pistas del clasificador por señales.
3. Mantener compatibilidad durante transición (campos legacy redundantes en raíz) si hay consumidores antiguos.
4. Validar resolución con `TipologiaVersionResolver.Resolve("<familia>")` y, si aplica, `Resolve("<familia>@<version>")`.
5. Si `isDefault: true`, asegurar unicidad de versión default por familia.
6. Si la tipología preexistía en formato legacy, ejecutar script de migración:
  - `scripts/migrations/migrate-tipologias-v1_2-json-structure.sql`
7. Entrenar/ajustar clasificador DI o forzar `expectedType` en peticiones según estrategia operativa.
