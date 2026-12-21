using Microsoft.EntityFrameworkCore;
using Fiora.Domain.Entities;
using Fiora.Services.Intelligence;
using Xunit;

namespace Fiora.Consumption.Tests;

/// <summary>Painel de BI do Início com dados sintéticos. Códigos, nomes e quantidades foram inventados para o teste.</summary>
public sealed class HomeDashboardTests(ConsumptionDatabase database) : IClassFixture<ConsumptionDatabase>
{
    private static readonly DateOnly Today = new(2026, 12, 17);
    private static readonly DateOnly Far = new(2028, 1, 31);

    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 12, 17, 15, 0, 0, TimeSpan.Zero);
    }

    private static DashboardItem Item(int id, string name, string unit = "UN", ItemType type = ItemType.MedicalSupplies) =>
        new(id, (10000 + id).ToString(), name, unit, type, true, null, null, false);

    private static readonly DashboardLocation[] Locations =
    [
        new("996", "ALMOXARIFADO", PurchaseStockRole.Purchase), new("997", "FARMACIA", PurchaseStockRole.Purchase),
        new("999", "CAF", PurchaseStockRole.Purchase), new("1059", "CENTRAL", PurchaseStockRole.Purchase),
        new("1055", "CME", PurchaseStockRole.Sterilization), new("2390", "HEMODIALISE", PurchaseStockRole.Hemodialysis),
        new("1137", "NUTRICAO", PurchaseStockRole.Nutrition),
    ];

    /// <summary>
    /// Midazolam 10 mg/2 mL (M) com três filhos: 40 + 20 AMP na farmácia e 10 AMP no CAF; 4 + 2 + 1 AMP/dia.
    /// Família: 70 AMP ÷ 7 AMP/dia = 10 dias, crítico. Cada filho sozinho também daria 10 dias, mas não aparece.
    /// </summary>
    private static HomeData Scenario(int covered90 = 90)
    {
        var items = new[]
        {
            Item(1, "MIDAZOLAM 10MG/2ML INJ (M)", "AMP", ItemType.Controlled),
            Item(2, "MIDAZOLAM 10MG/2ML INJ CRISTALIA", "AMP", ItemType.Controlled),
            Item(3, "MIDAZOLAM 5MG/ML 2ML SOL INJ HIPOLABOR", "AMP", ItemType.Controlled),
            Item(4, "MIDAZOLAM 10MG/2ML AMPOLA BLAU", "AMP", ItemType.Controlled),
            Item(5, "DIPIRONA 500MG/ML 2ML INJ", "AMP", ItemType.MedicationsAndPharmaceuticalSolutions),
            Item(6, "SORO FISIOLOGICO 0,9% 500ML", "FR", ItemType.MedicationsAndPharmaceuticalSolutions),
            Item(7, "LUVA PROCEDIMENTO M", "UN"),
            Item(8, "AVENTAL ANTIGO", "UN"),
            Item(9, "FITA INDICADORA AUTOCLAVE", "UN", ItemType.SterilizationAndProcessControl),
            Item(10, "EQUIPO LINHA ARTERIAL", "UN"),
            Item(11, "ALCOOL 70% 1L", "FR", ItemType.AntisepsisAndPersonalHygiene),
        };
        var balances = new[]
        {
            new DashboardBalance(2, "997", 40, Far), new DashboardBalance(3, "997", 20, Far), new DashboardBalance(4, "999", 10, Far),
            new DashboardBalance(5, "996", 900, Far), new DashboardBalance(6, "996", 300, Far),
            new DashboardBalance(7, "996", 5000, Far), new DashboardBalance(8, "1059", 50, Far), new DashboardBalance(9, "996", 20, Far),
            new DashboardBalance(10, "999", 30, Far), new DashboardBalance(11, "996", 10, Far),
            // Lote vencido não conta em nenhum bloco.
            new DashboardBalance(5, "996", 999, Today.AddDays(-1)),
        };
        var usage = new[]
        {
            new DashboardUsage(2, 360, 120, 720, Today.AddDays(-1)), new DashboardUsage(3, 180, 60, 360, Today.AddDays(-1)),
            new DashboardUsage(4, 90, 30, 180, Today.AddDays(-2)), new DashboardUsage(5, 450, 150, 900, Today.AddDays(-1)),
            new DashboardUsage(6, 900, 450, 1800, Today.AddDays(-1)), new DashboardUsage(7, 90, 30, 180, Today.AddDays(-3)),
            new DashboardUsage(9, 9, 3, 18, Today.AddDays(-20)), new DashboardUsage(10, 90, 30, 180, Today.AddDays(-1)),
            new DashboardUsage(11, 450, 150, 900, Today.AddDays(-1)),
        };
        var months = new[]
        {
            new DashboardMonth(11, new DateOnly(2026, 11, 1), 150, 30, "ML"),
            new DashboardMonth(2, new DateOnly(2026, 11, 1), 120, 30, "AMPOLA"),
        };
        var orders = new[]
        {
            new DashboardOrder(6, "7001", 300, Today.AddDays(10)), new DashboardOrder(6, "7000", 100, Today.AddDays(-1)),
        };
        var sectors = new[]
        {
            new DashboardSector("10010", "55", "HEMODIALISE", 95), new DashboardSector("10010", "12", "UTI ADULTO", 5),
            new DashboardSector("10007", "12", "UTI ADULTO", 40), new DashboardSector("10007", "13", "PRONTO SOCORRO", 60),
        };
        var expiry = new[] { new DashboardExpiry("10007", 100, 50, Today.AddDays(30)) };
        var prices = new Dictionary<string, decimal> { ["10007"] = 0.5m, ["10009"] = 3m, ["10002"] = 2m, ["10005"] = 1m };
        var families = ProductFamilies.From([(2, 1, "10002", "10001"), (3, 1, "10003", "10001"), (4, 1, "10004", "10001")]);
        return new(Today, new DateTime(2026, 12, 17, 11, 0, 0, DateTimeKind.Utc), Today.AddDays(-1), covered90, Math.Min(covered90, 30),
            items, families, Locations, balances, usage, months, orders, sectors, new(2026, 6, 1), new(2026, 11, 1), expiry,
            new Dictionary<string, string> { ["10001"] = "A", ["10006"] = "B" }, code => prices.TryGetValue(code, out var p) ? p : null,
            Covered180: covered90 * 2, CoverageFrom: Today.AddDays(-covered90 * 2));
    }

    [Fact]
    public void FamilyIsOneCriticalProductWithSummedStockAndConsumption()
    {
        var panel = HomeDashboardService.Build(Scenario());
        var midazolam = Assert.Single(panel.Critical);
        Assert.Equal((1, "10001", 70m, 7m, 10m), (midazolam.ItemId, midazolam.Code, midazolam.Stock, midazolam.DailyAverage, midazolam.Coverage));
        Assert.Equal("A", midazolam.Abc);
        Assert.Equal(Today.AddDays(10), midazolam.RuptureOn);
        Assert.False(midazolam.MonthlyBasis);
        var codes = panel.Critical.Select(c => c.Code).Concat(panel.Rupture.Select(r => r.Code)).Concat(panel.Slow.Select(s => s.Code))
            .Concat(panel.Transfers.Select(t => t.Code)).ToList();
        Assert.DoesNotContain(codes, c => c is "10002" or "10003" or "10004");
        Assert.Equal(1, panel.Kpis.Critical);
        Assert.Equal(0, panel.Kpis.Urgent);
        Assert.Equal(15, panel.Rules.CriticalDays);
    }

    [Fact]
    public void RuptureCountsOrdersOnTimeIgnoresLateOnesAndSkipsCriticalProducts()
    {
        var panel = HomeDashboardService.Build(Scenario());
        Assert.Equal(["10010", "10006"], panel.Rupture.Select(r => r.Code));
        var saline = panel.Rupture.Single(r => r.Code == "10006");
        // 300 FR a 15 FR/dia (maior média, 30 dias): 150 em 10 dias, chegam 300, zera no dia 40.
        Assert.Equal((Today.AddDays(40), 40, 2, 15m, 300m, 100m), (saline.RuptureOn, saline.Days, saline.Month, saline.DailyRate, saline.Incoming, saline.LateQuantity));
        Assert.Equal("B", saline.Abc);
        Assert.Equal(2, panel.RuptureWindows.Single(w => w.Month == 2).Products);
        Assert.Equal((Today.AddDays(30), Today.AddDays(59)), (panel.RuptureWindows[1].From, panel.RuptureWindows[1].To));
        Assert.Equal(6, panel.RuptureWindows.Count);
        Assert.Equal(2, panel.Kpis.Rupture);
    }

    [Fact]
    public void SlowMoversAreSortedByValueWithExpiryAlertAndUnpricedStock()
    {
        var panel = HomeDashboardService.Build(Scenario());
        Assert.Equal(["10007", "10009", "10008"], panel.Slow.Select(s => s.Code));
        var gloves = panel.Slow[0];
        Assert.Equal((5000m, 2500m, 5000m, 100m, 50m, Today.AddDays(30)),
            (gloves.Stock, gloves.Value, gloves.Coverage, gloves.ExpiringQuantity, gloves.ExpiringValue, gloves.NextExpiry));
        var gown = panel.Slow[2];
        Assert.Null(gown.Value);
        Assert.True(gown.PartialValue);
        Assert.Null(gown.Coverage);
        Assert.Equal((2560m, 3, 1), (panel.Kpis.IdleValue, panel.Kpis.IdleItems, panel.Kpis.IdleUnpriced));
    }

    [Fact]
    public void TransfersFollowControlledConcentrationAndTypeRules()
    {
        var panel = HomeDashboardService.Build(Scenario());
        Assert.Equal([("10001", "999", "997", "Controlado", 10m), ("10010", "999", "2390", "Consumo concentrado", 30m),
                ("10009", "996", "1055", "Tipo do produto", 20m)],
            panel.Transfers.Select(t => (t.Code, t.FromCode, t.ToCode, t.Rule, t.Quantity)));
        Assert.Equal("95% do consumo de 6 meses é do setor HEMODIALISE.", panel.Transfers[1].Reason);
        Assert.Equal(("CAF", "FARMACIA"), (panel.Transfers[0].FromName, panel.Transfers[0].ToName));
        Assert.Equal(3, panel.Kpis.Transfers);
    }

    [Fact]
    public void ProductsLinkedToSeveralStocksHaveNoTransferAndSectorStocksNeedNoSavedRole()
    {
        // Sem papel de setor gravado, a transferência ainda aponta para o estoque do setor no padrão antigo (1055, 2390).
        var unsaved = Scenario() with
        {
            Locations = Locations.Select(l => l.Role is PurchaseStockRole.Purchase ? l : l with { Role = null }).ToList(),
        };
        Assert.Equal(["997", "2390", "1055"], HomeDashboardService.Build(unsaved).Transfers.Select(t => t.ToCode));
        // A fita indicadora (10009) vinculada a dois estoques e o filho 10004 da família do midazolam saem das transferências.
        var linked = Scenario() with { Linked = new Dictionary<int, int> { [9] = 2, [4] = 2, [10] = 1 } };
        var panel = HomeDashboardService.Build(linked);
        Assert.Equal([("10010", "2390")], panel.Transfers.Select(t => (t.Code, t.ToCode)));
        Assert.Null(HomeDashboardService.Evaluate(linked, 9).Target);
        Assert.NotNull(HomeDashboardService.Evaluate(linked, 10).Target);
    }

    [Fact]
    public void CoverageCountsStockInEveryLocationNotOnlyThePurchaseStocks()
    {
        // Dieta enteral guardada só na nutrição (fora do pedido de compras) e num estoque sem marcação: 94.000 mL válidos,
        // 392,8 mL/dia. Antes a cobertura dava 0 dia e a ruptura, hoje; agora 94.000 ÷ 392,8 = 239,3 dias.
        var data = Scenario() with
        {
            Items = [.. Scenario().Items, Item(12, "DIETA ENTERAL RENAL 2KCAL/ML", "ML", ItemType.ClinicalNutritionAndFormulas)],
            Locations = [.. Locations, new DashboardLocation("4000", "ESTOQUE SEM MARCACAO", null)],
            Balances = [.. Scenario().Balances, new DashboardBalance(12, "1137", 90000, Far), new DashboardBalance(12, "4000", 4000, Far),
                new DashboardBalance(12, "1137", 500, Today.AddDays(-1))],
            Usage = [.. Scenario().Usage, new DashboardUsage(12, 35352, 11784, 70704, Today.AddDays(-1))],
        };
        var state = HomeDashboardService.Evaluate(data, 12);
        Assert.Equal((0m, 94000m), (state.Stock, state.Total));
        Assert.Equal(239.308m, Math.Round(state.Coverage!.Value, 3));
        // A ruptura passa do horizonte de 180 dias: sem data prevista.
        Assert.Null(state.RuptureOn);
        var panel = HomeDashboardService.Build(data);
        Assert.DoesNotContain(panel.Critical, c => c.Code == "10012");
        Assert.DoesNotContain(panel.Rupture, r => r.Code == "10012");
    }

    [Fact]
    public void CriticalStockShowsEveryLocation()
    {
        // 20 AMP na hemodiálise (fora do pedido) somam aos 20 do 996: 40 ÷ 5 = 8 dias, crítico com o estoque de todos os locais.
        var data = Scenario() with
        {
            Items = [.. Scenario().Items, Item(12, "HEPARINA 5000UI/ML", "AMP", ItemType.MedicationsAndPharmaceuticalSolutions)],
            Balances = [.. Scenario().Balances, new DashboardBalance(12, "996", 20, Far), new DashboardBalance(12, "2390", 20, Far)],
            Usage = [.. Scenario().Usage, new DashboardUsage(12, 450, 150, 900, Today.AddDays(-1))],
        };
        var heparin = HomeDashboardService.Build(data).Critical.Single(c => c.Code == "10012");
        Assert.Equal((40m, 5m, 8m), (heparin.Stock, heparin.DailyAverage, heparin.Coverage));
    }

    [Fact]
    public void ZeroStockWithConsumptionInSixMonthsIsCriticalEvenWhenTheMirrorInactivatedIt()
    {
        // O espelho inativa o item sem saldo. Fio: 180 UN em 180 dias, sem saldo, acaba hoje (cobertura 0, urgente).
        // Sonda: só consumiu há 4 meses (fora dos 90, dentro dos 180) e também entra. Avental velho: nada em 6 meses, fica fora.
        var data = Scenario() with
        {
            Items = [.. Scenario().Items, Item(12, "FIO DE KIRSCHNER 2,0 X 300 MM", "UN") with { Active = false },
                Item(13, "SONDA URETRAL 12", "UN") with { Active = false }, Item(14, "AVENTAL VELHO", "UN") with { Active = false }],
            Usage = [.. Scenario().Usage, new DashboardUsage(12, 90, 30, 180, Today.AddDays(-2)),
                new DashboardUsage(13, 0, 0, 36, Today.AddDays(-120))],
        };
        var panel = HomeDashboardService.Build(data);
        var wire = panel.Critical.Single(c => c.Code == "10012");
        Assert.Equal((0m, 1m, 0m, Today), (wire.Stock, wire.DailyAverage, wire.Coverage, wire.RuptureOn));
        var probe = panel.Critical.Single(c => c.Code == "10013");
        // 36 ÷ 180 = 0,2 UN/dia; sem consumo nos 90 dias, a projeção usa a mesma média e rompe hoje.
        Assert.Equal((0.2m, 0m, Today), (probe.DailyAverage, probe.Coverage, probe.RuptureOn));
        Assert.DoesNotContain(panel.Critical, c => c.Code == "10014");
        Assert.Equal((Today.AddDays(-180), Today.AddDays(-1)), (panel.Freshness.CoverageFrom, panel.Freshness.CoverageTo));

        // Base mensal: entra quem consumiu numa das 6 competências fechadas, de junho a novembro.
        var monthly = data with
        {
            Covered90 = 10,
            Months = [.. data.Months, new DashboardMonth(12, new(2026, 7, 1), 31, 31, "UN")],
        };
        var fallback = HomeDashboardService.Build(monthly);
        Assert.Contains(fallback.Critical, c => c.Code == "10012");
        Assert.DoesNotContain(fallback.Critical, c => c.Code == "10013");
        Assert.Equal((new DateOnly(2026, 6, 1), new DateOnly(2026, 11, 30)), (fallback.Freshness.CoverageFrom, fallback.Freshness.CoverageTo));
    }

    [Fact]
    public void CoverageUsesTheSixMonthAverage()
    {
        // Luva: 5000 UN; 90 UN nos últimos 90 dias e 900 nos 180. Média de 6 meses = 5 UN/dia: 1000 dias de cobertura.
        // Heparina nova: 40 AMP; 90 AMP em 90 dias, 540 em 180 = 3 AMP/dia: 13,3 dias, crítica pela média de 6 meses
        // (pela de 90 dias, 1 AMP/dia, daria 40 dias).
        var data = Scenario() with
        {
            Items = [.. Scenario().Items, Item(12, "HEPARINA 5000UI/ML", "AMP", ItemType.MedicationsAndPharmaceuticalSolutions)],
            Balances = [.. Scenario().Balances, new DashboardBalance(12, "996", 40, Far)],
            Usage = [.. Scenario().Usage, new DashboardUsage(12, 90, 30, 540, Today.AddDays(-1))],
        };
        var heparin = HomeDashboardService.Build(data).Critical.Single(c => c.Code == "10012");
        Assert.Equal((3m, 13.333m), (heparin.DailyAverage, heparin.Coverage));
        Assert.Equal(180, HomeDashboardService.Rules().CoverageDays);
    }

    [Fact]
    public void IncompatibleReportUnitStaysOutOfCoverageAndIsCounted()
    {
        var panel = HomeDashboardService.Build(Scenario());
        Assert.Equal(1, panel.Freshness.UnitMismatch);
        Assert.DoesNotContain(panel.Critical.Concat<object>(panel.Rupture), p => p is CriticalProduct { Code: "10011" } or RuptureProduct { Code: "10011" });
    }

    [Fact]
    public void ShortDailyHistoryFallsBackToMonthlyHistory()
    {
        var data = Scenario(covered90: 10) with
        {
            Months = [new DashboardMonth(2, new(2026, 10, 1), 310, 31, "AMP"), new DashboardMonth(3, new(2026, 10, 1), 62, 31, "AMP"),
                new DashboardMonth(2, new(2026, 11, 1), 300, 30, "AMP")]
        };
        var panel = HomeDashboardService.Build(data);
        Assert.True(panel.Freshness.MonthlyBasis);
        var midazolam = panel.Critical.Single(c => c.Code == "10001");
        // Família: (310 + 62 + 300) ÷ (31 + 30) dias = 11,016 AMP/dia; 70 AMP cobrem 6,35 dias.
        Assert.True(midazolam.MonthlyBasis);
        Assert.Equal(11.016m, midazolam.DailyAverage);
        Assert.Equal(1, panel.Kpis.Urgent);
    }

    [Fact]
    public void ProjectionLosesLotsThatExpireBeforeUse()
    {
        // 10 un valem até amanhã e 20 un não vencem. A 3 un/dia, sobram 4 do primeiro lote, que se perdem: zera no dia 8, não no 10.
        Assert.Equal(Today.AddDays(8), HomeDashboardService.Project([(10m, Today.AddDays(1)), (20m, Far)], [], 3, Today, 180));
        Assert.Null(HomeDashboardService.Project([(10m, Far)], [], 0, Today, 180));
        Assert.Equal(Today, HomeDashboardService.Project([], [], 1, Today, 180));
        Assert.Equal(Today.AddDays(12), HomeDashboardService.Project([(4m, Far)], [(20m, Today.AddDays(2))], 2, Today, 180));
    }

    [PostgresFact]
    public async Task ReadsTheFamilyPanelFromTheDatabase()
    {
        await database.ClearAsync();
        int master;
        await using (var db = database.CreateDbContext())
        {
            var pharmacy = new Location { Code = "997", Name = "FARMACIA", PurchaseRole = PurchaseStockRole.Purchase };
            var caf = new Location { Code = "999", Name = "CAF", PurchaseRole = PurchaseStockRole.Purchase };
            var dialysis = new Location { Code = "2390", Name = "HEMODIALISE", PurchaseRole = PurchaseStockRole.Hemodialysis };
            db.AddRange(pharmacy, caf, dialysis);
            Item New(string code, string name, ItemType type = ItemType.MedicationsAndPharmaceuticalSolutions) =>
                new() { Code = code, Name = name, Unit = "AMP", ItemType = type, CreatedAt = DateTime.UtcNow };
            var head = New("20001", "ONDANSETRONA 4MG/2ML INJ (M)");
            var a = New("20002", "ONDANSETRONA 4MG/2ML INJ FABRICANTE A");
            var b = New("20003", "ONDANSETRONA 4MG/2ML INJ FABRICANTE B");
            var line = New("20004", "EQUIPO LINHA ARTERIAL", ItemType.MedicalSupplies);
            db.Items.AddRange(head, a, b, line);
            await db.SaveChangesAsync();
            var expiry = new DateTime(2028, 1, 31, 0, 0, 0, DateTimeKind.Utc);
            foreach (var (item, site, quantity) in new[] { (a, pharmacy, 40m), (b, caf, 20m), (line, caf, 150m) })
                db.Add(new StockBalance { Item = item, Location = site, Quantity = quantity, UpdatedAt = new DateTime(2026, 12, 17, 10, 0, 0, DateTimeKind.Utc),
                    Batch = new() { Item = item, BatchNumber = "L" + item.Code, Validity = expiry } });
            for (var day = 1; day <= 90; day++)
            {
                var date = Today.AddDays(-day);
                db.DailyConsumptions.AddRange(new DailyConsumption { ItemId = a.Id, Date = date, Quantity = 4 },
                    new DailyConsumption { ItemId = b.Id, Date = date, Quantity = 1 }, new DailyConsumption { ItemId = line.Id, Date = date, Quantity = 1 });
            }
            db.SectorConsumptions.AddRange(new SectorConsumption { ReferenceMonth = new(2026, 11, 1), ProductCode = "20004", SectorCode = "55", SectorName = "HEMODIALISE", Quantity = 29 },
                new SectorConsumption { ReferenceMonth = new(2026, 11, 1), ProductCode = "20004", SectorCode = "12", SectorName = "UTI ADULTO", Quantity = 1 });
            await db.SaveChangesAsync();
            master = head.Id;
            var links = new ProductFamilyService(database, TimeProvider.System);
            Assert.Null(await links.ConfirmAsync(new(a.Id, head.Id), "Farmácia", default));
            Assert.Null(await links.ConfirmAsync(new(b.Id, head.Id), "Farmácia", default));
        }

        var panel = await new HomeDashboardService(database, new Clock()).ReadAsync(default);
        var critical = Assert.Single(panel.Critical);
        Assert.Equal((master, 60m, 5m, 12m), (critical.ItemId, critical.Stock, critical.DailyAverage, critical.Coverage));
        Assert.Equal(Today.AddDays(12), critical.RuptureOn);
        Assert.Equal((Today.AddDays(-1), 90, false), (panel.Freshness.ConsumptionThrough, panel.Freshness.CoveredDays, panel.Freshness.MonthlyBasis));
        Assert.Equal(new DateTime(2026, 12, 17, 10, 0, 0, DateTimeKind.Utc), panel.Freshness.MirrorAt);
        var transfer = Assert.Single(panel.Transfers);
        Assert.Equal(("20004", "999", "2390", "Consumo concentrado", 150m), (transfer.Code, transfer.FromCode, transfer.ToCode, transfer.Rule, transfer.Quantity));
        Assert.Equal((new DateOnly(2026, 6, 1), new DateOnly(2026, 11, 1)), (panel.Freshness.SectorFrom!.Value, panel.Freshness.SectorTo!.Value));
        // 150 AMP a 1 AMP/dia zeram no dia 150 (janela 6, dias 150 a 179); filhos não aparecem em nenhum bloco.
        Assert.Equal((Today.AddDays(150), 6), (Assert.Single(panel.Rupture).RuptureOn, panel.Rupture[0].Month));
        Assert.Empty(panel.Slow);
    }
}
