using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Services.Implementatios;
using Xunit;

namespace Fiora.Consumption.Tests;

public sealed class ReplenishmentTests
{
    private sealed class Factory : IDbContextFactory<AppDbContext>
    {
        private readonly DbContextOptions<AppDbContext> options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        public AppDbContext CreateDbContext() => new(options);
    }

    [Fact]
    public async Task DefaultStockDeterminesDemandEvenAtZeroAndOnlyUsableSourceLotsAreAllocated()
    {
        var factory = new Factory();
        var today = Fiora.Services.Import.ReportCalendar.Today(TimeProvider.System);
        await using var db = factory.CreateDbContext();
        var ward = new Location { Code = "997" };
        var other = new Location { Code = "998" };
        var hub = new Location { Code = "1059" };
        db.AddRange(ward, other, hub);
        await db.SaveChangesAsync();
        Item Product(string code, Location? site)
        {
            var product = new Item { Code = code, Unit = "UN", Name = code, ItemType = ItemType.Material,
                CatalogSettings = site == null ? null : new() { DefaultLocationId = site.Id } };
            db.Add(product);
            return product;
        }
        var item = Product("0001", ward);
        var direct = Product("0002", ward);
        var idle = Product("0003", ward);
        var elsewhere = Product("0004", other);
        var unknown = Product("0005", null);
        var high = Product("0006", ward);
        high.ItemType = ItemType.Controlled;
        await db.SaveChangesAsync();
        db.Add(new StockExportRule { ItemId = direct.Id, DirectTo997 = true });
        void Lot(Item p, Location site, string batch, int days, decimal amount)
        {
            db.Add(new StockBalance { Item = p, Location = site, Batch = new() { Item = p, BatchNumber = batch,
                Validity = today.AddDays(days).ToDateTime(TimeOnly.MinValue,DateTimeKind.Utc) },
                Quantity = amount, UpdatedAt = DateTime.UtcNow });
        }
        Lot(item, hub, "A", 0, 1.5m);
        Lot(item, hub, "B", 15, 2);
        Lot(item, hub, "C", -1, 100);
        Lot(item, other, "X", 12, 200);
        Lot(unknown, ward, "S", 30, 10);
        Lot(elsewhere, other, "Longo", 10, 1);
        Lot(elsewhere, hub, "Curto", 5, 2);
        foreach (var p in new[] { item, direct, elsewhere, idle, high })
        {
            db.Add(new DailyConsumption { Item = p, Date = today, Quantity = p == idle ? 0 : 5 });
            db.Add(new MonthlyConsumption { Item = p, Year = today.Year, Month = today.Month, ReportUnit = "UN" });
        }
        db.Add(new LocationStockCheck { ItemId = item.Id, StockCode = "997", Day = today, Book = 3, Counted = 1 });
        await db.SaveChangesAsync();

        var service = new ReplenishmentService(factory, TimeProvider.System);
        var rows = (await service.ReadAsync("997", default)).Items;
        Assert.DoesNotContain(rows, r => r.Code == unknown.Code || r.Code == elsewhere.Code);
        var first = Assert.Single(rows, r => r.Code == "0001");
        Assert.Equal(0m, first.Usable);
        Assert.Equal(5m, first.Need);
        Assert.Equal(3.5m, first.Suggested);
        Assert.Equal(new[] { "A", "B" }, first.TransferLots.Select(l => l.Batch));
        Assert.Contains(first.Warnings, w => w.Kind == "VALIDADE" && w.Stock == "1059");
        Assert.Contains(first.Warnings, w => w.Kind == "ACURÁCIA BAIXA" && w.Stock == "997");
        Assert.Contains(first.Warnings, w => w.Kind == "LOCAL" && w.Stock == "998");
        Assert.All(rows.Where(r => r.Code != item.Code), r => Assert.Null(r.Suggested));
        var weekly = (await service.ReadAsync("1059", default)).Items;
        Assert.Equal(31.5m, Assert.Single(weekly, r => r.Code == item.Code).Need);
        var otherRow = Assert.Single((await service.ReadAsync("998", default)).Items);
        Assert.Contains(otherRow.Warnings, w => w.Kind == "FEFO");
        Assert.Equal("Longo", otherRow.DispenseFirst!.Batch);
        item.CatalogSettings!.DefaultLocationId = other.Id;
        await db.SaveChangesAsync();
        Assert.DoesNotContain((await service.ReadAsync("997", default)).Items, r => r.Id == item.Id);
        Assert.Contains((await service.ReadAsync("998", default)).Items, r => r.Id == item.Id && r.Daily == 5);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.ReadAsync("996", default));
    }
}
