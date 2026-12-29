using System.Collections.Concurrent;
using System.Data;
using System.Data.SqlClient;
using Dapper;
using EuroVip.Models;

namespace EuroVip.Services
{
    /// <summary>
    /// CAMBIO 149 · Multiweb (16/12/2026): un mismo BackOffice carga para varias webs (EuroVIP, GrupoVDT de cada país, marcas blancas).
    ///   • Cada carga dice para qué webs o mercados es (Eurovip.carga_destino, procedimientos Eurovip.spCargaDestino*).
    ///   • Cada usuario puede cargar solo para las webs que tenga asignadas (Eurovip.usuario_web; sin filas = todas, como hasta ahora).
    ///   • Las webs (con su mercado y su empresa) están en Eurovip.web.
    /// Si la base todavía no tiene esas tablas y procedimientos (script sin correr), todo sigue como antes: las cargas son para todos
    /// y si alguien intenta elegir una web se le dice que falta el script. Nunca se pierde nada en silencio.
    /// Las webs leen la regla con Eurovip.fnPortalCargaVisible: aquí no se calcula quién ve qué.
    /// </summary>
    public class CargaDestinos
    {
        public static readonly string[] Tipos = { "SRV", "EXC", "TRA", "CRU", "HOT" };   // HOT = hoteles de la vitrina (Eurovip.inicio), script MULTIWEB_HOTELES
        public const string FaltaScriptHoteles = "Esta base de datos todavía no tiene «¿Para qué web es?» para los hoteles (falta correr el script MULTIWEB_HOTELES). "
                                               + "Deja «Todas las webs» o pide que se corra el script.";
        public const string FaltaScript = "Esta base de datos todavía no tiene «¿Para qué web es?» (falta correr el script de Multiweb, CAMBIO 149). "
                                        + "Deja «Todas las webs» o pide que se corra el script.";

        private readonly string _cs;
        public CargaDestinos(IConfiguration cfg) => _cs = cfg.GetConnectionString("DefaultConnection") ?? "";

        public SqlConnection Conexion() => UsuarioSql.Marcar(new SqlConnection(_cs));

        // ── ¿La base tiene lo necesario? (se vuelve a mirar cada 2 minutos mientras falte, para no tener que reiniciar) ──
        private sealed record Estado(bool Destinos, bool Webs, DateTime Revisado);
        private static readonly ConcurrentDictionary<string, Estado> _estado = new();

        public async Task<(bool Destinos, bool Webs)> DisponibleAsync(IDbConnection? cn = null, IDbTransaction? tx = null)
        {
            if (_estado.TryGetValue(_cs, out var e) && (e.Destinos && e.Webs || DateTime.UtcNow - e.Revisado < TimeSpan.FromMinutes(2)))
                return (e.Destinos, e.Webs);
            var propia = cn is null;
            cn ??= Conexion();
            try
            {
                var r = await cn.QueryFirstAsync<(int Destinos, int Webs)>(@"
                    SELECT CASE WHEN OBJECT_ID('Eurovip.spCargaDestinoGuardar', 'P') IS NOT NULL AND OBJECT_ID('Eurovip.carga_destino', 'U') IS NOT NULL THEN 1 ELSE 0 END,
                           CASE WHEN OBJECT_ID('Eurovip.web', 'U') IS NOT NULL AND OBJECT_ID('Eurovip.usuario_web', 'U') IS NOT NULL THEN 1 ELSE 0 END", transaction: tx);
                _estado[_cs] = new Estado(r.Destinos == 1, r.Webs == 1, DateTime.UtcNow);
                return (r.Destinos == 1, r.Webs == 1);
            }
            finally { if (propia) cn.Dispose(); }
        }

        /// <summary>Tipos de carga que la base ya admite (Eurovip.tipo_carga): HOT solo después del script MULTIWEB_HOTELES.</summary>
        public async Task<List<string>> TiposAsync()
        {
            if (!(await DisponibleAsync()).Destinos) return new();
            using var cn = Conexion();
            return (await cn.QueryAsync<string>("SELECT RTRIM(codigo) FROM Eurovip.tipo_carga")).ToList();
        }

        // ── Catálogos ──
        public async Task<List<WebCarga>> WebsAsync(bool soloActivas = true)
        {
            if (!(await DisponibleAsync()).Webs) return new();
            using var cn = Conexion();
            return (await cn.QueryAsync<WebCarga>(@"
                SELECT id_web AS Id_Web, nombre AS Nombre, marca AS Marca, mercado AS Mercado, id_empresa AS Id_Empresa, activo AS Activo, orden AS Orden
                FROM Eurovip.web WHERE (@soloActivas = 0 OR activo = 1) ORDER BY orden, nombre", new { soloActivas })).ToList();
        }

        public async Task<List<MercadoCarga>> MercadosAsync()
        {
            if (!(await DisponibleAsync()).Destinos) return new();
            using var cn = Conexion();
            return (await cn.QueryAsync<MercadoCarga>("SELECT codigo AS Codigo, nombre AS Nombre FROM Eurovip.mercado WHERE activo = 1 ORDER BY nombre")).ToList();
        }

        // ── Permisos por usuario ──
        /// <summary>Webs que puede cargar un usuario. Superadministrador o sin filas = todas. id_web 0 = todas (también las que se agreguen).</summary>
        public async Task<PermisoWebs> PermisoAsync(string usuario, bool esSuper)
        {
            if (esSuper || string.IsNullOrWhiteSpace(usuario) || !(await DisponibleAsync()).Webs) return new PermisoWebs { Todas = true };
            using var cn = Conexion();
            var filas = (await cn.QueryAsync<int>("SELECT id_web FROM Eurovip.usuario_web WHERE usuario = @usuario", new { usuario })).ToList();
            if (filas.Count == 0 || filas.Contains(0)) return new PermisoWebs { Todas = true };
            return new PermisoWebs { Todas = false, Webs = filas.ToHashSet() };
        }

        public async Task<Dictionary<string, List<int>>> PermisosTodosAsync()
        {
            if (!(await DisponibleAsync()).Webs) return new();
            using var cn = Conexion();
            return (await cn.QueryAsync<(string Usuario, int IdWeb)>("SELECT usuario, id_web FROM Eurovip.usuario_web"))
                .GroupBy(x => x.Usuario, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Select(x => x.IdWeb).ToList(), StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>Reemplaza las webs de un usuario. Todas = se borran sus filas (sin límite).</summary>
        public async Task GuardarPermisoAsync(string usuario, bool todas, IEnumerable<int> webs, string quien)
        {
            if (!(await DisponibleAsync()).Webs) throw new InvalidOperationException(FaltaScript);
            using var cn = Conexion();
            cn.Open();
            using var tx = cn.BeginTransaction();
            await cn.ExecuteAsync("DELETE FROM Eurovip.usuario_web WHERE usuario = @usuario", new { usuario }, tx);
            if (!todas)
                foreach (var w in webs.Distinct().Where(w => w > 0))
                    await cn.ExecuteAsync("INSERT INTO Eurovip.usuario_web (usuario, id_web, usuario_alta) VALUES (@usuario, @w, @quien)",
                        new { usuario, w, quien = Corta(quien, 50) }, tx);
            tx.Commit();
        }

        /// <summary>Si a un usuario le cambian el nombre, sus webs lo siguen (si no, quedaría sin límite: sin filas = todas).</summary>
        public async Task RenombrarUsuarioAsync(string antes, string ahora)
        {
            if (string.Equals(antes, ahora, StringComparison.Ordinal) || !(await DisponibleAsync()).Webs) return;
            using var cn = Conexion();
            await cn.ExecuteAsync(@"DELETE FROM Eurovip.usuario_web WHERE usuario = @ahora AND @antes <> @ahora AND EXISTS (SELECT 1 FROM Eurovip.usuario_web WHERE usuario = @antes);
                                    UPDATE Eurovip.usuario_web SET usuario = @ahora WHERE usuario = @antes;", new { antes, ahora });
        }

        /// <summary>Al borrar un usuario se borran sus webs (si alguien vuelve a usar ese nombre, empieza sin límite).</summary>
        public async Task BorrarUsuarioAsync(string usuario)
        {
            if (!(await DisponibleAsync()).Webs) return;
            using var cn = Conexion();
            await cn.ExecuteAsync("DELETE FROM Eurovip.usuario_web WHERE usuario = @usuario", new { usuario });
        }

        // ── Revisar antes de guardar (así nunca queda una carga guardada a medias) ──
        /// <summary>
        /// Revisa la selección ANTES de guardar la carga. Devuelve el mensaje de error para el usuario, o null si está bien.
        /// En una edición sin tocar el bloque no se revisa nada (se deja lo que la carga tenía).
        /// </summary>
        public async Task<string?> RevisarAsync(DestinoSeleccion? sel, PermisoWebs p, bool nueva, string? tipo = null, int? idCarga = null)
        {
            var efectiva = Efectiva(sel, p, nueva);
            if (efectiva is null) return null;                                   // no se cambia nada
            var (destinos, websListas) = await DisponibleAsync();
            if (!destinos) return efectiva.Vacia ? null : FaltaScript;
            if (!p.Todas && efectiva.Vacia) return "Elige para qué web es esta carga (no tienes permiso para cargar para todas las webs).";

            Normalizar(efectiva);
            var mercados = (await MercadosAsync()).Select(m => m.Codigo).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var malos = efectiva.Mercados.Concat(efectiva.ExcluirMercados).Where(m => !mercados.Contains(m)).Distinct().ToList();
            if (malos.Count > 0) return "Mercado que no existe: " + string.Join(", ", malos) + ".";
            if (efectiva.Mercados.Intersect(efectiva.ExcluirMercados).Any() || efectiva.Webs.Intersect(efectiva.ExcluirWebs).Any())
                return "Una misma web o mercado no puede estar incluido y excluido a la vez.";

            if (websListas)
            {
                var webs = (await WebsAsync(false)).ToDictionary(w => w.Id_Web);
                var raras = efectiva.Webs.Concat(efectiva.ExcluirWebs).Where(w => !webs.ContainsKey(w)).Distinct().ToList();
                if (raras.Count > 0) return "Web que no está en la lista: " + string.Join(", ", raras) + ".";
                if (!p.Todas)
                {
                    if (efectiva.Mercados.Count > 0 || efectiva.ExcluirMercados.Count > 0 || efectiva.ExcluirWebs.Count > 0)
                        return "Con tu usuario solo puedes elegir webs concretas (no mercados ni exclusiones).";
                    var sinPermiso = efectiva.Webs.Where(w => !p.Puede(w)).Select(w => webs[w].Nombre).ToList();
                    if (sinPermiso.Count > 0) return "No tienes permiso para cargar para: " + string.Join(", ", sinPermiso) + ".";
                }
            }

            // Un usuario limitado no puede cambiar una carga que también es de webs que no tiene (ni una que es para todas)
            if (!p.Todas && !nueva && tipo is not null && idCarga is int id)
            {
                var actuales = await ListarAsync(tipo, new[] { id });
                if (actuales.Count == 0 || actuales.Any(a => a.Excluir || a.Id_Web is null || !p.Puede(a.Id_Web.Value)))
                    return "Esta carga también es para webs que no tienes asignadas. Pide a un administrador que cambie «¿Para qué web es?».";
            }
            return null;
        }

        /// <summary>
        /// Para las cargas que se guardan lejos de la petición (en segundo plano): deja resuelto lo que hay que guardar, con Cambiado = true,
        /// o null si no hay nada que guardar. Luego basta AplicarAsync(…, Resuelta, TodasLasWebs, nueva: false, …).
        /// </summary>
        public static DestinoSeleccion? Resolver(DestinoSeleccion? sel, PermisoWebs p, bool nueva)
        {
            var e = Efectiva(sel, p, nueva);
            if (e is null || (e.Vacia && nueva)) return null;   // carga nueva para todas = sin filas (no hay nada que guardar)
            return new DestinoSeleccion { Cambiado = true, Webs = e.Webs.ToList(), Mercados = e.Mercados.ToList(), ExcluirWebs = e.ExcluirWebs.ToList(), ExcluirMercados = e.ExcluirMercados.ToList() };
        }

        public static readonly PermisoWebs TodasLasWebs = new() { Todas = true };

        /// <summary>Lo que hay que guardar: lo elegido; en una carga nueva sin tocar el bloque, las webs del usuario (o todas); null = no cambiar.</summary>
        private static DestinoSeleccion? Efectiva(DestinoSeleccion? sel, PermisoWebs p, bool nueva)
        {
            if (sel?.Cambiado == true) return sel;
            if (!nueva) return null;
            return p.Todas ? new DestinoSeleccion() : new DestinoSeleccion { Webs = p.Webs.ToList() };
        }

        private static void Normalizar(DestinoSeleccion s)
        {
            static List<string> M(IEnumerable<string>? l) => (l ?? Enumerable.Empty<string>()).Select(x => (x ?? "").Trim().ToUpperInvariant()).Where(x => x.Length > 0).Distinct().ToList();
            static List<int> W(IEnumerable<int>? l) => (l ?? Enumerable.Empty<int>()).Where(x => x > 0).Distinct().ToList();
            s.Mercados = M(s.Mercados); s.ExcluirMercados = M(s.ExcluirMercados); s.Webs = W(s.Webs); s.ExcluirWebs = W(s.ExcluirWebs);
        }

        // ── Guardar ──
        /// <summary>
        /// Guarda «¿Para qué web es?» de una o varias cargas (p. ej. todas las salidas de un circuito), dentro de la transacción de la
        /// pantalla si la hay. Llamar a RevisarAsync antes. Devuelve lo que el procedimiento no pudo leer (para enseñarlo), o null.
        /// </summary>
        public async Task<string?> AplicarAsync(IDbConnection cn, IDbTransaction? tx, string tipo, IEnumerable<int> ids, DestinoSeleccion? sel,
                                                PermisoWebs p, bool nueva, string usuario)
        {
            var efectiva = Efectiva(sel, p, nueva);
            if (efectiva is null) return null;
            if (!(await DisponibleAsync(cn, tx)).Destinos)
            {
                if (efectiva.Vacia) return null;
                throw new InvalidOperationException(FaltaScript);
            }
            Normalizar(efectiva);
            var noLeidos = new List<string>();
            foreach (var id in ids.Distinct())
            {
                var r = await cn.QueryFirstOrDefaultAsync<(int Guardados, string? NoLeidos)>("Eurovip.spCargaDestinoGuardar", new
                {
                    TipoCarga = tipo, IdCarga = id,
                    Mercados = Lista(efectiva.Mercados), Webs = Lista(efectiva.Webs),
                    ExcluirMercados = Lista(efectiva.ExcluirMercados), ExcluirWebs = Lista(efectiva.ExcluirWebs),
                    Usuario = Corta(usuario, 50)
                }, tx, commandType: CommandType.StoredProcedure);
                if (!string.IsNullOrWhiteSpace(r.NoLeidos)) noLeidos.Add(r.NoLeidos);
            }
            return noLeidos.Count == 0 ? null : "No se pudo leer: " + string.Join(", ", noLeidos.SelectMany(x => x.Split(',')).Distinct()) + ".";
        }

        public async Task<List<DestinoFila>> ListarAsync(string tipo, IEnumerable<int>? ids)
        {
            if (!(await DisponibleAsync()).Destinos) return new();
            var lista = ids?.Distinct().ToList();
            if (lista is { Count: 0 }) return new();
            using var cn = Conexion();
            return (await cn.QueryAsync<DestinoFila>("Eurovip.spCargaDestinoListar",
                new { TipoCarga = tipo, Ids = lista is null ? null : string.Join(",", lista) }, commandType: CommandType.StoredProcedure)).ToList();
        }

        /// <summary>La copia conserva los destinos de la original (excursiones, traslados y cruceros; los servicios los copia spDuplicaServicio).</summary>
        public async Task CopiarAsync(string tipo, int idOriginal, int idCopia, string usuario)
        {
            if (!(await DisponibleAsync()).Destinos) return;
            using var cn = Conexion();
            await cn.ExecuteAsync("Eurovip.spCargaDestinoCopiar", new { TipoCarga = tipo, IdOriginal = idOriginal, IdCopia = idCopia, Usuario = Corta(usuario, 50) },
                commandType: CommandType.StoredProcedure);
        }

        /// <summary>Al borrar una carga se borran sus destinos (id_carga no tiene llave foránea: apunta a 4 tablas).</summary>
        public async Task BorrarAsync(string tipo, IEnumerable<int> ids, IDbConnection? cn = null, IDbTransaction? tx = null)
        {
            var propia = cn is null;
            cn ??= Conexion();
            try
            {
                if (!(await DisponibleAsync(cn, tx)).Destinos) return;
                foreach (var id in ids.Distinct())
                    await cn.ExecuteAsync("Eurovip.spCargaDestinoBorrar", new { TipoCarga = tipo, IdCarga = id }, tx, commandType: CommandType.StoredProcedure);
            }
            finally { if (propia) cn.Dispose(); }
        }

        /// <summary>«Duplicar para otro mercado o web»: la copia queda solo para ese destino y la original deja de verse allí.</summary>
        public async Task SepararAsync(string tipo, int idOriginal, int idCopia, string? mercado, int? idWeb, string usuario)
        {
            if (!(await DisponibleAsync()).Destinos) throw new InvalidOperationException(FaltaScript);
            using var cn = Conexion();
            await cn.ExecuteAsync("Eurovip.spCargaDestinoSeparar", new
            {
                TipoCarga = tipo, IdOriginal = idOriginal, IdCopia = idCopia,
                Mercado = string.IsNullOrWhiteSpace(mercado) ? null : mercado.Trim().ToUpperInvariant(), IdWeb = idWeb,
                Usuario = Corta(usuario, 50)
            }, commandType: CommandType.StoredProcedure);
        }

        // ── CAMBIO 150 · Qué cargas ve un usuario limitado ──
        // Un usuario con webs asignadas solo ve (y solo puede tocar) SUS cargas: las que tienen «¿Para qué web es?» y todas sus filas son
        // webs incluidas que él tiene. No ve las cargas para todas las webs (sin filas) ni las de otras webs. Es el mismo criterio que
        // RevisarAsync usa para no dejarle cambiar una carga ajena. Superadministrador o sin límite: lo ve todo, como siempre.

        /// <summary>Condición SQL «solo sus cargas» sobre la columna del id (ej. "s.id_servicio"); "" = sin límite. Solo números y un tipo fijo.</summary>
        public static string SqlSoloMias(string tipo, string columnaId, PermisoWebs p)
        {
            if (p.Todas) return "";
            if (!Tipos.Contains(tipo)) throw new ArgumentException("Tipo de carga desconocido.", nameof(tipo));
            var webs = p.Webs.Count == 0 ? "-1" : string.Join(",", p.Webs.Select(w => w.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            return $@"{columnaId} IN (SELECT cdm.id_carga FROM Eurovip.carga_destino cdm WHERE cdm.tipo_carga = '{tipo}' GROUP BY cdm.id_carga
                      HAVING SUM(CASE WHEN cdm.excluir = 1 OR cdm.id_web IS NULL OR cdm.id_web NOT IN ({webs}) THEN 1 ELSE 0 END) = 0)";
        }

        /// <summary>
        /// Filtro «Web» de los listados del BackOffice, como condición SQL sobre la columna del id (ej. "s.id_servicio"); "" = sin filtro.
        /// «w:5» / «m:ES» = solo las cargas ELEGIDAS para esa web o mercado (y que esa web ve); con «+» al final también las que no
        /// eligen web (se ven en todas); «t:» = solo las que no eligen web. Solo números y códigos de 2 letras: no hay texto libre en el SQL.
        /// </summary>
        public static string SqlFiltroWeb(string? web, string tipo, string columnaId)
        {
            if (!Tipos.Contains(tipo)) throw new ArgumentException("Tipo de carga desconocido.", nameof(tipo));
            web = (web ?? "").Trim();
            if (web == "t:")
                return $"NOT EXISTS (SELECT 1 FROM Eurovip.carga_destino cdt WHERE cdt.tipo_carga = '{tipo}' AND cdt.id_carga = {columnaId})";
            if (web.Length < 3 || web[1] != ':') return "";
            var conTodas = web.EndsWith('+');
            var cod = web[2..].TrimEnd('+');
            string idWeb, mer;
            if (web[0] == 'w' && int.TryParse(cod, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) && n > 0)
            { idWeb = n.ToString(System.Globalization.CultureInfo.InvariantCulture); mer = $"(SELECT wb.mercado FROM Eurovip.web wb WHERE wb.id_web = {idWeb})"; }
            else if (web[0] == 'm' && cod.Length == 2 && cod.All(char.IsAsciiLetter))
            { idWeb = "NULL"; mer = $"'{cod.ToUpperInvariant()}'"; }
            else return "";
            return $@"EXISTS (SELECT 1 FROM (SELECT {mer} AS mer) k CROSS APPLY Eurovip.fnPortalCargaVisible('{tipo}', {columnaId}, k.mer, {idWeb}) v WHERE v.visible = 1"
                   + (conTodas ? "" : $@"
                       AND EXISTS (SELECT 1 FROM Eurovip.carga_destino cde WHERE cde.tipo_carga = '{tipo}' AND cde.id_carga = {columnaId}
                                   AND cde.excluir = 0 AND (cde.id_web = {idWeb} OR cde.mercado = k.mer))")
                   + ")";
        }

        /// <summary>Ids de las cargas del usuario (de ese tipo); null = sin límite (lo ve todo).</summary>
        public async Task<HashSet<int>?> IdsMiasAsync(string tipo, PermisoWebs p)
        {
            if (p.Todas) return null;
            if (!(await DisponibleAsync()).Destinos) return new();
            using var cn = Conexion();
            return (await cn.QueryAsync<int>("SELECT x.id FROM (SELECT DISTINCT cdm.id_carga AS id FROM Eurovip.carga_destino cdm WHERE cdm.tipo_carga = @tipo) x WHERE "
                                             + SqlSoloMias(tipo, "x.id", p), new { tipo })).ToHashSet();
        }

        private static string? Lista<T>(List<T> l) => l.Count == 0 ? null : string.Join(",", l);
        private static string? Corta(string? s, int n) => s is null ? null : s.Length <= n ? s : s[..n];
    }
}

namespace EuroVip.Services
{
    /// <summary>CAMBIO 149: atajo para los controladores de carga: permiso del usuario conectado + revisión de «¿Para qué web es?».</summary>
    public static class CargaDestinosHttp
    {
        /// <summary>CAMBIO 150: webs del usuario conectado (se guarda en la petición para no repetir la consulta).</summary>
        public static async Task<PermisoWebs> PermisoWebsAsync(this HttpContext http)
        {
            if (http.Items["ev.permisoWebs"] is PermisoWebs ya) return ya;
            var s = http.RequestServices.GetRequiredService<CargaDestinos>();
            var yo = http.Items[EuroVip.Helpers.AccesoModuloFilter.ClavePermisos] as PermisosUsuario;
            var p = await s.PermisoAsync(http.User.Identity?.Name ?? "", yo?.EsSuper == true);
            http.Items["ev.permisoWebs"] = p;
            return p;
        }

        /// <summary>CAMBIO 150: ids de las cargas que ve el usuario conectado; null = lo ve todo.</summary>
        public static async Task<HashSet<int>?> CargasMiasAsync(this HttpContext http, string tipo)
        {
            var p = await http.PermisoWebsAsync();
            return p.Todas ? null : await http.RequestServices.GetRequiredService<CargaDestinos>().IdsMiasAsync(tipo, p);
        }

        /// <summary>CAMBIO 150: condición SQL «solo sus cargas» para el usuario conectado ("" = sin límite).</summary>
        public static async Task<string> SqlSoloMiasAsync(this HttpContext http, string tipo, string columnaId) =>
            CargaDestinos.SqlSoloMias(tipo, columnaId, await http.PermisoWebsAsync());

        /// <summary>
        /// CAMBIO 150: null si el usuario puede ver/tocar esas cargas; si no, el mensaje (como si no existieran para él).
        /// </summary>
        public static async Task<string?> NoEsSuyaAsync(this HttpContext http, string tipo, IEnumerable<int> ids)
        {
            var mias = await http.CargasMiasAsync(tipo);
            if (mias is null) return null;
            var ajenas = ids.Distinct().Where(i => !mias.Contains(i)).ToList();
            return ajenas.Count == 0 ? null
                : ajenas.Count == 1 ? $"La carga #{ajenas[0]} no es de tus webs: no puedes verla ni cambiarla."
                : $"{ajenas.Count} de las cargas elegidas no son de tus webs: no puedes verlas ni cambiarlas.";
        }

        public static async Task<(string? Error, PermisoWebs Permiso, CargaDestinos Servicio)> RevisarDestinosAsync(
            this HttpContext http, DestinoSeleccion? sel, bool nueva, string? tipo = null, int? idCarga = null)
        {
            var s = http.RequestServices.GetRequiredService<CargaDestinos>();
            var yo = http.Items[EuroVip.Helpers.AccesoModuloFilter.ClavePermisos] as PermisosUsuario;
            var p = await s.PermisoAsync(http.User.Identity?.Name ?? "", yo?.EsSuper == true);
            return (await s.RevisarAsync(sel, p, nueva, tipo, idCarga), p, s);
        }

        /// <summary>
        /// Guarda «¿Para qué web es?» de una carga recién guardada (excursiones, traslados, cruceros: su guardado no expone la transacción).
        /// Ya se revisó antes de guardar, así que casi nunca falla; si falla, devuelve el aviso para añadirlo al mensaje (nunca en silencio).
        /// </summary>
        public static async Task<string> GuardarDestinosAsync(this HttpContext http, string tipo, int id, DestinoSeleccion? sel, PermisoWebs p, bool nueva)
        {
            var s = http.RequestServices.GetRequiredService<CargaDestinos>();
            try
            {
                using var cn = s.Conexion();
                var noLeidos = await s.AplicarAsync(cn, null, tipo, new[] { id }, sel, p, nueva, http.User.Identity?.Name ?? "");
                return noLeidos is null ? "" : " Ojo, «¿Para qué web es?»: " + noLeidos;
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.Data.SqlClient.SqlException)
            {
                Serilog.Log.Warning(ex, "No se pudo guardar ¿Para qué web es? de {Tipo} {Id}", tipo, id);
                return " ⚠ No se pudo guardar «¿Para qué web es?»: " + ex.Message + " Ábrela y vuelve a elegir la web.";
            }
        }

        /// <summary>Al duplicar, la copia conserva las webs de la original. Devuelve aviso si no se pudo.</summary>
        public static async Task<string> CopiarDestinosAsync(this HttpContext http, string tipo, int idOriginal, int idCopia)
        {
            try
            {
                await http.RequestServices.GetRequiredService<CargaDestinos>().CopiarAsync(tipo, idOriginal, idCopia, http.User.Identity?.Name ?? "");
                return "";
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.Data.SqlClient.SqlException)
            {
                Serilog.Log.Warning(ex, "No se pudieron copiar las webs de {Tipo} {Id} a {Copia}", tipo, idOriginal, idCopia);
                return " ⚠ La copia no conservó «¿Para qué web es?» (" + ex.Message + "): revísala.";
            }
        }

        /// <summary>
        /// «Duplicar para otra web o mercado» (precio distinto en un sitio): revisa ANTES de duplicar. Null = se puede (o no se pidió).
        /// Exactamente uno de los dos. Un usuario limitado solo puede separar hacia una de sus webs (nunca un mercado entero).
        /// </summary>
        public static async Task<string?> RevisarSepararAsync(this HttpContext http, string? mercado, int? idWeb)
        {
            mercado = string.IsNullOrWhiteSpace(mercado) ? null : mercado.Trim().ToUpperInvariant();
            if (mercado is null && idWeb is null) return null;
            if (mercado is not null && idWeb is not null) return "Elige una web o un mercado (uno de los dos).";
            var (_, p, s) = await http.RevisarDestinosAsync(null, nueva: false);
            var (destinos, webs) = await s.DisponibleAsync();
            if (!destinos || !webs) return CargaDestinos.FaltaScript;
            if (mercado is not null)
            {
                if (!p.Todas) return "Tu usuario carga solo para algunas webs: elige una de ellas, no un mercado entero.";
                if (!(await s.MercadosAsync()).Any(m => m.Codigo == mercado)) return $"El mercado «{mercado}» no existe.";
            }
            else
            {
                if (!(await s.WebsAsync(false)).Any(w => w.Id_Web == idWeb)) return $"La web {idWeb} no está en la lista de webs.";
                if (!p.Puede(idWeb!.Value)) return "Tu usuario no puede cargar para esa web.";
            }
            return null;
        }

        /// <summary>Después de duplicar: la copia queda solo para ese mercado o web y la original deja de verse allí. Devuelve el texto para el mensaje.</summary>
        public static async Task<string> SepararDestinosAsync(this HttpContext http, string tipo, int idOriginal, int idCopia, string? mercado, int? idWeb)
        {
            mercado = string.IsNullOrWhiteSpace(mercado) ? null : mercado.Trim().ToUpperInvariant();
            if (mercado is null && idWeb is null) return "";
            var s = http.RequestServices.GetRequiredService<CargaDestinos>();
            try
            {
                await s.SepararAsync(tipo, idOriginal, idCopia, mercado, idWeb, http.User.Identity?.Name ?? "");
                var donde = mercado is not null
                    ? "el mercado " + ((await s.MercadosAsync()).FirstOrDefault(m => m.Codigo == mercado)?.Nombre ?? mercado)
                    : "«" + ((await s.WebsAsync(false)).FirstOrDefault(w => w.Id_Web == idWeb)?.Nombre ?? ("web " + idWeb)) + "»";
                return $" La copia es solo para {donde} y la original ya no se ve allí: cámbiale el precio a la copia.";
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.Data.SqlClient.SqlException)
            {
                Serilog.Log.Warning(ex, "No se pudo separar {Tipo} {Id} -> {Copia}", tipo, idOriginal, idCopia);
                return " ⚠ La copia se creó pero sigue siendo para las mismas webs que la original (" + ex.Message + ") Ábrela y elige su web, o bórrala.";
            }
        }

        /// <summary>Al borrar una carga se borran sus webs. Si falla solo queda registrado (la carga ya no existe y la web no la mostrará).</summary>
        public static async Task BorrarDestinosAsync(this HttpContext http, string tipo, IEnumerable<int> ids)
        {
            try { await http.RequestServices.GetRequiredService<CargaDestinos>().BorrarAsync(tipo, ids); }
            catch (Exception ex) when (ex is InvalidOperationException or System.Data.SqlClient.SqlException)
            {
                Serilog.Log.Warning(ex, "No se pudieron borrar las webs de {Tipo} {Ids}", tipo, string.Join(",", ids));
            }
        }
    }
}

namespace EuroVip.Services
{
    /// <summary>
    /// CAMBIO 149: columnas opcionales «Webs», «Mercados» y «Excluir» de los Excel de carga (excursiones, traslados…).
    ///   Webs: nombre o número de la web (varias separadas por comas). Mercados: ES, DO… o el nombre del país.
    ///   Excluir: webs o mercados que NO la ven. Todo vacío = como en la pantalla (todas, o las webs del usuario si está limitado).
    /// Se revisa en la revisión del Excel (nunca se guarda una fila a medias) y lo que no se entiende se dice en la fila.
    /// </summary>
    public sealed class DestinosExcel
    {
        public static readonly string[] NombresWebs = { "Webs", "Web", "IDWeb", "Id web" };
        public static readonly string[] NombresMercados = { "Mercados", "Mercado" };
        /// <summary>CAMBIO 152: las 3 columnas que lleva la plantilla.</summary>
        public static readonly string[] Titulos = { "Webs", "Mercados", "Excluir" };
        public static readonly string[] NombresExcluir = { "Excluir", "No la ven", "Excluir webs" };

        private readonly CargaDestinos _s;
        private readonly HttpContext _http;
        private PermisoWebs _p = CargaDestinos.TodasLasWebs;
        private List<WebCarga> _webs = new();
        private List<MercadoCarga> _mercados = new();
        private bool _disponible;
        private DestinosExcel(HttpContext http) { _http = http; _s = http.RequestServices.GetRequiredService<CargaDestinos>(); }

        public static async Task<DestinosExcel> CrearAsync(HttpContext http)
        {
            var d = new DestinosExcel(http);
            var (_, p, _) = await http.RevisarDestinosAsync(null, nueva: false);
            d._p = p;
            var (destinos, webs) = await d._s.DisponibleAsync();
            d._disponible = destinos && webs;
            if (d._disponible) { d._webs = await d._s.WebsAsync(false); d._mercados = await d._s.MercadosAsync(); }
            return d;
        }

        /// <summary>Las 3 columnas (opcionales; con lista de webs para elegir en la pantalla de revisión).</summary>
        public static IEnumerable<CargaExcelColumna> Columnas() => new CargaExcelColumna[]
        {
            new() { Nombre = "Webs", Alias = NombresWebs.Skip(1).ToArray(), Campo = "Destinos" },
            new() { Nombre = "Mercados", Alias = NombresMercados.Skip(1).ToArray(), Campo = "Destinos" },
            new() { Nombre = "Excluir", Alias = NombresExcluir.Skip(1).ToArray(), Campo = "Destinos" },
        };

        /// <summary>Filas de la hoja «Instrucciones».</summary>
        public static IEnumerable<object?[]> Ayuda(IEnumerable<WebCarga> webs) => new[]
        {
            new object?[] { "Webs", "Opcional. Para qué webs es (nombre o número, varias separadas por comas). Vacío = todas las webs, como siempre." },
            new object?[] { "Mercados", "Opcional. ES, DO, CO, EC, US, AR: la ven todas las webs de ese país." },
            new object?[] { "Excluir", "Opcional. Webs o mercados que NO la ven aunque estén incluidos (la web manda sobre el mercado)." },
            new object?[] { "Webs válidas", webs.Any() ? string.Join(" · ", webs.Select(w => $"{w.Id_Web} = {w.Nombre}")) : "(todavía no hay lista de webs: deja vacías estas 3 columnas)" },
        };

        /// <summary>Lee las 3 columnas de una fila y las revisa. Error = mensaje para la fila (con la columna); Sel = lo que se guardará.</summary>
        public async Task<(string? Error, string? Columna, DestinoSeleccion? Sel)> LeerAsync(ExcelTabla.Fila f)
        {
            string? tw = f.Texto(NombresWebs), tm = f.Texto(NombresMercados), tx = f.Texto(NombresExcluir);
            DestinoSeleccion? sel = null;
            if (tw is not null || tm is not null || tx is not null)
            {
                if (!_disponible) return (CargaDestinos.FaltaScript + " Deja vacías Webs, Mercados y Excluir.", "Webs", null);
                sel = new DestinoSeleccion { Cambiado = true };
                foreach (var t in Partes(tw)) { if (Web(t) is int w) sel.Webs.Add(w); else return (NoExiste(t), "Webs", null); }
                foreach (var t in Partes(tm)) { if (Mercado(t) is string m) sel.Mercados.Add(m); else return ($"El mercado «{t}» no existe. Usa {string.Join(", ", _mercados.Select(x => x.Codigo))}.", "Mercados", null); }
                foreach (var t in Partes(tx))
                {
                    if (t.Length == 2 && Mercado(t) is string m) sel.ExcluirMercados.Add(m);
                    else if (Web(t) is int w) sel.ExcluirWebs.Add(w);
                    else if (Mercado(t) is string m2) sel.ExcluirMercados.Add(m2);
                    else return ($"«{t}» no es una web ni un mercado.", "Excluir", null);
                }
            }
            var mal = await _s.RevisarAsync(sel, _p, nueva: true);
            return mal is null ? (null, null, sel) : (mal, tw is not null ? "Webs" : tm is not null ? "Mercados" : tx is not null ? "Excluir" : "Webs", null);
        }

        /// <summary>Después de crear la carga de la fila. Devuelve aviso ("" si todo bien).</summary>
        public Task<string> GuardarAsync(string tipo, int id, DestinoSeleccion? sel) => _http.GuardarDestinosAsync(tipo, id, sel, _p, nueva: true);

        private static IEnumerable<string> Partes(string? t) =>
            (t ?? "").Split(new[] { ',', ';', '\n', '|' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.OrdinalIgnoreCase);
        private int? Web(string t)
        {
            if (int.TryParse(t, out var n)) return _webs.Any(w => w.Id_Web == n) ? n : null;
            var c = ExcelTabla.Clave(t);
            if (_webs.FirstOrDefault(w => ExcelTabla.Clave(w.Nombre) == c) is { } exacta) return exacta.Id_Web;
            // CAMBIO 152: también con parte del nombre («GrupoVDT España», «grupovdt.com»), si solo hay UNA web que lo lleve
            var parecidas = Parecidas(c);
            return parecidas.Count == 1 ? parecidas[0].Id_Web : null;
        }
        private List<WebCarga> Parecidas(string clave) => clave.Length < 4 ? new() : _webs.Where(w => w.Activo && ExcelTabla.Clave(w.Nombre).Contains(clave)).ToList();
        private string NoExiste(string t) => Parecidas(ExcelTabla.Clave(t)) is { Count: > 1 } varias
            ? $"«{t}» puede ser {varias.Count} webs: {string.Join(" · ", varias.Select(w => $"{w.Id_Web} = {w.Nombre}"))}. Escribe el número de la que quieres (o varios separados por comas)."
            : $"La web «{t}» no existe. Escribe su nombre o número (mira la hoja «Instrucciones»).";
        private string? Mercado(string t)
        {
            var c = ExcelTabla.Clave(t);
            return _mercados.FirstOrDefault(m => ExcelTabla.Clave(m.Codigo) == c || ExcelTabla.Clave(m.Nombre) == c)?.Codigo;
        }
    }
}
