using Celd.Domain;
using Celd.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Xunit;
namespace Celd.Tests;

/// <summary>ADR-008: el esquema se crea con migraciones de EF Core y las bases antiguas (EnsureCreated) se adoptan.</summary>
public class MigrationTests
{
    private static CeldDbContext NuevaBase(out string cs)
    {
        var baseCs = Environment.GetEnvironmentVariable("CELD_TEST_POSTGRES")!;
        cs = new NpgsqlConnectionStringBuilder(baseCs) { Database = $"celd_mig_{Guid.NewGuid():N}" }.ConnectionString;
        return new CeldDbContext(new DbContextOptionsBuilder<CeldDbContext>().UseNpgsql(cs).Options);
    }

    [Fact] public void El_modelo_no_tiene_cambios_sin_migracion()
    {
        // Si alguien cambia las entidades y olvida "dotnet ef migrations add", esta prueba falla.
        using var db = new CeldDbContext(new DbContextOptionsBuilder<CeldDbContext>().UseNpgsql("Host=localhost;Database=x").Options);
        Assert.False(db.Database.HasPendingModelChanges());
    }

    [PostgresFact] public void Una_base_nueva_se_crea_con_todas_las_migraciones()
    {
        using var db = NuevaBase(out _);
        try
        {
            DependencyInjection.PrepareSchema(db);
            Assert.Equal(db.Database.GetMigrations(), db.Database.GetAppliedMigrations());
            Assert.Empty(db.Database.GetPendingMigrations());
        }
        finally { db.Database.EnsureDeleted(); }
    }

    [PostgresFact] public void Una_base_creada_con_EnsureCreated_se_adopta_sin_perder_datos()
    {
        using var db = NuevaBase(out _);
        try
        {
            // Simula la base de Render: el esquema de Inicial, con datos, pero sin historial de migraciones
            db.GetService<IMigrator>().Migrate(DependencyInjection.InitialMigrationId);
            db.Database.ExecuteSqlRaw("DROP TABLE \"__EFMigrationsHistory\"");
            db.Items.Add(new Item { AssetCode = "LAP-900", Name = "Laptop de prueba", Category = "Computadora" });
            db.SaveChanges();

            DependencyInjection.PrepareSchema(db);
            DependencyInjection.PrepareSchema(db);   // idempotente: el segundo arranque no hace nada

            Assert.Equal(db.Database.GetMigrations(), db.Database.GetAppliedMigrations());
            Assert.Equal(1, db.Items.Count(i => i.AssetCode == "LAP-900"));
            Assert.False(db.DataProtectionKeys.Any());   // la tabla nueva existe (y está vacía)
        }
        finally { db.Database.EnsureDeleted(); }
    }
}
