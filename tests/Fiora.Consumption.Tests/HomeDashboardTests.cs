using Microsoft.EntityFrameworkCore;
using Fiora.Domain.Entities;
using Fiora.Models.Analytics;
using Fiora.Services.Intelligence;
using Xunit;

namespace Fiora.Consumption.Tests;

/// <summary>Painel de BI do Início com dados sintéticos. Códigos, nomes e quantidades foram inventados para o teste.</summary>
public sealed class HomeDashboardTests(ConsumptionDatabase database) : IClassFixture<ConsumptionDatabase>
{
    private static readonly DateOnly Today = new(2026, 12, 17);
    private static readonly DateOnly Far = new(2028, 1, 31);
    /// <summary>Saída em todas as 13 semanas da janela de 90 dias.</summary>
    private const int EveryWeek = (1 << StockRules.DemandWeeks) - 1;

    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 12, 17, 15, 0, 0, TimeSpan.Zero);
    }

    private static DashboardItem Item(int id, string name, string unit = "UN") =>
        new(id, (10000 + id).ToString(), name, unit, true, null, null, false);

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
            Item(1, "MIDAZOLAM 10MG/2ML INJ (M)", "AMP"),
            Item(2, "MIDAZOLAM 10MG/2ML INJ CRISTALIA", "AMP"),
            Item(3, "MIDAZOLAM 5MG/ML 2ML SOL INJ HIPOLABOR", "AMP"),
            Item(4, "MIDAZOLAM 10MG/2ML AMPOLA BLAU", "AMP"),
            Item(5, "DIPIRONA 500MG/ML 2ML INJ", "AMP"),
            Item(6, "SORO FISIOLOGICO 0,9% 500ML", "FR"),
            Item(7, "LUVA PROCEDIMENTO M", "UN"),
            Item(8, "AVENTAL ANTIGO", "UN"),
            Item(9, "CONCENTRADO PARA HEMODIALISE", "UN"),
            Item(10, "EQUIPO LINHA ARTERIAL", "UN"),
            Item(11, "ALCOOL 70% 1L", "FR"),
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
            new DashboardUsage(2, 360, 120, 720, Today.AddDays(-1), EveryWeek), new DashboardUsage(3, 180, 60, 360, Today.AddDays(-1), EveryWeek),
            new DashboardUsage(4, 90, 30, 180, Today.AddDays(-2), EveryWeek), new DashboardUsage(5, 450, 150, 900, Today.AddDays(-1), EveryWeek),
            new DashboardUsage(6, 900, 450, 1800, Today.AddDays(-1), EveryWeek), new DashboardUsage(7, 90, 30, 180, Today.AddDays(-3), EveryWeek),
            new DashboardUsage(9, 9, 3, 18, Today.AddDays(-20), EveryWeek), new DashboardUsage(10, 90, 30, 180, Today.AddDays(-1), EveryWeek),
            new DashboardUsage(11, 450, 150, 900, Today.AddDays(-1), EveryWeek),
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
            Covered180: covered90 * 2, CoverageFrom: Today.AddDays(-covered90 * 2))
        {
            Types = new Dictionary<int, DashboardType>
            {
                [1] = new("Medicamento", ProductKind.Medication, false, Controlled: true), [5] = new("Medicamento", ProductKind.Medication, false),
                [6] = new("Soro", ProductKind.Solution, false), [7] = new("Material", ProductKind.Material, false),
                [9] = new("Material", ProductKind.Material, true, Sector: PurchaseStockRole.Hemodialysis),
            },
        };
    }

    [Fact]
    public void FamilyIsOneCriticalProductWithSummedStockAndConsumption()
    {
        var panel = HomeDashboardService.Build(Scenario());
        var midazolam = Assert.Single(panel.Critical);
        Assert.Equal((1, "10001", 70m, 7m, 10m), (midazolam.ItemId, midazolam.Code, midazolam.Stock, midazolam.DailyAverage, midazolam.Coverage));
        Assert.Equal("A", midazolam.Abc);
        Assert.Equal(("Medicamento", ProductKind.Medication), (midazolam.Type, midazolam.Kind!.Value));
        // Avental sem tipo no cadastro.
        Assert.Equal(["Material", "Material", null], panel.Slow.Select(p => p.Type));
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
        Assert.Equal(3, panel.RuptureWindows.Count);
        Assert.Equal(2, panel.Kpis.Rupture);
        // A previsão vai até 3 meses: 89 dias de estoque entram no mês 3; 95 ficam de fora.
        var bandage = Item(12, "ATADURA DE TESTE");
        RuptureProduct? Bandage(decimal stock) => HomeDashboardService.Build(With(bandage, stock, new(12, 90, 30, 180, Today.AddDays(-1), EveryWeek)))
            .Rupture.SingleOrDefault(r => r.ItemId == 12);
        Assert.Equal((Today.AddDays(89), 3), (Bandage(89)!.RuptureOn, Bandage(89)!.Month));
        Assert.Null(Bandage(95));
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
    public void TransfersFollowControlledConcentrationAndMvSpeciesRules()
    {
        var panel = HomeDashboardService.Build(Scenario());
        Assert.Equal([("10001", "999", "997", "Controlado", 10m), ("10010", "999", "2390", "Consumo concentrado", 30m),
                ("10009", "996", "2390", "Espécie do Soul MV", 20m)],
            panel.Transfers.Select(t => (t.Code, t.FromCode, t.ToCode, t.Rule, t.Quantity)));
        Assert.Equal("95% do consumo de 6 meses é do setor HEMODIALISE.", panel.Transfers[1].Reason);
        Assert.Equal(("CAF", "FARMACIA"), (panel.Transfers[0].FromName, panel.Transfers[0].ToName));
        Assert.Equal(3, panel.Kpis.Transfers);
    }

    [Fact]
    public void ProductsLinkedToSeveralStocksHaveNoTransferAndSectorStocksNeedNoSavedRole()
    {
        // Sem papel de setor gravado, a transferência ainda aponta para o estoque do setor no padrão antigo (2390).
        var unsaved = Scenario() with
        {
            Locations = Locations.Select(l => l.Role is PurchaseStockRole.Purchase ? l : l with { Role = null }).ToList(),
        };
        Assert.Equal(["997", "2390", "2390"], HomeDashboardService.Build(unsaved).Transfers.Select(t => t.ToCode));
        // O concentrado (10009) vinculado a dois estoques e o filho 10004 da família do midazolam saem das transferências.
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
            Items = [.. Scenario().Items, Item(12, "DIETA ENTERAL RENAL 2KCAL/ML", "ML")],
            Locations = [.. Locations, new DashboardLocation("4000", "ESTOQUE SEM MARCACAO", null)],
            Balances = [.. Scenario().Balances, new DashboardBalance(12, "1137", 90000, Far), new DashboardBalance(12, "4000", 4000, Far),
                new DashboardBalance(12, "1137", 500, Today.AddDays(-1))],
            Usage = [.. Scenario().Usage, new DashboardUsage(12, 35352, 11784, 70704, Today.AddDays(-1), EveryWeek)],
        };
        var state = HomeDashboardService.Evaluate(data, 12);
        Assert.Equal((0m, 94000m), (state.Stock, state.Total));
        Assert.Equal(239.308m, Math.Round(state.Coverage!.Value, 3));
        // A ruptura passa do horizonte de 90 dias: sem data prevista.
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
            Items = [.. Scenario().Items, Item(12, "HEPARINA 5000UI/ML", "AMP")],
            Balances = [.. Scenario().Balances, new DashboardBalance(12, "996", 20, Far), new DashboardBalance(12, "2390", 20, Far)],
            Usage = [.. Scenario().Usage, new DashboardUsage(12, 450, 150, 900, Today.AddDays(-1), EveryWeek)],
        };
        var heparin = HomeDashboardService.Build(data).Critical.Single(c => c.Code == "10012");
        Assert.Equal((40m, 5m, 8m), (heparin.Stock, heparin.DailyAverage, heparin.Coverage));
    }

    [Fact]
    public void ZeroStockWithRecurringUseIsCriticalEvenWhenTheMirrorInactivatedIt()
    {
        // O espelho inativa o item sem saldo. Fio: sai toda semana, sem saldo, acaba hoje (cobertura 0, urgente).
        // Sonda: parou de sair há 80 dias porque zerou; nos 90 dias até a última saída, saiu em 3 semanas, e entra também.
        // Cânula: parou no mesmo dia, mas só saiu em 2 semanas: fica Sob demanda. Avental velho: nada em 6 meses, fica fora.
        var stopped = Today.AddDays(-80);
        var data = Scenario() with
        {
            Items = [.. Scenario().Items, Item(12, "FIO DE KIRSCHNER 2,0 X 300 MM", "UN") with { Active = false },
                Item(13, "SONDA URETRAL 12", "UN") with { Active = false }, Item(14, "AVENTAL VELHO", "UN") with { Active = false },
                Item(15, "CANULA DE TESTE 8", "UN") with { Active = false }],
            Usage = [.. Scenario().Usage, new DashboardUsage(12, 90, 30, 180, Today.AddDays(-2), EveryWeek),
                new DashboardUsage(13, 0, 0, 36, stopped, 0), new DashboardUsage(15, 0, 0, 36, stopped, 0)],
            Depletions = new Dictionary<int, DashboardDepletion>
            {
                [13] = new(13, stopped, 36, 12, 0b100011, 90, 30), [15] = new(15, stopped, 36, 36, 0b11, 90, 30),
            },
        };
        var panel = HomeDashboardService.Build(data);
        var wire = panel.Critical.Single(c => c.Code == "10012");
        Assert.Equal((0m, 1m, 0m, Today, true), (wire.Stock, wire.DailyAverage, wire.Coverage, wire.RuptureOn, wire.Urgent));
        var probe = panel.Critical.Single(c => c.Code == "10013");
        // 36 UN nos 90 dias até a última saída: 0,4 UN/dia.
        Assert.Equal((0.4m, 0m, Today, 3, 13, stopped), (probe.DailyAverage, probe.Coverage, probe.RuptureOn, probe.ActivePeriods, probe.Periods, probe.LastConsumption));
        Assert.Equal(stopped, HomeDashboardService.Evaluate(data, 13).AverageThrough);
        Assert.Equal("10015", Assert.Single(panel.OnDemand).Code);
        Assert.DoesNotContain(panel.Critical, c => c.Code is "10014" or "10015");
        Assert.Equal((Today.AddDays(-180), Today.AddDays(-1)), (panel.Freshness.CoverageFrom, panel.Freshness.CoverageTo));

        // Base mensal: o fio saiu em junho e julho (2 das 3 competências até a última saída) e, no diário, há 2 dias; a sonda não
        // consta das 6 lidas.
        var monthly = data with
        {
            Covered90 = 10,
            Months = [.. data.Months, new DashboardMonth(12, new(2026, 6, 1), 30, 30, "UN"), new DashboardMonth(12, new(2026, 7, 1), 31, 31, "UN")],
        };
        var fallback = HomeDashboardService.Build(monthly);
        var row = fallback.Critical.Single(c => c.Code == "10012");
        Assert.Equal((1m, 2, 3, true), (row.DailyAverage, row.ActivePeriods, row.Periods, row.MonthlyBasis));
        Assert.DoesNotContain(fallback.Critical.Concat(fallback.OnDemand), c => c.Code == "10013");
        Assert.Equal((new DateOnly(2026, 9, 1), new DateOnly(2026, 11, 30)), (fallback.Freshness.CoverageFrom, fallback.Freshness.CoverageTo));
    }

    [Fact]
    public void ZeroStockOnlyCountsWithUseInTheLastThreeMonths()
    {
        // O diário vai até ontem: os 90 dias começam em Today - 90. Uma sonda de uso constante, zerada desde a última saída.
        HomeData Probe(DateOnly stopped, XyzCriticality? xyz = null)
        {
            var item = Item(12, "SONDA DE TESTE") with { Active = false, Criticality = xyz };
            return With(item, 0, new(12, stopped >= Today.AddDays(-90) ? 5 : 0, 0, 90, stopped, 0)) with
            {
                Depletions = new Dictionary<int, DashboardDepletion> { [12] = new(12, stopped, 90, 30, EveryWeek, 90, 30) },
            };
        }
        static bool Listed(HomePanel panel) => panel.Critical.Concat(panel.OnDemand).Any(p => p.ItemId == 12);
        Assert.Equal(SheetStatus.Urgente, ProductSheetService.Status(HomeDashboardService.Evaluate(Probe(Today.AddDays(-90)), 12)));
        // Um dia a mais e ela sai de Críticos e de Sob demanda: conta como sem consumo.
        var old = Probe(Today.AddDays(-91));
        var state = HomeDashboardService.Evaluate(old, 12);
        Assert.Equal((SheetStatus.SemMovimento, 0m, null, false), (ProductSheetService.Status(state), state.Rate, state.Coverage, state.Recurring));
        Assert.False(Listed(HomeDashboardService.Build(old)));
        // O que não pode faltar continua na lista, com a média até a última saída.
        var essential = HomeDashboardService.Build(Probe(Today.AddDays(-150), XyzCriticality.Z)).Critical.Single(c => c.ItemId == 12);
        Assert.Equal((true, 1m, Today.AddDays(-150)), (essential.Urgent, essential.DailyAverage, essential.LastConsumption));

        // Base mensal, com as competências fechadas até novembro: a última saída em setembro conta; em agosto, não.
        HomeData Monthly(int month) => With(Item(12, "SONDA DE TESTE"), 0, null) with
        {
            Covered90 = 10,
            Months = [new DashboardMonth(12, new(2026, month - 1, 1), 60, 30, "UN"), new DashboardMonth(12, new(2026, month, 1), 60, 30, "UN")],
        };
        Assert.Equal(SheetStatus.Urgente, ProductSheetService.Status(HomeDashboardService.Evaluate(Monthly(9), 12)));
        Assert.Equal(SheetStatus.SemMovimento, ProductSheetService.Status(HomeDashboardService.Evaluate(Monthly(8), 12)));
    }

    /// <summary>O cenário mais um produto, com saldo no 996 e o consumo informado.</summary>
    private static HomeData With(DashboardItem item, decimal stock, DashboardUsage? usage) => Scenario() with
    {
        Items = [.. Scenario().Items, item],
        Balances = stock > 0 ? [.. Scenario().Balances, new DashboardBalance(item.Id, "996", stock, Far)] : Scenario().Balances,
        Usage = usage is null ? Scenario().Usage : [.. Scenario().Usage, usage],
    };

    [Fact]
    public void CoverageUsesTheLargerOfThirtyAndNinetyDays()
    {
        // 40 AMP. O consumo dobrou no último mês: 120 em 30 dias (4/dia) contra 180 em 90 (2/dia) e 360 em 180 (2/dia).
        // Pela média recente são 10 dias, crítica; pela de 6 meses seriam 20 e ela ficaria de fora.
        var heparin = Item(12, "HEPARINA 5000UI/ML", "AMP");
        var faster = HomeDashboardService.Build(With(heparin, 40, new(12, 180, 120, 360, Today.AddDays(-1), EveryWeek)));
        Assert.Equal((4m, 10m), (faster.Critical.Single(c => c.Code == "10012").DailyAverage, faster.Critical.Single(c => c.Code == "10012").Coverage));
        // Queda: 90 em 90 dias e 540 em 180. O consumo antigo não pesa mais: 40 dias.
        var slower = HomeDashboardService.Evaluate(With(heparin, 40, new(12, 90, 30, 540, Today.AddDays(-1), EveryWeek)), 12);
        Assert.Equal((1m, 40m), (slower.Rate, slower.Coverage));
        // Ainda tem saldo e não saiu nos 90 dias: vale a média de 6 meses, 36 ÷ 180 = 0,2/dia.
        var paused = HomeDashboardService.Evaluate(With(heparin, 40, new(12, 0, 0, 36, Today.AddDays(-100), 0)), 12);
        Assert.Equal((0.2m, 200m, false), (paused.Rate, paused.Coverage, paused.Recurring));
        Assert.Equal((90, 3), (HomeDashboardService.Rules().CoverageDays, HomeDashboardService.Rules().RecurringWeeks));
        // 20 AMP em 30 dias é dízima (0,666…): 10 AMP duram 15 dias exatos, fora da faixa crítica, e acabam no dia 15.
        var exact = HomeDashboardService.Evaluate(With(heparin, 10, new(12, 20, 20, 20, Today.AddDays(-1), EveryWeek)), 12);
        Assert.Equal((15m, SheetStatus.Regular, Today.AddDays(15)), (exact.Coverage, ProductSheetService.Status(exact), exact.RuptureOn));
    }

    [Theory]
    // Saiu em 2 semanas: Sob demanda, com pouco saldo ou zerado. Em 3, é recorrente e vira crítico.
    [InlineData(2, 5, null, false, null, SheetStatus.SobDemanda)]
    [InlineData(2, 0, null, false, null, SheetStatus.SobDemanda)]
    [InlineData(2, 0, XyzCriticality.Y, false, null, SheetStatus.SobDemanda)]
    [InlineData(3, 5, null, false, null, SheetStatus.Critico)]
    [InlineData(3, 0, null, false, null, SheetStatus.Urgente)]
    // Não pode faltar: criticidade Z, item de carrinho ou com mínimo. Zerado é urgente; abaixo do mínimo, crítico.
    [InlineData(2, 0, XyzCriticality.Z, false, null, SheetStatus.Urgente)]
    [InlineData(2, 5, XyzCriticality.Z, false, null, SheetStatus.SobDemanda)]
    [InlineData(2, 0, null, true, null, SheetStatus.Urgente)]
    [InlineData(2, 0, null, false, 10, SheetStatus.Urgente)]
    [InlineData(2, 5, null, false, 10, SheetStatus.Critico)]
    [InlineData(2, 5, null, false, 5, SheetStatus.SobDemanda)]
    // Saldo folgado segue como antes, e o mínimo pesa mesmo com cobertura alta.
    [InlineData(2, 30, null, false, null, SheetStatus.Regular)]
    [InlineData(2, 30, null, false, 40, SheetStatus.Critico)]
    public void SporadicUseOnlyIsCriticalWhenTheProductCannotRunOut(int weeks, int stock, XyzCriticality? xyz, bool kit, int? minimum, SheetStatus expected)
    {
        var item = Item(12, "BISTURI DE TESTE") with { Criticality = xyz };
        // 45 UN em 90 dias = 0,5 UN/dia: 5 UN duram 10 dias e 30 duram 60.
        var data = With(item, stock, new(12, 45, 15, 90, Today.AddDays(-3), (1 << weeks) - 1)) with
        {
            KitItems = kit ? new HashSet<int> { 12 } : new HashSet<int>(),
            Minimums = minimum is int least ? new Dictionary<int, DashboardMinimum> { [12] = new(least, null) } : new Dictionary<int, DashboardMinimum>(),
        };
        var state = HomeDashboardService.Evaluate(data, 12);
        Assert.Equal(expected, ProductSheetService.Status(state));
        var panel = HomeDashboardService.Build(data);
        var critical = panel.Critical.SingleOrDefault(c => c.ItemId == 12);
        var recurring = weeks >= StockRules.RecurringWeeks;
        Assert.Equal(expected is SheetStatus.Urgente or SheetStatus.Critico, critical != null);
        Assert.Equal(expected == SheetStatus.SobDemanda, panel.OnDemand.Any(c => c.ItemId == 12));
        if (critical != null)
            Assert.Equal((expected == SheetStatus.Urgente, recurring ? CriticalReason.Cobertura : stock == 0 ? CriticalReason.SemEstoque : CriticalReason.Minimo),
                (critical.Urgent, critical.Reason));
        // Uso esporádico não tem data prevista para acabar, nem entra em Podem faltar.
        if (!recurring) Assert.Null(state.RuptureOn);
        if (!recurring) Assert.DoesNotContain(panel.Rupture, r => r.ItemId == 12);
    }

    [Fact]
    public void ProductThatCannotRunOutIsCriticalEvenWithoutConsumption()
    {
        // Ativo, sem nenhuma saída em 6 meses: a criticidade Z zerada e o saldo abaixo do mínimo entram; sem mínimo, não.
        var antidote = Item(12, "ANTIDOTO DE TESTE") with { Criticality = XyzCriticality.Z };
        var empty = HomeDashboardService.Build(With(antidote, 0, null)).Critical.Single(c => c.ItemId == 12);
        Assert.Equal((CriticalReason.SemEstoque, null, true), (empty.Reason, empty.Coverage, empty.Urgent));
        var low = With(antidote, 2, null) with { Minimums = new Dictionary<int, DashboardMinimum> { [12] = new(6, "996") } };
        var below = HomeDashboardService.Build(low).Critical.Single(c => c.ItemId == 12);
        Assert.Equal((CriticalReason.Minimo, 6m, "996", null), (below.Reason, below.Minimum, below.MinimumStock, below.RuptureOn));
        Assert.Equal(SheetStatus.SemConsumo, ProductSheetService.Status(HomeDashboardService.Evaluate(With(antidote, 2, null), 12)));
        // O mínimo do 997 não olha o saldo do 996.
        var elsewhere = low with { Minimums = new Dictionary<int, DashboardMinimum> { [12] = new(1, "997") } };
        Assert.True(HomeDashboardService.Evaluate(elsewhere, 12).BelowMinimum);
    }

    [Fact]
    public void WeeksOfTheFamilyAreJoinedAndShortHistoryAsksForLess()
    {
        // Cada filho saiu em uma semana diferente: a família saiu em três.
        var usage = new[] { (2, 0b1), (3, 0b10), (4, 0b10000) };
        var data = Scenario() with { Usage = usage.Select(u => new DashboardUsage(u.Item1, 180, 60, 360, Today.AddDays(-1), u.Item2)).ToList() };
        var state = HomeDashboardService.Evaluate(data, 1);
        Assert.Equal((3, 13, true), (state.ActivePeriods, state.Periods, state.Recurring));
        var two = data with { Usage = data.Usage.Take(2).ToList() };
        Assert.False(HomeDashboardService.Evaluate(two, 1).Recurring);
        // Com 45 dias registrados, 2 semanas bastam: a falta de histórico não tira o produto da lista.
        var recent = HomeDashboardService.Evaluate(two with { Covered90 = 45 }, 1);
        Assert.Equal((2, 7, true), (recent.ActivePeriods, recent.Periods, recent.Recurring));
    }

    [Fact]
    public void CriticalListIgnoresOrdersAndPutsWhatCannotRunOutFirst()
    {
        DashboardItem[] items =
        [
            Item(20, "B SEM CURVA"), Item(21, "A SEM CURVA"), Item(22, "CURVA A"), Item(23, "ACABA ANTES"),
            Item(24, "CRITICIDADE Z") with { Criticality = XyzCriticality.Z },
        ];
        var stock = new Dictionary<int, decimal> { [20] = 100, [21] = 100, [22] = 100, [23] = 50, [24] = 140 };
        var data = Scenario() with
        {
            Items = items, Families = ProductFamilies.None, Months = [],
            Balances = items.Select(i => new DashboardBalance(i.Id, "996", stock[i.Id], Far)).ToList(),
            Usage = items.Select(i => new DashboardUsage(i.Id, 900, 300, 1800, Today.AddDays(-1), EveryWeek)).ToList(),
            // A SC chega amanhã e não muda a data em que o estoque de hoje acaba.
            Orders = [new DashboardOrder(23, "7009", 5000, Today.AddDays(1))],
            Abc = new Dictionary<string, string> { ["10022"] = "A" },
        };
        var critical = HomeDashboardService.Build(data).Critical;
        Assert.Equal(["CRITICIDADE Z", "ACABA ANTES", "CURVA A", "A SEM CURVA", "B SEM CURVA"], critical.Select(c => c.Name));
        Assert.Equal([14, 5, 10, 10, 10], critical.Select(c => c.RuptureOn!.Value.DayNumber - Today.DayNumber));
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
            Item New(string code, string name) =>
                new() { Code = code, Name = name, Unit = "AMP", CreatedAt = DateTime.UtcNow };
            var head = New("20001", "ONDANSETRONA 4MG/2ML INJ (M)");
            var a = New("20002", "ONDANSETRONA 4MG/2ML INJ FABRICANTE A");
            var b = New("20003", "ONDANSETRONA 4MG/2ML INJ FABRICANTE B");
            var line = New("20004", "EQUIPO LINHA ARTERIAL");
            db.Items.AddRange(head, a, b, line);
            await db.SaveChangesAsync();
            var expiry = new DateTime(2028, 1, 31, 0, 0, 0, DateTimeKind.Utc);
            foreach (var (item, site, quantity) in new[] { (a, pharmacy, 40m), (b, caf, 20m), (line, caf, 60m) })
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
        Assert.Equal(("Medicamento", ProductKind.Medication), (critical.Type, critical.Kind!.Value));
        Assert.Equal((master, 60m, 5m, 12m), (critical.ItemId, critical.Stock, critical.DailyAverage, critical.Coverage));
        Assert.Equal(Today.AddDays(12), critical.RuptureOn);
        Assert.Equal((Today.AddDays(-1), 90, false), (panel.Freshness.ConsumptionThrough, panel.Freshness.CoveredDays, panel.Freshness.MonthlyBasis));
        Assert.Equal(new DateTime(2026, 12, 17, 10, 0, 0, DateTimeKind.Utc), panel.Freshness.MirrorAt);
        var transfer = Assert.Single(panel.Transfers);
        Assert.Equal(("20004", "999", "2390", "Consumo concentrado", 60m), (transfer.Code, transfer.FromCode, transfer.ToCode, transfer.Rule, transfer.Quantity));
        Assert.Equal((new DateOnly(2026, 6, 1), new DateOnly(2026, 11, 1)), (panel.Freshness.SectorFrom!.Value, panel.Freshness.SectorTo!.Value));
        // 60 AMP a 1 AMP/dia zeram no dia 60 (janela 3, dias 60 a 89); filhos não aparecem em nenhum bloco.
        Assert.Equal((Today.AddDays(60), 3), (Assert.Single(panel.Rupture).RuptureOn, panel.Rupture[0].Month));
        Assert.Empty(panel.Slow);
    }
}
