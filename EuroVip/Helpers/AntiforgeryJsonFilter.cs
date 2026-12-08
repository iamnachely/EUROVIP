using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Core.Infrastructure;

namespace EuroVip.Helpers
{
    /// <summary>
    /// 08/12/2026 — «no me está permitiendo subir salidas de un circuito … Esa solicitud no se entendió (código 6FFF30A2)».
    /// Cuando la llave de seguridad del formulario (antiforgery) de una pantalla abierta deja de valer (la página llevaba
    /// mucho rato abierta, se volvió a iniciar sesión en otra pestaña o se publicó una versión nueva), ASP.NET responde un 400
    /// vacío y la pantalla mostraba el aviso genérico aunque los datos estuvieran bien.
    /// Ahora se responde JSON con <c>llaveVencida = true</c>: EV.api pide una llave nueva a /Seguridad/Llave y repite el
    /// envío UNA vez, sin que la usuaria pierda lo escrito. Si aun así falla, el mensaje dice qué hacer.
    /// </summary>
    public sealed class AntiforgeryJsonFilter : IAlwaysRunResultFilter
    {
        private readonly ILogger<AntiforgeryJsonFilter> _log;
        public AntiforgeryJsonFilter(ILogger<AntiforgeryJsonFilter> log) => _log = log;

        public void OnResultExecuting(ResultExecutingContext ctx)
        {
            if (ctx.Result is not IAntiforgeryValidationFailedResult) return;
            _log.LogWarning("Llave de seguridad vencida en {Ruta} (usuario {Usuario}): se pide renovarla", ctx.HttpContext.Request.Path, ctx.HttpContext.User.Identity?.Name ?? "anónimo");
            ctx.Result = new JsonResult(new
            {
                ok = false,
                llaveVencida = true,
                mensaje = "La página llevaba mucho tiempo abierta y su llave de seguridad venció. Vuelve a pulsar el botón: " +
                          "lo que escribiste sigue aquí. Si se repite, recarga la página (F5)."
            }) { StatusCode = StatusCodes.Status400BadRequest };
        }

        public void OnResultExecuted(ResultExecutedContext ctx) { }
    }
}
