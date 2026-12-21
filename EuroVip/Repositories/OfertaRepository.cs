using Dapper;
using EuroVip.Models;
using EuroVip.Services;
using System.Data;
using System.Data.SqlClient;

namespace EuroVip.Repositories
{
    public interface IOfertaRepository
    {
        Task<(IEnumerable<OfertaItem> Items, int Total)> ListarAsync(OfertaFiltro f);
        Task<IEnumerable<OfertaHotel>> HotelesAsync(OfertaFiltro f);
        /// <summary>CAMBIO 131: pone el mismo estado (o ninguno) a todas las ofertas/paquetes de un hotel. Devuelve cuántas cambió.</summary>
        Task<int> EstadoHotelAsync(int aloj, string? tipo, int? idEstado);
        Task<string?> ContenedorHotelAsync(int aloj, string? tipo, int? idContenedor);
        Task<IEnumerable<OfertaItem>> CalendarioAsync(int hotel, OfertaFiltro f);
        Task<OfertaEstadisticas> EstadisticasAsync(string? tipo = null, string? soloMias = null);
        Task<OfertaDetalle?> ObtenerAsync(int id);
        Task<string?> EditarAsync(OfertaEditarDto dto);
        Task<int> LoteAsync(OfertaLoteDto dto);
        Task<int> EliminarAsync(IEnumerable<int> ids);
        Task<IEnumerable<OfertaHabitacionDetalle>> HabitacionesAsync(int idAlojamiento);
        Task<IEnumerable<Opcion>> DestinosConOfertasAsync(string? tipo = null);
        Task RefrescarVitrinaAsync(IEnumerable<VitrinaClave> claves);
        Task<List<VitrinaClave>> ClavesVitrinaAsync(SqlConnection cn, SqlTransaction? tx, IEnumerable<int> ids);
    }

    public record VitrinaClave(short Id_Campanya, string Id_Moneda, string Id_Pais_Origen, string Origen, string Id_Pais, string Id_Destino, string Id_Tipo_Servicio);

    /// <summary>
    /// Ofertas de hotel cargadas en el esquema Eurovip: buscar, editar, activar/desactivar y eliminar. Dos pantallas iguales:
    /// Solo Hotel (servicio tipo OFERTA) y Paquetes (tipo PAQUETES); se guardan igual, solo cambia el tipo.
    /// Corrige lo que en BackTiTan afectaba a otras ofertas: aquí cada cambio toca SOLO las salidas elegidas.
    /// </summary>
    public class OfertaRepository : IOfertaRepository
    {
        public const string Tipo = "OFERTA";
        public const string TipoPaquete = "PAQUETES";
        /// <summary>Los dos tipos que se cargan con estas pantallas (Solo Hotel y Paquetes).</summary>
        public static readonly string[] Tipos = { Tipo, TipoPaquete };
        /// <summary>"PAQUETES" → PAQUETES; cualquier otro valor (o nada) → OFERTA (Solo Hotel).</summary>
        public static string TipoDe(string? tipo) => tipo?.Trim().ToUpperInvariant() is TipoPaquete or "PAQUETE" ? TipoPaquete : Tipo;
        private static string[] TiposDe(string? tipo) => string.IsNullOrWhiteSpace(tipo) ? Tipos : new[] { TipoDe(tipo) };
        private const string Idioma = "ES";
        private readonly ICircuitoRepository _db;
        private readonly ILogger<OfertaRepository> _logger;

        public OfertaRepository(ICircuitoRepository db, ILogger<OfertaRepository> logger)
        {
            _db = db;
            _logger = logger;
        }

        private const string Base = @"
            FROM Eurovip.servicio s
            JOIN Eurovip.servicio_detalle sd ON sd.id_servicio = s.id_servicio AND sd.secuencia = 1
            JOIN Eurovip.alojamiento a       ON a.id_alojamiento = sd.id_alojamiento AND a.id_idioma = sd.id_idioma
            LEFT JOIN Eurovip.regimen r      ON r.id_regimen = sd.id_regimen AND r.id_idioma = s.id_idioma
            LEFT JOIN Eurovip.campanya ca    ON ca.id_campanya = s.id_campanya AND ca.id_idioma = s.id_idioma
            LEFT JOIN Eurovip.proveedor p    ON p.id_proveedor = s.id_Proveedor
            LEFT JOIN Eurovip.servicio_itinerario v ON v.id_servicio = s.id_servicio AND v.segmento = 1
            LEFT JOIN Eurovip.servicio_origen so    ON so.id_servicio = s.id_servicio
            LEFT JOIN Eurovip.servicio_destino sdx  ON sdx.id_servicio = s.id_servicio   -- destino de la oferta (FASE 11)
            LEFT JOIN Eurovip.estado_oferta eo      ON eo.id_estado_oferta = s.id_estado_oferta   -- estado: Confirmada, Bajo petición… (CAMBIO 131)
            WHERE s.id_tipo_servicio IN @tipos AND s.id_idioma = 'ES'";

        private const string Columnas = @"
            s.id_servicio AS Id_Servicio, s.id_contenedor_inicio AS Id_Contenedor_Inicio, s.nombre AS Nombre, a.id_alojamiento AS Id_Alojamiento, a.nombre AS Hotel, a.caratula AS Caratula,
            COALESCE(sdx.destino, a.id_destino) AS Destino, COALESCE(sdx.id_pais_destino, a.id_pais) AS Id_Pais, sd.id_regimen AS Id_Regimen, r.descripcion AS Regimen,
            sd.desde AS Desde, sd.hasta AS Hasta, ISNULL(sd.noches, s.noches) AS Noches, s.id_campanya AS Id_Campanya, ca.nombre AS Campanya,
            s.id_moneda AS Id_Moneda, s.precio_base AS Precio_Base, s.descuento AS Descuento, Eurovip.fnTotalTasa(s.id_servicio) AS Tasas,
            Eurovip.fnPrecioWeb(s.id_servicio) AS PrecioWeb, COALESCE(v.origen, so.origen) AS Origen,
            (SELECT COUNT(*) FROM Eurovip.servicio_itinerario x WHERE x.id_servicio = s.id_servicio) AS Vuelos,
            (SELECT COUNT(*) FROM Eurovip.servicio_habitacion h WHERE h.id_servicio = s.id_servicio) AS Habitaciones,
            (SELECT SUM(h.cupo) FROM Eurovip.servicio_habitacion h WHERE h.id_servicio = s.id_servicio AND h.cupo IS NOT NULL) AS Cupo_Total,
            (SELECT SUM(h.cupo_vendido) FROM Eurovip.servicio_habitacion h WHERE h.id_servicio = s.id_servicio) AS Cupo_Vendido,
            s.activo AS Activo, s.codigo AS Codigo, s.codigo_interno AS Codigo_Interno, s.usuario AS Usuario, p.nombre AS Proveedor, s.peso AS Peso, s.precio_proveedor AS Precio_Proveedor,
            s.id_estado_oferta AS Id_Estado, eo.nombre AS Estado_Oferta";

        /// <summary>
        /// Pedido de la usuaria: «si se busca por destino, organiza los hoteles por prioridad; si no hay prioridad, no hagas nada».
        /// Con un destino elegido y el orden por defecto (fecha), si alguna oferta del destino tiene prioridad (peso) se ordena como la web
        /// (prioridad 1, 2, 3… y luego precio). Si ninguna tiene, queda el orden de siempre. Un orden elegido a propósito no se toca.
        /// </summary>
        private static async Task<string?> OrdenEfectivoAsync(SqlConnection cn, OfertaFiltro f, string filtro, DynamicParameters p)
        {
            if (string.IsNullOrWhiteSpace(f.Destino) || !(string.IsNullOrEmpty(f.Orden) || f.Orden == "fecha")) return f.Orden;
            var hay = await cn.ExecuteScalarAsync<int?>($"SELECT TOP 1 1 {Base} {filtro} AND s.peso IS NOT NULL", p);
            return hay == 1 ? "prioridad" : f.Orden;
        }

        public async Task<(IEnumerable<OfertaItem> Items, int Total)> ListarAsync(OfertaFiltro f)
        {
            var tam = Math.Clamp(f.Tam, 10, 100);
            var pagina = Math.Max(1, f.Pagina);
            var p = new DynamicParameters();
            var filtro = Filtro(f, p);
            using var cn = _db.Conexion();
            var orden = (await OrdenEfectivoAsync(cn, f, filtro, p)) switch
            {
                "precio" => "Eurovip.fnPrecioWeb(s.id_servicio), sd.desde",
                "hotel" => "a.nombre, sd.desde",
                "recientes" => "s.id_servicio DESC",
                // como en la web: prioridad 1, 2, 3… y después de menor a mayor precio
                "prioridad" => "CASE WHEN s.peso IS NULL THEN 1 ELSE 0 END, s.peso, Eurovip.fnPrecioWeb(s.id_servicio), sd.desde",
                _ => "sd.desde, a.nombre, s.id_servicio"
            };
            p.Add("offset", (pagina - 1) * tam); p.Add("tam", tam);

            using var m = await cn.QueryMultipleAsync($@"
                SELECT COUNT(*) {Base} {filtro};
                SELECT {Columnas} {Base} {filtro} ORDER BY {orden} OFFSET @offset ROWS FETCH NEXT @tam ROWS ONLY;", p);
            var total = await m.ReadSingleAsync<int>();
            return (await m.ReadAsync<OfertaItem>(), total);
        }

        /// <summary>Vista «Por hotel»: un resumen por hotel con los mismos filtros de la lista (máx. 500 hoteles).</summary>
        public async Task<int> EstadoHotelAsync(int aloj, string? tipo, int? idEstado)
        {
            using var cn = _db.Conexion();
            return await cn.ExecuteAsync(@"
                UPDATE s SET id_estado_oferta = @idEstado
                  FROM Eurovip.servicio s JOIN Eurovip.servicio_detalle sd ON sd.id_servicio = s.id_servicio AND sd.secuencia = 1
                 WHERE sd.id_alojamiento = @aloj AND s.id_idioma = 'ES' AND s.id_tipo_servicio = @tipo", new { aloj, tipo = TipoDe(tipo), idEstado });
        }

        /// <summary>26/11/2026: contenedor de la Home donde sale el destino de este hotel (todas sus fechas); null = automático, por destino.
        /// Devuelve un error en texto o null si salió bien; refresca las tarjetas de la Home.</summary>
        public async Task<string?> ContenedorHotelAsync(int aloj, string? tipo, int? idContenedor)
        {
            using var cn = _db.Conexion();
            await cn.OpenAsync();
            if (idContenedor is int c && await cn.ExecuteScalarAsync<int>("SELECT COUNT(1) FROM Eurovip.contenedores WHERE id_contenedor = @c AND id_idioma = 'es' AND estado = 1" + await HomePorWeb.SoloGeneralAsync(cn), new { c }) == 0)
                return "Ese contenedor no existe.";
            var ids = (await cn.QueryAsync<int>(@"SELECT s.id_servicio FROM Eurovip.servicio s JOIN Eurovip.servicio_detalle sd ON sd.id_servicio = s.id_servicio AND sd.secuencia = 1
                                                   WHERE sd.id_alojamiento = @aloj AND s.id_idioma = 'ES' AND s.id_tipo_servicio = @tipo", new { aloj, tipo = TipoDe(tipo) })).ToList();
            if (ids.Count == 0) return "Ese hotel no tiene fechas cargadas.";
            var claves = await ClavesVitrinaAsync(cn, null, ids);
            await cn.ExecuteAsync("UPDATE Eurovip.servicio SET id_contenedor_inicio = @idContenedor WHERE id_servicio IN @ids", new { idContenedor, ids });
            await RefrescarVitrinaAsync(claves);
            return null;
        }

        public async Task<IEnumerable<OfertaHotel>> HotelesAsync(OfertaFiltro f)
        {
            var p = new DynamicParameters();
            var filtro = Filtro(f, p);
            using var cn = _db.Conexion();
            var orden = (await OrdenEfectivoAsync(cn, f, filtro, p)) switch
            {
                "precio" => "MIN(Eurovip.fnPrecioWeb(s.id_servicio))",
                "recientes" => "MAX(s.id_servicio) DESC",
                "prioridad" => "CASE WHEN MIN(s.peso) IS NULL THEN 1 ELSE 0 END, MIN(s.peso), MIN(Eurovip.fnPrecioWeb(s.id_servicio))",
                "fecha" => "MIN(sd.desde), MAX(a.nombre)",
                _ => "MAX(a.nombre)"
            };
            return await cn.QueryAsync<OfertaHotel>($@"
                SELECT TOP 500 a.id_alojamiento AS Id_Alojamiento, MAX(a.nombre) AS Hotel, MAX(a.caratula) AS Caratula,
                       MAX(COALESCE(sdx.destino, a.id_destino)) AS Destino, COUNT(*) AS Ofertas,
                       SUM(CASE WHEN s.activo = 1 THEN 1 ELSE 0 END) AS Activas,
                       SUM(CASE WHEN v.id_servicio IS NOT NULL THEN 1 ELSE 0 END) AS ConVuelo,
                       MIN(sd.desde) AS Primera, MAX(sd.desde) AS Ultima,
                       MIN(Eurovip.fnPrecioWeb(s.id_servicio)) AS PrecioDesde, MAX(Eurovip.fnPrecioWeb(s.id_servicio)) AS PrecioHasta,
                       MAX(s.id_moneda) AS Id_Moneda, MIN(s.peso) AS Peso,
                       COUNT(DISTINCT ISNULL(s.id_estado_oferta, 0)) AS Estados, MAX(s.id_estado_oferta) AS Id_Estado, MAX(eo.nombre) AS Estado_Oferta,
                       SUM(CASE WHEN s.id_estado_oferta IS NULL THEN 1 ELSE 0 END) AS SinEstado,
                       STRING_AGG(CAST(sd.id_regimen AS varchar(max)), ',') AS Regimenes,
                       MAX(NULLIF(s.codigo_interno, '')) AS Codigo_Interno, COUNT(DISTINCT NULLIF(s.codigo_interno, '')) AS Codigos_Internos
                {Base} {filtro}
                GROUP BY a.id_alojamiento ORDER BY {orden}", p);
        }

        /// <summary>Todas las ofertas de un hotel (con los filtros de la lista) para su calendario, por fecha de entrada.</summary>
        public async Task<IEnumerable<OfertaItem>> CalendarioAsync(int hotel, OfertaFiltro f)
        {
            var p = new DynamicParameters();
            var filtro = Filtro(f, p) + " AND a.id_alojamiento = @hotel";
            p.Add("hotel", hotel);
            using var cn = _db.Conexion();
            return await cn.QueryAsync<OfertaItem>($@"
                SELECT TOP 3000 {Columnas} {Base} {filtro} ORDER BY sd.desde, Eurovip.fnPrecioWeb(s.id_servicio)", p);
        }

        /// <summary>WHERE de la lista (lo comparten Listar, Hoteles y Calendario).</summary>
        private static string Filtro(OfertaFiltro f, DynamicParameters p)
        {
            var where = new List<string>();
            if (!string.IsNullOrWhiteSpace(f.Q))
            {
                where.Add("(a.nombre LIKE @q OR COALESCE(sdx.destino, a.id_destino) LIKE @q OR s.codigo LIKE @q OR s.codigo_interno LIKE @q OR p.nombre LIKE @q OR s.nombre LIKE @q OR ca.nombre LIKE @q OR CAST(s.id_servicio AS varchar(12)) = @qx OR CAST(a.id_alojamiento AS varchar(12)) = @qx)");
                p.Add("q", $"%{f.Q.Trim()}%"); p.Add("qx", f.Q.Trim());
            }
            if (!string.IsNullOrWhiteSpace(f.Destino)) { where.Add("COALESCE(sdx.destino, a.id_destino) = @destino"); p.Add("destino", f.Destino); }
            if (f.Campanya is > 0) { where.Add("s.id_campanya = @campanya"); p.Add("campanya", f.Campanya); }
            if (f.Estado is 0 or 1) { where.Add("s.activo = @estado"); p.Add("estado", f.Estado == 1); }
            if (f.EstadoOferta == -1) where.Add("s.id_estado_oferta IS NULL");
            else if (f.EstadoOferta is > 0) { where.Add("s.id_estado_oferta = @estadoOferta"); p.Add("estadoOferta", f.EstadoOferta); }
            if (f.Vuelo == 1) where.Add("v.id_servicio IS NOT NULL");
            if (f.Vuelo == 0) where.Add("v.id_servicio IS NULL");
            if (f.Desde is not null) { where.Add("sd.desde >= @desde"); p.Add("desde", f.Desde.Value.Date); }
            if (f.Hasta is not null) { where.Add("sd.desde <= @hasta"); p.Add("hasta", f.Hasta.Value.Date); }
            if (!string.IsNullOrEmpty(f.SoloMias)) where.Add(f.SoloMias);   // CAMBIO 150: usuario limitado = solo sus cargas
            if (!f.Pasadas && f.Desde is null) where.Add("sd.desde >= CAST(GETDATE() AS date)");
            p.Add("tipos", new[] { TipoDe(f.Tipo) });
            return where.Count > 0 ? " AND " + string.Join(" AND ", where) : "";
        }

        public async Task<OfertaEstadisticas> EstadisticasAsync(string? tipo = null, string? soloMias = null)   // CAMBIO 150: soloMias = condición de usuario limitado
        {
            using var cn = _db.Conexion();
            return await cn.QuerySingleAsync<OfertaEstadisticas>($@"
                SELECT COUNT(*) AS Total,
                       ISNULL(SUM(CASE WHEN s.activo = 1 THEN 1 ELSE 0 END), 0) AS Activas,
                       ISNULL(SUM(CASE WHEN s.activo = 1 AND sd.desde >= CAST(GETDATE() AS date) THEN 1 ELSE 0 END), 0) AS Futuras,
                       COUNT(DISTINCT a.id_alojamiento) AS Hoteles,
                       ISNULL(SUM(CASE WHEN v.id_servicio IS NOT NULL THEN 1 ELSE 0 END), 0) AS ConVuelo,
                       MIN(CASE WHEN s.activo = 1 AND sd.desde >= CAST(GETDATE() AS date) THEN Eurovip.fnPrecioWeb(s.id_servicio) END) AS PrecioDesde
                {Base}{(string.IsNullOrEmpty(soloMias) ? "" : " AND " + soloMias)}", new { tipos = TiposDe(tipo) });
        }

        public async Task<OfertaDetalle?> ObtenerAsync(int id)
        {
            using var cn = _db.Conexion();
            var o = await cn.QueryFirstOrDefaultAsync<OfertaDetalle>(
                $"SELECT {Columnas}, s.id_Proveedor AS Id_Proveedor, COALESCE(v.id_pais_origen, so.id_pais_origen) AS Id_Pais_Origen {Base} AND s.id_servicio = @id", new { id, tipos = Tipos });
            if (o is null) return null;
            using var m = await cn.QueryMultipleAsync(@"
                SELECT ah.id_habitacion AS Id_Habitacion, ah.nombre AS Nombre, ah.id_tipo_habitacion AS Id_Tipo_Habitacion, sh.precio AS Precio,
                       sh.cupo AS Cupo, sh.cupo_vendido AS Vendidas
                FROM Eurovip.servicio_habitacion sh
                JOIN Eurovip.alojamiento_habitacion ah ON ah.id_alojamiento = sh.id_alojamiento AND ah.id_habitacion = sh.id_habitacion AND ah.id_idioma = sh.id_idioma
                WHERE sh.id_servicio = @id ORDER BY sh.precio, ah.nombre;
                SELECT id_tasa AS Id_Tasa, valor AS Valor FROM Eurovip.servicio_tasa WHERE id_Servicio = @id ORDER BY id_tasa;
                SELECT x.Secuencia, x.Tipo, x.Nota1 FROM Eurovip.servicio s
                JOIN Eurovip.servicio_descripcion sd ON sd.codigo = s.codigo AND sd.id_idioma = s.id_idioma
                CROSS APPLY (VALUES (CAST(1 AS smallint), CAST('Incluye' AS varchar(20)), sd.incluye), (CAST(2 AS smallint), 'No incluye', sd.no_incluye),
                                    (CAST(3 AS smallint), 'Condiciones', sd.nota), (CAST(4 AS smallint), 'Oferta', sd.oferta_especial)) x (Secuencia, Tipo, Nota1)
                WHERE s.id_servicio = @id AND ISNULL(x.Nota1, '') <> '' ORDER BY x.Secuencia;
                SELECT segmento, id_proveedor, id_estacion_origen, id_estacion_destino, vuelo, fecha_salida, hora_salida, fecha_regreso, hora_regreso
                FROM Eurovip.servicio_itinerario WHERE id_servicio = @id ORDER BY segmento;", new { id });
            o.HabitacionesDetalle = (await m.ReadAsync<OfertaHabitacionDetalle>()).ToList();
            o.TasasDetalle = (await m.ReadAsync<OfertaTasa>()).ToList();
            o.Notas = (await m.ReadAsync<OfertaNota>()).ToList();
            o.VuelosDetalle = (await m.ReadAsync<OfertaVuelo>()).ToList();
            return o;
        }

        /// <summary>Edita UNA salida: precio, descuento, campaña, régimen, fechas, habitaciones y suplementos.</summary>
        public async Task<string?> EditarAsync(OfertaEditarDto d)
        {
            using var cn = _db.Conexion();
            await cn.OpenAsync();
            using var tx = cn.BeginTransaction();
            var actual = await cn.QueryFirstOrDefaultAsync<(int Aloj, short Camp)>(
                "SELECT sd.id_alojamiento, s.id_campanya FROM Eurovip.servicio s JOIN Eurovip.servicio_detalle sd ON sd.id_servicio = s.id_servicio AND sd.secuencia = 1 WHERE s.id_servicio = @id AND s.id_tipo_servicio IN ('OFERTA', 'PAQUETES')",
                new { id = d.Id_Servicio }, tx);
            if (actual.Aloj == 0) return "Esa oferta ya no existe.";
            if (d.Habitaciones.Count == 0) return "Deja al menos una habitación.";
            if (await cn.ExecuteScalarAsync<int>("SELECT COUNT(1) FROM Eurovip.campanya WHERE id_campanya = @c AND id_idioma = 'ES'", new { c = d.Id_Campanya }, tx) == 0)
                return "Esa campaña no existe.";

            if (d.CambiarContenedor && d.Id_Contenedor_Inicio is int idCont
                && await cn.ExecuteScalarAsync<int>("SELECT COUNT(1) FROM Eurovip.contenedores WHERE id_contenedor = @c AND id_idioma = 'es' AND estado = 1" + await HomePorWeb.SoloGeneralAsync(cn, tx: tx), new { c = idCont }, tx) == 0)
                return "Ese contenedor no existe.";
            var claves = await ClavesVitrinaAsync(cn, tx, new[] { d.Id_Servicio });
            var tasas = d.Suplementos.Sum(x => x.Valor);

            // ---- Punto 7: nombre, moneda, proveedor, origen, código de la carga y textos ----
            var cab = await cn.QueryFirstAsync<(string? Codigo, string Tipo)>("SELECT codigo, id_tipo_servicio FROM Eurovip.servicio WHERE id_servicio = @id", new { id = d.Id_Servicio }, tx);
            if (d.Id_Moneda is not null)
            {
                var (moneda, malMoneda) = CatalogoCargas.Moneda(d.Id_Moneda, await CatalogoCargas.MonedasAsync(cn, tx));
                if (malMoneda is not null) return malMoneda;
                d.Id_Moneda = moneda;
            }
            if (!string.IsNullOrWhiteSpace(d.Id_Proveedor) && await cn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Eurovip.proveedor WHERE id_proveedor = @p", new { p = d.Id_Proveedor.Trim() }, tx) == 0)
                return $"El proveedor «{d.Id_Proveedor}» no existe.";
            await cn.ExecuteAsync(@"UPDATE Eurovip.servicio SET nombre = ISNULL(@nombre, nombre), id_moneda = ISNULL(@moneda, id_moneda),
                                        id_Proveedor = ISNULL(@prov, id_Proveedor) WHERE id_servicio = @id",
                new { id = d.Id_Servicio, nombre = string.IsNullOrWhiteSpace(d.Nombre) ? null : d.Nombre.Trim(), moneda = d.Id_Moneda,
                      prov = string.IsNullOrWhiteSpace(d.Id_Proveedor) ? null : d.Id_Proveedor.Trim() }, tx);
            if (d.CambiarOrigen)
            {
                var pais = (d.Id_Pais_Origen ?? "").Trim().ToUpperInvariant(); var ciudad = (d.Origen ?? "").Trim();
                await cn.ExecuteAsync("DELETE FROM Eurovip.servicio_origen WHERE id_servicio = @id", new { id = d.Id_Servicio }, tx);
                if (ciudad != "")
                {
                    if (pais.Length != 2) return "Elige el país de origen.";
                    await cn.ExecuteAsync("INSERT INTO Eurovip.servicio_origen (id_servicio, id_pais_origen, origen) VALUES (@id, @pais, @ciudad)", new { id = d.Id_Servicio, pais, ciudad }, tx);
                }
            }
            var codigo = cab.Codigo;
            // Código de la carga (código servicio): se puede renombrar si ninguna otra carga lo usa. NO es el código interno.
            var nuevoCodigo = string.IsNullOrWhiteSpace(d.Codigo) ? null : d.Codigo.Trim();
            if (nuevoCodigo is not null && !string.Equals(nuevoCodigo, cab.Codigo?.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                if (await cn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Eurovip.servicio WHERE codigo = @nuevoCodigo", new { nuevoCodigo }, tx) > 0)
                    return $"El código de carga «{nuevoCodigo}» ya lo usa otra carga.";
                // el código es de TODA la carga: todas sus fechas y sus textos pasan al nuevo
                await cn.ExecuteAsync(@"UPDATE Eurovip.servicio SET codigo = @nuevo WHERE codigo = @viejo AND id_tipo_servicio = @tipo;
                                        UPDATE Eurovip.servicio_descripcion SET codigo = @nuevo WHERE codigo = @viejo;",
                    new { nuevo = nuevoCodigo, viejo = cab.Codigo, tipo = cab.Tipo }, tx);
                codigo = nuevoCodigo;
            }
            // CAMBIO 128: código interno (servicio.codigo_interno) de toda la carga: letras y números, único en todos los productos
            var interno = CodigoInterno.Limpiar(d.CodigoInterno);
            var internoAntes = await cn.ExecuteScalarAsync<string?>("SELECT codigo_interno FROM Eurovip.servicio WHERE id_servicio = @id", new { id = d.Id_Servicio }, tx);
            if (!string.Equals(interno, internoAntes?.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                if (interno is not null)
                {
                    if (CodigoInterno.ErrorFormato(interno) is string malF) return malF;
                    if (await CodigoInterno.UsadoPorAsync(cn, interno, cab.Tipo, codigo, tx) is var (prod, nom))
                        return $"El código interno «{interno}» ya lo usa «{nom}» en {(CodigoInterno.Productos.TryGetValue(prod, out var t) ? t : prod)}.";
                }
                if (!string.IsNullOrWhiteSpace(codigo))
                    await cn.ExecuteAsync("UPDATE Eurovip.servicio SET codigo_interno = @interno WHERE codigo = @codigo AND id_tipo_servicio = @tipo",
                        new { interno, codigo, tipo = cab.Tipo }, tx);
                else
                    await cn.ExecuteAsync("UPDATE Eurovip.servicio SET codigo_interno = @interno WHERE id_servicio = @id", new { interno, id = d.Id_Servicio }, tx);
            }
            if (d.Textos is not null && !string.IsNullOrWhiteSpace(codigo))
            {
                await GuardarTextosAsync(cn, tx, codigo, d.Textos);
                // 04/12/2026: los textos que cambiaron se ponen también en las demás cargas de este hotel (mismo tipo)
                if (d.TextosTodasCampos is { Count: > 0 })
                    await TextosEnCargasDelHotelAsync(cn, tx, actual.Aloj, cab.Tipo, codigo, d.Textos, d.TextosTodasCampos);
            }
            // CAMBIO 132 «Bloques de hoteles»: las habitaciones se borran y se vuelven a crear; lo VENDIDO se conserva siempre.
            // No se puede quitar una habitación que ya tiene ventas ni dejarle un cupo menor que lo vendido.
            var vendidas = (await cn.QueryAsync<(int Hab, int Vendidas, string? Nombre)>(@"
                SELECT sh.id_habitacion, sh.cupo_vendido, ah.nombre FROM Eurovip.servicio_habitacion sh
                LEFT JOIN Eurovip.alojamiento_habitacion ah ON ah.id_alojamiento = sh.id_alojamiento AND ah.id_habitacion = sh.id_habitacion AND ah.id_idioma = sh.id_idioma
                WHERE sh.id_servicio = @id", new { id = d.Id_Servicio }, tx)).GroupBy(x => x.Hab).ToDictionary(g => g.Key, g => g.First());
            foreach (var (hab, v) in vendidas.Where(x => x.Value.Vendidas > 0))
            {
                var nueva = d.Habitaciones.FirstOrDefault(x => x.Id_Habitacion == hab);
                if (nueva is null) return $"La habitación «{v.Nombre ?? "#" + hab}» ya tiene {v.Vendidas} vendida(s): no se puede quitar de esta oferta.";
                if (nueva.Cupo is int c && c < v.Vendidas) return $"La habitación «{v.Nombre ?? "#" + hab}» ya tiene {v.Vendidas} vendida(s): el cupo no puede ser menor que {v.Vendidas}.";
            }
            await cn.ExecuteAsync(@"
                UPDATE Eurovip.servicio SET precio_base = @pb, descuento = @desc, id_campanya = @camp, activo = @activo, noches = @noches,
                       peso = @peso, precio_proveedor = @prov, id_estado_oferta = @est WHERE id_servicio = @id;
                -- CAMBIO 131: «el mismo estado en todas las fechas de este hotel»
                IF @estTodas = 1
                    UPDATE s SET id_estado_oferta = @est
                      FROM Eurovip.servicio s JOIN Eurovip.servicio_detalle sd ON sd.id_servicio = s.id_servicio AND sd.secuencia = 1
                     WHERE sd.id_alojamiento = @aloj AND s.id_idioma = 'ES' AND s.id_servicio <> @id
                       AND s.id_tipo_servicio = (SELECT id_tipo_servicio FROM Eurovip.servicio WHERE id_servicio = @id);
                -- 26/11/2026: contenedor de la Home elegido para el hotel (todas sus fechas); NULL = automático
                IF @cambiarCont = 1
                    UPDATE s SET id_contenedor_inicio = @cont
                      FROM Eurovip.servicio s JOIN Eurovip.servicio_detalle sd ON sd.id_servicio = s.id_servicio AND sd.secuencia = 1
                     WHERE sd.id_alojamiento = @aloj AND s.id_idioma = 'ES'
                       AND s.id_tipo_servicio = (SELECT id_tipo_servicio FROM Eurovip.servicio WHERE id_servicio = @id);
                -- «Aplicar a todas las fechas de este hotel»: las demás ofertas/paquetes del mismo hotel y tipo
                IF @todas = 1
                    UPDATE s SET peso = @peso, precio_proveedor = @prov
                      FROM Eurovip.servicio s JOIN Eurovip.servicio_detalle sd ON sd.id_servicio = s.id_servicio AND sd.secuencia = 1
                     WHERE sd.id_alojamiento = @aloj AND s.id_idioma = 'ES' AND s.id_servicio <> @id
                       AND s.id_tipo_servicio = (SELECT id_tipo_servicio FROM Eurovip.servicio WHERE id_servicio = @id);
                UPDATE Eurovip.servicio_detalle SET id_regimen = @reg, desde = @desde, hasta = DATEADD(DAY, @noches, @desde), noches = @noches
                WHERE id_servicio = @id AND secuencia = 1;
                DELETE FROM Eurovip.servicio_habitacion WHERE id_servicio = @id;
                DELETE FROM Eurovip.servicio_tasa WHERE id_Servicio = @id;",
                new { id = d.Id_Servicio, pb = d.PrecioTotal - tasas, desc = d.Descuento, camp = d.Id_Campanya, activo = d.Activo, noches = d.Noches, reg = d.Id_Regimen, desde = d.Desde.Date,
                      peso = d.Peso, prov = d.Precio_Proveedor, todas = d.PrioridadTodas, aloj = actual.Aloj, est = d.Id_Estado, estTodas = d.EstadoTodas,
                      cambiarCont = d.CambiarContenedor, cont = d.Id_Contenedor_Inicio }, tx);
            foreach (var h in d.Habitaciones.DistinctBy(x => x.Id_Habitacion))
            {
                await cn.ExecuteAsync("Eurovip.InsertarServicioHabitacion",
                    new { Id_Servicio = d.Id_Servicio, Secuencia = 1, Id_Alojamiento = actual.Aloj, Id_Idioma = Idioma, h.Id_Habitacion, h.Precio }, tx, commandType: CommandType.StoredProcedure);
                var vend = vendidas.TryGetValue(h.Id_Habitacion, out var vv) ? vv.Vendidas : 0;
                if (h.Cupo is not null || vend > 0)
                    await cn.ExecuteAsync("UPDATE Eurovip.servicio_habitacion SET cupo = @cupo, cupo_vendido = @vend WHERE id_servicio = @id AND id_habitacion = @hab",
                        new { cupo = h.Cupo, vend, id = d.Id_Servicio, hab = h.Id_Habitacion }, tx);
            }
            foreach (var s in d.Suplementos.Where(x => !string.IsNullOrWhiteSpace(x.Id_Tasa)).DistinctBy(x => x.Id_Tasa))
                await cn.ExecuteAsync("Eurovip.spInsertaServicioSuplemento",
                    new { numeroServicio = d.Id_Servicio, nombreSuplemento = s.Id_Tasa, codigoIdioma = Idioma, valor = s.Valor }, tx, commandType: CommandType.StoredProcedure);
            // Si cambia la fecha, los vuelos se mueven igual (mismo desfase de días)
            await cn.ExecuteAsync(@"
                DECLARE @dif int = DATEDIFF(DAY, (SELECT MIN(fecha_salida) FROM Eurovip.servicio_itinerario WHERE id_servicio = @id), @desde);
                IF @dif IS NOT NULL AND @dif <> 0
                    UPDATE Eurovip.servicio_itinerario SET fecha_salida = DATEADD(DAY, @dif, fecha_salida), fecha_regreso = DATEADD(DAY, @dif, fecha_regreso) WHERE id_servicio = @id;",
                new { id = d.Id_Servicio, desde = d.Desde.Date }, tx);
            claves.AddRange(await ClavesVitrinaAsync(cn, tx, new[] { d.Id_Servicio }));
            tx.Commit();
            await RefrescarVitrinaAsync(claves);
            return null;
        }

        /// <summary>Textos de una carga (una fila de servicio_descripcion por código): crea o reemplaza los 4 textos.</summary>
        internal static async Task GuardarTextosAsync(SqlConnection cn, SqlTransaction tx, string codigo, CargaTextosDto t)
        {
            static string? N(string? x) => EuroVip.Services.InfoCliente.Limpiar(x);   // HTML de la barra de formato: saneado (lista blanca)
            await cn.ExecuteAsync(@"
                IF EXISTS (SELECT 1 FROM Eurovip.servicio_descripcion WHERE codigo = @codigo AND id_idioma = 'ES')
                    UPDATE Eurovip.servicio_descripcion SET incluye = @inc, no_incluye = @noinc, nota = @nota, oferta_especial = @ofe
                     WHERE codigo = @codigo AND id_idioma = 'ES';
                ELSE IF COALESCE(@inc, @noinc, @nota, @ofe) IS NOT NULL
                    INSERT INTO Eurovip.servicio_descripcion (codigo, id_idioma, nota, incluye, no_incluye, oferta_especial)
                    VALUES (@codigo, 'ES', @nota, @inc, @noinc, @ofe);",
                new { codigo, inc = N(t.Incluye), noinc = N(t.No_Incluye), nota = EuroVip.Services.InfoCliente.Empacar(t.Nota, t.Documentacion, t.Importante), ofe = N(t.Oferta_Especial) }, tx);
        }

        /// <summary>
        /// 04/12/2026: copia a las DEMÁS cargas del mismo hotel y tipo solo los textos indicados (los que cambiaron en la edición).
        /// Columnas fijas por lista blanca: nada de lo que manda la pantalla llega al SQL como nombre de columna.
        /// </summary>
        private static async Task TextosEnCargasDelHotelAsync(SqlConnection cn, SqlTransaction tx, int aloj, string tipo, string codigo, CargaTextosDto t, IEnumerable<string> campos)
        {
            static string? N(string? x) => EuroVip.Services.InfoCliente.Limpiar(x);
            var valores = new Dictionary<string, (string Columna, string? Valor)>(StringComparer.OrdinalIgnoreCase)
            {
                ["Incluye"] = ("incluye", N(t.Incluye)),
                ["No_Incluye"] = ("no_incluye", N(t.No_Incluye)),
                ["Nota"] = ("nota", EuroVip.Services.InfoCliente.Empacar(t.Nota, t.Documentacion, t.Importante)),
                ["Oferta_Especial"] = ("oferta_especial", N(t.Oferta_Especial)),
            };
            var elegidos = campos.Where(valores.ContainsKey).Select(c => valores[c]).DistinctBy(x => x.Columna).ToList();
            if (elegidos.Count == 0) return;
            var codigos = (await cn.QueryAsync<string>(@"
                SELECT DISTINCT LTRIM(RTRIM(s.codigo)) FROM Eurovip.servicio s
                  JOIN Eurovip.servicio_detalle sd ON sd.id_servicio = s.id_servicio AND sd.secuencia = 1
                 WHERE sd.id_alojamiento = @aloj AND s.id_idioma = 'ES' AND s.id_tipo_servicio = @tipo
                   AND s.codigo IS NOT NULL AND LTRIM(RTRIM(s.codigo)) <> '' AND LTRIM(RTRIM(s.codigo)) <> LTRIM(RTRIM(@codigo))",
                new { aloj, tipo, codigo }, tx)).ToList();
            if (codigos.Count == 0) return;
            var p = new DynamicParameters();
            for (var i = 0; i < elegidos.Count; i++) p.Add("v" + i, elegidos[i].Valor);
            var set = string.Join(", ", elegidos.Select((x, i) => $"{x.Columna} = @v{i}"));
            var cols = string.Join(", ", elegidos.Select(x => x.Columna));
            var vals = string.Join(", ", elegidos.Select((_, i) => "@v" + i));
            var hayAlgo = vals;   // si todos los copiados están vacíos, en una carga sin fila no se crea nada
            foreach (var c in codigos)
            {
                p.Add("codigo", c);
                await cn.ExecuteAsync($@"
                    IF EXISTS (SELECT 1 FROM Eurovip.servicio_descripcion WHERE codigo = @codigo AND id_idioma = 'ES')
                        UPDATE Eurovip.servicio_descripcion SET {set} WHERE codigo = @codigo AND id_idioma = 'ES';
                    ELSE IF COALESCE({hayAlgo}, NULL) IS NOT NULL
                        INSERT INTO Eurovip.servicio_descripcion (codigo, id_idioma, {cols}) VALUES (@codigo, 'ES', {vals});", p, tx);
            }
        }

        public async Task<int> LoteAsync(OfertaLoteDto d)
        {
            if (d.Ids.Count == 0) return 0;
            using var cn = _db.Conexion();
            await cn.OpenAsync();
            var claves = await ClavesVitrinaAsync(cn, null, d.Ids);
            var n = await cn.ExecuteAsync(@"
                UPDATE Eurovip.servicio SET
                    activo = COALESCE(@activo, activo),
                    precio_base = precio_base + ISNULL(@ajuste, 0),
                    descuento = COALESCE(@descuento, descuento)
                WHERE id_servicio IN @ids AND id_tipo_servicio IN ('OFERTA', 'PAQUETES')",
                new { activo = d.Activo, ajuste = d.AjustePrecio, descuento = d.Descuento, ids = d.Ids });
            await RefrescarVitrinaAsync(claves);
            return n;
        }

        public async Task<int> EliminarAsync(IEnumerable<int> ids)
        {
            var lista = ids.Distinct().ToList();
            if (lista.Count == 0) return 0;
            using var cn = _db.Conexion();
            await cn.OpenAsync();
            var claves = await ClavesVitrinaAsync(cn, null, lista);
            using var tx = cn.BeginTransaction();
            var validos = (await cn.QueryAsync<int>("SELECT id_servicio FROM Eurovip.servicio WHERE id_servicio IN @lista AND id_tipo_servicio IN ('OFERTA', 'PAQUETES')", new { lista }, tx)).ToList();
            foreach (var id in validos)
                await cn.ExecuteAsync("Eurovip.spEliminaServicio", new { idServicio = id }, tx, commandType: CommandType.StoredProcedure);
            tx.Commit();
            await RefrescarVitrinaAsync(claves);
            return validos.Count;
        }

        public async Task<IEnumerable<OfertaHabitacionDetalle>> HabitacionesAsync(int idAlojamiento)
        {
            using var cn = _db.Conexion();
            return await cn.QueryAsync<OfertaHabitacionDetalle>(@"
                SELECT id_habitacion AS Id_Habitacion, nombre AS Nombre, id_tipo_habitacion AS Id_Tipo_Habitacion, precio AS Precio
                FROM Eurovip.alojamiento_habitacion WHERE id_alojamiento = @idAlojamiento AND id_idioma = 'ES' ORDER BY id_habitacion",
                new { idAlojamiento });
        }

        public async Task<IEnumerable<Opcion>> DestinosConOfertasAsync(string? tipo = null)
        {
            using var cn = _db.Conexion();
            return await cn.QueryAsync<Opcion>($@"
                SELECT COALESCE(sdx.destino, a.id_destino) AS Valor, COALESCE(sdx.destino, a.id_destino) AS Texto, CAST(COUNT(*) AS varchar(10)) AS Extra {Base}
                GROUP BY COALESCE(sdx.destino, a.id_destino) ORDER BY COALESCE(sdx.destino, a.id_destino)", new { tipos = TiposDe(tipo) });
        }

        public async Task<List<VitrinaClave>> ClavesVitrinaAsync(SqlConnection cn, SqlTransaction? tx, IEnumerable<int> ids) =>
            (await cn.QueryAsync<VitrinaClave>(@"
                SELECT DISTINCT s.id_campanya AS Id_Campanya, s.id_moneda AS Id_Moneda,
                       COALESCE(v.id_pais_origen, so.id_pais_origen) AS Id_Pais_Origen, COALESCE(v.origen, so.origen) AS Origen,
                       a.id_pais AS Id_Pais, a.id_destino AS Id_Destino, s.id_tipo_servicio AS Id_Tipo_Servicio
                FROM Eurovip.servicio s
                JOIN Eurovip.servicio_detalle sd ON sd.id_servicio = s.id_servicio AND sd.secuencia = 1
                JOIN Eurovip.alojamiento a ON a.id_alojamiento = sd.id_alojamiento AND a.id_idioma = sd.id_idioma
                LEFT JOIN Eurovip.servicio_itinerario v ON v.id_servicio = s.id_servicio AND v.segmento = 1
                LEFT JOIN Eurovip.servicio_origen so ON so.id_servicio = s.id_servicio
                WHERE s.id_servicio IN @ids AND s.id_tipo_servicio IN ('OFERTA', 'PAQUETES')
                  AND COALESCE(v.origen, so.origen) IS NOT NULL", new { ids = ids.ToList() }, tx)).ToList();

        /// <summary>Recalcula la vitrina web de hoteles para cada combinación afectada (fuera de transacción).</summary>
        public async Task RefrescarVitrinaAsync(IEnumerable<VitrinaClave> claves)
        {
            using var cn = _db.Conexion();
            foreach (var k in claves.Distinct())
            {
                try
                {
                    await cn.ExecuteAsync("Eurovip.spActualizaAlojamientoDestino", new
                    {
                        idIdioma = Idioma, idTipoServicio = k.Id_Tipo_Servicio, idCampanya = k.Id_Campanya, idMoneda = k.Id_Moneda,
                        idPaisOrigen = k.Id_Pais_Origen, idOrigen = k.Origen, idPaisDestino = k.Id_Pais, idDestino = k.Id_Destino
                    }, commandType: CommandType.StoredProcedure);
                }
                catch (Exception ex) { _logger.LogWarning(ex, "No se pudo refrescar la vitrina de hoteles {@Clave}", k); }
            }
        }
    }
}
