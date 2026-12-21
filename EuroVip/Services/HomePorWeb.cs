using Dapper;
using EuroVip.Models;
using EuroVip.Repositories;

namespace EuroVip.Services
{
    /// <summary>
    /// CAMBIO 152 + 153 · Home propia por web (scripts Database/HOME_POR_WEB_… y HOME_WEB_PROPIA_TropitoursVDT2_21DIC2026.sql).
    /// Pedido de la usuaria: «lo que vea en la HOME debe ser de esa web en específico: cada contenedor y slider debe pertenecer
    /// a una web, y al seleccionar la web eso es lo que uno va a ver».
    ///   • Sin web elegida = la Home general = la de EuroVIP (secciones y slides con id_web vacío).
    ///   • Web con Home propia = SUS secciones (Eurovip.contenedores.id_web) y SUS slides (Eurovip.carrusel.id_web).
    ///     Se editan con las mismas acciones de siempre; lo de una web nunca se ve ni se cambia desde otra.
    ///   • Las tarjetas (Eurovip.inicio) son las ofertas, las mismas para todas: cada web decide en cuál de SUS secciones va
    ///     cada una, en qué orden y si se ve (Eurovip.home_web_tarjeta, por la clave estable fnInicioClave, no por inicio.id).
    ///     Mientras la web no la mueva, va en la copia de la sección donde está en la Home general (id_contenedor_origen).
    ///   • Precio por web: cada tarjeta enlaza la oferta más barata que esa web puede vender (fnHomeWebTarjetas).
    /// </summary>
    public static class HomePorWeb
    {
        private const string Idioma = "ES";
        public const string FaltaScript = "Esta base todavía no admite una Home propia por web (faltan los scripts HOME_POR_WEB y HOME_WEB_PROPIA).";
        public const string SinHomePropia = "Esta web todavía no tiene Home propia. Pulsa «Crear la Home propia de esta web» para organizarla aparte.";
        public const string DeOtraWeb = "Eso es de la Home de otra web: elige esa web arriba para cambiarlo.";

        public sealed record Web(int Id_Web, string Nombre, string? Mercado, bool Propia);

        private static bool? _listo;

        /// <summary>¿Ya se corrieron los scripts? (CAMBIO 152 y 153). Se recuerda una vez que dice que sí.</summary>
        public static async Task<bool> ListoAsync(ICircuitoRepository db)
        {
            if (_listo == true) return true;
            using var cn = db.Conexion();
            _listo = await cn.ExecuteScalarAsync<int>(@"SELECT CASE WHEN OBJECT_ID('Eurovip.home_web', 'U') IS NOT NULL AND OBJECT_ID('Eurovip.fnHomeWebTarjetas') IS NOT NULL
                AND COL_LENGTH('Eurovip.contenedores', 'id_contenedor_origen') IS NOT NULL AND COL_LENGTH('Eurovip.carrusel', 'id_carrusel_origen') IS NOT NULL THEN 1 ELSE 0 END") == 1;
            return _listo.Value;
        }

        /// <summary>
        /// Para las otras pantallas que buscan secciones por nombre (Circuitos por el mundo, Hoteles): « AND id_web IS NULL » si la base
        /// ya tiene secciones por web, para que usen las de la Home general y no la copia de una web. Vacío si aún no.
        /// </summary>
        public static async Task<string> SoloGeneralAsync(System.Data.IDbConnection cn, string alias = "", System.Data.IDbTransaction? tx = null)
        {
            if (_listo == true) return $" AND {alias}id_web IS NULL";
            var hay = await cn.ExecuteScalarAsync<int>("SELECT CASE WHEN COL_LENGTH('Eurovip.contenedores', 'id_web') IS NOT NULL THEN 1 ELSE 0 END", transaction: tx) == 1;
            return hay ? $" AND {alias}id_web IS NULL" : "";
        }

        public static async Task<List<Web>> WebsAsync(ICircuitoRepository db)
        {
            using var cn = db.Conexion();
            return (await cn.QueryAsync<Web>(@"
                SELECT w.id_web AS Id_Web, w.nombre AS Nombre, RTRIM(w.mercado) AS Mercado,
                       CAST(CASE WHEN hw.id_web IS NULL THEN 0 ELSE 1 END AS bit) AS Propia
                  FROM Eurovip.web w LEFT JOIN Eurovip.home_web hw ON hw.id_web = w.id_web
                 WHERE ISNULL(w.activo, 1) = 1 AND ISNULL(w.marca, '') <> 'EUROVIP'   -- EuroVIP = la Home general (su portal no manda su web)
                 ORDER BY ISNULL(w.orden, 999), w.nombre")).ToList();
        }

        /// <summary>
        /// Los datos ya traen las secciones y los slides de la web (HomeWebRepository.DatosAsync con su id_web). Aquí se ponen las
        /// tarjetas en las secciones de esa web, con su orden, ★, si se ven y la oferta / precio de esa web.
        /// </summary>
        public static async Task AplicarAsync(ICircuitoRepository db, HwDatos d, Web web)
        {
            using var cn = db.Conexion();
            var porTarjeta = (await cn.QueryAsync<(int Id_Inicio, int? Id_Servicio_Web, decimal? Precio_Web, bool Visible, bool Cambiada,
                                                   int? Id_Contenedor_Web, int? Posicion_Web, short? Peso_Web, bool Estado_Web, bool Con_Cambios_Web)>(@"
                SELECT id_inicio, id_servicio_web, precio_web, visible, cambiada, id_contenedor_web, posicion_web, peso_web, estado_web, con_cambios_web
                  FROM Eurovip.fnHomeWebTarjetas(@w, @m, @Idioma)", new { w = web.Id_Web, m = web.Mercado, Idioma }, commandTimeout: 120))
                .ToDictionary(x => x.Id_Inicio);

            var secciones = d.Contenedores;
            var todas = secciones.SelectMany(c => c.Tarjetas).Concat(d.SinContenedor).DistinctBy(t => t.Id).ToList();
            foreach (var s in secciones) { s.Tarjetas = new(); s.Propia = web.Propia; }
            var porSec = secciones.ToDictionary(c => c.Id_Contenedor);
            var sin = new List<HwTarjeta>();
            foreach (var t in todas)
            {
                if (porTarjeta.TryGetValue(t.Id, out var w))
                {
                    t.Id_Contenedor = w.Id_Contenedor_Web is int ic && ic > 0 ? ic : null;
                    t.Posicion_Destino = w.Posicion_Web;
                    t.Peso = w.Peso_Web;
                    t.Estado = w.Estado_Web;
                    t.Web_Visible = w.Visible;
                    t.Web_Cambiada = w.Cambiada;
                    t.Web_Id_Servicio = w.Id_Servicio_Web;
                    t.Web_Con_Cambios = w.Con_Cambios_Web;
                    if (w.Cambiada) t.PrecioWeb = w.Precio_Web;
                }
                if (t.Id_Contenedor is int c && porSec.TryGetValue(c, out var s)) { t.Contenedor = s.Nombre; s.Tarjetas.Add(t); }
                else { t.Id_Contenedor = null; t.Contenedor = null; sin.Add(t); }
            }
            foreach (var s in secciones)
                s.Tarjetas = s.Tarjetas.OrderBy(t => t.Posicion_Destino ?? 9999).ThenBy(t => t.Id_Destino).ToList();
            d.SinContenedor = sin;
            d.Web = new HwWeb { Id_Web = web.Id_Web, Nombre = web.Nombre, Mercado = web.Mercado, Propia = web.Propia };
        }

        // ------------------------------------------------------------------ CREAR / QUITAR LA HOME PROPIA
        /// <summary>Crea la Home propia: copia las secciones y los slides de la Home general (EuroVIP) como de esta web. La general no cambia.</summary>
        public static async Task CrearAsync(ICircuitoRepository db, int idWeb, string usuario)
        {
            using var cn = db.Conexion();
            await cn.OpenAsync();
            using var tx = cn.BeginTransaction();
            await cn.ExecuteAsync(@"
                IF NOT EXISTS (SELECT 1 FROM Eurovip.home_web WHERE id_web = @w)
                BEGIN
                    INSERT INTO Eurovip.home_web (id_web, usuario_alta) VALUES (@w, @u);
                    INSERT INTO Eurovip.contenedores (nombre, posicion, estado, id_idioma, prioridad, id_web, id_contenedor_origen)
                    SELECT g.nombre, g.posicion, g.estado, g.id_idioma, g.prioridad, @w, g.id_contenedor
                      FROM Eurovip.contenedores g
                     WHERE g.id_web IS NULL AND NOT EXISTS (SELECT 1 FROM Eurovip.contenedores x WHERE x.id_web = @w AND x.id_contenedor_origen = g.id_contenedor)
                     ORDER BY g.id_contenedor;
                    DECLARE @nuevos TABLE (id_carrusel int);
                    INSERT INTO Eurovip.carrusel (id_idioma, orden, orientacion, ruta, activo, url, formato, inicio_programado, fin_programado, id_web, id_carrusel_origen)
                    OUTPUT inserted.id_carrusel INTO @nuevos
                    SELECT v.id_idioma, v.orden, v.orientacion, v.ruta, v.activo, v.url, v.formato, v.inicio_programado, v.fin_programado, @w, v.id_carrusel
                      FROM Eurovip.carrusel g
                      JOIN Eurovip.carrusel v ON v.id_web IS NULL AND v.id_idioma = g.id_idioma
                                             AND (v.id_carrusel = g.id_carrusel OR (v.ruta = g.ruta AND v.formato IN ('2', '3')))
                     WHERE g.id_web IS NULL AND ISNULL(g.formato, '1') = '1'
                       AND NOT EXISTS (SELECT 1 FROM Eurovip.carrusel x WHERE x.id_web = @w AND x.id_carrusel_origen = g.id_carrusel)
                     ORDER BY g.id_carrusel, CASE WHEN v.id_carrusel = g.id_carrusel THEN 0 ELSE 1 END, v.formato, v.id_carrusel;
                    INSERT INTO Eurovip.carrucelDestino (id_carrusel, origen, destino, precio, id_campanya, regimen)
                    SELECT c.id_carrusel, d.origen, d.destino, d.precio, d.id_campanya, d.regimen
                      FROM @nuevos n JOIN Eurovip.carrusel c ON c.id_carrusel = n.id_carrusel
                      JOIN Eurovip.carrucelDestino d ON d.id_carrusel = c.id_carrusel_origen
                     ORDER BY c.id_carrusel, d.id;
                END", new { w = idWeb, u = Corto(usuario) }, tx);
            tx.Commit();
        }

        /// <summary>Vuelve a la Home general: borra las secciones, los slides (con sus precios) y los cambios de tarjetas de esta web.</summary>
        public static async Task<(int Secciones, int Slides)> QuitarAsync(ICircuitoRepository db, int idWeb)
        {
            using var cn = db.Conexion();
            await cn.OpenAsync();
            using var tx = cn.BeginTransaction();
            var r = await cn.QueryFirstAsync<(int Secciones, int Slides)>(@"
                DECLARE @s int = (SELECT COUNT(*) FROM Eurovip.contenedores WHERE id_web = @w AND UPPER(id_idioma) = 'ES');
                DECLARE @c int = (SELECT COUNT(*) FROM Eurovip.carrusel WHERE id_web = @w AND ISNULL(formato, '1') = '1');
                DELETE FROM Eurovip.home_web_tarjeta WHERE id_web = @w;
                DELETE FROM Eurovip.home_web_seccion WHERE id_web = @w;
                DELETE FROM Eurovip.home_web_slide   WHERE id_web = @w;
                DELETE FROM Eurovip.home_web         WHERE id_web = @w;
                UPDATE Eurovip.inicio SET id_contenedor = NULL, contenedor = NULL, posicion_contenedor = NULL
                 WHERE id_contenedor IN (SELECT id_contenedor FROM Eurovip.contenedores WHERE id_web = @w);
                DELETE FROM Eurovip.contenedores WHERE id_web = @w;
                DELETE FROM Eurovip.carrucelDestino WHERE id_carrusel IN (SELECT id_carrusel FROM Eurovip.carrusel WHERE id_web = @w);
                DELETE FROM Eurovip.carrusel WHERE id_web = @w;
                SELECT @s, @c;", new { w = idWeb }, tx);
            tx.Commit();
            return r;
        }

        // ------------------------------------------------------------------ DE QUIÉN ES
        /// <summary>Web dueña de la sección (null = Home general). Existe = false si no está.</summary>
        public static async Task<(bool Existe, int? IdWeb)> DuenoSeccionAsync(ICircuitoRepository db, int id)
        {
            using var cn = db.Conexion();
            var fila = await cn.QueryAsync<int?>("SELECT id_web FROM Eurovip.contenedores WHERE id_contenedor = @id", new { id });
            var l = fila.ToList();
            return l.Count == 0 ? (false, null) : (true, l[0]);
        }

        /// <summary>Web dueña del slide (null = Home general). Existe = false si no está.</summary>
        public static async Task<(bool Existe, int? IdWeb)> DuenoSlideAsync(ICircuitoRepository db, int id)
        {
            using var cn = db.Conexion();
            var l = (await cn.QueryAsync<int?>("SELECT id_web FROM Eurovip.carrusel WHERE id_carrusel = @id", new { id })).ToList();
            return l.Count == 0 ? (false, null) : (true, l[0]);
        }

        /// <summary>Slide al que pertenece un precio «desde» del carrusel.</summary>
        public static async Task<int?> SlideDePrecioAsync(ICircuitoRepository db, int idPrecio)
        {
            using var cn = db.Conexion();
            return await cn.ExecuteScalarAsync<int?>("SELECT id_carrusel FROM Eurovip.carrucelDestino WHERE id = @idPrecio", new { idPrecio });
        }

        // ------------------------------------------------------------------ SECCIONES (de la web)
        /// <summary>Tras crear una sección desde una web: es de esa web, al final de su orden.</summary>
        public static async Task SeccionDeLaWebAsync(ICircuitoRepository db, int idWeb, int id)
        {
            using var cn = db.Conexion();
            await cn.ExecuteAsync(@"UPDATE Eurovip.contenedores SET id_web = @w,
                    posicion = (SELECT ISNULL(MAX(posicion), 0) + 1 FROM Eurovip.contenedores WHERE id_web = @w AND UPPER(id_idioma) = @Idioma)
                WHERE id_contenedor = @id", new { w = idWeb, id, Idioma });
        }

        /// <summary>Tras borrar una sección de una web: las tarjetas que esa web había puesto ahí quedan «sin sección» en esa web.</summary>
        public static async Task<int> TarjetasSinSeccionAsync(ICircuitoRepository db, int idWeb, int id)
        {
            using var cn = db.Conexion();
            return await cn.ExecuteAsync("UPDATE Eurovip.home_web_tarjeta SET id_contenedor = 0 WHERE id_web = @w AND id_contenedor = @id", new { w = idWeb, id });
        }

        /// <summary>Cuántas tarjetas tiene la sección en esta web (para el aviso al borrarla).</summary>
        public static async Task<int> TarjetasDeSeccionAsync(ICircuitoRepository db, int idWeb, int id)
        {
            using var cn = db.Conexion();
            return await cn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Eurovip.fnHomeWebTarjetas(@w, NULL, @Idioma) WHERE id_contenedor_web = @id",
                new { w = idWeb, id, Idioma }, commandTimeout: 120);
        }

        // ------------------------------------------------------------------ TARJETAS (en la web)
        /// <summary>Pone las tarjetas en la sección y en ese orden, solo en esta web. «Sin sección» = no sale en esta web.</summary>
        public static async Task OrdenTarjetasAsync(ICircuitoRepository db, int idWeb, HwOrdenDto dto, string usuario)
        {
            using var cn = db.Conexion();
            await cn.OpenAsync();
            using var tx = cn.BeginTransaction();
            var prioridad = dto.Id_Contenedor is int icp
                && await cn.ExecuteScalarAsync<bool>("SELECT CAST(ISNULL(prioridad, 0) AS bit) FROM Eurovip.contenedores WHERE id_contenedor = @icp", new { icp }, tx);
            // Igual que en la Home general: en una sección con ★ se ordena por prioridad, así que las tarjetas hasta la soltada
            // (y hasta la última que ya tenía ★) reciben 1, 2, 3… para que se queden donde se soltaron.
            var k = -1;
            if (prioridad)
            {
                var pesos = (await cn.QueryAsync<(int Id, short? Peso)>(
                    "SELECT id_inicio, peso_web FROM Eurovip.fnHomeWebTarjetas(@w, NULL, @Idioma) WHERE id_inicio IN @Ids",
                    new { w = idWeb, Idioma, dto.Ids }, tx, commandTimeout: 120)).ToDictionary(x => x.Id, x => x.Peso);
                for (var i = 0; i < dto.Ids.Count; i++)
                    if (dto.Ids[i] == dto.Movida || (pesos.TryGetValue(dto.Ids[i], out var pz) && pz is not null)) k = i;
            }
            for (var i = 0; i < dto.Ids.Count; i++)
                await Upsert(cn, tx, idWeb, dto.Ids[i], usuario,
                    "id_contenedor = @ic, posicion = @pos" + (prioridad ? ", peso = @peso" : ""),
                    new { ic = dto.Id_Contenedor ?? 0, pos = i + 1, peso = i <= k ? (short?)(i + 1) : (short?)0 });
            tx.Commit();
        }

        public static async Task<string?> EstadoTarjetaAsync(ICircuitoRepository db, int idWeb, int id, bool estado, string usuario)
        {
            using var cn = db.Conexion();
            await cn.OpenAsync();
            if (estado && await cn.ExecuteScalarAsync<int>(@"SELECT COUNT(*) FROM Eurovip.fnHomeWebTarjetas(@w, NULL, @Idioma) t
                    WHERE t.id_inicio = @id AND NOT EXISTS (SELECT 1 FROM Eurovip.fnHomeWebSecciones(@w) s WHERE s.id_contenedor = t.id_contenedor_web)",
                    new { w = idWeb, Idioma, id }, commandTimeout: 120) > 0)
                return "Esta tarjeta no tiene sección en esta web: ponla en una sección y saldrá en la web.";
            using var tx = cn.BeginTransaction();
            await Upsert(cn, tx, idWeb, id, usuario, "estado = @estado", new { estado });
            tx.Commit();
            return null;
        }

        /// <summary>Guarda un cambio de la tarjeta (por su clave estable) solo para esta web.</summary>
        private static async Task Upsert(System.Data.Common.DbConnection cn, System.Data.Common.DbTransaction tx, int idWeb, int idInicio, string usuario, string set, object valores)
        {
            var p = new DynamicParameters(valores);
            p.Add("w", idWeb); p.Add("id", idInicio); p.Add("u", Corto(usuario));
            await cn.ExecuteAsync($@"
                DECLARE @clave nvarchar(1000) = (SELECT k.clave FROM Eurovip.inicio i
                    CROSS APPLY Eurovip.fnInicioClave(i.tipo_servicio, i.id_servicio, i.id_campanya, i.id_moneda, i.id_pais_origen, i.origen, i.id_destino, i.notas, i.id_contenedor) k
                    WHERE i.id = @id);
                IF @clave IS NOT NULL
                BEGIN
                    IF NOT EXISTS (SELECT 1 FROM Eurovip.home_web_tarjeta WHERE id_web = @w AND clave_hash = CAST(HASHBYTES('SHA2_256', @clave) AS binary(32)))
                        INSERT INTO Eurovip.home_web_tarjeta (id_web, clave, usuario) VALUES (@w, @clave, @u);
                    UPDATE Eurovip.home_web_tarjeta SET {set}, usuario = @u, fecha = GETDATE()
                     WHERE id_web = @w AND clave_hash = CAST(HASHBYTES('SHA2_256', @clave) AS binary(32));
                END", p, tx);
        }

        // ------------------------------------------------------------------ SLIDES (de la web)
        /// <summary>Slide nuevo creado desde la Home de una web: sus 3 versiones (web, tablet, móvil) son de esa web.</summary>
        public static async Task SlideDeLaWebAsync(ICircuitoRepository db, int idWeb, int id)
        {
            using var cn = db.Conexion();
            await cn.ExecuteAsync(@"UPDATE c2 SET c2.id_web = @w FROM Eurovip.carrusel c1 JOIN Eurovip.carrusel c2 ON c2.ruta = c1.ruta AND c2.id_idioma = c1.id_idioma
                                    WHERE c1.id_carrusel = @id AND c2.id_web IS NULL;", new { w = idWeb, id });
        }

        /// <summary>
        /// Las copias de un slide en cada web usan el mismo archivo de imagen. Antes de reemplazar la imagen de un slide, si otra web
        /// (o la Home general) usa el mismo archivo, este slide pasa a un archivo propio («nombre-w5.jpg»; en la general «nombre-g.jpg»):
        /// se copian las 3 imágenes actuales y se cambia el nombre en sus 3 filas. Devuelve el archivo que hay que escribir.
        /// </summary>
        public static async Task<string> ArchivoPropioAsync(ICircuitoRepository db, int id, IReadOnlyList<string> carpetas)
        {
            using var cn = db.Conexion();
            var s = await cn.QueryFirstAsync<(string Ruta, string Idioma, int? IdWeb)>(
                "SELECT ruta, id_idioma, id_web FROM Eurovip.carrusel WHERE id_carrusel = @id", new { id });
            var compartido = await cn.ExecuteScalarAsync<int>(@"SELECT COUNT(*) FROM Eurovip.carrusel
                WHERE ruta = @Ruta AND ISNULL(id_web, 0) <> ISNULL(@IdWeb, 0)", new { s.Ruta, s.IdWeb }) > 0;
            if (!compartido) return s.Ruta;

            var ext = Path.GetExtension(s.Ruta);
            var baseNom = Path.GetFileNameWithoutExtension(s.Ruta);
            var marca = s.IdWeb is int w ? $"-w{w}" : "-g";
            string nueva;
            for (var n = 1; ; n++)
            {
                var suf = marca + (n == 1 ? "" : "-" + n);
                var b = baseNom.Length + suf.Length + ext.Length > 100 ? baseNom[..Math.Max(1, 100 - suf.Length - ext.Length)] : baseNom;
                nueva = b + suf + ext;
                if (!carpetas.Any(c => File.Exists(Path.Combine(c, nueva)))
                    && await cn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Eurovip.carrusel WHERE ruta = @nueva", new { nueva }) == 0) break;
            }
            var copiados = new List<string>();
            try
            {
                foreach (var c in carpetas)
                {
                    var o = Path.Combine(c, s.Ruta);
                    if (!File.Exists(o)) continue;
                    var d = Path.Combine(c, nueva);
                    File.Copy(o, d);
                    copiados.Add(d);
                }
                await cn.ExecuteAsync(@"UPDATE Eurovip.carrusel SET ruta = @nueva
                    WHERE ruta = @Ruta AND id_idioma = @Idioma AND ISNULL(id_web, 0) = ISNULL(@IdWeb, 0)", new { nueva, s.Ruta, s.Idioma, s.IdWeb });
                return nueva;
            }
            catch
            {
                foreach (var d in copiados) try { File.Delete(d); } catch { /* se intentó */ }
                throw;
            }
        }

        private static string Corto(string u) => u.Length > 50 ? u[..50] : u;
    }
}
