using Celd.Application;
using Celd.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
namespace Celd.Infrastructure;

public class IdentityPasswordHasher : IPasswordHasher
{
    private readonly PasswordHasher<object> _h = new();
    public string Hash(string password) => _h.HashPassword(new object(), password);
    public bool Verify(string hash, string password) => _h.VerifyHashedPassword(new object(), hash, password) != PasswordVerificationResult.Failed;
}

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection s, IConfiguration cfg)
    {
        // PostgreSQL en todos los entornos (ver docs/adr/ADR-001-postgresql.md). La cadena de conexión
        // nunca va en el código: llega por ConnectionStrings__Default o DATABASE_URL (variables de entorno).
        var connection = ResolveConnectionString(cfg);
        s.AddDbContext<CeldDbContext>(o => o.UseNpgsql(connection, pg => pg.EnableRetryOnFailure(3)));
        s.AddScoped<IUnitOfWork, EfUnitOfWork>();
        s.AddScoped<IItemRepository, ItemRepository>();
        s.AddScoped<IReservationRepository, ReservationRepository>();
        s.AddScoped<IUserRepository, UserRepository>();
        s.AddScoped<SessionRevocationStore>();
        s.AddSingleton<IPasswordHasher, IdentityPasswordHasher>();
        return s;
    }

    /// <summary>
    /// Acepta una cadena de Npgsql ("Host=...;Database=...") o una URL postgres://usuario:clave@host:puerto/base,
    /// que es el formato que entregan Render y otros proveedores en DATABASE_URL.
    /// </summary>
    public static string ResolveConnectionString(IConfiguration cfg)
    {
        var raw = cfg.GetConnectionString("Default");
        if (string.IsNullOrWhiteSpace(raw)) raw = cfg["DATABASE_URL"];
        if (string.IsNullOrWhiteSpace(raw))
            throw new InvalidOperationException(
                "Falta la cadena de conexión de PostgreSQL. Define ConnectionStrings__Default o DATABASE_URL (ver DESPLIEGUE.md).");
        if (!raw.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase) && !raw.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase))
            return raw;

        var uri = new Uri(raw);
        var credenciales = uri.UserInfo.Split(':', 2);
        var b = new NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = uri.IsDefaultPort || uri.Port <= 0 ? 5432 : uri.Port,
            Database = uri.AbsolutePath.TrimStart('/'),
            Username = Uri.UnescapeDataString(credenciales[0]),
            Password = credenciales.Length > 1 ? Uri.UnescapeDataString(credenciales[1]) : null,
        };
        var sslmode = System.Web.HttpUtility.ParseQueryString(uri.Query)["sslmode"];
        if (sslmode is not null && Enum.TryParse<SslMode>(sslmode.Replace("-", ""), true, out var modo)) b.SslMode = modo;
        return b.ConnectionString;
    }

    /// <summary>Id de la primera migración: es el esquema que ya tenían las bases creadas con EnsureCreated.</summary>
    public const string InitialMigrationId = "20261207001835_Inicial";

    /// <summary>
    /// El esquema se maneja con migraciones de EF Core (ver docs/adr/ADR-008-migraciones-ef.md).
    /// Una base creada antes con EnsureCreated (como la de Render) ya tiene las tablas de la migración Inicial pero no
    /// tiene historial; se "adopta": se registra Inicial como aplicada y Migrate() aplica solo las migraciones posteriores.
    /// </summary>
    public static void PrepareSchema(CeldDbContext db)
    {
        if (db.Database.IsNpgsql() && db.GetService<IRelationalDatabaseCreator>().Exists() && TableExists(db, "Items") && !db.Database.GetAppliedMigrations().Any())
        {
            // RevokedSessions se agregó a mano en la versión anterior; si faltara, se crea igual que en Inicial.
            db.Database.ExecuteSqlRaw("CREATE TABLE IF NOT EXISTS \"RevokedSessions\" (\"Sid\" text NOT NULL, \"ExpiresAtUtc\" timestamp with time zone NOT NULL, CONSTRAINT \"PK_RevokedSessions\" PRIMARY KEY (\"Sid\"))");
            db.Database.ExecuteSqlRaw("CREATE TABLE IF NOT EXISTS \"__EFMigrationsHistory\" (\"MigrationId\" character varying(150) NOT NULL, \"ProductVersion\" character varying(32) NOT NULL, CONSTRAINT \"PK___EFMigrationsHistory\" PRIMARY KEY (\"MigrationId\"))");
            db.Database.ExecuteSqlRaw("INSERT INTO \"__EFMigrationsHistory\" (\"MigrationId\", \"ProductVersion\") VALUES ({0}, {1}) ON CONFLICT DO NOTHING", InitialMigrationId, "8.0.11");
            Console.WriteLine($"[migraciones] Base existente adoptada: {InitialMigrationId} registrada como aplicada.");
        }
        db.Database.Migrate();
    }

    private static bool TableExists(CeldDbContext db, string table) =>
        db.Database.SqlQueryRaw<bool>("SELECT to_regclass({0}) IS NOT NULL AS \"Value\"", $"public.\"{table}\"").AsEnumerable().First();

    private static readonly string[] DemoUsers = ["alice", "bob", "prof", "sam"];

    public static void SeedDatabase(this IServiceProvider sp, IConfiguration cfg, bool requirePassword = false)
    {
        using var scope = sp.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CeldDbContext>();
        PrepareSchema(db);
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();
        if (db.Items.Any())
        {
            // Base ya inicializada: Seed__Password sigue siendo la fuente de verdad de las cuentas demo.
            // Así se puede rotar la contraseña (por ejemplo, si se filtró) cambiando la variable y reiniciando.
            var nueva = cfg["Seed:Password"];
            if (string.IsNullOrWhiteSpace(nueva)) return;
            var demo = db.Users.Where(u => DemoUsers.Contains(u.Username)).ToList();
            foreach (var u in demo.Where(u => !hasher.Verify(u.PasswordHash, nueva))) u.PasswordHash = hasher.Hash(nueva);
            db.SaveChanges();
            return;
        }
        // La contraseña NO va en el código (DR-002 / sección 2.3). En producción es obligatoria: no se imprime en los logs.
        var pwd = cfg["Seed:Password"];
        if (string.IsNullOrWhiteSpace(pwd))
        {
            if (requirePassword)
                throw new InvalidOperationException("Falta Seed__Password para crear las cuentas iniciales en producción (ver DESPLIEGUE.md).");
            pwd = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(9));
            Console.WriteLine($"[seed] Contraseña generada para las cuentas de demostración (solo desarrollo): {pwd}");
        }
        User U(string user, string name, string role) => new() { Username = user, DisplayName = name, Role = role, PasswordHash = hasher.Hash(pwd) };
        db.Users.AddRange(U("alice", "Alice (Estudiante)", Roles.Student), U("bob", "Bob (Estudiante)", Roles.Student), U("prof", "Profesor Rivera", Roles.Faculty), U("sam", "Sam (Personal)", Roles.Staff));
        db.Items.AddRange(
            new Item { AssetCode = "LAP-001", Name = "Laptop Dell 14", Category = "Computadora", Description = "Laptop para trabajos de clase." },
            new Item { AssetCode = "LAP-002", Name = "Laptop Lenovo 15", Category = "Computadora", Description = "Laptop con 16 GB RAM." },
            new Item { AssetCode = "CAM-001", Name = "Cámara Canon", Category = "Cámara", Description = "Cámara DSLR con trípode." },
            new Item { AssetCode = "PRJ-001", Name = "Proyector Epson", Category = "Proyector", Description = "Proyector HDMI portátil." },
            new Item { AssetCode = "MIC-001", Name = "Micrófono USB", Category = "Audio", Description = "Micrófono para grabaciones." },
            new Item { AssetCode = "ARD-001", Name = "Kit Arduino", Category = "Electrónica", Description = "Kit con sensores y cables." },
            new Item { AssetCode = "TAB-001", Name = "Tablet Samsung Galaxy Tab", Category = "Tablet", Brand = "Samsung", Model = "Galaxy Tab", Description = "Tablet para uso académico." },
            new Item { AssetCode = "CAL-001", Name = "Calculadora gráfica TI", Category = "Calculadora", Brand = "Texas Instruments", Description = "Calculadora gráfica." },
            new Item { AssetCode = "KEY-001", Name = "Teclado inalámbrico", Category = "Accesorio", Description = "Teclado USB inalámbrico." },
            new Item { AssetCode = "CHG-001", Name = "Cargador USB-C", Category = "Accesorio", Description = "Cargador universal USB-C." });
        // Más equipos de demostración (varias unidades por tipo) para poder mostrar la paginación
        var extra = new (string Pre, string Nombre, string Cat, string Marca, string Modelo, string Desc, int Ini, int Cant)[]
        {
            ("LAP", "Laptop Dell 14", "Computadora", "Dell", "Latitude 5440", "Laptop para trabajos de clase.", 3, 5),
            ("LNV", "Laptop Lenovo 15", "Computadora", "Lenovo", "ThinkPad E15", "Laptop con 16 GB de RAM.", 1, 4),
            ("MAC", "Laptop MacBook Air", "Computadora", "Apple", "MacBook Air M2", "Laptop ligera para edición y programación.", 1, 3),
            ("TAB", "Tablet Samsung Galaxy Tab", "Tablet", "Samsung", "Galaxy Tab A8", "Tablet para uso académico.", 2, 4),
            ("IPD", "iPad 10.ª generación", "Tablet", "Apple", "iPad 10", "Tablet con lápiz compatible.", 1, 3),
            ("CAM", "Cámara Canon DSLR", "Cámara", "Canon", "EOS T7", "Cámara DSLR con lente de 18-55 mm.", 2, 3),
            ("GPR", "Cámara de acción GoPro", "Cámara", "GoPro", "Hero 11", "Cámara de acción con estuche.", 1, 3),
            ("TRI", "Trípode profesional", "Accesorio", "Manfrotto", "Compact", "Trípode ajustable para cámara.", 1, 4),
            ("PRJ", "Proyector Epson", "Proyector", "Epson", "PowerLite", "Proyector HDMI portátil.", 2, 3),
            ("MIC", "Micrófono USB", "Audio", "Blue", "Yeti", "Micrófono para grabaciones y podcasts.", 2, 4),
            ("BOC", "Bocina Bluetooth", "Audio", "JBL", "Flip 6", "Bocina portátil resistente al agua.", 1, 3),
            ("AUD", "Audífonos con micrófono", "Audio", "Logitech", "H390", "Audífonos USB para videollamadas.", 1, 4),
            ("ARD", "Kit Arduino Uno", "Electrónica", "Arduino", "Uno R3", "Kit con sensores y cables.", 2, 5),
            ("RPI", "Raspberry Pi 4", "Electrónica", "Raspberry Pi", "4B", "Computadora de placa única con fuente.", 1, 4),
            ("MUL", "Multímetro digital", "Electrónica", "Fluke", "101", "Multímetro de bolsillo.", 1, 3),
            ("CAL", "Calculadora gráfica TI", "Calculadora", "Texas Instruments", "TI-84 Plus", "Calculadora gráfica.", 2, 5),
            ("KEY", "Teclado inalámbrico", "Accesorio", "Logitech", "K380", "Teclado Bluetooth compacto.", 2, 3),
            ("MOU", "Mouse inalámbrico", "Accesorio", "Logitech", "M185", "Mouse USB inalámbrico.", 1, 4),
            ("CHG", "Cargador USB-C", "Accesorio", "Anker", "65W", "Cargador universal USB-C.", 2, 3),
            ("HDM", "Adaptador USB-C a HDMI", "Accesorio", "Anker", "Hub 5 en 1", "Adaptador para conectar proyectores y pantallas.", 1, 4),
        };
        var k = 0;
        foreach (var e in extra)
            for (var n = e.Ini; n < e.Ini + e.Cant; n++)
            {
                k++;
                var danado = k % 15 == 0;   // algunos equipos en mantenimiento para la demo
                db.Items.Add(new Item
                {
                    AssetCode = $"{e.Pre}-{n:000}", Name = e.Nombre, Category = e.Cat, Brand = e.Marca, Model = e.Modelo, Description = e.Desc,
                    SerialNumber = $"SN-{e.Pre}{n:000}",
                    Condition = danado ? "Damaged" : k % 7 == 0 ? "Fair" : k % 11 == 0 ? "New" : "Good",
                    InMaintenance = danado
                });
            }
        db.SaveChanges();

        // Préstamos de demostración en distintos estados (para paginar también la lista de préstamos)
        var personal = db.Users.First(u => u.Role == Roles.Staff);
        var solicitantes = db.Users.Where(u => u.Role != Roles.Staff).OrderBy(u => u.Id).ToList();
        var equipos = db.Items.Where(it => !it.InMaintenance).OrderBy(it => it.Id).ToList();
        var ahora = DateTime.UtcNow;
        for (var idx = 0; idx < equipos.Count; idx++)
        {
            var quien = solicitantes[idx % solicitantes.Count];
            var creada = ahora.AddHours(-(idx + 1) * 6);
            var r = Reservation.Create(equipos[idx].Id, quien.Id, creada);
            switch (idx % 6)
            {
                case 0: case 1: r.Pickup(personal.Id, creada.AddHours(1)); r.Return(personal.Id, creada.AddHours(3)); break;   // Devuelto
                case 2: r.Cancel(quien.Id, creada.AddMinutes(30)); break;                                                      // Cancelado
                case 3: r.Pickup(personal.Id, creada.AddHours(1)); break;                                                      // Prestado
                case 4: break;                                                                                                 // Reservado
                default: continue;                                                                                             // sin préstamo: queda disponible
            }
            db.Reservations.Add(r);
        }
        db.SaveChanges();
    }
}
