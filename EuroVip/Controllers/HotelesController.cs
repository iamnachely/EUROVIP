using EuroVip.Models;
using EuroVip.Helpers;
using EuroVip.Repositories;
using EuroVip.Services;
using Microsoft.AspNetCore.Mvc;

namespace EuroVip.Controllers
{
    /// <summary>
    /// Fase 2 — Carga de Hoteles. Equivale a /Inicio2/Index?tipoServicio=HOTEL + modal "Nueva Oferta" de BackTiTan,
    /// guardando en [Eurovip].[inicio] con tipo_servicio = 'HOTEL'.
    /// Foto: Eurovip.multimedia tipo HOTEL (id_hotel = id_servicio de la tarjeta) → multimedia/hoteles/{id}/. Va con el hotel,
    /// no con el nombre. Si un hotel aún no tiene foto nueva se muestra la de antes (wwwroot/imagenes/hoteles/{nombre}.webp).
    /// </summary>
    public class HotelesController : Controller
    {
        private const string TipoImagen = "hoteles";
        private readonly IHotelRepository _repo;
        private readonly IImagenesLocales _img;
        private readonly ILogger<HotelesController> _logger;
        private readonly IMultimedia _mm;
        private readonly IBookingMotor _bm;
        private const string TipoMm = "HOTEL";

        public HotelesController(IHotelRepository repo, IImagenesLocales img, ILogger<HotelesController> logger, IMultimedia mm, IBookingMotor bm)
        {
            _bm = bm;
            _mm = mm;
            _repo = repo;
            _img = img;
            _logger = logger;
        }

        public async Task<IActionResult> Index()
        {
            var modelo = new HotelesPaginaViewModel
            {
                Monedas = await _repo.MonedasAsync(),
                Estadisticas = await _repo.EstadisticasAsync(await SoloMiasAsync()),
                Destinos = await _repo.DestinosAsync()
            };
            return View(modelo);
        }

        // Usuario con webs asignadas: solo ve y toca los hoteles de sus webs, como en el resto de las cargas (CAMBIO 150).
        // Mientras falte el script MULTIWEB_HOTELES los hoteles son de todas las webs y todo sigue como siempre.
        private async Task<bool> HotListoAsync() => (await HttpContext.RequestServices.GetRequiredService<CargaDestinos>().TiposAsync()).Contains("HOT");
        private async Task<string> SoloMiasAsync() => await HotListoAsync() ? await HttpContext.SqlSoloMiasAsync("HOT", "i.id_servicio") : "";
        private async Task<IActionResult?> Ajeno(int id) =>
            await HotListoAsync() && await HttpContext.NoEsSuyaAsync("HOT", new[] { id }) is string m ? NotFound(new { mensaje = m }) : null;

        [HttpGet]
        public async Task<IActionResult> Listar([FromQuery] HotelFiltro filtro)
        {
            filtro.SoloMias = await SoloMiasAsync();
            var resultado = await _repo.ListarAsync(filtro);
            var portadas = await _mm.PortadasAsync(TipoMm);
            foreach (var h in resultado.Items)
                h.Imagen = portadas.TryGetValue(h.Id_Servicio.ToString(), out var u) ? u : _img.Buscar(TipoImagen, h.Id_Destino)?.Url;
            var stats = await _repo.EstadisticasAsync(filtro.SoloMias);
            return Json(new { resultado.Items, resultado.Total, resultado.Pagina, resultado.Tam, resultado.Paginas, stats });
        }

        // ---- Booking Motor (API de maestros): elegir país → destino → hotel para completar el formulario ----
        private async Task<IActionResult> BM(Func<Task<object?>> f)
        {
            if (!_bm.Configurado) return StatusCode(503, new { mensaje = "Booking Motor no está configurado en este servidor (falta la clave BookingMotor:Token)." });
            try { return Json(await f()); }
            catch (OperationCanceledException) { return StatusCode(499); }
            catch (Exception ex) { _logger.LogWarning(ex, "Booking Motor"); return StatusCode(502, new { mensaje = "No se pudo consultar Booking Motor. Prueba de nuevo en un momento." }); }
        }
        [HttpGet] public Task<IActionResult> BmPaises(CancellationToken ct) => BM(async () => await _bm.PaisesAsync(ct));
        [HttpGet] public Task<IActionResult> BmDestinos(string pais, CancellationToken ct) => BM(async () => await _bm.DestinosAsync(pais, ct));
        /// <summary>Busca por nombre en todos los hoteles de un destino de Booking Motor y marca los que ya están cargados.</summary>
        [HttpGet]
        public Task<IActionResult> BmBuscar(string destino, string? q, int pagina) => BM(async () =>
        {
            var b = _bm.Buscar(destino, q, pagina);
            // 26/11/2026: el código que se guarda es el del DESTINO de Booking Motor (varios hoteles lo comparten), así que «ya cargado» se decide por nombre.
            var cargados = (await _repo.NombresAsync()).Select(ExcelTabla.Clave).ToHashSet();
            return new { b.Listo, b.Cargados, b.TotalDestino, b.Total, b.Pagina, b.Paginas, b.Error,
                         hoteles = b.Hoteles.Select(h => new { h.Codigo, h.Nombre, h.Imagen, h.Estrellas, h.Direccion, cargado = cargados.Contains(ExcelTabla.Clave(h.Nombre)) }) };
        });

        public sealed class BmCargarDto
        {
            public List<string>? Codigos { get; set; }
            /// <summary>Id numérico del DESTINO de Booking Motor elegido (ej. 603258): es el código que va en la descripción («Régimen -603258»), igual que en ViajeVDT.</summary>
            public string? DestinoBm { get; set; }
            /// <summary>Destino de la Home donde salen (uno que exista en Herramientas › Destinos).</summary>
            public string? Destino { get; set; }
            public string? Pais { get; set; }
            public string? Regimen { get; set; }
            public bool Visible { get; set; } = true;
            /// <summary>«¿Para qué web es?»: vale para todos los hoteles elegidos.</summary>
            public DestinoSeleccion? Destinos { get; set; }
        }

        /// <summary>
        /// Carga a la Home los hoteles elegidos de Booking Motor: el nombre, el código y la foto salen de Booking Motor; el resto con lo
        /// habitual del formulario (campaña General-DT, sección HOTELES BOOKINGMOTOR, salida desde Santo Domingo, DOP) y SIN noches (el hotel no las lleva; pedido de la usuaria 20/11/2026).
        /// Pasa por las mismas reglas que el formulario y el Excel. Devuelve el resultado de cada hotel.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> BmCargar([FromBody] BmCargarDto d)
        {
            if (!_bm.Configurado) return StatusCode(503, new { mensaje = "Booking Motor no está configurado en este servidor." });
            var codigos = (d.Codigos ?? new()).Select(c => (c ?? "").Trim().ToLowerInvariant()).Where(c => c.Length > 0).Distinct().Take(60).ToList();
            if (codigos.Count == 0) return BadRequest(new { mensaje = "Elige al menos un hotel." });
            var codigoBm = new string((d.DestinoBm ?? "").Where(char.IsAsciiDigit).ToArray());
            if (codigoBm.Length == 0) return BadRequest(new { mensaje = "Falta el destino de Booking Motor: vuelve a elegirlo (paso 2)." });
            var destino = ReglasDatos.Limpiar(d.Destino);
            if (string.IsNullOrWhiteSpace(destino)) return BadRequest(new { mensaje = "Elige el destino de la Home donde saldrán los hoteles." });
            var regimen = Regimenes.FirstOrDefault(r => r.Equals((d.Regimen ?? "").Trim(), StringComparison.OrdinalIgnoreCase)) ?? "Solo Habitación";
            var pais = (d.Pais ?? "DO").Trim().ToUpperInvariant();
            if (pais.Length != 2) pais = "DO";

            // «¿Para qué web es?» se revisa ANTES de guardar ninguno
            var (malWeb, permisoWeb, _) = await HttpContext.RevisarDestinosAsync(d.Destinos, nueva: true);
            if (malWeb is not null) return BadRequest(new { mensaje = malWeb });
            var hotListo = await HotListoAsync();

            var camps = (await _repo.CampanyasAsync(HotelRepository.IdiomaHotel)).ToList();
            var conts = (await _repo.ContenedoresAsync(HotelRepository.IdiomaHotel)).ToList();
            var camp = camps.FirstOrDefault(c => c.Id_Campanya == 99) ?? camps.FirstOrDefault(c => (c.Nombre ?? "").Contains("general", StringComparison.OrdinalIgnoreCase));
            var cont = conts.FirstOrDefault(c => (c.Nombre ?? "").Contains("BOOKINGMOTOR", StringComparison.OrdinalIgnoreCase))
                    ?? conts.FirstOrDefault(c => (c.Nombre ?? "").Trim().Equals("HOTEL", StringComparison.OrdinalIgnoreCase));
            if (camp is null) return BadRequest(new { mensaje = "No hay una campaña General en español. Créala primero." });

            var existentes = (await _repo.NombresAsync()).Select(ExcelTabla.Clave).ToHashSet();
            var resultado = new List<object>();
            var guardados = 0;
            foreach (var codigo in codigos)
            {
                var h = await _bm.HotelAsync(codigo);
                if (h is null) { resultado.Add(new { codigo, ok = false, mensaje = "Booking Motor no tiene ese hotel." }); continue; }
                var dto = new HotelGuardarDto
                {
                    Id_Destino = h.Nombre, CaratulaDestino = destino, Descripcion = $"{regimen} -{codigoBm}", Id_Idioma = HotelRepository.IdiomaHotel,
                    Id_Campanya = camp.Id_Campanya, Id_Moneda = "DOP", Noches = null, Id_Pais_Origen = "DO", Origen = "Santo Domingo",
                    Id_PaisDestino = pais, Id_Contenedor = cont?.Id_Contenedor, Posicion_Destino = 1, Estado = d.Visible
                };
                Preparar(dto);
                var mal = CargaExcel.ErrorModelo(dto);
                if (mal is null && await RevisarAsync(dto) is var (_, m)) mal = m;
                if (mal is null && existentes.Contains(ExcelTabla.Clave(dto.Id_Destino))) mal = $"Ya hay un hotel llamado «{dto.Id_Destino}»: edítalo en la lista.";
                if (mal is not null) { resultado.Add(new { codigo, nombre = h.Nombre, ok = false, mensaje = mal }); continue; }
                try
                {
                    var id = await _repo.CrearAsync(dto);
                    var avisoWeb = hotListo ? await HttpContext.GuardarDestinosAsync("HOT", id, d.Destinos, permisoWeb, nueva: true) : "";
                    var foto = false;
                    try
                    {
                        if (await _bm.FotoAsync(codigo) is { } f)
                        {
                            await using var ms = new MemoryStream(f.Bytes);
                            await _mm.SubirAsync(TipoMm, id.ToString(), "PORTADA", ms, f.Nombre);
                            foto = true;
                        }
                    }
                    catch (Exception ex) { _logger.LogInformation(ex, "Booking Motor: foto del hotel {Codigo} no guardada", codigo); }
                    await PorDefectoAsync(TipoMm, id, dto.CaratulaDestino, foto || _img.Buscar(TipoImagen, dto.Id_Destino) is not null);
                    await Auditar("Hotel_Crear", id, new { dto, origen = "BookingMotor", codigo, destinoBm = codigoBm });
                    existentes.Add(ExcelTabla.Clave(dto.Id_Destino)); guardados++;
                    resultado.Add(new { codigo, nombre = h.Nombre, ok = true, id, foto, mensaje = (foto ? "Cargado con su foto." : "Cargado (sin foto).") + avisoWeb });
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Booking Motor: no se pudo guardar el hotel {Codigo}", codigo);
                    resultado.Add(new { codigo, nombre = h.Nombre, ok = false, mensaje = "No se pudo guardar. Intenta de nuevo." });
                }
            }
            return Json(new { ok = guardados > 0, guardados, total = codigos.Count, resultado,
                mensaje = guardados == codigos.Count ? $"¡Listo! {guardados} hotel(es) cargados a la Home." : $"{guardados} de {codigos.Count} cargados. Mira el detalle." });
        }

        [HttpGet] public Task<IActionResult> BmHoteles(string destino, string? q, int pagina, CancellationToken ct) => BM(async () => await _bm.HotelesAsync(destino, q, pagina, ct));

        [HttpGet]
        public async Task<IActionResult> Estadisticas() => Json(await _repo.EstadisticasAsync(await SoloMiasAsync()));

        [HttpGet]
        public async Task<IActionResult> Obtener(int id)
        {
            if (await Ajeno(id) is { } ajeno) return ajeno;
            var hotel = await _repo.ObtenerAsync(id);
            return hotel is null ? NotFound(new { mensaje = "No encontramos ese hotel." }) : Json(hotel);
        }

        // Hoteles solo en ES: campañas y secciones siempre del idioma español.
        [HttpGet]
        public async Task<IActionResult> Campanyas() => Json(await _repo.CampanyasAsync(HotelRepository.IdiomaHotel));

        [HttpGet]
        public async Task<IActionResult> Contenedores() => Json(await _repo.ContenedoresAsync(HotelRepository.IdiomaHotel));

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Guardar([FromBody] HotelGuardarDto dto)
        {
            // Limpia espacios y deja la descripción con el formato de ViajeVDT: "Régimen -Código"
            Preparar(dto);
            if (!ModelState.IsValid)
            {
                var errores = ModelState.Where(x => x.Value?.Errors.Count > 0)
                    .ToDictionary(x => x.Key, x => x.Value!.Errors.First().ErrorMessage);
                return BadRequest(new { mensaje = "Revisa los campos marcados.", errores });
            }
            if (dto.Id_Servicio is int idH && await Ajeno(idH) is { } ajeno) return ajeno;
            // Nada de nombres basura ("222") ni destinos que no existen o están mal escritos.
            if (await RevisarAsync(dto) is var (campo, mal))
                return BadRequest(new { mensaje = mal, errores = new Dictionary<string, string> { [campo] = mal } });
            // «¿Para qué web es?» se revisa ANTES de guardar (permiso del usuario, webs y mercados válidos), como en Excursiones
            var (malWeb, permisoWeb, servWeb) = await HttpContext.RevisarDestinosAsync(dto.Destinos, dto.Id_Servicio is null, "HOT", dto.Id_Servicio);
            var hotListo = (await servWeb.TiposAsync()).Contains("HOT");   // sin el script MULTIWEB_HOTELES el hotel se guarda como siempre (para todas)
            if (malWeb is null && dto.Destinos?.Cambiado == true && !hotListo
                && (dto.Destinos.Webs.Count + dto.Destinos.Mercados.Count + dto.Destinos.ExcluirWebs.Count + dto.Destinos.ExcluirMercados.Count) > 0)
                malWeb = CargaDestinos.FaltaScriptHoteles;
            if (malWeb is not null) return BadRequest(new { mensaje = malWeb, errores = new Dictionary<string, string> { ["Destinos"] = malWeb } });
            // CAMBIO 139: precio mínimo de la vista Hoteles
            using (var cnMin = HttpContext.RequestServices.GetRequiredService<ICircuitoRepository>().Conexion())
                if (await PreciosMinimos.ObtenerAsync(cnMin, PreciosMinimos.Hoteles) is decimal min && PreciosMinimos.Bajo(min, dto.PrecioWeb))
                    return BadRequest(PreciosMinimos.Rechazo(PreciosMinimos.Hoteles, min, new[] { ((string?)dto.Id_Destino, dto.PrecioWeb!.Value) }, nameof(dto.PrecioWeb)));

            try
            {
                if (dto.Id_Servicio is null)
                {
                    var id = await _repo.CrearAsync(dto);
                    await InfoAsync(id, dto.Info);   // CAMBIO 130
                    await PorDefectoAsync(TipoMm, id, dto.CaratulaDestino, _img.Buscar(TipoImagen, dto.Id_Destino) is not null);
                    var avisoWebNuevo = hotListo ? await HttpContext.GuardarDestinosAsync("HOT", id, dto.Destinos, permisoWeb, true) : "";
                    await Auditar("Hotel_Crear", id, dto);
                    _logger.LogInformation("Hotel {Id} creado por {Usuario}", id, User.Identity?.Name);
                    return Json(new { ok = true, id, mensaje = $"¡Listo! \"{dto.Id_Destino}\" se agregó a la vitrina." + avisoWebNuevo });
                }

                var antes = await _repo.ObtenerAsync(dto.Id_Servicio.Value);
                if (antes is null)
                    return NotFound(new { mensaje = "Ese hotel ya no existe. Recarga la página." });

                await _repo.EditarAsync(dto);
                var avisoWeb = hotListo ? await HttpContext.GuardarDestinosAsync("HOT", dto.Id_Servicio.Value, dto.Destinos, permisoWeb, false) : "";
                await InfoAsync(dto.Id_Servicio.Value, dto.Info);   // CAMBIO 130
                await PorDefectoAsync(TipoMm, dto.Id_Servicio.Value, dto.CaratulaDestino, _img.Buscar(TipoImagen, dto.Id_Destino) is not null || _img.Buscar(TipoImagen, antes.Id_Destino ?? "") is not null);
                await Auditar("Hotel_Editar", dto.Id_Servicio.Value, new { antes, despues = dto });

                // La imagen va por nombre: si cambió el nombre del hotel, la imagen lo sigue.
                // Si otro hotel aún usa el nombre viejo, se copia en vez de mover.
                var movida = false;
                if (_img.NombreArchivo(antes.Id_Destino ?? "") != _img.NombreArchivo(dto.Id_Destino))
                {
                    var siguenUsandola = (await _repo.NombresAsync()).Any(n => _img.NombreArchivo(n) == _img.NombreArchivo(antes.Id_Destino ?? ""));
                    movida = _img.Renombrar(TipoImagen, antes.Id_Destino ?? "", dto.Id_Destino, copiar: siguenUsandola);
                }
                return Json(new { ok = true, id = dto.Id_Servicio, mensaje = (movida ? "Cambios guardados. La foto pasó al nombre nuevo." : "Cambios guardados.") + avisoWeb });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error guardando hotel {@Dto}", dto);
                return StatusCode(500, new { mensaje = "No se pudo guardar. Intenta de nuevo en unos segundos." });
            }
        }

        /// <summary>Limpia espacios y deja la descripción con el formato de ViajeVDT: "Régimen -Código".</summary>
        private static void Preparar(HotelGuardarDto dto)
        {
            dto.Id_Destino = dto.Id_Destino?.Trim() ?? "";
            dto.CaratulaDestino = dto.CaratulaDestino?.Trim();
            var d = System.Text.RegularExpressions.Regex.Match(dto.Descripcion ?? "", @"^(.+?)\s*-\s*([A-Za-z0-9]+)\s*$");
            if (d.Success) dto.Descripcion = $"{d.Groups[1].Value.Trim()} -{d.Groups[2].Value}";
        }

        /// <summary>
        /// Reglas para guardar un hotel (las mismas en el formulario y en Cargar Excel): nada de nombres basura ("222")
        /// ni destinos que no existen o están mal escritos. Devuelve el campo y el error, o null.
        /// </summary>
        private async Task<(string Campo, string Mensaje)?> RevisarAsync(HotelGuardarDto dto)
        {
            dto.Id_Destino = ReglasDatos.Limpiar(dto.Id_Destino);
            dto.CaratulaDestino = ReglasDatos.Limpiar(dto.CaratulaDestino);
            if (ReglasDatos.Nombre("nombre de hotel", dto.Id_Destino, 3) is string malHotel) return ("Id_Destino", malHotel);
            if (await _repo.ErrorDestinoAsync(dto.CaratulaDestino) is string malDestino) return ("CaratulaDestino", malDestino);
            if (await _repo.RevisarCodigoProveedorAsync(dto) is var (campo, mal)) return (campo, mal);   // FASE 38
            return null;
        }

        // ================= CARGAR EXCEL (muchos hoteles de una vez) =================
        private static readonly string[] Columnas = new[]
        {
            "Hotel", "Destino", "Régimen", "Código hotel", "Precio", "Noches", "Moneda", "Campaña", "País salida", "Ciudad salida",
            "País destino", "Latitud", "Longitud", "Sección de la web", "Visible", "Código interno", "Proveedor", "Notas", "Prioridad", "Precio proveedor"
        }.Concat(CargaExcel.NombresInfo).ToArray();
        /// <summary>Información para el cliente del hotel (CAMBIO 130): Incluye, No incluye, Condiciones… null = no se toca.</summary>
        private async Task InfoAsync(int idServicio, InfoClienteDto? info)
        {
            if (info is null) return;
            using var cn = HttpContext.RequestServices.GetRequiredService<ICircuitoRepository>().Conexion();
            await InfoCliente.GuardarAsync(cn, "HOTEL", idServicio, info);
        }

        private static readonly string[] Regimenes = { "Solo Habitación", "Alojamiento y Desayuno", "Media Pensión", "Pensión Completa", "Todo Incluido", "Room Only" };

        /// <summary>Columnas del Excel con sus listas (lo que hay en la base AHORA): para la plantilla, las coincidencias y el editor de filas.</summary>
        private async Task<List<CargaExcelColumna>> ColumnasExcelAsync()
        {
            var camps = (await _repo.CampanyasAsync(HotelRepository.IdiomaHotel)).ToList();
            var conts = (await _repo.ContenedoresAsync(HotelRepository.IdiomaHotel)).ToList();
            var monedas = (await _repo.MonedasAsync()).Select(m => m.Codigo.Trim().ToUpperInvariant()).ToList();
            var destinos = (await _repo.DestinosAsync()).Where(d => !string.IsNullOrWhiteSpace(d)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var proveedores = await _repo.ProveedoresAsync();
            List<CargaExcelOpcion> paises;
            using (var cn = HttpContext.RequestServices.GetRequiredService<ICircuitoRepository>().Conexion())
                paises = (await Dapper.SqlMapper.QueryAsync<(string Id, string Nombre)>(cn,
                    "SELECT LTRIM(RTRIM(id_pais)), LTRIM(RTRIM(nombre)) FROM Eurovip.pais WHERE id_idioma = 'ES' AND LEN(LTRIM(RTRIM(id_pais))) = 2 ORDER BY nombre"))
                    .DistinctBy(p => p.Id).Select(p => new CargaExcelOpcion(p.Id, p.Nombre)).ToList();
            CargaExcelColumna Num(string n, string campo, params string[] alias) => new() { Nombre = n, Alias = alias, Campo = campo, Tipo = "numero" };
            return new List<CargaExcelColumna>
            {
                new() { Nombre = "Hotel", Alias = new[] { "Nombre", "Nombre del hotel" }, Campo = "Id_Destino", Obligatoria = true },
                new() { Nombre = "Destino", Campo = "CaratulaDestino", Obligatoria = true, Opciones = destinos.Select(d => new CargaExcelOpcion(d.Trim(), d.Trim())).ToList() },
                new() { Nombre = "Régimen", Alias = new[] { "Regimen" }, Campo = "Descripcion", Obligatoria = true, Opciones = Regimenes.Select(r => new CargaExcelOpcion(r, r)).ToList() },
                new() { Nombre = "Código hotel", Alias = new[] { "Codigo hotel" }, Campo = "Descripcion", Obligatoria = true },
                Num("Precio", "PrecioWeb", "Precio web", "Precio desde"), Num("Noches", "Noches"),
                CargaExcel.ColumnaMoneda(monedas),
                new() { Nombre = "Campaña", Alias = new[] { "Campanya" }, Campo = "Id_Campanya",
                        Opciones = camps.Select(c => new CargaExcelOpcion(c.Nombre?.Trim() ?? c.Id_Campanya.ToString(), c.Nombre?.Trim() ?? "", c.Id_Campanya.ToString())).ToList() },
                new() { Nombre = "País salida", Alias = new[] { "Pais salida", "País de salida", "País origen" }, Campo = "Id_Pais_Origen", Opciones = paises },
                new() { Nombre = "Ciudad salida", Alias = new[] { "Ciudad de salida", "Origen" }, Campo = "Origen" },
                new() { Nombre = "País destino", Alias = new[] { "Pais destino" }, Campo = "Id_PaisDestino", Opciones = paises },
                new() { Nombre = "Latitud", Campo = "Latitud" }, new() { Nombre = "Longitud", Campo = "Longitud" },
                new() { Nombre = "Sección de la web", Alias = new[] { "Sección", "Seccion" }, Campo = "Id_Contenedor",
                        Opciones = conts.Select(c => new CargaExcelOpcion(c.Nombre.Trim(), c.Nombre.Trim())).ToList() },
                CargaExcel.ColumnaSiNo("Visible", "Activo"),
                new() { Nombre = "Código interno", Alias = new[] { "Codigo interno" }, Campo = "Codigo" },
                CargaExcel.ColumnaProveedor(proveedores),
                new() { Nombre = "Notas", Campo = "Notas", Tipo = "largo" },
                Num("Prioridad", "Peso", "Peso"), Num("Precio proveedor", "Precio_Proveedor", "Precio del proveedor"),
            }.Concat(CargaExcel.ColumnasInfo()).Concat(await HotListoAsync() ? DestinosExcel.Columnas() : Array.Empty<CargaExcelColumna>()).ToList();   // + Webs, Mercados, Excluir (opcionales)   // + Incluye … Oferta especial (opcionales)
        }

        /// <summary>Plantilla: hoja «Hoteles» (una fila por hotel) y hoja «Instrucciones» con campañas, secciones, monedas y destinos.</summary>
        [HttpGet]
        public async Task<IActionResult> Plantilla()
        {
            var camps = (await _repo.CampanyasAsync(HotelRepository.IdiomaHotel)).ToList();
            var conts = (await _repo.ContenedoresAsync(HotelRepository.IdiomaHotel)).ToList();
            var monedas = (await _repo.MonedasAsync()).ToList();
            var destinos = (await _repo.DestinosAsync()).ToList();
            var proveedores = await _repo.ProveedoresAsync();
            // Se escribe el NOMBRE (es lo que trae la lista desplegable); antes ponía el número y al subir la plantilla salía «reconocido por parecido»
            var camp = (CampanyaPorDefecto(camps) ?? camps.FirstOrDefault())?.Nombre?.Trim();
            // Destinos de ejemplo que SÍ existen (si no, la fila de ejemplo saldría con error al subirla)
            string Dest(string quiero, int i) => destinos.FirstOrDefault(x => ExcelTabla.Clave(x) == ExcelTabla.Clave(quiero)) ?? destinos.ElementAtOrDefault(i) ?? quiero;
            var seccion = conts.FirstOrDefault(c => ExcelTabla.Clave(c.Nombre).Contains("hotel"))?.Nombre ?? conts.FirstOrDefault()?.Nombre;
            var datos = new ExcelTabla.Hoja("Hoteles", await HotListoAsync() ? Columnas.Concat(DestinosExcel.Titulos).ToArray() : Columnas, new List<object?[]>
            {
                new object?[] { "Riu Palace Bavaro", Dest("Punta Cana", 0), "Todo Incluido", "603258", 1290m, 7, "DOP", camp, "DO", "Santo Domingo", "DO", "18.7357", "-68.4447", seccion, "Sí", "HOTRIUPB1", proveedores.FirstOrDefault()?.Nombre, null, 1, 1450m },
                new object?[] { "Iberostar Selection Hacienda Dominicus", Dest("La Romana", 1), "Todo Incluido", "702115", 1450m, 7, "DOP", camp, "DO", "Santo Domingo", "DO", null, null, seccion, "Sí", "", "", "Ejemplo: borra estas filas y pon tus hoteles.", null, null },
            }, new double[] { 38, 18, 20, 13, 11, 9, 9, 11, 11, 14, 12, 11, 11, 22, 9, 16, 30, 40, 11, 16 })
            {
                Listas = CargaExcel.Listas(await ColumnasExcelAsync())
            };
            var ayuda = new List<object?[]>
            {
                new object?[] { "Hotel", "Obligatorio. Nombre del hotel (no debe existir ya en la vitrina).", null },
                new object?[] { "Destino", "Obligatorio. Tal cual está en Eurovip (lista abajo).", null },
                new object?[] { "Régimen", "Obligatorio. Ej.: " + string.Join(" · ", Regimenes), null },
                new object?[] { "Código hotel", "Obligatorio. Código numérico del hotel (3 a 12 cifras).", null },
                new object?[] { "Precio / Noches", "Precio «desde» y noches (opcionales).", null },
                new object?[] { "Moneda", "Código (lista abajo). Vacío = DOP.", null },
                new object?[] { "Campaña", "Elígela en la lista (también se entiende el número de la hoja Instrucciones)." + (camp is null ? "" : $" Vacío = {camp}."), null },
                new object?[] { "País salida / Ciudad salida", "País en 2 letras (DO, ES…) y ciudad. Vacío = DO · Santo Domingo (lo más común).", null },
                new object?[] { "País destino", "2 letras. Vacío = DO.", null },
                new object?[] { "Latitud / Longitud", "Opcionales (para el mapa).", null },
                new object?[] { "Sección de la web", "Nombre de la sección (lista abajo). Sin sección el hotel queda oculto.", null },
                new object?[] { "Visible", "Sí o No. Vacío = Sí.", null },
                new object?[] { "Código interno", "Opcional. Tu código: letras y números, sin espacios, tildes ni símbolos. No se puede repetir en ningún producto.", null },
                new object?[] { "Proveedor", "Opcional. De dónde sale la oferta: nombre o código como en la hoja «Proveedores».", null },
                new object?[] { "Prioridad", "Opcional. 1 sale primero en la web, 2 segundo… Vacío = se ordena por precio.", null },
                new object?[] { "Precio proveedor", "Opcional. Precio del proveedor en su web (nuestro precio no cambia).", null },
                CargaExcel.AyudaInfo(3),
            };
            if (await HotListoAsync())   // Webs, Mercados, Excluir y las webs válidas
                ayuda.AddRange(DestinosExcel.Ayuda(await HttpContext.RequestServices.GetRequiredService<CargaDestinos>().WebsAsync()).Select(a => new object?[] { a[0], a[1], null }));
            ayuda.Add(new object?[] { "", "", null });
            ayuda.Add(new object?[] { "Campañas", "Nombre", "Tipo" });
            ayuda.AddRange(camps.Select(c => new object?[] { c.Id_Campanya.ToString(), c.Nombre, c.Id_Tipo_Servicio }));
            ayuda.Add(new object?[] { "", "", null }); ayuda.Add(new object?[] { "Secciones de la web", "Posición", null });
            ayuda.AddRange(conts.Select(c => new object?[] { c.Nombre, c.Posicion, null }));
            ayuda.Add(new object?[] { "", "", null }); ayuda.Add(new object?[] { "Monedas", "Nombre", null });
            ayuda.AddRange(monedas.Select(m => new object?[] { m.Codigo, m.Nombre, null }));
            ayuda.Add(new object?[] { "", "", null }); ayuda.Add(new object?[] { "Destinos válidos", "", null });
            ayuda.AddRange(destinos.Select(x => new object?[] { x, null, null }));
            return File(ExcelTabla.Crear(datos, new ExcelTabla.Hoja("Instrucciones", new[] { "Columna", "Qué poner", "" }, ayuda, new double[] { 30, 80, 14 }), CatalogoCargas.HojaProveedores(proveedores)),
                        CargaExcel.TipoXlsx, "Eurovip-plantilla-hoteles.xlsx");
        }

        /// <summary>La campaña si el Excel no la trae: la única de tipo Solo Hotel (si hay una sola).</summary>
        private static Common.Data.Entities.Campanya? CampanyaPorDefecto(List<Common.Data.Entities.Campanya> camps)
        {
            var ofertas = camps.Where(c => string.Equals(c.Id_Tipo_Servicio?.Trim(), OfertaRepository.Tipo, StringComparison.OrdinalIgnoreCase)).ToList();
            return ofertas.Count == 1 ? ofertas[0] : camps.Count == 1 ? camps[0] : null;
        }

        /// <summary>Cargar Excel: con guardar = false solo revisa; con guardar = true crea los hoteles de las filas correctas.</summary>
        [HttpPost, ValidateAntiForgeryToken]
        [RequestSizeLimit(CargaExcel.MaxBytes + 100_000)]
        public async Task<IActionResult> CargarExcel(IFormFile? archivo, bool guardar, string? cambios, string? omitir, bool descargar = false, bool sinListas = false, string? mapa = null)
        {
            var (filas, error) = await CargaExcel.LeerAsync(archivo, cambios, omitir);
            if (error is not null) return BadRequest(new { mensaje = error });
            var columnas = await ColumnasExcelAsync();
            var plantilla = CargaExcel.Encabezados(filas!, columnas, mapa);   // columnas con otro nombre o plantilla distinta: se pregunta, no falla
            var ayuda = CargaExcel.Ayudar(filas!, columnas);
            if (descargar) return File(CargaExcel.Corregido("Hoteles", filas!, columnas), CargaExcel.TipoXlsx, "Eurovip-hoteles-corregido.xlsx");
            var camps = (await _repo.CampanyasAsync(HotelRepository.IdiomaHotel)).ToList();
            var conts = (await _repo.ContenedoresAsync(HotelRepository.IdiomaHotel)).ToList();
            var monedas = (await _repo.MonedasAsync()).Select(m => m.Codigo.Trim().ToUpperInvariant()).ToHashSet();
            var existentes = new HashSet<string>((await _repo.NombresAsync()).Select(ExcelTabla.Clave));
            var porDefecto = CampanyaPorDefecto(camps);
            var r = new CargaExcelResultado { Guardado = guardar };
            var vistas = new HashSet<string>();
            var dx = await HotListoAsync() ? await DestinosExcel.CrearAsync(HttpContext) : null;   // columnas Webs / Mercados / Excluir
            var proveedores = await _repo.ProveedoresAsync();
            var codigos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            decimal? minimo; using (var cnMin = HttpContext.RequestServices.GetRequiredService<ICircuitoRepository>().Conexion()) minimo = await PreciosMinimos.ObtenerAsync(cnMin, PreciosMinimos.Hoteles);   // CAMBIO 139
            foreach (var f in filas!)
            {
                var fila = new CargaExcelFila { Fila = f.Numero, Nombre = f.Texto("Hotel", "Nombre", "Nombre del hotel") ?? "" };
                r.Filas.Add(fila);
                string? mal = null;
                // Campaña: número o nombre; vacía = la de por defecto
                var tc = f.Texto("Campaña", "Campanya");
                var camp = tc is null ? porDefecto
                    : camps.FirstOrDefault(c => c.Id_Campanya.ToString() == tc.Trim() || ExcelTabla.Clave(c.Nombre) == ExcelTabla.Clave(tc));
                if (camp is null) fila.Columna = "Campaña";
                if (camp is null) mal = tc is null ? "Escribe la campaña (número o nombre, mira la hoja Instrucciones)." : $"La campaña «{tc}» no existe.";
                // Sección: por nombre; vacía = sin sección (queda oculto)
                var ts = f.Texto("Sección de la web", "Sección", "Seccion");
                var cont = ts is null ? null : conts.FirstOrDefault(c => ExcelTabla.Clave(c.Nombre) == ExcelTabla.Clave(ts));
                if (mal is null && ts is not null && cont is null) fila.Columna = "Sección de la web";
                if (mal is null && ts is not null && cont is null) mal = $"La sección «{ts}» no existe. Mira la hoja Instrucciones.";
                var moneda = (f.Texto("Moneda") ?? "DOP").Trim().ToUpperInvariant();
                if (mal is null && !monedas.Contains(moneda)) { mal = $"La moneda «{moneda}» no existe."; fila.Columna = "Moneda"; }
                var regimen = f.Texto("Régimen", "Regimen"); var codigo = f.Texto("Código hotel", "Codigo hotel");
                if (mal is null && regimen is null) { mal = "Escribe el régimen (ej. Todo Incluido)."; fila.Columna = "Régimen"; }
                if (mal is null && codigo is null) { mal = "Escribe el código del hotel."; fila.Columna = "Código hotel"; }
                var (idProv, malProv) = CatalogoCargas.BuscarProveedor(f.Texto("Proveedor"), proveedores);
                mal ??= malProv;

                var dto = new HotelGuardarDto
                {
                    Id_Destino = fila.Nombre, CaratulaDestino = f.Texto("Destino"), Descripcion = $"{regimen} -{codigo}", Id_Idioma = HotelRepository.IdiomaHotel,
                    Id_Campanya = camp?.Id_Campanya, Id_Moneda = moneda, PrecioWeb = f.Cifra("Precio", "Precio web", "Precio desde"),
                    Noches = f.Cifra("Noches") is decimal n ? (int)Math.Round(n) : null,
                    Id_Pais_Origen = (f.Texto("País salida", "Pais salida", "País de salida", "País origen") ?? "DO").ToUpperInvariant(),   // vacío = DO (lo más común)
                    Origen = f.Texto("Ciudad salida", "Ciudad de salida", "Origen") ?? "Santo Domingo",
                    Id_PaisDestino = (f.Texto("País destino", "Pais destino") ?? "DO").ToUpperInvariant(),
                    Latitud = f.Texto("Latitud"), Longitud = f.Texto("Longitud"), Id_Contenedor = cont?.Id_Contenedor,
                    Estado = f.SiNo(true, "Visible", "Activo"), Notas = f.Texto("Notas"),
                    Peso = f.Cifra("Prioridad", "Peso") is decimal pe ? (short)Math.Round(pe) : null, Precio_Proveedor = f.Cifra("Precio proveedor", "Precio del proveedor"),
                    Codigo = f.Texto("Código interno", "Codigo interno"), Id_Proveedor = idProv,
                    Info = CargaExcel.InfoDeFila(f)
                };
                Preparar(dto);
                mal ??= CargaExcel.ErrorModelo(dto);
                if (mal is null && await RevisarAsync(dto) is var (campoMal, m)) { mal = m; CargaExcel.Marcar(fila, campoMal, columnas); }
                if (mal is null && existentes.Contains(ExcelTabla.Clave(dto.Id_Destino))) mal = $"Ya hay un hotel «{dto.Id_Destino}» en la vitrina: edítalo en la lista.";
                if (mal is null && !vistas.Add(ExcelTabla.Clave(dto.Id_Destino))) mal = "Está repetido en el Excel.";
                if (mal is null && dto.Codigo is not null && !codigos.Add(dto.Codigo)) mal = $"El código «{dto.Codigo}» está repetido en el Excel.";
                if (CargaExcel.RevisarMinimo(r, fila, PreciosMinimos.Hoteles, minimo, dto.PrecioWeb, "Precio", dto.Id_Destino) is string mMin) { if (mal is null) fila.Columna = "Precio"; mal ??= mMin; }
                DestinoSeleccion? selWeb = null;
                if (mal is null && dx is not null) { var (malW, colW, sW) = await dx.LeerAsync(f); if (malW is null) selWeb = sW; else { mal = malW; fila.Columna = colW; } }
                fila.Nombre = dto.Id_Destino;
                fila.Detalle = $"{dto.CaratulaDestino} · {dto.Descripcion} · {(dto.PrecioWeb is decimal p ? p.ToString("N2") + " " + moneda : "sin precio")}";
                fila.Mensaje = mal; fila.Ok = mal is null;
                if (!fila.Ok || !guardar) continue;
                try
                {
                    fila.Id = await _repo.CrearAsync(dto);
                    var avisoW = dx is null ? "" : await dx.GuardarAsync("HOT", fila.Id.Value, selWeb);
                    if (avisoW.Length > 0) fila.Avisos.Add(avisoW.Trim());
                    if (dto.Info is { Vacia: false }) await InfoAsync(fila.Id.Value, dto.Info);
                    await PorDefectoAsync(TipoMm, fila.Id.Value, dto.CaratulaDestino, _img.Buscar(TipoImagen, dto.Id_Destino) is not null);
                    r.Guardadas++;
                    await Auditar("Hotel_Crear", fila.Id.Value, new { dto, excel = archivo!.FileName, fila = f.Numero });
                }
                catch (Exception ex) { fila.Ok = false; fila.Mensaje = "No se pudo guardar: " + ex.Message; _logger.LogError(ex, "Cargar Excel: hotel fila {Fila}", f.Numero); }
            }
            CargaExcel.Completar(r, filas!, columnas, ayuda, sinListas, plantilla);
            r.Mensaje = CargaExcel.Mensaje(r, "hotel", "hoteles");
            return Json(r);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CambiarEstado(int id)
        {
            if (await Ajeno(id) is { } ajeno) return ajeno;
            var nuevo = await _repo.CambiarEstadoAsync(id);
            if (nuevo is null) return NotFound(new { mensaje = "No encontramos ese hotel." });
            await Auditar("Hotel_Estado", id, new { estado_nuevo = nuevo });
            return Json(new { ok = true, estado = nuevo, mensaje = nuevo == true ? "Ahora se ve en la web." : "Oculto de la web." });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Eliminar(int id)
        {
            if (await Ajeno(id) is { } ajeno) return ajeno;
            var eliminado = await _repo.EliminarAsync(id);
            if (eliminado is null) return NotFound(new { mensaje = "No encontramos ese hotel." });
            await _mm.EliminarProductoAsync(TipoMm, id.ToString());   // su foto (Eurovip.multimedia)
            await HttpContext.BorrarDestinosAsync("HOT", new[] { id });   // y sus webs
            await Auditar("Hotel_Eliminar", id, eliminado);
            _logger.LogInformation("Hotel {Id} eliminado por {Usuario}", id, User.Identity?.Name);
            return Json(new { ok = true, mensaje = $"\"{eliminado.Id_Destino}\" se eliminó." });
        }

        // ---------------- foto (Eurovip.multimedia, tipo HOTEL, por número de hotel) ----------------
        /// <summary>La foto de un hotel: la de Eurovip.multimedia o, si aún no tiene, la de antes por nombre.</summary>
        private async Task<object?> FotoAsync(int id, string? nombre)
        {
            var mm = (await _mm.ListarAsync(TipoMm, id.ToString())).FirstOrDefault(x => x.Uso == "PORTADA");
            if (mm is not null) return new { archivo = mm.Ruta, url = mm.Url, bytes = mm.Tamano_Bytes, ancho = mm.Ancho, alto = mm.Alto, nueva = true };
            var vieja = string.IsNullOrWhiteSpace(nombre) ? null : _img.Buscar(TipoImagen, nombre);
            return vieja is null ? null : new { archivo = vieja.Archivo, url = vieja.Url, bytes = vieja.Bytes, ancho = vieja.Ancho, alto = vieja.Alto, nueva = false };
        }

        [HttpGet]
        public async Task<IActionResult> Imagen(int? id, string? nombre) =>
            Json(new { carpeta = id is int n ? $"multimedia/hoteles/{n}/" : null, imagen = id is int i ? await FotoAsync(i, nombre) : null });

        [HttpPost, ValidateAntiForgeryToken, RequestSizeLimit(12_000_000)]
        public async Task<IActionResult> SubirImagen([FromForm] int id, IFormFile? archivo)
        {
            if (await Ajeno(id) is { } ajeno) return ajeno;
            var h = await _repo.ObtenerAsync(id);
            if (h is null) return NotFound(new { mensaje = "Guarda primero el hotel: la foto va con él." });
            if (archivo is null || archivo.Length == 0) return BadRequest(new { mensaje = "Elige una imagen." });
            if (archivo.Length > 10_000_000) return BadRequest(new { mensaje = "La imagen pesa más de 10 MB." });
            if (await ImagenSegura.ExtensionAsync(archivo) is null) return BadRequest(new { mensaje = "El archivo no es una imagen JPG, PNG o WebP." });
            try
            {
                var existia = await FotoAsync(id, h.Id_Destino) is not null;
                await using var st = archivo.OpenReadStream();
                var img = await _mm.SubirAsync(TipoMm, id.ToString(), "PORTADA", st, archivo.FileName);
                await Auditar(existia ? "Hotel_ImagenCambiar" : "Hotel_ImagenSubir", id, new { img.Ruta, img.Tamano_Bytes, original = archivo.FileName });
                return Json(new { ok = true, imagen = new { archivo = img.Ruta, url = img.Url, bytes = img.Tamano_Bytes, ancho = img.Ancho, alto = img.Alto, nueva = true },
                                  mensaje = existia ? "Foto reemplazada." : "Foto guardada." });
            }
            catch (InvalidOperationException ex) { return BadRequest(new { mensaje = ex.Message }); }
        }

        /// <summary>Quita la foto del hotel (la nueva y, si quedaba, la de antes por nombre cuando ningún otro hotel se llama igual).</summary>
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> EliminarImagen(int id)
        {
            if (await Ajeno(id) is { } ajeno) return ajeno;
            var h = await _repo.ObtenerAsync(id);
            if (h is null) return NotFound(new { mensaje = "No encontramos ese hotel." });
            var quitada = await _mm.QuitarUsoAsync(TipoMm, id.ToString(), "PORTADA") > 0;
            var nombre = (h.Id_Destino ?? "").Trim();
            var mismoNombre = (await _repo.NombresAsync()).Count(n => _img.NombreArchivo(n) == _img.NombreArchivo(nombre));
            if (mismoNombre <= 1 && _img.Eliminar(TipoImagen, _img.NombreArchivo(nombre))) quitada = true;
            if (!quitada) return NotFound(new { mensaje = "Ese hotel no tenía foto." });
            await Auditar("Hotel_ImagenEliminar", id, new { nombre });
            return Json(new { ok = true, mensaje = "Foto eliminada." });
        }

        /// <summary>Galería: cada hotel con su foto (nueva o la de antes) y los hoteles que no tienen foto.</summary>
        [HttpGet]
        public async Task<IActionResult> Imagenes()
        {
            var tarjetas = await _repo.TarjetasAsync();
            if (await HotListoAsync() && await HttpContext.CargasMiasAsync("HOT") is { } mias) tarjetas = tarjetas.Where(t => mias.Contains(t.Id)).ToList();
            var fotos = new List<object>();
            var sinFoto = new List<object>();
            foreach (var (id, nombre) in tarjetas)
            {
                var f = await FotoAsync(id, nombre);
                if (f is null) sinFoto.Add(new { id, nombre });
                else fotos.Add(new { id, nombre, foto = f });
            }
            return Json(new { fotos, sinFoto });
        }

        private Task Auditar(string tipo, int id, object cambios) =>
            _repo.AuditarAsync(tipo, id, cambios,
                User.Identity?.Name ?? "desconocido",
                HttpContext.Connection.RemoteIpAddress?.ToString(),
                Request.Headers.UserAgent.ToString());

        /// <summary>Punto 2: si no tiene foto (ni nueva ni la de antes), se le pone la imagen por defecto (la de su destino o la general).</summary>
        private Task PorDefectoAsync(string tipo, object clave, string? destino, bool yaTieneFoto) =>
            HttpContext.RequestServices.GetRequiredService<IImagenesPorDefecto>().AsegurarAsync(tipo, clave.ToString()!, destino, yaTieneFoto);
    }
}
