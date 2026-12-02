using System.Security.Claims;
using Celd.Application;
using Celd.Domain;
using Celd.Infrastructure;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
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
    o.Events.OnRedirectToAccessDenied = c => { c.Response.StatusCode = 403; return Task.CompletedTask; };
});
builder.Services.AddAuthorization();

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
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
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
    catch (Exception ex) when (!ctx.Response.HasStarted)
    {
        // Error inesperado: se registra el detalle en el servidor y el cliente solo recibe un mensaje genérico
        ctx.RequestServices.GetRequiredService<ILogger<Program>>().LogError(ex, "Error no controlado en {Path}", ctx.Request.Path);
        ctx.Response.StatusCode = 500;
        await ctx.Response.WriteAsJsonAsync(new { error = new { code = "server_error", message = "Ocurrió un error inesperado. Inténtalo de nuevo." } });
    }
});
app.UseDefaultFiles(); app.UseStaticFiles();
app.UseAuthentication(); app.UseAuthorization();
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
app.MapPost("/api/auth/login", async (LoginRequest req, AuthService auth, HttpContext ctx) =>
{
    var u = await auth.LoginAsync(req);
    var id = new ClaimsIdentity([new(ClaimTypes.NameIdentifier, u.Id.ToString()), new(ClaimTypes.Name, u.DisplayName), new(ClaimTypes.Role, u.Role)],
        CookieAuthenticationDefaults.AuthenticationScheme);
    await ctx.SignInAsync(new ClaimsPrincipal(id));
    return Results.Ok(new { u.DisplayName, u.Role });
}).RequireRateLimiting("login");
app.MapPost("/api/auth/logout", async (HttpContext ctx) => { await ctx.SignOutAsync(); return Results.NoContent(); }).RequireAuthorization();
app.MapGet("/api/me", (ClaimsPrincipal u) => { var a = Me(u); return Results.Ok(new { DisplayName = a.Name, a.Role }); }).RequireAuthorization();

// ---- Catálogo (público) ----
app.MapGet("/api/items", async (CatalogService s, string? search, string? category, int? page, int? pageSize) => Results.Ok(await s.SearchAsync(search, category, page, pageSize)));
app.MapGet("/api/items/{id:int}", async (int id, CatalogService s) => Results.Ok(await s.GetAsync(id)));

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
