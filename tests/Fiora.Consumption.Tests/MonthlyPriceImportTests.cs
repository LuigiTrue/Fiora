using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Fiora.Models.Analytics;
using Fiora.Services.Import;
using Xunit;
using static Fiora.Consumption.Tests.ConsumptionImportTests;

namespace Fiora.Consumption.Tests;

public class MonthlyPriceImportTests(ConsumptionDatabase database) : IClassFixture<ConsumptionDatabase>
{
    private ConsumptionImportService Consumption() => new(database, NullLogger<ConsumptionImportService>.Instance,
        new FixedClock(Now), CombinedTestServices.Options());
    private MonthlyPriceImportService Prices(TimeProvider? clock = null) => new(database, CombinedTestServices.Sector(),
        clock ?? new FixedClock(Now), CombinedTestServices.Options(), NullLogger<MonthlyPriceImportService>.Instance);
    internal static string Sector(string quantity="31,00", string value="62,00", string month="08/2026", string unit="RESMA", string code="138", string price="2")
        => $"Setor:,997,FARMACIA,,,,\nEspécie:,1,MATERIAL,,,,\nData,,Produto,Unidade,Vl Unitário,Qtd Moviment.,Valor Total\n{month},,{code} - PAPEL A4,{unit},\"{price}\",\"{quantity}\",\"{value}\"\n,,,,Total da Espécie:,,\"{value}\"\n,,,,Total do Setor:,,\"{value}\"\n,,,,Total Geral:,,\"{value}\"\n";

    private async Task<ConsumptionImportResultDto> ImportConsumption(string? text = null, DateOnly? month = null)
    {
        using var csv = Csv(text ?? Report(31, quantity: 1060.5m));
        return await Consumption().ImportDailyConsumptionAsync(csv, "daily.csv", new() { ReferenceMonth = month ?? new(2026, 8, 1) });
    }
    private static async Task<MonthlyImportPreviewDto> PreviewPrice(MonthlyPriceImportService service, string text, DateOnly? month = null)
    {
        using var csv = Csv(text);
        return await service.PrepareImportAsync(csv, "prices.csv", month ?? new(2026, 8, 1));
    }
    private static async Task<ConsumptionImportResultDto> ImportPrice(MonthlyPriceImportService service, string text, DateOnly? month = null)
    {
        var preview = await PreviewPrice(service, text, month);
        Assert.True(preview.CanConfirm, string.Join(";", preview.Issues.Select(i => i.Message)));
        return await service.ConfirmImportAsync(preview.ValidationId);
    }

    [PostgresFact]
    public async Task ClosedConsumptionCreatesUnknownItemsWithoutRequiringPrices()
    {
        await database.ClearAsync();
        var service = Consumption();
        using var csv = Csv(Report(31, quantity: 1060.5m));
        var preview = await service.PrepareImportAsync(csv, "daily.csv", new(2026, 8, 1));
        Assert.True(preview.CanConfirm);
        Assert.True(Assert.Single(preview.Products).WillCreateItem);
        await using (var before = database.CreateDbContext()) Assert.Empty(await before.Items.ToArrayAsync());
        Assert.Equal(ConsumptionOperationStatus.Completed, (await service.ConfirmImportAsync(preview.ValidationId)).Status);
        await using var db = database.CreateDbContext();
        var item = await db.Items.SingleAsync();
        Assert.Equal("138", item.Code);
        Assert.Equal(31, await db.DailyConsumptions.CountAsync());
        var monthly = await db.MonthlyConsumptions.SingleAsync();
        Assert.Equal(1060.5m, monthly.AverageDailyConsumption);
        Assert.Null(monthly.UnitPurchasePrice);
        Assert.Empty(await db.FinancialImports.ToArrayAsync());
    }

    [PostgresFact]
    public async Task SectorQuantitiesArePersistedAndReplacedWithTheMonth()
    {
        await database.ClearAsync();
        var prices = Prices();
        const string block = "Espécie:,1,MATERIAL,,,,\nData,,Produto,Unidade,Vl Unitário,Qtd Moviment.,Valor Total\n";
        var twoSectors = "Setor:,55,HEMODIALISE,,,,\n" + block + "08/2026,,138 - PAPEL A4,RESMA,\"2\",\"29,00\",\"58,00\"\n" +
            ",,,,Total da Espécie:,,\"58,00\"\n,,,,Total do Setor:,,\"58,00\"\n" +
            "Setor:,12,UTI ADULTO,,,,\n" + block + "08/2026,,138 - PAPEL A4,RESMA,\"2\",\"1,00\",\"2,00\"\n" +
            ",,,,Total da Espécie:,,\"2,00\"\n,,,,Total do Setor:,,\"2,00\"\n,,,,Total Geral:,,\"60,00\"\n";
        Assert.Equal(ConsumptionOperationStatus.Completed, (await ImportPrice(prices, twoSectors)).Status);
        await using (var db = database.CreateDbContext())
            Assert.Equal([("12", "UTI ADULTO", 1m, (decimal?)2m), ("55", "HEMODIALISE", 29m, 58m)],
                (await db.SectorConsumptions.OrderBy(c => c.SectorCode).ToListAsync()).Select(c => (c.SectorCode, c.SectorName, c.Quantity, c.Value)));
        // Reimportar a competência substitui o conjunto por setor.
        Assert.Equal(ConsumptionOperationStatus.Completed, (await ImportPrice(prices, Sector())).Status);
        await using var after = database.CreateDbContext();
        var single = await after.SectorConsumptions.SingleAsync();
        Assert.Equal(("997", "FARMACIA", 31m, new DateOnly(2026, 8, 1)), (single.SectorCode, single.SectorName, single.Quantity, single.ReferenceMonth));
    }

    [PostgresTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task EitherImportOrderProducesTheSamePricesWithoutInventingConsumption(bool pricesFirst)
    {
        await database.ClearAsync();
        var prices = Prices();
        if (!pricesFirst) await ImportConsumption();
        Assert.Equal(ConsumptionOperationStatus.Completed, (await ImportPrice(prices, Sector(price: "3,123456"))).Status);
        if (pricesFirst)
        {
            await using (var before = database.CreateDbContext())
            {
                Assert.Empty(await before.Items.ToArrayAsync());
                Assert.Empty(await before.MonthlyConsumptions.ToArrayAsync());
                Assert.Empty(await before.DailyConsumptions.ToArrayAsync());
            }
            await ImportConsumption();
        }
        await using var db = database.CreateDbContext();
        Assert.Equal(3.123456m, (await db.MonthlyConsumptions.SingleAsync()).UnitPurchasePrice);
        Assert.Equal(31, await db.DailyConsumptions.CountAsync());
        Assert.Single(await prices.GetImportsAsync());
        Assert.Single(await Consumption().GetImportsAsync());
    }

    [PostgresFact]
    public async Task FinancialUpdatesOnlyPricesAndClearsUnavailableOrAbsentPrices()
    {
        await database.ClearAsync();
        await ImportConsumption(Report(31, quantity: 2) + Report(31, code: "139", quantity: -1));
        var prices = Prices();
        await ImportPrice(prices, Sector(price: "5") + Sector(code: "139", price: "6"));
        await ImportPrice(prices, Sector(price: "0"));
        await using var db = database.CreateDbContext();
        var monthly = await db.MonthlyConsumptions.OrderBy(m => m.Item.Code).ToArrayAsync();
        Assert.All(monthly, m => Assert.Null(m.UnitPurchasePrice));
        Assert.Equal(62m, monthly[0].TotalQuantity);
        Assert.Equal(-31m, monthly[1].TotalQuantity);
        Assert.Equal(62, await db.DailyConsumptions.CountAsync());
        Assert.Single(await db.ConsumptionImports.ToArrayAsync());
        Assert.Equal(2, await db.FinancialImports.CountAsync());
    }

    [PostgresFact]
    public async Task ReimportedConsumptionPreservesPriceAndOtherProductsAndExtendsPartialHistory()
    {
        await database.ClearAsync();
        await ImportPrice(Prices(), Sector(price: "4"));
        await ImportConsumption(Report(31) + Report(31, code: "139"));
        Assert.Equal(ConsumptionOperationStatus.Completed, (await ImportConsumption(Report(31, quantity: 3))).Status);
        await using var db = database.CreateDbContext();
        Assert.Equal(62, await db.DailyConsumptions.CountAsync());
        var monthly = await db.MonthlyConsumptions.Include(m => m.Item).ToArrayAsync();
        Assert.Equal(4m, monthly.Single(m => m.Item.Code == "138").UnitPurchasePrice);
        Assert.Equal(0, monthly.Single(m => m.Item.Code == "139").TotalQuantity);
    }

    [PostgresFact]
    public async Task PriceIsScopedToTheSelectedMonthAndDoesNotRequireQuantityOrDateAgreement()
    {
        await database.ClearAsync();
        await ImportPrice(Prices(), Sector("invalid", "invalid", month: "10/2025", price: "2"));
        await ImportPrice(Prices(), Sector(price: "7"), new(2026, 9, 1));
        await ImportConsumption();
        await ImportConsumption(Report(30), new(2026, 9, 1));
        await using var db = database.CreateDbContext();
        var monthly = await db.MonthlyConsumptions.OrderBy(m => m.Month).ToArrayAsync();
        Assert.Equal(2m, monthly[0].UnitPurchasePrice);
        Assert.Equal(7m, monthly[1].UnitPurchasePrice);
    }

    [PostgresFact]
    public async Task ConcurrentConsumptionAndPriceImportsKeepMonthlyPriceConsistent()
    {
        await database.ClearAsync();
        var service = Prices();
        var preview = await PreviewPrice(service, Sector(price: "8"));
        var results = await Task.WhenAll(ImportConsumption(), service.ConfirmImportAsync(preview.ValidationId));
        Assert.All(results, r => Assert.Equal(ConsumptionOperationStatus.Completed, r.Status));
        await using var db = database.CreateDbContext();
        Assert.Equal(8m, (await db.MonthlyConsumptions.SingleAsync()).UnitPurchasePrice);
    }

    [PostgresFact]
    public async Task ConcurrentUnknownProductsAcrossMonthsAreCreatedOnce()
    {
        await database.ClearAsync();
        var results = await Task.WhenAll(ImportConsumption(), ImportConsumption(Report(30), new(2026, 9, 1)));
        Assert.All(results, r => Assert.Equal(ConsumptionOperationStatus.Completed, r.Status));
        await using var db = database.CreateDbContext();
        Assert.Single(await db.Items.ToArrayAsync());
        Assert.Equal(61, await db.DailyConsumptions.CountAsync());
    }

    [PostgresFact]
    public async Task FailureRollsBackAutomaticItemCreationAsWellAsConsumption()
    {
        await database.ClearAsync();
        await using (var db = database.CreateDbContext())
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE consumption_imports ADD CONSTRAINT fail_new_item CHECK (false) NOT VALID");
        try
        {
            Assert.Equal(ConsumptionOperationStatus.Failed, (await ImportConsumption()).Status);
            await using var db = database.CreateDbContext();
            Assert.Empty(await db.Items.ToArrayAsync());
            Assert.Empty(await db.DailyConsumptions.ToArrayAsync());
            Assert.Empty(await db.MonthlyConsumptions.ToArrayAsync());
        }
        finally { await using var db = database.CreateDbContext(); await db.Database.ExecuteSqlRawAsync("ALTER TABLE consumption_imports DROP CONSTRAINT fail_new_item"); }
    }

    [PostgresFact]
    public async Task FinancialFailureRollsBackPricesAndHistoryAndPreservesConsumption()
    {
        await database.ClearAsync();
        await ImportConsumption();
        await ImportPrice(Prices(), Sector(price: "3"));
        await using (var db = database.CreateDbContext())
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE financial_imports ADD CONSTRAINT fail_financial CHECK (false) NOT VALID");
        try
        {
            Assert.Equal(ConsumptionOperationStatus.Failed, (await ImportPrice(Prices(), Sector(price: "9"))).Status);
            await using var db = database.CreateDbContext();
            Assert.Equal(3m, (await db.MonthlyItemPrices.SingleAsync()).UnitPurchasePrice);
            Assert.Equal(3m, (await db.MonthlyConsumptions.SingleAsync()).UnitPurchasePrice);
            Assert.Single(await db.FinancialImports.ToArrayAsync());
        }
        finally { await using var db = database.CreateDbContext(); await db.Database.ExecuteSqlRawAsync("ALTER TABLE financial_imports DROP CONSTRAINT fail_financial"); }
    }

    [PostgresFact]
    public async Task PricePreviewsAreDisposableExpiringAndSingleUse()
    {
        await database.ClearAsync();
        var clock = new MutableClock { Now = Now }; var service = Prices(clock);
        var discarded = await PreviewPrice(service, Sector()); service.DiscardPreview(discarded.ValidationId);
        Assert.Equal(ConsumptionOperationStatus.Failed, (await service.ConfirmImportAsync(discarded.ValidationId)).Status);
        var expired = await PreviewPrice(service, Sector()); clock.Now = clock.Now.AddHours(1);
        Assert.Equal(ConsumptionOperationStatus.Failed, (await service.ConfirmImportAsync(expired.ValidationId)).Status);
        var valid = await PreviewPrice(service, Sector());
        Assert.Equal(ConsumptionOperationStatus.Completed, (await service.ConfirmImportAsync(valid.ValidationId)).Status);
        Assert.Equal(ConsumptionOperationStatus.Failed, (await service.ConfirmImportAsync(valid.ValidationId)).Status);
    }

    [PostgresFact]
    public async Task MalformedPriceReportDoesNotErasePreviousPrices()
    {
        await database.ClearAsync();
        var service = Prices(); await ImportPrice(service, Sector());
        var invalid = await PreviewPrice(service, "Produto,Quantidade\n138,2\n");
        Assert.False(invalid.CanConfirm);
        Assert.Equal(ConsumptionOperationStatus.Failed, (await service.ConfirmImportAsync(invalid.ValidationId)).Status);
        await using var db = database.CreateDbContext();
        Assert.Equal(2m, (await db.MonthlyItemPrices.SingleAsync()).UnitPurchasePrice);
    }

    private sealed class MutableClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; }
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
