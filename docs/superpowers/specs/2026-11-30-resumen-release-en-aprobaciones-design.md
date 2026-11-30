# Resumen de la release en las tres aprobaciones de la pipeline Release (diseño corto)

- Fecha: 2026-11-30
- Work item: AB#101584 (hito 3 de AB#101581)
- Estado: borrador para aprobación

## Intención

Quien aprueba en la pipeline Release (842) ve hoy solo versión, commit y rama. Los aprobadores 2 y 3
(`[sareb]\OperacionesIT` y `[AI DocClassExt]\Aprobadores Techedge`) no conocen DocumentIA por dentro y
necesitan saber qué aprueban sin abrir el repositorio: la versión, los cambios principales en lenguaje de
negocio y los pasos de configuración que el manifiesto aplicará en ese entorno.

## Objetivos, no objetivos y antiobjetivos

- Objetivo: el texto de las tres `ManualValidation@1` incluye versión, cambios principales y pasos del
  manifiesto filtrados por el entorno del run.
- Objetivo: una sola fuente por dato; los pasos salen de `release.json`, no se copian a mano.
- No objetivo: cambiar el esquema de `release.json`, el orden de las stages o el resumen posterior al run
  (`New-ReleaseResumen.ps1`).
- Antiobjetivo: que el resumen pueda decir algo distinto de lo que se despliega (otro commit, otra versión).
- Antiobjetivo: secretos o valores de app settings en el texto.

## Enfoques considerados

- A. Lo genera Guard en tiempo de ejecución (elegido por el usuario). Fichero `releases/<versión>/cambios.md`
  escrito a mano; Guard lo combina con la versión y los pasos de `release.json` y lo emite como variable de
  salida. Una fuente, ligada al commit. Riesgo: cómo pinta el panel los saltos de línea (sin verificar).
- B. Fichero de variables YAML en tiempo de compilación. Formato seguro, pero segunda fuente de verdad que
  puede desalinearse de `releases/CURRENT` y pasos copiados a mano.
- C. Texto corto y enlace a un artefacto del run. Sin límites de formato, pero obliga a hacer clic y no
  está comprobado que un usuario Stakeholder pueda abrir artefactos.

## Diseño (enfoque A)

1. Fichero nuevo `releases/<versión>/cambios.md`: de 3 a 8 viñetas `- ` en lenguaje de negocio, sin AB#
   obligatorios. Para la v1.2.0 sale de la lista del punto 1 (`docs/releases/v1.2.0.md`), condensada.
2. Script nuevo `scripts/release/New-ReleaseResumenAprobacion.ps1` (función pura, testeable con Pester):
   entrada versión, entorno, ruta del manifiesto y ruta de `cambios.md`; salida el texto:

   ```
   Que se despliega (v1.2.0 a pre):
   - <viñeta 1 de cambios.md>
   - ...
   Pasos de configuracion del manifiesto en pre:
   - ps1 scripts/migrations/gpt56-luna/aplicar-luna.ps1 -Environment pre
   - ...
   Embeddings: v5, modo hibrido (restringido hibrido)
   ```

   Solo los pasos cuyo `entornos` incluye el del run, con `<env>` sustituido. Tope de longitud (propuesta:
   2.000 caracteres); si se supera, recorta las viñetas y añade «(lista completa en docs/releases/<versión>.md)».
3. Guard llama al script y emite `resumenRelease` como variable de salida con los saltos escapados según los
   logging commands (`%0A`, `%0D`, `%3B`, `%5D`, `%AZP25`; documentación de Microsoft, «Special characters in
   values»).
4. Ausencia de `cambios.md`: en `pre` y `prod` Guard falla (no se pide aprobación de una release sin
   resumen); en `dev` (`_ensayo`) el resumen dice «sin resumen de cambios» y sigue.
5. YAML: los tres jobs `Aprobacion1..3` mapean `resumenRelease` desde
   `stageDependencies.Guard.GuardJob.outputs['guard.resumenRelease']`, igual que `releaseTag`, y lo añaden
   a `instructions` tras la línea de versión. El texto fijo de la tercera aprobación en prod se mantiene.
6. Reserva: si el run de prueba en DEV muestra los saltos mal, el script emite una sola línea con « | »
   como separador (parámetro del script, sin cambiar el YAML).

## Verificación

- Pester del script nuevo (pasos filtrados por entorno, sustitución de `<env>`, tope, `cambios.md`
  ausente por entorno, escapado) y suite completa `scripts/release/tests` en verde.
- Run de la 842 contra `dev` desde la rama, cancelado en la aprobación 1 sin tocar DEV (como el 80329),
  para ver el panel. Requiere sí explícito.

## Decisiones del implementador (marcadas como propuesta)

- Nombre del fichero (`cambios.md`) y del script; tope de 2.000 caracteres; fallo de Guard en pre y prod
  sin `cambios.md`.
