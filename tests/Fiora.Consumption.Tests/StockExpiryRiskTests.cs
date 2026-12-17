using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Services.Implementatios;
using Xunit;

namespace Fiora.Consumption.Tests;

public class StockExpiryRiskTests(ConsumptionDatabase database) : IClassFixture<ConsumptionDatabase>
{
    // Às 02h UTC ainda é 29/11 em Brasília.
    private static readonly FixedClock Clock = new(new DateTimeOffset(2026, 11, 30, 2, 0, 0, TimeSpan.Zero));
    private static readonly DateOnly Today = new(2026, 11, 29);

    [PostgresFact]
    public async Task StockWithoutConsumptionIsVisibleEvenWithoutAnyImportedMonth()
    {
        await database.ClearAsync();
        await using var db = database.CreateDbContext();
        var item = Product("8000");
        var lot = Lot(item, "A1", Today.AddYears(1));
        Balance(db, lot, "01", 7000);
        Balance(db, lot, "02", 1000);
        Balance(db, Lot(item, "SEM-SALDO", Today.AddDays(7)), "03", 0);
        Balance(db, Lot(item, "VENCIDO", Today.AddDays(-1)), "04", 400);
        Daily(db, item, Today.AddYears(-1), 5000);
        Daily(db, item, Today.AddDays(1), 6000);
        await db.SaveChangesAsync();

        var result = await new StockExpiryRiskService(database, Clock).GetCurrentAsync();
        var risk = Assert.Single(result.Lots);
        Assert.Equal(Today, result.AsOf);
        Assert.Equal(Today.AddYears(-1).AddDays(1), result.HistoryStart);
        Assert.Equal("A1", risk.BatchNumber);
        Assert.Equal(8000m, risk.Stock);
        Assert.Equal(8000m, risk.QuantityAtRisk);
        Assert.Equal(0, risk.RecordedDays);
        Assert.Null(risk.NetConsumption);
        Assert.Null(risk.ProjectedUse);
    }

    [PostgresFact]
    public async Task ForecastUsesObservedDaysAndAllocatesDemandOnceInExpiryOrder()
    {
        await database.ClearAsync();
        await using var db = database.CreateDbContext();
        var item = Product("FEFO");
        var first = Lot(item, "PRIMEIRO", Today.AddDays(1));
        Balance(db, first, "F1", 12);
        Balance(db, first, "F2", -2);
        Balance(db, Lot(item, "COBERTO", Today.AddDays(2)), "F3", 1);
        Balance(db, Lot(item, "ULTIMO", Today.AddDays(3)), "F4", 12);
        Daily(db, item, Today.AddYears(-1).AddDays(1), 10);
        Daily(db, item, Today.AddDays(-15), -1);
        Daily(db, item, Today, 0);

        var other = Product("COBERTO");
        Balance(db, Lot(other, "INTEGRAL", Today.AddDays(2)), "F5", 6);
        Daily(db, other, Today, 3);
        await db.SaveChangesAsync();

        var result = await new StockExpiryRiskService(database, Clock).GetCurrentAsync();
        Assert.Collection(result.Lots, firstRisk =>
        {
            Assert.Equal("PRIMEIRO", firstRisk.BatchNumber);
            Assert.Equal(10m, firstRisk.Stock);
            Assert.Equal(3, firstRisk.RecordedDays);
            Assert.Equal(9m, firstRisk.NetConsumption);
            Assert.Equal(3m, firstRisk.ProjectedUse);
            Assert.Equal(7m, firstRisk.QuantityAtRisk);
        }, lastRisk =>
        {
            Assert.Equal("ULTIMO", lastRisk.BatchNumber);
            Assert.Equal(5m, lastRisk.ProjectedUse);
            Assert.Equal(7m, lastRisk.QuantityAtRisk);
        });
    }

    [PostgresFact]
    public async Task RecordedZeroAndNetReturnsHaveZeroProjectedUseAndKeepTheirObservedTotal()
    {
        await database.ClearAsync();
        await using var db = database.CreateDbContext();
        foreach (var (code, quantity) in new[] { ("ZERO", 0m), ("DEV", -2.5m) })
        {
            var item = Product(code);
            Balance(db, Lot(item, code, Today), code, 4.125m);
            Daily(db, item, Today.AddDays(-2), quantity);
        }
        await db.SaveChangesAsync();

        var result = await new StockExpiryRiskService(database, Clock).GetCurrentAsync();
        Assert.Equal(new decimal?[] { -2.5m, 0m }, result.Lots.Select(lot => lot.NetConsumption));
        Assert.All(result.Lots, lot =>
        {
            Assert.Equal(1, lot.RecordedDays);
            Assert.Equal(0m, lot.ProjectedUse);
            Assert.Equal(4.125m, lot.QuantityAtRisk);
        });
    }

    [PostgresFact]
    public async Task HorizonUsesInclusiveBandsAndValuesOnlyTheProjectedSurplus()
    {
        await database.ClearAsync();
        await using var db = database.CreateDbContext();
        var item = Product("ML");
        item.CatalogSettings = new() { MillilitersPerPackage = 10 };
        var month = new DateOnly(Today.Year, Today.Month, 1);
        db.MonthlyItemPrices.Add(new() { ProductCode = item.Code, ReferenceMonth = month,
            ReportMonth = month, UnitPurchasePrice = 20m });
        foreach (var day in new[] { 0, 30, 31, 60, 61, 90, 91 })
            Balance(db, Lot(item, $"L{day}", Today.AddDays(day)), $"S{day}", 100);
        Daily(db, item, Today, 1m);
        var unknown = Product("SEM-PRECO");
        Balance(db, Lot(unknown, "S", Today.AddDays(30)), "S-X", 40);
        await db.SaveChangesAsync();

        var service = new StockExpiryRiskService(database, Clock);
        var scope = await service.GetHorizonAsync(item.ItemType);
        var bands = scope.Bands();
        Assert.Equal(new[] { 3, 2, 2 }, bands.Select(b => b.Lots.Length));
        // Two reais per mL. FEFO consumes 30 mL by day 30 and another 30 per window.
        Assert.Equal(new decimal?[] { 340m, 340m, 340m }, bands.Select(b => b.Value));
        Assert.Equal(1, bands[0].Unpriced);
        var unpriced = Assert.Single(scope.Lots, l => l.UnitPrice == null);
        Assert.Equal(0, unpriced.Lot.RecordedDays);
        Assert.Equal(40m, unpriced.Lot.QuantityAtRisk);
        Assert.Null(new Fiora.Models.Analytics.ExpiryBand("0–30", [unpriced]).Value);
        Assert.NotNull(scope.Updated);
        var other = Enum.GetValues<ItemType>().First(t => t != item.ItemType);
        Assert.Empty((await service.GetHorizonAsync(other)).Lots);
    }

    [PostgresFact]
    public async Task FamilyConsumptionUsesChildAndMasterLotsTogetherInExpiryOrder()
    {
        await database.ClearAsync();
        int master, child;
        await using (var db = database.CreateDbContext())
        {
            var head = Product("MESTRE");
            var member = Product("FILHO");
            // O lote do filho vence primeiro, mas o consumo está registrado no mestre: sem a família, o lote inteiro pareceria em risco.
            Balance(db, Lot(member, "F-PRIMEIRO", Today.AddDays(10)), "C1", 30);
            Balance(db, Lot(head, "M-DEPOIS", Today.AddDays(20)), "C2", 50);
            Daily(db, head, Today.AddDays(-2), 4);
            Daily(db, head, Today.AddDays(-1), 2);
            Daily(db, member, Today.AddDays(-3), 0);
            var single = Product("SOZINHO");
            Balance(db, Lot(single, "S-UNICO", Today.AddDays(10)), "C3", 15);
            Daily(db, single, Today.AddDays(-1), 1);
            await db.SaveChangesAsync();
            (master, child) = (head.Id, member.Id);
        }
        Assert.Null(await new Fiora.Services.Intelligence.ProductFamilyService(database, TimeProvider.System)
            .ConfirmAsync(new(child, master), "Farmácia", default));

        var result = await new StockExpiryRiskService(database, Clock).GetCurrentAsync();
        // Família: 6 unidades em 3 dias com registro de algum membro (2 por dia). O lote do filho gasta 20 em 10 dias e
        // o do mestre recebe só o consumo seguinte (40 - 20). O produto sem família continua com o próprio consumo (1 por dia).
        Assert.Collection(result.Lots, first =>
        {
            Assert.Equal(("FILHO", "F-PRIMEIRO"), (first.Code, first.BatchNumber));
            Assert.Equal((3, 6m, 20m, 10m), (first.RecordedDays, first.NetConsumption, first.ProjectedUse, first.QuantityAtRisk));
        }, single =>
        {
            Assert.Equal(("SOZINHO", 1, 1m, 10m, 5m), (single.Code, single.RecordedDays, single.NetConsumption, single.ProjectedUse, single.QuantityAtRisk));
        }, last =>
        {
            Assert.Equal(("MESTRE", "M-DEPOIS"), (last.Code, last.BatchNumber));
            Assert.Equal((20m, 30m), (last.ProjectedUse, last.QuantityAtRisk));
        });
    }

    private static Item Product(string code) => new() { Code = code, Name = code, Unit = "UN", CreatedAt = Clock.GetUtcNow().UtcDateTime };
    private static Batch Lot(Item item, string number, DateOnly date) => new() { Item = item, BatchNumber = number,
        Validity = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc), CreatedAt = Clock.GetUtcNow().UtcDateTime };
    private static void Balance(AppDbContext db, Batch lot, string location, decimal quantity) =>
        db.StockBalances.Add(new() { Item = lot.Item, Batch = lot, Location = new() { Code = location, Name = location },
            Quantity = quantity, UpdatedAt = Clock.GetUtcNow().UtcDateTime });
    private static void Daily(AppDbContext db, Item item, DateOnly date, decimal quantity) =>
        db.DailyConsumptions.Add(new() { Item = item, Date = date, Quantity = quantity });
}
