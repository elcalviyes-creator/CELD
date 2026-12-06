using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Celd.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;
using Xunit.Abstractions;
namespace Celd.Tests;

/// <summary>
/// Levanta la aplicación real (middleware, cookies, autorización, PostgreSQL) en memoria.
/// Cada fábrica usa su propia base de datos temporal, que se borra al terminar.
/// </summary>
public class CeldAppFactory : WebApplicationFactory<Program>
{
    public const string Password = "Prueba-Http-123!";
    private readonly string _cs;
    private readonly int _loginLimit;

    public CeldAppFactory() : this(1000) { }
    protected CeldAppFactory(int loginLimit)
    {
        _loginLimit = loginLimit;
        var baseCs = Environment.GetEnvironmentVariable("CELD_TEST_POSTGRES") ?? "Host=localhost;Database=celd";
        _cs = new NpgsqlConnectionStringBuilder(baseCs) { Database = $"celd_http_{Guid.NewGuid():N}" }.ConnectionString;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");                      // HTTP sin TLS en la prueba: la cookie no exige Secure
        builder.UseSetting("ConnectionStrings:Default", _cs);
        builder.UseSetting("Seed:Password", Password);
        builder.UseSetting("Security:LoginPermitLimit", _loginLimit.ToString());
    }

    public async Task<HttpClient> LoginAsync(string user)
    {
        var c = CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        var r = await c.PostAsJsonAsync("/api/auth/login", new { username = user, password = Password });
        r.EnsureSuccessStatusCode();
        return c;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            try { using var scope = Services.CreateScope(); scope.ServiceProvider.GetRequiredService<CeldDbContext>().Database.EnsureDeleted(); } catch { }
        base.Dispose(disposing);
    }
}

public class RateLimitedAppFactory() : CeldAppFactory(loginLimit: 3);

/// <summary>Crea la fábrica solo si hay PostgreSQL de pruebas; si no, las pruebas se omiten.</summary>
public class AppFixture<T> : IDisposable where T : CeldAppFactory, new()
{
    public T? App { get; } = string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("CELD_TEST_POSTGRES")) ? null : new T();
    public void Dispose() => App?.Dispose();
}

public class HttpEndToEndTests(AppFixture<CeldAppFactory> fx) : IClassFixture<AppFixture<CeldAppFactory>>
{
    private CeldAppFactory App => fx.App!;

    private static async Task<int> PrimerEquipoDisponibleAsync(HttpClient c, int saltar = 0)
    {
        var page = await c.GetFromJsonAsync<JsonElement>("/api/items?pageSize=50");
        return page.GetProperty("items").EnumerateArray()
            .Where(i => i.GetProperty("available").GetBoolean())
            .Skip(saltar).First().GetProperty("id").GetInt32();
    }

    [PostgresFact] public async Task Flujo_completo_por_HTTP_reservar_entregar_devolver_con_historial()
    {
        var alice = await App.LoginAsync("alice");
        var sam = await App.LoginAsync("sam");
        var itemId = await PrimerEquipoDisponibleAsync(alice);

        var creada = await alice.PostAsJsonAsync("/api/reservations", new { itemId });
        Assert.Equal(HttpStatusCode.Created, creada.StatusCode);
        var id = (await creada.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();

        Assert.Equal(HttpStatusCode.OK, (await sam.PostAsync($"/api/reservations/{id}/pickup", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await sam.PostAsync($"/api/reservations/{id}/return", null)).StatusCode);

        var detalle = await alice.GetFromJsonAsync<JsonElement>($"/api/reservations/{id}");
        Assert.Equal("Returned", detalle.GetProperty("status").GetString());
        Assert.Equal(3, detalle.GetProperty("history").GetArrayLength());   // Reservado, Prestado, Devuelto

        // Repetir una transición ya hecha se rechaza y no agrega historial
        Assert.Equal(HttpStatusCode.Conflict, (await sam.PostAsync($"/api/reservations/{id}/return", null)).StatusCode);
        var otraVez = await alice.GetFromJsonAsync<JsonElement>($"/api/reservations/{id}");
        Assert.Equal(3, otraVez.GetProperty("history").GetArrayLength());
    }

    [PostgresFact] public async Task Sin_sesion_las_operaciones_protegidas_responden_401()
    {
        var anon = App.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/reservations")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/inventory")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.PostAsJsonAsync("/api/reservations", new { itemId = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await anon.GetAsync("/api/items")).StatusCode);   // el catálogo es público
    }

    [PostgresFact] public async Task Un_estudiante_no_puede_hacer_operaciones_de_personal_403()
    {
        var alice = await App.LoginAsync("alice");
        Assert.Equal(HttpStatusCode.Forbidden, (await alice.GetAsync("/api/inventory")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await alice.GetAsync("/api/dashboard")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await alice.PostAsync("/api/reservations/1/pickup", null)).StatusCode);
    }

    [PostgresFact] public async Task GetMyReservation_y_la_vista_de_personal_devuelven_conjuntos_distintos()
    {
        var alice = await App.LoginAsync("alice");
        var bob = await App.LoginAsync("bob");
        var sam = await App.LoginAsync("sam");
        var itemId = await PrimerEquipoDisponibleAsync(alice, saltar: 1);
        var r = await alice.PostAsJsonAsync("/api/reservations", new { itemId });
        var id = (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();

        Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync($"/api/reservations/{id}")).StatusCode);   // ajena: 404, no revela que existe
        Assert.Equal(HttpStatusCode.OK, (await sam.GetAsync($"/api/reservations/{id}")).StatusCode);

        var deAlice = (await alice.GetFromJsonAsync<JsonElement>("/api/reservations?pageSize=50")).GetProperty("totalCount").GetInt32();
        var todas = (await sam.GetFromJsonAsync<JsonElement>("/api/reservations?pageSize=50")).GetProperty("totalCount").GetInt32();
        Assert.True(todas > deAlice);
    }

    [PostgresFact] public async Task Login_incorrecto_da_mensaje_generico_igual_para_usuario_inexistente()
    {
        var c = App.CreateClient();
        var malaClave = await c.PostAsJsonAsync("/api/auth/login", new { username = "alice", password = "incorrecta" });
        var noExiste = await c.PostAsJsonAsync("/api/auth/login", new { username = "nadie", password = "incorrecta" });
        Assert.Equal(HttpStatusCode.Unauthorized, malaClave.StatusCode);
        Assert.Equal(await malaClave.Content.ReadAsStringAsync(), await noExiste.Content.ReadAsStringAsync());
    }

    [PostgresFact] public async Task Las_respuestas_llevan_cabeceras_de_seguridad_y_no_store()
    {
        var r = await App.CreateClient().GetAsync("/api/items");
        Assert.Equal("nosniff", r.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", r.Headers.GetValues("X-Frame-Options").Single());
        Assert.Contains("frame-ancestors 'none'", r.Headers.GetValues("Content-Security-Policy").Single());
        Assert.True(r.Headers.CacheControl?.NoStore);
    }

    [PostgresFact] public async Task Una_peticion_desde_otro_sitio_se_rechaza_403()
    {
        var alice = await App.LoginAsync("alice");
        var req = new HttpRequestMessage(HttpMethod.Post, "/api/reservations") { Content = JsonContent.Create(new { itemId = 1 }) };
        req.Headers.Add("Origin", "https://sitio-malicioso.example");
        var r = await alice.SendAsync(req);
        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
        Assert.Contains("forbidden_origin", await r.Content.ReadAsStringAsync());
    }

    [PostgresFact] public async Task JSON_mal_formado_responde_400_y_no_500()
    {
        var alice = await App.LoginAsync("alice");
        var r = await alice.PostAsync("/api/reservations", new StringContent("{esto no es json", Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
    }

    [PostgresFact] public async Task FR_CAT_003_detalle_del_equipo_y_404_controlado()
    {
        var c = App.CreateClient();
        var detalle = await c.GetFromJsonAsync<JsonElement>("/api/items/1");
        Assert.True(detalle.TryGetProperty("description", out _));
        Assert.True(detalle.TryGetProperty("available", out _));
        var falta = await c.GetAsync("/api/items/999999");
        Assert.Equal(HttpStatusCode.NotFound, falta.StatusCode);
        Assert.Contains("not_found", await falta.Content.ReadAsStringAsync());
    }

    [PostgresFact] public async Task Health_y_version_responden()
    {
        var c = App.CreateClient();
        Assert.Contains("ok", await c.GetStringAsync("/health"));
        Assert.Contains("sha", await c.GetStringAsync("/api/version"));
    }
}

public class RateLimitTests(AppFixture<RateLimitedAppFactory> fx) : IClassFixture<AppFixture<RateLimitedAppFactory>>
{
    [PostgresFact] public async Task Demasiados_intentos_de_login_responden_429()
    {
        var c = fx.App!.CreateClient();
        var codigos = new List<HttpStatusCode>();
        for (var i = 0; i < 5; i++)
            codigos.Add((await c.PostAsJsonAsync("/api/auth/login", new { username = "alice", password = "incorrecta" })).StatusCode);
        Assert.Equal(3, codigos.Count(x => x == HttpStatusCode.Unauthorized));     // límite configurado: 3 por minuto
        Assert.Equal(2, codigos.Count(x => x == HttpStatusCode.TooManyRequests));
    }
}

/// <summary>
/// NFR-PERF-001 / AC-16: con al menos 50 equipos y 100 reservas históricas, una consulta normal del catálogo
/// o de la lista de reservas debe completarse en menos de 2 segundos después del calentamiento.
/// Se usa PostgreSQL real (el mismo motor que producción) y se registran p50, p95 y máximo en la salida de la prueba.
/// </summary>
public class PerformanceTests(AppFixture<CeldAppFactory> fx, ITestOutputHelper output) : IClassFixture<AppFixture<CeldAppFactory>>
{
    private const double LimiteSrsMs = 2000;

    [PostgresFact] public async Task AC16_catalogo_y_reservas_responden_en_menos_de_2_segundos()
    {
        int equipos, reservas;
        using (var scope = fx.App!.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CeldDbContext>();
            // Carga adicional: 500 equipos más y 150 reservas devueltas (con su historial) sobre el seed
            for (var i = 0; i < 500; i++)
                db.Items.Add(new Celd.Domain.Item { AssetCode = $"PERF-{i:0000}", Name = $"Equipo de carga {i:0000}", Category = i % 2 == 0 ? "Computadora" : "Accesorio" });
            await db.SaveChangesAsync();
            var alice = await db.Users.SingleAsync(u => u.Username == "alice");
            var sam = await db.Users.SingleAsync(u => u.Username == "sam");
            var ids = await db.Items.Where(x => x.AssetCode.StartsWith("PERF-")).Select(x => x.Id).ToListAsync();
            var t0 = DateTime.UtcNow.AddDays(-30);
            for (var i = 0; i < 150; i++)
            {
                var r = Celd.Domain.Reservation.Create(ids[i], alice.Id, t0.AddHours(i));
                r.Pickup(sam.Id, t0.AddHours(i).AddMinutes(10));
                r.Return(sam.Id, t0.AddHours(i).AddMinutes(50));
                db.Reservations.Add(r);
            }
            await db.SaveChangesAsync();
            equipos = await db.Items.CountAsync();
            reservas = await db.Reservations.CountAsync();
        }
        Assert.True(equipos >= 50 && reservas >= 100, "No se alcanzaron las condiciones de NFR-PERF-001");

        var anon = fx.App.CreateClient();
        var staff = await fx.App.LoginAsync("sam");
        var estudiante = await fx.App.LoginAsync("alice");
        var casos = new (string Nombre, HttpClient Cliente, Func<int, string> Url)[]
        {
            ("Catálogo (página)", anon, i => $"/api/items?page={i % 40 + 1}&pageSize=12"),
            ("Catálogo (búsqueda + categoría)", anon, i => "/api/items?search=carga&category=Accesorio&page=2&pageSize=12"),
            ("Reservas del personal", staff, i => $"/api/reservations?page={i % 10 + 1}&pageSize=10"),
            ("Mis reservas (estudiante)", estudiante, i => $"/api/reservations?page={i % 5 + 1}&pageSize=10"),
        };

        output.WriteLine($"Condiciones: PostgreSQL (CI), {equipos} equipos, {reservas} reservas, 50 peticiones por caso tras 5 de calentamiento.");
        foreach (var (nombre, cliente, url) in casos)
        {
            for (var i = 0; i < 5; i++) await cliente.GetAsync(url(i));   // calentamiento
            var tiempos = new List<double>();
            for (var i = 0; i < 50; i++)
            {
                var sw = Stopwatch.StartNew();
                (await cliente.GetAsync(url(i))).EnsureSuccessStatusCode();
                tiempos.Add(sw.Elapsed.TotalMilliseconds);
            }
            tiempos.Sort();
            double P(double q) => tiempos[(int)Math.Ceiling(q * tiempos.Count) - 1];
            output.WriteLine($"{nombre}: p50 = {P(0.50):F1} ms, p95 = {P(0.95):F1} ms, máx = {tiempos[^1]:F1} ms (límite {LimiteSrsMs} ms)");
            Assert.True(tiempos[^1] < LimiteSrsMs, $"{nombre}: {tiempos[^1]:F1} ms supera el límite de {LimiteSrsMs} ms");
        }
    }
}

public class SeedPasswordRotationTests
{
    /// <summary>Cambiar Seed__Password y reiniciar actualiza las cuentas demo (permite rotar una contraseña filtrada).</summary>
    [PostgresFact] public async Task Cambiar_Seed_Password_y_reiniciar_rota_la_contrasena_demo()
    {
        var baseCs = Environment.GetEnvironmentVariable("CELD_TEST_POSTGRES")!;
        var cs = new NpgsqlConnectionStringBuilder(baseCs) { Database = $"celd_rot_{Guid.NewGuid():N}" }.ConnectionString;
        WebApplicationFactory<Program> App(string pwd) => new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Development");
            b.UseSetting("ConnectionStrings:Default", cs);
            b.UseSetting("Seed:Password", pwd);
        });
        using (var v1 = App("Primera-Clave-1"))
            Assert.Equal(HttpStatusCode.OK, (await v1.CreateClient().PostAsJsonAsync("/api/auth/login", new { username = "sam", password = "Primera-Clave-1" })).StatusCode);
        using var v2 = App("Segunda-Clave-2");
        var c = v2.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.PostAsJsonAsync("/api/auth/login", new { username = "sam", password = "Primera-Clave-1" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync("/api/auth/login", new { username = "sam", password = "Segunda-Clave-2" })).StatusCode);
        using var scope = v2.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<CeldDbContext>().Database.EnsureDeleted();
    }
}

public class SessionEndTests(AppFixture<CeldAppFactory> fx) : IClassFixture<AppFixture<CeldAppFactory>>
{
    /// <summary>AC-02 / FR-AUT-002: después de cerrar sesión, la misma cookie ya no sirve para operaciones protegidas.</summary>
    [PostgresFact] public async Task AC02_una_cookie_de_sesion_cerrada_no_se_puede_reutilizar()
    {
        var c = fx.App!.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        var login = await c.PostAsJsonAsync("/api/auth/login", new { username = "alice", password = CeldAppFactory.Password });
        var cookie = login.Headers.GetValues("Set-Cookie").First().Split(';')[0];   // "celd.auth=..."

        HttpRequestMessage Con(HttpMethod m, string url) { var r = new HttpRequestMessage(m, url); r.Headers.Add("Cookie", cookie); return r; }
        Assert.Equal(HttpStatusCode.OK, (await c.SendAsync(Con(HttpMethod.Get, "/api/reservations"))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await c.SendAsync(Con(HttpMethod.Post, "/api/auth/logout"))).StatusCode);

        // Alguien que guardó la cookie intenta seguir usándola
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.SendAsync(Con(HttpMethod.Get, "/api/reservations"))).StatusCode);
        var reservar = Con(HttpMethod.Post, "/api/reservations"); reservar.Content = JsonContent.Create(new { itemId = 1 });
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.SendAsync(reservar)).StatusCode);
    }
}
