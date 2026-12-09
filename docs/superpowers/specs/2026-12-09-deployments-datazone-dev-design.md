# Deployments de Azure OpenAI de DEV en DataZoneStandard (AB#101629)

Fecha: 2026-12-09. Línea: core. Diseño corto aprobado por el usuario en la sesión del 2026-12-09. Entorno: solo DEV. Feature AB#101628 (hija del Epic AB#100298), PBI AB#101629, Tasks AB#101630 a AB#101634.

## Intención

Los deployments de Azure OpenAI que usa DocumentIA están en tipo `GlobalStandard` en los tres entornos: los datos en reposo quedan en la geografía del recurso, pero Microsoft puede procesar prompts y respuestas en cualquier región donde esté el modelo. El usuario quiere que todo el procesamiento de IA se quede en la Unión Europea. Con `DataZoneStandard` sobre un recurso en un país de la UE, el procesamiento queda dentro de la UE.

Inventario del 2026-12-09 (`az cognitiveservices account deployment list`, `GET /contentunderstanding/defaults`, métricas `AzureOpenAIRequests` de 30 días):

| Cuenta | Deployment | Modelo (versión) | SKU | Capacidad | Peticiones 30 días |
|---|---|---|---|---|---|
| `srbaisrv01devdocai` | `gpt-4.1-715420` | gpt-4.1 (2025-04-14) | GlobalStandard | 150 | 69 |
| `srbaisrv01devdocai` | `gpt-4.1-mini-622960` | gpt-4.1-mini (2025-04-14) | GlobalStandard | 250 | 0 |
| `srbaisrv01devdocai` | `text-embedding-3-large-030358` | text-embedding-3-large (1) | GlobalStandard | 150 | 7.522 |
| `srbaisrv01devdocai` | `gpt-4o` | gpt-4o (2024-11-20) | GlobalStandard | 250 | 0 |
| `srbaisrv02devdocai` | `gpt-4.1-892749` | gpt-4.1 (2025-04-14) | GlobalStandard | 250 | 15 |
| `srbaisrv02devdocai` | `gpt-4.1-mini-590191` | gpt-4.1-mini (2025-04-14) | GlobalStandard | 250 | 0 |
| `srbaisrv02devdocai` | `text-embedding-3-large-010650` | text-embedding-3-large (1) | GlobalStandard | 250 | 637 |

`gpt-4o-mini` (Standard regional), `gpt-5-mini` y `gpt-5.6-luna` (DataZoneStandard) ya son regionales y no entran. El flujo real usa los GlobalStandard por dos vías: los defaults de Content Understanding de cada cuenta (`gpt-4.1`, `gpt-4.1-mini` y `text-embedding-3-large` apuntan a esos nombres; los analizadores llevan `processingLocation = geography`, pero la parte generativa la hace el deployment por defecto) y la fila del clasificador por embeddings de `ModeloConfigs` (`text-embedding-3-large-030358`). `gpt-4o` no tiene fila ni tráfico y no está declarado en `deployments.dev.json` (`unmanaged`).

Un deployment es solo un punto de acceso al modelo base con capacidad y tipo de procesamiento; no guarda ningún aprendizaje. Analizadores CU (definiciones y datos etiquetados), modelo custom de Document Intelligence, centroides del clasificador por embeddings (mismo modelo y versión producen los mismos vectores), prompts y tarifas no cambian.

## Objetivos

- Los seis deployments GlobalStandard de `srbaisrv01devdocai` y `srbaisrv02devdocai` pasan a `DataZoneStandard` con el mismo nombre, modelo, versión y capacidad.
- `gpt-4o` desaparece de `srbaisrv01devdocai`.
- `infra/ai/deployments.dev.json` y `scripts/ai/apply-deployments.ps1` siguen describiendo y reproduciendo lo desplegado: una segunda pasada en `-DryRun` deja todo en `ok`.
- DEV deja ensayado el procedimiento que PRE y PRO repetirán en sus propios PBI.

## No objetivos y antiobjetivos

- No se tocan PRE ni PRO, ni `docia-agent-ai-dev` (línea agente; su `text-embedding-3-large` GlobalStandard queda anotado para esa línea).
- No se cambian modelos, versiones ni capacidades. No se tocan los defaults de CU, `ModeloConfigs`, `TarifasIA`, analizadores, datasets ni centroides: al conservar los nombres no hace falta.
- No se añade al script un borrado genérico de deployments: `gpt-4o` se borra a mano con az CLI y queda en el README.
- Sería un fallo dejar una cuenta sin un deployment que antes existía (por ejemplo, DELETE hecho y PUT fallido por cuota sin vuelta atrás), o perder el registro de qué había antes.

## Restricciones

- `apply-deployments.ps1` hoy nunca borra ni modifica (`differs` se informa y no se toca). El SKU de un deployment no se cambia in situ: el camino documentado por Microsoft es crear el nuevo y retirar el viejo.
- La cuota `DataZoneStandard` de la suscripción Core Desarrollo no se puede leer por API desde la red corporativa (la API `locations/<loc>/usages` devuelve vacío): se comprueba en el portal de Foundry antes de ejecutar. Si el PUT falla con `InsufficientQuota`, el script recrea el GlobalStandard original con el mismo nombre y capacidad.
- Corte breve por deployment mientras se borra y se recrea: aceptado en DEV por el usuario. Orden: `-DryRun`, cuenta 02 (menos tráfico), verificación, cuenta 01.
- Las llamadas a ARM van con token e `Invoke-WebRequest`, como el resto del script. Permiso necesario: `Microsoft.CognitiveServices/accounts/deployments/write` y `delete` sobre las dos cuentas.
- Sin autoría ni menciones de modelos en scripts, commits ni documentación. Commits con `AB#101629` o la Task correspondiente. Scripts `.ps1` con BOM UTF-8 y solo ASCII en el código.

## Enfoques considerados

1. **Nombre nuevo, sin corte.** Crear `gpt-4.1`, `gpt-4.1-mini` y `text-embedding-3-large` como DataZone junto a los actuales, repuntar defaults de CU, fila de embeddings y tarifas, y borrar los GlobalStandard al final. Sin corte, pero toca cuatro piezas más y las tarifas van por nombre de deployment. Descartado por el usuario.
2. **Mismo nombre, con corte breve (elegido).** Borrar cada GlobalStandard y recrearlo con el mismo nombre como DataZone. Solo cambia el campo `sku` en `deployments.dev.json`; CU, `ModeloConfigs` y tarifas no se tocan. Corte de minutos por deployment.
3. **A mano con az CLI, sin tocar scripts.** Siete comandos y listo. Descartado: PRE y PRO repetirán el cambio y el fichero versionado debe seguir siendo la verdad; además el script ya tiene la comparación, el sondeo y la tabla de resultados.

## Decisiones de diseño

1. **`infra/ai/deployments.dev.json`.** Los seis deployments pasan a `"sku": "DataZoneStandard"` con las mismas capacidades. `contentUnderstandingDefaults` no cambia. `gpt-4o` no se declara (sigue siendo `unmanaged` hasta que se borra).
2. **`scripts/ai/apply-deployments.ps1`, switch opcional `-RecreateOnSkuChange`.** Solo actúa cuando el deployment existente difiere únicamente en `sku` (mismo modelo, versión y capacidad que el declarado). Entonces: DELETE del deployment, espera a que el GET devuelva 404, PUT con la definición declarada y sondeo del `provisioningState` hasta `Succeeded`; acción `recreated` en la tabla. Si la diferencia incluye modelo, versión o capacidad, sigue siendo `differs` aunque el switch esté activo. Sin el switch, comportamiento actual. Si el PUT falla o acaba en `failed`, el script vuelve a crear el deployment con el SKU y capacidad que tenía (vuelta atrás), lo marca `rolled-back` con el error de ARM en `Detail` y sale con código 1. `-DryRun` muestra `recreate (dry-run)` sin tocar nada.
3. **Test Pester.** `scripts/ai/tests/apply-deployments.Tests.ps1` cubre la decisión: sin switch `differs`; con switch y solo `sku` distinto, recreate; con switch y modelo o capacidad distintos, `differs`. La lógica de decisión se extrae a una función del script o de `scripts/ai/lib/` para poder probarla sin ARM, como hacen los tests existentes de `scripts/ai/tests/`.
4. **Ejecución en DEV.** Antes: cuota DataZone en el portal de Foundry; volcar a `docs/auxiliares/temps/2026-12-09/` la lista de deployments y el GET de defaults de CU de las dos cuentas. Después: `-DryRun`; `-RecreateOnSkuChange -Account srbaisrv02devdocai`; verificación; lo mismo con `srbaisrv01devdocai`; `az cognitiveservices account deployment delete` de `gpt-4o`.
5. **Verificación.** Lista de deployments sin GlobalStandard y todo `Succeeded`; GET de defaults de CU idéntico al volcado previo; una extracción real en DEV con analizador de CU y una clasificación por embeddings sin error (comprobadas en `DocumentoEjecuciones` y en las métricas `AzureOpenAIRequests` de los deployments recreados); segunda pasada `-DryRun` con todo `ok`.
6. **Documentación.** `infra/ai/README.md` (apartado «Aplicar los deployments de un entorno»: el switch y el estado de DEV) y `docs/infraestructura/INFRAESTRUCTURA_REAL_DESPLEGADA.md` (SKUs de DEV; PRE y PRO siguen en GlobalStandard hasta sus PBI). ADR: se propone en cerrado «ADR-009 tipo de despliegue DataZoneStandard para los modelos de IA en los tres entornos» y se crea solo con el sí explícito del usuario.

## Queda al constructor

Forma exacta del sondeo del DELETE (intervalo y tiempo máximo), mensajes de la tabla de resultados, nombre de la función extraída para el test, y el orden de los deployments dentro de cada cuenta.
