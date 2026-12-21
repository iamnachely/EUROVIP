using EuroVip.Models;
using EuroVip.Repositories;
using EuroVip.Services;
using Microsoft.AspNetCore.Mvc;
using System.Text;

namespace EuroVip.Controllers
{
    /// <summary>
    /// "Carga manual" del menú: lista de ofertas de hotel cargadas (buscar, filtrar, editar, activar/desactivar,
    /// eliminar una o varias, exportar). Desde aquí se abren la Carga Express y la Clásica.
    /// </summary>
    public class OfertasController : Controller
    {
        private readonly IOfertaRepository _repo;
        private readonly ICircuitoRepository _aud;
        private readonly ILogger<OfertasController> _logger;

        public OfertasController(IOfertaRepository repo, ICircuitoRepository aud, ILogger<OfertasController> logger)
        {
            _repo = repo;
            _aud = aud;
            _logger = logger;
        }

        public IActionResult Index() { ViewData["Tipo"] = OfertaRepository.Tipo; return View(); }

        // CAMBIO 150: un usuario con webs asignadas solo ve y toca las ofertas de sus webs.
        // Filtro «Web» (para qué web es cada oferta): va en la misma condición, así filtra la lista, la vista «Por hotel», el calendario y los totales.
        private async Task SoloMias(OfertaFiltro f) => f.SoloMias = string.Join(" AND ", new[]
        {
            await HttpContext.SqlSoloMiasAsync("SRV", "s.id_servicio"),
            EuroVip.Services.CargaDestinos.SqlFiltroWeb(f.Web, "SRV", "s.id_servicio")
        }.Where(x => !string.IsNullOrEmpty(x)));
        private async Task<IActionResult?> Ajenas(IEnumerable<int> ids) => await HttpContext.NoEsSuyaAsync("SRV", ids) is string m ? NotFound(new { mensaje = m }) : null;
        private async Task<IActionResult?> Limitado() => (await HttpContext.PermisoWebsAsync()).Todas ? null
            : BadRequest(new { mensaje = "Esto cambia todas las fechas del hotel, también las de otras webs: pídeselo a un administrador." });

        [HttpGet]
        public async Task<IActionResult> Listar([FromQuery] OfertaFiltro f)
        {
            await SoloMias(f);   // CAMBIO 150
            var (items, total) = await _repo.ListarAsync(f);
            return Json(new { items, total, pagina = Math.Max(1, f.Pagina), tam = Math.Clamp(f.Tam, 10, 100), stats = await _repo.EstadisticasAsync(OfertaRepository.TipoDe(f.Tipo), f.SoloMias) });
        }

        /// <summary>Vista «Por hotel»: un resumen por hotel con los mismos filtros de Listar.</summary>
        [HttpGet] public async Task<IActionResult> Hoteles([FromQuery] OfertaFiltro f) { await SoloMias(f); return Json(await _repo.HotelesAsync(f)); }   // CAMBIO 150

        public sealed record EstadoHotelDto(int Aloj, string? Tipo, int? Id_Estado);

        /// <summary>CAMBIO 131: el mismo estado (Confirmada, Bajo petición…) en todas las fechas de un hotel; null = quitar el estado.</summary>
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> EstadoHotel([FromBody] EstadoHotelDto dto)
        {
            if (await Limitado() is { } lim) return lim;   // CAMBIO 150: cambia TODAS las fechas del hotel (también las de otras webs)
            using (var cn = _aud.Conexion())
                if (await EstadosOferta.ErrorAsync(cn, dto.Id_Estado) is string mal) return BadRequest(new { mensaje = mal });
            var n = await _repo.EstadoHotelAsync(dto.Aloj, dto.Tipo, dto.Id_Estado);
            await Auditar("Oferta_EstadoHotel", Array.Empty<int>(), dto);
            return Json(new { ok = true, cambiadas = n, mensaje = n == 0 ? "Ese hotel no tiene fechas cargadas." : $"Estado puesto en {n} fecha(s) del hotel." });
        }
        public sealed record ContenedorHotelDto(int Aloj, string? Tipo, int? Id_Contenedor);

        /// <summary>26/11/2026: elige en qué contenedor de la Home sale el destino de este hotel (todas sus fechas); null = automático, por destino.</summary>
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> ContenedorHotel([FromBody] ContenedorHotelDto dto)
        {
            if (await Limitado() is { } lim) return lim;   // CAMBIO 150: es del hotel entero, no de una carga
            var mal = await _repo.ContenedorHotelAsync(dto.Aloj, dto.Tipo, dto.Id_Contenedor);
            if (mal is not null) return BadRequest(new { mensaje = mal });
            await Auditar("Oferta_ContenedorHotel", Array.Empty<int>(), dto);
            return Json(new { ok = true, mensaje = dto.Id_Contenedor is null ? "Ahora el hotel se agrupa solo, por destino." : "Listo: el hotel se agrupa en el contenedor elegido." });
        }
        /// <summary>Calendario de un hotel: todas sus ofertas (con los filtros de Listar) por fecha de entrada.</summary>
        [HttpGet] public async Task<IActionResult> Calendario(int hotel, [FromQuery] OfertaFiltro f) { await SoloMias(f); return Json(await _repo.CalendarioAsync(hotel, f)); }   // CAMBIO 150

        [HttpGet] public async Task<IActionResult> Destinos(string? tipo) => Json(await _repo.DestinosConOfertasAsync(OfertaRepository.TipoDe(tipo)));
        [HttpGet] public async Task<IActionResult> Habitaciones(int hotel) => Json(await _repo.HabitacionesAsync(hotel));

        [HttpGet]
        public async Task<IActionResult> Obtener(int id)
        {
            if (await Ajenas(new[] { id }) is { } ajena) return ajena;   // CAMBIO 150
            var o = await _repo.ObtenerAsync(id);
            return o is null ? NotFound(new { mensaje = "No encontramos esa oferta." }) : Json(o);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Editar([FromBody] OfertaEditarDto dto)
        {
            if (await Ajenas(new[] { dto.Id_Servicio }) is { } ajena) return ajena;   // CAMBIO 150
            if (!ModelState.IsValid) return BadRequest(new { mensaje = ModelState.Values.SelectMany(v => v.Errors).First().ErrorMessage });
            var antes = await _repo.ObtenerAsync(dto.Id_Servicio);
            // Si se cambia la fecha de entrada, tiene que ser desde mañana (las de hoy o pasadas no se venden ni salen en la web).
            if (antes is not null && dto.Desde.Date != antes.Desde.Date && dto.Desde.Date <= DateTime.Today)
                return BadRequest(new { mensaje = $"La fecha de entrada tiene que ser desde mañana ({DateTime.Today.AddDays(1):dd/MM/yyyy}). Con una fecha de hoy o pasada la oferta no se vende ni sale en la web." });
            using (var cnE = _aud.Conexion())   // CAMBIO 131: el estado tiene que existir
            {
                if (await EstadosOferta.ErrorAsync(cnE, dto.Id_Estado) is string malEstado) return BadRequest(new { mensaje = malEstado });
                // CAMBIO 139: precio mínimo de la vista (Solo Hotel o Paquetes, según la oferta)
                var tipo = await Dapper.SqlMapper.ExecuteScalarAsync<string?>(cnE, "SELECT TOP 1 RTRIM(id_tipo_servicio) FROM Eurovip.servicio WHERE id_servicio = @id", new { id = dto.Id_Servicio });
                var modMin = string.Equals(tipo, OfertaRepository.TipoPaquete, StringComparison.OrdinalIgnoreCase) ? PreciosMinimos.Paquetes : PreciosMinimos.Ofertas;
                if (await PreciosMinimos.ObtenerAsync(cnE, modMin) is decimal min && PreciosMinimos.Bajo(min, dto.PrecioTotal))
                    return BadRequest(PreciosMinimos.Rechazo(modMin, min, new[] { ((string?)$"Oferta #{dto.Id_Servicio}", dto.PrecioTotal) }, nameof(dto.PrecioTotal)));
            }
            var error = await _repo.EditarAsync(dto);
            if (error is not null) return BadRequest(new { mensaje = error });
            await Auditar("Oferta_Editar", new[] { dto.Id_Servicio }, new { antes, despues = dto });
            return Json(new { ok = true, mensaje = $"Oferta #{dto.Id_Servicio} actualizada." });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Lote([FromBody] OfertaLoteDto dto)
        {
            if (dto.Ids.Count == 0) return BadRequest(new { mensaje = "No elegiste ninguna oferta." });
            if (await Ajenas(dto.Ids) is { } ajena) return ajena;   // CAMBIO 150
            var n = await _repo.LoteAsync(dto);
            await Auditar("Oferta_Lote", dto.Ids, dto);
            var que = dto.Activo is true ? "activadas" : dto.Activo is false ? "desactivadas" : "actualizadas";
            return Json(new { ok = true, mensaje = $"{n} oferta{(n == 1 ? "" : "s")} {que}." });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Eliminar([FromBody] List<int> ids)
        {
            if (ids is null || ids.Count == 0) return BadRequest(new { mensaje = "No elegiste ninguna oferta." });
            if (await Ajenas(ids) is { } ajena) return ajena;   // CAMBIO 150
            var n = await _repo.EliminarAsync(ids);
            await HttpContext.BorrarDestinosAsync("SRV", ids);   // CAMBIO 149: sus webs también
            await Auditar("Oferta_Eliminar", ids, new { ids });
            return Json(new { ok = true, mensaje = $"Se eliminaron {n} oferta{(n == 1 ? "" : "s")}." });
        }

        [HttpGet]
        public async Task<IActionResult> Exportar([FromQuery] OfertaFiltro f)
        {
            await SoloMias(f);   // CAMBIO 150
            f.Pagina = 1; f.Tam = 100;
            var todas = new List<OfertaItem>();
            while (true)
            {
                var (items, total) = await _repo.ListarAsync(f);
                todas.AddRange(items);
                if (todas.Count >= total || !items.Any()) break;
                f.Pagina++;
            }
            var sb = new StringBuilder();
            sb.AppendLine(Csv.Fila("Nº", "Hotel", "Destino", "Régimen", "Entrada", "Salida", "Noches", "Campaña", "Precio base", "Tasas", "Descuento %", "Precio web",
                                   "Moneda", "Origen", "Vuelos", "Activa", "Código", "Usuario"));
            foreach (var o in todas)
                sb.AppendLine(Csv.Fila(o.Id_Servicio, o.Hotel, o.Destino, $"{o.Id_Regimen} {o.Regimen}", o.Desde.ToString("dd/MM/yyyy"), o.Hasta.ToString("dd/MM/yyyy"),
                    o.Noches, o.Campanya, o.Precio_Base, o.Tasas, o.Descuento, o.PrecioWeb, o.Id_Moneda, o.Origen, o.Vuelos, o.Activo, o.Codigo, o.Usuario));
            return Csv.Archivo(sb, $"eurovip-{(OfertaRepository.TipoDe(f.Tipo) == OfertaRepository.TipoPaquete ? "paquetes" : "solo-hotel")}-{DateTime.Now:yyyyMMdd-HHmm}.csv");
        }

        private Task Auditar(string tipo, IEnumerable<int> ids, object cambios) =>
            _aud.AuditarAsync(tipo, ids, cambios, User.Identity?.Name ?? "desconocido",
                HttpContext.Connection.RemoteIpAddress?.ToString(), Request.Headers.UserAgent.ToString());
    }
}
