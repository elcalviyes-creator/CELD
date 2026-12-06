using Microsoft.EntityFrameworkCore;
namespace Celd.Infrastructure;

/// <summary>Sesión cerrada: su identificador queda revocado hasta que la cookie habría vencido.</summary>
public class RevokedSession
{
    public string Sid { get; set; } = "";
    public DateTime ExpiresAtUtc { get; set; }
}

/// <summary>
/// FR-AUT-002 / AC-02: una sesión terminada no puede volver a usarse aunque alguien conserve la cookie.
/// La cookie de ASP.NET Core es autocontenida; por eso el cierre de sesión se registra en la base y se consulta en cada petición.
/// </summary>
public class SessionRevocationStore(CeldDbContext db)
{
    public async Task RevokeAsync(string sid, DateTime expiresAtUtc, CancellationToken ct = default)
    {
        if (await db.RevokedSessions.AnyAsync(r => r.Sid == sid, ct)) return;
        db.RevokedSessions.Add(new RevokedSession { Sid = sid, ExpiresAtUtc = expiresAtUtc });
        await db.RevokedSessions.Where(r => r.ExpiresAtUtc < DateTime.UtcNow).ExecuteDeleteAsync(ct);   // limpieza de las vencidas
        await db.SaveChangesAsync(ct);
    }

    public Task<bool> IsRevokedAsync(string sid, CancellationToken ct = default) =>
        db.RevokedSessions.AsNoTracking().AnyAsync(r => r.Sid == sid, ct);
}
