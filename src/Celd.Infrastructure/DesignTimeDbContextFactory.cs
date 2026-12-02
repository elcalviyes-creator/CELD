using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
namespace Celd.Infrastructure;

/// <summary>
/// Lo usa solo la herramienta dotnet ef para generar migraciones de PostgreSQL.
/// La cadena de conexión no necesita ser real para "migrations add"; para "database update" se toma de CELD_DESIGN_CONNECTION.
/// </summary>
public class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<CeldDbContext>
{
    public CeldDbContext CreateDbContext(string[] args)
    {
        var cs = Environment.GetEnvironmentVariable("CELD_DESIGN_CONNECTION") ?? "Host=localhost;Database=celd;Username=celd";
        return new CeldDbContext(new DbContextOptionsBuilder<CeldDbContext>().UseNpgsql(cs).Options);
    }
}
