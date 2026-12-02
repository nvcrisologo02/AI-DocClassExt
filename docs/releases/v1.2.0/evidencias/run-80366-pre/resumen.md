# Resumen del run de la release

- Entorno: pre
- Version: v1.2.0
- Commit: 98c93f05ec58571ee618e8f2b7436edc114a29ba
- Build: 80366
- Resultado: Verde
- Hora UTC: 2026-12-02 12:51:32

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
| CatalogoTdn1 | CatalogoTdn1__rel_80366 | 60 |
| CatalogoTdn2 | CatalogoTdn2__rel_80366 | 1186 |
| Tipologias | Tipologias__rel_80366 | 213 |
| ModeloConfigs | ModeloConfigs__rel_80366 | 29 |
| PromptTemplates | PromptTemplates__rel_80366 | 8 |

## Restauracion de BD

sin datos (no hubo restauracion de BD)

## App settings

Foto previa de 7 settings (5 con valor a reponer, 2 ausentes antes, que la vuelta atras borraria). Los valores no se publican.
Nombres: AI__Resources__cu_primary__Endpoint, AI__Resources__cu_secondary__Endpoint, AI__Resources__di__Endpoint, AI__Resources__openai_primary__Endpoint, AzureWebJobs.IngestDocument.Disabled, GDC__BypassSslValidation, PromptDefaults__ModelKey

## Codigo

| App | Zip | Bytes | SHA256 |
|---|---|---|---|
| srbapppredocai | functions.zip | 22028058 | f3706216439c2c49bcf14158494612a4dd3ed4f5cde6f7e7443f275f9f728632 |
| srbwebadminpredocai | admin.zip | 12727620 | f12b401aa60efb63aebaf5bce41442119d407f022a9e66862ce721dd4392adc1 |
| srbwebpluginassetresolverpre | assetresolver.zip | 8982514 | 0e653f2dd9b5702261df42146289d2011c5a84d5b681e0df3f44e18f23c4ab60 |

Codigo no tocado: solo se guardo la foto.

## Pasos del manifiesto

| Paso | Hash | Resultado |
|---|---|---|
| scripts/migrations/gpt56-luna/aplicar-luna.ps1 | 7ce98d5fa7a0946d9e94c2518304a29042d771d409dc1697a67ce6709d0ef1c1 | Aplicado |
| scripts/storage/copy-embeddings-artifacts.ps1 | c455d6ce7e57c141d33bfcbdf69681af78817730f7e7697dc11a7cb0abf1ea3e | Aplicado |
| scripts/migrations/clasificador-embeddings/07-modeloconfig-embeddings-modo-version.sql | 9d89628eb67d50461785d0be3f36320eaee7c276aa2fb881039960f0ddc9eb6c | Aplicado |

## Altas de configuracion

### config-apply-1

- Primera linea: [STEP] Obteniendo token de Entra ID para Azure SQL ...
- Ultima linea: Tipologias: 213 -> 237 filas (+24)

## Diff de configuracion

### diff-config-despues.txt

```
   (clave Codigo; columnas: Id, Codigo, Nombre, Descripcion, TDN2_Prompt; se ignoran Id)
== CatalogoTdn1: config-v1.2.0-pre-despues.sql 60 filas | config-v1.2.0-dev.sql 60 filas | solo en A 0 | solo en B 0 | distintas 0
   (clave Codigo; columnas: Id, Codigo, Nombre, Descripcion, CodigoTdn1, Tdn1Id; se ignoran Id)
== CatalogoTdn2: config-v1.2.0-pre-despues.sql 1188 filas | config-v1.2.0-dev.sql 1188 filas | solo en A 0 | solo en B 0 | distintas 0
   (clave Key; columnas: Id, Tipo, Key, Provider, Activo, ConfiguracionJson, FechaCreacion, FechaActualizacion, CreadoPor; se ignoran CreadoPor, FechaActualizacion, FechaCreacion, Id)
== ModeloConfigs: config-v1.2.0-pre-despues.sql 33 filas | config-v1.2.0-dev.sql 33 filas | solo en A 0 | solo en B 0 | distintas 11
   distinta   PK=tarifas.ia [NULL | 4 | tarifas.ia | catalogo] -> ConfiguracionJson
        ConfiguracionJson: A={
\n  "Moneda": "EUR",
\n  "Tarifas": [
\n    {
\n      "Modelo": "gpt�(3157 chars)
                           B={\n  "Moneda": "EUR",\n  "Tarifas": [\n    {\n      "Modelo": "gpt-4o-�(3055 chars)
   distinta   PK=cera.15.azure-cu [NULL | 1 | cera.15.azure-cu | azure-content-understanding] -> ConfiguracionJson
        ConfiguracionJson: A={"Key":"cera.15.azure-cu","Provider":"azure-content-understanding","An�(431 chars)
                           B={"Key":"cera.15.azure-cu","Provider":"azure-content-understanding","An�(419 chars)
   distinta   PK=comu.04.azure-cu [NULL | 1 | comu.04.azure-cu | azure-content-understanding] -> ConfiguracionJson
        ConfiguracionJson: A={"Key":"comu.04.azure-cu","Provider":"azure-content-understanding","An�(431 chars)
                           B={"Key":"comu.04.azure-cu","Provider":"azure-content-understanding","An�(419 chars)
   distinta   PK=comu.07.azure-cu [NULL | 1 | comu.07.azure-cu | azure-content-understanding] -> ConfiguracionJson
        ConfiguracionJson: A={"Key":"comu.07.azure-cu","Provider":"azure-content-understanding","An�(431 chars)
                           B={"Key":"comu.07.azure-cu","Provider":"azure-content-understanding","An�(419 chars)
   distinta   PK=deac.07.azure-cu [NULL | 1 | deac.07.azure-cu | azure-content-understanding] -> ConfiguracionJson
        ConfiguracionJson: A={"Key":"deac.07.azure-cu","Provider":"azure-content-understanding","An�(431 chars)
                           B={"Key":"deac.07.azure-cu","Provider":"azure-content-understanding","An�(419 chars)
   distinta   PK=docj.10.azure-cu [NULL | 1 | docj.10.azure-cu | azure-content-understanding] -> ConfiguracionJson
        ConfiguracionJson: A={"Key":"docj.10.azure-cu","Provider":"azure-content-understanding","An�(431 chars)
                           B={"Key":"docj.10.azure-cu","Provider":"azure-content-understanding","An�(419 chars)
   distinta   PK=docj.19.azure-cu [NULL | 1 | docj.19.azure-cu | azure-content-understanding] -> ConfiguracionJson
        ConfiguracionJson: A={"Key":"docj.19.azure-cu","Provider":"azure-content-understanding","An�(431 chars)
                           B={"Key":"docj.19.azure-cu","Provider":"azure-content-understanding","An�(419 chars)
   distinta   PK=extraction.gpt5-mini [NULL | 1 | extraction.gpt5-mini | azure-openai] -> ConfiguracionJson
        ConfiguracionJson: A={"Key":"extraction.gpt5-mini","Provider":"azure-openai","IsDefault":fa�(404 chars)
                           B={"Key":"extraction.gpt5-mini","Provider":"azure-openai","ApiKey":"","A�(404 chars)
   distinta   PK=cera.44_basura.azure-cu [NULL | 1 | cera.44_basura.azure-cu | azure-content-understanding] -> ConfiguracionJson
        ConfiguracionJson: A={"Key":"cera.44_basura.azure-cu","Provider":"azure-content-understandi�(445 chars)
                           B={"Key":"cera.44_basura.azure-cu","Provider":"azure-content-understandi�(433 chars)
   distinta   PK=nota.simple.1_6_GGAA.azure-cu [NULL | 1 | nota.simple.1_6_GGAA.azure-cu | azure-content-understanding] -> ConfiguracionJson
        ConfiguracionJson: A={"Key":"nota.simple.1_6_GGAA.azure-cu","Provider":"azure-content-under�(452 chars)
                           B={"Key":"nota.simple.1_6_GGAA.azure-cu","Provider":"azure-content-under�(440 chars)
   distinta   PK=nota.simple.1_6_GGAA.azure-cu-we [NULL | 1 | nota.simple.1_6_GGAA.azure-cu-we | azure-content-understanding] -> ConfiguracionJson
        ConfiguracionJson: A={"Key":"nota.simple.1_6_GGAA.azure-cu-we","Provider":"azure-content-un�(457 chars)
                           B={"Key":"nota.simple.1_6_GGAA.azure-cu-we","Provider":"azure-content-un�(445 chars)
   (clave TipologiaCodigo; columnas: Id, TipologiaCodigo, ConfiguracionJson, Estado, FechaCreacion, FechaActualizacion, PublicadaEn, PublicadaPor; se ignoran FechaActualizacion, FechaCreacion, Id, PublicadaEn, PublicadaPor)
== PluginTipologiaConfigs: config-v1.2.0-pre-despues.sql 5 filas | config-v1.2.0-dev.sql 5 filas | solo en A 0 | solo en B 0 | distintas 0
   (clave PromptKey+Version; columnas: Id, PromptKey, Version, Content, IsActive, Description, CreatedAtUtc, CreatedBy, UpdatedAtUtc, UpdatedBy, PublishedAtUtc, PublishedBy; se ignoran CreatedAtUtc, Id, UpdatedAtUtc)
== PromptTemplates: config-v1.2.0-pre-despues.sql 8 filas | config-v1.2.0-dev.sql 8 filas | solo en A 0 | solo en B 0 | distintas 2
   distinta   PK=('classification.restricted.user', '1') [NULL | classification.restricted.user | 1 | {CONTEXT_PROMPT}\n\nTIPOLOG�AS CANDIDATA�(185 chars)] -> PublishedAtUtc
        PublishedAtUtc: A=2026-08-14T08:01:48.2464602
                        B=2026-09-02T13:00:20.9935062
   distinta   PK=('classification.restricted.system', '1') [NULL | classification.restricted.system | 1 | Eres un sistema experto en clasificaci�n�(754 chars)] -> PublishedAtUtc
        PublishedAtUtc: A=2026-08-14T08:01:48.2464602
                        B=2026-09-02T13:00:20.9935062
   (clave Codigo; columnas: Id, Codigo, Nombre, Version, Activa, ConfiguracionJson, FechaCreacion, FechaActualizacion, CreadoPor, Estado, PublicadaEn, PublicadaPor, VersionPublicada; se ignoran CreadoPor, FechaActualizacion, FechaCreacion, Id, PublicadaEn, PublicadaPor)
== Tipologias: config-v1.2.0-pre-despues.sql 237 filas | config-v1.2.0-dev.sql 237 filas | solo en A 0 | solo en B 0 | distintas 0
== altas: 0 (solo en B, por clave natural) -> D:\a\_work\_temp/altas-pendientes.sql
   alias de ModeloConfigs: (ninguno)
```

### diff-config-v1.2.0-dev-pre.txt

```
   (clave Codigo; columnas: Id, Codigo, Nombre, Descripcion, TDN2_Prompt; se ignoran Id)
== CatalogoTdn1: config-v1.2.0-pre-antes.sql 60 filas | config-v1.2.0-dev.sql 60 filas | solo en A 0 | solo en B 0 | distintas 0
   (clave Codigo; columnas: Id, Codigo, Nombre, Descripcion, CodigoTdn1, Tdn1Id; se ignoran Id)
== CatalogoTdn2: config-v1.2.0-pre-antes.sql 1186 filas | config-v1.2.0-dev.sql 1188 filas | solo en A 0 | solo en B 2 | distintas 0
   solo en B  PK=CERJ-71: NULL | CERJ-71 | Certificado de �ndice de Referencia de P�(58 chars) | Certificado informativo emitido a partir�(340 chars)
   solo en B  PK=LIPR-13: NULL | LIPR-13 | Obra: licencia segunda ocupaci�n | Documento administrativo de car�cter mun�(225 chars)
   (clave Key; columnas: Id, Tipo, Key, Provider, Activo, ConfiguracionJson, FechaCreacion, FechaActualizacion, CreadoPor; se ignoran CreadoPor, FechaActualizacion, FechaCreacion, Id)
== ModeloConfigs: config-v1.2.0-pre-antes.sql 33 filas | config-v1.2.0-dev.sql 33 filas | solo en A 0 | solo en B 0 | distintas 11
   distinta   PK=tarifas.ia [NULL | 4 | tarifas.ia | catalogo] -> ConfiguracionJson
        ConfiguracionJson: A={
\n  "Moneda": "EUR",
\n  "Tarifas": [
\n    {
\n      "Modelo": "gpt�(3157 chars)
                           B={\n  "Moneda": "EUR",\n  "Tarifas": [\n    {\n      "Modelo": "gpt-4o-�(3055 chars)
   distinta   PK=cera.15.azure-cu [NULL | 1 | cera.15.azure-cu | azure-content-understanding] -> ConfiguracionJson
        ConfiguracionJson: A={"Key":"cera.15.azure-cu","Provider":"azure-content-understanding","An�(431 chars)
                           B={"Key":"cera.15.azure-cu","Provider":"azure-content-understanding","An�(419 chars)
   distinta   PK=comu.04.azure-cu [NULL | 1 | comu.04.azure-cu | azure-content-understanding] -> ConfiguracionJson
        ConfiguracionJson: A={"Key":"comu.04.azure-cu","Provider":"azure-content-understanding","An�(431 chars)
                           B={"Key":"comu.04.azure-cu","Provider":"azure-content-understanding","An�(419 chars)
   distinta   PK=comu.07.azure-cu [NULL | 1 | comu.07.azure-cu | azure-content-understanding] -> ConfiguracionJson
        ConfiguracionJson: A={"Key":"comu.07.azure-cu","Provider":"azure-content-understanding","An�(431 chars)
                           B={"Key":"comu.07.azure-cu","Provider":"azure-content-understanding","An�(419 chars)
   distinta   PK=deac.07.azure-cu [NULL | 1 | deac.07.azure-cu | azure-content-understanding] -> ConfiguracionJson
        ConfiguracionJson: A={"Key":"deac.07.azure-cu","Provider":"azure-content-understanding","An�(431 chars)
                           B={"Key":"deac.07.azure-cu","Provider":"azure-content-understanding","An�(419 chars)
   distinta   PK=docj.10.azure-cu [NULL | 1 | docj.10.azure-cu | azure-content-understanding] -> ConfiguracionJson
        ConfiguracionJson: A={"Key":"docj.10.azure-cu","Provider":"azure-content-understanding","An�(431 chars)
                           B={"Key":"docj.10.azure-cu","Provider":"azure-content-understanding","An�(419 chars)
   distinta   PK=docj.19.azure-cu [NULL | 1 | docj.19.azure-cu | azure-content-understanding] -> ConfiguracionJson
        ConfiguracionJson: A={"Key":"docj.19.azure-cu","Provider":"azure-content-understanding","An�(431 chars)
                           B={"Key":"docj.19.azure-cu","Provider":"azure-content-understanding","An�(419 chars)
   distinta   PK=extraction.gpt5-mini [NULL | 1 | extraction.gpt5-mini | azure-openai] -> ConfiguracionJson
        ConfiguracionJson: A={"Key":"extraction.gpt5-mini","Provider":"azure-openai","IsDefault":fa�(404 chars)
                           B={"Key":"extraction.gpt5-mini","Provider":"azure-openai","ApiKey":"","A�(404 chars)
   distinta   PK=cera.44_basura.azure-cu [NULL | 1 | cera.44_basura.azure-cu | azure-content-understanding] -> ConfiguracionJson
        ConfiguracionJson: A={"Key":"cera.44_basura.azure-cu","Provider":"azure-content-understandi�(445 chars)
                           B={"Key":"cera.44_basura.azure-cu","Provider":"azure-content-understandi�(433 chars)
   distinta   PK=nota.simple.1_6_GGAA.azure-cu [NULL | 1 | nota.simple.1_6_GGAA.azure-cu | azure-content-understanding] -> ConfiguracionJson
        ConfiguracionJson: A={"Key":"nota.simple.1_6_GGAA.azure-cu","Provider":"azure-content-under�(452 chars)
                           B={"Key":"nota.simple.1_6_GGAA.azure-cu","Provider":"azure-content-under�(440 chars)
   distinta   PK=nota.simple.1_6_GGAA.azure-cu-we [NULL | 1 | nota.simple.1_6_GGAA.azure-cu-we | azure-content-understanding] -> ConfiguracionJson
        ConfiguracionJson: A={"Key":"nota.simple.1_6_GGAA.azure-cu-we","Provider":"azure-content-un�(457 chars)
                           B={"Key":"nota.simple.1_6_GGAA.azure-cu-we","Provider":"azure-content-un�(445 chars)
   (clave TipologiaCodigo; columnas: Id, TipologiaCodigo, ConfiguracionJson, Estado, FechaCreacion, FechaActualizacion, PublicadaEn, PublicadaPor; se ignoran FechaActualizacion, FechaCreacion, Id, PublicadaEn, PublicadaPor)
== PluginTipologiaConfigs: config-v1.2.0-pre-antes.sql 5 filas | config-v1.2.0-dev.sql 5 filas | solo en A 0 | solo en B 0 | distintas 0
   (clave PromptKey+Version; columnas: Id, PromptKey, Version, Content, IsActive, Description, CreatedAtUtc, CreatedBy, UpdatedAtUtc, UpdatedBy, PublishedAtUtc, PublishedBy; se ignoran CreatedAtUtc, Id, UpdatedAtUtc)
== PromptTemplates: config-v1.2.0-pre-antes.sql 8 filas | config-v1.2.0-dev.sql 8 filas | solo en A 0 | solo en B 0 | distintas 2
   distinta   PK=('classification.restricted.user', '1') [NULL | classification.restricted.user | 1 | {CONTEXT_PROMPT}\n\nTIPOLOG�AS CANDIDATA�(185 chars)] -> PublishedAtUtc
        PublishedAtUtc: A=2026-08-14T08:01:48.2464602
                        B=2026-09-02T13:00:20.9935062
   distinta   PK=('classification.restricted.system', '1') [NULL | classification.restricted.system | 1 | Eres un sistema experto en clasificaci�n�(754 chars)] -> PublishedAtUtc
        PublishedAtUtc: A=2026-08-14T08:01:48.2464602
                        B=2026-09-02T13:00:20.9935062
   (clave Codigo; columnas: Id, Codigo, Nombre, Version, Activa, ConfiguracionJson, FechaCreacion, FechaActualizacion, CreadoPor, Estado, PublicadaEn, PublicadaPor, VersionPublicada; se ignoran CreadoPor, FechaActualizacion, FechaCreacion, Id, PublicadaEn, PublicadaPor)
== Tipologias: config-v1.2.0-pre-antes.sql 213 filas | config-v1.2.0-dev.sql 237 filas | solo en A 0 | solo en B 24 | distintas 0
   solo en B  PK=actt.04: NULL | actt.04 | Inspecci�n T�cnica de Edificios (ITE): a�(43 chars) | 1.0
   solo en B  PK=acue.12: NULL | acue.12 | Alquiler: plan de pagos | 1.0
   solo en B  PK=cera.04: NULL | cera.04 | Aval / fianza: justificante dep�sito | 1.0
   solo en B  PK=cerj.54: NULL | cerj.54 | Alquiler: fianza / Aval | 1.0
   solo en B  PK=cerj.71: NULL | cerj.71 | Certificado de �ndice de Referencia de P�(58 chars) | 1.0
   solo en B  PK=cert.19: NULL | cert.19 | Vivienda de protecci�n: certificado defi�(46 chars) | 1.0
   solo en B  PK=cncv.05: NULL | cncv.05 | Alquiler: contrato con opci�n a compra | 1.0
   solo en B  PK=cncv.29: NULL | cncv.29 | Contrato: convenio | 1.0
   solo en B  PK=cncv.70: NULL | cncv.70 | Rescisi�n Alquiler: contrato | 1.0
   solo en B  PK=comu.18: NULL | comu.18 | Derramas y cuotas: carta reclamaci�n imp�(56 chars) | 1.0
   solo en B  PK=comu.66: NULL | comu.66 | Autorizaci�n cargo en cuenta | 1.0
   solo en B  PK=comu.84: NULL | comu.84 | Cedula de habitabilidad: Solicitud/Insta�(44 chars) | 1.0
   solo en B  PK=comu.87: NULL | comu.87 | Alquiler: Burofax finalizaci�n contrato | 1.0
   solo en B  PK=comu.88: NULL | comu.88 | Alquiler: carta subrogaci�n en contrato | 1.0
   solo en B  PK=doca.39: NULL | doca.39 | Vivienda de protecci�n: pliego de condic�(45 chars) | 1.0
   solo en B  PK=doct.15: NULL | doct.15 | Proyecto ejecuci�n: otros documentos t�c�(56 chars) | 1.0
   solo en B  PK=escr.27: NULL | escr.27 | Alquiler: escritura | 1.0
   solo en B  PK=esin.02: NULL | esin.02 | Administraci�n concursal: informe | 1.0
   solo en B  PK=esin.45: NULL | esin.45 | Obra: informe estado | 1.0
   solo en B  PK=esin.ah: NULL | esin.ah | Informe PAS/PIL | 1.0
   solo en B  PK=esin.ai: NULL | esin.ai | Informe PAS/PIL  firmado | 1.0
   solo en B  PK=fiav.06: NULL | fiav.06 | Alquiler: garant�a / aval | 1.0
   solo en B  PK=fich.25: NULL | fich.25 | Ficha PAS/PIL | 1.0
   solo en B  PK=lipr.13: NULL | lipr.13 | Obra: licencia segunda ocupaci�n | 1.0
== altas: 26 (solo en B, por clave natural) -> D:\a\_work\1\a/config-diff/altas-config.sql
   alta CatalogoTdn2 LIPR-13
   alta CatalogoTdn2 CERJ-71
   alta Tipologias actt.04
   alta Tipologias cera.04
   alta Tipologias cerj.54
   alta Tipologias cert.19
   alta Tipologias cncv.05
   alta Tipologias cncv.29
   alta Tipologias cncv.70
   alta Tipologias comu.84
   alta Tipologias comu.66
   alta Tipologias comu.87
   alta Tipologias comu.88
   alta Tipologias doca.39
   alta Tipologias escr.27
   alta Tipologias esin.ah
   alta Tipologias lipr.13
   alta Tipologias acue.12
   alta Tipologias comu.18
   alta Tipologias esin.ai
   alta Tipologias fich.25
   alta Tipologias fiav.06
   alta Tipologias cerj.71
   alta Tipologias doct.15
   alta Tipologias esin.02
   alta Tipologias esin.45
   alias de ModeloConfigs: (ninguno)
```

### diff-config-v1.2.0-dev-pre.txt

```
   (clave Codigo; columnas: Id, Codigo, Nombre, Descripcion, TDN2_Prompt; se ignoran Id)
== CatalogoTdn1: config-v1.2.0-pre.sql 60 filas | config-v1.2.0-dev.sql 60 filas | solo en A 0 | solo en B 0 | distintas 0
   (clave Codigo; columnas: Id, Codigo, Nombre, Descripcion, CodigoTdn1, Tdn1Id; se ignoran Id)
== CatalogoTdn2: config-v1.2.0-pre.sql 1188 filas | config-v1.2.0-dev.sql 1188 filas | solo en A 0 | solo en B 0 | distintas 0
   (clave Key; columnas: Id, Tipo, Key, Provider, Activo, ConfiguracionJson, FechaCreacion, FechaActualizacion, CreadoPor; se ignoran CreadoPor, FechaActualizacion, FechaCreacion, Id)
== ModeloConfigs: config-v1.2.0-pre.sql 33 filas | config-v1.2.0-dev.sql 33 filas | solo en A 0 | solo en B 0 | distintas 11
   distinta   PK=tarifas.ia [NULL | 4 | tarifas.ia | catalogo] -> ConfiguracionJson
        ConfiguracionJson: A={
\n  "Moneda": "EUR",
\n  "Tarifas": [
\n    {
\n      "Modelo": "gpt�(3157 chars)
                           B={\n  "Moneda": "EUR",\n  "Tarifas": [\n    {\n      "Modelo": "gpt-4o-�(3055 chars)
   distinta   PK=cera.15.azure-cu [NULL | 1 | cera.15.azure-cu | azure-content-understanding] -> ConfiguracionJson
        ConfiguracionJson: A={"Key":"cera.15.azure-cu","Provider":"azure-content-understanding","An�(431 chars)
                           B={"Key":"cera.15.azure-cu","Provider":"azure-content-understanding","An�(419 chars)
   distinta   PK=comu.04.azure-cu [NULL | 1 | comu.04.azure-cu | azure-content-understanding] -> ConfiguracionJson
        ConfiguracionJson: A={"Key":"comu.04.azure-cu","Provider":"azure-content-understanding","An�(431 chars)
                           B={"Key":"comu.04.azure-cu","Provider":"azure-content-understanding","An�(419 chars)
   distinta   PK=comu.07.azure-cu [NULL | 1 | comu.07.azure-cu | azure-content-understanding] -> ConfiguracionJson
        ConfiguracionJson: A={"Key":"comu.07.azure-cu","Provider":"azure-content-understanding","An�(431 chars)
                           B={"Key":"comu.07.azure-cu","Provider":"azure-content-understanding","An�(419 chars)
   distinta   PK=deac.07.azure-cu [NULL | 1 | deac.07.azure-cu | azure-content-understanding] -> ConfiguracionJson
        ConfiguracionJson: A={"Key":"deac.07.azure-cu","Provider":"azure-content-understanding","An�(431 chars)
                           B={"Key":"deac.07.azure-cu","Provider":"azure-content-understanding","An�(419 chars)
   distinta   PK=docj.10.azure-cu [NULL | 1 | docj.10.azure-cu | azure-content-understanding] -> ConfiguracionJson
        ConfiguracionJson: A={"Key":"docj.10.azure-cu","Provider":"azure-content-understanding","An�(431 chars)
                           B={"Key":"docj.10.azure-cu","Provider":"azure-content-understanding","An�(419 chars)
   distinta   PK=docj.19.azure-cu [NULL | 1 | docj.19.azure-cu | azure-content-understanding] -> ConfiguracionJson
        ConfiguracionJson: A={"Key":"docj.19.azure-cu","Provider":"azure-content-understanding","An�(431 chars)
                           B={"Key":"docj.19.azure-cu","Provider":"azure-content-understanding","An�(419 chars)
   distinta   PK=extraction.gpt5-mini [NULL | 1 | extraction.gpt5-mini | azure-openai] -> ConfiguracionJson
        ConfiguracionJson: A={"Key":"extraction.gpt5-mini","Provider":"azure-openai","IsDefault":fa�(404 chars)
                           B={"Key":"extraction.gpt5-mini","Provider":"azure-openai","ApiKey":"","A�(404 chars)
   distinta   PK=cera.44_basura.azure-cu [NULL | 1 | cera.44_basura.azure-cu | azure-content-understanding] -> ConfiguracionJson
        ConfiguracionJson: A={"Key":"cera.44_basura.azure-cu","Provider":"azure-content-understandi�(445 chars)
                           B={"Key":"cera.44_basura.azure-cu","Provider":"azure-content-understandi�(433 chars)
   distinta   PK=nota.simple.1_6_GGAA.azure-cu [NULL | 1 | nota.simple.1_6_GGAA.azure-cu | azure-content-understanding] -> ConfiguracionJson
        ConfiguracionJson: A={"Key":"nota.simple.1_6_GGAA.azure-cu","Provider":"azure-content-under�(452 chars)
                           B={"Key":"nota.simple.1_6_GGAA.azure-cu","Provider":"azure-content-under�(440 chars)
   distinta   PK=nota.simple.1_6_GGAA.azure-cu-we [NULL | 1 | nota.simple.1_6_GGAA.azure-cu-we | azure-content-understanding] -> ConfiguracionJson
        ConfiguracionJson: A={"Key":"nota.simple.1_6_GGAA.azure-cu-we","Provider":"azure-content-un�(457 chars)
                           B={"Key":"nota.simple.1_6_GGAA.azure-cu-we","Provider":"azure-content-un�(445 chars)
   (clave TipologiaCodigo; columnas: Id, TipologiaCodigo, ConfiguracionJson, Estado, FechaCreacion, FechaActualizacion, PublicadaEn, PublicadaPor; se ignoran FechaActualizacion, FechaCreacion, Id, PublicadaEn, PublicadaPor)
== PluginTipologiaConfigs: config-v1.2.0-pre.sql 5 filas | config-v1.2.0-dev.sql 5 filas | solo en A 0 | solo en B 0 | distintas 0
   (clave PromptKey+Version; columnas: Id, PromptKey, Version, Content, IsActive, Description, CreatedAtUtc, CreatedBy, UpdatedAtUtc, UpdatedBy, PublishedAtUtc, PublishedBy; se ignoran CreatedAtUtc, Id, UpdatedAtUtc)
== PromptTemplates: config-v1.2.0-pre.sql 8 filas | config-v1.2.0-dev.sql 8 filas | solo en A 0 | solo en B 0 | distintas 2
   distinta   PK=('classification.restricted.user', '1') [NULL | classification.restricted.user | 1 | {CONTEXT_PROMPT}\n\nTIPOLOG�AS CANDIDATA�(185 chars)] -> PublishedAtUtc
        PublishedAtUtc: A=2026-08-14T08:01:48.2464602
                        B=2026-09-02T13:00:20.9935062
   distinta   PK=('classification.restricted.system', '1') [NULL | classification.restricted.system | 1 | Eres un sistema experto en clasificaci�n�(754 chars)] -> PublishedAtUtc
        PublishedAtUtc: A=2026-08-14T08:01:48.2464602
                        B=2026-09-02T13:00:20.9935062
   (clave Codigo; columnas: Id, Codigo, Nombre, Version, Activa, ConfiguracionJson, FechaCreacion, FechaActualizacion, CreadoPor, Estado, PublicadaEn, PublicadaPor, VersionPublicada; se ignoran CreadoPor, FechaActualizacion, FechaCreacion, Id, PublicadaEn, PublicadaPor)
== Tipologias: config-v1.2.0-pre.sql 237 filas | config-v1.2.0-dev.sql 237 filas | solo en A 0 | solo en B 0 | distintas 0
```

## Smoke

- Primera pasada: 6 PASS de 6 esperados (1 intentos)
- Segunda pasada: exit 0
- Publicado en el Test Plan: True

### Informe 20261202-122251-pre-smoke

| Caso | Nombre | Status | Estado negocio | s | Detalle |
|---|---|---|---|---|---|
| OPS-HC | Health check | PASS |  |  |  |
| S-S1 | Pipeline completo auto: clasificacion + extraccion nota simple | PASS | OK | 11.4 |  |
| S-S2 | classificationOnly con recorte a 3 paginas | PASS | OK | 10.3 |  |
| S-S3 | Extraccion dirigida con expectedType nota.simple_bal | PASS | OK | 40.7 |  |
| S-S4 | Resumen documental | PASS | OK | 10.3 |  |
| S-S5 | Contrato: base64 invalido devuelve 400 | PASS |  |  |  |

### Informe 20261202-122407-pre-smoke

| Caso | Nombre | Status | Estado negocio | s | Detalle |
|---|---|---|---|---|---|
| OPS-HC | Health check | PASS |  |  |  |
| FF-FF2 | Formato XLSX por el pipeline completo (SMK-3) | PASS | NO_CLASIFICADO | 20.4 |  |
| FH-FH6 | PDF de una pagina en blanco cierra en SIN_CONTENIDO_DOCUMENTO (SMK-4) | PASS | SIN_CONTENIDO_DOCUMENTO | 20.4 |  |

- Run del Test Plan: 1077050 https://sareb.visualstudio.com/AI%20DocClassExt/_testManagement/runs?runId=1077050

## Aviso

Ojo: los analyzers de CU y las migraciones EF no se deshacen (ADR-007).
