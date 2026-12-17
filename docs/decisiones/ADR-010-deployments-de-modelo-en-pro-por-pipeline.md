# ADR-010: La pipeline crea en PRO los deployments de modelo que falten
Fecha: 2026-12-10 · Estado: aceptada · Work Item: Task AB#101573 (Release v1.2.0, fases 4-5) · Session ID: sin Session ID (proyecto sin `Gobernanza: activa`)

## Contexto y problema

El ADR-001 (2026-09-24) decidió que los artefactos de IA viajan DEV → PRE → PRO por pipeline, con una excepción: «`apply-deployments.ps1` sigue fuera de PRO». Venía de la spec del 2026-09-15, que dejaba fuera de alcance cambiar recursos o deployments de PRO, porque entonces PRO era el entorno de referencia y su fichero `infra/ai/deployments.prod.json` era una foto de lo existente (`intent: observed`).

La v1.2.0 cambia el modelo de clasificación, resumen y extracción a `gpt-5.6-luna`. El deployment se añadió a `deployments.prod.json` el 2026-11-26 con una nota: «hasta que plataforma lo cree en PRO». Ese paso manual no llegó al runbook ni a ninguna puerta. En PRE la pipeline creó el deployment y la release pasó; en PRO no existía.

Hechos del 2026-12-10:

- Run 80456 de la pipeline Release (842) a prod: falla en `Verificacion`, smoke S-S3, con `HTTP 404 DeploymentNotFound` en `ExtraerActivity`; S-S2 y S-S4 fallan también. Vuelta atrás automática completa.
- `az cognitiveservices account deployment list` sobre `upe48-mm2avmdm-swedencentral`: seis deployments, ninguno `gpt-5.6-luna`.
- `apply-deployments.ps1` crea lo que falta y no hace PUT sobre un deployment existente: si difiere lo informa y no lo toca; lo no declarado lo lista y no lo borra.

## Opciones consideradas

- A. Mantener la excepción y crear a mano cada deployment nuevo de PRO antes de la release.
- B. Que la pipeline aplique también `deployments.prod.json`, que pasa a ser estado deseado.

## Decisión

Se adopta B. `apply-deployments.ps1` corre en `prod` dentro de la etapa IA, con la service connection de PRO, y `deployments.prod.json` pasa a `intent: desired`. Sustituye únicamente la consecuencia «`apply-deployments.ps1` sigue fuera de PRO» del ADR-001; el resto de aquel ADR sigue vigente.

## Motivos

- Un paso manual fuera de la pipeline ya ha tumbado una release a PRO. La pipeline es de un botón precisamente para que PRO reciba lo mismo que PRE por el mismo camino.
- El script es aditivo: no puede cambiar ni borrar un deployment que hoy da servicio.
- Un deployment nuevo no lo usa nadie hasta que la configuración de la release apunta a él.

## Consecuencias

- La identidad de despliegue de PRO crea deployments de modelo en las cuentas de IA de PRO. Necesita `Microsoft.CognitiveServices/accounts/deployments/write`; el rol Contributor sobre `SRBRGDOCSAIPROD` leído el 2026-11-27 lo incluye. No se ha vuelto a leer el 2026-12-10.
- Un deployment nuevo en PRO tiene coste y consume cuota desde que se crea. Añadir una entrada a `deployments.prod.json` es decidir ese gasto, y se revisa como tal.
- Si falta cuota, el paso falla con `InsufficientQuota` en la etapa IA, antes de desplegar código o configuración.
- La vuelta atrás de la pipeline no borra un deployment creado. Queda sin uso; retirarlo es una operación manual.
- `deployments.prod.json` deja de ser una foto: quien cambie algo a mano en PRO tiene que reflejarlo en el fichero, o el script lo informará como diferencia en cada run.
- La pipeline 832 usa el mismo template y coge el cambio.

## Alternativas descartadas y por qué

- A: es la situación que ha fallado. Depende de recordar un paso que no está en la pipeline.
- Una comprobación en `Guard` que solo avise de que falta el deployment: evita el fallo tardío, pero mantiene la creación a mano. Puede añadirse después como defensa adicional.
