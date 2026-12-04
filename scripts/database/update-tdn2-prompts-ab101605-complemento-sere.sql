/* ============================================================================
   DocumentIA - Complemento de CatalogoTdn1.TDN2_Prompt de la familia SERE
   (AB#101605 / Task AB#101606): SERE-01 y SERE-94

   DESTINO : srbsqldevdocai.database.windows.net / DocumentIA (solo DEV).

   POR QUE : update-tdn2-prompts-ab101605.sql dio por mencionados SERE-01 y
             SERE-94 porque el prompt cita el rango "SERE-01 a SERE-94", pero
             ninguno de los dos tiene nombre ni definicion en el. Hallazgo de la
             revision final de la rama (2026-12-04). Este script anade las dos
             lineas al final del prompt de SERE, a continuacion de la seccion
             RESTO DEL CATALOGO (glosario GDC 19.05.2026).

   REQUISITO: el prompt de SERE debe contener ya esa seccion (ejecutado el
             script principal). Si no, aborta.
   IDEMPOTENTE: solo anade si el prompt no contiene ya "SERE-01 |".
   RESPALDO: el de update-tdn2-prompts-ab101605.sql (CatalogoTdn1_TDN2Prompt_bak_20261204)
             sigue valiendo para revertir ambos cambios a la vez.
   @SoloSimular = 1 (por defecto) no escribe. Poner 0 para ejecutar.
   Fichero en UTF-8 con BOM para Management Studio.
============================================================================ */

SET XACT_ABORT ON;
SET NOCOUNT ON;

DECLARE @SoloSimular bit = 1;
DECLARE @ServidorEsperado sysname = N'srbsqldevdocai';

IF @@SERVERNAME <> @ServidorEsperado OR DB_NAME() <> N'DocumentIA'
    THROW 50000, 'ABORTADO: la conexion no apunta al servidor/BD esperados (ver @ServidorEsperado).', 1;

DECLARE @Marcador nvarchar(100) = N'RESTO DEL CATÁLOGO (glosario GDC 19.05.2026):';
DECLARE @Nl nchar(2) = NCHAR(13) + NCHAR(10);
DECLARE @Seccion nvarchar(max) = CAST(N'SERE-01 | Incidente concursal: resolución demanda — Resolución judicial respecto al incidente concursal incoado por alguna de las partes del procedimiento (p.e. recusación de administradores, anulación de actos…' AS nvarchar(max))
    + @Nl + N'SERE-94 | Resolución vista ocupantes — Resolución judicial del incidente previsto en el art. 661 y 675 LEC donde fija la situación posesoria del inmueble que ha de ser subastado';

DECLARE @Actual nvarchar(max) = (SELECT TDN2_Prompt FROM dbo.CatalogoTdn1 WHERE Codigo = N'SERE');
IF @Actual IS NULL OR CHARINDEX(@Marcador, @Actual) = 0
    THROW 50001, 'ABORTADO: el prompt de SERE no contiene la seccion RESTO DEL CATALOGO; ejecuta antes update-tdn2-prompts-ab101605.sql.', 1;

DECLARE @YaTiene bit = CASE WHEN CHARINDEX(N'SERE-01 |', @Actual) > 0 THEN 1 ELSE 0 END;

IF @SoloSimular = 1
BEGIN
    SELECT Codigo = N'SERE', LenActual = LEN(@Actual),
           LenNueva = CASE WHEN @YaTiene = 1 THEN LEN(@Actual) ELSE LEN(@Actual + @Nl + @Seccion) END,
           Codigos = 2,
           Accion = CASE WHEN @YaTiene = 1 THEN N'OMITIDA: ya tiene SERE-01 y SERE-94' ELSE N'ANADIR 2 LINEAS' END;
    PRINT 'SIMULACION: no se ha escrito nada. Pon @SoloSimular = 0 para ejecutar.';
    RETURN;
END;

BEGIN TRANSACTION;

UPDATE dbo.CatalogoTdn1
SET TDN2_Prompt = TDN2_Prompt + @Nl + @Seccion
WHERE Codigo = N'SERE' AND CHARINDEX(N'SERE-01 |', TDN2_Prompt) = 0;

PRINT CONCAT('Prompts actualizados: ', @@ROWCOUNT);

COMMIT TRANSACTION;

SELECT Codigo, LenAhora = LEN(TDN2_Prompt),
       TieneSere01 = CASE WHEN CHARINDEX(N'SERE-01 |', TDN2_Prompt) > 0 THEN 1 ELSE 0 END,
       TieneSere94 = CASE WHEN CHARINDEX(N'SERE-94 |', TDN2_Prompt) > 0 THEN 1 ELSE 0 END
FROM dbo.CatalogoTdn1 WHERE Codigo = N'SERE';
