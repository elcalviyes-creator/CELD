using System.Security.Claims;
using Celd.Application;
using Celd.Domain;
using Celd.Infrastructure;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);
var isDev = builder.Environment.IsDevelopment();

// Render (y otras plataformas) indican el puerto en la variable PORT
if (Environment.GetEnvironmentVariable("PORT") is { Length: > 0 } port) builder.WebHost.UseUrls($"http://0.0.0.0:{port}");

builder.Services.AddApplication().AddInfrastructure(builder.Configuration);   // única capa que conoce a todas (composition root)
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(o =>
{
    o.Cookie.Name = "celd.auth";
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Strict;                    // mitigación CSRF básica (NFR-SEC-002)
    o.Cookie.SecurePolicy = isDev ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;   // en producción solo viaja por HTTPS
    o.ExpireTimeSpan = TimeSpan.FromHours(8); o.SlidingExpiration = true;
    o.Events.OnRedirectToLogin = c => { c.Response.StatusCode = 401; return Task.CompletedTask; };
    // Una cookie de una sesión ya cerrada se rechaza aunque no haya vencido (FR-AUT-002)
    o.Events.OnValidatePrincipal = async c =>
    {
        var sid = c.Principal?.FindFirstValue("sid");
        if (sid is null || await c.HttpContext.RequestServices.GetRequiredService<SessionRevocationStore>().IsRevokedAsync(sid))
        {
            c.RejectPrincipal();
            await c.HttpContext.SignOutAsync();
        }
    };
    o.Events.OnRedirectToAccessDenied = c => { c.Response.StatusCode = 403; return Task.CompletedTask; };
});
builder.Services.AddAuthorization();

// Claves de cifrado de cookies y tokens guardadas en PostgreSQL: sobreviven reinicios y despliegues de Render
// (antes vivían dentro del contenedor y cada reinicio cerraba todas las sesiones).
builder.Services.AddDataProtection().SetApplicationName("CELD").PersistKeysToDbContext<CeldDbContext>();

// Token antiforgery (NFR-SEC-002): el cliente lo pide en GET /api/auth/csrf y lo manda en X-CSRF-TOKEN.
// Se suma a SameSite=Strict y a la verificación de Origin (defensa en profundidad, ADR-007).
builder.Services.AddAntiforgery(o =>
{
    o.HeaderName = "X-CSRF-TOKEN";
    o.Cookie.Name = "celd.csrf";
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Strict;
    o.Cookie.SecurePolicy = isDev ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
});

// La plataforma termina TLS y reenvía la petición por HTTP: se confía en X-Forwarded-Proto/For para saber que fue HTTPS
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    o.KnownNetworks.Clear(); o.KnownProxies.Clear();
});

// Límite de intentos de inicio de sesión por IP: frena ataques de fuerza bruta
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("login", ctx => RateLimitPartition.GetFixedWindowLimiter(ctx.Connection.RemoteIpAddress?.ToString() ?? "desconocida",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = builder.Configuration.GetValue("Security:LoginPermitLimit", 5),   // configurable para poder probarlo
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        }));
    o.OnRejected = async (c, ct) => await c.HttpContext.Response.WriteAsJsonAsync(
        new { error = new { code = "too_many_requests", message = "Demasiados intentos de inicio de sesión. Espera un minuto e inténtalo de nuevo." } }, ct);
});

var app = builder.Build();
app.Services.SeedDatabase(app.Configuration, requirePassword: !isDev);

app.UseForwardedHeaders();
if (!isDev) app.UseHsts();

// Cabeceras de seguridad en todas las respuestas
app.Use(async (ctx, next) =>
{
    var h = ctx.Response.Headers;
    h["X-Content-Type-Options"] = "nosniff";
    h["X-Frame-Options"] = "DENY";
    h["Referrer-Policy"] = "no-referrer";
    h["Content-Security-Policy"] = "default-src 'self'; script-src 'self' 'unsafe-inline'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; connect-src 'self'; frame-ancestors 'none'; base-uri 'self'; form-action 'self'";
    if (ctx.Request.Path.StartsWithSegments("/api")) h["Cache-Control"] = "no-store";   // datos personales: no se guardan en caché
    await next();
});

// Defensa en profundidad contra CSRF (además de SameSite=Strict): una petición que cambia estado
// y viene de otro sitio (cabecera Origin distinta al host) se rechaza antes de llegar a la lógica.
app.Use(async (ctx, next) =>
{
    var m = ctx.Request.Method;
    var cambiaEstado = HttpMethods.IsPost(m) || HttpMethods.IsPut(m) || HttpMethods.IsDelete(m) || HttpMethods.IsPatch(m);
    if (cambiaEstado && ctx.Request.Path.StartsWithSegments("/api")
        && ctx.Request.Headers.Origin.ToString() is { Length: > 0 } origin
        && (!Uri.TryCreate(origin, UriKind.Absolute, out var o)
            || !string.Equals(o.Authority, ctx.Request.Host.Value, StringComparison.OrdinalIgnoreCase)))
    {
        ctx.Response.StatusCode = 403;
        await ctx.Response.WriteAsJsonAsync(new { error = new { code = "forbidden_origin", message = "Solicitud rechazada: origen no permitido." } });
        return;
    }
    await next();
});

// Traduce excepciones del dominio a un formato de error consistente (FR-ERR-001)
app.Use(async (ctx, next) =>
{
    try { await next(); }
    catch (DomainException ex)
    {
        var (status, code) = ex switch
        {
            ValidationException => (400, "validation"),
            UnauthorizedException => (401, "unauthorized"),
            ForbiddenException => (403, "forbidden"),
            NotFoundException => (404, "not_found"),
            _ => (409, "conflict")
        };
        ctx.Response.StatusCode = status;
        await ctx.Response.WriteAsJsonAsync(new { error = new { code, message = ex.Message } });
    }
    catch (BadHttpRequestException) when (!ctx.Response.HasStarted)
    {
        // JSON mal formado o parámetros inválidos: es un error del cliente (400), no del servidor (500)
        ctx.Response.StatusCode = 400;
        await ctx.Response.WriteAsJsonAsync(new { error = new { code = "bad_request", message = "La solicitud no es válida." } });
    }
    catch (Exception ex) when (!ctx.Response.HasStarted)
    {
        // Error inesperado: se registra el detalle en el servidor y el cliente solo recibe un mensaje genérico
        ctx.RequestServices.GetRequiredService<ILogger<Program>>().LogError(ex, "Error no controlado en {Path}", ctx.Request.Path);
        ctx.Response.StatusCode = 500;
        await ctx.Response.WriteAsJsonAsync(new { error = new { code = "server_error", message = "Ocurrió un error inesperado. Inténtalo de nuevo." } });
    }
});
app.UseDefaultFiles(); app.UseStaticFiles();
// El cliente React se compila aparte (client/). Si falta, se explica en lugar de mostrar una página en blanco.
if (!File.Exists(Path.Combine(app.Environment.WebRootPath ?? Path.Combine(app.Environment.ContentRootPath, "wwwroot"), "index.html")))
    app.MapGet("/", () => Results.Content(
        "<h1>CELD</h1><p>La API está funcionando, pero falta compilar el cliente React:</p><pre>cd client\nnpm ci\nnpm run build</pre>",
        "text/html; charset=utf-8"));
app.UseAuthentication();

// Valida el token antiforgery en toda petición de la API que cambia estado y lleva una sesión, y siempre en el login
// (evita el "login CSRF"). Una petición anónima a otra ruta no puede actuar como nadie: la autorización responde 401.
app.Use(async (ctx, next) =>
{
    var m = ctx.Request.Method;
    var cambiaEstado = HttpMethods.IsPost(m) || HttpMethods.IsPut(m) || HttpMethods.IsDelete(m) || HttpMethods.IsPatch(m);
    var esLogin = ctx.Request.Path.Equals("/api/auth/login", StringComparison.OrdinalIgnoreCase);
    if (cambiaEstado && ctx.Request.Path.StartsWithSegments("/api") && (esLogin || ctx.User.Identity?.IsAuthenticated == true))
    {
        try { await ctx.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(ctx); }
        catch (AntiforgeryValidationException)
        {
            ctx.Response.StatusCode = 403;
            await ctx.Response.WriteAsJsonAsync(new { error = new { code = "csrf", message = "El token de seguridad no es válido o venció. Recarga la página e inténtalo de nuevo." } });
            return;
        }
    }
    await next();
});
app.UseAuthorization();
app.UseRateLimiter();

// ---- Operación: salud y versión desplegada (AC-15: el SHA mostrado debe coincidir con el commit) ----
app.MapGet("/health", async (Celd.Infrastructure.CeldDbContext db, CancellationToken ct) =>
    await db.Database.CanConnectAsync(ct) ? Results.Ok(new { status = "ok" }) : Results.Json(new { status = "sin_base_de_datos" }, statusCode: 503));
app.MapGet("/api/version", (IHostEnvironment env) => Results.Ok(new
{
    sha = Environment.GetEnvironmentVariable("RENDER_GIT_COMMIT") ?? Environment.GetEnvironmentVariable("GIT_SHA") ?? "desconocido",
    entorno = env.EnvironmentName
}));

static Actor Me(ClaimsPrincipal u) => new(int.Parse(u.FindFirstValue(ClaimTypes.NameIdentifier)!), u.Identity!.Name!, u.FindFirstValue(ClaimTypes.Role)!);

// ---- Auth ----
// Entrega un token antiforgery ligado a la sesión actual (anónima o autenticada); hay que pedir uno nuevo tras login/logout
app.MapGet("/api/auth/csrf", (IAntiforgery af, HttpContext ctx) => Results.Ok(new { token = af.GetAndStoreTokens(ctx).RequestToken }));
app.MapPost("/api/auth/login", async (LoginRequest req, AuthService auth, HttpContext ctx) =>
{
    var u = await auth.LoginAsync(req);
    var id = new ClaimsIdentity([new(ClaimTypes.NameIdentifier, u.Id.ToString()), new(ClaimTypes.Name, u.DisplayName), new(ClaimTypes.Role, u.Role), new("sid", Guid.NewGuid().ToString("N"))],
        CookieAuthenticationDefaults.AuthenticationScheme);
    await ctx.SignInAsync(new ClaimsPrincipal(id));
    return Results.Ok(new { u.DisplayName, u.Role });
}).RequireRateLimiting("login");
app.MapPost("/api/auth/logout", async (HttpContext ctx, SessionRevocationStore sessions) =>
{
    if (ctx.User.FindFirstValue("sid") is { } sid) await sessions.RevokeAsync(sid, DateTime.UtcNow.AddHours(9));   // más que la vida máxima de la cookie
    await ctx.SignOutAsync();
    return Results.NoContent();
}).RequireAuthorization();
app.MapGet("/api/me", (ClaimsPrincipal u) => { var a = Me(u); return Results.Ok(new { DisplayName = a.Name, a.Role }); }).RequireAuthorization();

// ---- Catálogo (público) ----
app.MapGet("/api/items", async (CatalogService s, string? search, string? category, int? page, int? pageSize) => Results.Ok(await s.SearchAsync(search, category, page, pageSize)));
app.MapGet("/api/items/{id:int}", async (int id, CatalogService s) => Results.Ok(await s.GetAsync(id)));
app.MapGet("/api/categories", async (CatalogService s) => Results.Ok(await s.CategoriesAsync()));

// ---- Reservas (los roles se validan en la API Y en el servicio de aplicación) ----
var res = app.MapGroup("/api/reservations").RequireAuthorization();
res.MapPost("/", async (ReserveBody b, ClaimsPrincipal u, ReservationService s) =>
{ var r = await s.ReserveAsync(Me(u), b.ItemId); return Results.Created($"/api/reservations/{r.Id}", r); }).RequireAuthorization(p => p.RequireRole(Roles.Student, Roles.Faculty));
res.MapGet("/", async (ClaimsPrincipal u, ReservationService s, Status? status, int? page, int? pageSize) => Results.Ok(await s.ListAsync(Me(u), status, page, pageSize)));
res.MapGet("/{id:int}", async (int id, ClaimsPrincipal u, ReservationService s) => Results.Ok(await s.GetAsync(Me(u), id)));
res.MapPost("/{id:int}/cancel", async (int id, ClaimsPrincipal u, ReservationService s) => Results.Ok(await s.CancelAsync(Me(u), id))).RequireAuthorization(p => p.RequireRole(Roles.Student, Roles.Faculty));
res.MapPost("/{id:int}/pickup", async (int id, ClaimsPrincipal u, ReservationService s) => Results.Ok(await s.PickupAsync(Me(u), id))).RequireAuthorization(p => p.RequireRole(Roles.Staff));
res.MapPost("/{id:int}/return", async (int id, ClaimsPrincipal u, ReservationService s) => Results.Ok(await s.ReturnAsync(Me(u), id))).RequireAuthorization(p => p.RequireRole(Roles.Staff));

// ---- Administración del inventario y dashboard (Staff/Admin) ----
var inventory = app.MapGroup("/api/inventory").RequireAuthorization(p => p.RequireRole(Roles.Staff, Roles.Admin));
inventory.MapGet("/", async (ClaimsPrincipal u, InventoryService s, int? page, int? pageSize) => Results.Ok(await s.ListAsync(Me(u), page, pageSize)));
inventory.MapPost("/", async (ItemWriteRequest body, ClaimsPrincipal u, InventoryService s) => Results.Created("/api/inventory", await s.CreateAsync(Me(u), body)));
inventory.MapPut("/{id:int}", async (int id, ItemWriteRequest body, ClaimsPrincipal u, InventoryService s) => Results.Ok(await s.UpdateAsync(Me(u), id, body)));
inventory.MapDelete("/{id:int}", async (int id, ClaimsPrincipal u, InventoryService s) => { await s.DeleteAsync(Me(u), id); return Results.NoContent(); });
app.MapGet("/api/dashboard", async (ClaimsPrincipal u, InventoryService s) => Results.Ok(await s.DashboardAsync(Me(u)))).RequireAuthorization(p => p.RequireRole(Roles.Staff, Roles.Admin));

app.Run();
public record ReserveBody(int ItemId);
public partial class Program;
