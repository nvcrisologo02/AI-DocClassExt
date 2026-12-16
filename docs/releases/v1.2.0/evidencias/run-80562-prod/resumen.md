# Resumen del run de la release

- Entorno: prod
- Version: v1.2.0
- Commit: eb9c65577f888c0d4a46f11854cd718326af8aec
- Build: 80562
- Resultado: Verde
- Hora UTC: 2026-12-16 21:03:53

## Stages

| Stage | Resultado |
|---|---|
| Guard | Succeeded |
| Build | Succeeded |
| Aprobacion | Succeeded |
| Ejecutar | Succeeded |
| Foto | Succeeded |
| FotoCodigo | Succeeded |
| Migraciones | Succeeded |
| IA | Succeeded |
| Codigo | Succeeded |
| Configuracion | Succeeded |
| Configuracion: Reinicio | Succeeded |
| Verificacion | Succeeded |
| Verificacion: Smoke | Succeeded |
| Altas | Succeeded |
| Altas: Reinicio | Succeeded |

## Copias de BD

| Tabla | Copia | Filas |
|---|---|---|
| CatalogoTdn1 | CatalogoTdn1__rel_80562 | 60 |
| CatalogoTdn2 | CatalogoTdn2__rel_80562 | 1188 |
| Tipologias | Tipologias__rel_80562 | 239 |
| ModeloConfigs | ModeloConfigs__rel_80562 | 29 |
| PromptTemplates | PromptTemplates__rel_80562 | 8 |

## Restauracion de BD

sin datos (no hubo restauracion de BD)

## App settings

Foto previa de 7 settings (5 con valor a reponer, 2 ausentes antes, que la vuelta atras borraria). Los valores no se publican.
Nombres: AI__Resources__cu_primary__Endpoint, AI__Resources__cu_secondary__Endpoint, AI__Resources__di__Endpoint, AI__Resources__openai_primary__Endpoint, AzureWebJobs.IngestDocument.Disabled, GDC__BypassSslValidation, PromptDefaults__ModelKey

## Codigo

| App | Zip | Bytes | SHA256 |
|---|---|---|---|
| srbappprodocai | functions.zip | 25163868 | 6bb688b57355cabe1523bd2617baa7be24a4faed262b848f72fed71988a1a459 |
| srbwebadminprodocai | admin.zip | 12722034 | 01afb9abc6722690fdf0724a6c29732fdbfbad7de796b3bee05621f100554615 |
| srbwebpluginassetresolver | assetresolver.zip | 8982929 | 8f511173d67122d2f2d8277f9627a067031188539bf146b4fac36ef2d2b3f37b |

Codigo no tocado: solo se guardo la foto.

## Pasos del manifiesto

| Paso | Hash | Resultado |
|---|---|---|
| scripts/migrations/gpt56-luna/aplicar-luna.ps1 | f0e1bdb9b815d3b889a774c1477bdc2862499d8a1e36f2471cdae605c5b5d66d | Aplicado |
| scripts/storage/copy-embeddings-artifacts.ps1 | 5d5f33604f353e2b7f803216921a7bc2962c4714d9b30fa635c9feb9d762b148 | Aplicado |
| scripts/migrations/clasificador-embeddings/07-modeloconfig-embeddings-modo-version.sql | 9d89628eb67d50461785d0be3f36320eaee7c276aa2fb881039960f0ddc9eb6c | Aplicado |

## Altas de configuracion

### config-apply-1

- Primera linea: Sin altas en D:\a\_work\1/config-diff/altas-config.sql; no se conecta a srbsqlprodocai.database.windows.net.
- Ultima linea: Sin altas en D:\a\_work\1/config-diff/altas-config.sql; no se conecta a srbsqlprodocai.database.windows.net.

## Diff de configuracion

### diff-config-despues.txt

```
   (clave Codigo; columnas: Id, Codigo, Nombre, Descripcion, TDN2_Prompt; se ignoran Id)
== CatalogoTdn1: config-v1.2.0-prod-despues.sql 60 filas | config-v1.2.0-pre.sql 60 filas | solo en A 0 | solo en B 0 | distintas 0
   (clave Codigo; columnas: Id, Codigo, Nombre, Descripcion, CodigoTdn1, Tdn1Id; se ignoran Id)
== CatalogoTdn2: config-v1.2.0-prod-despues.sql 1188 filas | config-v1.2.0-pre.sql 1188 filas | solo en A 0 | solo en B 0 | distintas 0
   (clave Key; columnas: Id, Tipo, Key, Provider, Activo, ConfiguracionJson, FechaCreacion, FechaActualizacion, CreadoPor; se ignoran CreadoPor, FechaActualizacion, FechaCreacion, Id)
== ModeloConfigs: config-v1.2.0-prod-despues.sql 33 filas | config-v1.2.0-pre.sql 33 filas | solo en A 0 | solo en B 0 | distintas 0
   (clave TipologiaCodigo; columnas: Id, TipologiaCodigo, ConfiguracionJson, Estado, FechaCreacion, FechaActualizacion, PublicadaEn, PublicadaPor; se ignoran FechaActualizacion, FechaCreacion, Id, PublicadaEn, PublicadaPor)
== PluginTipologiaConfigs: config-v1.2.0-prod-despues.sql 5 filas | config-v1.2.0-pre.sql 5 filas | solo en A 0 | solo en B 0 | distintas 0
   (clave PromptKey+Version; columnas: Id, PromptKey, Version, Content, IsActive, Description, CreatedAtUtc, CreatedBy, UpdatedAtUtc, UpdatedBy, PublishedAtUtc, PublishedBy; se ignoran CreatedAtUtc, Id, UpdatedAtUtc)
== PromptTemplates: config-v1.2.0-prod-despues.sql 8 filas | config-v1.2.0-pre.sql 8 filas | solo en A 0 | solo en B 0 | distintas 0
   (clave Codigo; columnas: Id, Codigo, Nombre, Version, Activa, ConfiguracionJson, FechaCreacion, FechaActualizacion, CreadoPor, Estado, PublicadaEn, PublicadaPor, VersionPublicada; se ignoran CreadoPor, FechaActualizacion, FechaCreacion, Id, PublicadaEn, PublicadaPor)
== Tipologias: config-v1.2.0-prod-despues.sql 239 filas | config-v1.2.0-pre.sql 239 filas | solo en A 0 | solo en B 0 | distintas 2
   distinta   PK=cncv.58 [NULL | cncv.58 | Cobros de regularizaci�n espec�ficos: Pl�(51 chars) | 1.0] -> ConfiguracionJson
        ConfiguracionJson: A={"tipologiaId":"cncv.58","tipologiaNombre":"Cobros de regularizaci�n e�(1812 chars)
                           B={"tipologiaId":"cncv.58","tipologiaNombre":"Cobros de regularizaci�n e�(1844 chars)
   distinta   PK=comu.46 [NULL | comu.46 | Posesi�n activo: gestiones extrajudicial�(51 chars) | 1.0] -> ConfiguracionJson
        ConfiguracionJson: A={"tipologiaId":"comu.46","tipologiaNombre":"Posesi�n activo: gestiones�(2084 chars)
                           B={"tipologiaId":"comu.46","tipologiaNombre":"Posesi�n activo: gestiones�(2116 chars)
== altas: 0 (solo en B, por clave natural) -> D:\a\_work\_temp/altas-pendientes.sql
   alias de ModeloConfigs: (ninguno)
```

### diff-config-v1.2.0-pre-prod.txt

```
   (clave Codigo; columnas: Id, Codigo, Nombre, Descripcion, TDN2_Prompt; se ignoran Id)
== CatalogoTdn1: config-v1.2.0-prod-antes.sql 60 filas | config-v1.2.0-pre.sql 60 filas | solo en A 0 | solo en B 0 | distintas 0
   (clave Codigo; columnas: Id, Codigo, Nombre, Descripcion, CodigoTdn1, Tdn1Id; se ignoran Id)
== CatalogoTdn2: config-v1.2.0-prod-antes.sql 1188 filas | config-v1.2.0-pre.sql 1188 filas | solo en A 0 | solo en B 0 | distintas 0
   (clave Key; columnas: Id, Tipo, Key, Provider, Activo, ConfiguracionJson, FechaCreacion, FechaActualizacion, CreadoPor; se ignoran CreadoPor, FechaActualizacion, FechaCreacion, Id)
== ModeloConfigs: config-v1.2.0-prod-antes.sql 33 filas | config-v1.2.0-pre.sql 33 filas | solo en A 0 | solo en B 0 | distintas 0
   (clave TipologiaCodigo; columnas: Id, TipologiaCodigo, ConfiguracionJson, Estado, FechaCreacion, FechaActualizacion, PublicadaEn, PublicadaPor; se ignoran FechaActualizacion, FechaCreacion, Id, PublicadaEn, PublicadaPor)
== PluginTipologiaConfigs: config-v1.2.0-prod-antes.sql 5 filas | config-v1.2.0-pre.sql 5 filas | solo en A 0 | solo en B 0 | distintas 0
   (clave PromptKey+Version; columnas: Id, PromptKey, Version, Content, IsActive, Description, CreatedAtUtc, CreatedBy, UpdatedAtUtc, UpdatedBy, PublishedAtUtc, PublishedBy; se ignoran CreatedAtUtc, Id, UpdatedAtUtc)
== PromptTemplates: config-v1.2.0-prod-antes.sql 8 filas | config-v1.2.0-pre.sql 8 filas | solo en A 0 | solo en B 0 | distintas 0
   (clave Codigo; columnas: Id, Codigo, Nombre, Version, Activa, ConfiguracionJson, FechaCreacion, FechaActualizacion, CreadoPor, Estado, PublicadaEn, PublicadaPor, VersionPublicada; se ignoran CreadoPor, FechaActualizacion, FechaCreacion, Id, PublicadaEn, PublicadaPor)
== Tipologias: config-v1.2.0-prod-antes.sql 239 filas | config-v1.2.0-pre.sql 239 filas | solo en A 0 | solo en B 0 | distintas 2
   distinta   PK=cncv.58 [NULL | cncv.58 | Cobros de regularizaci�n espec�ficos: Pl�(51 chars) | 1.0] -> ConfiguracionJson
        ConfiguracionJson: A={"tipologiaId":"cncv.58","tipologiaNombre":"Cobros de regularizaci�n e�(1812 chars)
                           B={"tipologiaId":"cncv.58","tipologiaNombre":"Cobros de regularizaci�n e�(1844 chars)
   distinta   PK=comu.46 [NULL | comu.46 | Posesi�n activo: gestiones extrajudicial�(51 chars) | 1.0] -> ConfiguracionJson
        ConfiguracionJson: A={"tipologiaId":"comu.46","tipologiaNombre":"Posesi�n activo: gestiones�(2084 chars)
                           B={"tipologiaId":"comu.46","tipologiaNombre":"Posesi�n activo: gestiones�(2116 chars)
== altas: 0 (solo en B, por clave natural) -> D:\a\_work\1\a/config-diff/altas-config.sql
   alias de ModeloConfigs: (ninguno)
```

### diff-config-v1.2.0-pre-prod.txt

```
   (clave Codigo; columnas: Id, Codigo, Nombre, Descripcion, TDN2_Prompt; se ignoran Id)
== CatalogoTdn1: config-v1.2.0-prod.sql 60 filas | config-v1.2.0-pre.sql 60 filas | solo en A 0 | solo en B 0 | distintas 0
   (clave Codigo; columnas: Id, Codigo, Nombre, Descripcion, CodigoTdn1, Tdn1Id; se ignoran Id)
== CatalogoTdn2: config-v1.2.0-prod.sql 1188 filas | config-v1.2.0-pre.sql 1188 filas | solo en A 0 | solo en B 0 | distintas 0
   (clave Key; columnas: Id, Tipo, Key, Provider, Activo, ConfiguracionJson, FechaCreacion, FechaActualizacion, CreadoPor; se ignoran CreadoPor, FechaActualizacion, FechaCreacion, Id)
== ModeloConfigs: config-v1.2.0-prod.sql 33 filas | config-v1.2.0-pre.sql 33 filas | solo en A 0 | solo en B 0 | distintas 0
   (clave TipologiaCodigo; columnas: Id, TipologiaCodigo, ConfiguracionJson, Estado, FechaCreacion, FechaActualizacion, PublicadaEn, PublicadaPor; se ignoran FechaActualizacion, FechaCreacion, Id, PublicadaEn, PublicadaPor)
== PluginTipologiaConfigs: config-v1.2.0-prod.sql 5 filas | config-v1.2.0-pre.sql 5 filas | solo en A 0 | solo en B 0 | distintas 0
   (clave PromptKey+Version; columnas: Id, PromptKey, Version, Content, IsActive, Description, CreatedAtUtc, CreatedBy, UpdatedAtUtc, UpdatedBy, PublishedAtUtc, PublishedBy; se ignoran CreatedAtUtc, Id, UpdatedAtUtc)
== PromptTemplates: config-v1.2.0-prod.sql 8 filas | config-v1.2.0-pre.sql 8 filas | solo en A 0 | solo en B 0 | distintas 0
   (clave Codigo; columnas: Id, Codigo, Nombre, Version, Activa, ConfiguracionJson, FechaCreacion, FechaActualizacion, CreadoPor, Estado, PublicadaEn, PublicadaPor, VersionPublicada; se ignoran CreadoPor, FechaActualizacion, FechaCreacion, Id, PublicadaEn, PublicadaPor)
== Tipologias: config-v1.2.0-prod.sql 239 filas | config-v1.2.0-pre.sql 239 filas | solo en A 0 | solo en B 0 | distintas 2
   distinta   PK=cncv.58 [NULL | cncv.58 | Cobros de regularizaci�n espec�ficos: Pl�(51 chars) | 1.0] -> ConfiguracionJson
        ConfiguracionJson: A={"tipologiaId":"cncv.58","tipologiaNombre":"Cobros de regularizaci�n e�(1812 chars)
                           B={"tipologiaId":"cncv.58","tipologiaNombre":"Cobros de regularizaci�n e�(1844 chars)
   distinta   PK=comu.46 [NULL | comu.46 | Posesi�n activo: gestiones extrajudicial�(51 chars) | 1.0] -> ConfiguracionJson
        ConfiguracionJson: A={"tipologiaId":"comu.46","tipologiaNombre":"Posesi�n activo: gestiones�(2084 chars)
                           B={"tipologiaId":"comu.46","tipologiaNombre":"Posesi�n activo: gestiones�(2116 chars)
```

## Smoke

- Primera pasada: 6 PASS de 6 esperados (1 intentos)
- Segunda pasada: exit 0
- Publicado en el Test Plan: True

### Informe 20261216-205945-pro-smoke

| Caso | Nombre | Status | Estado negocio | s | Detalle |
|---|---|---|---|---|---|
| OPS-HC | Health check | PASS |  |  |  |
| S-S1 | Pipeline completo auto: clasificacion + extraccion nota simple | PASS | OK | 21.5 |  |
| S-S2 | classificationOnly con recorte a 3 paginas | PASS | OK | 20.4 |  |
| S-S3 | Extraccion dirigida con expectedType nota.simple_bal | PASS | OK | 40.8 |  |
| S-S4 | Resumen documental | PASS | OK | 10.3 |  |
| S-S5 | Contrato: base64 invalido devuelve 400 | PASS |  |  |  |

### Informe 20261216-210120-pro-smoke

| Caso | Nombre | Status | Estado negocio | s | Detalle |
|---|---|---|---|---|---|
| OPS-HC | Health check | PASS |  |  |  |
| FF-FF2 | Formato XLSX por el pipeline completo (SMK-3) | PASS | OK | 10.2 |  |
| FH-FH6 | PDF de una pagina en blanco cierra en SIN_CONTENIDO_DOCUMENTO (SMK-4) | PASS | SIN_CONTENIDO_DOCUMENTO | 20.3 |  |

- Run del Test Plan: 1077112 https://sareb.visualstudio.com/AI%20DocClassExt/_testManagement/runs?runId=1077112

## Aviso

Ojo: los analyzers de CU y las migraciones EF no se deshacen (ADR-007).
