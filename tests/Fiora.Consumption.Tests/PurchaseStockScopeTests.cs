using Fiora.Domain.Entities;
using Fiora.Models.Purchasing;
using Fiora.Services.Purchasing;
using Xunit;

namespace Fiora.Consumption.Tests;

public class PurchaseStockScopeTests(ConsumptionDatabase database) : IClassFixture<ConsumptionDatabase>
{
    [PostgresFact]
    public async Task GenerationAndRecalculationCountOnlyTheEightPurchaseLocationsRegardlessOfUpdateDate()
    {
        var reference = new DateOnly(2026, 10, 20);
        var before = new DateTime(2026, 10, 1, 12, 0, 0, DateTimeKind.Utc);
        var after = before.AddMonths(1);
        await using var db = database.CreateDbContext();
        var item = new Item { Code = "EST", Name = "Produto", Unit = "UN", ItemType = ItemType.Material, CreatedAt = before };
        var valid = new Batch { Item = item, BatchNumber = "A", Validity = after.AddMonths(1), CreatedAt = before };
        var expired = new Batch { Item = item, BatchNumber = "B", Validity = before, CreatedAt = before };
        var pharmacy = new Location { Code = "997", Name = "Farmácia Central" };
        var balances = new[]
        {
            Balance(new() { Code = "996", Name = "Almoxarifado" }, valid, 8, after),
            Balance(pharmacy, valid, 20, before),
            Balance(new() { Code = "1059", Name = "Fracionamento" }, valid, 19, after),
            Balance(new() { Code = "999", Name = "CAF" }, valid, 4, before),
            Balance(new() { Code = "1234", Name = "Outro estoque", IsActive = false }, valid, 1, after),
            Balance(pharmacy, expired, 50, before)
        };
        db.AddRange(balances);
        db.Add(new DailyConsumption { Item = item, Date = reference.AddDays(-1), Quantity = 2 });
        await db.SaveChangesAsync();

        var service = new PurchaseRequestService(database, TimeProvider.System);
        var header = new PurchaseRequest { Id = Guid.NewGuid(), Owner = "Compras", Description = "Estoques", Reference = reference };
        var policies = Sections.Current.Select(_ => new Coverage()).ToArray();
        await service.CreateAsync(header, policies);
        var section = Sections.FromType(item.ItemType);
        await service.GenerateAsync(header.Id, 0, section, policies[section]);
        var view = await service.OpenAsync(header.Id);
        var line = Assert.Single(view.Lines);
        Assert.Equal(51, line.Stock);
        Assert.Equal(60, line.Demand);
        Assert.Equal(9, line.Suggested);
        var snapshot = await service.DetailAsync(header.Id, item.Id, view.Header.Version);
        Assert.All(snapshot.Lots.Where(lot => lot.Location != "1234"), lot => Assert.True(lot.Eligible));
        // Um estoque fora dos oito do pedido aparece no detalhe, mas não entra no saldo.
        Assert.False(Assert.Single(snapshot.Lots, lot => lot.Location == "1234").Eligible);
        Assert.Contains(snapshot.Lots, lot => lot.Location == "1059" && lot.Updated > reference);

        var fractionation = balances.Single(b => b.Location.Code == "1059");
        fractionation.Quantity += 9;
        await db.SaveChangesAsync();
        await service.GenerateAsync(header.Id, view.Header.Version, section, policies[section]);
        var recalculated = Assert.Single((await service.OpenAsync(header.Id)).Lines);
        Assert.Equal(60, recalculated.Stock);
        Assert.Equal(0, recalculated.Suggested);
        Assert.Equal(0, recalculated.Approved);

        StockBalance Balance(Location location, Batch batch, decimal quantity, DateTime updated) =>
            new() { Item = item, Batch = batch, Location = location, Quantity = quantity, UpdatedAt = updated };
    }
}
