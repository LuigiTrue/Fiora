using Fiora.Domain.Entities;
using Fiora.Services.Replenishment;
using Xunit;

namespace Fiora.Consumption.Tests;

/// <summary>Pedido do 1059 e indicadores da reposição com dados sintéticos. Ver docs/reposicao.md.</summary>
public class HubReplenishmentTests
{
    private static readonly DateOnly Today = new(2026, 12, 19);
    private const string Pharmacy = "997", Surgical = "998", Hub = "1059", Caf = "999", Warehouse = "996";

    /// <summary>Por padrão o 997 consome 3 por dia e o 998, 1: metas de 6 e de 2.</summary>
    private static DailyPlanner.Product Product(ProductKind? kind = ProductKind.Medication, decimal? pharmacy = 3, decimal? surgical = 1,
        Dictionary<string, decimal>? minimums = null, string[]? destinations = null, int id = 1, string name = "DIPIRONA 500MG/ML 2ML")
    {
        var rates = new Dictionary<string, SiteRate>();
        if (pharmacy != null) rates[Pharmacy] = new(pharmacy, null, false);
        if (surgical != null) rates[Surgical] = new(surgical, null, false);
        return new(id, id.ToString("0000"), name, "AMP", kind, false, 1, rates, minimums ?? [], destinations ?? [Pharmacy, Surgical]);
    }

    private static DailyPlanner.Balance Lot(string site, string batch, int days, decimal quantity) => new(site, batch, Today.AddDays(days), quantity);

    private static DailyPlanner.Pick Pick(string destination, string source, params ReplenishmentLot[] lots) =>
        new(Guid.NewGuid(), destination, source, lots.Sum(l => l.Quantity), lots, DateTimeOffset.UnixEpoch, "farmacia");

    private static string Lines(DailyProduct row) =>
        string.Join(" + ", row.Lines.Select(l => $"{l.Source ?? "?"}:{l.Quantity:0.###}[{string.Join(",", l.Lots.Select(x => $"{x.Batch}={x.Quantity:0.###}"))}]{(l.Pick != null ? "*" : "")}"));

    private static readonly DailyPlanner.Balance[] Week = [Lot(Pharmacy, "A", 90, 2), Lot(Hub, "H1", 90, 10), Lot(Caf, "C1", 100, 50)];

    [Fact]
    public void CoversBothStocksForTheChosenDaysAndAsksTheCafForTheRest()
    {
        var row = HubPlanner.Plan(Product(), Week, [], Today, 7);
        // Sete dias de 4 por dia (28) mais as metas no fim (8), menos os 2 do 997: o 1059 entrega 34. Ele tem 10; pede 24.
        Assert.Equal((34m, 10m, 24m, 4m, 2.5m, ReplenishmentStatus.Replenish),
            (row.Target, row.Usable, row.Need, row.Daily!.Value, row.Coverage!.Value, row.Status));
        Assert.Equal("999:24[C1=24]", Lines(row));
        Assert.Null(row.ExpiresBy);
        // Cinco dias pedem 8 a menos.
        Assert.Equal(16m, HubPlanner.Plan(Product(), Week, [], Today, 5).Need);
    }

    [Fact]
    public void LotsThatExpireDuringTheCoverageDoNotCount()
    {
        // Destinos vazios: o 1059 entrega 36 na semana. Com 30 que duram, pede 6.
        var lasting = HubPlanner.Plan(Product(), [Lot(Hub, "H1", 90, 30), Lot(Caf, "C1", 100, 50)], [], Today, 7);
        Assert.Equal((36m, 6m, (DateOnly?)null), (lasting.Target, lasting.Need, lasting.ExpiresBy));
        // Os 30 vencem amanhã: só os 12 que chegam aos destinos até lá servem, e a sobra deles também vence depois de amanhã.
        var expiring = HubPlanner.Plan(Product(), [Lot(Hub, "H0", 1, 30), Lot(Caf, "C1", 100, 50)], [], Today, 7);
        Assert.Equal((30m, 28m, Today.AddDays(1)), (expiring.Usable, expiring.Need, expiring.ExpiresBy!.Value));
        Assert.Equal("999:28[C1=28]", Lines(expiring));
    }

    [Fact]
    public void MaterialsGoToTheWarehouseAndUntypedProductsWaitForAType()
    {
        DailyPlanner.Balance[] lots = [.. Week, Lot(Warehouse, "W", 100, 50)];
        Assert.Equal("996:24[W=24]", Lines(HubPlanner.Plan(Product(ProductKind.Material), lots, [], Today, 7)));
        var untyped = HubPlanner.Plan(Product(kind: null), lots, [], Today, 7);
        Assert.Equal(("?:24[]", ReplenishmentStatus.Replenish, 0m), (Lines(untyped), untyped.Status, untyped.Shortfall));
        var missing = HubPlanner.Plan(Product(), [Lot(Hub, "H1", 90, 10), Lot(Caf, "C1", 100, 20)], [], Today, 7);
        Assert.Equal(("999:20[C1=20]", ReplenishmentStatus.Partial, 6m), (Lines(missing), missing.Status, missing.Shortfall));
        var none = HubPlanner.Plan(Product(), [Lot(Hub, "H1", 90, 10)], [], Today, 7);
        Assert.Equal((ReplenishmentStatus.NoStock, 26m), (none.Status, none.Shortfall));
    }

    [Fact]
    public void TheHubKeepsItsManualMinimum()
    {
        var row = HubPlanner.Plan(Product(minimums: new() { [Hub] = 15 }), Week, [], Today, 7);
        // Depois da semana o 1059 fica sem nada; o pedido repõe também os 15 do mínimo.
        Assert.Equal((15m, 49m, 39m, "999:39[C1=39]"), (row.Minimum!.Value, row.Target, row.Need, Lines(row)));
        var spare = HubPlanner.Plan(Product(minimums: new() { [Hub] = 15 }),
            [Lot(Pharmacy, "A", 90, 2), Lot(Hub, "H1", 90, 40), Lot(Caf, "C1", 100, 50)], [], Today, 7);
        Assert.Equal((49m, 9m), (spare.Target, spare.Need));
        // Produto só do 1059, sem consumo nos destinos: vale o mínimo.
        var hubOnly = HubPlanner.Plan(Product(pharmacy: null, surgical: null, minimums: new() { [Hub] = 10 }, destinations: []),
            [Lot(Hub, "H1", 90, 4), Lot(Caf, "C1", 100, 50)], [], Today, 7);
        Assert.Equal((10m, 6m, ReplenishmentStatus.Replenish, (decimal?)null), (hubOnly.Target, hubOnly.Need, hubOnly.Status, hubOnly.Daily));
        Assert.Equal(ReplenishmentStatus.NoConsumption,
            HubPlanner.Plan(Product(pharmacy: null, surgical: null, destinations: []), [], [], Today, 7).Status);
    }

    [Fact]
    public void PicksForTheHubCloseTheOrderAndPicksFromItOnlyMoveStock()
    {
        var done = HubPlanner.Plan(Product(), Week, [Pick(Hub, Caf, new ReplenishmentLot("C1", Today.AddDays(100), 24))], Today, 7);
        Assert.Equal((ReplenishmentStatus.Separated, "999:24[C1=24]*", 24m), (done.Status, Lines(done), done.Need));

        // Separaram 4 do 1059 para o 997: saem do 1059 e entram no 997, e o pedido não muda.
        var moved = HubPlanner.Plan(Product(), Week, [Pick(Pharmacy, Hub, new ReplenishmentLot("H1", Today.AddDays(90), 4))], Today, 7);
        Assert.Equal((6m, 30m, 24m, "999:24[C1=24]"), (moved.Usable, moved.Target, moved.Need, Lines(moved)));

        // A CAF mandou 20 direto para o 998: os lotes saem da CAF e o 998 passa a semana sem o 1059; só o 997 conta.
        var direct = HubPlanner.Plan(Product(), Week, [Pick(Surgical, Caf, new ReplenishmentLot("C1", Today.AddDays(100), 20))], Today, 7);
        Assert.Equal((15m, "999:15[C1=15]"), (direct.Need, Lines(direct)));
    }

    [Fact]
    public void ReportsStockedHubProducts()
    {
        var row = HubPlanner.Plan(Product(), [Lot(Hub, "H1", 90, 100)], [], Today, 7);
        Assert.Equal((ReplenishmentStatus.Stocked, 0m, 36m, 25m), (row.Status, row.Need, row.Target, row.Coverage!.Value));
        Assert.Empty(row.Lines);
    }

    private static DailyProduct Row(int id, ProductKind? kind, decimal target, decimal usable, decimal need,
        ReplenishmentStatus status = ReplenishmentStatus.Replenish, decimal? coverage = null, decimal picked = 0, string? name = null) =>
        new(id, id.ToString("0000"), name ?? $"PRODUTO {id:00}", "UN", kind, false, usable, null, null, null, null, target, need, coverage,
            status, picked > 0 ? [new(Hub, picked, [], new(Guid.NewGuid(), DateTimeOffset.UnixEpoch, "farmacia"))] : [], 0, false, null);

    [Fact]
    public void GroupsEachStockByTypeAndCoverage()
    {
        var pharmacy = ReplenishmentIndicatorRules.Coverage(Pharmacy, [
            Row(1, ProductKind.Medication, 20, 25, 0, ReplenishmentStatus.Stocked),
            Row(2, ProductKind.Medication, 20, 15, 5),
            Row(3, ProductKind.Medication, 20, 5, 15),
            Row(4, ProductKind.Medication, 20, 0, 20, ReplenishmentStatus.NoStock),
            Row(5, ProductKind.Medication, 20, 0, 20, ReplenishmentStatus.Separated, picked: 20),
            Row(6, ProductKind.Material, 0, 3, 0, ReplenishmentStatus.NoConsumption),
            Row(7, ProductKind.Material, 20, 5, 15, picked: 10),
        ]);
        Assert.Equal((1, 2), (pharmacy.CriticalBelow, pharmacy.RegularFrom));
        // Sem tipo só aparece quando há produto sem tipo.
        Assert.Equal([ProductKind.Medication, ProductKind.Solution, ProductKind.Material], pharmacy.Kinds.Select(k => k.Kind));
        // Separado conta como estoque: o 5 completou a meta; o 7 tem 5 + 10 de 20, abaixo da meta mas acima da metade.
        Assert.Equal(new CoverageBands(ProductKind.Medication, 1, 1, 1, 2, 0), pharmacy.Kinds[0]);
        Assert.Equal(new CoverageBands(ProductKind.Solution, 0, 0, 0, 0, 0), pharmacy.Kinds[1]);
        Assert.Equal(new CoverageBands(ProductKind.Material, 0, 0, 1, 0, 1), pharmacy.Kinds[2]);

        // No 1059, crítico é cobrir menos de 2 dos 7 da meta.
        var hub = ReplenishmentIndicatorRules.Coverage(Hub, [Row(1, null, 35, 30, 26), Row(2, null, 35, 12, 23)]);
        Assert.Equal((2, 7, 4), (hub.CriticalBelow, hub.RegularFrom, hub.Kinds.Length));
        Assert.Equal(new CoverageBands(null, 0, 1, 1, 0, 0), hub.Kinds[3]);
    }

    [Fact]
    public void PrioritizesTheLowestCoverageAmongProductsToReplenish()
    {
        var sites = new[]
        {
            new DailySite(Pharmacy, [
                Row(1, null, 20, 0, 20, ReplenishmentStatus.Replenish, 0, name: "B"),
                Row(2, null, 20, 0, 20, ReplenishmentStatus.NoStock, 0, name: "C"),
                Row(3, null, 20, 10, 10, ReplenishmentStatus.Replenish, 1, name: "A"),
                Row(4, null, 20, 0, 20, ReplenishmentStatus.Separated, 0, picked: 20),
                Row(5, null, 20, 30, 0, ReplenishmentStatus.Stocked, 3),
            ]),
            new DailySite(Surgical, [
                Row(1, null, 6, 0, 6, ReplenishmentStatus.Partial, 0, name: "B"),
                Row(6, null, 6, 0, 6, ReplenishmentStatus.Replenish, null, name: "D"),
            ]),
        };
        var priorities = ReplenishmentIndicatorRules.Priorities(sites);
        // Mesma cobertura: sem saldo, parcial e repor, nessa ordem. Sem consumo (cobertura vazia) vai para o fim.
        Assert.Equal(["997:2", "998:1", "997:1", "997:3", "998:6"], priorities.Select(p => $"{p.Site}:{p.ItemId}"));

        var many = new DailySite(Pharmacy, [.. Enumerable.Range(1, 12).Select(i => Row(i, null, 20, i, 20 - i, coverage: i / 10m))]);
        // A lista vai inteira: a tela corta depois do filtro por tipo e espécie.
        Assert.Equal(12, ReplenishmentIndicatorRules.Priorities([many]).Length);
    }

    [Fact]
    public void HistoryComparesEachMirrorWithTodaysTargets()
    {
        var sites = new[]
        {
            new DailySite(Pharmacy, [Row(1, null, 10, 3, 7), Row(2, null, 4, 4, 0, ReplenishmentStatus.Stocked), Row(3, null, 0, 0, 0)]),
            new DailySite(Surgical, [Row(1, null, 2, 0, 2)]),
        };
        HashSet<DateOnly> mirrors = [Today.AddDays(-1), Today];
        ReplenishmentIndicatorRules.DayStock[] stock =
        [
            new(Today.AddDays(-1), Pharmacy, 1, 12), new(Today.AddDays(-1), Pharmacy, 2, 1), new(Today.AddDays(-1), Surgical, 1, 2),
            new(Today, Pharmacy, 1, 3), new(Today, Pharmacy, 2, 4),
        ];
        ReplenishmentIndicatorRules.DayPick[] picks =
        [
            new(Today, Pharmacy, Hub, 1), new(Today, Pharmacy, Caf, 1), new(Today, Pharmacy, Hub, 2), new(Today, Pharmacy, Hub, 2),
            new(Today.AddDays(-2), Surgical, Caf, 1),
        ];
        var history = ReplenishmentIndicatorRules.History(Today, mirrors, sites, stock, picks);
        Assert.Equal(2 * ReplenishmentIndicatorRules.HistoryDays, history.Length);
        Assert.Equal(Today.AddDays(1 - ReplenishmentIndicatorRules.HistoryDays), history[0].Day);
        SupplyDay Day(int offset, string site) => history.Single(h => h.Day == Today.AddDays(offset) && h.Site == site);
        Assert.Equal(new SupplyDay(Today.AddDays(-1), Pharmacy, 2, 1, 0, 0), Day(-1, Pharmacy));
        Assert.Equal(new SupplyDay(Today, Pharmacy, 2, 1, 2, 1), Day(0, Pharmacy));
        Assert.Equal(new SupplyDay(Today.AddDays(-1), Surgical, 1, 1, 0, 0), Day(-1, Surgical));
        Assert.Equal(new SupplyDay(Today, Surgical, 1, 0, 0, 0), Day(0, Surgical));
        // Dia sem espelho: sem saldo para comparar, mas as separações contam.
        Assert.Equal(new SupplyDay(Today.AddDays(-2), Surgical, null, null, 0, 1), Day(-2, Surgical));
    }
}
