# Release v1.2.0

Fecha: PRE 2026-12-02 (run 80366 de la 842, en verde); PRO 2026-12-16 (run 80562 de la 842, en verde) · Tag: v1.2.0 sobre eb9c6557 · Commit: PRE 98c93f05, PRO eb9c6557 · Tag anterior: v1.1.1 (ba0a5b3) · Entorno: PRE y PRO (espejo de DEV)

Commit desplegado en PRO: `eb9c6557` (`eb9c65577f888c0d4a46f11854cd718326af8aec`), HEAD de `master` al lanzar el run 80562. Sobre el `98c93f05` de PRE añade, vía el merge `3e7afd80` (sincronización de `master` con `develop`), tres arreglos de la pipeline Release hechos en `master` durante la ventana de PRO, todos con AB#101573: `bcfc297c` (sin validación de analyzers en prod, tras el run 80395), `c183a3e3` (la etapa IA crea en PRO los deployments de modelo que falten, ADR-010, tras el run 80456) y `eb9c6557` (nombre de los backups de los SQL de luna con milisegundos, tras el run 80465). El tag va sobre el commit desplegado en PRO, que está en `master` y no en `develop`: los tres arreglos se llevan a `develop` en la Fase 5 (5.3 y 5.7).

Commit desplegado en PRE: `98c93f05` (`98c93f05ec58571ee618e8f2b7436edc114a29ba`), HEAD de `release/v1.2.0` al lanzar el run 80366: el candidato `85626406` más los hitos 1 y 2 de la pipeline Release y la fase Ejecutar (AB#101581 a AB#101584). Candidatos previos: `bc41f289` y `85626406`. Guía del operador (camino manual de respaldo, no usado): [GUIA_OPERADOR_PRE.md](GUIA_OPERADOR_PRE.md).

## Validación

- Build/tests sobre `85626406` (2026-11-26): `dotnet build src/backend/DocumentIA.sln` → 0 warnings / 0 errores · Tests unitarios `dotnet test src/backend/DocumentIA.Tests.Unit`: 1678/1678 · Formato `dotnet format --verify-no-changes`: limpio · Tests Python del diff (`python -m unittest scripts.database.tests.test_diff_config_exports`): 11/11 OK.
- E2E DEV: smoke sobre DEV con el candidato previo `bc41f289`: run 1076980 del Test Plan 100069 (5 Passed, 3 N/A) y runner `20261126-100941/101546` (9/9). Sin cambios en `src/` entre `bc41f289` y `85626406` (`git diff --stat bc41f289..85626406 -- src/` vacío), por lo que el resultado vale para el candidato. Evidencia: `evidencias/testplan-100069-smoke-dev-2026-11-26.txt`.
- Build y tests del commit que se despliega en PRE (`98c93f05`): stage Build del run 80366 (2026-12-01): build 0 warnings / 0 errores · Tests unitarios 1682/1682.
- E2E PRE (puerta 1): stage Verificación del run 80366 (2026-12-02), smoke 6/6 PASS a la primera (informe `20261202-122251-pre-smoke`) más pasada de comprobación 3/3 PASS; Test Plan 100069 run 1077050 (5 Passed, 3 N/A). Evidencia: [`evidencias/run-80366-pre/`](evidencias/run-80366-pre/).
- Build y tests del commit que se despliega en PRO (`eb9c6557`): stage Build del run 80562 (2026-12-16): 0 errores y 4 warnings `NU1903` (paquetes transitivos `System.Text.Json` y `Microsoft.Bcl.Cryptography` 10.0.2 con vulnerabilidad conocida; los corrige AB#101733, integrado en `develop` pero no en este commit) · Tests unitarios 1682/1682.
- E2E PRO: stage Verificación del run 80562 (2026-12-16), smoke 6/6 PASS a la primera (informe `20261216-205945-pro-smoke`) más pasada de comprobación 3/3 PASS; Test Plan 100069 run 1077112 (5 Passed, 3 N/A). Evidencia: [`evidencias/run-80562-prod/`](evidencias/run-80562-prod/).
- Ensayo en seco del pipeline 832 `pre` con `applyMissingConfig=true`: run 80266 (2026-11-26), 30 altas previstas. Evidencia: `evidencias/832-run-80266-dryrun-pre.txt`.
- DEV en modo híbrido desde 2026-11-26 12:57:42Z (script 07, copia `ModeloConfigs__bak_20261126_125742`); el script 08 de luna se repitió en DEV el mismo día para las 4 tipologías de AB#101564. Evidencia: `evidencias/dev-hibrido-2026-11-26.txt`.

## Qué cambia, en lenguaje de negocio

Lista para quien aprueba y para negocio, sacada de `git log v1.1.1..develop` (236 commits, 50 work items) con el estado de cada work item leído de Azure DevOps el 2026-11-30. Resumen corto para las aprobaciones de la pipeline Release: [`releases/v1.2.0/cambios.md`](../../../releases/v1.2.0/cambios.md).

1. **Nuevo modelo de lenguaje para clasificar, resumir y extraer: gpt-5.6-luna.** Sustituye a gpt-4o-mini en PRE y PRO, antes de la retirada de los modelos actuales (gpt-4.1-mini el 2027-04-14). En DEV desde el 2026-11-20 (ADR-004). Incluye Tdn1 por familia y umbral de confianza en la clasificación libre, y caché del prompt para abaratar cada llamada. AB#99939 Done; AB#99934 Committed (PBI de la migración, sigue abierto hasta PRO); Tasks AB#99938, AB#101370 a AB#101374, AB#101411 a AB#101414, AB#101428, AB#101433, AB#101435 y AB#101438, Done.
2. **Segunda opinión por similitud (clasificador por embeddings v5) en modo híbrido.** Un modelo entrenado con el corpus del share (lotes 1 a 4) se combina con el de lenguaje (ADR-006). Corrige además los errores con textos muy largos. AB#101564, AB#101405, AB#101313, AB#100780, AB#101418, AB#101421 y AB#101245, Done; AB#100779 Committed.
3. **Más tipos de documento.** 19 tipologías nuevas de solo clasificación y alta en PRE y PRO de la configuración que falta frente a DEV, por clave natural (24 tipologías y los Tdn2 CERJ-71 y LIPR-13; ADR-005). AB#101074 y AB#101075, Committed (se cierran con esta release).
4. **Conexión segura con el gestor documental (GDC).** DocumentIA comprueba el certificado del GDC contra la CA corporativa de SAREB en lugar de aceptarlo sin validar. AB#101553 Done.
5. **Admin con la identidad corporativa de SAREB.** Colores, logo, gráficos y tablas según el manual; cuadro de costes en el menú y filtro «mes en curso». AB#101124 Done (Tasks AB#101125 a AB#101128).
6. **Configuración más limpia.** Se retiran 27 app settings y 4 secretos heredados sin efecto. No cambia el comportamiento. AB#101450 y AB#101452, Done; AB#101451 In Progress (decisiones pendientes que no bloquean la release).
7. **Despliegue con la pipeline Release (842).** Un botón por entorno, tres aprobaciones y una fase Ejecutar con la que Techedge lanza la release aprobada en la ventana, foto previa y vuelta atrás automática si algo falla (ADR-007 y ADR-008). AB#101582 y AB#101583, Done; AB#101581 Committed (se cierra con el hito 3, AB#101584).

Fuera de esta release, aunque aparezcan en los commits: el Bug AB#101437 (New: fallo de persistencia al procesar a la vez el mismo documento) solo está documentado, no corregido. Los repasos documentales (AB#101172 y AB#101446 a AB#101449, Done) y las mediciones de v1.1.0 y v1.1.1 (AB#100930, AB#100983 y AB#100988, Done) tampoco cambian el comportamiento. AB#100252 (Task Done) cambia el orquestador internamente sin efecto visible.

## Contenido de la release

Las tres listas de la Fase 0 del runbook (0.5 y 0.6).

Desde el hito 3 (AB#101584) la ventana de PRE se hace con la pipeline Release (842) y `targetEnvironment=pre` sobre `develop`; pasos del lanzamiento en [RELEASE_MANAGEMENT.md, 2.0](../../procedimientos/RELEASE_MANAGEMENT.md#20-camino-principal-pipeline-release-842). El orden manual decidido el 2026-11-26 (832 `pre` con `applyMissingConfig=false` → pausar ingesta → 799 → `aplicar-luna.ps1` → reinicio → copia de artefactos v5 → 07 → 832 con `applyMissingConfig`) queda como respaldo en `GUIA_OPERADOR_PRE.md`.

### Migraciones y scripts fuera de EF
- Migraciones EF: `20261126190743_ReleaseAplicada` (aditiva: solo crea la tabla `dbo.ReleaseAplicada` y su índice; no toca datos ni tablas existentes).
- `scripts/migrations/gpt56-luna/aplicar-luna.ps1 -Environment pre` (scripts 01, 02, 05, 03, 09 y 08 de luna). Crea las 4 filas de luna de `ModeloConfigs`; no las crea el 832.
- `scripts/migrations/clasificador-embeddings/07-modeloconfig-embeddings-modo-version.sql` (modo `hibrido`, artefacto v5).
- `scripts/storage/copy-embeddings-artifacts.ps1 -Version v5 -TargetEnvironment pre`.
- Pipeline 832 con `applyMissingConfig` (altas por clave natural, ADR-005): 24 tipologías más CERJ-71 y LIPR-13 de `CatalogoTdn2`.
- `scripts/configuration/remove-legacy-keyvault-secrets.ps1 -TargetEnvironment pre` (borrado de secretos heredados).
- `scripts/storage/set-lifecycle-documents-clasif.ps1 -Environment pre` (lifecycle de blobs).
### Configuración
- App settings fijados por el 799 en cada despliegue: `PromptDefaults__ModelKey=prompt.gpt56-luna` y `GDC__BypassSslValidation=false`.
- `ModeloConfigs` · script 07 · fila `clasificador.embeddings` a modo `hibrido`, umbrales 0,6/0,5/0,8, artefacto v5 (ADR-006).
- `ModeloConfigs` · `aplicar-luna.ps1` · 4 filas de luna y PromptTemplates de luna (ADR-004).
- `Tipologias` y `CatalogoTdn2` · 832 con `applyMissingConfig` · 24 tipologías, CERJ-71 y LIPR-13 (ADR-005).
- Secretos heredados de Key Vault retirados (solo nombres en el script; AB#101450).
### Artefactos de IA
- Deployment `gpt-5.6-luna` (DataZoneStandard, 150K), lo crea el 832 en PRE desde `infra/ai/deployments.pre.json`.
- Artefactos `modelos/clasificador-embeddings/v5/` en el storage de PRE (copia desde DEV).

## Diff frente a v1.1.1

186 commits (`git log v1.1.1..85626406 --oneline`), agrupados por AB# (n = commits que lo citan). Desde `85626406` hasta `develop` (2026-11-30) entran además los hitos 1 y 2 de la pipeline Release: AB#101581 (2), AB#101582 (3), AB#101583 (40) y más commits de AB#101570; en `src/` solo entran la entidad y la migración aditiva de `dbo.ReleaseAplicada` y tests unitarios (`git diff --stat 85626406..develop -- src/`, 8 ficheros). El commit que se despliega es el HEAD de `develop` en el run de la 842 y se anota en la cabecera al lanzarlo.

### PBIs
- AB#99939 (18) cutover de gpt-5.6-luna en DEV, ADR-004; menores AB#101438 (5) y Bug AB#101437.
- AB#101570 (22) release v1.2.0: PRE espejo de DEV, ADR-006, scripts de luna, embeddings y smoke.
- AB#101124 (9) identidad SAREB en el Admin (subtareas AB#101125, AB#101126, AB#101127, AB#101128).
- AB#101075 (5) y AB#101164 (1) altas de configuración por clave natural en el 832 (ADR-005).
- AB#101564 (5) corte v5 de embeddings Lote 4.
### Features
- AB#101411 (2) Tdn1 por familia en la tipología virtual · AB#101412 (5) scripts de DEV y mediciones de la caché de prompt de luna · AB#101428 (6) breakpoint del tramo estable de la caché · AB#101435 (6) y AB#101433 (2) umbral de confianza en la tipología virtual y golden completo · AB#101414 (1) manual de luna.
- AB#101074 (2) alta de 19 tipologías solo clasificación.
- AB#100780 (8), AB#100779 (1), AB#101405 (4), AB#101421 (3), AB#101418 (3), AB#101313 (4) clasificador por embeddings: modelos v2-v5, sombra, runbook de cortes y especificaciones.
### Fixes
- AB#101245 (4) reintento por mitades ante HTTP 400 por longitud en embeddings.
- AB#101553 (12) validación TLS del GDC contra la CA de SAREB (`GDC__BypassSslValidation`).
- AB#101372 (2) `apply-sql-dev.ps1` rechaza servidores que no sean DEV · AB#101373 (2) y AB#101374 (1) comprobaciones y precisiones de la spec de luna.
- AB#100930 (2), AB#100988 (1), AB#100983 (1) observación posterior a v1.1.0 y v1.1.1 en PRO (registro de release).
### Infraestructura
- AB#101370 (4) deployment `gpt-5.6-luna` de DEV a 150K TPM · AB#101371 (10) deployment de luna de DEV en la infraestructura real.
- AB#99934 (5) prueba de gpt-5.6-luna en DEV · AB#99938 (1) `PromptDefaults__ModelKey` por entorno en el pipeline.
- AB#100252 (1) contratos: clave de sistema para el sondeo de estado.
### Configuración
- AB#101450 (14) retirada de app settings heredados (27 settings y 4 secretos) · AB#101447 (5) diseño de esa retirada · AB#101452 (5) retirada de `.env.example` y versionado de CLAUDE.md · AB#101451 (3) decisiones sobre MONITOREO, contactos y secreto `GDC--Endpoint`.
- Repaso documental AB#101445 y derivadas: AB#101446 (1), AB#101448 (2), AB#101449 (2), AB#101126 (2, ver identidad SAREB).
- AB#101172 (3) bloques de decisiones del documento de arquitectura intactos.

## Aprobación

| Puerta | Fecha | Resultado | Evidencia |
|---|---|---|---|
| 1 Smoke E2E PRE | 2026-12-02 | PASS (6/6; Test Plan 5 Passed, 3 N/A; KQL: solo hosts de IA de PRE, 0 no 2xx, 0 referencias a PRO) | Run 80366, stage Verificación; [`evidencias/run-80366-pre/smoke-report-20261202-122251.md`](evidencias/run-80366-pre/smoke-report-20261202-122251.md), `smoke-resumen.json` y [`kql-hosts-ia-puerta1.txt`](evidencias/run-80366-pre/kql-hosts-ia-puerta1.txt) |
| 2 Golden | 2026-12-02 | PASS: TDN1 64,88% frente a 64,67% (p=1,0000) y TDN2 39,19% frente a 39,61% (p=0,5000), diferencia dentro del ruido | Golden de PRE `20261202-150308-v1.2.0-pre-golden` (467/467 OK, 14:03-15:13 UTC, modelo `classification.gpt56-luna`, DocumentIA.Batch `b583535`) frente a la línea base de DEV `20261126-hibrido-v5-gpt56-luna-golden`; [`evidencias/run-80366-pre/golden-compare-puerta2.md`](evidencias/run-80366-pre/golden-compare-puerta2.md) |
| 3 Coste (obligatoria: la release toca la IA) | 2026-12-03 | PASS: SRBRGPREDOCSAI factura el 02/12 los meters de IA del run, el smoke y la golden (gpt-5.6-luna 6,49 M tokens de entrada y 72 k de salida por 0,65 EUR, embeddings 1,53 M tokens, gpt 4.1 y Content Understanding de la validación de analyzers de la stage IA, 2,29 k páginas S0; IA del día 23,57 EUR); Cost Management y Azure Monitor cuadran meter a meter en PRE; PRO sin rampa atribuible a la release (Azure Monitor: 26 llamadas gpt-4o-mini y 48 páginas repartidas en horario laboral, 0 en los cubos del run y del smoke). Cost Management de PRO no leído (401 RBACAccessDenied sin PIM); PRO cubierto por Azure Monitor, que es lo que exige el criterio | [`evidencias/run-80366-pre/puerta3-coste-2026-12-02.txt`](evidencias/run-80366-pre/puerta3-coste-2026-12-02.txt) |
| 4 Deriva | 2026-12-02 | PASS: hash idéntico en las cinco tablas | Referencia [`config-v1.2.0-pre.hashes.json`](evidencias/run-80366-pre/config-v1.2.0-pre.hashes.json) (export final del run 80366, 12:21 UTC) frente a [`config-v1.2.0-pre-puerta4.hashes.json`](evidencias/run-80366-pre/config-v1.2.0-pre-puerta4.hashes.json) (15:13 UTC, tras las puertas 1 y 2) |

Test Plan 100069 (SMK-1..8): run 1077050 el 2026-12-02, 5 Passed (SMK-1, 3, 4, 5 y 6) y 3 N/A (SMK-2, 7 y 8), igual que la referencia en DEV (run 1076980, 5 Passed y 3 N/A).
Go: 2026-12-03 · Ignacio Varas Crisologo. Las cuatro puertas en PASS (1, 2 y 4 el 2026-12-02; 3 el 2026-12-03); Cost Management de PRO no leído por falta de PIM y PRO cubierto por Azure Monitor, aceptado por quien aprueba.

## Runs de pipeline

| Pipeline | Entorno | Run | Resultado |
|---|---|---|---|
| 832 dryRun (`applyMissingConfig=true`) | pre | 80266 (2026-11-26) | 30 altas previstas |
| 842 Release | pre | 80336 (2026-11-30, `develop` 115b67b8) | Cancelado en la aprobación 1: se decide lanzar sobre `release/v1.2.0` (foto de DEV). Guard y Build & Test verdes; `Foto` y siguientes saltadas, PRE sin tocar |
| 842 Release | pre | 80366 (Release-20261201.2, `release/v1.2.0` 98c93f05, `simularFalloEn=ninguna`; lanzado 2026-12-01 08:07 UTC, Ejecutar concedido 2026-12-02 11:02 UTC, fin 12:51 UTC) | **Verde.** Todas las stages en verde; Foto fallida y Vuelta atrás omitidas. Detalle abajo. Artefacto [`release-pre-80366`](https://sareb.visualstudio.com/AI%20DocClassExt/_build/results?buildId=80366&view=artifacts&type=publishedArtifacts) con `resumen.md` (copia en [`evidencias/run-80366-pre/resumen.md`](evidencias/run-80366-pre/resumen.md)) |
| 807 Migrations-BD | pre | | |
| 799 completo | pre | | |
| 842 Release | prod | 80395 (Release-20261203.1, `master` 3e7afd80; lanzado 2026-12-03 10:07 UTC, fin 2026-12-10 19:47 UTC) | **Rojo, vuelta atrás completa.** Cae en la stage IA, en `validate-analyzer.ps1`: CERA16_v1 al 83,8% y CU_NS_1.4_3 al 84,3% frente al umbral del 85%, con el markdown idéntico en 30 de 30 documentos. Arreglo `bcfc297c`: en prod no se valida |
| 842 Release | prod | 80456 (Release-20261210.1, `master` bcfc297c; 2026-12-10 19:57-20:48 UTC) | **Rojo, vuelta atrás completa.** Cae en la stage Verificación: Smoke: S-S3 con `HTTP 404 DeploymentNotFound` (no existía el deployment `gpt-5.6-luna` en PRO); S-S2 y S-S4 fallan también. Arreglo `c183a3e3` (ADR-010) |
| 842 Release | prod | 80465 (Release-20261211.1, `master` c183a3e3; lanzado 2026-12-11 08:06 UTC, Ejecutar concedido 2026-12-16 19:02 UTC, fin 19:42 UTC) | **Rojo, vuelta atrás completa.** Cae en Configuración, paso 1 del manifiesto (`aplicar-luna.ps1`): el 03 creó `ModeloConfigs__bak_20261216_192836` y el 09 empezó en el mismo segundo e intentó crear la misma tabla («There is already an object named …»). Arreglo `eb9c6557`. Copia de las evidencias en [`evidencias/run-80465-prod/`](evidencias/run-80465-prod/) |
| 842 Release | prod | 80562 (Release-20261216.1, `master` eb9c6557, `simularFalloEn=ninguna`; lanzado 2026-12-16 19:47 UTC, Ejecutar concedido 20:26 UTC, fin 21:04 UTC) | **Verde.** Todas las stages en verde; Foto fallida y Vuelta atrás omitidas. Detalle abajo. Artefacto [`release-prod-80562`](https://sareb.visualstudio.com/AI%20DocClassExt/_build/results?buildId=80562&view=artifacts&type=publishedArtifacts) con `resumen.md` (copia en [`evidencias/run-80562-prod/resumen.md`](evidencias/run-80562-prod/resumen.md)) |

Los runs 807 y 799 no se lanzan en pre ni en prod: desde el hito 3 los sustituyen las stages Migraciones y Código de la 842 (RELEASE_MANAGEMENT 2.0). Cada reintento en prod fue un run nuevo (RELEASE_MANAGEMENT 2.0.8).

### Run 80366 en PRE, por stage

Datos del timeline del run y de su artefacto `release-pre-80366`, leídos el 2026-12-02.

| Stage | Hora UTC | Resultado y datos |
|---|---|---|
| Guard | 12-01 08:07-08:14 | Verde: Kudu de pre y registro de la release comprobados |
| Build & Test | 12-01 08:14-08:20 | Verde: 0 warnings, tests unitarios 1682/1682 |
| Aprobación | 12-01 08:14 → 12-02 11:02 | Tres aprobaciones concedidas: 1.ª 08:16, 2.ª 12-01 11:13, 3.ª 12-02 11:02 |
| Ejecutar | 12-02 11:02-11:05 | Concedido por el ejecutor (Aprobadores Techedge) |
| Foto | 11:09-11:13 | Ingesta pausada; copias `CatalogoTdn1__rel_80366` (60), `CatalogoTdn2__rel_80366` (1186), `Tipologias__rel_80366` (213), `ModeloConfigs__rel_80366` (29), `PromptTemplates__rel_80366` (8); foto de 7 app settings y del código de las tres apps |
| Migraciones | 11:13-11:20 | 38 aplicadas, 1 pendiente; cierre «Migrations aplicadas y verificadas correctamente. Ultima: 20261126190743_ReleaseAplicada» |
| IA | 11:24-11:47 | Export de config de DEV y promoción de artefactos de IA, en verde |
| Código | 11:47-11:55 | Functions (código y settings), Admin y AssetResolver desplegados; contrato de configuración validado |
| Configuración | 11:58-12:05 | Pasos del manifiesto aplicados: `aplicar-luna.ps1`, `copy-embeddings-artifacts.ps1` y `07-modeloconfig-embeddings-modo-version.sql`; reinicio con health en verde |
| Altas de config | 12:07-12:17 | `CatalogoTdn2` 1186 → 1188 (+2: CERJ-71 y LIPR-13), `Tipologias` 213 → 237 (+24); copias `__bak_configseed_build80366`; reinicio con health en verde |
| Verificación | 12:20-12:25 | Export final y diff frente a DEV: 0 altas pendientes; smoke 6/6 y Test Plan 100069 run 1077050 |
| Fin | 12:28-12:51 | Ingesta reactivada («Ingesta Activa en srbapppredocai»), cierre de la v1.2.0 registrado en `dbo.ReleaseAplicada`, artefacto publicado |

Incidencias del run:
- Fin tardó 23 minutos: el `Initialize job` del pool `docia-mdp-private` agotó los 1200 s descargando la tarea `AzureCLI 2.283.3`; al reintentar, todas las tareas se descargaron en segundos. Sin efecto en el resultado. Causa probable: corte puntual de red del pool (sin verificar). Se vigila en el run de PRO.

Diferencias de configuración que quedan frente a DEV tras el run ([`diff-config-despues.txt`](evidencias/run-80366-pre/diff-config-despues.txt)): las mismas 11 filas de `ModeloConfigs` (`tarifas.ia`, 9 de `azure-content-understanding` y `extraction.gpt5-mini`) y 2 `PublishedAtUtc` de `PromptTemplates` de clasificación restringida, las mismas que había antes de la stage Altas, sin filas que falten en ninguno de los dos lados. No afectan a la puerta 4, que compara PRE consigo mismo. Son diferencias entre entornos por explicar fila a fila antes de la Fase 4 (sin verificar: los valores salen truncados en el diff).

### Run 80562 en PRO, por stage

Datos del timeline del run y de su artefacto `release-prod-80562`, leídos el 2026-12-16.

| Stage | Hora UTC | Resultado y datos |
|---|---|---|
| Guard | 19:48 | Verde: Kudu de prod y registro de la release comprobados |
| Build & Test | 19:49-19:54 | Verde: 0 errores, 4 warnings `NU1903` (ver Validación), tests unitarios 1682/1682 |
| Aprobación | 19:48 → 20:26 | Tres aprobaciones concedidas: 1.ª 19:50, 2.ª 20:22, 3.ª 20:26 |
| Ejecutar | 20:26 | Concedido por el ejecutor (Aprobadores Techedge) |
| Foto | 20:29-20:36 | Ingesta pausada; copias `CatalogoTdn1__rel_80562` (60), `CatalogoTdn2__rel_80562` (1188), `Tipologias__rel_80562` (239), `ModeloConfigs__rel_80562` (29), `PromptTemplates__rel_80562` (8); foto de 7 app settings y del código de las tres apps |
| Migraciones | 20:36-20:39 | «Migrations en el repo: 38. Ultima: 20261126190743_ReleaseAplicada» y «Migrations aplicadas en DocumentIA@srbsqlprodocai: 39. Pendientes: 0». La `ReleaseAplicada` entró en PRO con el primer run que pasó Migraciones (80395), porque la vuelta atrás no deshace migraciones EF (ADR-007); la diferencia 38/39 no se ha revisado |
| IA | 20:39-20:41 | Export de config de PRE y promoción de artefactos de IA, en verde; sin validación de analyzers en prod (`bcfc297c`); deployments de `deployments.prod.json` aplicados (ADR-010) |
| Código | 20:42-20:49 | Functions (código y settings), Admin y AssetResolver desplegados; contrato de configuración validado |
| Configuración | 20:49-20:53 | Pasos del manifiesto aplicados: `aplicar-luna.ps1` (01, 02, 05, 03, 09 y 08, con backups `…__bak_20261216_205006243` a `…_205011914`), `copy-embeddings-artifacts.ps1` y `07-modeloconfig-embeddings-modo-version.sql`; reinicio con health en verde |
| Altas de config | 20:54-20:58 | Sin altas: el diff frente a PRE da 0 filas solo en PRE; reinicio con health en verde |
| Verificación | 20:58-21:02 | Export final y diff frente a PRE; smoke 6/6 y Test Plan 100069 run 1077112 (5 Passed, 3 N/A) |
| Fin | 21:02-21:04 | Ingesta reactivada («Ingesta Activa en srbappprodocai») y cierre de la v1.2.0 registrado en `dbo.ReleaseAplicada` |

Diferencias de configuración de PRO frente a PRE tras el run ([`diff-config-despues.txt`](evidencias/run-80562-prod/diff-config-despues.txt)): ninguna en `CatalogoTdn1`, `CatalogoTdn2`, `ModeloConfigs` (33 filas en los dos), `PluginTipologiaConfigs` y `PromptTemplates`; 2 tipologías distintas, `cncv.58` y `comu.46`. Comparado el JSON el 2026-12-16 con una lectura en las dos BD: la única diferencia es `promptConfig.modelKey`, que en PRE vale `default.gpt4o-mini` y en PRO no existe. Las dos se dieron de alta a mano en PRE el 2026-12-04 (AB#101605), después de que el script 08 de luna se aplicara en PRE (run 80366), y conservan el modelo fijado; en PRO el 08 se aplicó en este run y heredan `PromptDefaults:ModelKey` (luna) como el resto. La deriva está en PRE y se corrige allí, fuera de esta release.

Incidencias del run: ninguna. El pool `docia-mdp-private` no repitió el timeout de `Initialize job` visto en el Fin del run 80366.
