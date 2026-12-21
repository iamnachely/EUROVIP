using EuroVip.Helpers;
using EuroVip.Models;
using EuroVip.Services;
using Microsoft.AspNetCore.Mvc;

namespace EuroVip.Controllers
{
    /// <summary>
    /// CAMBIO 149 · Multiweb (16/12/2026): bloque «¿Para qué web es?» de todas las pantallas de carga (wwwroot/js/eurovip-destinos.js).
    ///   • Opciones: webs (EuroVIP, GrupoVDT, marcas blancas) que el usuario puede cargar y mercados.
    ///   • Listar: etiquetas de los listados.
    ///   • Guardar: cambiar las webs de una carga que ya existe (modal de los listados).
    /// Lo que se elige al crear o editar viaja dentro del guardado de cada pantalla (propiedad «destinos»), en la misma transacción.
    /// </summary>
    public class DestinosCargaController : Controller
    {
        private readonly CargaDestinos _destinos;
        private readonly ILogger<DestinosCargaController> _logger;

        public DestinosCargaController(CargaDestinos destinos, ILogger<DestinosCargaController> logger)
        {
            _destinos = destinos;
            _logger = logger;
        }

        private PermisosUsuario Yo => HttpContext.Items[AccesoModuloFilter.ClavePermisos] as PermisosUsuario ?? new PermisosUsuario();
        private string Usuario => User.Identity?.Name ?? "";

        /// <summary>Módulo que hace falta para tocar cada tipo de carga (los mismos de «Usuarios y accesos»).</summary>
        private bool PuedeTipo(string tipo) => tipo switch
        {
            "SRV" => Yo.Puede("carga_manual") || Yo.Puede("circuitos") || Yo.Puede("consultar_ofertas"),
            "EXC" => Yo.Puede("excursiones"),
            "TRA" => Yo.Puede("traslados"),
            "CRU" => Yo.Puede("cruceros"),
            "HOT" => Yo.Puede("hoteles"),
            _ => false
        };

        [HttpGet]
        public async Task<IActionResult> Opciones()
        {
            var (destinos, websListas) = await _destinos.DisponibleAsync();
            var permiso = await _destinos.PermisoAsync(Usuario, Yo.EsSuper);
            var webs = await _destinos.WebsAsync();
            return Json(new
            {
                disponible = destinos,
                websListas,
                aviso = destinos && websListas ? null : CargaDestinos.FaltaScript,
                mercados = await _destinos.MercadosAsync(),
                webs = webs.Select(w => new { w.Id_Web, w.Nombre, w.Marca, w.Mercado, w.Id_Empresa, permitida = permiso.Puede(w.Id_Web) }),
                permiso = new { todas = permiso.Todas, webs = permiso.Webs },
                tipos = await _destinos.TiposAsync()   // los que la base ya admite (HOT = hoteles, tras su script)
            });
        }

        [HttpGet]
        public async Task<IActionResult> Listar(string tipo, string? ids)
        {
            tipo = (tipo ?? "").Trim().ToUpperInvariant();
            if (!CargaDestinos.Tipos.Contains(tipo)) return BadRequest(new { mensaje = "Tipo de carga no válido." });
            var lista = (ids ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(x => int.TryParse(x, out var n) ? n : 0).Where(n => n > 0).Distinct().Take(2000).ToList();
            // Sin ids = todas las cargas de ese tipo que tienen webs (para el filtro «Web» de los listados; carga_destino es pequeña)
            var filas = await _destinos.ListarAsync(tipo, string.IsNullOrWhiteSpace(ids) ? null : lista);
            return Json(filas.GroupBy(f => f.Id_Carga).ToDictionary(g => g.Key.ToString(), g => g.Select(f => new
            {
                f.Mercado, f.Mercado_Nombre, f.Id_Web, f.Excluir, f.Usuario_Alta, f.Fecha_Alta
            })));
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Guardar([FromBody] DestinoGuardarDto dto)
        {
            var tipo = (dto?.Tipo ?? "").Trim().ToUpperInvariant();
            // Una carga (Id) o varias (Ids: las seleccionadas en Consultar ofertas). Todas quedan igual.
            var ids = (dto?.Ids ?? new List<int>()).Append(dto?.Id ?? 0).Where(i => i > 0).Distinct().ToList();
            if (dto is null || !CargaDestinos.Tipos.Contains(tipo) || ids.Count == 0) return BadRequest(new { mensaje = "Faltan datos de la carga." });
            if (ids.Count > 2000) return BadRequest(new { mensaje = "Máximo 2.000 cargas por vez. Selecciona menos." });
            if (!PuedeTipo(tipo)) return StatusCode(403, new { mensaje = "No tienes acceso a este tipo de carga. Pídeselo a un administrador." });

            dto.Destinos.Cambiado = true;
            var permiso = await _destinos.PermisoAsync(Usuario, Yo.EsSuper);
            // Se revisa todo ANTES de guardar nada; un usuario limitado se revisa carga por carga (puede haber alguna de otra web)
            foreach (var id in permiso.Todas ? ids.Take(1) : ids)
                if (await _destinos.RevisarAsync(dto.Destinos, permiso, nueva: false, tipo, id) is string mal)
                    return BadRequest(new { mensaje = ids.Count > 1 ? $"#{id}: {mal}" : mal });
            try
            {
                using var cn = _destinos.Conexion();
                cn.Open();
                using var tx = cn.BeginTransaction();   // todas o ninguna
                var noLeidos = await _destinos.AplicarAsync(cn, tx, tipo, ids, dto.Destinos, permiso, nueva: false, Usuario);
                tx.Commit();
                var mensaje = ids.Count == 1 ? "Guardado «¿Para qué web es?»." : $"Guardado «¿Para qué web es?» en {ids.Count} cargas.";
                return Json(new { ok = true, mensaje, noLeidos, destinos = await _destinos.ListarAsync(tipo, ids) });
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.Data.SqlClient.SqlException)
            {
                _logger.LogWarning(ex, "No se pudo guardar ¿Para qué web es? de {Tipo} {Ids}", tipo, string.Join(",", ids.Take(20)));
                return BadRequest(new { mensaje = ex.Message });
            }
        }
    }
}
