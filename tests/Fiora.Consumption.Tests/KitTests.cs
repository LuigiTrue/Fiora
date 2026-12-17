using Microsoft.EntityFrameworkCore;
using Fiora.Domain.Entities;
using Fiora.Models.Purchasing;
using Fiora.Services.Implementatios;
using Fiora.Services.Purchasing;
using Xunit;

namespace Fiora.Consumption.Tests;

public class KitGroupingTests
{
    private static IReadOnlySet<int> Set(params int[] items) => items.ToHashSet();

    [Fact]
    public void GroupsStocksWithAlmostTheSameProductsAndChainsSimilarity()
    {
        var stocks = new Dictionary<string, IReadOnlySet<int>>
        {
            ["991"] = Set(1, 2, 3, 4, 5),
            ["990"] = Set(1, 2, 3, 4, 5),
            ["992"] = Set(1, 2, 3, 4, 6),   // 4/6 com 990: entra no grupo
            ["1013"] = Set(7, 8, 9),
            ["1158"] = Set(7, 8, 10),       // 2/4: fica sozinho
        };
        Assert.Equal([["1013"], ["1158"], ["990", "991", "992"]], KitGrouping.Groups(stocks));
        Assert.Equal(["991", "992"], KitGrouping.Similar("990", stocks));
        Assert.Empty(KitGrouping.Similar("1013", stocks));
        Assert.Equal(0.5m, KitGrouping.Jaccard(Set(7, 8, 9), Set(7, 8, 10)));
    }

    [Fact]
    public void CoreKeepsProductsPresentEverywhereWithTheMostFrequentQuantityAndTheLargerOnTies()
    {
        var core = KitGrouping.Core([
            new Dictionary<int, decimal> { [1] = 2, [2] = 1, [3] = 5 },
            new Dictionary<int, decimal> { [1] = 2, [2] = 3, [3] = 4 },
            new Dictionary<int, decimal> { [1] = 1, [2] = 3 },
        ]);
        Assert.Equal(new Dictionary<int, decimal> { [1] = 2, [2] = 3 }, core);
        Assert.Equal(new Dictionary<int, decimal> { [3] = 4 }, KitGrouping.Core([new Dictionary<int, decimal> { [3] = 4 }]));
    }

    [Theory]
    [InlineData(0, 72)]
    [InlineData(10, 75)]
    public void ExchangeAddsToDemandAndRecompositionActsAsMinimum(decimal minimum, decimal target)
    {
        var reference = new DateOnly(2026, 10, 1);
        var history = Enumerable.Range(1, 30).Select(i => new Observation(reference.AddDays(-i), 2, reference.AddDays(1 - i))).ToList();
        var kits = new KitNeed(5, 7, ["Carrinho de parada"], []);
        var m = PurchaseCalculator.Calculate(reference, new(), new() { Minimum = minimum }, history,
            [new("996", "L", reference.AddDays(40), 60, reference, true)], null, null, null, null, kits: kits);
        Assert.Equal(target, m.Target);
        Assert.Equal(target - 60, m.Suggested);
        Assert.Same(kits, m.Kits);
        Assert.Contains(m.Alerts, a => a.StartsWith("Inclui carrinhos, maletas e kits: troca de 5"));
        Assert.Null(PurchaseCalculator.Calculate(reference, new(), new(), history, [], null, null, null, null,
            kits: new KitNeed(0, 0, [], [])).Kits);
    }
}

public class KitServiceTests(ConsumptionDatabase database) : IClassFixture<ConsumptionDatabase>
{
    [PostgresFact]
    public async Task SuggestsKitsConfirmsCompositionListsExpiringLotsAndFeedsTheOrder()
    {
        var now = DateTime.UtcNow;
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(now, TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo")));
        await using var db = database.CreateDbContext();
        Item Product(string code) => new() { Code = code, Name = "Produto " + code, Unit = "UN", ItemType = ItemType.Material, CreatedAt = now };
        var (epi, sf, lido, other) = (Product("KIT1"), Product("KIT2"), Product("KIT3"), Product("KIT4"));
        Location Stock(string code, string name) => new() { Code = code, Name = name };
        var (cartA, cartB, case1, central) = (Stock("990", "Carrinho A"), Stock("991", "Carrinho B"), Stock("1013", "Maleta"), Stock("996", "Almoxarifado"));
        central.PurchaseRole = PurchaseStockRole.Purchase;
        StockBalance Balance(Item item, Location location, decimal quantity, string batch, DateTime validity) => new() { Item = item, Location = location,
            Quantity = quantity, UpdatedAt = now, Batch = new Batch { Item = item, BatchNumber = batch, Validity = validity, CreatedAt = now } };
        var soon = DateTime.SpecifyKind(today.AddDays(10).ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc);
        var later = soon.AddDays(190);
        db.AddRange(
            Balance(epi, cartA, 2, "E1", soon), Balance(sf, cartA, 1, Batch.Untracked, Batch.NoExpiry), Balance(lido, cartA, 5, "L1", later),
            Balance(epi, cartB, 2, "E2", later), Balance(sf, cartB, 1, "S2", later), Balance(lido, cartB, 4, "L2", later),
            Balance(other, case1, 3, "O1", soon), Balance(epi, central, 60, "E9", later));
        db.Add(new DailyConsumption { Item = epi, Date = today.AddDays(-1), Quantity = 2 });
        await db.SaveChangesAsync();

        // Os dois carrinhos guardam os mesmos produtos: a configuração sugere carrinho, maleta ou kit.
        var settings = new StockProductSettings(database, TimeProvider.System);
        var sites = (await settings.ReadAsync(true, CancellationToken.None)).Locations;
        var a = Assert.Single(sites, s => s.Code == "990");
        Assert.Equal(PurchaseStockRole.Kit, a.SuggestedRole);
        Assert.Equal(["991"], a.Similar!);
        Assert.Null(Assert.Single(sites, s => s.Code == "1013").SuggestedRole);
        Assert.Null(Assert.Single(sites, s => s.Code == "996").SuggestedRole);

        var kits = new KitService(database, TimeProvider.System);
        Assert.Empty((await kits.ReadAsync(true, CancellationToken.None)).Suggestions);
        foreach (var cart in new[] { cartA, cartB })
            Assert.True(await settings.SavePurchaseRoleAsync(cart.Id, PurchaseStockRole.Kit, CancellationToken.None));

        // Grupo sugerido com o núcleo: quantidade mais frequente e, no empate, a maior.
        var overview = await kits.ReadAsync(true, CancellationToken.None);
        var suggestion = Assert.Single(overview.Suggestions);
        Assert.Equal(["990", "991"], suggestion.Stocks.Select(s => s.Code));
        Assert.Equal([("KIT1", 2m), ("KIT2", 1m), ("KIT3", 5m)], suggestion.Components.Select(c => (c.Code, c.Quantity)));
        // Troca programada: só lotes com validade em até 90 dias; o lote sem controle fica de fora.
        var expiring = Assert.Single(overview.Expiring);
        Assert.Equal(("990", "E1", 10, 2m), (expiring.StockCode, expiring.Batch, expiring.Days, expiring.Quantity));

        // Confirmação: só estoques classificados como carrinho entram; o nome é único.
        var input = new KitTypeInput(" Carrinho de parada ", [cartA.Id, cartB.Id], [new(epi.Id, 2), new(sf.Id, 1)]);
        var id = Assert.IsType<int>(await kits.SaveAsync(null, input, "Farmácia", CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => kits.SaveAsync(null, input, "Farmácia", CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => kits.SaveAsync(id, input with { Stocks = [case1.Id] }, "Farmácia", CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => kits.SaveAsync(id, input with { Components = [new(epi.Id, 0)] }, "Farmácia", CancellationToken.None));
        Assert.Null(await kits.SaveAsync(-1, input with { Name = "Outro" }, "Farmácia", CancellationToken.None));
        overview = await kits.ReadAsync(false, CancellationToken.None);
        var type = Assert.Single(overview.Types);
        Assert.Equal(("Carrinho de parada", "Farmácia"), (type.Name, type.ConfirmedBy));
        Assert.Equal(["990", "991"], type.Stocks.Select(s => s.Code));
        Assert.Empty(overview.Suggestions);

        // No pedido: demanda 60 + troca de 2 que vence no carrinho + mínimo de uma recomposição (2) − saldo 60 = 4.
        var service = new PurchaseRequestService(database, TimeProvider.System);
        var header = new PurchaseRequest { Id = Guid.NewGuid(), Owner = "Compras", Description = "Carrinhos", Reference = today };
        var policies = Sections.Current.Select(_ => new Coverage()).ToArray();
        await service.CreateAsync(header, policies);
        var section = Sections.FromType(ItemType.Material);
        await service.GenerateAsync(header.Id, 0, section, policies[section]);
        var view = await service.OpenAsync(header.Id);
        var line = Assert.Single(view.Lines, l => l.ItemId == epi.Id);
        Assert.Equal((60m, 4m), (line.Stock, line.Suggested));
        var detail = await service.DetailAsync(header.Id, epi.Id, view.Header.Version);
        Assert.Equal((2m, 2m), (detail.Kits!.Exchange, detail.Kits.Recomposition));
        Assert.Equal(["Carrinho de parada"], detail.Kits.Types);

        // Sem o tipo, sobra só a troca dos lotes que vencem.
        Assert.True(await kits.RemoveAsync(id, CancellationToken.None));
        Assert.False(await kits.RemoveAsync(id, CancellationToken.None));
        await service.GenerateAsync(header.Id, view.Header.Version, section, policies[section]);
        Assert.Equal(2m, Assert.Single((await service.OpenAsync(header.Id)).Lines, l => l.ItemId == epi.Id).Suggested);
    }
}
