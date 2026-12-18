# Aprobaciones de la pipeline Release en `dev`: solo el responsable del producto

Fecha: 2026-12-18 · Línea: core · Work item: AB#101781 (desbloquea su verificación en DEV) · Tamaño: cambio pequeño

## Problema

La pipeline Release (842) pide las mismas cuatro validaciones manuales en `dev`, `pre` y `prod`: aprobación 1 al responsable del producto, aprobación 2 a `[sareb]\OperacionesIT`, y aprobación 3 y `Ejecutar` a `[AI DocClassExt]\Aprobadores Techedge`. Un ensayo en `dev` necesita así a tres equipos, o una rama desechable que cambie `aprobadores.yml` (como el run 80365). El run 80582 del 2026-12-18 se canceló por este motivo sin pasar de la primera aprobación.

## Decisión

En `dev`, los cuatro pasos (aprobaciones 1, 2 y 3 y `Ejecutar`) se piden a `aprobador1`. En `pre` y `prod` no cambia nada.

Descartado: generar en `dev` una sola aprobación. Obliga a rehacer las dependencias de `Foto` y deja el ensayo sin recorrer la misma cadena que PRO.

## Cambio

Solo `azure-pipelines-release.yml`. En las tareas `Aprobacion 2 de 3`, `Aprobacion 3 de 3` y `Ejecutar release`, los inputs `notifyUsers` y `approvers` pasan a elegirse en tiempo de compilación, con el mismo patrón `${{ if }}` / `${{ else }}` que ya usa `instructions` en la aprobación 1:

    ${{ if eq(parameters.targetEnvironment, 'dev') }}:
      notifyUsers: '$(aprobador1)'
      approvers: '$(aprobador1)'
    ${{ else }}:
      notifyUsers: '$(aprobador2)'
      approvers: '$(aprobador2)'

(`aprobador3` y `ejecutor` en las otras dos.)

No cambian `pipelines/templates/variables/aprobadores.yml`, `Invoke-ReleaseGuard.ps1` ni sus tests: Guard sigue exigiendo los cuatro valores, que siguen siendo los de `pre` y `prod`. Los textos de `instructions` no se tocan.

## Verificación

1. Vista previa del YAML compilado (API `runs` con `previewRun: true`, solo lectura) para `dev`, `pre` y `prod`: en `dev` los cuatro pasos llevan `$(aprobador1)`; en `pre` y `prod` el resultado es idéntico al de antes del cambio.
2. Suite Pester de `scripts/release/tests` sin regresiones.
3. Run real de la 842 contra `dev` desde la rama: las cuatro validaciones se piden al responsable del producto. Es el mismo run de la Tarea 4 de AB#101781.

## Documentación

- Técnica: `pipelines/README.md` (variables y tabla de runs de ensayo).
- Explotación: `docs/procedimientos/RELEASE_MANAGEMENT.md` (2.0, donde describe las aprobaciones) y la plantilla del runbook si lo repite.
- Funcional y arquitectura: ninguno; sin ADR (no altera ADR-007 ni ADR-008: las aprobaciones siguen siendo `ManualValidation@1` y la cadena de `pre` y `prod` es la misma).

## Riesgo

En `dev` desaparece el control de cuatro ojos. Es deliberado: `dev` es entorno de ensayo. El riesgo ya abierto en `pipelines/README.md` (los aprobadores viven en el repositorio) no cambia.
