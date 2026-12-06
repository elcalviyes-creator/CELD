namespace Celd.Domain;

// Contratos de persistencia: los define el dominio, los implementa Infrastructure.
public interface IRepository<T> where T : class
{
    Task<T?> GetByIdAsync(int id, CancellationToken ct = default);
    Task AddAsync(T entity, CancellationToken ct = default);
}

public record ItemAvailability(Item Item, bool Available);

/// <summary>Una página de resultados más el total, para que las capas superiores calculen el paginado.</summary>
public record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount);

public interface IItemRepository : IRepository<Item>
{
    Task<PagedResult<ItemAvailability>> SearchAsync(string? search, string? category, int page, int pageSize, CancellationToken ct = default);
    Task<PagedResult<ItemAvailability>> ListPagedAsync(int page, int pageSize, CancellationToken ct = default);
    Task<ItemAvailability?> GetWithAvailabilityAsync(int id, CancellationToken ct = default);
    Task<IReadOnlyList<Item>> ListAllAsync(CancellationToken ct = default);
    Task<IReadOnlyList<string>> ListCategoriesAsync(CancellationToken ct = default);
    Task<bool> AssetCodeExistsAsync(string assetCode, int? exceptId = null, CancellationToken ct = default);
    Task<bool> HasReservationsAsync(int itemId, CancellationToken ct = default);
    void Remove(Item item);
}

public interface IReservationRepository : IRepository<Reservation>
{
    Task<bool> HasActiveForItemAsync(int itemId, CancellationToken ct = default);
    Task<Reservation?> GetDetailedAsync(int id, CancellationToken ct = default);   // incluye Item, Student, History
    Task<IReadOnlyList<Reservation>> ListAsync(int? studentId, Status? status, CancellationToken ct = default);
    Task<PagedResult<Reservation>> ListPagedAsync(int? studentId, Status? status, int page, int pageSize, CancellationToken ct = default);
}

public interface IUserRepository : IRepository<User>
{
    Task<User?> GetByUsernameAsync(string username, CancellationToken ct = default);
    Task<int> CountAsync(CancellationToken ct = default);
}

/// <summary>Una sola llamada = una transacción lógica (BR-RES-004). Lanza ConflictException si la BD rechaza por concurrencia.</summary>
public interface IUnitOfWork { Task SaveChangesAsync(CancellationToken ct = default); }
