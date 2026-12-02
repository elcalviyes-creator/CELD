using Celd.Application;
using Celd.Domain;
using Celd.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Xunit;
namespace Celd.Tests;

/// <summary>Se ejecuta solo si existe CELD_TEST_POSTGRES (el CI la define con un servicio PostgreSQL real).</summary>
public sealed class PostgresFactAttribute : FactAttribute
{
    public PostgresFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("CELD_TEST_POSTGRES")))
            Skip = "Define CELD_TEST_POSTGRES para correr las pruebas contra PostgreSQL.";
    }
}

/// <summary>
/// Las mismas reglas críticas, pero contra PostgreSQL, que es la base de datos de producción.
/// Cada ejecución crea una base de datos temporal y la borra al terminar.
/// </summary>
public class PostgresIntegrationTests : IDisposable
{
    private readonly string? _cs;

    public PostgresIntegrationTests()
    {
        var baseCs = Environment.GetEnvironmentVariable("CELD_TEST_POSTGRES");
        if (string.IsNullOrWhiteSpace(baseCs)) return;
        _cs = new NpgsqlConnectionStringBuilder(baseCs) { Database = $"celd_test_{Guid.NewGuid():N}" }.ConnectionString;
        using var db = Ctx(); db.Database.EnsureCreated();
        db.Users.Add(new User { Username = "sam", DisplayName = "Sam", Role = Roles.Staff });
        for (var i = 1; i <= 6; i++) db.Users.Add(new User { Username = $"u{i}", DisplayName = $"U{i}", Role = Roles.Student });
        db.Items.AddRange(new Item { AssetCode = "LAP-001", Name = "Laptop Dell 14", Category = "Computadora" },
                          new Item { AssetCode = "CAM-001", Name = "Cámara Canon", Category = "Cámara" });
        db.SaveChanges();
    }
    private CeldDbContext Ctx() => new(new DbContextOptionsBuilder<CeldDbContext>().UseNpgsql(_cs).Options);
    private static ReservationService Svc(CeldDbContext db) =>
        new(new ItemRepository(db), new ReservationRepository(db), new EfUnitOfWork(db), TimeProvider.System);

    [PostgresFact] public async Task AC04_en_PostgreSQL_solicitudes_simultaneas_solo_una_gana()
    {
        var resultados = await Task.WhenAll(Enumerable.Range(2, 6).Select(async id =>
        {
            using var db = Ctx();
            try { await Svc(db).ReserveAsync(new Actor(id, $"U{id}", Roles.Student), 1); return "ok"; }
            catch (ConflictException) { return "conflicto"; }
        }));
        Assert.Single(resultados, r => r == "ok");
        using var check = Ctx();
        Assert.Equal(1, await check.Reservations.CountAsync(r => r.ItemId == 1 && r.Status == Status.Reserved));
    }

    [PostgresFact] public async Task En_PostgreSQL_un_equipo_devuelto_se_puede_volver_a_reservar()
    {
        var staff = new Actor(1, "Sam", Roles.Staff);
        using (var db = Ctx()) await Svc(db).ReserveAsync(new Actor(2, "U2", Roles.Student), 1);
        using (var db = Ctx()) await Svc(db).PickupAsync(staff, 1);
        using (var db = Ctx()) await Svc(db).ReturnAsync(staff, 1);
        using (var db = Ctx()) await Svc(db).ReserveAsync(new Actor(3, "U3", Roles.Student), 1);   // el índice filtrado ignora las devueltas

        using var check = Ctx();
        Assert.Equal(2, await check.Reservations.CountAsync(r => r.ItemId == 1));
        Assert.Equal(4, await check.Set<HistoryEvent>().CountAsync());   // Reservado, Prestado, Devuelto + Reservado
    }

    [PostgresFact] public async Task En_PostgreSQL_la_busqueda_no_distingue_mayusculas_y_pagina()
    {
        using var db = Ctx();
        var page = await new ItemRepository(db).SearchAsync("LAPTOP", null, 1, 10);
        Assert.Equal(1, page.TotalCount);
        Assert.Equal("LAP-001", page.Items[0].Item.AssetCode);
    }

    [Fact] public void La_URL_de_Render_se_convierte_en_cadena_de_Npgsql()
    {
        var cfg = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        { ["DATABASE_URL"] = "postgresql://celd:p%40ss@dpg-abc123-a/celd" }).Build();
        var b = new NpgsqlConnectionStringBuilder(Celd.Infrastructure.DependencyInjection.ResolveConnectionString(cfg));
        Assert.Equal("dpg-abc123-a", b.Host);
        Assert.Equal(5432, b.Port);
        Assert.Equal("celd", b.Database);
        Assert.Equal("celd", b.Username);
        Assert.Equal("p@ss", b.Password);
    }

    [Fact] public void Sin_cadena_de_conexion_falla_con_un_mensaje_claro()
    {
        var cfg = new ConfigurationBuilder().Build();
        var ex = Assert.Throws<InvalidOperationException>(() => Celd.Infrastructure.DependencyInjection.ResolveConnectionString(cfg));
        Assert.Contains("DATABASE_URL", ex.Message);
    }

    public void Dispose()
    {
        if (_cs is null) return;
        using var db = Ctx(); db.Database.EnsureDeleted();
    }
}
