using Celd.Domain;
using Microsoft.Extensions.DependencyInjection;
namespace Celd.Application;

public class AuthService(IUserRepository users, IPasswordHasher hasher)
{
    private static string? _dummyHash;
    public async Task<UserDto> LoginAsync(LoginRequest req, CancellationToken ct = default)
    {
        var u = await users.GetByUsernameAsync(req.Username ?? "", ct);
        // Si el usuario no existe se verifica igual contra un hash de relleno: la respuesta tarda lo mismo
        // y no permite adivinar qué usuarios existen midiendo el tiempo (enumeración de cuentas).
        var ok = hasher.Verify(u?.PasswordHash ?? (_dummyHash ??= hasher.Hash(Guid.NewGuid().ToString())), req.Password ?? "");
        // Mensaje genérico: no revela qué credencial falló (FR-AUT-001)
        if (u is null || !ok) throw new UnauthorizedException("Credenciales inválidas.");
        return new UserDto(u.Id, u.DisplayName, u.Role);
    }
}

public class CatalogService(IItemRepository items)
{
    public Task<IReadOnlyList<string>> CategoriesAsync(CancellationToken ct = default) => items.ListCategoriesAsync(ct);
    public async Task<PageDto<ItemDto>> SearchAsync(string? search, string? category, int? page = null, int? pageSize = null, CancellationToken ct = default)
    {
        var (p, size) = Paging.Normalize(page, pageSize);
        return Paging.Map(await items.SearchAsync(search, category, p, size, ct),
            x => new ItemDto(x.Item.Id, x.Item.AssetCode, x.Item.Name, x.Item.Category, x.Available));
    }

    public async Task<ItemDetailDto> GetAsync(int id, CancellationToken ct = default)
    {
        var x = await items.GetWithAvailabilityAsync(id, ct) ?? throw new NotFoundException("Equipo no encontrado.");
        return new ItemDetailDto(x.Item.Id, x.Item.AssetCode, x.Item.Name, x.Item.Category, x.Item.Description, x.Available);
    }
}

public class ReservationService(IItemRepository items, IReservationRepository reservations, IUnitOfWork uow, TimeProvider clock)
{
    public async Task<ReservationResult> ReserveAsync(Actor a, int itemId, CancellationToken ct = default)
    {
        RequireBorrower(a);
        var item = await items.GetByIdAsync(itemId, ct) ?? throw new NotFoundException("Equipo no encontrado.");
        if (item.InMaintenance) throw new ConflictException("El equipo está en mantenimiento y no se puede reservar.");   // coherente con lo que muestra el catálogo
        if (await reservations.HasActiveForItemAsync(itemId, ct)) throw new ConflictException("El equipo no está disponible.");
        var r = Reservation.Create(itemId, a.Id, clock.GetUtcNow().UtcDateTime);
        await reservations.AddAsync(r, ct);
        await uow.SaveChangesAsync(ct);   // si otro ganó la carrera, el índice único → ConflictException (BR-RES-002)
        return new ReservationResult(r.Id, r.Status.ToString());
    }

    public async Task<PageDto<ReservationDto>> ListAsync(Actor a, Status? status, int? page = null, int? pageSize = null, CancellationToken ct = default)
    {
        int? owner = a.Role is Roles.Student or Roles.Faculty ? a.Id : null;       // estudiantes: solo las propias (BR-AUT-002)
        var (p, size) = Paging.Normalize(page, pageSize);
        return Paging.Map(await reservations.ListPagedAsync(owner, status, p, size, ct), r => ToDto(r));
    }

    public async Task<ReservationDetailDto> GetAsync(Actor a, int id, CancellationToken ct = default)
    {
        var r = await Load(a, id, ct);
        return new ReservationDetailDto(r.Id, r.Item.Name, r.Item.AssetCode, r.Student.DisplayName, r.Status.ToString(), r.CreatedAtUtc,
            r.History.OrderBy(h => h.AtUtc).ThenBy(h => h.Id).Select(h => new HistoryDto(h.Status.ToString(), h.AtUtc, h.Actor.DisplayName)).ToList());
    }

    public Task<ReservationResult> CancelAsync(Actor a, int id, CancellationToken ct = default) { RequireBorrower(a); return Apply(a, id, (r, now) => r.Cancel(a.Id, now), ct); }
    public Task<ReservationResult> PickupAsync(Actor a, int id, CancellationToken ct = default) { RequireStaff(a); return Apply(a, id, (r, now) => r.Pickup(a.Id, now), ct); }
    public Task<ReservationResult> ReturnAsync(Actor a, int id, CancellationToken ct = default) { RequireStaff(a); return Apply(a, id, (r, now) => r.Return(a.Id, now), ct); }

    private async Task<ReservationResult> Apply(Actor a, int id, Action<Reservation, DateTime> transition, CancellationToken ct)
    {
        var r = await Load(a, id, ct);
        transition(r, clock.GetUtcNow().UtcDateTime);   // el dominio decide si la transición es legal
        await uow.SaveChangesAsync(ct);                  // estado + historial juntos (BR-RES-004)
        return new ReservationResult(r.Id, r.Status.ToString());
    }

    private async Task<Reservation> Load(Actor a, int id, CancellationToken ct)
    {
        var r = await reservations.GetDetailedAsync(id, ct);
        // 404 también para reservas ajenas: no se filtra su existencia (NFR-SEC-001)
        if (r is null || ((a.Role is Roles.Student or Roles.Faculty) && r.StudentId != a.Id)) throw new NotFoundException("Reserva no encontrada.");
        return r;
    }

    private static void Require(Actor a, string role) { if (a.Role != role) throw new ForbiddenException("No tienes permiso para esta acción."); }
    private static void RequireStaff(Actor a) { if (a.Role is not (Roles.Staff or Roles.Admin)) throw new ForbiddenException("No tienes permiso para esta acción."); }
    private static void RequireBorrower(Actor a) { if (a.Role is not (Roles.Student or Roles.Faculty)) throw new ForbiddenException("Solo estudiantes y profesores pueden solicitar equipos."); }
    private static ReservationDto ToDto(Reservation r) => new(r.Id, r.Item.Name, r.Item.AssetCode, r.Student.DisplayName, r.Status.ToString(), r.CreatedAtUtc);
}

public class InventoryService(IItemRepository items, IReservationRepository reservations, IUserRepository users, IUnitOfWork uow)
{
    public async Task<PageDto<InventoryItemDto>> ListAsync(Actor actor, int? page = null, int? pageSize = null, CancellationToken ct = default)
    {
        RequireStaff(actor);
        var (p, size) = Paging.Normalize(page, pageSize);
        return Paging.Map(await items.ListPagedAsync(p, size, ct), x => ToDto(x.Item, x.Available));   // disponibilidad calculada en la misma consulta
    }

    public async Task<InventoryItemDto> CreateAsync(Actor actor, ItemWriteRequest request, CancellationToken ct = default)
    {
        RequireStaff(actor); Validate(request);
        var code = request.AssetCode.Trim().ToUpperInvariant();
        if (await items.AssetCodeExistsAsync(code, null, ct)) throw new ConflictException("Ya existe un equipo con ese código de inventario.");
        var item = new Item(); Apply(item, request); item.AssetCode = code;
        await items.AddAsync(item, ct); await uow.SaveChangesAsync(ct);
        return ToDto(item, !item.InMaintenance);
    }

    public async Task<InventoryItemDto> UpdateAsync(Actor actor, int id, ItemWriteRequest request, CancellationToken ct = default)
    {
        RequireStaff(actor); Validate(request);
        var item = await items.GetByIdAsync(id, ct) ?? throw new NotFoundException("Equipo no encontrado.");
        var code = request.AssetCode.Trim().ToUpperInvariant();
        if (await items.AssetCodeExistsAsync(code, id, ct)) throw new ConflictException("Ya existe un equipo con ese código de inventario.");
        Apply(item, request); item.AssetCode = code;
        await uow.SaveChangesAsync(ct);
        return ToDto(item, !item.InMaintenance && !await reservations.HasActiveForItemAsync(id, ct));
    }

    public async Task DeleteAsync(Actor actor, int id, CancellationToken ct = default)
    {
        RequireStaff(actor);
        var item = await items.GetByIdAsync(id, ct) ?? throw new NotFoundException("Equipo no encontrado.");
        if (await items.HasReservationsAsync(id, ct)) throw new ConflictException("Este equipo tiene historial de préstamos. No se puede eliminar; márcalo para mantenimiento o consérvalo en el inventario.");
        items.Remove(item); await uow.SaveChangesAsync(ct);
    }

    public async Task<DashboardDto> DashboardAsync(Actor actor, CancellationToken ct = default)
    {
        RequireStaff(actor);
        var all = await items.ListAllAsync(ct);
        var rs = await reservations.ListAsync(null, null, ct);
        return new DashboardDto(all.Count, all.Count(i => !i.InMaintenance && !rs.Any(r => r.ItemId == i.Id && (r.Status == Status.Reserved || r.Status == Status.CheckedOut))),
            rs.Count(r => r.Status == Status.CheckedOut), rs.Count(r => r.Status == Status.Reserved), all.Count(i => i.InMaintenance), await users.CountAsync(ct));
    }

    private static void Validate(ItemWriteRequest r)
    {
        if (string.IsNullOrWhiteSpace(r.AssetCode) || string.IsNullOrWhiteSpace(r.Name) || string.IsNullOrWhiteSpace(r.Category))
            throw new ValidationException("Código, nombre y categoría son obligatorios.");
        if (r.AssetCode.Length > 40 || r.Name.Length > 120 || r.Category.Length > 60 || r.SerialNumber?.Length > 100)
            throw new ValidationException("Uno o más campos exceden la longitud permitida.");
        if (r.Condition is not ("New" or "Good" or "Fair" or "Damaged")) throw new ValidationException("La condición no es válida.");
    }
    private static void Apply(Item i, ItemWriteRequest r)
    {
        i.Name=r.Name.Trim(); i.Category=r.Category.Trim(); i.Description=r.Description?.Trim() ?? "";
        i.Brand=r.Brand?.Trim() ?? ""; i.Model=r.Model?.Trim() ?? ""; i.SerialNumber=r.SerialNumber?.Trim() ?? "";
        i.Location=string.IsNullOrWhiteSpace(r.Location)?"Mostrador de Préstamos del Campus":r.Location.Trim();
        i.Condition=r.Condition; i.InMaintenance=r.InMaintenance || r.Condition=="Damaged";
    }
    private static InventoryItemDto ToDto(Item i, bool available) => new(i.Id,i.AssetCode,i.Name,i.Category,i.Description,i.Brand,i.Model,i.SerialNumber,i.Location,i.Condition,i.InMaintenance,available);
    private static void RequireStaff(Actor a) { if (a.Role is not (Roles.Staff or Roles.Admin)) throw new ForbiddenException("Solo el personal autorizado puede administrar el inventario."); }
}

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection s)
    {
        s.AddSingleton(TimeProvider.System);
        s.AddScoped<AuthService>(); s.AddScoped<CatalogService>(); s.AddScoped<ReservationService>(); s.AddScoped<InventoryService>();
        return s;
    }
}
