# Prompts TDN2 completos y altas comu.46 / cncv.58 frente al cuadro GDC (AB#101605)

Fecha: 2026-12-04. Línea: core. Diseño corto aprobado por el usuario en la sesión del 2026-12-04. Entorno: solo DEV.

## Intención

El clasificador de fase 2 construye el catálogo de TDN2 de una familia con `ClassificationTipologiaPromptBuilder.BuildTdn2CatalogByFamilia`: si `CatalogoTdn1.TDN2_Prompt` tiene texto, ese texto se usa tal cual como `{TDN2_CATALOG}` y no se le añade ninguna lista; el catálogo dinámico (tipologías publicadas de la familia más `CatalogoTdn2`) solo se genera cuando el campo está vacío. Las 60 familias tienen prompt, así que el modelo solo puede devolver los TDN2 que estén escritos en él.

El contraste del 2026-12-04 con el cuadro de clasificación del GDC (Excel «CUADRO CLASIFICACIÓN SAREB», versión publicada 19.05.2026; informe en `docs/auxiliares/temps/2026-12-04/analisis-carencias-cuadro-gdc.md`) muestra que de los 1186 TDN2 reales del cuadro (sin genéricos `-00`) 95 no aparecen en el prompt de su familia, con 768.442 ficheros en el GDC:

| Familia | Mencionados / cuadro | Faltan | Ficheros GDC | Situación del prompt |
|---|---|---|---|---|
| DOCN | 1 / 11 | 10 | 604.088 | Solo la regla DOCN frente a ESCR; cita DOCN-01. DOCN-06 (460.094) y DOCN-07 (124.533) tienen tipología pero no son alcanzables. |
| SERE | 12 / 94 | 82 | 158.090 | Remite a «los subtipos SERE-01 a SERE-94 del catálogo de la familia», que no se inyecta. |
| LIPR | 12 / 13 | 1 | 3.148 | Falta LIPR-13, con tipología `lipr.13` desde AB#101074. |
| ESIN | 98 / 100 | 2 | 3.116 | Faltan ESIN-AF y ESIN-AG, nuevos en el cuadro. |

Además, negocio pide las tipologías COMU-46 «Posesión activo: gestiones extrajudiciales desalojo» (6.256 ficheros, matrícula AI-02-COMU-46) y CNCV-58 «Cobros de regularización específicos: plan de pagos» (10 ficheros, AF-03-CNCV-58). Ambos códigos ya están en `CatalogoTdn2` de DEV y en los prompts de COMU y CNCV; falta la fila de `Tipologias`.

## Objetivos

- Que el prompt de cada una de las cuatro familias mencione todos los TDN2 reales del cuadro.
- Que `comu.46` y `cncv.58` existan en `Tipologias` de DEV con alcance solo clasificación.
- Que ambos cambios se hagan con scripts SQL versionados que el usuario ejecuta en Management Studio, con simulación previa, respaldo y posibilidad de relanzar sin efectos.

## No objetivos y antiobjetivos

- No se toca `CatalogoTdn2`, ni las equivalencias declaradas en los prompts (TASA-11, ACTT-04, CERJ-63, CERA-36), ni el literal `{tdn1Code}` que llega sin sustituir.
- No se reordena ni reescribe el texto actual de ningún prompt: los discriminadores medidos en producción se conservan.
- No se cambia código ni se despliega nada. PRE y PRO quedan fuera y se anotan como pendiente en el PBI.
- Sería un fallo que un prompt perdiera su texto actual o que la ejecución repetida duplicara la sección añadida.

## Restricciones

- Destino `srbsqldevdocai.database.windows.net` / `DocumentIA`. Los scripts abortan si `@@SERVERNAME` o `DB_NAME()` no coinciden, como el seed de AB#101564.
- Definiciones y nombres: del glosario del cuadro (hoja «Definición TDN2»), nunca redactados a mano. LIPR-13 solo está en la hoja TABLA, sin glosario: se usa su nombre y se indica que no tiene definición.
- Sin autoría ni menciones de modelos en scripts, commits ni documentación. Commits con `AB#101605`, `AB#101606` o `AB#101607`.

## Enfoques considerados

1. Añadir al final de cada prompt una sección con los TDN2 que faltan, sin tocar el resto. **Elegido por el usuario**: cambio mínimo y revisable.
2. Reestructurar SERE y DOCN como catálogo completo agrupado por tema (concurso, ejecución, subasta, desahucio, procedimiento general) conservando los discriminadores. Descartado: más texto que revisar y riesgo de alterar comportamiento medido.
3. Vaciar `TDN2_Prompt` de DOCN y SERE para caer al catálogo dinámico. Descartado: pierde los discriminadores y el dinámico solo lista TDN2 con tipología, no los 94 del cuadro.
4. Alta de las tipologías por el Admin. Descartado: el usuario quiere SQL en Management Studio, trazable en el repo.

## Decisiones de construcción

### Script 1: `scripts/database/update-tdn2-prompts-ab101605.sql` (Task AB#101606)

- Cabecera, guardarraíl de servidor y `@SoloSimular bit = 1` como en `seed-tipologias-ab101564.sql`. `SET XACT_ABORT ON`, transacción única.
- Respaldo: si no existe `dbo.CatalogoTdn1_TDN2Prompt_bak_20261204`, se crea con `SELECT Id, Codigo, TDN2_Prompt, Respaldado = SYSUTCDATETIME() INTO ...` de las cuatro familias. Si ya existe, no se vuelve a escribir.
- Sección añadida a cada prompt, separada por dos saltos de línea (`CHAR(13)+CHAR(10)`), con el marcador literal `RESTO DEL CATÁLOGO (glosario GDC 19.05.2026):` seguido de una línea por TDN2 que falta, en orden de código: `CÓDIGO | Nombre del glosario — definición`. Decisión del asistente, aprobada: la definición se recorta a la primera frase del glosario, con tope de 160 caracteres y puntos suspensivos si se corta, para que SERE no pase de unos 20.000 caracteres (lo que mide hoy DOCJ). Códigos sin glosario llevan `— sin definición en el glosario`.
- Las líneas se generan desde el Excel con un script auxiliar en `docs/auxiliares/temps/2026-12-04/` (no versionado) y quedan incrustadas como literales `N'...'` en el SQL, con las comillas simples dobladas. El SQL es la fuente que se ejecuta y se revisa.
- Idempotencia: cada `UPDATE` lleva `WHERE Codigo = N'XXXX' AND CHARINDEX(N'RESTO DEL CATÁLOGO (glosario GDC 19.05.2026):', TDN2_Prompt) = 0`.
- Simulación: con `@SoloSimular = 1` devuelve, por familia, longitud actual, longitud resultante, número de códigos que se añaden y si ya tiene el marcador, y no escribe. Con 0 ejecuta y devuelve la misma tabla leída de la BD tras el `UPDATE`.

### Script 2: `scripts/database/seed-tipologias-ab101605.sql` (Task AB#101607)

- Copia del patrón de `seed-tipologias-ab101564.sql`: `@Codigos` con `COMU-46` y `CNCV-58`, sin `@CatalogoNuevo` (los dos ya están en `CatalogoTdn2`; si faltara alguno, la fila se omite con motivo, como en el patrón).
- Alcance solo clasificación: `extraction.enabled = false`, `promptConfig.enabled = false`, `assetResolver.enabled = false`, `gdc.skipUpload = true` y `skipGDCUpload = true`.
- Decisión del asistente, aprobada: matrícula y serie reales del cuadro en vez del `AI-01` fijo del patrón. `@Codigos` pasa a llevar también la matrícula: `COMU-46` → `AI-02-COMU-46`, serie `AI02`; `CNCV-58` → `AF-03-CNCV-58`, serie `AF03`. `gdcTipoDocumento` y `gdcSubtipoDocumento` como en el patrón (`COMU` / `COMU46`, `CNCV` / `CNCV58`).
- Nombre y `gptDescripcion` se leen de `CatalogoTdn2` del destino. Códigos técnicos `comu.46` y `cncv.58`. Idempotente y transaccional como el patrón.

### Verificación (ambas Tasks)

- Antes de entregar cada script: el asistente lo lanza en DEV con `@SoloSimular = 1` mediante `scripts/database/query-sql.ps1` (solo lectura) y adjunta la salida al plan.
- El usuario ejecuta cada script en Management Studio, primero con `@SoloSimular = 1` y después con 0, y comparte el resultado.
- Después: el asistente relanza el contraste con el cuadro (`docs/auxiliares/temps/2026-12-04/`, script `prompts3.py` sobre un volcado nuevo de `CatalogoTdn1`) y debe dar 0 TDN2 sin mencionar en DOCN, SERE, LIPR y ESIN y 1186 de 1186 en total; lee `Tipologias` para `comu.46` y `cncv.58` (Activa, Estado 1, `classification.tdn1/tdn2`, `gdc.skipUpload`), y comprueba la tabla de respaldo (4 filas) y que los otros 56 prompts no han cambiado de longitud.

### Impacto documental

- Técnica: `docs/referencias/TIPOLOGIAS_REFERENCIA.md` (recuento de DEV de 237 a 239, mención de las altas de AB#101605 y nota sobre que `TDN2_Prompt` sustituye al catálogo dinámico). Las otras tres familias se revisan al cierre de sesión.

## Lo que queda al constructor

El formato exacto de la tabla de simulación, el nombre de las variables intermedias y el reparto de los literales largos en varias concatenaciones para que el script sea legible.
