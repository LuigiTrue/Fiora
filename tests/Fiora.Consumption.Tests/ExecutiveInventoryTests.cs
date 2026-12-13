using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Fiora.Models.Purchasing;
using Fiora.Models.Analytics;
using Fiora.Domain.Entities;
using Fiora.Services.Implementatios;
using Xunit;

namespace Fiora.Consumption.Tests;

public class ExecutiveInventoryTests(ConsumptionDatabase database) : IClassFixture<ConsumptionDatabase>
{
    [PostgresFact]
    public async Task ValuesUseObservedPositionsAndLocalFiltersKeepInstitutionalConsumptionOut()
    {
        await database.ClearAsync();
        await using var db = database.CreateDbContext();
        var item = new Item { Code = "EF-101", Name = "Solução", Unit = "mL", CreatedAt = DateTime.UtcNow,
            CatalogSettings = new() { MillilitersPerPackage = 10, MaximumStock = 110 } };
        var location = new Location { Code = "999", Name = "CAF" };
        db.AddRange(item, location);
        await db.SaveChangesAsync();
        var jan = new DateOnly(2026, 1, 1);
        var feb = jan.AddMonths(1);
        foreach (var month in new[] { jan, feb })
        {
            db.Add(new InventoryPosition { Item = item, LocationId = location.Id, Month = month, Quantity = month == jan ? 100 : 50,
                CapturedAt = month.AddMonths(1).AddDays(-1).ToDateTime(new TimeOnly(19,0),DateTimeKind.Utc) });
            db.MonthlyItemPrices.Add(new() { ProductCode = item.Code, ReferenceMonth = month, ReportMonth = month,
                UnitPurchasePrice = month == jan ? 10 : 20 });
        }
        db.ItemCriticalityChanges.AddRange(
            new() { ItemId = item.Id, Version = 1, Criticality = XyzCriticality.X },
            new() { ItemId = item.Id, Version = 2, Criticality = XyzCriticality.Z });
        db.Set<PurchaseProduct>().Add(new() { ItemId = item.Id, Minimum = 55 });
        db.MonthlyConsumptions.Add(new() { Item = item, Year = 2026, Month = 2, TotalQuantity = 25, RecordedDays = 28, IsComplete = true });
        db.StockEntryImports.Add(new() { Id = Guid.NewGuid(), ReferenceMonth = feb, ImportedAt = DateTimeOffset.UtcNow, SourceFileName = "Entradas" });
        await db.SaveChangesAsync();
        var service = new ExecutiveInventory(database, new AbcConsumptionDashboard(database), TimeProvider.System);
        Assert.Equal(feb, (await service.OptionsAsync(default)).Latest);
        var panel = await service.ReadAsync(feb, 3, null, null, default);
        Assert.Null(panel.Months[0].Stock);
        Assert.Equal(100m, panel.Months[1].Stock);
        Assert.Null(panel.Months[1].Receipts);
        var last = panel.Months[^1];
        Assert.Equal(100m,last.Stock);
        Assert.Equal(0m,last.Receipts);
        Assert.Equal(50m,last.Consumption);
        Assert.Equal(.5m,last.Turnover);
        Assert.Null(last.Accuracy);
        Assert.Equal("Reposição", Assert.Single(panel.Lines).Status);
        Assert.Equal(XyzCriticality.Z, Assert.Single(panel.Lines).Criticality);
        Assert.Equal("AZ", Assert.Single(panel.Abc!.Products).MatrixGroup);
        db.ItemCriticalityChanges.Add(new() { ItemId = item.Id, Version = 3, Criticality = null });
        await db.SaveChangesAsync();
        Assert.Equal("Sem XYZ", Assert.Single((await service.ReadAsync(feb, 1, null, null, default)).Abc!.Products).MatrixGroup);
        var scoped = await service.ReadAsync(feb, 1, location.Id, null, default);
        Assert.Equal(100m,scoped.Months[0].Stock);
        Assert.Null(scoped.Months[0].Consumption);
        Assert.Null(scoped.Months[0].Turnover);
        Assert.Null(scoped.Abc);
        Assert.Null(Assert.Single(scoped.Lines).Criticality);
        Assert.Null(Assert.Single(scoped.Lines).Minimum);
    }

    [PostgresFact]
    public async Task AccuracyUsesTheCapturedBookQuantityEvenAfterRegeneratingThePurchase()
    {
        await database.ClearAsync();
        await using var db = database.CreateDbContext();
        var month = new DateOnly(2026, 2, 1);
        var at = new DateTimeOffset(2026, 2, 12, 10, 0, 0, TimeSpan.Zero);
        var request = new PurchaseRequest { Id = Guid.NewGuid(), Reference = month, Created = at };
        db.Add(request);
        foreach (var (code, physical) in new[] { ("a", 10m), ("b", 8m) })
        {
            var item = new Item { Code = code, Name = code, Unit = "UN", CreatedAt = at.UtcDateTime };
            db.Add(item);
            await db.SaveChangesAsync();
            db.Add(new PurchaseLine { RequestId = request.Id, ItemId = item.Id });
            var evidence = new BuyerEvidence { At = at, StockChecked = true, ReplaceStock = true,
                BookQuantityAtCount = 10, Lots = [new() { Location = "CAF", Batch = "L", Expiry = month.AddYears(1), Quantity = physical }] };
            db.Add(new PurchaseMemory { RequestId = request.Id, ItemId = item.Id,
                Snapshot = JsonSerializer.Serialize(new { Generated = at.AddDays(5), Evidence = evidence, Lots = Array.Empty<Lot>() }) });
        }
        await db.SaveChangesAsync();
        var service = new ExecutiveInventory(database, new AbcConsumptionDashboard(database), TimeProvider.System);
        var result = (await service.ReadAsync(month,1,null,null,default)).Months.Single();
        Assert.Equal(2, result.Counted);
        Assert.Equal(50m, result.Accuracy);
        Assert.Null(result.Stock);
    }
}
