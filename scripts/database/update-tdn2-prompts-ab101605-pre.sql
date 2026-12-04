/* ============================================================================
   DocumentIA - Ampliacion de CatalogoTdn1.TDN2_Prompt con los TDN2 del cuadro
   de clasificacion del GDC que no aparecen en el prompt de su familia
   (AB#101605) - version para PRE

   DESTINO : srbsqlpredocai.database.windows.net / DocumentIA (solo PRE).
   ORIGEN  : mismo cambio que DEV. Es la union de update-tdn2-prompts-ab101605.sql
             (DOCN 10, SERE 82, LIPR 1, ESIN 2) y de su complemento
             update-tdn2-prompts-ab101605-complemento-sere.sql (SERE-01 y SERE-94),
             en un solo paso. Vale porque los 60 TDN2_Prompt de PRE eran
             identicos (hash) a los de DEV antes del cambio (export del 2026-12-04).
             Resultado esperado, igual que DEV tras los dos scripts:
               DOCN   852 ->  2.873   ESIN 10.062 -> 10.270
               LIPR 5.703 ->  5.825   SERE  3.301 -> 19.551
             Despues del UPDATE el hash de CatalogoTdn1 del export
             (export-config-release.ps1) debe coincidir con el de DEV.

   POR QUE : ClassificationTipologiaPromptBuilder.BuildTdn2CatalogByFamilia usa
             TDN2_Prompt tal cual como catalogo de la familia cuando tiene texto;
             el modelo solo puede devolver los TDN2 escritos en el. Contraste del
             2026-12-04 con el cuadro GDC (version publicada 19.05.2026):
               DOCN  1 de 11 mencionados -> faltan 10 (604.088 ficheros en GDC)
               SERE 10 de 94             -> faltan 84 (158.090 + SERE-01/94)
               LIPR 12 de 13             -> falta LIPR-13 (3.148)
               ESIN 98 de 100            -> faltan ESIN-AF y ESIN-AG (3.116)

   QUE HACE: anade AL FINAL de cada uno de los cuatro prompts, sin tocar el
             texto actual, una seccion con el marcador
               RESTO DEL CATALOGO (glosario GDC 19.05.2026):
             y una linea por TDN2 que falta: CODIGO | Nombre - definicion
             (hoja "Definicion TDN2" del cuadro, primera frase, tope 160 caracteres;
             LIPR-13, ESIN-AF y ESIN-AG no tienen glosario y lo indican).

   RESPALDO: antes del primer UPDATE copia las cuatro filas a
             dbo.CatalogoTdn1_TDN2Prompt_bak_20261204 (si no existe ya).
             Para revertir:
               UPDATE c SET c.TDN2_Prompt = b.TDN2_Prompt
               FROM dbo.CatalogoTdn1 c JOIN dbo.CatalogoTdn1_TDN2Prompt_bak_20261204 b ON b.Id = c.Id;

   IDEMPOTENTE: el UPDATE solo se aplica si el prompt no contiene ya el marcador;
             relanzar no duplica la seccion ni reescribe el respaldo.
   TRANSACCIONAL: los cuatro UPDATE entran o no entra ninguno.
   La cache del catalogo en la Function (IMemoryCache, 5 minutos) hace que el
             cambio se aplique solo sin reiniciar.
   @SoloSimular = 1 (por defecto) no escribe: muestra longitud actual, longitud
             resultante, numero de codigos que se anaden y si ya tiene la seccion.
             Poner 0 para ejecutar.
   El fichero esta en UTF-8 con BOM para que Management Studio lea bien las
   tildes y guiones de los literales.
============================================================================ */

SET XACT_ABORT ON;
SET NOCOUNT ON;

DECLARE @SoloSimular bit = 1;
DECLARE @ServidorEsperado sysname = N'srbsqlpredocai';

-- ---------------------------------------------------------------------------
-- 0. Guardarrail: aborta si la conexion no apunta al destino previsto
-- ---------------------------------------------------------------------------
IF @@SERVERNAME <> @ServidorEsperado OR DB_NAME() <> N'DocumentIA'
    THROW 50000, 'ABORTADO: la conexion no apunta al servidor/BD esperados (ver @ServidorEsperado).', 1;

DECLARE @Marcador nvarchar(100) = N'RESTO DEL CATÁLOGO (glosario GDC 19.05.2026):';
DECLARE @Nl nchar(2) = NCHAR(13) + NCHAR(10);

-- ---------------------------------------------------------------------------
-- 1. Secciones a anadir (generadas desde el cuadro GDC 19.05.2026)
-- ---------------------------------------------------------------------------
-- DOCN: 10 TDN2 que faltan en el prompt actual
DECLARE @SeccionDOCN nvarchar(max) = CAST(N'DOCN-02 | Acta protocolización acuerdos sociales — Documento notarial que hace relación al hecho de haber sido examinado por el notario los acuerdos sociales, acreditando su veracidad' AS nvarchar(max))
    + @Nl + N'DOCN-03 | Disposición préstamo y pólizas crédito: acta notarial — Documento notarial por el que se eleva a público la disposición de la financiación en un préstamo promotor, de acuerdo al calendario de disposiciones marcado'
    + @Nl + N'DOCN-04 | Ejecución Notarial: acta notarial — Documento notarial elaborado por notario en el que se documenta lo acaecido durante el procedimiento de ejecución de una garantía en la Notaría'
    + @Nl + N'DOCN-05 | Manifestación titularidad real: acta notarial — Documento notarial emitido por un notario en el que se acredita que el órgano de administración de la sociedad si hay personas físicas que controlen o posean >…'
    + @Nl + N'DOCN-06 | Traspaso Sareb: acta complementaria cambio titularidad — Elevación a publico, documento notarial que describe el cambio de titularidad que se efectúa en el activo'
    + @Nl + N'DOCN-07 | Fijación saldo: acta — Documento fehaciente a través del cual y de acuerdo a las condiciones marcadas por contrato se liquida el importe del saldo resultante de las operaciones deriv…'
    + @Nl + N'DOCN-08 | Poliza de credito intervenida — Operación financiera intervenida notarialmente por la que una entidad financiera otorga a la empresa el derecho a endeudarse hasta una determinada cantidad dur…'
    + @Nl + N'DOCN-09 | Requerimiento notarial depositario garantias financieras — Documento notarial enviado al depositario con la lista completa de las garantías financieras sobre las que se requiere la obtención de algún dato'
    + @Nl + N'DOCN-10 | Derecho de adquisición preferente: Requerimiento notarial — Documento notarial por el que se manifiesta la intención de ejercer un derecho de adquisción preferente'
    + @Nl + N'DOCN-11 | Testimonio del Traspaso Sareb — Testimonio de la elevación a publico del acta de traspaso, documento notarial que describe el cambio de titularidad que se efectúa en el activo';

-- SERE: 84 TDN2 que faltan en el prompt actual (82 del contraste inicial + SERE-01 y SERE-94, extremos del rango citado)
DECLARE @SeccionSERE nvarchar(max) = CAST(N'SERE-02 | Administración concursal: resolución impugnación lista bienes y obligaciones — Resolución sobre la impugnación solicitada por las partes personadas respecto a la lista de bienes y obligaciones' AS nvarchar(max))
    + @Nl + N'SERE-03 | Calificación concurso: sentencia — Documento donde se detalla la resolución emitida por un juez o un tribunal con la cual se concluye el procedimiento sobre la calificación de Concurso de Acreed…'
    + @Nl + N'SERE-04 | Convenio acreedores: auto conclusión por cumplimiento — Auto de conclusión del concurso por cumplimiento del Convenio de Acreedores'
    + @Nl + N'SERE-05 | Convenio acreedores: auto judicial aprobación — Resolución judicial con la que se aprueba la propuesta de convenio una vez estudiado el informe de la administración concursal sobre la viabilidad del mismo, o…'
    + @Nl + N'SERE-06 | Convenio acreedores: declaración judicial cumplimiento — Declaración Judicial de Cumplimiento de convenio y finalización del Concurso de Acreedores'
    + @Nl + N'SERE-07 | Convenio acreedores: oposición al convenio — Escrito de acreedor/es oponiéndose al texto del convenio de acreedores'
    + @Nl + N'SERE-08 | Convenio acreedores: resolución sobre la oposición a la aprobación — Resolución Judicial sobre la oposición al convenio de acreedores'
    + @Nl + N'SERE-09 | Convenio acreedores: sentencia sobre incumplimiento — Documento donde se detalla la resolución emitida por un juez o un tribunal con la cual se concluye el procedimiento sobre incumplimiento del convenio e acreedo…'
    + @Nl + N'SERE-11 | Desahucio: sentencia — Documento donde se detalla la resolución emitida por un juez o un tribunal con la cual se concluye el procedimiento sobre el desahucio instado por la propiedad…'
    + @Nl + N'SERE-13 | Ejecución: decreto con medidas concretas embargo, localización de bienes y, requerimiento pago — Documento por el que el juez o tribunal acuerda las medidas de embargo, localización de bienes y requerimiento de pago en un procedimiento de ejecución'
    + @Nl + N'SERE-14 | Ejecución: denegación del despacho — Documento por el que el juez o tribunal entiende que no concurren los presupuestos y requisitos legalmente exigidos para el despacho de la ejecución'
    + @Nl + N'SERE-15 | Ejecución: orden general — Documento que contiene el auto con el que el juez o tribunal acuerdan la orden general de ejecución y despacho de la misma (incluyendo la ejecución provisional)'
    + @Nl + N'SERE-16 | Ejecución: resolución mejora de embargo — Documento emitido por el juez o tribunal que contiene la extensión del embargo previamente acordado o bien el embargo de un bien ya previamente embargado o de…'
    + @Nl + N'SERE-17 | Ejecución: resolución oposición — Documento emitido por el juez o tribunal que decide sobre la oposición presentada por el demandado argumentando y justificando documentalmente el pago o cumpli…'
    + @Nl + N'SERE-18 | Ejecución: resolución vista de oposición — Documento emitido por el juez o tribunal que decide sobre lo acaecido en la vista de oposición celebrada'
    + @Nl + N'SERE-19 | Liquidación concurso: auto apertura — Auto de Apertura de la Liquidación en el ámbito del concurso de acreedores'
    + @Nl + N'SERE-20 | Liquidación concurso: auto aprobación del plan — Auto de aprobación del Plan de Liquidación presentado por la Administración Concursal'
    + @Nl + N'SERE-21 | Liquidación concurso: auto de adjudicación concursal — Auto de adjudicación de un bien o unidad productiva en el ámbito del procedimiento concursal'
    + @Nl + N'SERE-22 | Liquidación concurso: resolución y archivo de actuaciones — Resolución y archivo de actuaciones en el marco de la Fase de Liquidación del Concurso de Acreedores'
    + @Nl + N'SERE-23 | Subasta: acta — Documento de naturaleza judicial redactado por el Secretario Judicial a través del cual se deja constancia de la celebración del remate con su desarrollo e inc…'
    + @Nl + N'SERE-27 | Tercería de dominio: resolución — Resolución judicial referente a la tercería de dominio presentada por un tercero que alega poseer dominio de un bien sobre el que se ha instado la ejecución'
    + @Nl + N'SERE-28 | Usurpación: sentencia — Resolucion judiuical referente a un procedinmiento judicial de usurpación'
    + @Nl + N'SERE-29 | Recurso apelación: resolución. — Acto procesal proveniente de un tribunal por el que se resuelve un recurso'
    + @Nl + N'SERE-30 | Preconcurso: resolución — Acto procesal proveniente de un tribunal por el que se resuelve la aprobación del preconcurso'
    + @Nl + N'SERE-31 | Subasta: resolución suspensión — Documento que acredita la resolución judicial de suspensión de subasta'
    + @Nl + N'SERE-32 | Auto señalamiento — Resolución del Tribunal por la cual fija el día y hora para comparecer o realizar determinado trámite procesal, como juicio , vista, práctica prueba, subasta,…'
    + @Nl + N'SERE-33 | Subasta: documento de titularidad anterior a Sareb — Documento judicial, edicto/testimonio/… que acredita la titularidad del activo a favor de un tercero anterior a Sareb (p.e'
    + @Nl + N'SERE-35 | Decreto acordando la suspensión — Resolución judicial emitida por el letrado de la administración de justicia acordando la suspensión del procedimiento en los casos previstos en la ley'
    + @Nl + N'SERE-36 | Auto resolviendo declinatoria — Resolución del juez que decide sobre la falta de jurisdicción o competencia,'
    + @Nl + N'SERE-38 | Ejecución: Notificación diligencia de embargo — Resolución judicial por lo que se comunica el ejecutado la actuación de embargo practicada'
    + @Nl + N'SERE-39 | Subasta: Confección/Asignación de lotes — Acto procesal del letrado de la administración de justicia mediente el cual agrupa los bienes para su posterior subasta'
    + @Nl + N'SERE-40 | Subasta: Aprobación del remate — Resolución judicial (Decreto) por la que se acepta la mejor postura ofertada en la subasta, otorgando al postor preferencia en la adjudicación del bien subasta…'
    + @Nl + N'SERE-41 | Preconcurso: Providencia admitiendo la homologación de acuerdos de refinanciación — Resolución del juez por la que admite a trámite la solicitud de homologación'
    + @Nl + N'SERE-42 | Preconcurso: Auto de declaración del concurso — Resolución del juez en la que se pronuncia sobre la declaración formal del concurso'
    + @Nl + N'SERE-43 | Preconcurso: aceptación propuesta de convenio — Aceptación por parte de los acreedores de la propuesta de convenio'
    + @Nl + N'SERE-44 | Concurso: Auto aprobando o modificando el plan de liquidación — Resolución del juez por la cual aprueba o modifica el plan de liquidación presentado por la administración concursal o bien por el deudor o acreedores'
    + @Nl + N'SERE-45 | Concurso: Auto supensión parcial fase liquidación — Resolución del juez por la que suspende de manera parcial/total las operaciones de liquidación'
    + @Nl + N'SERE-46 | Concurso: Prórroga plan liquidación — Resolución del juez por la que acuerda la prórroga del plan de liquidación solicitada por la administración concursal, debido a la complejidad del concurso'
    + @Nl + N'SERE-47 | Fase común: auto apertura fase de convenio — Resolución del juez por la que da por finalizado la fase común y abriendo la fase de convenio, en el caso de que el concursado no hubiese optado previamente po…'
    + @Nl + N'SERE-48 | Administración concursal: auto aprobación de cuentas — Resolución del juez por la que aprueba la rendición de cuentas presentada por la administración concursal'
    + @Nl + N'SERE-49 | Convenio: Admisión/ inadmisión a trámite de la propuesta anticipada de convenio — Resolución judicial por la que el juez admite la propuesta de convenio al reunir los requisitos exigidos por la ley, o la inadmite por no cumplir con los requi…'
    + @Nl + N'SERE-50 | Convenio acreedores: providencia admisión a tramite — Resolución del juez por la que admite a trámite la propuesta de convenio, una vez realizado control judicial previo de temporaneidad y adecuación de la propues…'
    + @Nl + N'SERE-51 | Concurso: Auto apertura fase de liquidación — Resolución del juez por la que aprueba al apertura de la fase de liquidación solicitada bien por el deudor, los acreedores o bien de oficio por el juez'
    + @Nl + N'SERE-52 | Liquidación concurso: Auto aprobando liquidación anticipada. — Resolución del juez por la que aprueba la liquidación anticipada presentada por el deudor, acordando al apertura de la fase de liquidación'
    + @Nl + N'SERE-53 | Procedimiento abreviado: Ofrecimiento acciones — Acto procesal en virtud del cual el letrado de la administración de justicia instruye al ofendido o perjudicado por el delito de su derecho a mostrarse parte e…'
    + @Nl + N'SERE-54 | Procedimiento abreviado: Diligencia para la toma declaración de investigado / testigo — Resolución por la que el juez ordena la comparecencia del investigado o el testigo para la toma de declaración durante la tramitación de las diligencias previas'
    + @Nl + N'SERE-55 | Procedimiento abreviado Fecha señalamiento para declaración del investigado / testigo — Resolución en la que juez comunica la fecha para la comparencia del investigado o testigos en la tramitación de la diligencias previas'
    + @Nl + N'SERE-56 | Procedimiento abreviado: Auo de apertura — Resolución del juez por la que acuerda la conclusión de las diligencias previas y la continuación de la causa por los trámites del procedimiento abreviado e in…'
    + @Nl + N'SERE-57 | Procedimiento abreviado: Auto admisión /inadmisión de pruebas — Resolución del juez por la que admite o inadmite nuevas pruebas presentadas con posterioridad al escrito de calificación'
    + @Nl + N'SERE-58 | Providencia prejudicial penal — Resolución del juez en la que pone en conocimiento del ministerio fiscal un hecho con apariencia de delito o falta perseguible de oficio, por si ha lugar al ej…'
    + @Nl + N'SERE-59 | Auto Suspensión actuaciones en el caso de prejudicialidad penal — Resolución del juez en la que acuerda la suspensión del proceso civil por concurrir una serie de circustancias durante la tramitación de las cuestiones prejudi…'
    + @Nl + N'SERE-60 | Alzamiento de la suspensión en caso de prejudicialidad penal — Resolución del letrado de la administración de justicia por la que solicita el alzamiento de la suspensión declarada por el juez durante las cuestiones prejudi…'
    + @Nl + N'SERE-61 | Recurso: Admisión/ Inadmisión — Resolución judicial por la que se acepta o rechaza a trámite el recurso interpuesto'
    + @Nl + N'SERE-62 | Levantamiento del embargo — Resolución judicial por la que se acuerda el alzamiento de embargo practicado sobre los bienes por satisfacción de la deuda'
    + @Nl + N'SERE-63 | Cuenta Abogado y Procurador: Requerimiento de pago al poderdante — Acto por el cual el letrado de la administración de justicia requiere al deudor porderdante el pago de los honorarios que hubieran devengado durante el procedi…'
    + @Nl + N'SERE-64 | Decreto de inadmisión de la impugnación tasación de costas — Resolución judicial por la no se aprueban las alegaciones presentadas por las partes impugnando las costas como indebidas'
    + @Nl + N'SERE-65 | Cuenta Abogado y Procurador: Decreto de aprobación honorarios abogado — Resolución del letrado de la administración de justicia aprobando los honorarios presentados por el abogado'
    + @Nl + N'SERE-66 | Administración concursal: Auto declarando la separación del administrador — Documento que aprueba la revocación del administrador concursal'
    + @Nl + N'SERE-67 | Subasta: Auto por el cual el Juzgado declara que los ocupantes tienen derecho o no a permanecer en el inmueble (art 661 LEC) — Documento que resuelve la permanencia o no de los ocupantes no ejecutados en el inmueble objeto de la ejecución'
    + @Nl + N'SERE-68 | Medidas cautelares: Auto ordenando o denegando las medidas cautelares — Resolución de juez en la que decide de la medida cuatelar (embargo de bienes, intervención o administración, depósito…..), con el fin de asegurar la efectivida…'
    + @Nl + N'SERE-69 | Medidas cautelares: Decreto ordenando alzamiento de las medidas cautelares — Resolución judicial por la que se dejan sin efecto las medidas adoptadas por circustancias sobrevenidas'
    + @Nl + N'SERE-70 | Ejecución: Auto estimando / desestimando la ejecución provisional — Documento que aprueba o desaprueba el procedimiento para dar cumplimiento a una resolución judicial que todavia no ha ganado firmeza'
    + @Nl + N'SERE-71 | Tercería de dominio: Traslado al afectado para oposición — Resolución judicial acordando el traslado de la demanda de tercería al acreedor ejecutante para que se oponga razonadamente'
    + @Nl + N'SERE-72 | Ejecución: Diligencia de ordenación requiriendo al ejecutado para manifestar relación de bienes y derechos — Escrito solicitando al ejecutado relación de bienes de su titularidad con el fin de determinar cuales de ellos son embargables'
    + @Nl + N'SERE-73 | Cuestiones incidentales: Auto resolviendo sobre la cuestión — Resolución del juez decidiendo sobre la cuestión incidental planteada durante el procedimiento, indicando si deber considerarse de previo o especial pronunciam…'
    + @Nl + N'SERE-74 | Ejecución: Auto acordando la continuación de la ejecución — Resolución del juez que acuerda la continuación del proceso de ejecución, que se encontraba suspendido por circuntancias recogidas en la ley'
    + @Nl + N'SERE-75 | Ejecución: Decreto imponiendo multas coercitivas — Documento propio de la ejecución forzosa, impone al sujeto obligado una carga economica con el fin de posibilitar el cumplimiento de lo ordenado (ej imponer un…'
    + @Nl + N'SERE-76 | Práctica prueba- Admisión-Inadmisión — Trámite dirigido a comprobar hechos no demostrados por las partes en un proceso o aclarar las discrepancias existentes entre ellas'
    + @Nl + N'SERE-77 | Subasta: Auto resolviendo la vista de los ocupantes — Documento que decide sobre la comparecencia (intervención) de los ocupantes a fin de resolver la toma de posesión de un inmueble'
    + @Nl + N'SERE-78 | Ejecución: Suspensión ejecución — Resolución judicial por la que se acuerda suspendar temporalmente la ejecución, bien por disposición legal, bien por acuerdo entre las partes interesadas'
    + @Nl + N'SERE-79 | Medidas cautelares: Decreto designación depositario o de la administración judicial — Resolución del letrado de la administración de justicia por la que se nombre persona encargada de de guardar el bien o los términos para la constitución de la…'
    + @Nl + N'SERE-80 | Ejecución: Nombramiento de perito tasador, notificación y comparecencia. — Acto del tribunal designando y comunicando el profesional que va a valorar los bienes objeto de embargo así como su comparencia durante el procedimiento'
    + @Nl + N'SERE-81 | Ejecución: Decreto aprobando depósito del bien en poder del acreedor o 3 — Documento que acuerda el depósito del bien, en los casos en los que existe incumplimiento en las obligaciones de retención o ingreso, o lo aconsejen las circun…'
    + @Nl + N'SERE-82 | Subasta: Testimonio de decreto de aprbación del remate — Documento emitido por el letrado de la administración de justicia en el que se recoge parte de las actuacioens de un procesos, dando fe que se contenido se cor…'
    + @Nl + N'SERE-83 | Subasta: Auto resolviendo lanzamiento — Documento que decide sobre la toma de posesión de un inmueble'
    + @Nl + N'SERE-84 | Subasta: Vista para la ejecución del lanzamiento — Acto procesal con comparecencia de las partes con el fin de resolver la posesión de un inmueble'
    + @Nl + N'SERE-85 | Subasta: Suspensión lanzamiento — Documento que detiene el lanzamiento de un inmueble en un procedimiento de ejecución, cuando el mismo supone vivienda habitual y se encuentran en sItuación de…'
    + @Nl + N'SERE-86 | Ejecución: Providencia/decreto aprobación definitiva informes de valoración — Resolución del juez validando el informe pericial'
    + @Nl + N'SERE-87 | Ejecución: Resolución judicial decidiendo sobre la realización (venta) del bien — Resolución judicial validando o denegando la realización (venta) forzosa del bien embargado, bien mediante administración para pago bien mediante enajenación f…'
    + @Nl + N'SERE-88 | Ejecución: Decreto poniendo al ejecutante en posesión de los bienes — Resolución del letrado de la administración de justicia acordando la entrega de los bien hipotecado al ejecutante para su administración'
    + @Nl + N'SERE-89 | Ejecución: Decretpo/auto aprobación de daños y perjuicios — Resolución del juez o letrado de la administración de justicia aprobando la liquidación los daños y perjuicios en los casos de ejecuciones no dineraria'
    + @Nl + N'SERE-92 | Subasta: Decreto denegación remate — Documento que deniega la aprobación de remate por no cumplir los requisitos del articulo 670 LEC (la mejor postura del ejecutante era inferior al credito recla…'
    + @Nl + N'SERE-01 | Incidente concursal: resolución demanda — Resolución judicial respecto al incidente concursal incoado por alguna de las partes del procedimiento (p.e. recusación de administradores, anulación de actos…'
    + @Nl + N'SERE-94 | Resolución vista ocupantes — Resolución judicial del incidente previsto en el art. 661 y 675 LEC donde fija la situación posesoria del inmueble que ha de ser subastado';

-- LIPR: 1 TDN2 que faltan en el prompt actual
DECLARE @SeccionLIPR nvarchar(max) = CAST(N'LIPR-13 | Licencia de segunda ocupación — sin definición en el glosario' AS nvarchar(max));

-- ESIN: 2 TDN2 que faltan en el prompt actual
DECLARE @SeccionESIN nvarchar(max) = CAST(N'ESIN-AF | Adecuación: Informe de estado mensual — sin definición en el glosario' AS nvarchar(max))
    + @Nl + N'ESIN-AG | Adecuación: Infome de estado final — sin definición en el glosario';

-- ---------------------------------------------------------------------------
-- 2. Plan por familia
-- ---------------------------------------------------------------------------
DECLARE @Secciones TABLE (Codigo nvarchar(10) NOT NULL PRIMARY KEY, Seccion nvarchar(max) NOT NULL, Codigos int NOT NULL);
INSERT INTO @Secciones (Codigo, Seccion, Codigos) VALUES
    (N'DOCN', @SeccionDOCN, 10),
    (N'SERE', @SeccionSERE, 84),
    (N'LIPR', @SeccionLIPR, 1),
    (N'ESIN', @SeccionESIN, 2);

IF EXISTS (SELECT 1 FROM @Secciones s LEFT JOIN dbo.CatalogoTdn1 c ON c.Codigo = s.Codigo WHERE c.Id IS NULL OR NULLIF(LTRIM(RTRIM(c.TDN2_Prompt)), N'') IS NULL)
    THROW 50001, 'ABORTADO: alguna familia no existe en CatalogoTdn1 o tiene TDN2_Prompt vacio (la seccion solo se anade a un prompt existente).', 1;

DECLARE @Plan TABLE (Codigo nvarchar(10) NOT NULL, LenActual int NOT NULL, LenNueva int NOT NULL, Codigos int NOT NULL, YaTiene bit NOT NULL);
INSERT INTO @Plan (Codigo, LenActual, LenNueva, Codigos, YaTiene)
SELECT c.Codigo,
       LEN(c.TDN2_Prompt),
       CASE WHEN CHARINDEX(@Marcador, c.TDN2_Prompt) > 0 THEN LEN(c.TDN2_Prompt)
            ELSE LEN(c.TDN2_Prompt + @Nl + @Nl + @Marcador + @Nl + s.Seccion) END,
       s.Codigos,
       CASE WHEN CHARINDEX(@Marcador, c.TDN2_Prompt) > 0 THEN 1 ELSE 0 END
FROM @Secciones s
JOIN dbo.CatalogoTdn1 c ON c.Codigo = s.Codigo;

IF @SoloSimular = 1
BEGIN
    SELECT Codigo, LenActual, LenNueva, Codigos,
           Accion = CASE WHEN YaTiene = 1 THEN N'OMITIDA: ya tiene la seccion' ELSE N'ANADIR SECCION' END
    FROM @Plan ORDER BY Codigo;
    PRINT 'SIMULACION: no se ha escrito nada. Pon @SoloSimular = 0 para ejecutar.';
    RETURN;
END;

-- ---------------------------------------------------------------------------
-- 3. Respaldo (una sola vez) y actualizacion
-- ---------------------------------------------------------------------------
IF OBJECT_ID(N'dbo.CatalogoTdn1_TDN2Prompt_bak_20261204', N'U') IS NULL
BEGIN
    SELECT c.Id, c.Codigo, c.TDN2_Prompt, Respaldado = SYSUTCDATETIME()
    INTO dbo.CatalogoTdn1_TDN2Prompt_bak_20261204
    FROM dbo.CatalogoTdn1 c
    WHERE c.Codigo IN (SELECT Codigo FROM @Secciones);
    PRINT 'Respaldo creado: dbo.CatalogoTdn1_TDN2Prompt_bak_20261204';
END
ELSE
    PRINT 'Respaldo ya existente: dbo.CatalogoTdn1_TDN2Prompt_bak_20261204 (no se sobrescribe).';

BEGIN TRANSACTION;

UPDATE c
SET c.TDN2_Prompt = c.TDN2_Prompt + @Nl + @Nl + @Marcador + @Nl + s.Seccion
FROM dbo.CatalogoTdn1 c
JOIN @Secciones s ON s.Codigo = c.Codigo
WHERE CHARINDEX(@Marcador, c.TDN2_Prompt) = 0;

PRINT CONCAT('Prompts actualizados: ', @@ROWCOUNT);

COMMIT TRANSACTION;

SELECT c.Codigo,
       LenAntes   = p.LenActual,
       LenAhora   = LEN(c.TDN2_Prompt),
       TieneSeccion = CASE WHEN CHARINDEX(@Marcador, c.TDN2_Prompt) > 0 THEN 1 ELSE 0 END,
       Codigos    = p.Codigos
FROM dbo.CatalogoTdn1 c
JOIN @Plan p ON p.Codigo = c.Codigo
ORDER BY c.Codigo;
