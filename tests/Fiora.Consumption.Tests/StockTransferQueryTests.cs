using Fiora.Domain.Entities;
using Fiora.Services.Implementatios;
using Xunit;

namespace Fiora.Consumption.Tests;

public class StockTransferQueryTests(ConsumptionDatabase database) : IClassFixture<ConsumptionDatabase>
{
    [PostgresFact]
    public async Task ReviewUsesCurrentPositiveBalancesPerLotAndSourceAndOnlyEnteralDiets()
    {
        await database.ClearAsync();
        await using var db = database.CreateDbContext();
        var warehouse = new Location { Code = "996", Name = "996" };
        var caf = new Location { Code = "999", Name = "CAF" };
        var other = new Location { Code = "997", Name = "Outro local" };
        var cleaning = Product("L", "Detergente", ItemType.CleaningDisinfectionAndWaste);
        var cme = Product("C", "Papel grau cirúrgico", ItemType.SterilizationAndProcessControl);
        var lot = Lot(cleaning, "01");
        var warehouseBalance = Balance(lot, warehouse, 2.125m);
        db.AddRange(warehouseBalance, Balance(lot, caf, 4), Balance(lot, other, 90),
            Balance(Lot(cleaning, "02"), warehouse, 7), Balance(Lot(cleaning, "03"), warehouse, -1),
            Balance(Lot(cme, "04"), warehouse, 0), Balance(Lot(cme, "05"), caf, 3));

        foreach (var (code, name, type) in new[]
        {
            ("N1", "Dieta enteral renal", ItemType.ClinicalNutritionAndFormulas),
            ("N2", "Fórmulas líquidas ENTERAIS", ItemType.ClinicalNutritionAndFormulas),
            ("N3", "Nutrição Enteral 500 ml", ItemType.ClinicalNutritionAndFormulas),
            ("P", "Dieta parenteral", ItemType.ClinicalNutritionAndFormulas),
            ("F", "Fórmula infantil", ItemType.ClinicalNutritionAndFormulas),
            ("S", "Suplemento enteral", ItemType.ClinicalNutritionAndFormulas),
            ("E", "Equipo para dieta enteral", ItemType.MedicalSupplies)
        })
        {
            db.Add(Balance(Lot(Product(code, name, type), code), caf, 1));
        }
        await db.SaveChangesAsync();

        var service = new StockTransferQueryService(database);
        var rows = await service.GetCurrentAsync();
        Assert.Equal(7, rows.Count);
        Assert.Collection(rows.Where(r => r.Destination == "Limpeza"),
            r => Assert.Equal(("01", "Almoxarifado", 2.125m), (r.BatchNumber, r.Source, r.Quantity)),
            r => Assert.Equal(("02", "Almoxarifado", 7m), (r.BatchNumber, r.Source, r.Quantity)),
            r => Assert.Equal(("01", "CAF", 4m), (r.BatchNumber, r.Source, r.Quantity)));
        var sterilization = Assert.Single(rows, r => r.Destination == "CME");
        Assert.Equal(("C", "05", "CAF", 3m), (sterilization.Code, sterilization.BatchNumber, sterilization.Source, sterilization.Quantity));
        Assert.Equal(new[] { "N1", "N2", "N3" }, rows.Where(r => r.Destination == "Nutrição").Select(r => r.Code).Order());
        Assert.All(rows, r => Assert.Equal(new DateOnly(2025, 1, 1), r.Expiry));
        Assert.Equal(rows, await service.GetCurrentAsync());

        warehouseBalance.Quantity = 0;
        await db.SaveChangesAsync();
        var updated = await service.GetCurrentAsync();
        Assert.DoesNotContain(updated, r => r.BalanceId == warehouseBalance.Id);
        Assert.Equal(6, updated.Count);
    }

    private static Item Product(string code, string name, ItemType type) =>
        new() { Code = code, Name = name, ItemType = type, Unit = "UN", CreatedAt = DateTime.UtcNow };

    private static Batch Lot(Item item, string number) => new()
    {
        Item = item, BatchNumber = number, Validity = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc), CreatedAt = DateTime.UtcNow
    };

    private static StockBalance Balance(Batch lot, Location location, decimal quantity) =>
        new() { Item = lot.Item, Batch = lot, Location = location, Quantity = quantity, UpdatedAt = DateTime.UtcNow };
}
