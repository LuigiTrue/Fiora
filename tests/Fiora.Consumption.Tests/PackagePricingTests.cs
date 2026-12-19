using Fiora.Domain.Entities;
using Fiora.Models.Analytics;
using Fiora.Services.Implementatios;
using Fiora.Services.Intelligence;
using Xunit;

namespace Fiora.Consumption.Tests;

/// <summary>
/// Preço de nota por embalagem em produto cadastrado em mL. Códigos, nomes e valores são sintéticos; as unidades seguem
/// os formatos vistos nas notas ("FR 500ML", "BOLSA 1000 ML", "SISTEMA FECHADO").
/// </summary>
public sealed class PackagePricingTests(ConsumptionDatabase database) : IClassFixture<ConsumptionDatabase>
{
    private static readonly DateOnly Today = new(2026, 12, 19);

    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 12, 19, 15, 0, 0, TimeSpan.Zero);
    }

    [Theory]
    [InlineData("FR 500ML", 500)]
    [InlineData("FR 200 ML", 200)]
    [InlineData("BOLSA 1000 ML", 1000)]
    [InlineData("AMPOLA DE 1 ML", 1)]
    [InlineData("FR 30ML", 30)]
    [InlineData("LITRO", 1000)]
    [InlineData("MILILITROS", 1)]
    [InlineData("ML", 1)]
    public void PackageWrittenInTheUnitBecomesMilliliters(string unit, int expected) =>
        Assert.Equal(expected, PackagePricing.Factor(unit, "MILILITROS", "DIETA ENTERAL TESTE 2KCAL/ML", null));

    [Fact]
    public void WithoutVolumeInTheUnitUsesTheCatalogThenTheOnlyVolumeInTheName()
    {
        Assert.Equal(500m, PackagePricing.Factor("SISTEMA FECHADO", "MILILITROS", "DIETA ENTERAL TESTE ABS 500ML", null));
        Assert.Equal(250m, PackagePricing.Factor("SISTEMA FECHADO", "MILILITROS", "DIETA ENTERAL TESTE ABS 500ML", 250));
        // Concentração não é embalagem, e dois volumes na descrição não decidem nada.
        Assert.Null(PackagePricing.Factor("SISTEMA FECHADO", "MILILITROS", "DIETA ENTERAL TESTE 2KCAL/ML", null));
        Assert.Equal(120m, PackagePricing.Factor("FRASCO", "mL", "XAROPE TESTE 100MG/5ML 120ML", null));
        Assert.Null(PackagePricing.Factor("FRASCO", "mL", "SORO TESTE 250ML OU 500ML", null));
    }

    [Fact]
    public void OtherUnitsKeepThePriceAsBefore()
    {
        Assert.Equal(1m, PackagePricing.Factor("CX", "UN", "LUVA TESTE", null));
        Assert.Equal(1m, PackagePricing.Factor(null, "MILILITROS", "DIETA TESTE", null));
        Assert.Equal(10m, PackagePricing.Factor("", "mL", "SOLUCAO TESTE", 10));
        Assert.True(FamilyMatching.SameUnit("MILILITROS", "mL"));
    }

    [Fact]
    public void AbcValuesPackageReceiptsPerMilliliterAndLeavesUnknownPackagesOut()
    {
        var month = new DateOnly(2026, 12, 1);
        AbcMonthSource Diet(string code, string name, params AbcPriceReceipt[] receipts) =>
            new(code, name, ItemType.ClinicalNutritionAndFormulas, month, 1000, true, "MILILITROS", null, null) { ItemName = name, Receipts = receipts };
        var bottles = Diet("D1", "DIETA TESTE 2KCAL/ML", new AbcPriceReceipt(month, "1", "F", "FR 500ML", 2, 58.20m), new AbcPriceReceipt(month, "2", "F", "FR 500ML", 2, 62.63m));
        var closed = Diet("D2", "DIETA TESTE 2KCAL/ML", new AbcPriceReceipt(month, "3", "F", "SISTEMA FECHADO", 4, 50m));
        var result = AbcConsumptionDashboard.Calculate([bottles, closed], month, month);
        var d1 = result.Products.Single(p => p.Code == "D1").Months[0];
        // (2 × 58,20 + 2 × 62,63) ÷ 2.000 mL = R$ 0,120830/mL; 1.000 mL consumidos valem R$ 120,83, não R$ 60.415.
        Assert.Equal((60.415m, 0.12083m, 120.83m), (d1.SourcePrice, d1.Price, d1.Value));
        var d2 = result.Products.Single(p => p.Code == "D2").Months[0];
        Assert.Null(d2.Value);
        Assert.Contains("sem volume conhecido", d2.Issue);
    }

    [PostgresFact]
    public async Task StockValueOfAMillilitersProductUsesThePricePerMilliliterNotPerBottle()
    {
        await database.ClearAsync();
        await using (var db = database.CreateDbContext())
        {
            var site = new Location { Code = "1137", Name = "NUTRICAO TESTE", PurchaseRole = PurchaseStockRole.Nutrition };
            var diet = new Item { Code = "090001", Name = "DIETA ENTERAL TESTE 2KCAL/ML", Unit = "MILILITROS",
                ItemType = ItemType.ClinicalNutritionAndFormulas, CreatedAt = DateTime.UtcNow };
            db.AddRange(site, diet);
            await db.SaveChangesAsync();
            db.Add(new StockBalance { Item = diet, Location = site, Quantity = 94000, UpdatedAt = DateTime.UtcNow,
                Batch = new() { Item = diet, BatchNumber = "L1", Validity = new DateTime(2028, 1, 31, 0, 0, 0, DateTimeKind.Utc) } });
            // Novembro tem financeiro por mL; dezembro só tem notas por frasco de 500 mL, e é o mês que vale.
            db.MonthlyItemPrices.Add(new() { ProductCode = diet.Code, ReferenceMonth = new(2026, 11, 1), ReportMonth = new(2026, 11, 1),
                ReportUnit = "MILILITROS", UnitPurchasePrice = 0.1293m });
            var import = new StockEntryImport { Id = Guid.NewGuid(), ReferenceMonth = new(2026, 12, 1), SourceFileName = "entradas.csv", ImportedAt = DateTimeOffset.UtcNow };
            db.Add(import);
            foreach (var (invoice, price) in new[] { ("NF-1", 58.20m), ("NF-2", 62.63m) })
                db.StockEntries.Add(new StockEntry { ImportId = import.Id, ItemId = diet.Id, EntryDate = Today.AddDays(-5), DocumentTypeCode = "1",
                    ProductDescription = diet.Name, Unit = "FR 500ML", Supplier = "FORNECEDOR TESTE", InvoiceNumber = invoice, Sector = "1137",
                    UnitPrice = price, Quantity = 10, TotalValue = price * 10 });
            await db.SaveChangesAsync();
        }

        var sheet = await new ProductSheetService(database, new Clock()).ReadAsync("090001", default);
        Assert.NotNull(sheet);
        // (58,20 + 62,63) ÷ 2 ÷ 500 = R$ 0,12083/mL × 94.000 mL = R$ 11.358,02. Antes: 94.000 × 60,415 = R$ 5.679.010.
        Assert.Equal(11358.02m, sheet.Kpis.Value);
        // A ficha mostra a nota como veio, e a média de preço fica por mL.
        Assert.Equal((62.63m, "FR 500ML"), (sheet.Kpis.LastPurchase!.UnitPrice, sheet.Kpis.LastPurchase.Unit));
        Assert.Equal(0.1208m, sheet.Purchases.Prices.Average);
    }
}
