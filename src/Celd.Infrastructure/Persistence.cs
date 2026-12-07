using Celd.Domain;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
namespace Celd.Infrastructure;

public class CeldDbContext(DbContextOptions<CeldDbContext> o) : DbContext(o), IDataProtectionKeyContext
{
    public DbSet<Item> Items => Set<Item>();
    public DbSet<User> Users => Set<User>();
    public DbSet<Reservation> Reservations => Set<Reservation>();
    public DbSet<HistoryEvent> History => Set<HistoryEvent>();
    public DbSet<RevokedSession> RevokedSessions => Set<RevokedSession>();
    /// <summary>Claves de cifrado de ASP.NET Core (cookies y tokens antiforgery), persistidas para sobrevivir reinicios.</summary>
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<RevokedSession>().HasKey(r => r.Sid);
        b.Entity<Item>().HasIndex(i => i.AssetCode).IsUnique();
        b.Entity<Item>().HasIndex(i => i.Category);
        b.Entity<Item>().Property(i => i.Condition).HasMaxLength(20);
        b.Entity<User>().HasIndex(u => u.Username).IsUnique();
        b.Entity<Reservation>().Property(r => r.Version).IsConcurrencyToken();
        b.Entity<Reservation>().HasMany(r => r.History).WithOne().HasForeignKey(h => h.ReservationId);
        // Máximo 1 reserva activa (Reserved=0, CheckedOut=1) por equipo, garantizado por la BD (BR-RES-002)
        b.Entity<Reservation>().HasIndex(r => r.ItemId).IsUnique().HasFilter("\"Status\" IN (0, 1)");
    }
}

public class EfUnitOfWork(CeldDbContext db) : IUnitOfWork
{
    public async Task SaveChangesAsync(CancellationToken ct = default)
    {
        try { await db.SaveChangesAsync(ct); }
        // La capa de infraestructura traduce errores de EF a excepciones del dominio: las capas superiores no conocen EF.
        catch (DbUpdateConcurrencyException) { throw new ConflictException("El recurso cambió mientras se procesaba la acción."); }
        // Solo las violaciones de unicidad conocidas son conflictos de negocio. Cualquier otro fallo de la base
        // (conexión, clave foránea, etc.) se deja subir: la API lo registra y responde un 500 genérico.
        catch (DbUpdateException ex) when (Viola(ex, "IX_Reservations_ItemId", "Reservations.ItemId"))
        { throw new ConflictException("El equipo ya tiene una reserva activa."); }
        catch (DbUpdateException ex) when (Viola(ex, "IX_Items_AssetCode", "Items.AssetCode"))
        { throw new ConflictException("Ya existe un equipo con ese código de activo."); }
    }

    // PostgreSQL nombra el índice ("IX_Reservations_ItemId"); SQLite nombra tabla.columna ("Reservations.ItemId").
    private static bool Viola(DbUpdateException ex, string indice, string columna)
    {
        var m = ex.InnerException?.Message ?? ex.Message;
        return m.Contains(indice, StringComparison.Ordinal) || m.Contains(columna, StringComparison.Ordinal);
    }
}

public class EfRepository<T>(CeldDbContext db) : IRepository<T> where T : class
{
    protected readonly CeldDbContext Db = db;
    public virtual async Task<T?> GetByIdAsync(int id, CancellationToken ct = default) => await Db.Set<T>().FindAsync([id], ct);
    public virtual async Task AddAsync(T entity, CancellationToken ct = default) => await Db.Set<T>().AddAsync(entity, ct);
}

public class ItemRepository(CeldDbContext db) : EfRepository<Item>(db), IItemRepository
{
    private IQueryable<ItemAvailability> WithAvailability(IQueryable<Item> q) => q.Select(i => new ItemAvailability(i,
        !i.InMaintenance && !Db.Reservations.Any(r => r.ItemId == i.Id && (r.Status == Status.Reserved || r.Status == Status.CheckedOut))));

    public async Task<PagedResult<ItemAvailability>> SearchAsync(string? search, string? category, int page, int pageSize, CancellationToken ct = default)
    {
        var q = Db.Items.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(search)) { var term = search.Trim().ToLower(); q = q.Where(i => i.Name.ToLower().Contains(term)); }   // sin distinguir mayúsculas en PostgreSQL
        if (!string.IsNullOrWhiteSpace(category)) q = q.Where(i => i.Category == category);
        return await PageAsync(q.OrderBy(i => i.Name).ThenBy(i => i.Id), page, pageSize, ct);   // Id desempata: el orden es estable entre páginas
    }

    public async Task<IReadOnlyList<string>> ListCategoriesAsync(CancellationToken ct = default) =>
        await Db.Items.AsNoTracking().Select(i => i.Category).Distinct().OrderBy(c => c).ToListAsync(ct);

    public Task<PagedResult<ItemAvailability>> ListPagedAsync(int page, int pageSize, CancellationToken ct = default) =>
        PageAsync(Db.Items.AsNoTracking().OrderBy(i => i.Category).ThenBy(i => i.Name).ThenBy(i => i.Id), page, pageSize, ct);

    // La paginación se hace en la base de datos (COUNT + OFFSET/LIMIT), no en memoria.
    private async Task<PagedResult<ItemAvailability>> PageAsync(IOrderedQueryable<Item> ordered, int page, int pageSize, CancellationToken ct)
    {
        var total = await ordered.CountAsync(ct);
        var rows = await WithAvailability(ordered.Skip((page - 1) * pageSize).Take(pageSize)).ToListAsync(ct);
        return new PagedResult<ItemAvailability>(rows, page, pageSize, total);
    }

    public Task<ItemAvailability?> GetWithAvailabilityAsync(int id, CancellationToken ct = default) =>
        WithAvailability(Db.Items.AsNoTracking().Where(i => i.Id == id)).FirstOrDefaultAsync(ct)!;
    public async Task<IReadOnlyList<Item>> ListAllAsync(CancellationToken ct = default) => await Db.Items.AsNoTracking().OrderBy(i => i.Category).ThenBy(i => i.Name).ToListAsync(ct);
    public Task<bool> AssetCodeExistsAsync(string assetCode, int? exceptId = null, CancellationToken ct = default) =>
        Db.Items.AnyAsync(i => i.AssetCode == assetCode && (exceptId == null || i.Id != exceptId), ct);
    public Task<bool> HasReservationsAsync(int itemId, CancellationToken ct = default) => Db.Reservations.AnyAsync(r => r.ItemId == itemId, ct);
    public void Remove(Item item) => Db.Items.Remove(item);
}

public class ReservationRepository(CeldDbContext db) : EfRepository<Reservation>(db), IReservationRepository
{
    public Task<bool> HasActiveForItemAsync(int itemId, CancellationToken ct = default) =>
        Db.Reservations.AnyAsync(r => r.ItemId == itemId && (r.Status == Status.Reserved || r.Status == Status.CheckedOut), ct);

    public Task<Reservation?> GetDetailedAsync(int id, CancellationToken ct = default) =>
        Db.Reservations.Include(r => r.Item).Include(r => r.Student).Include(r => r.History).ThenInclude(h => h.Actor)
            .FirstOrDefaultAsync(r => r.Id == id, ct);

    public async Task<IReadOnlyList<Reservation>> ListAsync(int? studentId, Status? status, CancellationToken ct = default)
    {
        var q = Db.Reservations.Include(r => r.Item).Include(r => r.Student).AsQueryable();
        if (studentId is not null) q = q.Where(r => r.StudentId == studentId);
        if (status is not null) q = q.Where(r => r.Status == status);
        return await q.OrderByDescending(r => r.CreatedAtUtc).ToListAsync(ct);
    }

    public async Task<PagedResult<Reservation>> ListPagedAsync(int? studentId, Status? status, int page, int pageSize, CancellationToken ct = default)
    {
        var q = Db.Reservations.AsQueryable();
        if (studentId is not null) q = q.Where(r => r.StudentId == studentId);
        if (status is not null) q = q.Where(r => r.Status == status);
        var total = await q.CountAsync(ct);
        var rows = await q.Include(r => r.Item).Include(r => r.Student)
            .OrderByDescending(r => r.CreatedAtUtc).ThenByDescending(r => r.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        return new PagedResult<Reservation>(rows, page, pageSize, total);
    }
}

public class UserRepository(CeldDbContext db) : EfRepository<User>(db), IUserRepository
{
    public Task<User?> GetByUsernameAsync(string username, CancellationToken ct = default) =>
        Db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Username == username, ct);
    public Task<int> CountAsync(CancellationToken ct = default) => Db.Users.CountAsync(ct);
}
