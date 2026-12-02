using Celd.Application;
using Celd.Domain;
using Celd.Infrastructure;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;
namespace Celd.Tests;

/// <summary>La paginación se resuelve en la base de datos: páginas completas, sin repetir ni omitir filas.</summary>
public class PaginationTests : IDisposable
{
    private readonly SqliteConnection _conn = new("Data Source=:memory:");
    private static readonly DateTime Now = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    public PaginationTests()
    {
        _conn.Open();
        using var db = Ctx(); db.Database.EnsureCreated();
        db.Users.Add(new User { Username = "a", DisplayName = "A" });
        for (var i = 1; i <= 25; i++) db.Items.Add(new Item { AssetCode = $"X-{i:00}", Name = $"Equipo {i:00}", Category = "C" });
        db.SaveChanges();
        for (var itemId = 1; itemId <= 12; itemId++) db.Reservations.Add(Reservation.Create(itemId, 1, Now));
        db.SaveChanges();
    }
    private CeldDbContext Ctx() => new(new DbContextOptionsBuilder<CeldDbContext>().UseSqlite(_conn).Options);

    [Fact] public async Task Catalogo_pagina_sin_repetir_ni_omitir_equipos()
    {
        using var db = Ctx(); var repo = new ItemRepository(db);
        var p1 = await repo.SearchAsync(null, null, 1, 10);
        var p2 = await repo.SearchAsync(null, null, 2, 10);
        var p3 = await repo.SearchAsync(null, null, 3, 10);

        Assert.Equal(25, p1.TotalCount);
        Assert.Equal(new[] { 10, 10, 5 }, new[] { p1.Items.Count, p2.Items.Count, p3.Items.Count });
        var ids = p1.Items.Concat(p2.Items).Concat(p3.Items).Select(x => x.Item.Id).ToList();
        Assert.Equal(25, ids.Distinct().Count());
    }

    [Fact] public async Task Catalogo_el_total_refleja_el_filtro_de_busqueda()
    {
        using var db = Ctx(); var repo = new ItemRepository(db);
        var page = await repo.SearchAsync("Equipo 1", null, 1, 4);   // Equipo 10..19
        Assert.Equal(10, page.TotalCount);
        Assert.Equal(4, page.Items.Count);
    }

    [Fact] public async Task Catalogo_calcula_disponibilidad_dentro_de_la_pagina()
    {
        using var db = Ctx(); var repo = new ItemRepository(db);
        var page = await repo.SearchAsync(null, null, 1, 25);
        Assert.Equal(12, page.Items.Count(x => !x.Available));   // los 12 con reserva activa
        Assert.Equal(13, page.Items.Count(x => x.Available));
    }

    [Fact] public async Task Inventario_pagina_igual_que_el_catalogo()
    {
        using var db = Ctx(); var repo = new ItemRepository(db);
        var last = await repo.ListPagedAsync(3, 10);
        Assert.Equal(25, last.TotalCount);
        Assert.Equal(5, last.Items.Count);
    }

    [Fact] public async Task Reservas_pagina_filtra_por_dueno_y_ordena_de_la_mas_nueva_a_la_mas_vieja()
    {
        using var db = Ctx(); var repo = new ReservationRepository(db);
        var p3 = await repo.ListPagedAsync(1, null, 3, 5);
        Assert.Equal(12, p3.TotalCount);
        Assert.Equal(2, p3.Items.Count);

        var p1 = await repo.ListPagedAsync(1, null, 1, 5);
        Assert.True(p1.Items[0].Id > p1.Items[^1].Id);

        var otro = await repo.ListPagedAsync(999, null, 1, 5);
        Assert.Equal(0, otro.TotalCount);
    }

    [Theory]
    [InlineData(null, null, 1, 10)]
    [InlineData(0, -5, 1, 1)]
    [InlineData(3, 1000, 3, Paging.MaxPageSize)]
    public void Normalize_aplica_valores_por_defecto_y_limites(int? page, int? size, int expectedPage, int expectedSize)
        => Assert.Equal((expectedPage, expectedSize), Paging.Normalize(page, size));

    [Fact] public void Map_calcula_el_total_de_paginas()
    {
        var p = new PagedResult<int>([1, 2, 3], 1, 3, 7);
        Assert.Equal(3, Paging.Map(p, x => x).TotalPages);
        Assert.Equal(0, Paging.Map(new PagedResult<int>([], 1, 10, 0), x => x).TotalPages);
    }

    public void Dispose() => _conn.Dispose();
}
