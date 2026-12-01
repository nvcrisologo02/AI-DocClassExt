# Fase «Ejecutar» en la pipeline Release (842): diseño corto

Fecha: 2026-12-01 · Work item: Task AB#101584 (hito 3, PBI AB#101581) · Línea: core · Tamaño: cambio pequeño

## Intención

Las tres aprobaciones actuales (responsable del producto, OperacionesIT y Techedge) significan «la release es correcta». Hoy, en cuanto se concede la tercera, la pipeline arranca la ventana: pone el entorno en mantenimiento, hace la foto y despliega. El responsable del producto quiere separar el visto bueno del momento de lanzarla: tras las tres aprobaciones, la release queda aprobada y en espera, y Techedge la lanza dentro de la ventana acordada con una cuarta parada llamada «Ejecutar».

## Objetivos

- Añadir una stage `Ejecutar` después de `Aprobacion` y antes de `Foto`, con una sola validación manual que concede Techedge.
- Hasta que se concede Ejecutar, el entorno no se toca: ni mantenimiento, ni foto, ni despliegue.
- Los textos dejan claro que la aprobación 3 es un visto bueno que todavía no lanza nada, y que Ejecutar significa «lanzar ahora».

## Fuera de alcance

- No se cambia el mecanismo (ADR-008, opción A): los checks de los environments siguen sin usarse.
- No se añade programación horaria ni ventana automática: Techedge pulsa a mano.
- No se cambian los aprobadores 1 a 3.

## Lo que haría fallar el cambio aunque funcione

- Que la aprobación 3 y Ejecutar se confundan: el mismo grupo las ve casi iguales.
- Que algo escriba en el entorno antes de Ejecutar.

## Enfoques

- A (elegido por el usuario): stage propia `Ejecutar`, con un job agentless y `ManualValidation@1`, entre `Aprobacion` y `Foto`. Se ve como una fase aparte en la vista del run y no ocupa agente mientras espera.
- B: un cuarto job dentro de la stage `Aprobacion`. Descartado porque en la vista del run se confundiría con una aprobación más.
- C: checks de environment para la ejecución. Descartado por los mismos motivos que la opción B del ADR-008.

## Decisiones

- Del usuario: la fase se llama «Ejecutar», la lanza Techedge y su único cometido es dejar la release aprobada y pendiente hasta la ventana. Los plazos de las aprobaciones y de la ventana caben en el margen técnico (máximo de 30 días de `ManualValidation`).
- Mías (revisables):
  - Nueva variable `ejecutor` en `aprobadores.yml`, con valor `'[AI DocClassExt]\Aprobadores Techedge'`, separada de `aprobador3` para poder cambiar una sin la otra. Guard la exige no vacía.
  - Mismo plazo que las aprobaciones (7 días, `onTimeout: reject`): si nadie pulsa, el run acaba en rojo sin haber tocado nada.
  - Misma condición de stage que `Aprobacion` (`yaAplicada = false`). `Foto` depende de `Ejecutar` y de `Build`, y ya no de `Aprobacion`.
  - El texto de Ejecutar dice: «No es una aprobación: al concederla la release arranca ya (mantenimiento, foto y despliegue). Pulsar solo dentro de la ventana acordada. Rechazar cancela la release sin tocar el entorno.» El de la aprobación 3 añade: «Aprobar no lanza la release: queda pendiente de Ejecutar».
  - En `dev` también se pide Ejecutar, para ensayar la mecánica (como las aprobaciones en el ADR-008).
  - El resumen final (`Fin`) recoge el resultado de Ejecutar como una fila más.
  - Documentación: nota posterior en ADR-008 (sin reescribir el bloque), `pipelines/README.md`, `RELEASE_MANAGEMENT.md`, `releases/README.md`, `docs/releases/v1.2.0/release.md` y la guía de aprobadores. Sin ADR nuevo: es el mismo mecanismo.

## Verificación

Pester de Guard en verde, preview de la 842 para dev/pre/prod con la stage `Ejecutar` entre `Aprobacion` y `Foto`, y un ensayo en dev (lo lanza el usuario) que se cancela en Ejecutar sin que `Foto` arranque.

## Integración

Rama `feature/101584-fase-ejecutar` desde `develop`. Merge a `develop` y a `release/v1.2.0` solo con sí explícito, antes de relanzar la v1.2.0 a pre desde `release/v1.2.0`.
