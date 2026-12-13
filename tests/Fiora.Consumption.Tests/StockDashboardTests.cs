using Fiora.Domain.Entities;
using Fiora.Services.Implementatios;
using Xunit;

namespace Fiora.Consumption.Tests;

public sealed class StockDashboardTests(ConsumptionDatabase database) : IClassFixture<ConsumptionDatabase>
{
    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 12, 6, 16, 0, 0, TimeSpan.Zero);
    }

    [PostgresFact]
    public async Task UsesOneClosePerMonthAndKeepsCurrentLocalDemandSeparate()
    {
        var month = new DateOnly(2026, 11, 1);
        var clock = new Clock();
        var dashboard = new StockDashboard(database, clock);
        var empty = await dashboard.ReadAsync(month, default);
        Assert.Empty(empty.Rows);
        Assert.Null(empty.Risk);
        Assert.Null(empty.Turnover);
        await using var db = database.CreateDbContext();
        var site = new Location { Code = "997", Name = "Farmácia" };
        var central = new Location { Code = "1059", Name = "Central" };
        db.AddRange(site, central);
        await db.SaveChangesAsync();
        var item = new Item { Code = "00071", Name = "Item de teste", Unit = "UN", CatalogSettings = new() { DefaultLocationId = site.Id } };
        db.Add(item);
        await db.SaveChangesAsync();
        foreach (var m in new[] { month.AddMonths(-1), month })
        {
            db.Add(new InventoryPosition { Month = m, LocationId = site.Id, Item = item, Quantity = m == month ? 50 : 150,
                CapturedAt = m.AddMonths(1).AddDays(-1).ToDateTime(new TimeOnly(20, 0), DateTimeKind.Utc) });
            db.MonthlyItemPrices.Add(new() { ProductCode = item.Code, ReferenceMonth = m, ReportMonth = m, UnitPurchasePrice = 2 });
        }
        db.MonthlyConsumptions.Add(new() { Item = item, Year = 2026, Month = 11, ReportUnit = "UN",
            IsComplete = true, TotalQuantity = 100, RecordedDays = 30 });
        db.DailyConsumptions.Add(new() { Item = item, Date = month.AddDays(27), Quantity = 2 });
        foreach (var (loc, quantity) in new[] { (site, 10m), (central, 40m) })
            db.Add(new StockBalance { Item = item, Location = loc, Quantity = quantity, UpdatedAt = clock.GetUtcNow().UtcDateTime,
                Batch = new() { Item = item, BatchNumber = loc.Code, Validity = clock.GetUtcNow().AddDays(1).UtcDateTime } });
        foreach (var counted in new[] { 10, 11 })
            db.Add(new LocationStockCheck { Id = Guid.NewGuid(), ItemId = item.Id, StockCode = site.Code,
                Day = month.AddDays(counted), Unit = "UN", Book = 10, Counted = counted });
        await db.SaveChangesAsync();
        var panel = await dashboard.ReadAsync(month, default);
        Assert.Equal(1m, panel.Turnover);
        Assert.Equal(1m, Assert.Single(panel.Categories).Turns);
        Assert.Equal(50m, panel.Accuracy[^1].Percent);
        Assert.Equal(1, panel.Accuracy[^1].CheckedItems);
        Assert.Equal(1, panel.Critical);
        Assert.Equal(1, panel.Evaluable);
        Assert.Equal(5m, Assert.Single(panel.Rows, r => r.Site.StartsWith("997")).Coverage);
        Assert.Null(Assert.Single(panel.Rows, r => r.Site.StartsWith("1059")).Coverage);
        Assert.Equal(96m, panel.Risk);
        Assert.Null((await dashboard.ReadAsync(month.AddMonths(-1), default)).Turnover);
    }
}
