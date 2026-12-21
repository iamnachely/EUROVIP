/* =============================================================================
   CAMBIO 152 · HOME PROPIA POR WEB (EuroVIP, GrupoVDT de cada país, marcas blancas) · 21/12/2026
   -----------------------------------------------------------------------------
   Base de datos: TropitoursVDT2 (desarrollo). Ramas: BackEurovip feature/multiweb-cargas · EuroVip feature/grupovdt-web.
   Requisito: MULTIWEB_CARGAS_TropitoursVDT2_16DIC2026.sql (CAMBIO 149) ya corrido (Eurovip.web, carga_destino,
   fnPortalCargaVisible). Se puede correr varias veces (idempotente). NO borra ni cambia ningún dato existente:
   la Home general (la de EuroVIP) sigue igual. Al final (paso 13) cada web que no es EuroVIP recibe su Home propia,
   copia del orden de hoy, para organizarla aparte en BackOffice → Home de la web → «¿Qué web organizas?».

   En palabras sencillas:
   - «Home general»: la de hoy (Eurovip.contenedores, Eurovip.inicio, Eurovip.carrusel). La ven EuroVIP y toda web sin Home propia.
   - «Home propia» de una web (Eurovip.home_web): se crea copiando el orden de la general y luego se organiza aparte:
       · Eurovip.home_web_seccion → qué secciones salen en esa web, en qué orden y si están visibles.
       · Eurovip.home_web_tarjeta → los cambios de esa web en una tarjeta: otra sección, otra posición, otra ★ prioridad
                                    u oculta. Lo que no se cambia se hereda de la Home general.
       · Eurovip.home_web_slide   → qué slides del carrusel salen en esa web y en qué orden.
       · contenedores.id_web / carrusel.id_web → secciones y slides PROPIOS de una web (no salen en la Home general).
   - Precio por web: cada tarjeta de ofertas, paquetes y circuitos enlaza la oferta MÁS BARATA QUE ESA WEB PUEDE VER
     (Eurovip.fnInicioServicioWeb). Antes, si la más barata era solo de otra web, la tarjeta desaparecía.
     Las tarjetas de hoteles de la vitrina respetan «¿Para qué web es?» (tipo HOT) si ya se corrió MULTIWEB_HOTELES.
   - La clave de cada tarjeta (Eurovip.fnInicioClave) es la clave natural (tipo, campaña, moneda, origen, destino), no
     inicio.id, porque spActualizaInicio vuelve a crear las filas y cambia el id.
   - La web pública: Eurovip.spPortalListarInicio y Eurovip.spPortalListarCarrusel reciben @Mercado / @IdWeb
     (la API de EuroVip ya los manda para spPortalListarInicio; para el carrusel se añade en la misma rama).

   Para quitarlo (solo si se descarta la rama): volver a crear spPortalListarInicio y spPortalListarCarrusel de antes y
   DROP de home_web_slide, home_web_tarjeta, home_web_seccion, home_web, las 4 funciones nuevas y las columnas id_web.
   ============================================================================= */
SET XACT_ABORT ON;
GO

IF OBJECT_ID('Eurovip.web', 'U') IS NULL OR OBJECT_ID('Eurovip.carga_destino', 'U') IS NULL
    THROW 50549, N'Falta Eurovip.web / Eurovip.carga_destino (CAMBIO 149). Corre primero MULTIWEB_CARGAS.', 1;
GO

-- 1) Secciones y slides propios de una web (NULL = de la Home general, como todos los de hoy) ------------------
IF COL_LENGTH('Eurovip.contenedores', 'id_web') IS NULL
    ALTER TABLE Eurovip.contenedores ADD id_web int NULL;
GO
IF COL_LENGTH('Eurovip.carrusel', 'id_web') IS NULL
    ALTER TABLE Eurovip.carrusel ADD id_web int NULL;
GO

-- 2) Webs con Home propia ------------------------------------------------------------------------------------
IF OBJECT_ID('Eurovip.home_web', 'U') IS NULL
    CREATE TABLE Eurovip.home_web (
        id_web       int          NOT NULL CONSTRAINT PK_Eurovip_home_web PRIMARY KEY,
        usuario_alta varchar(50)  NULL,
        fecha_alta   datetime     NOT NULL CONSTRAINT DF_Eurovip_home_web_fecha DEFAULT (GETDATE())
    );
GO

-- 3) Secciones de cada Home propia: cuáles, en qué orden y si se ven ------------------------------------------
IF OBJECT_ID('Eurovip.home_web_seccion', 'U') IS NULL
    CREATE TABLE Eurovip.home_web_seccion (
        id_web        int NOT NULL,
        id_contenedor int NOT NULL,
        posicion      int NOT NULL CONSTRAINT DF_Eurovip_home_web_seccion_pos DEFAULT (0),
        estado        bit NOT NULL CONSTRAINT DF_Eurovip_home_web_seccion_estado DEFAULT (1),
        CONSTRAINT PK_Eurovip_home_web_seccion PRIMARY KEY (id_web, id_contenedor)
    );
GO

-- 4) Cambios de cada Home propia en una tarjeta (NULL = lo mismo que en la Home general) -----------------------
IF OBJECT_ID('Eurovip.home_web_tarjeta', 'U') IS NULL
    CREATE TABLE Eurovip.home_web_tarjeta (
        id_web        int            NOT NULL,
        clave         nvarchar(1000) NOT NULL,          -- Eurovip.fnInicioClave
        clave_hash    AS CAST(HASHBYTES('SHA2_256', clave) AS binary(32)) PERSISTED NOT NULL,
        id_contenedor int            NULL,               -- otra sección en esa web
        posicion      int            NULL,               -- otra posición dentro de la sección
        peso          smallint       NULL,               -- otra ★ prioridad (0 = sin prioridad en esa web)
        estado        bit            NULL,               -- 0 = oculta en esa web
        usuario       varchar(50)    NULL,
        fecha         datetime       NOT NULL CONSTRAINT DF_Eurovip_home_web_tarjeta_fecha DEFAULT (GETDATE()),
        CONSTRAINT PK_Eurovip_home_web_tarjeta PRIMARY KEY (id_web, clave_hash)
    );
GO

-- 5) Slides de cada Home propia: cuáles y en qué orden (versión web, formato 1) --------------------------------
IF OBJECT_ID('Eurovip.home_web_slide', 'U') IS NULL
    CREATE TABLE Eurovip.home_web_slide (
        id_web      int      NOT NULL,
        id_carrusel smallint NOT NULL,
        orden       smallint NOT NULL CONSTRAINT DF_Eurovip_home_web_slide_orden DEFAULT (0),
        activo      bit      NOT NULL CONSTRAINT DF_Eurovip_home_web_slide_activo DEFAULT (1),
        CONSTRAINT PK_Eurovip_home_web_slide PRIMARY KEY (id_web, id_carrusel)
    );
GO

-- 6) Clave estable de una tarjeta ---------------------------------------------------------------------------
/* Hoteles, circuitos del mundo y tarjetas manuales (id_servicio negativo): por id_servicio (no cambia).
   Ofertas, paquetes, circuitos, excursiones, traslados y cruceros: por su clave natural (spActualizaInicio* las vuelve a
   crear con otro id). Las tarjetas de un contenedor elegido (notas = 'GRUPO') llevan además ese contenedor. */
CREATE OR ALTER FUNCTION Eurovip.fnInicioClave
    (@tipo varchar(30), @id_servicio int, @id_campanya int, @id_moneda varchar(3), @id_pais_origen varchar(2),
     @origen varchar(100), @id_destino nvarchar(max), @notas varchar(max), @id_contenedor int)
RETURNS TABLE
AS RETURN
SELECT k.clave, CAST(HASHBYTES('SHA2_256', k.clave) AS binary(32)) AS clave_hash
  FROM (SELECT CAST(CASE WHEN @tipo IN ('HOTEL', 'CIRCUITO_MUNDO') OR @id_servicio < 0
                         THEN CONCAT(N'S|', @tipo, N'|', @id_servicio)
                         ELSE CONCAT(N'K|', @tipo, N'|', @id_campanya, N'|', @id_moneda, N'|', @id_pais_origen, N'|', @origen,
                                     N'|', @id_destino, N'|', CASE WHEN @notas = 'GRUPO' THEN @id_contenedor ELSE 0 END)
                    END AS nvarchar(1000)) AS clave) k;
GO

-- 7) La oferta más barata QUE UNA WEB PUEDE VER para una tarjeta ----------------------------------------------
/* Las mismas reglas que fnServicioMinimo (ofertas, paquetes, combinados) y fnServicioMinimoCircuito (circuitos), más
   «¿Para qué web es?» (fnPortalCargaVisible). @grupo = contenedor elegido (tarjetas 'GRUPO'); NULL = la tarjeta automática. */
CREATE OR ALTER FUNCTION Eurovip.fnInicioServicioWeb
    (@tipo varchar(30), @id_campanya smallint, @destino varchar(max), @idioma char(2), @moneda char(3),
     @origen varchar(30), @pais_origen char(2), @grupo int, @Mercado char(2), @IdWeb int)
RETURNS TABLE
AS RETURN
SELECT TOP (1) x.id_servicio, x.precioWeb
  FROM (
        SELECT s.id_servicio, Eurovip.fnPrecioWeb(s.id_servicio) AS precioWeb
          FROM Eurovip.servicio s
          JOIN Eurovip.servicio_detalle sd ON s.id_servicio = sd.id_servicio
          JOIN Eurovip.alojamiento a       ON sd.id_alojamiento = a.id_alojamiento AND sd.id_idioma = a.id_idioma
          JOIN Eurovip.servicio_origen so  ON s.id_servicio = so.id_servicio
         WHERE @tipo IN ('OFERTA', 'PAQUETES', 'COMBINADO')
           AND s.activo = 1 AND s.id_tipo_servicio = @tipo AND s.id_campanya = @id_campanya AND a.id_destino = @destino
           AND s.id_idioma = @idioma AND s.id_moneda = @moneda AND so.origen = @origen AND so.id_pais_origen = @pais_origen
           AND sd.desde > GETDATE()
           AND ((@grupo IS NULL AND s.id_contenedor_inicio IS NULL) OR s.id_contenedor_inicio = @grupo)
           AND EXISTS (SELECT 1 FROM Eurovip.fnPortalCargaVisible('SRV', s.id_servicio, @Mercado, @IdWeb) v WHERE v.visible = 1)
        UNION ALL
        SELECT DISTINCT s.id_servicio, Eurovip.fnPrecioWeb(s.id_servicio)
          FROM Eurovip.servicio s
          JOIN Eurovip.servicio_circuito sc ON s.id_servicio = sc.id_servicio
          JOIN Eurovip.circuito_destino cd  ON sc.nombre_circuito = cd.nombre_circuito AND sc.id_idoma = cd.id_idioma
         WHERE @tipo = 'CIRCUITO'
           AND s.activo = 1 AND s.id_tipo_servicio = 'CIRCUITO' AND s.id_campanya = @id_campanya AND s.id_idioma = @idioma
           AND s.id_moneda = @moneda AND sc.origen = @origen AND sc.id_pais_origen = @pais_origen AND cd.id_pais = @destino
           AND sc.desde > GETDATE()
           AND EXISTS (SELECT 1 FROM Eurovip.fnPortalCargaVisible('SRV', s.id_servicio, @Mercado, @IdWeb) v WHERE v.visible = 1)
       ) x
 ORDER BY x.precioWeb, x.id_servicio;
GO

-- 8) Secciones de la Home de una web (la propia o, si no tiene, la general) ----------------------------------------
CREATE OR ALTER FUNCTION Eurovip.fnHomeWebSecciones (@IdWeb int)
RETURNS TABLE
AS RETURN
SELECT c.id_contenedor, c.nombre, c.prioridad, c.id_web AS id_web_propia, c.id_idioma,
       CASE WHEN p.propia = 1 THEN s.posicion ELSE c.posicion END AS posicion,
       CAST(CASE WHEN p.propia = 1 THEN s.estado ELSE c.estado END AS bit) AS estado
  FROM Eurovip.contenedores c
 CROSS JOIN (SELECT CASE WHEN @IdWeb IS NOT NULL AND EXISTS (SELECT 1 FROM Eurovip.home_web hw WHERE hw.id_web = @IdWeb)
                         THEN 1 ELSE 0 END AS propia) p
  LEFT JOIN Eurovip.home_web_seccion s ON s.id_web = @IdWeb AND s.id_contenedor = c.id_contenedor
 WHERE (p.propia = 1 AND s.id_contenedor IS NOT NULL)
    OR (p.propia = 0 AND c.id_web IS NULL);
GO

-- 9) Tarjetas de la Home de una web: dónde van, si se ven y qué oferta enlazan (la más barata que esa web ve) ------
/* Sin @IdWeb ni @Mercado = la Home general tal cual (como antes). Con web: las ofertas, paquetes y circuitos se cambian
   por la más barata que esa web ve (o no salen si no hay ninguna) y los hoteles respetan «¿Para qué web es?» (HOT).
   Con Home propia: sección, posición, ★ y estado salen de home_web_tarjeta y, si no hay cambio, de la Home general. */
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
       COALESCE(CASE WHEN b.propia = 1 THEN t.id_contenedor END, b.id_contenedor)  AS id_contenedor_web,
       COALESCE(CASE WHEN b.propia = 1 THEN t.posicion END, b.posicion_destino)    AS posicion_web,
       NULLIF(COALESCE(CASE WHEN b.propia = 1 THEN t.peso END, b.peso), 0)         AS peso_web,
       CAST(COALESCE(CASE WHEN b.propia = 1 THEN t.estado END, b.estado, 1) AS bit) AS estado_web,
       CAST(CASE WHEN b.propia = 1 AND t.id_web IS NOT NULL THEN 1 ELSE 0 END AS bit) AS con_cambios_web
  FROM b
  LEFT JOIN Eurovip.home_web_tarjeta t ON t.id_web = @IdWeb AND t.clave_hash = b.clave_hash
 OUTER APPLY (SELECT f.id_servicio, f.precioWeb
                FROM Eurovip.fnInicioServicioWeb(b.tipo_servicio, b.id_campanya, b.id_destino, b.id_idioma, b.id_moneda,
                                                 b.origen, b.id_pais_origen,
                                                 CASE WHEN b.notas = 'GRUPO' THEN b.id_contenedor END, @Mercado, @IdWeb) f
               WHERE b.es_srv = 1 AND b.la_ve = 0) r;
GO

-- 10) Slides de la Home de una web (versión web, formato 1) --------------------------------------------------------
CREATE OR ALTER FUNCTION Eurovip.fnHomeWebSlides (@IdWeb int, @Idioma char(2), @Formato varchar(50))
RETURNS TABLE
AS RETURN
SELECT c.id_carrusel,
       CASE WHEN p.propia = 1 THEN s.orden ELSE c.orden END AS orden,
       CAST(CASE WHEN p.propia = 1
                 THEN CASE WHEN s.activo = 1 AND (c.inicio_programado IS NULL OR c.inicio_programado <= GETDATE())
                                AND (c.fin_programado IS NULL OR c.fin_programado > GETDATE()) THEN 1 ELSE 0 END
                 ELSE c.activo END AS bit) AS activo,
       CAST(CASE WHEN p.propia = 1 THEN s.activo ELSE c.activo END AS bit) AS encendido   -- lo que se eligió en BackOffice
  FROM Eurovip.carrusel c
 CROSS JOIN (SELECT CASE WHEN @IdWeb IS NOT NULL AND EXISTS (SELECT 1 FROM Eurovip.home_web hw WHERE hw.id_web = @IdWeb)
                         THEN 1 ELSE 0 END AS propia) p
  LEFT JOIN Eurovip.home_web_slide s ON s.id_web = @IdWeb AND s.id_carrusel = c.id_carrusel
 WHERE c.id_idioma = @Idioma AND c.formato = @Formato
   AND ((p.propia = 1 AND s.id_carrusel IS NOT NULL) OR (p.propia = 0 AND c.id_web IS NULL));
GO

-- 11) Web pública: tarjetas de la Home (misma salida que antes; ahora con la Home de cada web y su precio) -----------
/* SPEC-003 · SPEC-013 · CAMBIO 107 · SPEC-032 · SPEC-054 (ver historial en EuroVip/db/tropitoursvdt/procedimientos).
   CAMBIO 152 (21/12/2026): Home propia por web (fnHomeWebSecciones / fnHomeWebTarjetas). id_servicio = la oferta más
   barata que esa web ve. Sin @Mercado ni @IdWeb = la Home general como antes. */
CREATE OR ALTER PROCEDURE Eurovip.spPortalListarInicio
    @Idioma  char(2),
    @Mercado char(2) = NULL,   -- SPEC-054: mercado de la web (Eurovip.web.mercado)
    @IdWeb   int     = NULL    -- SPEC-054: IDWeb de la web
AS
BEGIN
    SET NOCOUNT ON;
    SET @Idioma = CASE WHEN EXISTS (SELECT 1 FROM Eurovip.inicio WHERE id_idioma = @Idioma AND estado = 1) THEN @Idioma ELSE 'ES' END;

    SELECT sec.id_contenedor, sec.nombre AS seccion,
           t.id_servicio_web AS id_servicio, i.tipo_servicio, i.id_destino AS destino, i.descripcion,
           i.caratulaDestino AS imagen, i.noches, t.peso_web AS peso, i.id_paisDestino AS pais, f.ruta AS imagen_ruta,
           i.incluye, i.no_incluye, i.condiciones, i.documentacion, i.importante, i.oferta_especial
      FROM Eurovip.fnHomeWebTarjetas(@IdWeb, @Mercado, @Idioma) t
      JOIN Eurovip.inicio i ON i.id = t.id_inicio
      JOIN Eurovip.fnHomeWebSecciones(@IdWeb) sec ON sec.id_contenedor = t.id_contenedor_web
     OUTER APPLY (SELECT TOP (1) im.ruta_relativa + im.nombre_archivo + '.' + im.extension AS ruta
                    FROM Eurovip.multimedia m
                    JOIN Eurovip.imagen im ON im.id = m.id_imagen
                   WHERE m.uso = 'PORTADA'
                     AND (   (m.tipo = 'INICIO' AND m.id_inicio = i.id)
                          OR (m.tipo = 'CIRCUITO' AND i.tipo_servicio = 'CIRCUITO' AND m.nombre_circuito = i.descripcion)
                          OR (m.tipo = 'HOTEL' AND i.tipo_servicio = 'HOTEL' AND m.id_hotel = i.id_servicio))
                   ORDER BY CASE m.tipo WHEN 'INICIO' THEN 0 ELSE 1 END, m.orden, m.id) f
     WHERE t.visible = 1 AND t.estado_web = 1 AND sec.estado = 1
     ORDER BY sec.posicion, sec.id_contenedor,
              CASE WHEN sec.prioridad = 1 THEN CASE WHEN t.peso_web IS NULL THEN 1 ELSE 0 END END, CASE WHEN sec.prioridad = 1 THEN t.peso_web END,
              CASE WHEN sec.prioridad = 1 THEN t.precio_web END, t.posicion_web, i.id;
END
GO

-- 12) Web pública: carrusel (misma salida que antes; ahora con los slides de cada web) -------------------------------
/* SPEC-005 REQ-005-01/08 (ver historial en EuroVip/db/tropitoursvdt/procedimientos).
   CAMBIO 152 (21/12/2026): @Mercado y @IdWeb opcionales al final. Web con Home propia = sus slides (home_web_slide) en su
   orden; si no, los de la Home general (carrusel.id_web NULL). Las versiones tableta y móvil (formatos 2 y 3, a 2 ids o
   menos) se emparejan solo con los slides elegidos. */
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
       AND EXISTS (SELECT 1 FROM @sel s WHERE v.id_carrusel BETWEEN s.id_carrusel - 2 AND s.id_carrusel + 2)
     ORDER BY v.id_carrusel;
END
GO

-- 13) Cada web (menos EuroVIP) recibe su Home propia, copiando el orden de la Home general ---------------------------
/* Pedido de la usuaria (21/12/2026): «que todas las web tengan sus propias HOME, una Home por tipo de web».
   EuroVIP (marca EUROVIP) usa la Home general: su portal no manda su web (decisión del 18/12, no tocar), así que la
   Home general ES la de EuroVIP. Solo se crea la de las webs que aún no la tienen: correrlo otra vez no cambia nada. */
DECLARE @nuevas TABLE (id_web int PRIMARY KEY);
INSERT INTO Eurovip.home_web (id_web, usuario_alta)
OUTPUT inserted.id_web INTO @nuevas
SELECT w.id_web, 'CAMBIO 152' FROM Eurovip.web w
 WHERE ISNULL(w.activo, 1) = 1 AND ISNULL(w.marca, '') <> 'EUROVIP'
   AND NOT EXISTS (SELECT 1 FROM Eurovip.home_web hw WHERE hw.id_web = w.id_web);
INSERT INTO Eurovip.home_web_seccion (id_web, id_contenedor, posicion, estado)
SELECT n.id_web, c.id_contenedor, ISNULL(c.posicion, 0), ISNULL(c.estado, 1)
  FROM @nuevas n CROSS JOIN Eurovip.contenedores c WHERE c.id_web IS NULL;   -- todos los idiomas: la web pública pide la Home en el suyo
INSERT INTO Eurovip.home_web_slide (id_web, id_carrusel, orden, activo)
SELECT n.id_web, c.id_carrusel, ISNULL(c.orden, 0), ISNULL(c.activo, 0)
  FROM @nuevas n CROSS JOIN Eurovip.carrusel c WHERE c.id_web IS NULL AND ISNULL(c.formato, '1') = '1';
SELECT w.id_web, w.nombre, (SELECT COUNT(*) FROM Eurovip.home_web_seccion s WHERE s.id_web = w.id_web) AS secciones,
       (SELECT COUNT(*) FROM Eurovip.home_web_slide s WHERE s.id_web = w.id_web) AS slides
  FROM Eurovip.web w JOIN Eurovip.home_web hw ON hw.id_web = w.id_web ORDER BY w.orden;
GO

-- 14) Comprobación (solo lee): la Home general debe dar lo mismo que antes ----------------------------------------------
SELECT COUNT(*) AS tarjetas_home_general FROM Eurovip.fnHomeWebTarjetas(NULL, NULL, 'ES') t WHERE t.visible = 1 AND t.estado_web = 1;
SELECT COUNT(*) AS tarjetas_grupovdt_es, SUM(CAST(t.cambiada AS int)) AS enlazan_otra_oferta
  FROM Eurovip.fnHomeWebTarjetas(5, 'ES', 'ES') t WHERE t.visible = 1 AND t.estado_web = 1;
GO
