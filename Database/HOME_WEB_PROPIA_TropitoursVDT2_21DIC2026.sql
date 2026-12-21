/* =============================================================================
   CAMBIO 153 · CADA WEB CON SUS PROPIAS SECCIONES Y SUS PROPIOS SLIDES (21/12/2026)
   -----------------------------------------------------------------------------
   Base de datos: TropitoursVDT2 (desarrollo). Ramas: BackEurovip feature/multiweb-cargas · EuroVip feature/grupovdt-web.
   Requisito: HOME_POR_WEB_TropitoursVDT2_21DIC2026.sql (CAMBIO 152) ya corrido.
   Se puede correr varias veces (idempotente). La Home general (la de EuroVIP) NO cambia.

   En palabras sencillas (pedido de la usuaria: «lo que vea en la HOME debe ser de esa web en específico: cada contenedor
   y slider debe pertenecer a una web, y al seleccionar la web eso es lo que uno va a ver»):
   - Antes (CAMBIO 152) las webs compartían las secciones y los slides de la Home general y solo guardaban su orden y si
     se veían. Ahora cada web con Home propia tiene SUS secciones y SUS slides: filas propias en Eurovip.contenedores y
     Eurovip.carrusel con su id_web. Lo de la Home general (id_web vacío) es de EuroVIP.
   - Este script copia, para cada web con Home propia, las secciones y los slides (web, tablet y móvil, con sus precios
     «desde») de la Home general, respetando el orden y lo encendido que ya se había elegido en esa web.
   - contenedores.id_contenedor_origen / carrusel.id_carrusel_origen: de qué sección o slide de la Home general salió la copia.
     Sirve para que una tarjeta (oferta) que en la Home general va en «OFERTAS» vaya en la sección «OFERTAS» de cada web
     mientras esa web no la mueva.
   - Las tarjetas (Eurovip.inicio) siguen siendo las mismas ofertas para todas; cada web decide en cuál de SUS secciones
     va cada una, en qué orden y si se ve (Eurovip.home_web_tarjeta, como antes).
   - Las copias de un slide usan el mismo archivo de imagen. Si en una web (o en EuroVIP) se reemplaza la imagen,
     BackOffice le pone a ese slide un archivo propio, así las demás webs no cambian.
   - Eurovip.home_web_seccion y Eurovip.home_web_slide dejan de usarse (se conservan con lo que tenían).

   Para quitarlo (solo si se descarta la rama): borrar las filas con id_web de contenedores y carrusel (y sus precios en
   carrusel_destino), volver a crear las funciones y el procedimiento del CAMBIO 152 y DROP de las dos columnas _origen.
   ============================================================================= */
SET XACT_ABORT ON;
GO

IF OBJECT_ID('Eurovip.home_web', 'U') IS NULL OR OBJECT_ID('Eurovip.fnHomeWebTarjetas') IS NULL
    THROW 50549, N'Falta HOME_POR_WEB (CAMBIO 152). Córrelo primero.', 1;
GO

-- 1) De qué sección / slide de la Home general salió cada copia -----------------------------------------------
IF COL_LENGTH('Eurovip.contenedores', 'id_contenedor_origen') IS NULL
    ALTER TABLE Eurovip.contenedores ADD id_contenedor_origen int NULL;
GO
IF COL_LENGTH('Eurovip.carrusel', 'id_carrusel_origen') IS NULL
    ALTER TABLE Eurovip.carrusel ADD id_carrusel_origen int NULL;
GO

-- 2) Secciones propias de cada web (copia de las de la Home general, con el orden y lo visible que ya tenía esa web) --
BEGIN TRAN;
-- las secciones que ya eran propias de una web toman su orden y su estado de home_web_seccion
UPDATE c SET c.posicion = s.posicion, c.estado = s.estado
  FROM Eurovip.contenedores c
  JOIN Eurovip.home_web_seccion s ON s.id_web = c.id_web AND s.id_contenedor = c.id_contenedor;

INSERT INTO Eurovip.contenedores (nombre, posicion, estado, id_idioma, prioridad, id_web, id_contenedor_origen)
SELECT g.nombre, ISNULL(s.posicion, g.posicion),
       CASE WHEN s.id_web IS NULL THEN CAST(0 AS bit) ELSE s.estado END,   -- sección que esa web no tenía: copiada pero oculta
       g.id_idioma, g.prioridad, hw.id_web, g.id_contenedor
  FROM Eurovip.home_web hw
 CROSS JOIN Eurovip.contenedores g
  LEFT JOIN Eurovip.home_web_seccion s ON s.id_web = hw.id_web AND s.id_contenedor = g.id_contenedor
 WHERE g.id_web IS NULL
   AND NOT EXISTS (SELECT 1 FROM Eurovip.contenedores x WHERE x.id_web = hw.id_web AND x.id_contenedor_origen = g.id_contenedor)
 ORDER BY hw.id_web, g.id_contenedor;

-- las tarjetas que la web ya había movido a una sección de la Home general pasan a su copia
UPDATE t SET t.id_contenedor = c.id_contenedor
  FROM Eurovip.home_web_tarjeta t
  JOIN Eurovip.contenedores c ON c.id_web = t.id_web AND c.id_contenedor_origen = t.id_contenedor
 WHERE t.id_contenedor > 0;
COMMIT;
GO

-- 3) Slides propios de cada web (web, tablet y móvil seguidos, como los crea BackOffice) con sus precios «desde» -------
BEGIN TRAN;
-- los slides que ya eran propios de una web toman su orden y si están encendidos de home_web_slide
UPDATE c SET c.orden = s.orden, c.activo = s.activo
  FROM Eurovip.carrusel c
  JOIN Eurovip.home_web_slide s ON s.id_web = c.id_web AND s.id_carrusel = c.id_carrusel;

DECLARE @nuevos TABLE (id_carrusel int);
INSERT INTO Eurovip.carrusel (id_idioma, orden, orientacion, ruta, activo, url, formato, inicio_programado, fin_programado, id_web, id_carrusel_origen)
OUTPUT inserted.id_carrusel INTO @nuevos
SELECT v.id_idioma,
       CASE WHEN v.id_carrusel = g.id_carrusel THEN ISNULL(s.orden, g.orden) ELSE v.orden END,
       v.orientacion, v.ruta,
       CASE WHEN v.id_carrusel = g.id_carrusel THEN ISNULL(s.activo, CAST(0 AS bit)) ELSE v.activo END,
       v.url, v.formato, v.inicio_programado, v.fin_programado, hw.id_web, v.id_carrusel
  FROM Eurovip.home_web hw
 CROSS JOIN Eurovip.carrusel g
  LEFT JOIN Eurovip.home_web_slide s ON s.id_web = hw.id_web AND s.id_carrusel = g.id_carrusel
  JOIN Eurovip.carrusel v ON v.id_web IS NULL AND v.id_idioma = g.id_idioma
                         AND (v.id_carrusel = g.id_carrusel OR (v.ruta = g.ruta AND v.formato IN ('2', '3')))
 WHERE g.id_web IS NULL AND ISNULL(g.formato, '1') = '1'
   AND NOT EXISTS (SELECT 1 FROM Eurovip.carrusel x WHERE x.id_web = hw.id_web AND x.id_carrusel_origen = g.id_carrusel)
 ORDER BY hw.id_web, g.id_carrusel, CASE WHEN v.id_carrusel = g.id_carrusel THEN 0 ELSE 1 END, v.formato, v.id_carrusel;

INSERT INTO Eurovip.carrusel_destino (id_carrusel, origen, destino, precio, id_campanya, regimen)
SELECT c.id_carrusel, d.origen, d.destino, d.precio, d.id_campanya, d.regimen
  FROM @nuevos n
  JOIN Eurovip.carrusel c ON c.id_carrusel = n.id_carrusel
  JOIN Eurovip.carrusel_destino d ON d.id_carrusel = c.id_carrusel_origen
 ORDER BY c.id_carrusel, d.id;
COMMIT;
GO

-- 4) Secciones de la Home de una web: las suyas si tiene Home propia; si no, las de la Home general --------------------
CREATE OR ALTER FUNCTION Eurovip.fnHomeWebSecciones (@IdWeb int)
RETURNS TABLE
AS RETURN
SELECT c.id_contenedor, c.nombre, c.prioridad, c.id_web AS id_web_propia, c.id_idioma, c.posicion, CAST(c.estado AS bit) AS estado
  FROM Eurovip.contenedores c
 CROSS JOIN (SELECT CASE WHEN @IdWeb IS NOT NULL AND EXISTS (SELECT 1 FROM Eurovip.home_web hw WHERE hw.id_web = @IdWeb)
                         THEN 1 ELSE 0 END AS propia) p
 WHERE (p.propia = 1 AND c.id_web = @IdWeb)
    OR (p.propia = 0 AND c.id_web IS NULL);
GO

-- 5) Tarjetas de la Home de una web (igual que el CAMBIO 152; la sección por defecto es la copia de la de la Home general) --
CREATE OR ALTER FUNCTION Eurovip.fnHomeWebTarjetas (@IdWeb int, @Mercado char(2), @Idioma char(2))
RETURNS TABLE
AS RETURN
WITH b AS (
    SELECT i.id, i.id_servicio, i.tipo_servicio, i.id_campanya, i.id_moneda, i.id_pais_origen, i.origen, i.id_destino,
           i.id_idioma, i.notas, i.id_contenedor, i.posicion_destino, i.peso, i.estado, i.precioWeb,
           k.clave, k.clave_hash,
           CAST(CASE WHEN i.tipo_servicio IN ('OFERTA', 'PAQUETES', 'COMBINADO', 'CIRCUITO') AND i.id_servicio > 0 THEN 1 ELSE 0 END AS bit) AS es_srv,
           CAST(CASE WHEN @IdWeb IS NULL AND @Mercado IS NULL THEN 1
                     WHEN i.tipo_servicio IN ('OFERTA', 'PAQUETES', 'COMBINADO', 'CIRCUITO') AND i.id_servicio > 0
                          THEN (SELECT TOP (1) v.visible FROM Eurovip.fnPortalCargaVisible('SRV', i.id_servicio, @Mercado, @IdWeb) v)
                     WHEN i.tipo_servicio = 'HOTEL'
                          THEN (SELECT TOP (1) v.visible FROM Eurovip.fnPortalCargaVisible('HOT', i.id_servicio, @Mercado, @IdWeb) v)
                     ELSE 1 END AS bit) AS la_ve,
           CAST(CASE WHEN @IdWeb IS NOT NULL AND EXISTS (SELECT 1 FROM Eurovip.home_web hw WHERE hw.id_web = @IdWeb) THEN 1 ELSE 0 END AS bit) AS propia
      FROM Eurovip.inicio i
     CROSS APPLY Eurovip.fnInicioClave(i.tipo_servicio, i.id_servicio, i.id_campanya, i.id_moneda, i.id_pais_origen,
                                       i.origen, i.id_destino, i.notas, i.id_contenedor) k
     WHERE i.id_idioma = @Idioma
)
SELECT b.id AS id_inicio, b.clave,
       COALESCE(CASE WHEN b.la_ve = 1 THEN b.id_servicio END, r.id_servicio) AS id_servicio_web,
       COALESCE(CASE WHEN b.la_ve = 1 THEN b.precioWeb END, r.precioWeb)     AS precio_web,
       CAST(CASE WHEN b.la_ve = 1 OR r.id_servicio IS NOT NULL THEN 1 ELSE 0 END AS bit) AS visible,
       CAST(CASE WHEN b.la_ve = 0 AND r.id_servicio IS NOT NULL THEN 1 ELSE 0 END AS bit) AS cambiada,   -- enlaza otra oferta (la de esa web)
       CASE WHEN b.propia = 1 THEN COALESCE(t.id_contenedor, m.id_contenedor) ELSE b.id_contenedor END AS id_contenedor_web,
       COALESCE(CASE WHEN b.propia = 1 THEN t.posicion END, b.posicion_destino)    AS posicion_web,
       NULLIF(COALESCE(CASE WHEN b.propia = 1 THEN t.peso END, b.peso), 0)         AS peso_web,
       CAST(COALESCE(CASE WHEN b.propia = 1 THEN t.estado END, b.estado, 1) AS bit) AS estado_web,
       CAST(CASE WHEN b.propia = 1 AND t.id_web IS NOT NULL THEN 1 ELSE 0 END AS bit) AS con_cambios_web
  FROM b
  LEFT JOIN Eurovip.home_web_tarjeta t ON t.id_web = @IdWeb AND t.clave_hash = b.clave_hash
 OUTER APPLY (SELECT TOP (1) x.id_contenedor FROM Eurovip.contenedores x
               WHERE b.propia = 1 AND x.id_web = @IdWeb AND x.id_contenedor_origen = b.id_contenedor
               ORDER BY x.id_contenedor) m
 OUTER APPLY (SELECT f.id_servicio, f.precioWeb
                FROM Eurovip.fnInicioServicioWeb(b.tipo_servicio, b.id_campanya, b.id_destino, b.id_idioma, b.id_moneda,
                                                 b.origen, b.id_pais_origen,
                                                 CASE WHEN b.notas = 'GRUPO' THEN b.id_contenedor END, @Mercado, @IdWeb) f
               WHERE b.es_srv = 1 AND b.la_ve = 0) r;
GO

-- 6) Slides de la Home de una web: los suyos si tiene Home propia; si no, los de la Home general ---------------------------
CREATE OR ALTER FUNCTION Eurovip.fnHomeWebSlides (@IdWeb int, @Idioma char(2), @Formato varchar(50))
RETURNS TABLE
AS RETURN
SELECT c.id_carrusel, c.orden, CAST(c.activo AS bit) AS activo, CAST(c.activo AS bit) AS encendido
  FROM Eurovip.carrusel c
 CROSS JOIN (SELECT CASE WHEN @IdWeb IS NOT NULL AND EXISTS (SELECT 1 FROM Eurovip.home_web hw WHERE hw.id_web = @IdWeb)
                         THEN 1 ELSE 0 END AS propia) p
 WHERE c.id_idioma = @Idioma AND c.formato = @Formato
   AND ((p.propia = 1 AND c.id_web = @IdWeb) OR (p.propia = 0 AND c.id_web IS NULL));
GO

-- 7) Web pública: carrusel (misma salida; las versiones tableta y móvil son las de la misma web que el slide) ---------------
/* SPEC-005 REQ-005-01/08 (ver historial en EuroVip/db/tropitoursvdt/procedimientos).
   CAMBIO 152 (21/12/2026): @Mercado y @IdWeb opcionales al final. CAMBIO 153: cada web tiene sus propios slides
   (carrusel.id_web); las versiones tableta y móvil (formatos 2 y 3, a 2 ids o menos) se emparejan con los slides elegidos
   de la misma web. */
CREATE OR ALTER PROCEDURE Eurovip.spPortalListarCarrusel
    @Idioma  char(2),
    @Formato varchar(50) = '1',
    @Mercado char(2)     = NULL,
    @IdWeb   int         = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET @Idioma = CASE WHEN EXISTS (SELECT 1 FROM Eurovip.carrusel WHERE id_idioma = @Idioma AND activo = 1) THEN @Idioma ELSE 'ES' END;

    DECLARE @sel TABLE (id_carrusel smallint PRIMARY KEY, orden smallint);
    INSERT INTO @sel (id_carrusel, orden)
    SELECT s.id_carrusel, s.orden FROM Eurovip.fnHomeWebSlides(@IdWeb, @Idioma, @Formato) s WHERE s.activo = 1;

    SELECT c.id_carrusel, s.orden, RTRIM(c.orientacion) AS orientacion, c.ruta, c.url,
           d.origen, d.destino, d.regimen, d.precio, d.id_campanya
      FROM @sel s
      JOIN Eurovip.carrusel c ON c.id_carrusel = s.id_carrusel
      LEFT JOIN Eurovip.carrusel_destino d ON d.id_carrusel = c.id_carrusel
     ORDER BY s.orden, c.id_carrusel, d.id;

    SELECT v.id_carrusel, v.orden, RTRIM(v.formato) AS formato, v.ruta, v.activo
      FROM Eurovip.carrusel v
     WHERE v.id_idioma = @Idioma
       AND v.formato IN ('2', '3')
       AND EXISTS (SELECT 1 FROM @sel s JOIN Eurovip.carrusel c1 ON c1.id_carrusel = s.id_carrusel
                    WHERE v.id_carrusel BETWEEN s.id_carrusel - 2 AND s.id_carrusel + 2
                      AND ISNULL(v.id_web, 0) = ISNULL(c1.id_web, 0))
     ORDER BY v.id_carrusel;
END
GO

-- 8) Comprobación (solo lee): secciones y slides de cada web --------------------------------------------------------------
SELECT ISNULL(w.nombre, N'EuroVIP · Home general') AS web,
       (SELECT COUNT(*) FROM Eurovip.contenedores c WHERE ISNULL(c.id_web, 0) = ISNULL(w.id_web, 0) AND UPPER(c.id_idioma) = 'ES') AS secciones_es,
       (SELECT COUNT(*) FROM Eurovip.carrusel c WHERE ISNULL(c.id_web, 0) = ISNULL(w.id_web, 0) AND ISNULL(c.formato, '1') = '1') AS slides,
       (SELECT COUNT(*) FROM Eurovip.carrusel c WHERE ISNULL(c.id_web, 0) = ISNULL(w.id_web, 0) AND ISNULL(c.formato, '1') = '1' AND c.activo = 1) AS slides_activos
  FROM (SELECT NULL AS id_web, NULL AS nombre, -1 AS orden UNION ALL
        SELECT w.id_web, w.nombre, ISNULL(w.orden, 999) FROM Eurovip.web w JOIN Eurovip.home_web hw ON hw.id_web = w.id_web) w
 ORDER BY w.orden, w.nombre;
GO
