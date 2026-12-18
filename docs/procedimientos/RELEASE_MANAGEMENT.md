# Runbook de release — DEV → PRE → PRO

> Última revisión: 2026-12-18 (AB#101781: la stage Fin borra los respaldos antiguos de BD; 2.0.3, 2.0.9 y 5.6; en `dev` las tres aprobaciones y `Ejecutar` de la 842 se piden al responsable del producto, Anexo A). Revisión previa: 2026-12-01 (AB#101584: fase Ejecutar tras las tres aprobaciones, 2.0.4 a 2.0.7). Revisión previa: 2026-11-30 (AB#101584: la Fase 2 pasa a la pipeline Release 842, apartado 2.0; 2.1 a 2.4 quedan como respaldo manual; 842 en el Anexo A). Revisión previa: 2026-11-27 (AB#101582: 799 y 832 por defecto en `dev` y el 832 con `dryRun` por defecto; el 802 despliega con `zipDeploy` como el 799). Revisión previa: 2026-11-26 (AB#101570: paso 0.7 de la Fase 0 y nota del Anexo A sobre los step templates); anterior: 2026-11-25 (AB#101450, retirada de los app settings heredados sin efecto); anterior: 2026-11-22 (AB#101447, contraste con los siete `azure-pipelines*.yml`, `scripts/**`, `infra/ai/**` y `docs/releases/`). El catálogo del Anexo A coincide con los YAML; pools: `windows-latest` salvo `docia-mdp-private` (832 entero y Apply de 807). Las menciones a gpt-4o-mini de este documento describen PRE y PRO; en DEV el modelo generativo es gpt-5.6-luna desde el 2026-11-20 (ADR-004). Los checks de aprobación de los environments `pre` y `prod` (checks 64 y 65) existen desde el 2026-09-30; comprobado el 2026-11-23: los dos checks siguen activos (environments `pre` 39 y `prod` 34), los IDs de pipeline del Anexo A coinciden con Azure DevOps (799, 800, 801, 802, 803, 807, 828 y 832) y el secreto `GDC--Endpoint` sigue en `srbkvprodocai` (AB#101451).

Procedimiento permanente para llevar una versión de DocumentIA desde `develop` hasta PRO con
PRE como puerta técnica obligatoria. Sustituye a la versión anterior de este documento (agosto
de 2026) y absorbe `CI_CD_DEPLOYMENT_DETAILS.md`. Cada release crea su instancia en
`docs/releases/vX.Y.Z/` (ver [docs/releases/README.md](../releases/README.md)).

Lectores: quien ejecuta la release (proyecto) y quien la apoya en cuota, roles, red y service
connections (plataforma). El ejecutor se indica por fase; los pasos que pueden necesitar a
plataforma (alta del SPN en la BD antes de 2.1, cuota o roles en 2.4) lo dicen en el propio paso.

## Reglas fijas

1. **El esquema de BD va siempre antes que el código.** El código nuevo asume las columnas
   nuevas; el código anterior ignora las columnas que no conoce.
2. **PRE es puerta obligatoria.** Nada se despliega en PRO sin haber pasado por PRE con la
   misma versión de código, esquema, configuración y artefactos de IA.
3. **Nada llega a PRO sin las cuatro puertas en PASS (la 3, o N/A con motivo cuando no aplica) y el Smoke pre-release (Test Plan 100069).**
   Desde el 2026-09-30 los environments `pre` y `prod` de Azure DevOps tienen un check de
   aprobación (checks 64 y 65; ver 2.4). La puerta de la release sigue siendo el "go" escrito en
   `release.md` (Fase 3). Antes de esa fecha (verificado el 2026-09-24) no había ninguno.
4. **La configuración nunca se promociona por `Id`.** El export de DEV (`config-vX.Y.Z.sql`) es
   un MERGE por clave primaria con `IDENTITY_INSERT` y los `Id` no coinciden entre entornos: se
   usa como referencia y evidencia, y en PRE y PRO solo se aplican los seeds propios de la
   release (2.3 y 4.3) o las altas por clave natural del pipeline 832 con
   `applyMissingConfig` (ADR-005): solo filas que faltan en el destino, sin `Id`, nunca
   actualiza ni borra. Fuera de una release, esas mismas altas pueden aplicarse a mano con
   los tres scripts que componen ConfigSeed/ConfigApply, limitadas a tablas
   (`scripts/ai/export-config-release.ps1` del destino, `scripts/database/diff-config-exports.py
   --emit-inserts` con solo las claves `Tabla=Columna` que se quieran y
   `scripts/ai/apply-config-altas.ps1` con token de Entra y copia `__bak`), sin ejecutar la
   etapa de artefactos de IA del 832; así se alinearon las tipologías de PRE y PRO el
   2026-12-04 (AB#101608). Las actualizaciones de filas existentes (por ejemplo
   `CatalogoTdn1.TDN2_Prompt`) siguen necesitando un script SQL propio por entorno.

Acceso a SQL: `sqlcmd -G` falla por MFA en este entorno. Las consultas de los pasos (0.5, 4.1 y
las comprobaciones de 2.4.5) se lanzan con `pwsh ./scripts/database/query-sql.ps1 -Server <servidor> -Query "<consulta>"`,
que pide a az CLI un token para `https://database.windows.net/` y conecta con `AccessToken`
(mismo mecanismo que `replicate-config-data.ps1 -EntraAuth` y `export-config-release.ps1`).
Los `.sql` con lotes `GO` (`scripts/ai/*.sql`, índices de `scripts/database/`) no caben en ese
script: se ejecutan con el mismo token partiendo por `GO`, como hizo
`docs/auxiliares/temps/2026-09-20/run-sql-token.ps1` (no versionado a fecha 2026-09-24).

## Entornos

| Dato | DEV | PRE | PRO |
|---|---|---|---|
| Parámetro `targetEnvironment` | `dev` | `pre` | `prod` |
| Service connection | AI DocClassExt DEV | AI DocClassExt PRE | AI DocClassExt PRO |
| Grupo de recursos | SRBRGDEVDOCSAI | SRBRGPREDOCSAI | SRBRGDOCSAIPROD |
| Function App | srbappdevdocai | srbapppredocai | srbappprodocai |
| Admin (App Service) | srbwebadmindevdocai | srbwebadminpredocai | srbwebadminprodocai |
| AssetResolver | srbwebpluginassetresolverdev | srbwebpluginassetresolverpre | srbwebpluginassetresolver |
| Key Vault | srbkvdevdocai | srbkvpredocai | srbkvprodocai |
| SQL Server (BD `DocumentIA`) | srbsqldevdocai | srbsqlpredocai | srbsqlprodocai |
| `ENVIRONMENT_NAME` | Development | Preproduction | Production |
| Azure OpenAI | srbaisrv01devdocai | srbaisrv01predocai | upe48-mm2avmdm-swedencentral |
| Modelo generativo (deployment / `PROMPT_DEFAULTS_MODEL_KEY`) | gpt-5.6-luna, alias `prompt.gpt56-luna` (desde el 2026-11-20, ADR-004) | `gpt-4o-mini` (gpt-4.1-mini), `default.gpt4o-mini` | ídem PRE, hasta la siguiente release |
| Content Understanding primario / secundario | srbaisrv01devdocai / srbaisrv02devdocai | srbaisrv01predocai / srbaisrv02predocai | upe48-mm2avmdm-swedencentral / srbaisrv-westeurope |
| Document Intelligence | srbdidevdocai | srbdipredocai | srbdiprodocai |
| Suscripción (`subscriptionId` de `infra/ai/resources.<env>.json`) | 8764f9ff-fe37-4c03-bde9-6294622bef6d | a4f6b357-8f13-4488-9ee8-b9f635426f91 | 647c7246-54bc-4d31-b909-431cacf03272 |
| Environment de ADO (ID) | dev (38) | pre (39) | prod (34) |

## Cómo leer las fases

Cada fase tiene objetivo, prerrequisitos, pasos con casilla, verificación, vuelta atrás y
ejecutor. Los pasos numerados `N.M` se copian a `docs/releases/vX.Y.Z/runbook.md` y se marcan
con fecha y resultado. Comandos en Git Bash salvo los `.ps1`, que van con `pwsh`. Toda sesión
manual usa `az login` (sin credenciales en claro).

"Desde el commit candidato" (el de 0.1): los pasos locales se ejecutan tras
`git checkout <commit>`; los pipelines se lanzan sobre `develop` y en el resumen del run se
comprueba que el commit es el candidato. Si `develop` ha avanzado, no se sigue hasta aclararlo.
La pipeline Release (842) no se lanza sobre `develop` en pre: se lanza sobre la rama
`release/vX.Y.Z`, cortada del commit candidato (2.0.1), que congela la foto de DEV mientras
`develop` sigue avanzando. Guard rechaza en pre cualquier otra rama.

## Fase 0 — Preparación y versión

Objetivo: fijar qué se despliega y abrir el registro de la release. Ejecutor: proyecto.

Prerrequisitos: `develop` contiene todo lo que va en la release y `origin/develop` está al día.

- [ ] **0.1** Fijar el commit candidato: `git fetch origin && git log --oneline -1 origin/develop`. Anotar el hash.
- [ ] **0.2** Decidir la versión SemVer (regla en `docs/releases/README.md`) y el tag anterior (`git describe --tags --abbrev=0 origin/master` o el último `vX.Y.Z`; para la primera release, `deploy-pro-2026-09-20`).
- [ ] **0.3** Crear `docs/releases/vX.Y.Z/` copiando `docs/releases/_plantilla/` y rellenar la cabecera de `release.md`.
- [ ] **0.4** Listar los cambios: `git log <tag-anterior>..<commit> --oneline` y clasificar por PBIs, features, fixes, infraestructura y configuración en `release.md` (los `AB#` salen de los mensajes).
- [ ] **0.5** Identificar las migraciones nuevas frente a la última aplicada en PRO (consulta abajo) y los scripts de la release fuera de EF (índices `ONLINE`, procedimientos, seeds de configuración en `scripts/`). Anotar en `release.md`.

      ls src/backend/DocumentIA.Data/Migrations | tail
      pwsh ./scripts/database/query-sql.ps1 -Server srbsqlprodocai.database.windows.net -Query "SELECT TOP 1 MigrationId FROM __EFMigrationsHistory ORDER BY MigrationId DESC"

- [ ] **0.6** Identificar cambios de configuración (ModeloConfigs, PromptTemplates, Tipologias, CatalogoTdn1, CatalogoTdn2, PluginTipologiaConfigs) y de artefactos de IA (`infra/ai/deployments.<env>.json`, `infra/ai/cu-analyzers.json`, `infra/ai/di-artifacts.json`). Anotar en `release.md`.
- [ ] **0.7** Fijar la versión en `releases/CURRENT` (una línea, por ejemplo `v1.2.0`) y los pasos de configuración de la release en `releases/<versión>/release.json` (convención en `releases/README.md`; `"pasos": []` si no hay scripts). Validar con `pwsh -NoProfile -File ./scripts/release/Test-ReleaseManifest.ps1 -ManifestPath ./releases/<versión>/release.json` (exit 0). Lo lee la pipeline Release (842). Escribir también `releases/<versión>/cambios.md` (resumen para las aprobaciones, ver 2.0.1).

Verificación: `release.md` tiene commit, versión, tag anterior y las tres listas de la sección
"Contenido de la release" (migraciones y scripts fuera de EF, configuración, IA), aunque estén
vacías.
Vuelta atrás: no aplica; la fase no toca ningún entorno. Si cambia el commit candidato, se
repite desde 0.1 y se reescribe la cabecera de `release.md`.

## Fase 1 — DEV

Objetivo: demostrar que el commit candidato funciona en DEV con su IA propia. Ejecutor: proyecto.

Prerrequisitos: esquema de DEV al día (pipeline 807 Migrations-BD con `targetEnvironment=dev`) y
DEV desplegado con el commit candidato (pipeline 799 `targetEnvironment=dev` o los pipelines por
componente). El pipeline 802 (Functions) despliega en DEV desde cualquier rama remota, también
ramas de trabajo (`bugfix/*`, `feature/*`), para validar un fix antes del merge; PRE y PRO solo
desde `main` o `develop`.

- [ ] **1.1** Build, tests y formato en local sobre el commit candidato con los comandos del bloque siguiente; copiar los n/n a `release.md`.

      dotnet build src/backend/DocumentIA.sln
      dotnet test src/backend/DocumentIA.Tests.Unit
      dotnet test src/backend/DocumentIA.Tests.Admin
      dotnet test src/plugins/DocumentIA.AssetResolver.Tests
      dotnet format src/backend/DocumentIA.sln --verify-no-changes

  El build no debe añadir warnings.

- [ ] **1.2** E2E en DEV: `pwsh ./tests/e2e-postdeploy/run-e2e-postdeploy.ps1 -Environment dev -Profile smoke` y después `-Profile full -Parallel 2`. Requiere `tests/e2e-postdeploy/config/environments.json` (gitignored). FAIL esperados y vigentes están en `tests/e2e-postdeploy/README.md`.
- [ ] **1.3** Export de configuración de referencia desde DEV con `export-config-release.ps1` (comando abajo); copiar el `.hashes.json` a `docs/releases/vX.Y.Z/evidencias/`.

      pwsh ./scripts/ai/export-config-release.ps1 -SourceServer srbsqldevdocai.database.windows.net -ReleaseTag vX.Y.Z

  Genera `artifacts/db-config/config-vX.Y.Z.sql` y `config-vX.Y.Z.hashes.json` (gitignored).
  Es la referencia de DEV para los diffs por clave natural de 2.3 y 4.3; no se aplica en
  ningún entorno.

Verificación: smoke 6/6, full sin FAIL no esperados, `.hashes.json` guardado.
Vuelta atrás: no aplica (DEV no es destino de la release).

## Fase 2 — PRE, puerta técnica

Objetivo: reproducir en PRE exactamente lo que irá a PRO y pasar las cuatro puertas. Ejecutor:
proyecto; plataforma solo si falta cuota, rol o red.

Prerrequisitos: Fase 1 completa. El SPN de la service connection de PRE está dado de alta en la
BD (`scripts/database/grant-pipeline-sql-user.sql`, one-time por entorno; lo ejecuta un
administrador de Entra del servidor SQL, plataforma si el proyecto no lo es).

### 2.0 Camino principal: pipeline Release (842)

Desde la v1.2.0 (AB#101584) la Fase 2 se ejecuta con la pipeline **Release** (ID 842,
`azure-pipelines-release.yml`; ADR-007 y ADR-008): un run por entorno que hace en orden
esquema, IA, código, configuración y altas, verifica con el smoke y, si algo falla, deshace solo
lo hecho. Los apartados 2.1 a 2.4 quedan como camino manual de respaldo (guía de la release, por
ejemplo [GUIA_OPERADOR_PRE.md](../releases/v1.2.0/GUIA_OPERADOR_PRE.md)). La pipeline cubre la
puerta 1 (smoke) y deja el export de referencia de la puerta 4; las puertas 2 y 3 se pasan aparte
según 2.5. Detalle técnico de stages, jobs y artefactos: [pipelines/README.md](../../pipelines/README.md#pipeline-release).

- [ ] **2.0.1** Antes de lanzar: `releases/CURRENT` dice la versión, `releases/<versión>/release.json` lleva los pasos de configuración y `releases/<versión>/cambios.md` el resumen en lenguaje de negocio (líneas que empiezan por «- », se recomiendan de 3 a 8; sin fichero o sin ninguna viñeta Guard no deja lanzar en pre ni prod), todo en `develop`. Crear la rama de la versión desde el commit candidato y subirla: `git branch release/<versión> <commit> && git push origin release/<versión>` (Guard solo acepta en pre `release/<versión de releases/CURRENT>`). `pwsh -NoProfile -File ./scripts/release/Test-ReleaseManifest.ps1 -ManifestPath ./releases/<versión>/release.json` sale con 0. Avisar a los tres aprobadores y al ejecutor de `pipelines/templates/variables/aprobadores.yml` (hoy: Ignacio Varas, `[sareb]\OperacionesIT` y `[AI DocClassExt]\Aprobadores Techedge`, que también es el ejecutor) de la ventana: el ejecutor concede `Ejecutar` dentro de ella.
- [ ] **2.0.2** Lanzar: Pipelines → *Release* → *Run pipeline*. Rama `release/<versión>` para pre (`master` para prod, Fase 4); `targetEnvironment=pre`; `simularFalloEn=ninguna`. En la cabecera del run comprobar rama, parámetros y commit (debe ser el HEAD de `release/<versión>`, el commit candidato que se anota en `release.md`). Si no coinciden, cancelar: hasta conceder `Ejecutar` no se ha tocado nada.
- [ ] **2.0.3** Guard (solo lectura, unos minutos): comprueba rama, manifiesto y `cambios.md`, aprobadores, registro `dbo.ReleaseAplicada`, permisos de la service connection y Kudu de las tres apps. Si falla, el run acaba en rojo sin tocar nada: corregir la causa y lanzar un run nuevo. Si la versión ya está cerrada en ese entorno, el run termina en verde sin hacer nada y con un aviso.
- [ ] **2.0.4** Build y aprobaciones, en paralelo. Build compila y pasa los tests. Las aprobaciones se piden una tras otra (1 Ignacio, 2 OperacionesIT, 3 Techedge), cada una cuando se concede la anterior, con un plazo de 7 días cada una. Cada aviso muestra versión, commit, rama y el resumen de lo que se despliega (cambios de `cambios.md` y pasos del manifiesto para ese entorno). Aprobar significa desplegar ese commit, no el que tenga la rama en ese momento. Un rechazo o un plazo vencido dejan el run en rojo sin haber tocado nada. En prod la primera pide además confirmar las cuatro puertas de PRE.
- [ ] **2.0.5** Ejecutar. Tras la tercera aprobación la release queda aprobada y en espera, sin tocar el entorno, en la fase `Ejecutar`: la lanza el grupo Aprobadores Techedge (`ejecutor` de `aprobadores.yml`) dentro de la ventana acordada, concediendo esa validación. No es otra aprobación: al concederla arranca la ventana (mantenimiento, foto y despliegue). Plazo de 7 días; un rechazo o un plazo vencido dejan el run en rojo sin haber tocado nada. Desde ahí la pipeline sigue sola. No tocar el entorno a mano mientras corre.

  | Stage | Qué hace | Si falla |
  |---|---|---|
  | Foto | Pausa la ingesta (`AzureWebJobs.IngestDocument.Disabled`), espera a que se vacíen las orquestaciones en curso y guarda copia de app settings, tablas de configuración (`<Tabla>__rel_<BuildId>`) y código de las tres apps. | `FotoFallida` reactiva la ingesta; no se ha tocado nada más. |
  | Migraciones | Migraciones EF (como el 807). | Vuelta atrás |
  | IA | Export de la configuración del origen y promoción de los artefactos de IA (como el 832): deployments y analyzers. | Vuelta atrás |
  | Codigo | Despliega Functions con sus settings, Admin y AssetResolver, y valida la configuración (como el 799). | Vuelta atrás |
  | Configuracion | Pasos de `release.json` del entorno, borrado de secretos heredados de Key Vault, ciclo de vida del storage y reinicio con health. | Vuelta atrás |
  | Altas | Solo pre y prod: alta de la configuración que falta por clave natural (832 con `applyMissingConfig=true`, ADR-005). | Vuelta atrás |
  | Verificacion | Export de la configuración final, diff frente al origen, smoke E2E y publicación en el Test Plan 100069. | Vuelta atrás |
  | Fin | Reactiva la ingesta, registra la versión como cerrada, borra las tablas de respaldo de más de 7 días de releases anteriores (`<Tabla>__rel_<build>`, `<Tabla>__bak_configseed_build<id>` y `<Tabla>__bak_<fecha>`; lista en `respaldos-borrados.json`) y publica el artefacto `release-<env>-<build>` con `resumen.md`. | Run en rojo; el siguiente run lo rehace. Si solo falla el borrado de respaldos, el run queda con avisos y la release es válida. |

- [ ] **2.0.6** Vuelta atrás automática (stage `VueltaAtras`): si falla cualquier stage de Migraciones a Verificacion, restaura las tablas de configuración y los app settings desde la foto, redespliega el código de la foto en las apps que llegaron a desplegarse, marca la versión como revertida, reactiva la ingesta y deja el run en rojo con `resumen.md`. No deshace: migraciones EF, analyzers de CU copiados, secretos heredados borrados, deployments de IA (aditivos) ni el artefacto de embeddings copiado (ADR-007). Abrir `resumen.md`: debe decir «Vuelta atras: completa»; si dice «INCOMPLETA», terminar a mano con el Anexo B.
- [ ] **2.0.7** Cancelar: antes de conceder `Ejecutar` se cancela o se rechaza sin consecuencias. Después de `Foto` no se cancela salvo emergencia: un run cancelado no dispara la vuelta atrás y deja la ingesta pausada y el entorno a medias. Pasos para ese caso en [pipelines/README.md, «Cancelar o reintentar»](../../pipelines/README.md#cancelar-o-reintentar).
- [ ] **2.0.8** Reintentar: siempre con un run nuevo, nunca con *Rerun failed jobs* ni *Retry stage*. Guard lee el registro y los pasos del manifiesto ya aplicados se saltan por hash.
- [ ] **2.0.9** Volver atrás una release que terminó en verde: no hay botón. Se decide en la Fase 3 y se hace por capas con el Anexo B. Las copias `<Tabla>__rel_<BuildId>` del run siguen en la BD hasta que las borre la stage `Fin` de una release posterior en verde, nunca antes de 7 días.
- [ ] **2.0.10** Registrar en `docs/releases/<versión>/release.md` (tabla «Runs de pipeline») y en `runbook.md` el run, su resultado y el enlace al artefacto `release-<env>-<build>`. Después, puertas 2 a 4 según 2.5, y completar la puerta 1 con la KQL «hosts de IA» del Anexo D sobre la ventana del smoke, que la pipeline no ejecuta. `az monitor app-insights query` falla tras el proxy corporativo; la consulta se lanza por `POST https://api.applicationinsights.io/v1/apps/<AppId>/query` con un token de az CLI (`--resource https://api.applicationinsights.io`). La puerta 4 compara el export de PRE tras las puertas 1 y 2 con el `config-<versión>-<env>.hashes.json` que deja la stage Verificacion (artefacto `release-<env>-<build>`), que hace de referencia de 2.3.4.

### 2.1 Esquema

- [ ] **2.1.1** Pipeline 807 Migrations-BD con `targetEnvironment=pre` desde el commit candidato. El stage Generate publica `migrations.sql`; el stage Apply corre en el pool privado `docia-mdp-private` y su pre-check compara el conjunto de migraciones aplicadas con el del repo (no solo la última).
- [ ] **2.1.2** En el log del stage Apply, `Pendientes: N` lista exactamente las migraciones de 0.5 y el cierre es `Migrations aplicadas y verificadas correctamente` (`MigrationsScript` es idempotente y contiene todas las del repo, no solo las nuevas).
- [ ] **2.1.3** Scripts SQL de la release fuera de EF listados en 0.5, aplicados en PRE con token de Entra y medidos (duración por lote); antes de 2.1.1 si sustituyen a una migración EF (la registran en `__EFMigrationsHistory`).

Ejemplos de 2.1.3: `scripts/database/indice-monitor-costes-pro.sql` (AB#100662, aplicado en PRE
y PRO), `indice-monitor-reutilizacion-pro.sql` (release del 20/09) e `indice-documento-clave-pro.sql` (AB#100930: añade las columnas `ClaveIntencion`, `ClaveIntencionJson` y `MotivoReutilizacion`, crea `IX_DocumentoEjecuciones_Documento_Clave` ONLINE y registra la migración `ClaveIntencionDedup` en `__EFMigrationsHistory`, de modo que 4.2 cierre en `Pendientes: 0`). Patrón recomendado en
`docs/procedimientos/DATABASE_MIGRATION_STRATEGY.md`.

La primera release que lleve el clasificador por embeddings (AB#100779, develop 2aa9f02)
aplica aquí, antes de 2.2 y de 4.1, `scripts/migrations/clasificador-embeddings/01-modeloconfig-clasificador-embeddings.sql`
con `@Modo='off'` y después el `02-tarifas-embeddings-deployments.sql`: sin la fila, cada
ejecución emite el evento `Classification.Embeddings` con `fila_ausente` (ver el README de esa carpeta).

Vuelta atrás: ver Anexo B, capa 4. El código anterior tolera columnas nuevas, así que un esquema adelantado no obliga a retroceder.

### 2.2 Código

- [ ] **2.2.1** Pipeline 799 con `targetEnvironment=pre` desde el commit candidato. Stages esperados: Build → DeployFunctions (jobs Functions y Admin) → DeployAssetResolver → ValidateConfiguration. `RunMigrations` aparece como omitido: está deshabilitado a propósito.
- [ ] **2.2.2** `ValidateConfiguration` en verde (contrato de app settings de `scripts/config/azure-appsettings-contract.json` verificado por `scripts/testing/validate-azure-appsettings-contract.ps1`).
- [ ] **2.2.2a** Borrar los secretos heredados de IA del Key Vault de PRE: `pwsh ./scripts/configuration/remove-legacy-keyvault-secrets.ps1 -TargetEnvironment pre` (soft delete recuperable; solo después de `ValidateConfiguration` en verde, porque los app settings que los referenciaban ya no existen; AB#101450).
- [ ] **2.2.3** Anotar el ID del run y el hash desplegado en la tabla "Runs de pipeline" de `release.md`.
- [ ] **2.2.4** Antes de 2.2.1: guardar en `evidencias/` los endpoints de IA y los nombres de los app settings de `srbapppredocai` (comandos abajo); es de donde restaura el Anexo B, capas 2 y 3.

      az functionapp config appsettings list --subscription a4f6b357-8f13-4488-9ee8-b9f635426f91 --resource-group SRBRGPREDOCSAI --name srbapppredocai --query "[?ends_with(name, '__Endpoint') && name != 'GDC__Endpoint'].[name, value]" -o table > docs/releases/vX.Y.Z/evidencias/appsettings-ia-pre-antes.txt
      az functionapp config appsettings list --subscription a4f6b357-8f13-4488-9ee8-b9f635426f91 --resource-group SRBRGPREDOCSAI --name srbapppredocai --query "[].name" -o tsv > docs/releases/vX.Y.Z/evidencias/appsettings-nombres-pre-antes.txt

  Solo endpoints y nombres: el listado completo lleva cadenas de conexión y no va a
  `evidencias/`. La consulta de endpoints es la del paso 2b de `infra/ai/README.md`.

Vuelta atrás: Anexo B, capa 1.

- [ ] **2.2.5** Política de ciclo de vida de los recortes de clasificación en la cuenta de documentos de PRE (`srbstgpredocai`): `pwsh ./scripts/storage/set-lifecycle-documents-clasif.ps1 -Environment pre -WhatIf` y, revisada la salida, sin `-WhatIf`. Debe conservar las reglas existentes y añadir `documents-clasif-7d` (AB#100814). Anotar la salida en `runbook.md`.

- [ ] **2.2.6** Drenar orquestaciones en vuelo, antes de 2.2.1. **Obligatorio cuando la release cambia la secuencia de actividades del orquestador** (la de AB#100930 lo hace: una orquestación iniciada con la versión anterior y reanudada tras el despliegue rompe el replay o deserializa un resultado vacío). Parar la ingesta de PRE o esperar a que no haya carga, comprobar que no quedan instancias `Running` ni `Pending` (tabla `Instances` del task hub en el storage de la Function App o el endpoint de estado de Durable), desplegar con 2.2.1 y reanudar la ingesta. Precedente: AB#100176.

### 2.3 Configuración del release

El origen de la configuración es siempre DEV, pero el export de 1.3 no se aplica en PRE (regla
fija 4): `replicate-config-data.ps1 -Mode Apply` con `config-vX.Y.Z.sql` reescribiría por `Id`
filas que en PRE son otras (en `Tipologias` los `Id` 2224-2231 apuntan a códigos distintos en
DEV y PRE; decisión del cutover de PRE del 2026-09-23). En PRE se aplican solo los seeds propios
de la release listados en 0.5 (scripts SQL o PowerShell versionados, cada uno con su copia
`__bak`), después de comprobar por clave natural qué difiere de DEV.

- [ ] **2.3.1** Revisar `artifacts/db-config/config-vX.Y.Z.sql` (generado en 1.3): solo tablas de configuración, sin keys en claro (`grep -i 'apikey' config-vX.Y.Z.sql` debe devolver vacío). Es referencia; no se aplica.
- [ ] **2.3.2** Export de PRE antes de tocar nada y diff por clave natural frente al de DEV (comandos abajo); toda diferencia que no resuelvan los seeds de la release se explica en `runbook.md` antes de seguir.

      pwsh ./scripts/ai/export-config-release.ps1 -SourceServer srbsqlpredocai.database.windows.net -ReleaseTag vX.Y.Z-pre-antes
      python scripts/database/diff-config-exports.py artifacts/db-config/config-vX.Y.Z-pre-antes.sql artifacts/db-config/config-vX.Y.Z.sql ModeloConfigs=Key PromptTemplates=PromptKey+Version Tipologias=Codigo CatalogoTdn1=Codigo CatalogoTdn2=Codigo PluginTipologiaConfigs=TipologiaCodigo

  El diff compara cada tabla por su índice único (no por `Id`; `PromptTemplates` por la clave
  compuesta `PromptKey+Version`) e ignora `Id` y auditoría. Termina con error si una columna
  de clave no existe o se repite en un fichero; saca
  por tabla las filas solo en PRE, solo en DEV y distintas, con las columnas que cambian.

- [ ] **2.3.3** Aplicar en PRE los seeds propios de la release listados en 0.5, con token de Entra (ver "Acceso a SQL") y su copia `__bak`; nunca el export completo. Sin seeds en la release, tachar con motivo.
- [ ] **2.3.4** Export de PRE tras 2.3.3 (`-ReleaseTag vX.Y.Z-pre`) y el mismo diff de 2.3.2: solo quedan diferencias explicadas. Su `.hashes.json` va a `evidencias/`: es la referencia de la puerta 4.

      pwsh ./scripts/ai/export-config-release.ps1 -SourceServer srbsqlpredocai.database.windows.net -ReleaseTag vX.Y.Z-pre

  La idempotencia de los seeds se comprueba con este hash: relanzar un seed no lo cambia.

Fleco conocido: `CatalogoTdn1.Descripcion` difiere por CRLF entre DEV y PRE (CERA, COMU, CORR,
CUAD, NOTS). Aparece como "distinta" en el diff de 2.3.2 y 2.3.4; anotarlo mientras siga
abierto (si se normaliza, se alinea PRE a DEV). No afecta a la puerta 4, que compara PRE consigo
mismo.

Vuelta atrás: Anexo B, capa 2.

### 2.4 Artefactos de IA

Los artefactos de IA (datasets de etiquetado, analyzers de CU, clasificadores y modelos de DI)
se crean en DEV y se promocionan por saltos DEV → PRE → PRO, uno cada vez (ADR-001). En esta
fase el salto es DEV → PRE; el de PRE → PRO es el paso 4.12. La copia desde PRO fue la carga
inicial de DEV y PRE y solo se repite para recuperarla (`fromProd` en el pipeline,
`-SourceEnvironment prod -FromProd` en los scripts). La guía operativa de extremo a
extremo del despliegue de IA está en [DESPLIEGUE_IA.md](./DESPLIEGUE_IA.md); esta
sección es su encaje dentro de la release.

Solo cuando la release cambia deployments, analyzers, clasificadores o el modo de acceso a la IA.
Ejecutor: proyecto; plataforma si falta cuota para un deployment (2.4.1) o un rol sobre las
cuentas de IA.

#### Pipeline de promoción (AB#100675)

`azure-pipelines-ai-artifacts.yml` es el mecanismo de promoción, registrado en Azure DevOps
como el pipeline 832 `AI DocClassExt (AiArtifacts)` con el service connection WIF
`AI DocClassExt Promocion IA` (verificado el 2026-09-30: 15/15 roles y ensayos en seco
DEV → PRE en el run 79587 y PRE → PRO en el 79596, ambos sin 401 ni conflictos). El
procedimiento manual de más abajo queda como contingencia:
lanza los mismos scripts con la misma ruta.

Parámetros: `targetEnvironment` (destino, por defecto `dev`; el origen es el salto anterior: `pre` ← `dev`,
`prod` ← `pre`), `fromProd` (solo con destino `dev` o `pre`), `preGatesPassed` (obligatorio
para `prod`), `releaseTag` (nombre de los ficheros de config; `auto`, el valor por defecto,
= `build-<id>`), `runValidation` (por defecto sí; cuesta dinero) y `dryRun` (por defecto sí desde AB#101582: la
promoción real exige desmarcarlo; con él todos los scripts de `scripts/ai/` reciben `-DryRun` y el run solo lee: lanzar así el
primer run de cada salto). Corre entero en el pool privado `docia-mdp-private`.

Aprobaciones y Permits: los environments `pre` y `prod` de ADO tienen un check de aprobación
(checks 64 y 65, único aprobador, timeout 30 días) que afecta a **todos** los pipelines que
despliegan a esos environments, no solo a este. La primera vez que el pipeline usa un recurso
protegido (service connection, environment, pool) ADO pide un Permit que se concede en la UI;
los del salto DEV → PRE se concedieron en el run 79587 y el primer run contra `prod` pedirá
además el del SC de PRO y el del environment `prod`.

| Etapa | Qué hace | Identidad |
|---|---|---|
| Guard | Rechaza `dev` sin `fromProd`, `fromProd` con `prod` y `prod` sin `preGatesPassed` | — |
| Export | `export-config-release.ps1` contra la BD del origen (solo lectura) → artefacto `db-config`. No corre con `fromProd` | SC del origen |
| AiArtifacts | Job de despliegue sobre el environment de ADO del destino: `copy-labeling-dataset.ps1` por analyzer versionado, `apply-deployments.ps1` (también en `prod` desde el 2026-12-10, ADR-010: solo crea lo que falta), `copy-cu-analyzers.ps1` en las cuentas primaria y secundaria, `copy-di-artifacts.ps1` y `validate-analyzer.ps1` (destino frente al origen). Publica los manifiestos (`ai-artifacts-<env>-<intento>`) para versionarlos a mano en `infra/ai/` | SC `AI DocClassExt Promocion IA`; `apply-deployments.ps1` con el SC del destino |
| ConfigSeed | Export de la BD del destino y diff por clave natural frente al origen (`diff-config-exports.py`, mismas claves que 2.3.2, `ModeloConfigs` incluido también en `prod`) → artefacto `config-diff`. Con `applyMissingConfig` añade `altas-config.sql` (filas que solo existen en el origen; rechaza `ModeloConfigs` con `Endpoint` o `ApiKey` con valor) y comprueba en el destino los App Settings `AI__Resources__<alias>__Endpoint` de esas filas. No escribe. No corre con `fromProd` | SC del destino |
| ConfigApply | Solo con `applyMissingConfig` y sin `dryRun`. Etapa propia sobre el environment del destino: la aprobación llega después de publicar `config-diff`. `apply-config-altas.ps1` copia cada tabla que recibe altas en `<Tabla>__bak_configseed_build<id>`, ejecuta las altas en una transacción y un diff posterior debe salir sin altas pendientes → artefacto `config-apply-<intento>` (ADR-005) | SC del destino |

Los scripts son idempotentes y el pipeline no pasa `-Force`: sobre un entorno ya promocionado
todo sale `present` u `ok`, y un analyzer o clasificador que existe en destino con otra
definición para la ejecución con `conflict`. Criterio de aceptación de su primera ejecución:
sobre PRE, ya promocionado a mano, todo idempotente.

Con el pipeline, 2.4.1 a 2.4.4 son un run con `targetEnvironment=pre` desde el commit
candidato: anotar el ID en la tabla "Runs de pipeline" de `release.md`, llevar
`validacion-analyzers-pre.txt` (artefacto `ai-artifacts-pre-*`) y el diff de ConfigSeed a
`evidencias/` y seguir en 2.4.5. El diff de ConfigSeed no sustituye a 2.3.2: es una
comprobación más.

#### Procedimiento manual de contingencia (secuencia validada en PRE el 2026-09-23)

Solo si el pipeline 832 no está disponible. Cada script SQL crea una copia
`ModeloConfigs__bak_<yyyyMMdd_HHmmss>` antes de tocar nada. Los scripts de copia y validación
resuelven solos el origen (`-Environment pre` implica origen DEV) y aceptan `-DryRun`, que solo
lee: lanzarlo antes de cada paso.

- [ ] **2.4.1** Deployments: `pwsh ./scripts/ai/apply-deployments.ps1 -Environment pre` (crea los que faltan; los existentes que difieren se informan como `differs` y no se tocan).
- [ ] **2.4.2** Analyzers CU desde DEV (Copy API; salta los idénticos y para con `conflict` si en PRE hay otra definición). Si la release trae un analyzer o una versión de dataset nuevos, antes `pwsh ./scripts/ai/copy-labeling-dataset.ps1 -AnalyzerId <id> -Environment pre`, que la validación de 2.4.4 necesita.

      pwsh ./scripts/ai/copy-cu-analyzers.ps1 -Environment pre
      pwsh ./scripts/ai/copy-cu-analyzers.ps1 -Environment pre -Only CU_NS_1.5_0,CU_NS_1.6_0_GGAA -Target cu_secondary -SourceTarget cu_secondary

- [ ] **2.4.3** Clasificadores DI desde DEV: `pwsh ./scripts/ai/copy-di-artifacts.ps1 -Environment pre`.
- [ ] **2.4.4** Validación: `pwsh ./scripts/ai/validate-analyzer.ps1 -Environment pre` (markdown idéntico y acuerdo de campos ≥ 0,85 frente a DEV, el origen del salto). Informe en `evidencias/`.
- [ ] **2.4.5** Alias y modo de acceso, solo si cambian: `scripts/ai/set-resource-aliases.sql` y `scripts/ai/set-auth-mode-identity.sql` contra `srbsqlpredocai` con token de Entra; segunda pasada 0 filas. Después `scripts/ai/clear-model-api-keys.sql` (0 filas con key al terminar).
- [ ] **2.4.6** Reiniciar `srbapppredocai` si 2.4.5 cambió filas: `az functionapp restart -n srbapppredocai -g SRBRGPREDOCSAI`.
- [ ] **2.4.7** Purgar keys de las copias `ModeloConfigs__bak_*` creadas en 2.4.5 (mismo patrón que en DEV el 2026-09-22).
- [ ] **2.4.8** Si 2.4.5 cambió filas, repetir el export de 2.3.4 (`-ReleaseTag vX.Y.Z-pre`, sobrescribe): la referencia de la puerta 4 debe incluir el `ModeloConfigs` final.

Los parámetros exactos de cada `.ps1` están en su cabecera (`Get-Help <script> -Full`); este
runbook no los duplica.

Vuelta atrás: Anexo B, capa 3.

### 2.5 Las cuatro puertas

Las puertas 1, 2 y 4 se pasan en la misma sesión y son siempre obligatorias. La 3 es
condicional: aplica solo cuando la release toca la IA (`infra/ai/`, filas de `ModeloConfigs`,
endpoints, alias, modo de acceso, deployments, analyzers o clasificadores), cuando se despliega
con el 799 (su seed puede rellenar endpoints de PRO) o cuando cambia el consumo esperado
(modelo, prompts, páginas enviadas a DI). Si aplica, se cierra al día siguiente porque Cost
Management ingiere con un día de retraso, y la Fase 3 puede empezar con ella pendiente. Si no
aplica, se marca N/A con el motivo y se sustituye por la comprobación cruzada del mismo día:
métricas de Azure Monitor (`TotalCalls`, `ProcessedPromptTokens`, `ProcessedPages`) de los
recursos de IA de PRE y PRO en la ventana del smoke y la golden. Lo que no se explique con
tráfico propio de PRO convierte la puerta 3 en obligatoria. Motivo: las puertas 1 y 2 ya miran
los hosts en la telemetría y la 4 descarta cambios de endpoints; la factura solo añade una
fuente independiente cuando la release puede mover el consumo de IA (decisión del 2026-10-15,
release v1.1.0). Evidencias en `docs/releases/vX.Y.Z/evidencias/`
(texto corto, sin secretos).

| Puerta | Comando | PASS |
|---|---|---|
| 1 Smoke E2E | `pwsh ./tests/e2e-postdeploy/run-e2e-postdeploy.ps1 -Environment pre -Profile smoke` | 6/6 PASS y, en App Insights de PRE en la ventana del smoke, cero dependencias a hosts de IA de PRO y cero 401/403 (KQL "hosts de IA" del Anexo D) |
| 2 Golden | Repo DocumentIA.Batch: `dotnet run --project src/DocumentIA.Batch.Evaluation -c Debug -- run --set golden --env PRE --parallel 2 --label vX.Y.Z-pre --corpus-root <corpus> --config <eval-config-pre.json>` y `-- compare --a eval/runs/<linea-base-DEV> --b eval/runs/<run-PRE>` | p ≥ 0,05 en TDN1 y TDN2 frente a la línea base de DEV con el mismo modelo. Si la release cambia el modelo, regenerar la línea base en DEV antes |
| 3 Coste (condicional, ver arriba) | Cost Management por grupo de recursos (SRBRGPREDOCSAI y SRBRGDOCSAIPROD) con agrupación ResourceId + Meter para el día del smoke y la golden; para PRO hace falta la elevación PIM activa: sin ella la Query API devuelve 401 `RBACAccessDenied` también con `az rest` (2026-12-03), y con PIM `az rest` pasa donde `curl` con token de az CLI devuelve 401. Métricas de Azure Monitor de los recursos de IA como confirmación el mismo día (`TotalCalls` no admite la dimensión `ModelDeploymentName`; pedirla solo para `ProcessedPromptTokens` y `GeneratedTokens`) | Meters de IA (`gpt … Tokens`, `S0 Pre-built Pages`) facturados en SRBRGPREDOCSAI; PRO sin rampa de tokens ni páginas atribuible a la release |
| 4 Deriva | Export de PRE al terminar las puertas 1 y 2 (`pwsh ./scripts/ai/export-config-release.ps1 -SourceServer srbsqlpredocai.database.windows.net -ReleaseTag vX.Y.Z-pre-puerta4`, solo lectura) frente al `config-vX.Y.Z-pre.hashes.json` de 2.3.4 o 2.4.8. Compara PRE consigo mismo, no con DEV | Hash idéntico en ModeloConfigs, PromptTemplates, Tipologias, CatalogoTdn1 y CatalogoTdn2 (sin deriva desde la referencia). Toda diferencia se explica por escrito en `runbook.md` o se corrige antes de la Fase 3 |

Detalle de la puerta 2: `<eval-config-pre.json>` es una copia local, fuera de git, de
`DocumentIA.Batch:src/DocumentIA.Batch.Evaluation/config.sample.json` (otro repositorio) con un entorno
`PRE` (`BackendUrl` `https://srbapppredocai.azurewebsites.net`, `FunctionKey` de
`tests/e2e-postdeploy/config/environments.json`) y `SelectedEnvironment=PRE`; lleva la function
key, así que no se versiona ni va a `evidencias/`. `dotnet run` compila antes de ejecutar.
Anotar en `release.md` el commit del repo DocumentIA.Batch usado.

- [ ] **2.5.1** Puerta 1 (smoke) pasada; resumen del run y salida de la KQL en `evidencias/`.
- [ ] **2.5.2** Puerta 2 (golden) pasada; `compare.md` en `evidencias/`.
- [ ] **2.5.3** Puerta 4 (deriva) pasada; los dos `.hashes.json` (referencia de 2.3.4 o 2.4.8 y el de la puerta) en `evidencias/`.
- [ ] **2.5.4** Puerta 3 (coste): si aplica, pasada al día siguiente con el cuadre en `evidencias/`; si no, N/A con motivo y las métricas de Azure Monitor del mismo día en `evidencias/`.

Verificación: 2.1 a 2.4 marcados o tachados con motivo, y las cuatro puertas en la tabla de
aprobación de `release.md` (la 3 puede quedar pendiente hasta el día siguiente o figurar como N/A con motivo).
Vuelta atrás: si una puerta falla, se corrige en `develop`, se vuelve a 0.1 con un commit nuevo,
se lleva `release/vX.Y.Z` a ese commit y se repite la Fase 2 entera. No se parchea PRE a mano.

## Fase 3 — Aprobación

Objetivo: dejar constancia escrita de que la release puede ir a PRO. Ejecutor: proyecto.

Prerrequisitos: puertas 1, 2 y 4 en PASS (la 3 puede estar pendiente al empezar, no al firmar; si es N/A, con su motivo escrito).

- [ ] **3.1** Smoke pre-release PRO: ejecutar el Test Plan 100069 (casos SMK-1 a SMK-8) contra PRE con el commit candidato y registrar el ID del run de Test Plans y el resultado en `release.md`. El MCP de Azure DevOps no expone Test Plans; usar la REST API (skill `azure-devops-testplans`).
- [ ] **3.2** Revisión del diff de 0.4 por quien aprueba: cada `AB#` listado está en Azure DevOps en To Validate o superior si es PBI o Bug, y en Done si es Task.
- [ ] **3.3** Puerta 3 (coste) cerrada o N/A con motivo (2.5.4).
- [ ] **3.4** "Go" escrito en el bloque de aprobación de `release.md`: fecha, nombre y las cuatro puertas con fecha de PASS (o N/A con motivo en la 3).

Nota: el 2026-09-24 los environments `pre` y `prod` no tenían approval check (verificado con
`GET _apis/pipelines/checks/configurations`); el 2026-09-30 se crearon los checks 64 (`pre`) y 65
(`prod`) al registrar el pipeline 832 (ver 2.4) y afectan a todos los pipelines que despliegan en
esos environments. Comprobado el 2026-11-23: ambos checks siguen activos, con aprobación predeploy del propietario del proyecto. El check se aprueba después del "go" de 3.4, no antes.

Verificación: el bloque de aprobación de `release.md` tiene el run del Test Plan 100069, las
cuatro puertas con fecha de PASS (la 3 puede ser N/A con motivo) y el "go" con fecha y nombre.
Vuelta atrás: sin "go" no hay Fase 4. La release vuelve a 0.1.

## Fase 4 — PRO

Objetivo: desplegar en PRO lo mismo que se validó en PRE, en el mismo orden. Ejecutor: proyecto;
plataforma solo si hay cuota, roles o red.

Con la pipeline Release (842) la Fase 4 son los pasos 2.0.1 a 2.0.10 con `targetEnvironment=prod`
y rama `master`. Siguen aplicando, porque la pipeline no los hace: 4.1 (copia completa de la BD,
antes de lanzar), 4.8 (backfills) y 4.9 (observación de una hora). El resto de pasos 4.x describe
el camino manual de respaldo.

Prerrequisitos: "go" de 3.4. Ventana acordada con negocio si la release lleva migraciones que
bloquean tablas grandes.

Desde el cutover de la v1.0.0 (AB#100321) `ModeloConfigs` de PRO resuelve sus recursos por
`ResourceAlias` e identidad: entra en el diff por clave natural de 4.3 y de ConfigSeed (ADR-005).
La comparación de deriva de 4.7 lo sigue dejando fuera. El `.sql` de un export de PRO puede llevar keys
en claro en `ModeloConfigs` (no verificado): no sale de `artifacts/db-config/` (gitignored) y a
`evidencias/` solo va el `.hashes.json`.

- [ ] **4.1** Copia de seguridad: `az sql db copy --name DocumentIA --dest-name DocumentIA-prerel-<yyyyMMdd> --server srbsqlprodocai --resource-group SRBRGDOCSAIPROD` y verificación contra el origen con `query-sql.ps1`: número de filas de `Documentos` y `DocumentoEjecuciones` y última fila de `__EFMigrationsHistory` iguales en las dos BD. Anotar en `runbook.md`.
- [ ] **4.2** Pipeline 807 Migrations-BD con `targetEnvironment=prod` desde el commit candidato. Comprobar en el log del stage Apply que `Pendientes: N` lista las migraciones de 0.5 y que cierra con `Migrations aplicadas y verificadas correctamente`.
- [ ] **4.3** Configuración en PRO, igual que 2.3.2 a 2.3.4: export previo y diff por clave natural, seeds propios de la release con su copia `__bak` (nunca `config-vX.Y.Z.sql`) y export de referencia `vX.Y.Z-pro` (comandos abajo). Las filas que solo faltan en PRO pueden ir en su lugar por las altas del pipeline 832 (`applyMissingConfig`, en 4.12); el export de referencia se repite entonces después de 4.12.

      pwsh ./scripts/ai/export-config-release.ps1 -SourceServer srbsqlprodocai.database.windows.net -ReleaseTag vX.Y.Z-pro-antes
      python scripts/database/diff-config-exports.py artifacts/db-config/config-vX.Y.Z-pro-antes.sql artifacts/db-config/config-vX.Y.Z.sql ModeloConfigs=Key PromptTemplates=PromptKey+Version Tipologias=Codigo CatalogoTdn1=Codigo CatalogoTdn2=Codigo PluginTipologiaConfigs=TipologiaCodigo
      # seeds de la release listados en 0.5, con token de Entra
      pwsh ./scripts/ai/export-config-release.ps1 -SourceServer srbsqlprodocai.database.windows.net -ReleaseTag vX.Y.Z-pro

- [ ] **4.4** Pipeline 799 con `targetEnvironment=prod` desde el commit candidato; `ValidateConfiguration` en verde. Anotar ID del run. Pipelines por componente solo en el caso que admite el Anexo A.
- [ ] **4.4a** Borrar los secretos heredados de IA del Key Vault de PRO: `pwsh ./scripts/configuration/remove-legacy-keyvault-secrets.ps1 -TargetEnvironment prod` (soft delete recuperable; solo después de `ValidateConfiguration` en verde, porque los app settings que los referenciaban ya no existen; AB#101450).
- [ ] **4.5** Reiniciar `srbappprodocai` solo si la release cambió alias o app settings de IA: `az functionapp restart -n srbappprodocai -g SRBRGDOCSAIPROD`.
- [ ] **4.6** Smoke en PRO: `pwsh ./tests/e2e-postdeploy/run-e2e-postdeploy.ps1 -Environment pro -Profile smoke` → 6/6.
- [ ] **4.7** Deriva en PRO: export tras 4.6 (`-ReleaseTag vX.Y.Z-pro-despues`) frente al `config-vX.Y.Z-pro.hashes.json` de 4.3; hash idéntico salvo `ModeloConfigs`, que queda fuera. Toda diferencia se anota en `runbook.md` como cambio en caliente a retroportar a DEV.

      pwsh ./scripts/ai/export-config-release.ps1 -SourceServer srbsqlprodocai.database.windows.net -ReleaseTag vX.Y.Z-pro-despues

- [ ] **4.8** Backfills reanudables, solo si la release los trae y solo después de 4.6 (ejemplos: `scripts/database/backfill-costes-estimados.ps1`, `scripts/database/backfill-markdown-cobertura.ps1`). Excepción: `scripts/database/backfill-clave-intencion.ps1` (AB#100930) no espera a 4.6; se lanza en el **mismo run de Migrations-BD** de 4.2 activando el parámetro `backfillClaveIntencion` (defecto `false`). Tras aplicar las migraciones, el pipeline ejecuta en el pool privado `-SelfTest`, `-WhatIf` y el backfill real por lotes, y aborta en el primer paso que falle; el primer run por entorno es el pesado (en DEV: 10.159 filas, ~40 s por lote de 2.000). Es idempotente (solo toca filas con `ClaveIntencion` NULL) y reanudable: si hay que relanzarlo a mano, `-DesdeId` con el último lote. Así el histórico llega con clave antes de que 4.4 despliegue el código que la usa; la derivación al vuelo queda solo como red de seguridad. Requiere que las columnas ya existan (4.10 antes de 4.2).
- [ ] **4.9** Observación de una hora con las KQL del Anexo D: sin subida de fallos ni de `CU.CircuitOpen`.
- [ ] **4.10** Scripts SQL de la release fuera de EF listados en 0.5 (los de 2.1.3), aplicados en PRO con token de Entra; siempre antes de 4.4 (esquema antes que código) y antes de 4.2 si sustituyen a una migración EF. Anotar la duración por lote.
- [ ] **4.11** Antes de 4.4: guardar en `evidencias/` los endpoints de IA y los nombres de los app settings de `srbappprodocai`, como en 2.2.4 (comandos abajo).

      az functionapp config appsettings list --subscription 647c7246-54bc-4d31-b909-431cacf03272 --resource-group SRBRGDOCSAIPROD --name srbappprodocai --query "[?ends_with(name, '__Endpoint') && name != 'GDC__Endpoint'].[name, value]" -o table > docs/releases/vX.Y.Z/evidencias/appsettings-ia-pro-antes.txt
      az functionapp config appsettings list --subscription 647c7246-54bc-4d31-b909-431cacf03272 --resource-group SRBRGDOCSAIPROD --name srbappprodocai --query "[].name" -o tsv > docs/releases/vX.Y.Z/evidencias/appsettings-nombres-pro-antes.txt

- [ ] **4.12** Artefactos de IA en PRO, solo si la release cambia analyzers, clasificadores o datasets (los de 2.4.2 y 2.4.3). Después de 4.3 y antes de 4.4, en el mismo orden que en PRE. Pipeline `azure-pipelines-ai-artifacts.yml` con `targetEnvironment=prod` y `preGatesPassed=true` desde el commit candidato (salto PRE → PRO). Anotar el ID del run y llevar a `evidencias/` la validación frente a PRE y el diff de ConfigSeed.

  Requisitos, cumplidos desde el 2026-09-30: el service connection `AI DocClassExt Promocion IA`
  con sus 15 roles y el approval check del environment `prod` (check 65, ADR-001). El primer
  run contra `prod` pedirá además en la UI los Permits del SC de PRO y del environment `prod`
  (ver 2.4). Sin pipeline no hay promoción a PRO: no se lanzan los scripts de copia contra PRO
  a mano; si el pipeline no está disponible, la release no lleva cambios de IA a PRO y se
  anota en `runbook.md`.

  En `prod` el pipeline no toca los deployments (`apply-deployments.ps1` queda fuera; PRO no
  cambia de recursos). `ModeloConfigs` entra en el diff de ConfigSeed y, con `applyMissingConfig`,
  en las altas por clave natural (ADR-005).
  No sobrescribe un artefacto existente con otra definición: una versión nueva lleva
  identificador nuevo, así que la vuelta atrás es por datos (la fila de `ModeloConfigs` o la
  tipología vuelven al identificador anterior con su copia `__bak`) y el artefacto nuevo se
  queda en PRO sin uso.

- [ ] **4.13** Política de ciclo de vida de los recortes de clasificación en la cuenta que usa la aplicación en PRO (`srbstgproapppdocai`, no `srbstgprodocai`; AB#101780): `pwsh ./scripts/storage/set-lifecycle-documents-clasif.ps1 -Environment pro -WhatIf` y, revisada la salida, sin `-WhatIf`; antes de 4.4. Debe conservar las reglas existentes y añadir `documents-clasif-7d` (AB#100814). Anotar la salida en `runbook.md`.
- [ ] **4.14** Tras 4.4, comprobar en `srbappprodocai` que `DOTNET_GCHeapHardLimitPercent` vale `28` (lo fijan los pipelines 802 y 799; AB#100814, AB#100983) y observar Private Bytes de host y worker en la hora de 4.9: ninguno debe superar ~1,4 GiB.

- [ ] **4.15** Drenar orquestaciones en vuelo, antes de 4.4. **Obligatorio cuando la release cambia la secuencia de actividades del orquestador** (la de AB#100930 lo hace). Parar la ingesta de PRO (o elegir un momento sin carga), comprobar que no quedan instancias `Running` ni `Pending` en el task hub (tabla `Instances` del storage de la Function App o el endpoint de estado de Durable), desplegar con 4.4 y reanudar la ingesta. Anotar en `runbook.md` la hora de parada, la comprobación y la reanudación. Precedente: AB#100176.

Verificación: 4.6 en 6/6, 4.7 sin diferencias no explicadas, 4.9 sin anomalías.
Vuelta atrás: Anexo B, en orden de capas.

## Fase 5 — Cierre y registro

Objetivo: dejar la release trazable. Ejecutor: proyecto.

Prerrequisitos: verificación de la Fase 4 cumplida (4.6 en 6/6, 4.7 sin diferencias no
explicadas, 4.9 sin anomalías) y sin vuelta atrás en curso.

- [ ] **5.1** Tag anotado sobre el commit desplegado: `git tag -a vX.Y.Z <commit> -m "Release vX.Y.Z a PRO el <fecha>"` y `git push origin vX.Y.Z`.
- [ ] **5.2** `release.md` completo: validación (build, tests), diff, aprobación, runs de pipeline. `runbook.md` con todas las casillas marcadas con fecha y resultado, y las no aplicables tachadas con motivo.
- [ ] **5.3** Sincronizar `master` con un merge `--no-ff` del commit desplegado (no hay fast-forward: `master` lleva sus propios merges), confirmado antes con el responsable del repo, y `git push origin master`.

      git checkout master && git pull --ff-only origin master
      git merge --no-ff <commit> -m "merge(release): sincronizacion con develop tras despliegue a PRO (<fecha>)"
      git push origin master

- [ ] **5.4** Work items de la release a Done en Azure DevOps con un comentario que enlaza `docs/releases/vX.Y.Z/release.md`.
- [ ] **5.5** Fila nueva en la tabla de `docs/releases/README.md`.
- [ ] **5.6** Limpiezas diferidas, con fecha prevista escrita en `runbook.md`: borrar `DocumentIA-prerel-<fecha>` tras el periodo de validación (7 días salvo indicación), solo si se hizo (camino manual, 4.1). Las tablas de respaldo (`<Tabla>__rel_<build>`, `<Tabla>__bak_configseed_build<id>` y `<Tabla>__bak_<fecha>`) no se borran a mano: las borra la stage `Fin` de la siguiente release en verde del entorno cuando tienen más de 7 días (AB#101781) y quedan listadas en `respaldos-borrados.json` del artefacto `release-<env>-<build>`. Un fallo de ese borrado no aparece en `resumen.md`: se ve como aviso en el run y en ese JSON. Las copias con otro sufijo (por ejemplo `__bak_configseed_manual`) no encajan en esos patrones y siguen borrándose a mano. Para adelantar el borrado, `scripts/release/Remove-ReleaseRespaldosAntiguos.ps1`, primero con `-Simular`.
- [ ] **5.7** Commit de `docs/releases/vX.Y.Z/` en `develop`: `docs(release): registro de la release vX.Y.Z (AB#<PBI principal>)`.

Verificación: `git tag -l vX.Y.Z` devuelve el tag; `git merge-base --is-ancestor <commit> origin/master`
termina con código 0.
Vuelta atrás: un tag mal puesto que aún no se ha subido se borra con `git tag -d vX.Y.Z` y se
repite 5.1; si ya está en `origin`, no se mueve ni se borra sin confirmación explícita del
responsable del repo. Un merge erróneo en `master` no se deshace con reset ni push forzado sin
esa misma confirmación. Work items, `release.md` y la fila del README se corrigen editándolos.

## Anexo A — Catálogo de pipelines

Todos con `trigger: none` y `pr: none`: se lanzan a mano desde Azure DevOps ("Run pipeline")
eligiendo rama `develop` y el parámetro `targetEnvironment` (la 842 en pre, sobre `release/vX.Y.Z`). Pools: `windows-latest` en todos salvo
`docia-mdp-private`, que usa el pipeline 832 entero y el stage Apply de 807. Los pipelines por
componente (800, 801, 802) sirven para redespliegues incrementales y asumen un entorno ya inicializado con 803 o
con un run previo de 799. Fuente única de los endpoints de IA por entorno:
`infra/ai/pipeline-variables.yml`, consumido por 799 y 802.

En PRE y PRO el pipeline por defecto es 799. Los pipelines por componente se admiten solo cuando
la release no toca los demás componentes ni la configuración de bootstrap (803); se anota en
`runbook.md` cuáles se usaron. Precedente: el 20/09 se desplegó PRO con 802 y 800 en paralelo.

| ID ADO | Nombre en ADO | Fichero | Parámetros | Stages | Scripts que invoca |
|---|---|---|---|---|---|
| 799 | AI DocClassExt | `azure-pipelines.yml` | `targetEnvironment` (dev/pre/prod, default dev desde AB#101582) | Build → RunMigrations (deshabilitado, `condition: false`) → DeployFunctions (jobs Functions y Admin) → DeployAssetResolver → ValidateConfiguration | `scripts/configuration/ensure-app-settings.ps1`, `scripts/configuration/assign-keyvault-rbac.ps1`, `scripts/configuration/verify-keyvault-rbac.ps1`, `scripts/testing/validate-azure-appsettings-contract.ps1` |
| 802 | AI DocClassExt (Functions) | `azure-pipelines-functions.yml` | `targetEnvironment` (default dev) | Build → Deploy (`zipDeploy`, igual que el 799 desde AB#101582: con run-from-package dejaba congelado el `wwwroot` y el siguiente 799 arrancaba sobre el código antiguo) | `ensure-app-settings.ps1` |
| 800 | AI DocClassExt (Admin) | `azure-pipelines-admin.yml` | `targetEnvironment` (default dev) | BuildAdmin → DeployAdmin (zipDeploy, RBAC KV, settings, "Ensure Functions environment name", contrato) | `ensure-app-settings.ps1`, `remove-legacy-app-settings.ps1`, `validate-azure-appsettings-contract.ps1` |
| 801 | AI DocClassExt (AssetResolver) | `azure-pipelines-assetresolver.yml` | `targetEnvironment` (default dev) | Build → Deploy | ninguno |
| 803 | AI DocClassExt azure-pipelines-bootstrap. | `azure-pipelines-bootstrap.yml` | `targetEnvironment` (default dev) | Bootstrap | `check-azure-permissions.ps1`, `set-keyvault-secrets.ps1`, `verify-prod-prereqs.ps1`, `set-functionapp-keyvault-references.ps1`, `ensure-app-settings.ps1`, `validate-azure-appsettings-contract.ps1`. No borra los app settings heredados (AB#101450): un re-bootstrap de un entorno sin limpiar fallará en el contrato (`forbiddenSettings`) hasta pasar el 799 o el 802 |
| 807 | Migrations-BD | `azure-pipelines-migrations.yml` | `targetEnvironment` (default dev), `addTransientFirewallRule` (bool, default false), `backfillClaveIntencion` (bool, default false; AB#100930, ver 4.8) | Generate (agente hosted, `dotnet ef migrations script --idempotent`) → Apply (pool `docia-mdp-private`) | `scripts/deployment/apply-migrations.ps1`, `scripts/database/backfill-clave-intencion.ps1` |
| 842 | Release | `azure-pipelines-release.yml` | `targetEnvironment` (dev/pre/prod, default dev; pre exige `release/<versión>` y prod `master`), `simularFalloEn` (solo dev) | Guard → Build y Aprobacion (3 `ManualValidation`) → Ejecutar (`ManualValidation` de Techedge en la ventana; en `dev` las cuatro validaciones se piden al responsable del producto) → Foto → Migraciones → IA → Codigo → Configuracion → Altas (pre y prod) → Verificacion → Fin; FotoFallida y VueltaAtras si falla | `scripts/release/*.ps1` y los step templates de 799, 807 y 832 (ver 2.0) |
| 828 | AI DocClassExt (828) | no identificado en el repo | — | — | definición sin fichero identificado; comprobar en ADO antes de usarla |
| 832 | AI DocClassExt (AiArtifacts) | `azure-pipelines-ai-artifacts.yml` | `targetEnvironment` (dev/pre/prod, default dev desde AB#101582), `fromProd`, `preGatesPassed`, `releaseTag` (default `auto` = `build-<id>`), `runValidation`, `dryRun` (default `true` desde AB#101582) | Guard → Export (origen del salto; no con `fromProd`) → AiArtifacts (pool `docia-mdp-private`, environment del destino) → ConfigSeed (solo diff; no con `fromProd`). Ver 2.4 | `scripts/ai/export-config-release.ps1`, `copy-labeling-dataset.ps1`, `apply-deployments.ps1` (también en `prod` desde el 2026-12-10, ADR-010: solo crea lo que falta), `copy-cu-analyzers.ps1`, `copy-di-artifacts.ps1`, `validate-analyzer.ps1`, `scripts/database/diff-config-exports.py` |

Desde el 2026-11-26 (AB#101570) los pipelines 799, 807 y 832 componen los step templates de `pipelines/templates/` (ver [pipelines/README.md](../../pipelines/README.md)) sin cambio de parámetros, stages ni artefactos. El 799 toma sus variables por entorno de `pipelines/templates/variables/entorno.yml` y añade dos (`SQL_SERVER_NAME` y `TASKHUB_STORAGE_ACCOUNT`) que ningún paso del 799 consume todavía.

## Anexo B — Vuelta atrás por capas

De menos a más invasiva. Se retrocede solo la capa que falló; nunca se empieza por la BD.

1. **Código.** En Azure DevOps, abrir el último run correcto del pipeline 799 en `prod` y usar
   "Rerun" → "Rerun from stage" → `DeployFunctions`. Después `ValidateConfiguration` y smoke
   (4.6). No existen deployment slots en ningún recurso: no hay swap.
2. **Configuración.** BD: restaurar `ConfiguracionJson` desde la copia `ModeloConfigs__bak_<fecha>`
   que creó el script SQL (una `UPDATE ... FROM ModeloConfigs m JOIN ModeloConfigs__bak_<fecha> b ON b.Id = m.Id`
   sobre la columna cambiada, dentro del mismo entorno) y los seeds de otras tablas desde su
   propia copia `__bak`. App settings: relanzar 799 no restaura nada, porque
   `ensure-app-settings.ps1` no sobrescribe claves existentes. Las claves cuyo valor cambió se
   devuelven a mano con `az functionapp config appsettings set --subscription <id> --resource-group <rg> --name <app> --settings "CLAVE=VALOR"`
   con los valores guardados en 2.2.4 (PRE) o 4.11 (PRO), y se cotejan con la consulta de
   verificación del paso 2b de `infra/ai/README.md`. Reiniciar la Function App.
3. **Alias de IA.** Mientras el acceso compartido a los recursos de PRO siga abierto, secuencia
   inversa del cutover de PRE del 2026-09-23: devolver el bloque del entorno en
   `infra/ai/pipeline-variables.yml` a los hosts de PRO (un redespliegue con 799 no cambia las
   claves que ya existen); forzar con `az functionapp config appsettings set` las
   `AI__Resources__*__Endpoint` del paso 2b (los cuatro endpoints directos ya no existen desde AB#101450)
   a los valores guardados en 2.2.4 o 4.11; restaurar `ConfiguracionJson` desde la copia `__bak`
   anterior a `set-resource-aliases.sql`; los cuatro secretos `*--ApiKey` de IA ya no se usan
   (AB#101450), así que no hay que restaurarlos; reiniciar la Function App,
   comprobar con la consulta del paso 2b que las cuatro claves llevan los hosts esperados y
   repetir el smoke. Si se redespliega el 799 desde un tag anterior a AB#101450,
   `ensure-app-settings.ps1` recrea los 27 settings heredados con referencias a secretos en soft delete
   (sin efecto en runtime; errores de resolución de referencia en el portal); el siguiente despliegue
   normal los vuelve a borrar.
4. **Esquema.** Solo si una migración corrompió datos. Restaurar la copia `DocumentIA-prerel-<fecha>`
   con un nombre nuevo (`az sql db copy`), parar la Function App, renombrar la BD actual a
   `DocumentIA-failed-<fecha>` y la copia a `DocumentIA`, desplegar el commit anterior (capa 1) y
   arrancar. Las ejecuciones entre la copia y el fallo se pierden: anotarlas en `runbook.md`.

## Anexo C — Secretos y app settings

- Los secretos viven en el Key Vault del entorno (nombres con `--` como separador). Los carga
  el pipeline 803 desde el variable group `docia-bootstrap-<env>-secrets` (variables
  `DOCIA_SECRET_*`) con `scripts/configuration/set-keyvault-secrets.ps1`; las referencias
  `@Microsoft.KeyVault(...)` las fija `scripts/configuration/set-functionapp-keyvault-references.ps1`.
- Los app settings los aplica `scripts/configuration/ensure-app-settings.ps1`: crea las claves
  que faltan y nunca sobrescribe las existentes (`[SKIP] <clave> ya existe`), sin opción para
  hacerlo. Los verifica `scripts/testing/validate-azure-appsettings-contract.ps1` contra
  `scripts/config/azure-appsettings-contract.json`. Cambiar el valor de una clave que ya existe
  (por ejemplo las `AI__Resources__*__Endpoint`, paso 2b de `infra/ai/README.md`) exige
  `az functionapp config appsettings set`, con la captura previa de 2.2.4 o 4.11, la consulta de
  verificación de ese paso y nota en `runbook.md`.
- Settings heredados sin efecto (AB#101450): `remove-legacy-app-settings.ps1` los borra en cada despliegue del 799 y del 802; el contrato los lista en `forbiddenSettings`; sus secretos se borran con `remove-legacy-keyvault-secrets.ps1` tras el despliegue. Las variables `DOCIA_SECRET_*_APIKEY` de IA (las cuatro de extracción y clasificación) de los grupos `docia-bootstrap-<env>-secrets` quedan huérfanas, porque el 803 ya no las publica; se vaciarán con sí explícito (pendiente).
- El RBAC de Key Vault no lo gestiona el pipeline (`manageKeyVaultRbac=false`): se asigna una
  vez con `scripts/configuration/assign-keyvault-rbac.ps1` y se comprueba con
  `verify-keyvault-rbac.ps1`. Detalle en `docs/08_CHECKLISTS_DESPLIEGUE.md`, bloque 3.
- `ENVIRONMENT_NAME` lo fijan 799 y 800; el Admin depende de que la Function App lo tenga (paso
  "Ensure Functions environment name" de 800).
- `GDC__Endpoint` es un app setting no secreto y distinto por entorno; 799 lo fija desde la
  variable de pipeline `GDC_ENDPOINT` (`azure-pipelines.yml`). En el Key Vault de PRO existe un
  secreto huérfano `GDC--Endpoint` que tiene precedencia sobre el app setting. Comprobado el
  2026-11-25: el secreto sigue en `srbkvprodocai` con la URL de PRO (`srbwidp05`, actualizado el
  2026-05-04) y la lectura ARM del 2026-11-23 mostró el app setting con la URL de DEV, así que hoy
  el secreto es lo que hace que PRO apunte bien. Decisión AB#101451: no tocarlo hasta releer el app
  setting con PIM; tras el siguiente despliegue a PRO, verificar que `GDC__Endpoint` vale
  `https://srbwidp05.sareb.srb:8090/sintws/IDocService` y entonces borrar el secreto (soft delete
  recuperable) con sí explícito. Aviso también en
  `docs/especificaciones/ESPECIFICACION_CAPA_SERVICIO_GDC_SINTWS.md`.
- Rotación de un secreto: nuevo valor en el Key Vault y reinicio de la Function App. La Function
  App carga el Key Vault al arrancar (`AddAzureKeyVault` sin `ReloadInterval` en
  `src/backend/DocumentIA.Functions/Program.cs`), así que sin reinicio sigue con el valor
  anterior. La rotación de la contraseña del usuario SQL de aplicación (`docaisql`) está
  pendiente desde la release del 20/09 y no está versionada a fecha 2026-09-24.

## Anexo D — Observabilidad durante el despliegue

App Insights del entorno (PRE `srbappipredocai`; PRO `srbappiprodocai`, según `docs/infraestructura/INFRAESTRUCTURA_REAL_DESPLEGADA.md`).
Los eventos de dominio se emiten con `TrackEvent` y están en `customEvents`, no en `customMetrics`.

Hosts de IA usados en una ventana (puerta 1; en PRE no debe aparecer ningún host de PRO).
Sustituir `<inicio>` y `<fin>` por la ventana del smoke en UTC (formato `2026-09-23T07:56:30Z`):

```kusto
dependencies
| where timestamp between (datetime(<inicio>) .. datetime(<fin>))
| where type == "Http"
| extend host = tostring(parse_url(data).Host)
| where host has_any ("openai.azure.com", "services.ai.azure.com", "cognitiveservices.azure.com")
| summarize llamadas = count(), no_ok = countif(resultCode !in ("200", "201", "202")) by host, resultCode
| order by host asc
```

Variante por `target` (verificada en PRE el 2026-10-15): en el App Insights de PRE el campo `data`
de las dependencias HTTP llega vacío y la consulta anterior no devuelve filas. El host se lee
entonces de `target`, que sí viene relleno. Es la lectura que se usa para las puertas 1 y 2 cuando
la consulta por `parse_url(data)` no devuelve nada; el criterio es el mismo (cero hosts de PRO,
cero 401/403):

```kusto
dependencies
| where timestamp between (datetime(<inicio>) .. datetime(<fin>))
| where target has_any ("openai.azure.com", "services.ai.azure.com", "cognitiveservices.azure.com")
| summarize llamadas = count(), no_ok = countif(resultCode !in ("200", "201", "202")) by target, resultCode
| order by target asc
```

Hosts de PRO en la ventana (debe devolver n=0):

```kusto
union dependencies, traces
| where timestamp between (datetime(<inicio>) .. datetime(<fin>))
| where target has "prodocai" or target has "upe48" or name has "prodocai" or message has "prodocai"
| summarize n = count()
```

Estado del circuito de Content Understanding y failovers:

```kusto
customEvents
| where timestamp > ago(1h)
| where name in ("CU.CircuitOpen", "CU.CircuitClosed", "CU.CircuitFailover", "CU.CircuitRejected", "CU.RetryFailover", "CU.TransientError", "CU.HardTimeout")
| summarize count() by name, bin(timestamp, 5m)
| order by timestamp desc
```

Documentos procesados:

```kusto
customEvents
| where timestamp > ago(1h) and name == "DocumentProcessed"
| summarize documentos = count() by bin(timestamp, 15m)
```

Tasa de fallo de las funciones HTTP:

```kusto
requests
| where timestamp > ago(1h)
| summarize total = count(), fallos = countif(success == false) by name
| extend tasa_fallo = round(100.0 * fallos / total, 2)
| order by tasa_fallo desc
```

Cuándo mirar: durante 4.4 (errores de arranque), tras 4.6 (hosts y circuito) y en 4.9 (una hora).
