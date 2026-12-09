# ADR-009: Tipo de despliegue DataZoneStandard para los modelos de IA de OpenAI
Fecha: 2026-12-09 · Estado: aceptada · Work Item: Feature AB#101628, PBI AB#101629 (DEV), Task AB#101634 · Session ID: sin Session ID (proyecto sin `Gobernanza: activa`; traspaso en `docs/auxiliares/temps/2026-12-09/`)

## Contexto y problema

Los deployments de Azure OpenAI de DocumentIA se crearon en su día con el tipo `GlobalStandard`. En ese tipo los datos en reposo se quedan en la geografía del recurso, pero la inferencia puede procesarse en cualquier región de Azure, también fuera de la Unión Europea. El inventario del 2026-12-09 por ARM dio el mismo patrón en los tres entornos: en la cuenta primaria `gpt-4.1-<sufijo>`, `gpt-4.1-mini-<sufijo>`, `text-embedding-3-large-<sufijo>` y `gpt-4o` en `GlobalStandard`; en la secundaria `gpt-4.1-<sufijo>`, `gpt-4.1-mini-<sufijo>` y `text-embedding-3-large-<sufijo>` en `GlobalStandard`. Ya estaban en tipos regionales `gpt-4o-mini` (`Standard`), `gpt-5-mini` y `gpt-5.6-luna` (`DataZoneStandard`).

Esos deployments no son residuales. Los analizadores de Content Understanding se configuran con `processingLocation = geography`, pero su parte generativa y de embeddings usa los deployments que fija `GET/PATCH /contentunderstanding/defaults` de cada cuenta, y esos defaults apuntan a los `gpt-4.1-*`, `gpt-4.1-mini-*` y `text-embedding-3-large-*`. El clasificador por embeddings usa `text-embedding-3-large-<sufijo>` de la cuenta primaria por la fila de `ModeloConfigs`. Las métricas de 30 días confirmaron tráfico real en `gpt-4.1-*` y en los embeddings de las seis cuentas; `gpt-4.1-mini-*` y `gpt-4o` sin peticiones.

Azure no permite cambiar el SKU de un deployment existente: hay que borrarlo y crearlo de nuevo.

## Opciones consideradas

- A. Recrear cada deployment con el **mismo nombre** y capacidad en `DataZoneStandard`, cuenta a cuenta, aceptando un corte de segundos por deployment.
- B. Crear deployments nuevos con otro nombre en `DataZoneStandard`, repuntar los defaults de Content Understanding y la fila de `ModeloConfigs`, y borrar los antiguos: sin corte, pero con cambios en BD, en los defaults de CU y en las tarifas por nombre de deployment, en los tres entornos.
- C. `Standard` regional (westeurope o swedencentral): también dentro de la UE, pero con cuota por región mucho menor y sin la redundancia de la zona de datos.

## Decisión

Se adopta A. `DataZoneStandard` pasa a ser el tipo de despliegue por defecto de los modelos de OpenAI de DocumentIA en los tres entornos. El cambio se hace con `scripts/ai/apply-deployments.ps1 -RecreateOnSkuChange`, que solo recrea cuando la única diferencia entre lo declarado y lo existente es el SKU, espera a que el borrado sea efectivo, crea con el mismo nombre y vuelve a crear el deployment original si la creación falla. `infra/ai/deployments.<env>.json` declara `DataZoneStandard` en los seis deployments; `gpt-4o`, sin uso ni fila en `ModeloConfigs`, se borra y no se declara.

Aplicado en DEV el 2026-12-09 (AB#101629): seis recreaciones de 2 a 6 segundos, defaults de Content Understanding sin cambios, smoke e2e 6/6, ningún deployment `GlobalStandard` en `srbaisrv01devdocai` ni `srbaisrv02devdocai`.

## Motivos

- La inferencia queda dentro de la zona de datos de la UE sin tocar ni analizadores, ni filas de `ModeloConfigs`, ni tarifas, ni app settings: todo referencia los deployments por nombre y los nombres se conservan.
- El corte es de segundos por deployment, en una ventana elegida, y la Function reintenta las llamadas a OpenAI; es más barato que la doble referencia temporal de la opción B en tres entornos.
- `DataZoneStandard` tiene cuota por suscripción y región holgada para lo desplegado (API `modelCapacities` del 2026-12-09 en Core Desarrollo, westeurope: 2.850 / 16.000 / 4.000 unidades libres frente a 400 / 500 / 400 necesarias para gpt-4.1, gpt-4.1-mini y text-embedding-3-large).
- Los modelos no pierden nada: un deployment es un punto de acceso a un modelo base; analizadores de CU, modelo custom de DI, centroides de embeddings y prompts no dependen del SKU.

## Consecuencias

- PRE y PRO siguen en `GlobalStandard` hasta sus PBI propios de la Feature AB#101628, con el mismo procedimiento y comprobando antes la cuota `DataZoneStandard` de cada suscripción con `modelCapacities` (la API `usages` devuelve vacío desde la red corporativa).
- `deployments.prod.json` es `observed` y el script lo rechaza: PRO se hace con un run manual del script en su suscripción o lo hace Plataforma, y después se actualiza el `observed`.
- `-RecreateOnSkuChange` es opt-in: sin el switch, un cambio de SKU sigue saliendo como `differs` y no se toca nada.
- Un deployment nuevo de OpenAI en DocumentIA se declara en `DataZoneStandard` salvo decisión contraria en otro ADR. La prevención por Azure Policy (denegar `GlobalStandard` en las suscripciones del producto) queda como petición a Plataforma, fuera de este ADR.
- `docia-agent-ai-dev` (línea agente) tiene `text-embedding-3-large` en `GlobalStandard`; lo decide la línea agente con esta referencia.

## Alternativas descartadas y por qué

- B (nombres nuevos): evita el corte pero exige cambiar los defaults de CU, la fila de embeddings y las tarifas por nombre en tres entornos, y deja una ventana con dos deployments facturables por modelo. El corte de segundos no lo justifica.
- C (`Standard` regional): cuota regional pequeña (gpt-4.1 a 10 unidades por defecto en westeurope según `locations/westeurope/models`) y sin el enrutado dentro de la zona de datos; `DataZoneStandard` cumple el objetivo con más margen.
