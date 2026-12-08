using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;

namespace EuroVip.Controllers
{
    /// <summary>
    /// Llave de seguridad (antiforgery) nueva para una pantalla que lleva rato abierta: la usa EV.api cuando un envío
    /// vuelve con «llaveVencida» (ver Helpers/AntiforgeryJsonFilter) y repite el envío solo, sin perder lo escrito.
    /// </summary>
    public class SeguridadController : Controller
    {
        private readonly IAntiforgery _antiforgery;
        public SeguridadController(IAntiforgery antiforgery) => _antiforgery = antiforgery;

        [HttpGet]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public IActionResult Llave() => Json(new { token = _antiforgery.GetAndStoreTokens(HttpContext).RequestToken });
    }
}
