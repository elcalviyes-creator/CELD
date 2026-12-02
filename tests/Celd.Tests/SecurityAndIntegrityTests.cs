using Celd.Application;
using Celd.Domain;
using Celd.Infrastructure;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;
namespace Celd.Tests;

/// <summary>Seguridad (rol y propiedad) y atomicidad: el servidor decide, no el cliente.</summary>
public class SecurityAndAtomicityTests : IDisposable
{
    private readonly SqliteConnection _conn = new("Data Source=:memory:");
    private static readonly DateTime Now = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly Actor Personal = new(1, "Sam", Roles.Staff);
    private static readonly Actor Alice = new(2, "Alice", Roles.Student);
    private static readonly Actor Bob = new(3, "Bob", Roles.Student);

    public SecurityAndAtomicityTests()
    {
        _conn.Open();
        using var db = Ctx(); db.Database.EnsureCreated();
        db.Users.AddRange(new User { Username = "sam", DisplayName = "Sam", Role = Roles.Staff },
                          new User { Username = "alice", DisplayName = "Alice", Role = Roles.Student },
                          new User { Username = "bob", DisplayName = "Bob", Role = Roles.Student });
        db.Items.AddRange(new Item { AssetCode = "X-1", Name = "X1", Category = "C" }, new Item { AssetCode = "X-2", Name = "X2", Category = "C" });
        db.SaveChanges();
    }
    private CeldDbContext Ctx() => new(new DbContextOptionsBuilder<CeldDbContext>().UseSqlite(_conn).Options);
    private static ReservationService Svc(CeldDbContext db) =>
        new(new ItemRepository(db), new ReservationRepository(db), new EfUnitOfWork(db), TimeProvider.System);
    private static InventoryService Inv(CeldDbContext db) =>
        new(new ItemRepository(db), new ReservationRepository(db), new UserRepository(db), new EfUnitOfWork(db));

    [Fact] public async Task Un_estudiante_no_puede_ver_el_inventario_de_administracion()
    {
        using var db = Ctx();
        await Assert.ThrowsAsync<ForbiddenException>(() => Inv(db).ListAsync(Alice));
    }

    [Fact] public async Task Un_estudiante_no_puede_registrar_una_entrega()
    {
        using (var db = Ctx()) await Svc(db).ReserveAsync(Alice, 1);
        using var db2 = Ctx();
        await Assert.ThrowsAsync<ForbiddenException>(() => Svc(db2).PickupAsync(Alice, 1));
    }

    [Fact] public async Task El_personal_no_puede_solicitar_equipos()
    {
        using var db = Ctx();
        await Assert.ThrowsAsync<ForbiddenException>(() => Svc(db).ReserveAsync(Personal, 1));
    }

    [Fact] public async Task Un_estudiante_no_ve_ni_cancela_las_reservas_de_otro()
    {
        using (var db = Ctx()) await Svc(db).ReserveAsync(Alice, 1);
        using var db2 = Ctx();
        await Assert.ThrowsAsync<NotFoundException>(() => Svc(db2).GetAsync(Bob, 1));      // 404: no se revela que existe
        await Assert.ThrowsAsync<NotFoundException>(() => Svc(db2).CancelAsync(Bob, 1));
    }

    [Fact] public async Task El_listado_de_un_estudiante_solo_incluye_sus_reservas()
    {
        using (var db = Ctx()) { await Svc(db).ReserveAsync(Alice, 1); await Svc(db).ReserveAsync(Bob, 2); }
        using var db2 = Ctx();
        var suyas = await Svc(db2).ListAsync(Alice, null);
        Assert.Equal(1, suyas.TotalCount);
        Assert.Equal(2, (await Svc(db2).ListAsync(Personal, null)).TotalCount);
    }

    // AC-10: la transición y su historial se guardan juntos o no se guarda nada.
    [Fact] public async Task AC10_estado_e_historial_se_guardan_juntos_y_un_fallo_no_deja_nada_a_medias()
    {
        using (var db = Ctx()) await Svc(db).ReserveAsync(Alice, 1);
        using (var db = Ctx()) await Svc(db).PickupAsync(Personal, 1);

        using (var db = Ctx())
        {
            var r = await db.Reservations.Include(x => x.History).SingleAsync();
            Assert.Equal(Status.CheckedOut, r.Status);
            Assert.Equal(2, r.History.Count);   // Reservado + Prestado
        }

        using (var db = Ctx())   // intento inválido: segunda reserva activa del mismo equipo
        {
            db.Reservations.Add(Reservation.Create(1, 3, Now));
            await Assert.ThrowsAsync<ConflictException>(() => new EfUnitOfWork(db).SaveChangesAsync());
        }

        using var check = Ctx();
        Assert.Equal(1, await check.Reservations.CountAsync());
        Assert.Equal(2, await check.Set<HistoryEvent>().CountAsync());   // el evento del intento fallido no quedó guardado
    }

    public void Dispose() => _conn.Dispose();
}

/// <summary>AC-04: solicitudes realmente simultáneas (conexiones distintas sobre un archivo SQLite).</summary>
public class ConcurrencyTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"celd-{Guid.NewGuid():N}.db");
    private const int Solicitantes = 6;

    public ConcurrencyTests()
    {
        using var db = Ctx(); db.Database.EnsureCreated();
        db.Users.Add(new User { Username = "sam", DisplayName = "Sam", Role = Roles.Staff });
        for (var i = 1; i <= Solicitantes; i++) db.Users.Add(new User { Username = $"u{i}", DisplayName = $"U{i}", Role = Roles.Student });
        db.Items.Add(new Item { AssetCode = "X-1", Name = "X", Category = "C" });
        db.SaveChanges();
    }
    private CeldDbContext Ctx() => new(new DbContextOptionsBuilder<CeldDbContext>().UseSqlite($"Data Source={_path}").Options);

    [Fact] public async Task AC04_solicitudes_simultaneas_del_mismo_equipo_solo_una_gana()
    {
        var resultados = await Task.WhenAll(Enumerable.Range(2, Solicitantes).Select(async id =>
        {
            using var db = Ctx();
            var svc = new ReservationService(new ItemRepository(db), new ReservationRepository(db), new EfUnitOfWork(db), TimeProvider.System);
            try { await svc.ReserveAsync(new Actor(id, $"U{id}", Roles.Student), 1); return "ok"; }
            catch (ConflictException) { return "conflicto"; }
        }));

        Assert.Single(resultados, r => r == "ok");
        Assert.Equal(Solicitantes - 1, resultados.Count(r => r == "conflicto"));
        using var check = Ctx();
        Assert.Equal(1, await check.Reservations.CountAsync(r => r.Status == Status.Reserved));
    }

    public void Dispose() { SqliteConnection.ClearAllPools(); try { File.Delete(_path); } catch { } }
}
