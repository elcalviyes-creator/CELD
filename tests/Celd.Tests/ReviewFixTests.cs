using Celd.Application;
using Celd.Domain;
using Celd.Infrastructure;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;
namespace Celd.Tests;

/// <summary>Defectos encontrados en la revisión del Día 7 (docs/review-findings-log.md, RF-12 y RF-13).</summary>
public class ReviewFixTests : IDisposable
{
    private readonly SqliteConnection _conn = new("Data Source=:memory:");
    public ReviewFixTests()
    {
        _conn.Open();
        using var db = Ctx(); db.Database.EnsureCreated();
        db.Users.Add(new User { Username = "alice", DisplayName = "Alice", Role = Roles.Student });
        db.Items.AddRange(new Item { AssetCode = "OK-1", Name = "Disponible", Category = "C" },
                          new Item { AssetCode = "MT-1", Name = "En mantenimiento", Category = "C", InMaintenance = true });
        db.SaveChanges();
    }
    private CeldDbContext Ctx() => new(new DbContextOptionsBuilder<CeldDbContext>().UseSqlite(_conn).Options);

    [Fact] public async Task RF12_no_se_puede_reservar_un_equipo_en_mantenimiento()
    {
        using var db = Ctx();
        var svc = new ReservationService(new ItemRepository(db), new ReservationRepository(db), new EfUnitOfWork(db), TimeProvider.System);
        var ex = await Assert.ThrowsAsync<ConflictException>(() => svc.ReserveAsync(new Actor(1, "Alice", Roles.Student), 2));
        Assert.Contains("mantenimiento", ex.Message);
        Assert.Equal(0, await db.Reservations.CountAsync());
    }

    [Fact] public async Task RF13_codigo_de_activo_duplicado_da_un_conflicto_con_mensaje_correcto()
    {
        using var db = Ctx();
        db.Items.Add(new Item { AssetCode = "OK-1", Name = "Duplicado", Category = "C" });
        var ex = await Assert.ThrowsAsync<ConflictException>(() => new EfUnitOfWork(db).SaveChangesAsync());
        Assert.Contains("código de activo", ex.Message);
    }

    [Fact] public async Task RF13_otros_fallos_de_la_base_no_se_disfrazan_de_conflicto()
    {
        using var db = Ctx();
        db.Reservations.Add(Reservation.Create(itemId: 999, studentId: 1, DateTime.UtcNow));   // clave foránea inexistente
        db.Database.ExecuteSqlRaw("PRAGMA foreign_keys = ON;");
        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => new EfUnitOfWork(db).SaveChangesAsync());
        Assert.IsNotType<ConflictException>(ex);
    }

    public void Dispose() => _conn.Dispose();
}
