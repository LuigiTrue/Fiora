using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Fiora.Domain.Entities;
using Xunit;

namespace Fiora.Consumption.Tests;

public class PriceMigrationTests(ConsumptionDatabase database) : IClassFixture<ConsumptionDatabase>
{
    [PostgresFact]
    public async Task MigrationPreservesLegacyConsumptionAndCopiesMonthlyPricesIncludingNull()
    {
        // This fixture owns a randomly named test database; never the configured application database.
        await using var db = database.CreateDbContext();
        await db.Database.EnsureDeletedAsync();
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("20261124221329_EnableConsumptionCsvPersistence");
        var item = new Item { Code = "migration-test", Name = "Preserved item", Unit = "UN", CreatedAt = DateTime.UtcNow };
        db.Items.Add(item);
        await db.SaveChangesAsync();
        // Insert against the historical schema, which predates report-unit provenance.
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO monthly_consumptions
                ("ItemId","Year","Month","TotalQuantity","AverageDailyConsumption","RecordedDays","IsComplete","UnitPurchasePrice")
            VALUES ({item.Id},2026,8,31,1,31,true,1.234567), ({item.Id},2026,9,-30,-1,30,true,NULL)
            """);
        db.DailyConsumptions.Add(new() { ItemId = item.Id, Date = new(2026, 8, 1), Quantity = 1 });
        await db.SaveChangesAsync();
        await migrator.MigrateAsync();
        Assert.False(db.Database.HasPendingModelChanges());
        var prices = await db.MonthlyItemPrices.OrderBy(p => p.ReferenceMonth).ToArrayAsync();
        Assert.Equal(2, prices.Length);
        Assert.Equal(1.234567m, prices[0].UnitPurchasePrice);
        Assert.Null(prices[1].UnitPurchasePrice);
        Assert.All(prices, p => { Assert.Null(p.ReportUnit); Assert.Null(p.ReportMonth); });
        Assert.All(prices, p => Assert.Equal(item.Code, p.ProductCode));
        Assert.Single(await db.Items.ToArrayAsync());
        Assert.Single(await db.DailyConsumptions.ToArrayAsync());
        Assert.Equal(2, await db.MonthlyConsumptions.CountAsync());
        Assert.Empty(await db.FinancialImports.ToArrayAsync());
        await migrator.MigrateAsync("20261124221329_EnableConsumptionCsvPersistence");
        Assert.Equal(1.234567m, await db.MonthlyConsumptions.Where(m => m.Month == 8).Select(m => m.UnitPurchasePrice).SingleAsync());
        Assert.Single(await db.DailyConsumptions.AsNoTracking().ToArrayAsync());
    }
}
