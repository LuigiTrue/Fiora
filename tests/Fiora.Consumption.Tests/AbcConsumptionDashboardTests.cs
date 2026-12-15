using Microsoft.EntityFrameworkCore;
using Fiora.Domain.Entities;
using Fiora.Models.Analytics;
using Fiora.Services.Implementatios;
using Fiora.Services.Import;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Fiora.Consumption.Tests;

public class AbcConsumptionDashboardTests(ConsumptionDatabase database) : IClassFixture<ConsumptionDatabase>
{
    private static readonly DateOnly August = new(2026, 8, 1);
    private static AbcMonthSource Source(string code, decimal qty, decimal? price = 1) =>
        new(code, "Produto " + code, ItemType.Material, August, qty, true, "UN", price, August);

    [Fact]
    public void ExactCutsAndCodeTiebreakKeepTheCrossingProductInItsStartingClass()
    {
        var samples = new[] {Source("90", 5), Source("02", 15), Source("01", 80)};
        var result = AbcConsumptionDashboard.Calculate(samples, August, August);
        Assert.Equal(new[]{"A","B","C"}, result.Products.Select(p => p.Class));
        Assert.Equal(new decimal?[]{80,95,100}, result.Products.Select(p => p.Cumulative));
        var crossing = AbcConsumptionDashboard.Calculate([Source("a",76),Source("z",6),Source("b",6),Source("d",6),Source("e",6)],August,August);
        Assert.Equal("b",crossing.Products[1].Code);
        Assert.Equal("A",crossing.Products[1].Class);
        Assert.Equal(82m,crossing.Products[1].Cumulative);
        Assert.Equal(crossing.Total,crossing.Classes.Sum(c=>c.Value));
        Assert.Equal(100m,crossing.Products[^1].Cumulative);
        var dominant = AbcConsumptionDashboard.Calculate([Source("1",96),Source("2",4)],August,August);
        Assert.Equal(new[]{"A","C"},dominant.Products.Select(p=>p.Class));
    }

    [Fact]
    public void PartialValuesRetainEachPriceAndDistinguishZeroFromMissing()
    {
        var next = August.AddMonths(1);
        var result = AbcConsumptionDashboard.Calculate([Source("1",10,2),Source("1",5,4) with { Month=next, PriceMonth=next },
            Source("2",7,null),Source("3",0), Source("4",5),
            Source("5",3) with {PriceMonth=August.AddMonths(-1)},Source("6",-2)],August,next);
        Assert.True(result.Partial);
        var valued=result.Products.Single(p=>p.Code=="1");
        Assert.Equal(40m,valued.Value);
        Assert.Equal(new decimal?[]{20,20},valued.Months.Select(m=>m.Value));
        Assert.Equal(48m,result.Total);
        Assert.Null(result.Products.Single(p=>p.Code=="2").Rank);
        var zero=result.Products.Single(p=>p.Code=="3");
        Assert.Equal(0m,zero.Months[0].Value);
        Assert.Null(zero.Months[1].Quantity);
        Assert.Contains("Sem registro",zero.Months[1].Issue);
        Assert.Equal(5m,result.Products.Single(p=>p.Code=="4").Value);
        // Valor herdado do mês anterior: valoriza o consumo e informa a competência de origem.
        var inherited=result.Products.Single(p=>p.Code=="5").Months[0];
        Assert.Equal(3m,inherited.Value);
        Assert.Equal(August.AddMonths(-1),inherited.PriceMonth);
        Assert.Null(inherited.Issue);
        Assert.Null(result.Products.Single(p=>p.Code=="6").Rank);
        var noValue=AbcConsumptionDashboard.Calculate([Source("3",0)],August,next);
        Assert.Equal(next,Assert.Single(noValue.EmptyMonths));
        Assert.Null(Assert.Single(noValue.Products).Share);
    }

    [Fact]
    public void PackageVolumeConvertsBothPriceSourcesOnceAndPreservesDirectPrices()
    {
        var next = August.AddMonths(1);
        var package = Source("ML", 750, 20) with { ItemUnit = "mL", MillilitersPerPackage = 500 };
        var receipts = package with { Month = next, Price = 24, PriceMonth = next, Source = AbcPriceSource.StockEntries, Receipts =
            [new(next, "001", "Fornecedor", "FR", 1, 18), new(next, "002", "Fornecedor", "FR", 3, 26)] };
        var direct = Source("DIRETO", 750, .04m) with { ItemUnit = "mL" };
        var result = AbcConsumptionDashboard.Calculate([package, receipts, direct], August, next);
        var months = result.Products.Single(p => p.Code == "ML").Months;
        Assert.Equal(new decimal?[] { 20, 24 }, months.Select(m => m.SourcePrice));
        Assert.Equal(new decimal?[] { .04m, .048m }, months.Select(m => m.Price));
        Assert.Equal(new decimal?[] { 30, 36 }, months.Select(m => m.Value));
        Assert.Equal(30m, result.Products.Single(p => p.Code == "DIRETO").Value);
        Assert.Equal(96m, result.Total);
    }

    [PostgresFact]
    public async Task ImportedSourcesPreserveUnitsMonthAndRepeatedSectorRowsDoNotAddConsumption()
    {
        await database.ClearAsync();
        var clock = new FixedClock(ConsumptionImportTests.Now);
        var prices = new MonthlyPriceImportService(database,CombinedTestServices.Sector(),clock,CombinedTestServices.Options(),NullLogger<MonthlyPriceImportService>.Instance);
        var consumption = new ConsumptionImportService(database,NullLogger<ConsumptionImportService>.Instance,clock,CombinedTestServices.Options());
        using var daily = ConsumptionImportTests.Csv(ConsumptionImportTests.Report(31,quantity:2));
        await consumption.ImportDailyConsumptionAsync(daily,"R_CONS_DIARIO.csv",new(){ReferenceMonth=August});
        var report = MonthlyPriceImportTests.Sector(quantity:"5",value:"10",price:"2") +
            MonthlyPriceImportTests.Sector(quantity:"5",value:"30",price:"6");
        using var financial = ConsumptionImportTests.Csv(report);
        var preview = await prices.PrepareImportAsync(financial,"R_SAI_SETOR_ESP_CONSO.csv",August);
        await prices.ConfirmImportAsync(preview.ValidationId);
        var service = new AbcConsumptionDashboard(database);
        var result = await service.AnalyzeAsync(August,August,null,default);
        var item=Assert.Single(result.Products);
        Assert.False(result.Partial);
        Assert.Equal(62m, item.Months[0].Quantity);
        Assert.Equal(4m,item.Months[0].Price);
        Assert.Equal(248m,item.Value);
        Assert.Equal(100m,item.Share);
        Assert.True(Assert.Single(await service.GetMonthsAsync(default)).HasAvailablePrice);
        Assert.Empty((await service.AnalyzeAsync(August,August,ItemType.Controlled,default)).Products);
        using var differentLabels = ConsumptionImportTests.Csv(MonthlyPriceImportTests.Sector(unit:"CAIXA") + MonthlyPriceImportTests.Sector(unit:"RESMA"));
        var other = await prices.PrepareImportAsync(differentLabels,"precos.csv",August);
        await prices.ConfirmImportAsync(other.ValidationId);
        var revised = await service.AnalyzeAsync(August,August,null,default);
        Assert.False(revised.Partial);
        Assert.Equal(AbcPriceSource.Financial, Assert.Single(revised.Products).Months[0].PriceSource);
    }

    [PostgresFact]
    public async Task UsesOnlyEligibleReceiptsForTheSameItemAndMonthWhenFinancialPriceIsUnavailable()
    {
        await database.ClearAsync();
        var september = August.AddMonths(1);
        var october = August.AddMonths(2);
        await using var db = database.CreateDbContext();
        var item = new Item { Code = "5681", Name = "Cloreto", Unit = "AMPOLA", CreatedAt = DateTime.UtcNow };
        var other = new Item { Code = "15691", Name = "Cloreto 100 ml", Unit = "BOLSA", CreatedAt = DateTime.UtcNow };
        foreach (var month in new[] { August, september, october })
            db.MonthlyConsumptions.Add(new() { Item = item, Year = month.Year, Month = month.Month, TotalQuantity = 1381,
                IsComplete = true, RecordedDays = DateTime.DaysInMonth(month.Year,month.Month), ReportUnit = "AMP 10 ML" });
        db.MonthlyConsumptions.Add(new() { Item = other, Year = August.Year, Month = August.Month, TotalQuantity = 5, IsComplete = true });
        db.MonthlyItemPrices.Add(new() {ProductCode=item.Code, ReferenceMonth=August, ReportMonth=August, UnitPurchasePrice=3});
        db.MonthlyItemPrices.Add(new() {ProductCode=item.Code, ReferenceMonth=september, ReportMonth=August, UnitPurchasePrice=99});
        foreach (var month in new[] { August, september })
        {
            var import = new StockEntryImport { Id=Guid.NewGuid(), ReferenceMonth=month, ImportedAt=DateTimeOffset.UtcNow, SourceFileName="entradas.csv" };
            db.StockEntryImports.Add(import);
            StockEntry Receipt(decimal qty, decimal price, string type, string invoice) => new()
            {
                Item=item, ImportId=import.Id, EntryDate=month, Unit="AM P 10ML", DocumentTypeCode=type,
                InvoiceNumber=invoice, Quantity=qty, UnitPrice=price, Supplier="Fornecedor"
            };
            db.StockEntries.AddRange(Receipt(800,1.5m,"1","001"),Receipt(600,2.1m,"1","002"),
                Receipt(50,9,"4","003"),Receipt(50,9,"1","  "),Receipt(50,0,"1","004"),Receipt(-50,9,"1","005"));
        }
        await db.SaveChangesAsync();
        var service = new AbcConsumptionDashboard(database);
        var months = await service.GetMonthsAsync(default);
        Assert.True(months.Single(m => m.Month == september).HasAvailablePrice);
        Assert.True(months.Single(m => m.Month == october).HasAvailablePrice);
        var result = await service.AnalyzeAsync(August,october,null,default);
        var rows = result.Products.Single(p => p.Code == item.Code).Months;
        Assert.Equal(AbcPriceSource.Financial,rows[0].PriceSource);
        Assert.Equal(3m,rows[0].Price);
        Assert.Empty(rows[0].Receipts);
        Assert.Equal(AbcPriceSource.StockEntries,rows[1].PriceSource);
        Assert.Equal(decimal.Round(2460m / 1400m,6),rows[1].Price);
        Assert.Equal(1381m,rows[1].Quantity);
        Assert.Equal(2426.61m,decimal.Round(rows[1].Value!.Value,2));
        Assert.Equal("AMPOLA",rows[1].Unit);
        Assert.Equal(new[]{"001","002"}, rows[1].Receipts.Select(e=>e.Invoice).Order());
        Assert.Null(rows[1].Issue);
        // Outubro não tem relatório nem entradas: herda o valor de setembro.
        Assert.Equal(AbcPriceSource.StockEntries,rows[2].PriceSource);
        Assert.Equal(september,rows[2].PriceMonth);
        Assert.Equal(decimal.Round(2460m / 1400m,6),rows[2].Price);
        Assert.DoesNotContain(rows[2].Receipts, r => r.Date.Month == october.Month);
        Assert.Null(result.Products.Single(p => p.Code == other.Code).Value);

        // Um produto sem linha financeira também deve usar as entradas da própria competência.
        db.MonthlyItemPrices.Remove(await db.MonthlyItemPrices.SingleAsync(p => p.ProductCode == item.Code && p.ReferenceMonth == september));
        await db.SaveChangesAsync();
        var noFinancialRecord = await service.AnalyzeAsync(september,september,null,default);
        var estimate = Assert.Single(Assert.Single(noFinancialRecord.Products).Months);
        Assert.Equal(AbcPriceSource.StockEntries,estimate.PriceSource);
        Assert.Equal(rows[1].Price,estimate.Price);
    }
}
