# Resumen del run de la release

- Entorno: prod
- Version: v1.2.0
- Commit: c183a3e30688adc617e0409f9378cb3c709ba93a
- Build: 80465
- Resultado: Rojo
- Hora UTC: 2026-12-16 19:41:52
- Vuelta atras: completa

## Stages

| Stage | Resultado |
|---|---|
| Guard | Succeeded |
| Foto | Succeeded |
| FotoCodigo | Succeeded |
| Migraciones | Succeeded |
| IA | Succeeded |
| Codigo | Succeeded |
| Configuracion | Failed |
| Configuracion: Reinicio | Skipped |
| Verificacion | Skipped |
| Verificacion: Smoke | Skipped |
| VueltaAtras: Restaurar BD y settings | Succeeded |
| VueltaAtras: Revertir Functions | Succeeded |
| VueltaAtras: Revertir Admin | Succeeded |
| VueltaAtras: Revertir AssetResolver | Succeeded |
| VueltaAtras: Registro e ingesta | Succeeded |
| VueltaAtras: Reinicio | Succeeded |
| Altas | Skipped |
| Altas: Reinicio | Skipped |

## Copias de BD

| Tabla | Copia | Filas |
|---|---|---|
| CatalogoTdn1 | CatalogoTdn1__rel_80465 | 60 |
| CatalogoTdn2 | CatalogoTdn2__rel_80465 | 1188 |
| Tipologias | Tipologias__rel_80465 | 239 |
| ModeloConfigs | ModeloConfigs__rel_80465 | 29 |
| PromptTemplates | PromptTemplates__rel_80465 | 8 |

## Restauracion de BD

Estado: Revertido (BD restaurada desde las copias).

| Tabla | Actualizadas | Insertadas | Borradas |
|---|---|---|---|
| CatalogoTdn1 | 0 | 0 | 0 |
| CatalogoTdn2 | 0 | 0 | 0 |
| Tipologias | 0 | 0 | 0 |
| ModeloConfigs | 1 | 0 | 2 |
| PromptTemplates | 0 | 0 | 0 |

## App settings

Foto previa de 7 settings (5 con valor a reponer, 2 ausentes antes, que la vuelta atras borraria). Los valores no se publican.
Nombres: AI__Resources__cu_primary__Endpoint, AI__Resources__cu_secondary__Endpoint, AI__Resources__di__Endpoint, AI__Resources__openai_primary__Endpoint, AzureWebJobs.IngestDocument.Disabled, GDC__BypassSslValidation, PromptDefaults__ModelKey
La vuelta atras repuso la foto de settings (job de restauracion: Succeeded).

## Codigo

| App | Zip | Bytes | SHA256 |
|---|---|---|---|
| srbappprodocai | functions.zip | 25163960 | 189eadeb98b7726f8a836e1df0f5e294ebe6a3a96826e8e8bea2ea3fa70903e8 |
| srbwebadminprodocai | admin.zip | 12722034 | 1a4be992a85f8e2592657070d624ebe339fbb2c9f3eda062c1e05dd848e1b587 |
| srbwebpluginassetresolver | assetresolver.zip | 8982929 | cd96220c9fea11e5284e67ed88b672dd38de45eb2b5ee584cd4b0eb4d3d042e4 |

- Functions: redesplegado desde la foto (Succeeded).
- Admin: redesplegado desde la foto (Succeeded).
- AssetResolver: redesplegado desde la foto (Succeeded).

## Pasos del manifiesto

sin datos

## Altas de configuracion

sin datos

## Diff de configuracion

sin datos

## Smoke

sin datos

## Aviso

Ojo: los analyzers de CU y las migraciones EF no se deshacen (ADR-007).
