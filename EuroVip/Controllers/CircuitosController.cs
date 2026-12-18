using EuroVip.Helpers;
using EuroVip.Models;
using EuroVip.Repositories;
using EuroVip.Services;
using Microsoft.AspNetCore.Mvc;
using System.Data.SqlClient;

namespace EuroVip.Controllers
{
    /// <summary>
    /// Catálogo de circuitos (equivale a /Circuito/Index de BackTiTan con todos sus formularios:
    /// crear, destinos, hoteles por categoría, itinerario día a día, categorías, salidas cargadas y eliminar).
    /// También expone las búsquedas que usan las pantallas de carga.
    /// </summary>
    public class CircuitosController : Controller
    {
        private readonly ICircuitoRepository _repo;
        private readonly IImagenesLocales _img;
        private readonly ILogger<CircuitosController> _logger;

        private readonly IMultimedia _mm;

        public CircuitosController(ICircuitoRepository repo, IImagenesLocales img, ILogger<CircuitosController> logger, IMultimedia mm)
        {
            _mm = mm;
            _repo = repo;
            _img = img;
            _logger = logger;
        }

        public IActionResult Index() => View();

        // ------------------------------------------------------------ catálogo

        [HttpGet] public async Task<IActionResult> Listar(string? q, string? pais, bool catalogo = false) =>   // CAMBIO 150: un usuario limitado solo ve los circuitos con salidas de sus webs
            Json(await _repo.ListarAsync(q, pais, await HttpContext.SqlSoloMiasAsync("SRV", "s.id_servicio"), soloConSalidas: !catalogo));   // catalogo = selector de las cargas: todos los circuitos (contando solo sus salidas)

        /// <summary>CAMBIO 150: un usuario limitado solo toca las salidas de sus webs.</summary>
        private async Task<IActionResult?> Ajena(int id) => await HttpContext.NoEsSuyaAsync("SRV", new[] { id }) is string m ? NotFound(new { mensaje = m }) : null;

        [HttpGet]
        public async Task<IActionResult> Obtener(string codigo)
        {
            var c = await _repo.ObtenerAsync(codigo, await HttpContext.SqlSoloMiasAsync("SRV", "s.id_servicio"));   // CAMBIO 150: solo sus salidas
            return c is null ? NotFound(new { mensaje = "No encontramos ese circuito." }) : Json(c);
        }

        [HttpGet]
        public async Task<IActionResult> Disponible(string? codigo, string? nombre, string? excepto)
        {
            var codigoOcupado = !string.IsNullOrWhiteSpace(codigo) && await _repo.CodigoExisteAsync(codigo, excepto);
            var nombreOcupado = !string.IsNullOrWhiteSpace(nombre) && await _repo.NombreExisteAsync(nombre, excepto);
            return Json(new { codigoOcupado, nombreOcupado });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Guardar([FromBody] CircuitoGuardarDto dto)
        {
            if (!ModelState.IsValid) return Errores();

            var errores = new List<string>();
            var excepto = string.IsNullOrWhiteSpace(dto.CodigoOriginal) ? null : dto.CodigoOriginal.Trim();
            if (await _repo.CodigoExisteAsync(dto.Codigo, excepto)) errores.Add($"Ya existe un circuito con el código \"{dto.Codigo}\".");
            // FASE 38: un código nuevo o cambiado sigue la regla del código interno (letras y números, único en todo el sistema).
            // Los códigos de antes (muchos con espacios) se pueden dejar como están.
            else using (var cn0 = _repo.Conexion())
                if (await CodigoInterno.ErrorAsync(cn0, dto.Codigo, "CIRCUITO_CAT", null, excepto) is string malCod) errores.Add(malCod);
            if (await _repo.NombreExisteAsync(dto.Nombre, excepto)) errores.Add($"Ya existe un circuito llamado \"{dto.Nombre}\".");
            if (dto.Destinos.Count == 0) errores.Add("Agrega al menos un destino.");
            // Cada destino tiene que existir en Herramientas › Destinos y ser del país indicado (nada de "-pego", "65401"…).
            using (var cn = _repo.Conexion())
                foreach (var d in dto.Destinos)
                    if (await ReglasDatos.ErrorDestinoAsync(cn, d.Id_Destino, d.Id_Pais) is string e) errores.Add(e);
            if (errores.Count > 0) return BadRequest(new { mensaje = errores[0], lista = errores });

            try
            {
                await _repo.GuardarAsync(dto);
                // Solo si pulsaron «Quitar portada» se quita de Eurovip.multimedia. Un campo vacío NO borra la foto (se perdían portadas
                // subidas desde la Home o desde «Fotos»): se vuelve a copiar la portada real en circuito.caratula.
                if (dto.QuitarPortada) await _mm.QuitarUsoAsync("CIRCUITO", dto.Nombre.Trim(), "PORTADA");
                else await _mm.ResincronizarAsync("CIRCUITO", dto.Nombre.Trim());
                await PorDefectoAsync("CIRCUITO", dto.Nombre.Trim(), dto.Destinos.FirstOrDefault()?.Id_Destino, !dto.QuitarPortada && !string.IsNullOrWhiteSpace(dto.Caratula));
                // Punto 2: los días del itinerario sin foto llevan la portada del circuito
                using (var cnd = _repo.Conexion())
                    await Dapper.SqlMapper.ExecuteAsync(cnd, @"UPDATE ci SET caratula = c.caratula FROM Eurovip.circuito_itinerario ci
                        JOIN Eurovip.circuito c ON c.nombre_circuito = ci.nombre_circuito
                        WHERE ci.nombre_circuito = @n AND ISNULL(ci.caratula, '') = '' AND ISNULL(c.caratula, '') <> ''", new { n = dto.Nombre.Trim() });
                await Auditar(excepto is null ? "Circuito_Crear" : "Circuito_Editar", dto);
                return Json(new { ok = true, codigo = dto.Codigo.Trim(), mensaje = excepto is null ? $"Circuito \"{dto.Nombre}\" creado." : "Cambios guardados." });
            }
            catch (SqlException ex) when (ex.Number == 547)
            {
                _logger.LogWarning(ex, "FK al guardar circuito {Codigo}", dto.Codigo);
                return BadRequest(new { mensaje = "Algún destino, hotel o proveedor no existe en los catálogos. Revisa los datos." });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error guardando circuito {Codigo}", dto.Codigo);
                return StatusCode(500, new { mensaje = "No se pudo guardar el circuito. " + ex.Message });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Eliminar(string codigo)
        {
            if (!(await HttpContext.PermisoWebsAsync()).Todas)   // CAMBIO 150: borrar el circuito borra las salidas de todas las webs
                return BadRequest(new { mensaje = "Borrar el circuito borra también las salidas de otras webs: pídeselo a un administrador. Puedes borrar tus salidas una a una." });
            var c = await _repo.ObtenerAsync(codigo);
            if (c is null) return NotFound(new { mensaje = "No encontramos ese circuito." });
            await _repo.EliminarAsync(codigo);
            await HttpContext.BorrarDestinosAsync("SRV", c.Salidas.Select(s => s.Id_Servicio));   // CAMBIO 149: las webs de sus salidas
            var fotos = await _mm.EliminarProductoAsync("CIRCUITO", c.Nombre);   // portada, intermedia y galería (Eurovip.multimedia)
            await Auditar("Circuito_Eliminar", new { c.Codigo, c.Nombre, Salidas = c.Salidas.Count, fotos });
            return Json(new { ok = true, mensaje = $"\"{c.Nombre}\" se eliminó" + (c.Salidas.Count > 0 ? $" junto con {c.Salidas.Count} salidas." : ".") });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EstadoSalida(int id, bool activo)
        {
            if (await Ajena(id) is { } ajena) return ajena;   // CAMBIO 150
            var n = await _repo.CambiarEstadoSalidaAsync(id, activo);
            if (n == 0) return NotFound(new { mensaje = "No encontramos esa salida." });
            await Auditar("Circuito_SalidaEstado", new { id, activo }, id);
            return Json(new { ok = true, mensaje = activo ? "Salida activada." : "Salida desactivada." });
        }

        // ---- Punto 7: editar una salida (precio, fechas, campaña, moneda, proveedor, categoría, origen) ----
        [HttpGet]
        public async Task<IActionResult> Salida(int id) => await Ajena(id) ?? (await _repo.SalidaAsync(id) is { } s ? Json(s) : NotFound(new { mensaje = "No encontramos esa salida." }));   // CAMBIO 150

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditarSalida([FromBody] CircuitoSalidaEditar dto)
        {
            if (await Ajena(dto.Id_Servicio) is { } ajena) return ajena;   // CAMBIO 150
            if (!ModelState.IsValid) return Errores();
            using (var cnMin = _repo.Conexion())   // CAMBIO 139: precio mínimo de la vista Circuitos
                if (await PreciosMinimos.ObtenerAsync(cnMin, PreciosMinimos.Circuitos) is decimal min && PreciosMinimos.Bajo(min, dto.PrecioTotal))
                    return BadRequest(PreciosMinimos.Rechazo(PreciosMinimos.Circuitos, min, new[] { ((string?)$"Salida #{dto.Id_Servicio}", dto.PrecioTotal) }, nameof(dto.PrecioTotal)));
            var antes = await _repo.SalidaAsync(dto.Id_Servicio);
            var error = await _repo.EditarSalidaAsync(dto);
            if (error is not null) return BadRequest(new { mensaje = error });
            await Auditar("Circuito_SalidaEditar", new { antes, despues = dto }, dto.Id_Servicio);
            return Json(new { ok = true, mensaje = $"Salida #{dto.Id_Servicio} actualizada." });
        }

        // ---- Punto 6: información para el cliente de una carga (incluye, no incluye, condiciones, documentación…) ----
        [HttpGet]
        public async Task<IActionResult> Textos(string codigo) => string.IsNullOrWhiteSpace(codigo)
            ? BadRequest(new { mensaje = "Falta el código de la carga." }) : Json(await _repo.TextosAsync(codigo.Trim()));

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> GuardarTextos([FromBody] CargaTextosCircuito dto)
        {
            if (!ModelState.IsValid) return Errores();
            var antes = await _repo.TextosAsync(dto.Codigo.Trim());
            await _repo.GuardarTextosAsync(dto);
            await Auditar("Circuito_TextosEditar", new { antes, despues = dto }, 0);
            return Json(new { ok = true, mensaje = "Información de la carga guardada (vale para todas sus salidas)." });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EliminarSalida(int id)
        {
            if (await Ajena(id) is { } ajena) return ajena;   // CAMBIO 150
            await _repo.EliminarSalidaAsync(id);
            await HttpContext.BorrarDestinosAsync("SRV", new[] { id });   // CAMBIO 149
            await Auditar("Circuito_SalidaEliminar", new { id }, id);
            return Json(new { ok = true, mensaje = $"Salida #{id} eliminada." });
        }

        // ------------------------------------------------------------ categorías

        [HttpGet] public async Task<IActionResult> Categorias() => Json(await _repo.CategoriasAsync());

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> GuardarCategoria([FromBody] CategoriaDto dto)
        {
            if (!ModelState.IsValid) return Errores();
            var error = await _repo.GuardarCategoriaAsync(dto);
            if (error is not null) return BadRequest(new { mensaje = error });
            await Auditar("Categoria_Guardar", dto);
            return Json(new { ok = true, mensaje = "Categoría guardada." });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EliminarCategoria(string categoria)
        {
            var error = await _repo.EliminarCategoriaAsync(categoria);
            if (error is not null) return BadRequest(new { mensaje = error });
            await Auditar("Categoria_Eliminar", new { categoria });
            return Json(new { ok = true, mensaje = $"Categoría \"{categoria}\" eliminada." });
        }

        // ------------------------------------------------------------ búsquedas (también para las cargas)

        [HttpGet] public async Task<IActionResult> Proveedores(string? tipo, string? q) => Json(await _repo.ProveedoresAsync(tipo, q));
        [HttpGet] public async Task<IActionResult> Paises() => Json(await _repo.PaisesAsync());
        [HttpGet] public async Task<IActionResult> Destinos(string? q, string? pais) => Json(await _repo.DestinosAsync(q, pais));
        [HttpGet] public async Task<IActionResult> Hoteles(string? q, string? destino, string? pais) => Json(await _repo.HotelesAsync(q, destino, pais));
        [HttpGet] public async Task<IActionResult> Aeropuertos(string? q, string? pais) => Json(await _repo.AeropuertosAsync(q, pais));
        [HttpGet] public async Task<IActionResult> Campanyas() => Json(await _repo.CampanyasAsync());
        [HttpGet] public async Task<IActionResult> Tasas() => Json(await _repo.TasasAsync());
        [HttpGet] public async Task<IActionResult> Regimenes() => Json(await _repo.RegimenesAsync());
        [HttpGet] public async Task<IActionResult> Monedas() => Json(await _repo.MonedasAsync());
        /// <summary>CAMBIO 139: el mínimo de la vista (OFERTAS, PAQUETES, CIRCUITOS…); 0 = sin mínimo. Antes: el mismo 300 para todo.</summary>
        [HttpGet]
        public async Task<IActionResult> PrecioMinimo(string? modulo)
        {
            using var cn = _repo.Conexion();
            return Json(await PreciosMinimos.ObtenerAsync(cn, PreciosMinimos.Normalizar(modulo) ?? PreciosMinimos.Circuitos) ?? 0m);
        }

        private IActionResult Errores()
        {
            var lista = ModelState.Where(x => x.Value?.Errors.Count > 0)
                                  .SelectMany(x => x.Value!.Errors.Select(e => e.ErrorMessage))
                                  .Where(m => !string.IsNullOrWhiteSpace(m)).Distinct().ToList();
            return BadRequest(new { mensaje = lista.FirstOrDefault() ?? "Revisa los datos.", lista });
        }

        // ------------------------------------------------------------ imágenes (carpetas del proyecto, como BackTiTan)
        // Portada:  Eurovip.multimedia (CIRCUITO, PORTADA) → multimedia/circuitos/{slug}/{GUID}.webp; circuito.caratula = su URL.
        //           La intermedia y la galería se cargan con el componente de fotos (/Multimedia).
        // Día:      {base de fotos}/circuitos/itinerario/{circuito}/{circuito}-dia-{n}.webp → circuito_itinerario.caratula = su URL (no va en multimedia)
        // La ruta se guarda en el circuito al pulsar "Guardar circuito".

        [HttpPost, ValidateAntiForgeryToken, RequestSizeLimit(12_000_000)]
        public async Task<IActionResult> SubirPortada([FromForm] string nombre, IFormFile? archivo)
        {
            var baseNombre = _img.NombreCircuito(nombre ?? "");
            if (baseNombre == "") return BadRequest(new { mensaje = "Primero escribe el nombre del circuito: la imagen se guarda con ese nombre." });
            var mal = await ValidarImagen(archivo);
            if (mal is not null) return BadRequest(new { mensaje = mal });
            try
            {
                await using var st = archivo!.OpenReadStream();
                var img = await _mm.SubirAsync("CIRCUITO", nombre!.Trim(), "PORTADA", st, archivo.FileName);
                await Auditar("Circuito_ImagenPortada", new { nombre, img.Ruta, img.Tamano_Bytes });
                return Json(new { ok = true, caratula = img.Url, url = img.Url, imagen = img, mensaje = "Portada cargada." });
            }
            catch (InvalidOperationException ex) { return BadRequest(new { mensaje = ex.Message }); }
        }

        [HttpPost, ValidateAntiForgeryToken, RequestSizeLimit(12_000_000)]
        public async Task<IActionResult> SubirImagenDia([FromForm] string nombre, [FromForm] int dia, IFormFile? archivo)
        {
            var baseNombre = _img.NombreCircuito(nombre ?? "");
            if (baseNombre == "") return BadRequest(new { mensaje = "Primero escribe el nombre del circuito: la imagen se guarda con ese nombre." });
            if (dia is < 1 or > 99) return BadRequest(new { mensaje = "Día inválido." });
            var mal = await ValidarImagen(archivo);
            if (mal is not null) return BadRequest(new { mensaje = mal });
            try
            {
                // No va en Eurovip.multimedia (sigue en circuito_itinerario.caratula), pero el archivo va en la base de fotos:
                // {Multimedia:CarpetaFisica}/circuitos/itinerario/{slug}/{GUID}.webp; caratula = su URL completa.
                await using var st = archivo!.OpenReadStream();
                var url = await _mm.GuardarItinerarioAsync(nombre!.Trim(), dia, st);
                await Auditar("Circuito_ImagenDia", new { nombre, dia, url });
                return Json(new { ok = true, caratula = url, url, mensaje = $"Imagen del día {dia} cargada. Se guarda al pulsar Guardar." });
            }
            catch (InvalidOperationException ex) { return BadRequest(new { mensaje = ex.Message }); }
        }

        // Fotos de los días desde fuera del editor (botón Fotos de la lista, Home de la web): se guardan AL MOMENTO.
        [HttpGet]
        public async Task<IActionResult> Dias(string nombre) =>
            Json((await _mm.DiasCircuitoAsync(nombre ?? "")).Select(d => new { dia = d.Dia, titulo = d.Titulo, caratula = d.Caratula }));

        [HttpPost, ValidateAntiForgeryToken, RequestSizeLimit(12_000_000)]
        public async Task<IActionResult> FotoDia([FromForm] string nombre, [FromForm] short dia, IFormFile? archivo)
        {
            var mal = await ValidarImagen(archivo);
            if (mal is not null) return BadRequest(new { mensaje = mal });
            try
            {
                await using var st = archivo!.OpenReadStream();
                var url = await _mm.FotoDiaAsync(nombre ?? "", dia, st);
                await Auditar("Circuito_FotoDia", new { nombre, dia, url });
                return Json(new { ok = true, url, mensaje = $"Foto del día {dia} guardada." });
            }
            catch (InvalidOperationException ex) { return BadRequest(new { mensaje = ex.Message }); }
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> QuitarFotoDia(string nombre, short dia)
        {
            try
            {
                await _mm.FotoDiaAsync(nombre ?? "", dia, null);
                await Auditar("Circuito_FotoDiaQuitar", new { nombre, dia });
                return Json(new { ok = true, mensaje = $"Foto del día {dia} quitada." });
            }
            catch (InvalidOperationException ex) { return BadRequest(new { mensaje = ex.Message }); }
        }

        private static async Task<string?> ValidarImagen(IFormFile? archivo)
        {
            if (archivo is null || archivo.Length == 0) return "Elige una imagen.";
            if (archivo.Length > 10_000_000) return "La imagen pesa más de 10 MB.";
            return await ImagenSegura.ExtensionAsync(archivo) is null ? "El archivo no es una imagen JPG, PNG o WebP." : null;
        }

        // ================= CIRCUITOS POR EL MUNDO (Yourttoo → Home, CAMBIO 133) =================
        // Pedido de la usuaria: «una sección nueva con los circuitos de la integración, agrupados por destino; el usuario elige
        // visualmente (sin formularios) cuáles van a la Home; se guardan en la tabla inicio como circuito, por destino».
        public sealed record MundoAgregarDto(string Codigo, string Pais);
        public sealed record MundoOrdenDto(string Pais, List<int> Ids);

        [HttpGet]
        public async Task<IActionResult> MundoDestinos([FromServices] ICircuitosMundo m, CancellationToken ct) => Json(await m.DestinosAsync(ct));

        [HttpGet]
        public async Task<IActionResult> MundoProgramas([FromServices] ICircuitosMundo m, string pais, int pagina = 0, CancellationToken ct = default) =>
            Json(await m.ProgramasAsync(pais, pagina, ct));

        [HttpGet]
        public async Task<IActionResult> MundoElegidos([FromServices] ICircuitosMundo m) => Json(await m.ElegidosAsync());

        /// <summary>CAMBIO 135: tarjetas de destino («Circuitos en Japón») de la sección CIRCUITOS, ya al día, con sus manuales.</summary>
        [HttpGet]
        public async Task<IActionResult> MundoTarjetas([FromServices] ICircuitosMundo m) => Json(await m.TarjetasAsync());

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> MundoAgregar([FromServices] ICircuitosMundo m, [FromBody] MundoAgregarDto dto, CancellationToken ct)
        {
            var (id, error) = await m.AgregarAsync(dto.Codigo, dto.Pais, User.Identity?.Name ?? "desconocido", ct);
            if (error is not null) return BadRequest(new { mensaje = error });
            await Auditar("CircuitoMundo_Agregar", dto, id);
            return Json(new { ok = true, id, mensaje = "Circuito agregado a la Home." });
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> MundoQuitar([FromServices] ICircuitosMundo m, int id)
        {
            if (!await m.QuitarAsync(id)) return NotFound(new { mensaje = "Ese circuito ya no estaba en la Home." });
            await Auditar("CircuitoMundo_Quitar", new { id }, id);
            return Json(new { ok = true, mensaje = "Circuito quitado de la Home." });
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> MundoOrdenar([FromServices] ICircuitosMundo m, [FromBody] MundoOrdenDto dto)
        {
            await m.OrdenarAsync(dto.Pais, dto.Ids ?? new());
            await Auditar("CircuitoMundo_Ordenar", dto);
            return Json(new { ok = true, mensaje = "Orden guardado." });
        }

        // CAMBIO 136: pedido de la usuaria «activar o desactivar desde esta vista y poner prioridad de peso a los circuitos,
        // tanto a los de carga manual como a los de circuitos por el mundo».
        public sealed record MundoVisibleDto(int Id, bool Visible);
        public sealed record MundoPrioridadDto(string Pais, List<CircuitosMundo.Puesto> Orden);

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> MundoVisible([FromServices] ICircuitosMundo m, [FromBody] MundoVisibleDto dto)
        {
            if (!await m.VisibleAsync(dto.Id, dto.Visible, User.Identity?.Name ?? "desconocido"))
                return NotFound(new { mensaje = "No encontré la tarjeta de ese destino. Recarga la página." });
            await Auditar("CircuitoMundo_Visible", dto, dto.Id);
            return Json(new { ok = true, mensaje = dto.Visible ? "El destino ya se ve en la web." : "Destino oculto en la web." });
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> MundoPrioridad([FromServices] ICircuitosMundo m, [FromBody] MundoPrioridadDto dto)
        {
            var error = await m.PrioridadAsync(dto.Pais, dto.Orden ?? new(), User.Identity?.Name ?? "desconocido");
            if (error is not null) return BadRequest(new { mensaje = error });
            await Auditar("CircuitoMundo_Prioridad", dto);
            return Json(new { ok = true, mensaje = "Prioridad guardada." });
        }

        private Task Auditar(string tipo, object cambios, int? id = null) =>
            _repo.AuditarAsync(tipo, id is null ? Array.Empty<int>() : new[] { id.Value }, cambios,
                User.Identity?.Name ?? "desconocido", HttpContext.Connection.RemoteIpAddress?.ToString(), Request.Headers.UserAgent.ToString());

        /// <summary>Punto 2: si no tiene foto (ni nueva ni la de antes), se le pone la imagen por defecto (la de su destino o la general).</summary>
        private Task PorDefectoAsync(string tipo, object clave, string? destino, bool yaTieneFoto) =>
            HttpContext.RequestServices.GetRequiredService<IImagenesPorDefecto>().AsegurarAsync(tipo, clave.ToString()!, destino, yaTieneFoto);
    }
}
