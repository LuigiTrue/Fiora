using Microsoft.EntityFrameworkCore;
using Fiora.Domain.Entities;
using Fiora.Services.Replenishment;
using Xunit;

namespace Fiora.Consumption.Tests;

/// <summary>Sugestão diária do 997 e do 998 com dados sintéticos. Ver docs/reposicao.md.</summary>
public class DailyReplenishmentTests(ConsumptionDatabase database) : IClassFixture<ConsumptionDatabase>
{
    private static readonly DateOnly Today = new(2026, 12, 19);
    private const string Pharmacy = "997", Surgical = "998", Hub = "1059", Caf = "999", Warehouse = "996";

    private static DailyPlanner.Product Product(ProductKind? kind = ProductKind.Medication, decimal? pharmacy = 10, decimal? surgical = null,
        decimal step = 1, Dictionary<string, decimal>? minimums = null, bool mismatch = false)
    {
        var rates = new Dictionary<string, SiteRate>();
        if (pharmacy != null || mismatch) rates[Pharmacy] = new(pharmacy, null, mismatch);
        if (surgical != null) rates[Surgical] = new(surgical, null, false);
        var destinations = surgical == null ? new[] { Pharmacy } : [Pharmacy, Surgical];
        return new(1, "0001", "DIPIRONA 500MG/ML 2ML", step == 1 ? "AMP" : "mL", kind, false, step, rates, minimums ?? [], destinations);
    }

    private static DailyPlanner.Balance Lot(string site, string batch, int days, decimal quantity) => new(site, batch, Today.AddDays(days), quantity);

    private static DailyPlanner.Pick Pick(string destination, string source, params ReplenishmentLot[] lots) =>
        new(Guid.NewGuid(), destination, source, lots.Sum(l => l.Quantity), lots, DateTimeOffset.UnixEpoch, "farmacia");

    private static string Lines(DailyProduct row) =>
        string.Join(" + ", row.Lines.Select(l => $"{l.Source ?? "?"}:{l.Quantity:0.###}[{string.Join(",", l.Lots.Select(x => $"{x.Batch}={x.Quantity:0.###}"))}]{(l.Pick != null ? "*" : "")}"));

    [Fact]
    public void CoversTwoDaysFromTheHubFirstThenTheCafInFefoOrder()
    {
        var row = DailyPlanner.Plan(Product(), [
            Lot(Pharmacy, "L0", 30, 3), Lot(Hub, "B", 90, 5), Lot(Hub, "A", 40, 3), Lot(Hub, "OLD", -1, 50),
            Lot(Caf, "C2", 200, 40), Lot(Caf, "C1", 100, 4), Lot(Warehouse, "W", 10, 99)], [], Today)[Pharmacy];
        // Meta de 2 dias × 10 = 20; utilizável 3; faltam 17: 8 do 1059 (A vence antes de B) e 9 da CAF (C1 antes de C2).
        Assert.Equal((20m, 3m, 17m, ReplenishmentStatus.Replenish, 0.3m), (row.Target, row.Usable, row.Need, row.Status, row.Coverage!.Value));
        Assert.Equal("1059:8[A=3,B=5] + 999:9[C1=4,C2=5]", Lines(row));
    }

    [Fact]
    public void MaterialsGoToTheWarehouseAndUntypedProductsWaitForAType()
    {
        var material = DailyPlanner.Plan(Product(ProductKind.Material), [Lot(Caf, "C", 30, 50), Lot(Warehouse, "W", 30, 50)], [], Today)[Pharmacy];
        Assert.Equal("996:20[W=20]", Lines(material));
        var untyped = DailyPlanner.Plan(Product(kind: null), [Lot(Hub, "H", 30, 6), Lot(Caf, "C", 30, 50)], [], Today)[Pharmacy];
        Assert.Equal("1059:6[H=6] + ?:14[]", Lines(untyped));
        Assert.Equal((ReplenishmentStatus.Replenish, 0m), (untyped.Status, untyped.Shortfall));
    }

    [Fact]
    public void ShortfallIsWhatNoSourceHas()
    {
        var partial = DailyPlanner.Plan(Product(), [Lot(Hub, "H", 30, 6)], [], Today)[Pharmacy];
        Assert.Equal((ReplenishmentStatus.Partial, 14m), (partial.Status, partial.Shortfall));
        var none = DailyPlanner.Plan(Product(), [], [], Today)[Pharmacy];
        Assert.Equal((ReplenishmentStatus.NoStock, 20m, 0), (none.Status, none.Shortfall, none.Lines.Length));
    }

    [Fact]
    public void TheEmptierStockGetsTheHubFirst()
    {
        // 997: meta 20 e 15 utilizáveis (75%); 998: meta 10 e nada (0%). O 998 recebe primeiro os 8 do 1059.
        var plan = DailyPlanner.Plan(Product(pharmacy: 10, surgical: 5), [Lot(Pharmacy, "P", 30, 15), Lot(Hub, "H", 30, 8), Lot(Caf, "C", 30, 100)], [], Today);
        Assert.Equal("1059:8[H=8] + 999:2[C=2]", Lines(plan[Surgical]));
        Assert.Equal("999:5[C=5]", Lines(plan[Pharmacy]));
    }

    [Fact]
    public void PicksLeaveTheHubAndTheNeedUntilTheNextMirror()
    {
        // Separaram 5 dos 8 sugeridos do 1059: o que falta vai à CAF; o 998 não conta com os 5 já tirados do lote H1.
        var picks = new[] { Pick(Pharmacy, Hub, new ReplenishmentLot("H1", Today.AddDays(30), 5)) };
        var plan = DailyPlanner.Plan(Product(pharmacy: 10, surgical: 5), [Lot(Hub, "H1", 30, 5), Lot(Hub, "H2", 60, 3), Lot(Caf, "C", 30, 100)], picks, Today);
        Assert.Equal("1059:5[H1=5]* + 999:15[C=15]", Lines(plan[Pharmacy]));
        Assert.Equal("1059:3[H2=3] + 999:7[C=7]", Lines(plan[Surgical]));

        var done = DailyPlanner.Plan(Product(), [Lot(Hub, "H", 30, 50)], [Pick(Pharmacy, Hub, new ReplenishmentLot("H", Today.AddDays(30), 20))], Today)[Pharmacy];
        Assert.Equal((ReplenishmentStatus.Separated, "1059:20[H=20]*"), (done.Status, Lines(done)));

        // Lote que não está no espelho sai da origem pela ordem FEFO.
        var unknown = DailyPlanner.Plan(Product(pharmacy: 10, surgical: 5), [Lot(Hub, "H1", 30, 5), Lot(Hub, "H2", 60, 30)],
            [Pick(Pharmacy, Hub, new ReplenishmentLot("X9", null, 20))], Today);
        Assert.Equal("1059:10[H2=10]", Lines(unknown[Surgical]));
    }

    [Fact]
    public void RoundsUpToTheUnitOrThePackage()
    {
        var soro = DailyPlanner.Plan(Product(ProductKind.Solution, pharmacy: 60, step: 100), [Lot(Pharmacy, "P", 30, 20), Lot(Hub, "H", 30, 250)], [], Today)[Pharmacy];
        // Meta 120 mL, utilizável 20: faltam 100 mL, um frasco. O lote de 250 mL entrega frascos inteiros.
        Assert.Equal((100m, "1059:100[H=100]"), (soro.Need, Lines(soro)));
        var fraction = DailyPlanner.Plan(Product(pharmacy: 0.3m), [], [], Today)[Pharmacy];
        Assert.Equal((0.6m, 1m), (fraction.Target, fraction.Need));
        Assert.Equal(500m, DailyPlanner.Step("mL", "SORO FISIOLOGICO 0,9% 500ML", null));
        Assert.Equal(250m, DailyPlanner.Step("mL", "SORO FISIOLOGICO 0,9% 500ML", 250));
        Assert.Equal(1m, DailyPlanner.Step("FR", "SORO FISIOLOGICO 0,9% 500ML", null));
    }

    [Fact]
    public void ManualMinimumWinsWhenLarger()
    {
        var row = DailyPlanner.Plan(Product(pharmacy: 0, minimums: new() { [Pharmacy] = 6 }), [Lot(Hub, "H", 30, 50)], [], Today)[Pharmacy];
        Assert.Equal((6m, 6m, 6m), (row.Minimum!.Value, row.Target, row.Need));
    }

    [Fact]
    public void ReportsStockedProductsAndMissingConsumption()
    {
        Assert.Equal(ReplenishmentStatus.Stocked, DailyPlanner.Plan(Product(), [Lot(Pharmacy, "P", 30, 25)], [], Today)[Pharmacy].Status);
        Assert.Equal(ReplenishmentStatus.NoConsumption, DailyPlanner.Plan(Product(pharmacy: null), [], [], Today)[Pharmacy].Status);
        var mismatch = DailyPlanner.Plan(Product(pharmacy: null, mismatch: true), [], [], Today)[Pharmacy];
        Assert.Equal((ReplenishmentStatus.UnitMismatch, true), (mismatch.Status, mismatch.UnitMismatch));
        // Lote vencido no próprio estoque não conta; o que vence dentro da cobertura é avisado.
        var expiring = DailyPlanner.Plan(Product(), [Lot(Pharmacy, "V", -1, 30), Lot(Pharmacy, "P", 1, 4)], [], Today)[Pharmacy];
        Assert.Equal((4m, 16m, Today.AddDays(1)), (expiring.Usable, expiring.Need, expiring.ExpiresBy!.Value));
    }

    [Fact]
    public void CoversClosedMonthsOfTheLastYear()
    {
        var imported = Enumerable.Range(0, 14).Select(i => new DateOnly(2025, 11, 1).AddMonths(i)).ToList();
        var months = ConsumptionRates.Cover(Today, imported, new Dictionary<DateOnly, DateOnly>
        {
            [new(2026, 11, 1)] = new(2026, 11, 20), [new(2026, 10, 1)] = new(2026, 11, 3), [new(2026, 9, 1)] = new(2026, 9, 1),
        });
        // Fica de fora: nov/2025 (mais de 12 meses), dez/2026 (corrente) e set/2026 (importado no dia 1).
        Assert.Equal(11, months.Count);
        Assert.Equal((new DateOnly(2025, 12, 1), 31), (months[0].Month, months[0].Days));
        Assert.Equal((new DateOnly(2026, 11, 1), 19), (months[^1].Month, months[^1].Days));
        Assert.Equal(31, months.Single(m => m.Month == new DateOnly(2026, 10, 1)).Days);
        var window = ConsumptionRates.Window(Today, months);
        Assert.Equal((new DateOnly(2025, 12, 1), new DateOnly(2026, 11, 30), 11, 2, 1),
            (window.From!.Value, window.Through!.Value, window.Months, window.RecentMonths, window.PartialMonths));
    }

    [Fact]
    public void AttributesSectorsAndTakesTheHigherAverage()
    {
        var months = Enumerable.Range(0, 12).Select(i => new CoveredMonth(new DateOnly(2025, 12, 1).AddMonths(i), 30)).ToList();
        var uses = months.SelectMany(m => new[]
        {
            new SectorUse("0001", m.Month, "12 UTI ADULTO", m.Month >= new DateOnly(2026, 9, 1) ? 90 : 30),
            new SectorUse("0001", m.Month, "40 CENTRO CIRURGICO", 60),
            new SectorUse("0001", m.Month, "80 FARMACIA CENTRAL", 999),
        }).ToList();
        string? Destination(string sector) => ConsumptionSectors.Destination(sector, true, true, []);
        var rates = ConsumptionRates.Rates(Today, months, uses, Destination, new Dictionary<DateOnly, string?>(), "AMP", null, [Pharmacy, Surgical]);
        // UTI: 1/dia em 9 meses e 3/dia nos 3 últimos; vale a média recente. Centro cirúrgico: 2/dia. Farmácia fica de fora.
        Assert.Equal(3m, rates[Pharmacy].Daily);
        Assert.Equal(1.5m, rates[Pharmacy].Annual);
        Assert.Equal(2m, rates[Surgical].Daily);

        // Caixa convertida pela regra do espelho; unidade sem conversão tira o mês da conta e avisa.
        var units = new Dictionary<DateOnly, string?> { [months[0].Month] = "CX", [months[1].Month] = "FR" };
        var converted = ConsumptionRates.Rates(Today, months.Take(2).ToList(), uses, Destination, units, "AMP", new UnitRule("CX", 10), [Pharmacy]);
        Assert.Equal((10m, true), (converted[Pharmacy].Daily!.Value, converted[Pharmacy].UnitMismatch));
        Assert.Null(ConsumptionRates.Factor("FR", "AMP", new UnitRule("CX", 10)));
        Assert.Equal(1m, ConsumptionRates.Factor("Unidade", "UN", null));
    }

    [Theory]
    [InlineData("997", "1059", null)]
    [InlineData("1059", "999", null)]
    [InlineData("1059", "1059", "origem válida")]
    [InlineData("997", "997", "origem válida")]
    [InlineData("2000", "1059", "origem válida")]
    public void ValidatesSites(string destination, string source, string? error)
    {
        var message = ReplenishmentPlanService.Validate(new(Guid.NewGuid(), destination, source, 1, "UN", [new("L1", 2)]));
        if (error == null) Assert.Null(message);
        else Assert.Contains(error, message);
    }

    [Fact]
    public void ValidatesLots()
    {
        PickInput Input(params PickLotInput[] lots) => new(Guid.NewGuid(), Pharmacy, Hub, 1, "UN", lots);
        Assert.Contains("lotes", ReplenishmentPlanService.Validate(Input()));
        Assert.Contains("número", ReplenishmentPlanService.Validate(Input(new PickLotInput(" ", 1))));
        Assert.Contains("três casas", ReplenishmentPlanService.Validate(Input(new PickLotInput("L1", 0))));
        Assert.Contains("três casas", ReplenishmentPlanService.Validate(Input(new PickLotInput("L1", 1.0001m))));
        Assert.Contains("uma vez", ReplenishmentPlanService.Validate(Input(new PickLotInput("L1", 1), new PickLotInput(" L1", 2))));
        Assert.Null(ReplenishmentPlanService.Validate(Input(new PickLotInput("L1", 1), new PickLotInput("L2", 2.5m))));
    }

    [PostgresFact]
    public async Task PlansLinkedProductsAndRecordsPicks()
    {
        var mirror = new DateTime(2026, 12, 19, 9, 0, 0, DateTimeKind.Utc);
        var (dipirona, morfina, _, soro, _, _) = await SeedAsync(mirror);

        var clock = new MutableClock { Now = new DateTimeOffset(2026, 12, 19, 13, 0, 0, TimeSpan.Zero) };
        var service = new ReplenishmentPlanService(database, clock);
        var token = CancellationToken.None;
        var plan = await service.DailyAsync(true, token);
        Assert.Equal((Today, 2, 12, 3, 1, 1), (plan.Today, plan.CoverageDays, plan.Consumption.Months, plan.Consumption.RecentMonths, plan.Controlled, plan.Direct));
        var pharmacy = plan.Sites.Single(s => s.Code == Pharmacy).Products;
        var surgical = plan.Sites.Single(s => s.Code == Surgical).Products;
        Assert.Equal(["0003", "0001"], pharmacy.Select(p => p.Code));
        Assert.Equal(["0001", "0004"], surgical.Select(p => p.Code).Order());

        // 998: meta 4 e nada no estoque (0%) recebe o 1059 antes do 997 (meta 10 e 4 utilizáveis, 40%).
        var dip998 = surgical.Single(p => p.Code == "0001");
        Assert.Equal((2m, 4m, "1059:4[D1=4]"), (dip998.Daily!.Value, dip998.Need, Lines(dip998)));
        var dip997 = pharmacy.Single(p => p.Code == "0001");
        Assert.Equal((5m, 4m, 6m, "1059:6[D1=2,D2=4]", true), (dip997.Daily!.Value, dip997.Usable, dip997.Need, Lines(dip997), dip997.Review));
        Assert.Equal(new DateOnly(2027, 3, 1), dip997.Lines[0].Lots[0].Expiry);
        var gloves = pharmacy.Single(p => p.Code == "0003");
        Assert.Equal((ProductKind.Material, 20m, $"996:20[{Batch.Untracked}=20]"), (gloves.Kind!.Value, gloves.Need, Lines(gloves)));
        var saline = surgical.Single(p => p.Code == "0004");
        Assert.Equal((ProductKind.Solution, 30m, "999:30[S1=30]"), (saline.Kind!.Value, saline.Need, Lines(saline)));

        // Separar: grava, repete sem duplicar e recusa dados diferentes, outra separação da mesma linha e controlados.
        var id = Guid.NewGuid();
        PickInput Input(Guid pick, string batch = "D1", decimal quantity = 2) => new(pick, Pharmacy, Hub, dipirona, "AMP",
            [new(batch, quantity), new("D2", 4)]);
        Assert.Equal(204, (await service.PickAsync(Input(id), "farmacia", token)).Status);
        Assert.Equal(204, (await service.PickAsync(Input(id), "farmacia", token)).Status);
        Assert.Equal(409, (await service.PickAsync(Input(id, quantity: 3), "farmacia", token)).Status);
        Assert.Equal(409, (await service.PickAsync(Input(Guid.NewGuid()), "outra", token)).Status);
        Assert.Equal(400, (await service.PickAsync(new(Guid.NewGuid(), Pharmacy, Hub, morfina, "AMP", [new("M1", 1)]), "farmacia", token)).Status);
        Assert.Equal(409, (await service.PickAsync(new(Guid.NewGuid(), Pharmacy, Hub, dipirona, "CX", [new("D1", 1)]), "farmacia", token)).Status);
        Assert.Equal(409, (await service.PickAsync(new(Guid.NewGuid(), Pharmacy, Hub, soro, "FR", [new("S1", 1)]), "farmacia", token)).Status);
        Assert.Equal(404, (await service.PickAsync(new(Guid.NewGuid(), Pharmacy, Hub, 999_999, "UN", [new("X", 1)]), "farmacia", token)).Status);

        plan = await service.DailyAsync(true, token);
        dip997 = plan.Sites.Single(s => s.Code == Pharmacy).Products.Single(p => p.Code == "0001");
        Assert.Equal((ReplenishmentStatus.Separated, "1059:6[D1=2,D2=4]*"), (dip997.Status, Lines(dip997)));
        Assert.Equal(("farmacia", new DateOnly(2027, 3, 1)), (dip997.Lines[0].Pick!.Actor, dip997.Lines[0].Lots[0].Expiry!.Value));

        // Desfazer antes do espelho volta a sugestão; depois de um espelho novo, a separação já não vale nem se desfaz.
        Assert.Equal(204, (await service.UndoAsync(id, token)).Status);
        Assert.Equal(204, (await service.UndoAsync(id, token)).Status);
        Assert.Equal(204, (await service.PickAsync(Input(id = Guid.NewGuid()), "farmacia", token)).Status);
        await using (var db = database.CreateDbContext())
            await db.StockBalances.ExecuteUpdateAsync(b => b.SetProperty(x => x.UpdatedAt, new DateTime(2026, 12, 19, 15, 0, 0, DateTimeKind.Utc)));
        plan = await service.DailyAsync(true, token);
        Assert.Null(plan.Sites.Single(s => s.Code == Pharmacy).Products.Single(p => p.Code == "0001").Lines.Single().Pick);
        Assert.Equal(409, (await service.UndoAsync(id, token)).Status);
        await using (var db = database.CreateDbContext())
            Assert.Equal(1, await db.ReplenishmentPicks.CountAsync());
    }

    [PostgresFact]
    public async Task PlansTheHubAndSummarizesTheDestinations()
    {
        var mirror = new DateTime(2026, 12, 19, 9, 0, 0, DateTimeKind.Utc);
        var seeded = await SeedAsync(mirror);
        await using (var db = database.CreateDbContext())
        {
            StockSnapshot Photo(int day, string site, int item, string batch, decimal quantity, int validity = 90) => new()
            {
                Day = Today.AddDays(day), LocationId = seeded.Sites[site], ItemId = item, BatchNumber = batch,
                Validity = Today.AddDays(validity), Quantity = quantity, Unit = "UN", CapturedAt = mirror,
            };
            // Ontem o 997 tinha dipirona para a meta e a luva vencida; o 998, soro para o mínimo e pouca dipirona.
            db.StockSnapshots.AddRange(
                Photo(-1, Pharmacy, seeded.Dipirona, "D1", 12), Photo(-1, Pharmacy, seeded.Luva, "V0", 50, validity: -2),
                Photo(-1, Surgical, seeded.Dipirona, "D1", 1), Photo(-1, Surgical, seeded.Soro, "S1", 40),
                Photo(0, Pharmacy, seeded.Dipirona, "D1", 4), Photo(-20, Pharmacy, seeded.Dipirona, "D1", 30));
            await db.SaveChangesAsync();
        }
        var clock = new MutableClock { Now = new DateTimeOffset(2026, 12, 19, 13, 0, 0, TimeSpan.Zero) };
        var service = new ReplenishmentPlanService(database, clock);
        var token = CancellationToken.None;

        var hub = await service.HubAsync(7, true, token);
        Assert.Equal((Today, 7, 1, 1, true, mirror), (hub.Today, hub.CoverageDays, hub.Controlled, hub.Direct, hub.Editable, hub.MirrorAt!.Value));
        Assert.Equal(["0003", "0001", "0004"], hub.Products.Select(p => p.Code));
        // 997 (5 por dia) e 998 (2 por dia) por 7 dias, mais as metas no fim (14), menos os 4 do 997: o 1059 entrega 59.
        // Ele tem 16; a CAF manda 43.
        var dipirona = hub.Products.Single(p => p.Code == "0001");
        Assert.Equal((16m, 7m, 59m, 43m, 2.3m, "999:43[D3=43]"),
            (dipirona.Usable, dipirona.Daily!.Value, dipirona.Target, dipirona.Need, dipirona.Coverage!.Value, Lines(dipirona)));
        var gloves = hub.Products.Single(p => p.Code == "0003");
        Assert.Equal((90m, $"996:90[{Batch.Untracked}=90]"), (gloves.Need, Lines(gloves)));
        var saline = hub.Products.Single(p => p.Code == "0004");
        Assert.Equal((30m, "999:30[S1=30]", (decimal?)null, (decimal?)null), (saline.Need, Lines(saline), saline.Coverage, saline.Minimum));
        Assert.Equal(15m, (await service.HubAsync(3, false, token)).Products.Single(p => p.Code == "0001").Need);

        // O pedido marcado vira linha separada; a separação do 1059 para o 997 só move o estoque e o pedido continua o mesmo.
        Assert.Equal(204, (await service.PickAsync(new(Guid.NewGuid(), Hub, Caf, seeded.Dipirona, "AMP", [new("D3", 43)]), "farmacia", token)).Status);
        Assert.Equal(204, (await service.PickAsync(new(Guid.NewGuid(), Pharmacy, Hub, seeded.Dipirona, "AMP", [new("D1", 2), new("D2", 4)]),
            "farmacia", token)).Status);
        dipirona = (await service.HubAsync(7, true, token)).Products.Single(p => p.Code == "0001");
        Assert.Equal((ReplenishmentStatus.Separated, 10m, 43m, "999:43[D3=43]*"), (dipirona.Status, dipirona.Usable, dipirona.Need, Lines(dipirona)));
        var daily = await service.DailyAsync(true, token);
        Assert.Equal("1059:4[D1=4]", Lines(daily.Sites.Single(s => s.Code == Surgical).Products.Single(p => p.Code == "0001")));

        var indicators = await service.IndicatorsAsync(token);
        Assert.Equal((Today, mirror, 14), (indicators.Today, indicators.MirrorAt!.Value, indicators.HistoryDays));
        Assert.Equal([Pharmacy, Surgical, Hub], indicators.Stocks.Select(s => s.Site));
        string Bands(string site) => string.Join(" ", indicators.Stocks.Single(s => s.Site == site).Kinds
            .Select(k => $"{k.Kind}:{k.Empty}/{k.Critical}/{k.Attention}/{k.Regular}/{k.NoConsumption}"));
        // A dipirona separada conta como abastecida no 997 e no 1059.
        Assert.Equal("Medication:0/0/0/1/0 Solution:0/0/0/0/0 Material:1/0/0/0/0", Bands(Pharmacy));
        Assert.Equal("Medication:1/0/0/0/0 Solution:1/0/0/0/0 Material:0/0/0/0/0", Bands(Surgical));
        Assert.Equal("Medication:0/0/0/1/0 Solution:1/0/0/0/0 Material:1/0/0/0/0", Bands(Hub));

        // A Visão geral lê só as faixas do 997 e do 998, com os mesmos números.
        var levels = await service.LevelsAsync(token);
        Assert.Equal([Pharmacy, Surgical], levels.Select(l => l.Site));
        foreach (var level in levels) Assert.Equal(indicators.Stocks.Single(s => s.Site == level.Site).Kinds, level.Kinds);

        // Espelhos de ontem e de hoje contra as metas de hoje; a separação de hoje para o 997 saiu do 1059.
        Assert.Equal(28, indicators.History.Length);
        SupplyDay Day(int offset, string site) => indicators.History.Single(h => h.Day == Today.AddDays(offset) && h.Site == site);
        Assert.Equal(new SupplyDay(Today.AddDays(-1), Pharmacy, 2, 1, 0, 0), Day(-1, Pharmacy));
        Assert.Equal(new SupplyDay(Today.AddDays(-1), Surgical, 2, 1, 0, 0), Day(-1, Surgical));
        Assert.Equal(new SupplyDay(Today, Pharmacy, 2, 0, 1, 0), Day(0, Pharmacy));
        Assert.Equal(new SupplyDay(Today, Surgical, 2, 0, 0, 0), Day(0, Surgical));
        Assert.Equal(new SupplyDay(Today.AddDays(-2), Pharmacy, null, null, 0, 0), Day(-2, Pharmacy));

        Assert.Equal(["998:0001", "997:0003", "998:0004"], indicators.Priorities.Select(p => $"{p.Site}:{p.Code}"));
    }

    [PostgresFact]
    public async Task ReportsAlertsAndCountsInTheThreeStocks()
    {
        var mirror = new DateTime(2026, 12, 19, 9, 0, 0, DateTimeKind.Utc);
        var seeded = await SeedAsync(mirror);
        int orphan;
        await using (var db = database.CreateDbContext())
        {
            orphan = await db.Items.Where(i => i.Code == "0006").Select(i => i.Id).SingleAsync();
            var batches = await db.Batches.ToListAsync();
            void Balance(int item, string site, string batch, DateOnly validity, decimal quantity)
            {
                var lot = batches.SingleOrDefault(b => b.ItemId == item && b.BatchNumber == batch);
                if (lot == null) batches.Add(lot = db.Batches.Add(new Batch { ItemId = item, BatchNumber = batch,
                    Validity = validity.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc) }).Entity);
                db.StockBalances.Add(new() { ItemId = item, Batch = lot, LocationId = seeded.Sites[site], Quantity = quantity, UpdatedAt = mirror });
            }
            DateOnly D1 = new(2027, 3, 1), D2 = new(2027, 6, 1), D0 = Today.AddDays(17);
            // Soro vencido no 998 e fora do vínculo no 997; luva com saldo negativo; dipirona que vence antes de acabar no 1059;
            // insulina (abastecimento direto) no 1059; produto sem vínculo no 998 e no 1059.
            Balance(seeded.Soro, Surgical, "S0", Today.AddDays(-9), 5);
            Balance(seeded.Soro, Pharmacy, "S2", Today.AddDays(100), 10);
            Balance(seeded.Luva, Pharmacy, Batch.Untracked, DateOnly.FromDateTime(Batch.NoExpiry), -3);
            Balance(seeded.Dipirona, Hub, "D0", D0, 200);
            Balance(seeded.Direto, Hub, "I1", Today.AddDays(45), 4);
            Balance(seeded.Direto, Pharmacy, "I1", Today.AddDays(45), 10);
            Balance(orphan, Surgical, "X1", Today.AddDays(200), 2);
            Balance(orphan, Hub, "X1", Today.AddDays(200), 3);
            db.MonthlyItemPrices.Add(new() { ProductCode = "0003", ReferenceMonth = new DateOnly(2026, 6, 1), ReportUnit = "CX" });
            StockSnapshot Photo(int day, string site, string batch, DateOnly validity, decimal quantity) => new()
            {
                Day = Today.AddDays(day), LocationId = seeded.Sites[site], ItemId = seeded.Dipirona, BatchNumber = batch,
                Validity = validity, Quantity = quantity, Unit = "AMP", CapturedAt = mirror,
            };
            db.StockSnapshots.AddRange(
                // 997: o D2 saiu duas vezes enquanto o D1, que vence antes, continuava lá. A foto de 10 dias atrás fica fora.
                Photo(-10, Pharmacy, "D1", D1, 20), Photo(-10, Pharmacy, "D2", D2, 20),
                Photo(-2, Pharmacy, "D1", D1, 10), Photo(-2, Pharmacy, "D2", D2, 8),
                Photo(-1, Pharmacy, "D1", D1, 10), Photo(-1, Pharmacy, "D2", D2, 5), Photo(0, Pharmacy, "D1", D1, 4),
                // 998: houve quebra, mas o D1 acabou.
                Photo(-2, Surgical, "D1", D1, 3), Photo(-2, Surgical, "D2", D2, 2), Photo(-1, Surgical, "D1", D1, 3), Photo(-1, Surgical, "D2", D2, 1),
                // 1059: mandou D2 com D1 no estoque; o D0 chegou hoje.
                Photo(-2, Hub, "D1", D1, 6), Photo(-2, Hub, "D2", D2, 12), Photo(-1, Hub, "D1", D1, 6), Photo(-1, Hub, "D2", D2, 12),
                Photo(0, Hub, "D0", D0, 200), Photo(0, Hub, "D1", D1, 6), Photo(0, Hub, "D2", D2, 10));
            LocationStockCheck Check(int item, string site, int day, decimal book, decimal counted) => new()
            {
                Id = Guid.NewGuid(), ItemId = item, StockCode = site, Day = Today.AddDays(day), Book = book, Counted = counted,
                Unit = "AMP", Actor = "farmacia",
            };
            db.AddRange(Check(seeded.Dipirona, Pharmacy, -1, 4, 4), Check(seeded.Dipirona, Pharmacy, -3, 10, 9),
                Check(seeded.Dipirona, Pharmacy, -5, 10, 10), Check(seeded.Dipirona, Pharmacy, -40, 1, 2),
                Check(seeded.Morfina, Pharmacy, -1, 0, 1), Check(seeded.Dipirona, Surgical, -2, 0, 0));
            await db.SaveChangesAsync();
        }
        var clock = new MutableClock { Now = new DateTimeOffset(2026, 12, 19, 13, 0, 0, TimeSpan.Zero) };
        var service = new ReplenishmentPlanService(database, clock);
        var token = CancellationToken.None;

        var alerts = await service.AlertsAsync(token);
        Assert.Equal((Today, mirror, 7, 3, 30, 28, 95), (alerts.Today, alerts.MirrorAt!.Value, alerts.UsageDays, alerts.MirrorDays,
            alerts.ExpiryDays, alerts.AccuracyDays, alerts.AccuracyTarget));
        Assert.Equal((await service.HubAsync(7, false, token)).Products.Count(p => p.Review), alerts.Review);
        Assert.Equal([
            "Expired:998:0004", "FefoOrder:997:0001", "FefoOrder:1059:0001", "ExpiresUnused:1059:0001", "NegativeBalance:997:0003",
            "LowAccuracy:997:0001", "ControlledInHub:1059:0002", "DirectInHub:1059:0005", "UnlinkedBalance:997:0004",
            "UnlinkedBalance:998:0006", "UnlinkedBalance:1059:0006", "UnitMismatch:997:0003"],
            alerts.Alerts.Select(a => $"{a.Kind}:{a.Site}:{a.Code}"));
        ReplenishmentAlert Find(ReplenishmentAlertKind kind, string site) => alerts.Alerts.Single(a => a.Kind == kind && a.Site == site);
        string Lots(ReplenishmentAlert alert) =>
            string.Join(",", alert.Lots.Select(l => $"{l.Batch}={l.Quantity:0.###}{(l.Left is decimal left ? $"/{left:0.###}" : "")}"));
        Assert.Equal((ReplenishmentAlertLevel.Critical, "S0=5"), (Find(ReplenishmentAlertKind.Expired, Surgical).Level, Lots(Find(ReplenishmentAlertKind.Expired, Surgical))));
        // A última saída fora de ordem no 997 foi hoje (os 5 do D2); o D1 ainda tem 4.
        var fefo = Find(ReplenishmentAlertKind.FefoOrder, Pharmacy);
        Assert.Equal(("D2=5", Today, new ReplenishmentAlertLot("D1", D1Expiry, 4)), (Lots(fefo), fefo.Day!.Value, fefo.First));
        fefo = Find(ReplenishmentAlertKind.FefoOrder, Hub);
        Assert.Equal(("D2=2", Today, new ReplenishmentAlertLot("D1", D1Expiry, 6)), (Lots(fefo), fefo.Day!.Value, fefo.First));
        // 1059: 7 por dia (5 do 997 e 2 do 998) por 18 dias levam 126 do D0; sobram 74.
        var unused = Find(ReplenishmentAlertKind.ExpiresUnused, Hub);
        Assert.Equal(("D0=200/74", 74m, 7m), (Lots(unused), unused.Amount!.Value, unused.Rate!.Value));
        Assert.Equal($"{Batch.Untracked}=-3", Lots(Find(ReplenishmentAlertKind.NegativeBalance, Pharmacy)));
        var accuracy = Find(ReplenishmentAlertKind.LowAccuracy, Pharmacy);
        Assert.Equal((3, 2), (accuracy.Checks!.Value, accuracy.Matches!.Value));
        Assert.Equal((50m, "M1=50"), (Find(ReplenishmentAlertKind.ControlledInHub, Hub).Amount!.Value, Lots(Find(ReplenishmentAlertKind.ControlledInHub, Hub))));
        Assert.Equal(4m, Find(ReplenishmentAlertKind.DirectInHub, Hub).Amount!.Value);
        Assert.Equal((10m, "PRODUTO SEM VINCULO"), (Find(ReplenishmentAlertKind.UnlinkedBalance, Pharmacy).Amount!.Value,
            Find(ReplenishmentAlertKind.UnlinkedBalance, Hub).Name));

        // Contagens: o 997 lista os produtos com estoque padrão vinculados a ele; o 1059, os vinculados a qualquer um dos três.
        var checks = new StockCheckService(database, clock);
        var sheet = await checks.SheetAsync(Pharmacy, token);
        Assert.Equal((Pharmacy, Today.AddDays(-27), Today), (sheet.Stock, sheet.From, sheet.Today));
        Assert.Equal(["0001:4:3/2", "0005:10:0/0", "0003:-3:0/0", "0002:0:1/0"],
            sheet.Items.Select(i => $"{i.Code}:{i.Balance:0.###}:{i.Checks}/{i.Matches}"));
        Assert.Equal(["0001:216", "0005:4", "0003:0", "0002:50", "0004:0"],
            (await checks.SheetAsync(Hub, token)).Items.Select(i => $"{i.Code}:{i.Balance:0.###}"));

        var id = Guid.NewGuid();
        Assert.Equal(204, await checks.CountAsync(Pharmacy, new(id, seeded.Dipirona, 4, 4, "AMP"), "farmacia", token));
        Assert.Equal(204, await checks.CountAsync(Pharmacy, new(id, seeded.Dipirona, 4, 4, "AMP"), "farmacia", token));
        Assert.Equal(409, await checks.CountAsync(Pharmacy, new(id, seeded.Dipirona, 4, 3, "AMP"), "farmacia", token));
        Assert.Equal(409, await checks.CountAsync(Pharmacy, new(Guid.NewGuid(), seeded.Dipirona, 5, 4, "AMP"), "farmacia", token));
        Assert.Equal(409, await checks.CountAsync(Pharmacy, new(Guid.NewGuid(), seeded.Dipirona, 4, 4, "CX"), "farmacia", token));
        Assert.Equal(404, await checks.CountAsync(Pharmacy, new(Guid.NewGuid(), seeded.Soro, 10, 10, "FR"), "farmacia", token));
        Assert.Equal(404, await checks.CountAsync(Hub, new(Guid.NewGuid(), orphan, 3, 3, "UN"), "farmacia", token));
        Assert.Equal(204, await checks.CountAsync(Hub, new(Guid.NewGuid(), seeded.Soro, 0, 0, "FR"), "farmacia", token));
        Assert.Equal("0001:4:4/3", (await checks.SheetAsync(Pharmacy, token)).Items.Select(i => $"{i.Code}:{i.Balance:0.###}:{i.Checks}/{i.Matches}").First());
    }

    private static readonly DateOnly D1Expiry = new(2027, 3, 1);

    private sealed record Seeded(int Dipirona, int Morfina, int Luva, int Soro, int Direto, Dictionary<string, int> Sites);

    /// <summary>
    /// Seis estoques e seis produtos: dipirona (997, 998 e hemodiálise), morfina (controlada), luva (material), soro (998,
    /// mínimo de 30), insulina (abastecimento direto) e um sem vínculo; espelho em <paramref name="mirror"/> e 12 meses de consumo.
    /// </summary>
    private async Task<Seeded> SeedAsync(DateTime mirror)
    {
        await database.ClearAsync();
        await using var db = database.CreateDbContext();
        await db.Database.ExecuteSqlRawAsync("TRUNCATE replenishment_picks, locations RESTART IDENTITY CASCADE");
        var sites = new[] { (Pharmacy, "FARMACIA CENTRAL"), (Surgical, "FARMACIA CENTRO CIRURGICO"), (Hub, "FRACIONAMENTO"),
            (Caf, "CAF"), (Warehouse, "ALMOXARIFADO"), ("2001", "HEMODIALISE") }
            .Select(s => new Location { Code = s.Item1, Name = s.Item2 }).ToDictionary(l => l.Code);
        db.Locations.AddRange(sites.Values);
        Item Add(string code, string name, string unit, ItemType type = ItemType.CommonMedication)
        {
            var item = new Item { Code = code, Name = name, Unit = unit, ItemType = type };
            db.Items.Add(item);
            return item;
        }
        var items = new[]
        {
            Add("0001", "DIPIRONA 500MG/ML 2ML", "AMP"), Add("0002", "MORFINA 10MG/ML 1ML", "AMP"),
            Add("0003", "LUVA DE PROCEDIMENTO M", "UN"), Add("0004", "SORO FISIOLOGICO 0,9% 100ML", "FR"),
            Add("0005", "INSULINA REGULAR", "FA"), Add("0006", "PRODUTO SEM VINCULO", "UN"),
        };
        await db.SaveChangesAsync();
        int luva = items[2].Id, soro = items[3].Id, direto = items[4].Id;
        void Link(Item item, params string[] codes)
        {
            db.Set<ItemCatalogSettings>().Add(new() { ItemId = item.Id, DefaultLocationId = sites[codes[0]].Id });
            foreach (var code in codes) db.ItemStockLinks.Add(new() { ItemId = item.Id, LocationId = sites[code].Id });
        }
        Link(items[0], Pharmacy, Surgical, "2001");
        Link(items[1], Pharmacy);
        Link(items[2], Pharmacy);
        Link(items[3], Surgical);
        Link(items[4], Pharmacy);
        db.ItemClassifications.Add(new() { ItemId = luva, Kind = ProductKind.Material, UpdatedBy = "farmacia" });
        db.Set<StockExportRule>().Add(new() { ItemId = direto, DirectTo997 = true });
        db.Set<StockExportRule>().Add(new() { ItemId = soro, MinimumLocationId = sites[Surgical].Id, Minimum = 30 });
        void Balance(Item item, string site, string batch, DateTime validity, decimal quantity)
        {
            var lot = db.Batches.Local.SingleOrDefault(b => b.ItemId == item.Id && b.BatchNumber == batch)
                ?? db.Batches.Add(new Batch { ItemId = item.Id, BatchNumber = batch, Validity = validity }).Entity;
            db.StockBalances.Add(new() { ItemId = item.Id, Batch = lot, LocationId = sites[site].Id, Quantity = quantity, UpdatedAt = mirror });
        }
        Balance(items[0], Pharmacy, "D1", new(2027, 3, 1, 0, 0, 0, DateTimeKind.Utc), 4);
        Balance(items[0], Hub, "D2", new(2027, 6, 1, 0, 0, 0, DateTimeKind.Utc), 10);
        Balance(items[0], Hub, "D1", new(2027, 3, 1, 0, 0, 0, DateTimeKind.Utc), 6);
        Balance(items[0], Caf, "D3", new(2027, 9, 1, 0, 0, 0, DateTimeKind.Utc), 100);
        Balance(items[1], Hub, "M1", new(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc), 50);
        Balance(items[2], Warehouse, Batch.Untracked, Batch.NoExpiry, 500);
        Balance(items[3], Caf, "S1", new(2027, 5, 1, 0, 0, 0, DateTimeKind.Utc), 200);
        // Consumo: UTI (997) e centro cirúrgico (998) da dipirona; a hemodiálise tem estoque próprio e fica fora.
        for (var month = new DateOnly(2025, 12, 1); month < new DateOnly(2026, 12, 1); month = month.AddMonths(1))
        {
            var days = month.AddMonths(1).DayNumber - month.DayNumber;
            db.SectorConsumptions.AddRange(
                new SectorConsumption { ReferenceMonth = month, ProductCode = "0001", SectorCode = "12", SectorName = "UTI ADULTO", Quantity = 5 * days },
                new SectorConsumption { ReferenceMonth = month, ProductCode = "0001", SectorCode = "40", SectorName = "CENTRO CIRURGICO", Quantity = 2 * days },
                new SectorConsumption { ReferenceMonth = month, ProductCode = "0001", SectorCode = "55", SectorName = "HEMODIALISE", Quantity = 100 * days },
                new SectorConsumption { ReferenceMonth = month, ProductCode = "0003", SectorCode = "12", SectorName = "UTI ADULTO", Quantity = 10 * days },
                new SectorConsumption { ReferenceMonth = month, ProductCode = "0002", SectorCode = "12", SectorName = "UTI ADULTO", Quantity = 9 * days });
            db.MonthlyItemPrices.Add(new() { ProductCode = "0001", ReferenceMonth = month, ReportUnit = "AMP" });
        }
        await db.SaveChangesAsync();
        return new(items[0].Id, items[1].Id, luva, soro, direto, sites.ToDictionary(s => s.Key, s => s.Value.Id));
    }

    private sealed class MutableClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; }
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
