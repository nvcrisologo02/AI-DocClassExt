# Borrado de respaldos antiguos de BD en la pipeline Release (diseño corto)

- Fecha: 2026-12-18
- Línea: core
- Tamaño: cambio pequeño
- Work item: AB#101781 (PBI, bajo AB#100005)
- Estado: aprobado por el usuario el 2026-12-18

## Intención

Las releases dejan en la base de datos de cada entorno tablas de respaldo que hoy se borran a mano días después (paso 5.6 de `docs/procedimientos/RELEASE_MANAGEMENT.md`). Ese borrado obliga a intervenir sobre PRO con la release ya cerrada. El objetivo es que no haga falta: la propia pipeline Release (842) borra los respaldos antiguos cuando una release termina en verde.

El motivo no es el espacio. Las copias son cinco tablas de configuración; en el run de PRO de la v1.2.0 sumaban 1.524 filas.

## Objetivos

- Tras una release en verde no queda ninguna tarea manual de borrado de tablas de respaldo en ese entorno.
- El borrado nunca puede afectar al despliegue ni a la vuelta atrás de la release en curso.
- Queda evidencia de qué se ha borrado en cada run.

## Fuera de alcance

- `DocumentIA-prerel-<fecha>` (copia completa de la BD del camino manual, paso 4.1): sigue siendo manual. Borrar una base de datos entera desde la pipeline es otro nivel de riesgo.
- Cambiar cómo se crean las copias o los scripts que las crean.
- Una pipeline programada de limpieza.

## Lo que no debe pasar

- Borrar una tabla que no sea un respaldo (cualquier tabla de la aplicación).
- Borrar las copias del run en curso o de un intento reciente de la misma release.
- Que un fallo del borrado deje la release en rojo o la ingesta pausada.

## Enfoques considerados

| Enfoque | A favor | En contra |
|---|---|---|
| A. Al final, solo con la release en verde (**elegido**) | No añade nada a la ventana con la ingesta pausada; un fallo del borrado no afecta al despliegue | Si la release falla, no se limpia hasta la siguiente |
| B. En la stage Foto, tras la foto nueva | Todo lo de las copias en un sitio | Alarga la ventana de mantenimiento; un fallo podría tumbar la Foto |
| C. Pipeline programada semanal | Borra a los 7 días reales | O pide aprobación en PRO (vuelve la intervención) o borra en PRO sin supervisión |

Elegido A por el usuario el 2026-12-18. También decidió incluir las copias `__bak_<fecha>` que dejan los scripts lanzados a mano.

## Diseño

### Dónde corre

Stage `Fin` de `azure-pipelines-release.yml`, que ya tiene `condition: succeeded()` (solo con todo en verde). El paso nuevo va después de `Set-ReleaseIngesta.ps1 -Estado Activa` y de `Register-ReleaseCierre`, y antes de reunir las evidencias, para que su salida entre en el artefacto final. Lleva `continueOnError: true`: si falla, el run queda con avisos, no en rojo.

Aplica a los tres entornos (dev, pre y prod).

### Script nuevo: `scripts/release/Remove-ReleaseRespaldosAntiguos.ps1`

Parámetros: `-Server`, `-Database`, `-BuildId` (run en curso), `-OutDir`, `-DiasRetencion` (7 por defecto), `-Simular` (lista sin borrar).

Una tabla de `dbo` se borra solo si cumple las cuatro condiciones:

1. Su nombre encaja entero con uno de estos patrones:
   - `<Tabla>__rel_<dígitos>` (stage Foto).
   - `<Tabla>__bak_configseed_build<dígitos>` (altas de configuración).
   - `<Tabla>__bak_<yyyyMMdd>_<HHmmss>` o `<Tabla>__bak_<yyyyMMdd>_<HHmmssfff>` (scripts lanzados a mano).
2. `<Tabla>` (lo que va antes de `__`) existe como tabla en `dbo`.
3. Su fecha de creación (`sys.tables.create_date`) es anterior a ahora menos `DiasRetencion` días.
4. Su sufijo no es el `BuildId` del run en curso.

La lista de candidatas se obtiene con una consulta a `sys.tables`; el filtro por patrón se aplica en PowerShell con expresiones regulares ancladas, no con `LIKE`. Cada tabla se borra con su propio `DROP TABLE`; si una falla, se anota y se sigue con las demás.

Salida: `respaldos-borrados.json` en `OutDir` con, por tabla, nombre, fecha de creación, filas y resultado (`borrada`, `simulada` o `error` con el mensaje). Código 0 si todo fue bien o no había nada que borrar; 2 si falló algún borrado o una validación.

### Permisos

El usuario SQL de la service connection de los tres entornos es miembro de `db_ddladmin` según `scripts/database/grant-pipeline-sql-user.sql`, y ya crea las copias `__rel`. `DROP TABLE` entra en ese rol; no hay permisos nuevos que pedir. Se confirma con el primer run en DEV.

### Pruebas

- Pester en `scripts/release/tests/`: la selección de tablas a borrar como función pura (patrones, tabla base inexistente, antigüedad en el límite, exclusión del run en curso, nombres parecidos que no deben encajar como `Tipologias__bak_manual` o `Documentos__rel_abc`) y el modo `-Simular`.
- Ejecución real: un run de la 842 contra DEV, que tiene copias antiguas, comprobando el JSON y que las tablas ya no existen.

### Documentación

- `docs/procedimientos/RELEASE_MANAGEMENT.md`: tabla de stages de 2.0 (stage Fin) y paso 5.6, que deja de pedir el borrado manual de tablas y conserva el de `DocumentIA-prerel`.
- `docs/releases/_plantilla/runbook.md` y `scripts/docs/generar-plantilla-runbook.sh`: misma corrección del 5.6.
- `docs/procedimientos/PERMISOS_SPN_RELEASE.md`: mención de que `db_ddladmin` se usa también para el borrado.

## Decisiones propias (corregibles)

- Retención de 7 días por defecto, la misma que fija hoy el runbook.
- El paso va en `Fin` y no en `Verificacion`: `Fin` ya es la stage que solo corre en verde.
- Sin parámetro nuevo en la pipeline: la retención es un valor por defecto del script. Si hace falta cambiarla por entorno, se añade después.
- `-Simular` no se enlaza al `dryRun` de la pipeline; sirve para lanzarlo a mano y para las pruebas.

## Consecuencias

- Las copias viven hasta la siguiente release en verde del entorno, no 7 días exactos.
- Las `ModeloConfigs__bak_<fecha>` pueden guardar keys antiguas; con este cambio también se borran, pero en la siguiente release, no antes.
- La limpieza de PRO prevista para el 2026-12-23 (v1.2.0) puede hacerse a mano como estaba previsto o dejarse a la siguiente release por la pipeline: lo decide el usuario.

## Lo que queda al constructor

Nombre exacto de la función pura y su ubicación (`ReleaseCommon.psm1` o el propio script), formato del texto de log y forma de marcar el aviso en el resumen de la release.
