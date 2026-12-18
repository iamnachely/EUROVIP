using Common;
using Common.Data.Entities;
using EuroVip.Helpers;
using EuroVip.Repositories.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Authorization;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

// Secretos locales (cadena de conexión con password) — archivo ignorado por git.
builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: true);

builder.Host.UseSerilog((ctx, cfg) => cfg
    .ReadFrom.Configuration(ctx.Configuration)
    .WriteTo.Console()
    .WriteTo.File("Logs/eurovip-.log", rollingInterval: RollingInterval.Day));

Dapper.DefaultTypeMap.MatchNamesWithUnderscores = true;

// ----- Identity sobre Dapper (patrón BackTiTan), tablas en esquema Eurovip -----
builder.Services.AddTransient<IUserStore<Usuario>, UsuarioStore>();
builder.Services.AddIdentityCore<Usuario>(opt =>
    {
        opt.Password.RequireDigit = true;
        opt.Password.RequireLowercase = true;
        opt.Password.RequireUppercase = true;
        opt.Password.RequireNonAlphanumeric = true;
        opt.Password.RequiredLength = 8;
    })
    .AddErrorDescriber<MensajesError>()
    .AddSignInManager()
    .AddDefaultTokenProviders();

builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme)
    .AddCookie(IdentityConstants.ApplicationScheme, opt =>
    {
        opt.Cookie.Name = "EuroVip.Identity";
        opt.Cookie.HttpOnly = true;
        opt.ExpireTimeSpan = TimeSpan.FromDays(1);
        opt.SlidingExpiration = true;
        opt.LoginPath = "/Auth/Login";
        opt.AccessDeniedPath = "/Auth/Denied";
    });

builder.Services.AddScoped(typeof(IRepository<>), typeof(Repository<>));
builder.Services.AddScoped<EuroVip.Repositories.IHotelRepository, EuroVip.Repositories.HotelRepository>();
builder.Services.AddScoped<EuroVip.Repositories.IExcursionRepository, EuroVip.Repositories.ExcursionRepository>();
builder.Services.AddScoped<EuroVip.Repositories.ITrasladoRepository, EuroVip.Repositories.TrasladoRepository>();
builder.Services.AddScoped<EuroVip.Repositories.ICruceroRepository, EuroVip.Repositories.CruceroRepository>();
builder.Services.AddScoped<EuroVip.Repositories.ICircuitoRepository, EuroVip.Repositories.CircuitoRepository>();
builder.Services.AddScoped<EuroVip.Repositories.ICargaCircuitoService, EuroVip.Repositories.CargaCircuitoService>();
builder.Services.AddScoped<EuroVip.Repositories.IExcelCircuitoParser, EuroVip.Repositories.ExcelCircuitoParser>();
builder.Services.AddScoped<EuroVip.Repositories.IReporteRepository, EuroVip.Repositories.ReporteRepository>();
builder.Services.AddScoped<EuroVip.Repositories.IOfertaRepository, EuroVip.Repositories.OfertaRepository>();
builder.Services.AddScoped<EuroVip.Repositories.ICargaOfertaService, EuroVip.Repositories.CargaOfertaService>();
builder.Services.AddScoped<EuroVip.Repositories.IExcelOfertaParser, EuroVip.Repositories.ExcelOfertaParser>();
builder.Services.AddScoped<EuroVip.Repositories.IHerramientasRepository, EuroVip.Repositories.HerramientasRepository>();
builder.Services.AddScoped<EuroVip.Repositories.IHomeWebRepository, EuroVip.Repositories.HomeWebRepository>();
builder.Services.AddScoped<EuroVip.Repositories.IPerfilRepository, EuroVip.Repositories.PerfilRepository>();
builder.Services.AddScoped<EuroVip.Repositories.IConsultaRepository, EuroVip.Repositories.ConsultaRepository>();
builder.Services.AddScoped<EuroVip.Repositories.IFlyerRepository, EuroVip.Repositories.FlyerRepository>();
builder.Services.AddScoped<EuroVip.Services.IFlyerImagenService, EuroVip.Services.FlyerImagenService>();
builder.Services.AddSingleton<EuroVip.Services.IImagenesLocales, EuroVip.Services.ImagenesLocales>();
// Fotos de productos en Eurovip.imagen / Eurovip.multimedia (documento esquema-multimedia.md)
builder.Services.AddScoped<EuroVip.Services.IMultimedia, EuroVip.Services.Multimedia>();
builder.Services.AddScoped<EuroVip.Services.IImagenesPorDefecto, EuroVip.Services.ImagenesPorDefecto>();   // punto 2: imagen por defecto
builder.Services.AddScoped<EuroVip.Services.WhatsAppService>();
builder.Services.AddSingleton<EuroVip.Services.FlyerEnvioJob>();
// Flyer Agencia (/Agencia y el editor público /agencia/editor/{token})
builder.Services.AddScoped<EuroVip.Repositories.IAgenciaRepository, EuroVip.Repositories.AgenciaRepository>();
builder.Services.AddSingleton<EuroVip.Services.AgenciaImagenes>();
builder.Services.AddSingleton<EuroVip.Services.AgenciaEnvioJob>();
builder.Services.AddScoped<EuroVip.Services.AgenciaProgramador>();             // CAMBIO 138: envíos programados de Agencia
builder.Services.AddHostedService<EuroVip.Services.AgenciaProgramadorWorker>();
builder.Services.AddHostedService<EuroVip.Services.SliderProgramadoWorker>();   // 01/12/2026: activa/desactiva solo los slides con inicio y/o fin
// CAMBIO 140: cargas de proveedores (revisión, publicación con el mismo guardado de cada pantalla y alta programada)
builder.Services.AddScoped<EuroVip.Services.GuardadoProductos>();
builder.Services.AddScoped<EuroVip.Services.CargaDestinos>();   // CAMBIO 149: Multiweb, «¿Para qué web es?» de cada carga y webs por usuario
builder.Services.AddScoped<EuroVip.Services.ProveedoresCarga>();
builder.Services.AddScoped<EuroVip.Services.ProveedoresSeguimiento>();   // tablero, seguimiento del día, chats, notas internas y responsable de las cargas
builder.Services.AddScoped<EuroVip.Services.ProveedoresSolicitudes>();
builder.Services.AddScoped<EuroVip.Services.ProveedoresTickets>();   // tickets de los proveedores (errores y fallos con documentos)   // pedir que creen un hotel, destino, aeropuerto o habitación que falta
builder.Services.AddScoped<EuroVip.Services.ProveedoresExcel>();   // fase 2: plantillas y lectura de Excel del proveedor (sin guardar)
builder.Services.AddHostedService<EuroVip.Services.ProveedoresCargaWorker>();
builder.Services.AddSingleton<EuroVip.Services.IProgresoCargas, EuroVip.Services.ProgresoCargas>();   // barra de progreso de las cargas
builder.Services.AddHttpClient("whatsapp");
builder.Services.AddHttpClient("fotos", c => c.Timeout = TimeSpan.FromSeconds(10));   // imagen por defecto: comprobar fotos de antes en el servidor
builder.Services.AddHttpClient<EuroVip.Services.ICircuitosMundo, EuroVip.Services.CircuitosMundo>(c => c.Timeout = TimeSpan.FromSeconds(90));   // CAMBIO 133: Circuitos por el mundo (Yourttoo)
builder.Services.AddMemoryCache();
builder.Services.AddHttpClient<EuroVip.Services.IBookingMotor, EuroVip.Services.BookingMotor>(c => c.Timeout = TimeSpan.FromSeconds(30));   // Hoteles: elegir país/destino/hotel desde Booking Motor
// /health para el despliegue (Deploy.ps1): la app arrancó y llega a la base
builder.Services.AddHealthChecks().AddCheck<EuroVip.Services.BaseDatosHealthCheck>("base_de_datos");
builder.Services.AddSingleton<EuroVip.Repositories.IAccesoService, EuroVip.Repositories.AccesoService>();
builder.Services.AddScoped<EuroVip.Repositories.IUsuariosRepository, EuroVip.Repositories.UsuariosRepository>();

builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(o =>
{
    o.IdleTimeout = TimeSpan.FromHours(8);
    o.Cookie.HttpOnly = true;
    o.Cookie.IsEssential = true;
});

// Todo requiere login salvo lo marcado con [AllowAnonymous]; luego cada pantalla pide su módulo (Usuarios y accesos).
var mvc = builder.Services.AddControllersWithViews(o =>
{
    o.Filters.Add(new AuthorizeFilter(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build()));
    o.Filters.Add<EuroVip.Helpers.AccesoModuloFilter>();
    o.Filters.Add<EuroVip.Helpers.SinErrorFilter>();   // nunca la página de error al guardar/cargar: mensaje claro para corregir
    o.Filters.Add<EuroVip.Helpers.AntiforgeryJsonFilter>();   // 08/12/2026: llave de seguridad vencida → JSON claro y EV.api la renueva y repite
});
if (builder.Environment.IsDevelopment())
    mvc.AddRazorRuntimeCompilation();

builder.Services.AddHttpContextAccessor();
var app = builder.Build();
// FASE 33: el usuario de la sesión llega a SQL Server (SESSION_CONTEXT) para anotar quién crea, cambia o elimina
EuroVip.Services.UsuarioSql.Accesor = app.Services.GetRequiredService<IHttpContextAccessor>();

// Página de error de Eurovip para cualquier fallo (ErrorController). En desarrollo también, con el detalle técnico desplegable.
app.UseExceptionHandler("/Error/500");
app.UseStatusCodePagesWithReExecute("/Error/{0}");
if (!app.Environment.IsDevelopment())
    app.UseHsts();

app.UseSerilogRequestLogging();
// /health sin redirección a https: el despliegue lo consulta por http en el propio servidor
app.UseWhen(ctx => !ctx.Request.Path.StartsWithSegments("/health"), b => b.UseHttpsRedirection());
app.UseStaticFiles();
// Base de las fotos de productos (Multimedia:CarpetaFisica; si falta, C:\inetpub\wwwroot\photosVacacionalparce\eurovip).
{
    var carpetaMultimedia = EuroVip.Services.Multimedia.CarpetaDe(app.Configuration);
    var urlMultimedia = EuroVip.Services.Multimedia.UrlDe(app.Configuration);
    {
        // Con URL web (https://fotos.eurovip.com.do/…) la carpeta se publica TAMBIÉN en /fotos-locales: si el sitio de fotos
        // aún no tiene el archivo (p. ej. al trabajar en local), la pantalla lo pide aquí (eurovip.js, meta "ev-fotos").
        Directory.CreateDirectory(carpetaMultimedia);
        app.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(carpetaMultimedia),
            RequestPath = urlMultimedia.StartsWith('/') ? urlMultimedia : "/fotos-locales"
        });
    }
    // PDF de los productos (FASE 30): carpeta «PDF» al lado de las imágenes; aquí también en /pdf-locales para verlos en local.
    var carpetaPdf = EuroVip.Services.ArchivosPdf.CarpetaDe(app.Configuration);
    Directory.CreateDirectory(carpetaPdf);
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(carpetaPdf),
        RequestPath = EuroVip.Services.ArchivosPdf.RutaLocal
    });
}
app.UseRouting();
app.UseSession();
app.UseAuthentication();
app.UseAuthorization();

// La sesión vive en memoria: si el servidor se reinicia, la cookie de login sigue válida pero se pierden
// nombre, rol y foto. Se recargan desde Eurovip.usuario la primera vez que hacen falta.
app.Use(async (ctx, next) =>
{
    if (ctx.User.Identity?.IsAuthenticated == true && ctx.Session.GetString("NombreUsuario") is null
        && !ctx.Request.Path.StartsWithSegments("/Error"))   // la página de error no debe depender de la base
    {
        var p = await ctx.RequestServices.GetRequiredService<EuroVip.Repositories.IPerfilRepository>().PerfilAsync(ctx.User.Identity.Name ?? "");
        if (p is not null)
        {
            ctx.Session.SetString("UserName", p.UserName);
            ctx.Session.SetString("NombreUsuario", $"{p.Nombre} {p.Apellido}".Trim());
            ctx.Session.SetString("Rol", p.Rol ?? "");
            if (p.Foto is not null) ctx.Session.SetString("Imagen", p.Foto);
        }
    }
    await next();
});

app.MapHealthChecks("/health").AllowAnonymous();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Auth}/{action=Login}/{id?}");

app.Run();
