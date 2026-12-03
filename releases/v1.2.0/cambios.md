# v1.2.0: cambios para las aprobaciones

- Nuevo modelo de lenguaje gpt-5.6-luna para clasificar, resumir y extraer (sustituye a gpt-4o-mini antes de su retirada; en DEV desde el 20/11, ADR-004).
- Clasificador por similitud (embeddings v5) en modo híbrido junto al modelo de lenguaje (ADR-006).
- 19 tipologías nuevas de solo clasificación y alta de la configuración que faltaba frente a DEV (24 tipologías, CERJ-71 y LIPR-13; ADR-005).
- La conexión con el GDC valida el certificado contra la CA corporativa de SAREB.
- Admin con la identidad corporativa de SAREB, cuadro de costes en el menú y filtro «mes en curso».
- Retirada de 27 app settings y 4 secretos heredados sin efecto (no cambia el comportamiento).
- Primera release desplegada con la pipeline Release: foto previa y vuelta atrás automática si algo falla.
