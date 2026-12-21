using Dapper;
using EuroVip.Helpers;
using EuroVip.Models;
using EuroVip.Repositories;
using EuroVip.Services;
using Microsoft.AspNetCore.Mvc;
using System.Text.RegularExpressions;

namespace EuroVip.Controllers
{
    /// <summary>
    /// "Home de la web": editor visual de lo que ve el cliente (equivale a /Inicio2/Index + /Carrusel/Index de BackTiTan).
    /// Carrusel arriba (slides web/tablet/móvil con su precio "desde") y debajo las secciones con sus tarjetas,
    /// que se ordenan arrastrando. Todo sobre el esquema Eurovip, solo ES.
    /// </summary>
    public class HomeWebController : Controller
    {
        private const long MaxImagen = 8 * 1024 * 1024;
        private readonly IHomeWebRepository _repo;
        private readonly ICircuitoRepository _db;
        private readonly IConfiguration _cfg;
        private readonly ILogger<HomeWebController> _logger;

        private readonly IImagenesLocales _img;
        private readonly IMultimedia _mm;

        public HomeWebController(IHomeWebRepository repo, ICircuitoRepository db, IConfiguration cfg, IImagenesLocales img, ILogger<HomeWebController> logger, IMultimedia mm)
        {
            _img = img;
            _mm = mm;
            _repo = repo;
            _db = db;
            _cfg = cfg;
            _logger = logger;
        }

        /// <summary>Carpetas y URL del slider (Eurovip:Slider). Si faltan en appsettings: {carpeta de imágenes}slider (md, sm).</summary>
        private string Slider(string k)
        {
            var v = _cfg[$"Eurovip:Slider:{k}"];
            if (!string.IsNullOrWhiteSpace(v)) return v;
            var sub = k.EndsWith("Md") ? "slider/md" : k.EndsWith("Sm") ? "slider/sm" : "slider";
            return k.StartsWith("Fisico")
                ? Path.Combine(Multimedia.CarpetaDe(_cfg), sub.Replace('/', Path.DirectorySeparatorChar))
                : $"{Multimedia.UrlDe(_cfg)}/{sub}";
        }

        public IActionResult Index() => View();

        [HttpGet, ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]   // tras mover una tarjeta se ve lo guardado
        public async Task<IActionResult> Datos([FromQuery(Name = "hw")] int? hw)
        {
            var porWeb = await HomePorWeb.ListoAsync(_db);   // CAMBIO 152/153: ?hw=id_web = la Home de esa web (sus secciones y sus slides)
            var webs = porWeb ? await HomePorWeb.WebsAsync(_db) : null;
            var laWeb = hw is int w0 ? webs?.FirstOrDefault(x => x.Id_Web == w0) : null;
            // 26/11/2026: los tres grupos de consultas (tarjetas y slides, fotos y «fuera de la Home») van A LA VEZ, no una tras otra:
            // la pantalla esperaba la suma de todas (≈3 s) y ahora espera solo la más lenta.
            var tDatos = _repo.DatosAsync(porWeb, laWeb?.Propia == true ? laWeb.Id_Web : null);
            var tFotos = FotosAsync();
            var tFuera = _repo.FueraDeHomeAsync();   // qué no sale en la Home y por qué (aviso en la pantalla)
            await Task.WhenAll(tDatos, tFotos, tFuera);
            var d = tDatos.Result;
            if (porWeb)
            {
                d.PorWeb = true;
                d.Webs = webs!;
                if (laWeb is not null) await HomePorWeb.AplicarAsync(_db, d, laWeb);
            }
            d.Imagenes = new HwImagenes { Web = Slider("Url"), Tablet = Slider("UrlMd"), Movil = Slider("UrlSm") };
            foreach (var s in d.Slides) s.Version = VersionSlide(s.Ruta);
            var f = tFotos.Result;
            foreach (var t in d.Contenedores.SelectMany(c => c.Tarjetas).Concat(d.SinContenedor)) PonerImagen(t, f);
            d.Fuera = tFuera.Result;
            return Json(d);
        }

        /// <summary>Qué está cargado y no sale en la Home, con el motivo (lo usan Home de la web, Ofertas y Hoteles).</summary>
        [HttpGet]
        public async Task<IActionResult> Fuera(string? tipo) =>
            Json((await _repo.FueraDeHomeAsync()).Where(f => string.IsNullOrEmpty(tipo) || string.Equals(f.Tipo, tipo, StringComparison.OrdinalIgnoreCase)));

        /// <summary>
        /// Imagen de la tarjeta. Cada tarjeta tiene SU foto (no se comparte con el destino ni con otras tarjetas):
        ///  • HOTEL: la portada HOTEL del hotel (id_servicio) · antes /imagenes/hoteles/{nombre del hotel}.webp
        ///  • CIRCUITO: la portada del circuito (circuito.caratula: URL de multimedia o /imagenes/circuitos/{archivo})
        ///  • las demás (ofertas, excursiones, traslados, cruceros): la foto propia de la tarjeta (multimedia tipo INICIO,
        ///    copiada en inicio.caratulaDestino) · si no tiene, la que ya tenía la tarjeta.
        /// Foto_Tipo / Foto_Clave dicen qué fotos se cambian al pulsar la tarjeta.
        /// </summary>
        private sealed record Fotos(IReadOnlyDictionary<string, string> Hoteles, IReadOnlyDictionary<string, string> Tarjetas, IReadOnlyDictionary<string, string> Destinos);
        private async Task<Fotos> FotosAsync()
        {
            var h = _mm.PortadasAsync("HOTEL"); var i = _mm.PortadasAsync("INICIO"); var d = _mm.PortadasAsync("DESTINO");   // a la vez
            await Task.WhenAll(h, i, d);
            return new(h.Result, i.Result, d.Result);
        }

        private void PonerImagen(HwTarjeta t, Fotos f)
        {
            t.Foto_Tipo = "INICIO"; t.Foto_Clave = t.Id.ToString();
            if (string.Equals(t.Tipo_Servicio, "HOTEL", StringComparison.OrdinalIgnoreCase))
            {
                t.Foto_Tipo = "HOTEL"; t.Foto_Clave = t.Id_Servicio.ToString();
                t.Imagen = f.Hoteles.TryGetValue(t.Id_Servicio.ToString(), out var h) ? h : _img.Buscar("hoteles", t.Id_Destino)?.Url;
            }
            else if (string.Equals(t.Tipo_Servicio, "CIRCUITO", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(t.Nombre_Circuito))
            { t.Foto_Tipo = "CIRCUITO"; t.Foto_Clave = t.Nombre_Circuito.Trim(); }
            else if ((string.Equals(t.Tipo_Servicio, "OFERTA", StringComparison.OrdinalIgnoreCase) || string.Equals(t.Tipo_Servicio, "PAQUETES", StringComparison.OrdinalIgnoreCase)
                      || string.Equals(t.Tipo_Servicio, "COMBINADO", StringComparison.OrdinalIgnoreCase))
                     && !string.IsNullOrWhiteSpace(t.Id_Destino))
            {
                // Paquetes: la foto es la del DESTINO (destino/miches.webp)
                t.Foto_Tipo = "DESTINO"; t.Foto_Clave = t.Id_Destino.Trim();
                if (f.Destinos.TryGetValue(t.Foto_Clave, out var fd)) t.Imagen = fd;
            }

            if (t.Foto_Tipo == "INICIO" && f.Tarjetas.TryGetValue(t.Id.ToString(), out var propia))
                t.Imagen = propia;
            else if ((string.Equals(t.Tipo_Servicio, "EXCURSION", StringComparison.OrdinalIgnoreCase) || string.Equals(t.Tipo_Servicio, "TRASLADO", StringComparison.OrdinalIgnoreCase))
                     && (t.CaratulaDestino ?? "").StartsWith("/imagenes/destinos/", StringComparison.OrdinalIgnoreCase))
                t.Imagen = _img.Buscar("destinos", t.Id_Destino)?.Url;   // la foto de antes de la tarjeta, en la carpeta del proyecto
            else if (string.Equals(t.Tipo_Servicio, "CIRCUITO", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(t.Caratula_Circuito))
                t.Imagen = t.Caratula_Circuito.StartsWith("/") || Uri.IsWellFormedUriString(t.Caratula_Circuito, UriKind.Absolute)
                    ? t.Caratula_Circuito
                    : _img.BuscarArchivo("circuitos", t.Caratula_Circuito.Trim())?.Url;
            var c = t.CaratulaDestino?.Trim();
            if (t.Imagen is null && !string.IsNullOrEmpty(c) && (c.StartsWith("/") || c.StartsWith("http://") || c.StartsWith("https://")))
                t.Imagen = c;
        }

        // ================= SECCIONES =================
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> OrdenSecciones([FromBody] List<int> ids, [FromQuery(Name = "hw")] int? hw)
        {
            var (w, mal) = await WebPropia(hw); if (mal is not null) return mal;
            foreach (var id in ids) if (await DuenoSeccion(w, id) is { } malD) return malD;   // CAMBIO 153: solo secciones de esta web
            await _repo.OrdenContenedoresAsync(ids);
            await Auditar(w is null ? "Home_OrdenSecciones" : "HomeWeb_OrdenSecciones", new { web = w, ids });
            return Json(new { ok = true });
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Seccion([FromBody] HwContenedorDto dto, [FromQuery(Name = "hw")] int? hw)
        {
            if (!ModelState.IsValid) return Error();
            var (w, mal) = await WebPropia(hw); if (mal is not null) return mal;
            if (dto.Id_Contenedor is int ie && await DuenoSeccion(w, ie) is { } malD) return malD;   // CAMBIO 153
            var id = await _repo.GuardarContenedorAsync(dto);
            if (w is int iw && dto.Id_Contenedor is null) await HomePorWeb.SeccionDeLaWebAsync(_db, iw, id);   // nueva: solo de esta web
            await Auditar((w is null ? "Home_" : "HomeWeb_") + (dto.Id_Contenedor is null ? "SeccionCrear" : "SeccionEditar"), new { web = w, dto });
            return Json(new { ok = true, id, mensaje = dto.Id_Contenedor is null ? (w is null ? "Sección creada." : "Sección creada solo para esta web.") : "Sección guardada." });
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> EliminarSeccion(int id, [FromQuery(Name = "hw")] int? hw)
        {
            var (w, mal) = await WebPropia(hw); if (mal is not null) return mal;
            if (await DuenoSeccion(w, id) is { } malD) return malD;   // CAMBIO 153
            if (w is int iw)
            {
                var nt = await HomePorWeb.TarjetasDeSeccionAsync(_db, iw, id);
                await _repo.EliminarContenedorAsync(id);
                await HomePorWeb.TarjetasSinSeccionAsync(_db, iw, id);
                await Auditar("HomeWeb_SeccionEliminar", new { web = iw, id, tarjetas = nt });
                return Json(new { ok = true, mensaje = nt > 0 ? $"Sección eliminada de esta web. Sus {nt} tarjeta(s) quedaron en «Sin sección» y no salen en esta web." : "Sección eliminada de esta web." });
            }
            var n = await _repo.EliminarContenedorAsync(id);
            await Auditar("Home_SeccionEliminar", new { id, tarjetasMovidas = n });
            return Json(new { ok = true, mensaje = n > 0 ? $"Sección eliminada. Sus {n} tarjeta(s) quedaron en «Sin sección»." : "Sección eliminada." });
        }

        // ================= BUSCADOR DE LA WEB: orden de sus pestañas (CAMBIO 134) =================
        [HttpGet]
        public async Task<IActionResult> Buscador() => Json(await BuscadorPestanas.ListarAsync(_db));

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> BuscadorGuardar([FromBody] List<BuscadorPestanas.Cambio> lista)
        {
            var error = await BuscadorPestanas.GuardarAsync(_db, lista ?? new(), User.Identity?.Name ?? "desconocido");
            if (error is not null) return BadRequest(new { mensaje = error });
            await Auditar("Home_BuscadorPestanas", lista!);
            return Json(new { ok = true, mensaje = "Buscador de la web guardado." });
        }

        // ================= TARJETAS =================
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> OrdenTarjetas([FromBody] HwOrdenDto dto, [FromQuery(Name = "hw")] int? hw)
        {
            var (w, mal) = await WebPropia(hw); if (mal is not null) return mal;
            if (w is not null && dto.Id_Contenedor is int ic && await DuenoSeccion(w, ic) is { } malD) return malD;   // CAMBIO 153
            if (w is int iw) { await HomePorWeb.OrdenTarjetasAsync(_db, iw, dto, Usuario); await Auditar("HomeWeb_OrdenTarjetas", new { web = iw, dto }); return Json(new { ok = true }); }
            await _repo.OrdenTarjetasAsync(dto);
            await Auditar("Home_OrdenTarjetas", dto);
            return Json(new { ok = true });
        }

        public class EstadoDto { public int Id { get; set; } public bool Estado { get; set; } }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> EstadoTarjeta([FromBody] EstadoDto dto, [FromQuery(Name = "hw")] int? hw)
        {
            var (w, mal) = await WebPropia(hw); if (mal is not null) return mal;
            if (w is int iw)
            {
                if (await HomePorWeb.EstadoTarjetaAsync(_db, iw, dto.Id, dto.Estado, Usuario) is string e) return BadRequest(new { mensaje = e });
                await Auditar("HomeWeb_TarjetaEstado", new { web = iw, dto });
                return Json(new { ok = true, mensaje = dto.Estado ? "Tarjeta visible en esta web." : "Tarjeta oculta en esta web (en las demás sigue igual)." });
            }
            bool? r;
            try { r = await _repo.EstadoTarjetaAsync(dto.Id, dto.Estado); }
            catch (InvalidOperationException ex) { return BadRequest(new { mensaje = ex.Message }); }
            if (r is null) return NotFound(new { mensaje = "No encontramos esa tarjeta." });
            await Auditar("Home_TarjetaEstado", dto);
            return Json(new { ok = true, mensaje = dto.Estado ? "Tarjeta visible en la web." : "Tarjeta oculta en la web." });
        }

        [HttpGet]
        public async Task<IActionResult> Tarjeta(int id)
        {
            var t = await _repo.TarjetaAsync(id);
            if (t is not null) PonerImagen(t, await FotosAsync());
            return t is null ? NotFound(new { mensaje = "No encontramos esa tarjeta." }) : Json(t);
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> GuardarTarjeta([FromBody] HwTarjetaDto dto)
        {
            if (!ModelState.IsValid) return Error();
            // En un HOTEL, CaratulaDestino es el nombre del destino (no una imagen): solo en las demás tarjetas tiene que ser una URL o una ruta
            if (dto.Tipo_Servicio?.Trim().ToUpperInvariant() != "HOTEL" && !string.IsNullOrWhiteSpace(dto.CaratulaDestino) && !dto.CaratulaDestino.StartsWith("http") && !dto.CaratulaDestino.StartsWith("/"))
                return BadRequest(new { mensaje = "La imagen debe ser una URL (https://…) o una ruta que empiece por /" });
            if (await _repo.RevisarTarjetaAsync(dto) is var (campo, mal))   // FASE 38: moneda y código interno
                return BadRequest(new { mensaje = mal, errores = new Dictionary<string, string> { [campo] = mal } });
            var antes = dto.Id is int i ? await _repo.TarjetaAsync(i) : null;
            var id = await _repo.GuardarTarjetaAsync(dto);
            // El formulario trae la foto que tenía al abrirse: si mientras tanto se cambió (📷), se vuelve a poner la buena
            await _mm.ResincronizarAsync("INICIO", id.ToString());
            if (dto.Tipo_Servicio?.Trim().ToUpperInvariant() is "OFERTA" or "PAQUETES" or "COMBINADO" && !string.IsNullOrWhiteSpace(dto.Id_Destino))
                await _mm.ResincronizarAsync("DESTINO", dto.Id_Destino.Trim());
            // Punto 2: la tarjeta nunca queda sin foto. Según el tipo, la foto es la del hotel, la del destino o la propia de la tarjeta.
            var def = HttpContext.RequestServices.GetRequiredService<IImagenesPorDefecto>();
            var tipoT = dto.Tipo_Servicio?.Trim().ToUpperInvariant();
            if (tipoT == "HOTEL") { var t = await _repo.TarjetaAsync(id); if (t is not null) await def.AsegurarAsync("HOTEL", t.Id_Servicio.ToString(), t.CaratulaDestino, _img.Buscar("hoteles", t.Id_Destino) is not null); }
            else if (tipoT is "OFERTA" or "PAQUETES" or "COMBINADO") await def.AsegurarAsync("DESTINO", dto.Id_Destino.Trim(), null, _img.Buscar("destinos", dto.Id_Destino) is not null);
            else if (tipoT != "CIRCUITO") await def.AsegurarAsync("INICIO", id.ToString(), dto.Id_Destino, !string.IsNullOrWhiteSpace(dto.CaratulaDestino) && dto.CaratulaDestino.StartsWith("http"));
            await Auditar(dto.Id is null ? "Home_TarjetaCrear" : "Home_TarjetaEditar", new { antes, despues = dto });
            return Json(new { ok = true, id, mensaje = dto.Id is null ? "Tarjeta agregada a la Home." : "Tarjeta guardada." });
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> EliminarTarjeta(int id)
        {
            var antes = await _repo.TarjetaAsync(id);
            if (!await _repo.EliminarTarjetaAsync(id)) return NotFound(new { mensaje = "No encontramos esa tarjeta." });
            await _mm.EliminarProductoAsync("INICIO", id.ToString());   // su foto propia (si tenía) se va con ella
            await Auditar("Home_TarjetaEliminar", new { antes });
            return Json(new { ok = true, mensaje = "Tarjeta quitada de la Home." });
        }

        /// <summary>Pone en la Home lo más barato que está a la venta (Eurovip.spActualizaInicio) respetando el orden ya puesto.</summary>
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> TraerOfertas([FromBody] HwActualizarDto? solo)
        {
            try
            {
                var n = await _repo.ActualizarDesdeOfertasAsync(string.IsNullOrWhiteSpace(solo?.Id_Destino) ? null : solo);
                await Auditar("Home_TraerOfertas", new { claves = n });
                return Json(new { ok = true, mensaje = n == 0 ? "No hay ofertas ni circuitos a la venta para traer." : $"Se actualizaron {n} destino(s) con su precio más bajo." });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error trayendo ofertas a la Home");
                return StatusCode(500, new { mensaje = "No se pudo actualizar: " + ex.Message });
            }
        }

        // ================= CARRUSEL =================
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> OrdenSlides([FromBody] List<int> ids, [FromQuery(Name = "hw")] int? hw)
        {
            var (w, mal) = await WebPropia(hw); if (mal is not null) return mal;
            foreach (var id in ids) if (await DuenoSlide(w, id) is { } malD) return malD;   // CAMBIO 153: solo slides de esta web
            await _repo.OrdenSlidesAsync(ids);
            await Auditar("Carrusel_Orden", new { web = w, ids });
            return Json(new { ok = true });
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Slide([FromBody] HwSlideDto dto, [FromQuery(Name = "hw")] int? hw)
        {
            var (w, malWeb) = await WebPropia(hw); if (malWeb is not null) return malWeb;
            if (await DuenoSlide(w, dto.Id_Carrusel) is { } malD) return malD;   // CAMBIO 153: el slide es de esta web
            if (!string.IsNullOrWhiteSpace(dto.Url) && !dto.Url.StartsWith("http") && !dto.Url.StartsWith("/"))
                return BadRequest(new { mensaje = "El enlace debe empezar por https:// o por /" });
            if (ErrorProgramacion(dto.Inicio, dto.Fin) is string mal) return BadRequest(new { mensaje = mal });
            if (!await _repo.EditarSlideAsync(dto)) return NotFound(new { mensaje = "No encontramos ese slide." });
            await Auditar("Carrusel_Editar", new { web = w, dto });
            var prog = dto.Inicio is not null || dto.Fin is not null;
            return Json(new { ok = true, mensaje = prog ? "Slide guardado. Se activa y se desactiva solo según las fechas." : "Slide guardado." });
        }

        /// <summary>Programación opcional del slide: el fin tiene que ser después del inicio y no puede haber pasado ya.</summary>
        private static string? ErrorProgramacion(DateTime? inicio, DateTime? fin)
        {
            if (fin is not null && inicio is not null && fin <= inicio) return "La fecha de fin tiene que ser después de la de inicio.";
            if (fin is not null && fin <= DateTime.Now) return "La fecha de fin ya pasó: elige una fecha futura o quita la programación.";
            return null;
        }

        /// <summary>Nuevo slide con sus 3 imágenes (web obligatoria; tablet y móvil opcionales: si faltan se usa la web).</summary>
        [HttpPost, ValidateAntiForgeryToken]
        [RequestSizeLimit(3 * MaxImagen + 200_000)]
        public async Task<IActionResult> NuevoSlide([FromForm] string nombre, [FromForm] string orientacion, [FromForm] string? url, [FromForm] bool activo,
                                                    [FromForm] DateTime? inicio, [FromForm] DateTime? fin, IFormFile? web, IFormFile? tablet, IFormFile? movil, [FromQuery(Name = "hw")] int? hw)
        {
            var (hwId, malWeb) = await WebPropia(hw); if (malWeb is not null) return malWeb;
            if (web is null) return BadRequest(new { mensaje = "Sube al menos la imagen para web." });
            if (ErrorProgramacion(inicio, fin) is string malProg) return BadRequest(new { mensaje = malProg });
            var baseNombre = Regex.Replace((nombre ?? "").Trim(), @"[^A-Za-z0-9_\-]", "");
            if (baseNombre.Length < 3) return BadRequest(new { mensaje = "Escribe un nombre de archivo de al menos 3 letras (sin espacios ni símbolos)." });
            var ext = await ImagenSegura.ExtensionAsync(web);
            if (ext is null) return BadRequest(new { mensaje = "La imagen web debe ser JPG, PNG o WebP." });
            var ruta = $"{baseNombre}.{(ext == "jpg" ? "jpg" : ext)}";
            if (ruta.Length > 100) return BadRequest(new { mensaje = "El nombre es demasiado largo." });
            if (await _repo.ExisteRutaAsync(ruta)) return BadRequest(new { mensaje = $"Ya hay un slide llamado «{ruta}». Usa otro nombre." });

            var error = await GuardarImagenes(ruta, web, tablet ?? web, movil ?? web, nuevo: true);
            if (error is not null) return BadRequest(new { mensaje = error });
            var id = await _repo.CrearSlideAsync(ruta, orientacion, url, activo, inicio, fin);
            if (hwId is int iw) await HomePorWeb.SlideDeLaWebAsync(_db, iw, id);   // creado desde la Home de una web: solo de esa web
            await Auditar("Carrusel_Crear", new { id, ruta, orientacion, url, activo, inicio, fin, tablet = tablet is not null, movil = movil is not null });
            return Json(new { ok = true, id, mensaje = "Slide creado." });
        }

        [HttpPost, ValidateAntiForgeryToken]
        [RequestSizeLimit(3 * MaxImagen + 200_000)]
        public async Task<IActionResult> ImagenesSlide([FromForm] int id, IFormFile? web, IFormFile? tablet, IFormFile? movil, [FromQuery(Name = "hw")] int? hw)
        {
            var (w, malWeb) = await WebPropia(hw); if (malWeb is not null) return malWeb;
            if (await DuenoSlide(w, id) is { } malD) return malD;   // CAMBIO 153
            var s = await _repo.SlideAsync(id);
            if (s is null) return NotFound(new { mensaje = "No encontramos ese slide." });
            if (web is null && tablet is null && movil is null) return BadRequest(new { mensaje = "Elige al menos una imagen." });
            foreach (var (f, et) in new[] { (web, "web"), (tablet, "tablet"), (movil, "móvil") })   // antes de copiar nada, que las imágenes sirvan
                if (f is not null && (f.Length > MaxImagen || await ImagenSegura.ExtensionAsync(f) is null)) return BadRequest(new { mensaje = $"La imagen {et} debe ser JPG, PNG o WebP de hasta 8 MB." });
            if (await HomePorWeb.ListoAsync(_db))
            {
                // CAMBIO 153: si otra web (o la Home general) usa el mismo archivo, este slide pasa a uno propio antes de reemplazarlo
                try { s.Ruta = await HomePorWeb.ArchivoPropioAsync(_db, id, new[] { "Fisico", "FisicoMd", "FisicoSm" }.Select(Slider).Where(c => !string.IsNullOrWhiteSpace(c)).ToList()); }
                catch (Exception ex) { _logger.LogError(ex, "No se pudo separar el archivo del slide {Id}", id); return StatusCode(500, new { mensaje = "No se pudo preparar la imagen propia de este slide: " + ex.Message }); }
            }
            var error = await GuardarImagenes(s.Ruta, web, tablet, movil, nuevo: false);
            if (error is not null) return BadRequest(new { mensaje = error });
            await Auditar("Carrusel_Imagenes", new { id, s.Ruta, web = web is not null, tablet = tablet is not null, movil = movil is not null });
            return Json(new { ok = true, mensaje = "Imágenes reemplazadas." });
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> EliminarSlide(int id, [FromQuery(Name = "hw")] int? hw)
        {
            var (w, malWeb) = await WebPropia(hw); if (malWeb is not null) return malWeb;
            if (await DuenoSlide(w, id) is { } malD) return malD;   // CAMBIO 153: se borra solo la de esta web
            var ruta = await _repo.EliminarSlideAsync(id);
            if (ruta is null) return NotFound(new { mensaje = "No encontramos ese slide." });
            await Auditar("Carrusel_Eliminar", new { id, ruta });   // los archivos de imagen se conservan (como BackTiTan)
            return Json(new { ok = true, mensaje = "Slide eliminado del carrusel." });
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> SlideDestino([FromBody] HwSlideDestinoDto dto, [FromQuery(Name = "hw")] int? hw)
        {
            if (!ModelState.IsValid) return Error();
            var (w, malWeb) = await WebPropia(hw); if (malWeb is not null) return malWeb;
            if (await DuenoSlide(w, dto.Id_Carrusel) is { } malD) return malD;   // CAMBIO 153
            if (dto.Id is int ip && await HomePorWeb.ListoAsync(_db) && await HomePorWeb.SlideDePrecioAsync(_db, ip) != dto.Id_Carrusel)
                return BadRequest(new { mensaje = "Ese precio no es de este slide." });
            var id = await _repo.GuardarSlideDestinoAsync(dto);
            await Auditar("Carrusel_Precio", dto);
            return Json(new { ok = true, id, mensaje = "Precio guardado." });
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> EliminarSlideDestino(int id, [FromQuery(Name = "hw")] int? hw)
        {
            var (w, malWeb) = await WebPropia(hw); if (malWeb is not null) return malWeb;
            if (await HomePorWeb.ListoAsync(_db))   // CAMBIO 153: el precio es de un slide de esta web
            {
                if (await HomePorWeb.SlideDePrecioAsync(_db, id) is not int sl) return NotFound(new { mensaje = "No encontramos ese precio." });
                if (await DuenoSlide(w, sl) is { } malD) return malD;
            }
            if (!await _repo.EliminarSlideDestinoAsync(id)) return NotFound(new { mensaje = "No encontramos ese precio." });
            await Auditar("Carrusel_PrecioEliminar", new { id });
            return Json(new { ok = true, mensaje = "Precio quitado del slide." });
        }

        [HttpGet]
        public async Task<IActionResult> PrecioMinimo(string origen, string destino, int campanya, string? regimen) =>
            Json(new { precio = await _repo.PrecioMinimoAsync(origen, destino, campanya, regimen) });

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> RecalcularPrecios()
        {
            var n = await _repo.RecalcularPreciosSlidesAsync();
            await Auditar("Carrusel_Recalcular", new { actualizados = n });
            return Json(new { ok = true, mensaje = n == 0 ? "No había precios que cambiar (o no hay ofertas a la venta para esos destinos)." : $"Se actualizaron {n} precio(s) del carrusel." });
        }

        // ================= AJUSTES =================
        [HttpGet]
        public async Task<IActionResult> Ajustes() => Json(new { precioBaseMinimo = await _db.PrecioBaseMinimoAsync() });

        public class AjustesDto { public decimal PrecioBaseMinimo { get; set; } }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> GuardarAjustes([FromBody] AjustesDto dto)
        {
            if (dto.PrecioBaseMinimo < 0 || dto.PrecioBaseMinimo > 100000) return BadRequest(new { mensaje = "Precio base mínimo inválido." });
            var antes = await _db.PrecioBaseMinimoAsync();
            using var cn = _db.Conexion();
            await cn.ExecuteAsync("UPDATE Eurovip.config_sistema SET valor = @v WHERE clave = 'precio_base_minimo'", new { v = dto.PrecioBaseMinimo.ToString(System.Globalization.CultureInfo.InvariantCulture) });
            await Auditar("Config_PrecioMinimo", new { antes, despues = dto.PrecioBaseMinimo });
            return Json(new { ok = true, mensaje = $"Precio base mínimo: {dto.PrecioBaseMinimo:N0}." });
        }

        // ================= helpers =================
        /// <summary>
        /// Versión del slide = hora más reciente de sus 3 imágenes. La web de fotos dice al navegador que guarde cada imagen UN AÑO;
        /// como al reemplazar se usa el mismo nombre, sin ?v= el back seguía mostrando la imagen de antes.
        /// </summary>
        /// <summary>
        /// Ficha de un slide para el visor grande: de cada imagen (web, tablet, móvil) su tamaño real en píxeles, peso, formato, cuándo se subió
        /// y cuándo se cambió por última vez, más el historial de cambios de la auditoría (quién y qué). Las imágenes se ven tal cual están guardadas.
        /// </summary>
        [HttpGet, ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public async Task<IActionResult> FichaSlide(int id)
        {
            var s = await _repo.SlideAsync(id);
            if (s is null) return NotFound(new { mensaje = "No encontramos ese slide." });
            var version = VersionSlide(s.Ruta);
            var imagenes = new List<HwImagenFicha>();
            foreach (var (disp, carpeta, url) in new[] { ("web", "Fisico", "Url"), ("tablet", "FisicoMd", "UrlMd"), ("movil", "FisicoSm", "UrlSm") })
            {
                var f = new HwImagenFicha { Dispositivo = disp };
                try
                {
                    var ruta = Path.Combine(Slider(carpeta), s.Ruta);
                    if (System.IO.File.Exists(ruta))
                    {
                        var fi = new FileInfo(ruta);
                        f.Existe = true; f.Bytes = fi.Length; f.Formato = fi.Extension.TrimStart('.').ToUpperInvariant();
                        f.Subida = fi.CreationTime; f.Modificada = fi.LastWriteTime;
                        f.Url = $"{Slider(url)}/{Uri.EscapeDataString(s.Ruta)}?v={version}";
                        using var codec = SkiaSharp.SKCodec.Create(ruta);
                        if (codec is not null) { f.Ancho = codec.Info.Width; f.Alto = codec.Info.Height; }
                    }
                }
                catch { /* carpeta sin configurar o archivo que no se puede leer: la imagen sale como «sin imagen» */ }
                imagenes.Add(f);
            }
            var historial = await _repo.HistorialSlideAsync(s.Id_Carrusel, s.Ruta);
            var creado = historial.LastOrDefault(h => h.Que == "Slide creado");
            var editado = historial.Any(h => h.Que != "Slide creado" && h.Que != "Precio de un destino guardado")
                          || imagenes.Any(i => i.Existe && i.Modificada - i.Subida > TimeSpan.FromSeconds(3));
            return Json(new
            {
                id = s.Id_Carrusel, s.Ruta, s.Activo, s.Orden, s.Orientacion, s.Url,
                subidoPor = creado?.Usuario,
                subidoEl = creado?.Fecha ?? imagenes.Where(i => i.Subida is not null).Select(i => i.Subida).Min(),
                editado,
                ultimoCambio = imagenes.Where(i => i.Modificada is not null).Select(i => i.Modificada).Max(),
                imagenes, historial
            });
        }

        private string VersionSlide(string ruta)
        {
            long max = 0;
            foreach (var k in new[] { "Fisico", "FisicoMd", "FisicoSm" })
                try { var f = Path.Combine(Slider(k), ruta); if (System.IO.File.Exists(f)) max = Math.Max(max, System.IO.File.GetLastWriteTimeUtc(f).Ticks); }
                catch { /* carpeta sin configurar: sin versión */ }
            return max.ToString("x");
        }

        /// <summary>
        /// Guarda las 3 imágenes del slide (web, tablet, móvil). Pedido de la usuaria: «en la carga de Carrusel no bajar la calidad de las
        /// imágenes». Por eso el archivo se copia TAL CUAL lo subió la persona: sin pasar por ConvertirWebpAsync (que ya no reduce ni pierde calidad, pero convierte a WebP; antes reducía a 1600 px y
        /// calidad 82 en las demás cargas), sin redimensionar y sin recomprimir. No añadir conversión aquí.
        /// </summary>
        private async Task<string?> GuardarImagenes(string ruta, IFormFile? web, IFormFile? tablet, IFormFile? movil, bool nuevo)
        {
            var lotes = new[] { (web, "Fisico", "web"), (tablet, "FisicoMd", "tablet"), (movil, "FisicoSm", "móvil") };
            foreach (var (f, _, et) in lotes)
            {
                if (f is null) continue;
                if (f.Length > MaxImagen) return $"La imagen {et} pesa más de 8 MB.";
                if (await ImagenSegura.ExtensionAsync(f) is null) return $"La imagen {et} debe ser JPG, PNG o WebP.";
            }
            foreach (var (f, clave, et) in lotes)
            {
                if (f is null) continue;
                var carpeta = Slider(clave);
                if (string.IsNullOrWhiteSpace(carpeta)) return "Falta configurar la carpeta de imágenes del carrusel (Eurovip:Slider).";
                Directory.CreateDirectory(carpeta);
                var destino = Path.Combine(carpeta, ruta);
                if (nuevo && System.IO.File.Exists(destino)) return $"Ya existe un archivo «{ruta}» en la carpeta {et}. Usa otro nombre.";
                await using var fs = new FileStream(destino, FileMode.Create);
                await f.CopyToAsync(fs);
            }
            return null;
        }

        private IActionResult Error() => BadRequest(new { mensaje = ModelState.Values.SelectMany(v => v.Errors).First().ErrorMessage });

        // ================= CAMBIO 152 · HOME PROPIA POR WEB =================
        private string Usuario => User.Identity?.Name ?? "desconocido";

        /// <summary>?hw= vacío = Home general. Con web: la base tiene que admitirlo y la web tener su Home propia.</summary>
        private async Task<(int? Web, IActionResult? Error)> WebPropia(int? hw)
        {
            if (hw is null) return (null, null);
            if (!await HomePorWeb.ListoAsync(_db)) return (null, BadRequest(new { mensaje = HomePorWeb.FaltaScript }));
            var w = (await HomePorWeb.WebsAsync(_db)).FirstOrDefault(x => x.Id_Web == hw);
            if (w is null) return (null, NotFound(new { mensaje = "No encontramos esa web." }));
            if (!w.Propia) return (null, BadRequest(new { mensaje = HomePorWeb.SinHomePropia }));
            return (hw, null);
        }

        /// <summary>CAMBIO 153: la sección / el slide tiene que ser de la Home que se está organizando (la web elegida o la general).</summary>
        private IActionResult? Dueno(int? w, (bool Existe, int? IdWeb) d, string que)
        {
            if (!d.Existe) return NotFound(new { mensaje = $"No encontramos {que}." });
            return d.IdWeb == w ? null : BadRequest(new { mensaje = w is null ? "Eso es de la Home de una web: elige esa web arriba para cambiarlo."
                : d.IdWeb is null ? "Eso es de la Home de EuroVIP (la general): elige «EuroVIP · Home general» arriba para cambiarlo." : HomePorWeb.DeOtraWeb });
        }
        private async Task<IActionResult?> DuenoSeccion(int? w, int id) =>
            await HomePorWeb.ListoAsync(_db) ? Dueno(w, await HomePorWeb.DuenoSeccionAsync(_db, id), "esa sección") : null;
        private async Task<IActionResult?> DuenoSlide(int? w, int id) =>
            await HomePorWeb.ListoAsync(_db) ? Dueno(w, await HomePorWeb.DuenoSlideAsync(_db, id), "ese slide") : null;

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> CrearHomeWeb([FromQuery(Name = "hw")] int? hw)
        {
            if (hw is not int iw) return BadRequest(new { mensaje = "Elige una web." });
            if (!await HomePorWeb.ListoAsync(_db)) return BadRequest(new { mensaje = HomePorWeb.FaltaScript });
            var w = (await HomePorWeb.WebsAsync(_db)).FirstOrDefault(x => x.Id_Web == iw);
            if (w is null) return NotFound(new { mensaje = "No encontramos esa web." });
            await HomePorWeb.CrearAsync(_db, iw, Usuario);
            await Auditar("HomeWeb_Crear", new { web = iw });
            return Json(new { ok = true, mensaje = $"Home propia de {w.Nombre} creada: tiene sus propias secciones y slides, copiados de la Home general. Lo que cambies aquí solo afecta a {w.Nombre}." });
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> QuitarHomeWeb([FromQuery(Name = "hw")] int? hw)
        {
            var (w, mal) = await WebPropia(hw); if (mal is not null) return mal;
            var (ns, nc) = await HomePorWeb.QuitarAsync(_db, w!.Value);
            await Auditar("HomeWeb_Quitar", new { web = w, seccionesPropias = ns, slidesPropios = nc });
            var extra = (ns > 0 ? $" Se borraron sus {ns} sección(es)." : "") + (nc > 0 ? $" Se borraron sus {nc} slide(s) (los archivos de imagen se conservan)." : "");
            return Json(new { ok = true, mensaje = "Esta web vuelve a usar la Home general." + extra });
        }

        private Task Auditar(string tipo, object cambios) =>
            _db.AuditarAsync(tipo, Array.Empty<int>(), cambios, User.Identity?.Name ?? "desconocido",
                HttpContext.Connection.RemoteIpAddress?.ToString(), Request.Headers.UserAgent.ToString());
    }
}
