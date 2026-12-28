using Microsoft.EntityFrameworkCore;
using Fiora.Domain.Entities;
using Fiora.Services.Intelligence;
using Xunit;

namespace Fiora.Consumption.Tests;

/// <summary>Ficha do produto com dados sintéticos. Códigos, nomes, fornecedores e quantidades foram inventados para o teste.</summary>
public sealed class ProductSheetTests(ConsumptionDatabase database) : IClassFixture<ConsumptionDatabase>
{
    private static readonly DateOnly Today = new(2026, 12, 17);
    private const int EveryWeek = (1 << StockRules.DemandWeeks) - 1;
    private static readonly DateOnly Far = new(2028, 1, 31);

    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 12, 17, 15, 0, 0, TimeSpan.Zero);
    }

    private static DashboardItem Item(int id, string name, string unit = "AMP") =>
        new(id, (10000 + id).ToString(), name, unit, true, null, null, false);

    private static readonly DashboardLocation[] Locations =
        [
            new("996", "ALMOXARIFADO", PurchaseStockRole.Purchase), new("997", "FARMACIA", PurchaseStockRole.Purchase),
            new("999", "CAF", PurchaseStockRole.Purchase), new("3001", "CARRINHO UTI", null),
        ];

    /// <summary>
    /// Midazolam 10 mg/2 mL (M) com três filhos: 40 AMP na farmácia, 20 AMP na farmácia (lote que vence em 20 dias), 10 AMP no
    /// CAF e 5 AMP num carrinho (fora da cobertura); 4 + 2 + 1 AMP/dia. Família: 70 AMP utilizáveis ÷ 7 AMP/dia = 10 dias.
    /// </summary>
    private static SheetData Scenario(int requested = 3)
    {
        var items = new[]
        {
            Item(1, "MIDAZOLAM 10MG/2ML INJ (M)"), Item(2, "MIDAZOLAM 10MG/2ML INJ CRISTALIA"),
            Item(3, "MIDAZOLAM 5MG/ML 2ML SOL INJ HIPOLABOR"), Item(4, "MIDAZOLAM 10MG/2ML AMPOLA BLAU"),
        };
        var balances = new[]
        {
            new DashboardBalance(2, "997", 40, Far), new DashboardBalance(3, "997", 20, Today.AddDays(20)), new DashboardBalance(4, "999", 10, Far),
            new DashboardBalance(4, "3001", 5, Far),
        };
        var usage = new[]
        {
            new DashboardUsage(2, 360, 120, 720, Today.AddDays(-1), EveryWeek), new DashboardUsage(3, 180, 60, 360, Today.AddDays(-1), EveryWeek),
            new DashboardUsage(4, 90, 30, 180, Today.AddDays(-2), EveryWeek),
        };
        var orders = new[]
        {
            new DashboardOrder(2, "7007", 30, Today.AddDays(5), "FORNECEDOR TESTE A", 30, 0),
            new DashboardOrder(3, "7003", 12, Today.AddDays(-2), "FORNECEDOR TESTE B", 20, 8),
        };
        var families = ProductFamilies.From([(2, 1, "10002", "10001"), (3, 1, "10003", "10001"), (4, 1, "10004", "10001")]);
        var expiry = new[] { new DashboardExpiry("10003", 6, 12, Today.AddDays(20), "L-20") };
        var prices = new Dictionary<string, decimal> { ["10002"] = 2m, ["10003"] = 2.5m };
        var home = new HomeData(Today, new DateTime(2026, 12, 17, 11, 0, 0, DateTimeKind.Utc), Today.AddDays(-1), 90, 30, items, families,
            Locations, balances, usage, [], orders, [new DashboardSector("10002", "12", "UTI ADULTO", 300), new DashboardSector("10003", "13", "CENTRO CIRURGICO", 100)],
            new(2026, 6, 1), new(2026, 11, 1), expiry, new Dictionary<string, string> { ["10001"] = "A" }, code => prices.TryGetValue(code, out var p) ? p : null,
            Covered180: 180, CoverageFrom: Today.AddDays(-180))
        { Types = new Dictionary<int, DashboardType> { [1] = new("Medicamento", ProductKind.Medication, false, Controlled: true) } };

        var lots = new[]
        {
            new SheetLotRow(2, "L-FAR", "997", 40, Far, false), new SheetLotRow(3, "L-20", "997", 20, Today.AddDays(20), false),
            new SheetLotRow(4, "L-CAF", "999", 10, Far, false), new SheetLotRow(4, "L-CAR", "3001", 5, Far, false),
            new SheetLotRow(3, "L-OLD", "996", 3, Today.AddDays(-5), false),
        };
        // Doze competências: dez com consumo crescente, uma importada sem registro da família e uma não importada.
        var history = new List<SheetMonthRow>();
        var imported = new HashSet<DateOnly>();
        for (var i = 0; i < 12; i++)
        {
            var month = new DateOnly(2025, 12, 1).AddMonths(i);
            if (i == 3) continue;
            imported.Add(month);
            if (i == 5) continue;
            history.Add(new(2, month, 100 + 10 * i, true, "AMP"));
            history.Add(new(3, month, 50, true, "AMP"));
        }
        var daily = Enumerable.Range(1, 60).Where(i => i != 10).SelectMany(i => new[]
            { new SheetDailyRow(2, Today.AddDays(-i), 4), new SheetDailyRow(3, Today.AddDays(-i), 2) }).ToList();
        var covered = Enumerable.Range(1, 60).Where(i => i != 20).Select(i => Today.AddDays(-i)).ToHashSet();
        var entries = new[]
        {
            new SheetEntryRow(1, 2, Today.AddDays(-400), "FORNECEDOR TESTE A", "NF-1", 100, "AMP", 2.00m, 200),
            new SheetEntryRow(2, 3, Today.AddDays(-90), "FORNECEDOR TESTE B", "NF-2", 100, "AMP", 2.40m, 240),
            new SheetEntryRow(3, 2, Today.AddDays(-30), "FORNECEDOR TESTE A", "NF-3", 50, "AMP", 3.00m, 150),
            // Caixa com 10 ampolas: fica na lista, mas não entra na média de preço por ampola.
            new SheetEntryRow(4, 4, Today.AddDays(-10), "FORNECEDOR TESTE C", "NF-4", 2, "CX", 30m, 60),
        };
        var requests = new[] { new SheetRequestRow("Pedido de teste de dezembro", new(2026, 12, 1), 2, 120, RequestState.AprovadoSemSc) };
        var suggestions = new[] { new SheetSuggestion(9, "10009", "MIDAZOLAM 10MG/2ML INJ GENERICO", "AMP", 1, "10001", "MIDAZOLAM 10MG/2ML INJ (M)", true, "Mesma dose") };
        return new(home, 1, requested, new("997", null, 30, null, null, null, 1, 10, null), lots, history, imported, daily, covered, requests, entries,
            suggestions, new DateOnly(2026, 11, 1), new HashSet<string> { "10002" });
    }

    [Fact]
    public void ChildOpensTheMasterSheetWithSummedStockAndTheChildHighlighted()
    {
        var sheet = ProductSheetService.Build(Scenario());
        Assert.Equal(("10001", "10003", true), (sheet.Product.Code, sheet.Highlight, sheet.Product.HasChildren));
        // 75 AMP válidos em todos os locais (70 nos estoques do pedido e 5 no carrinho). A cobertura usa todos: 75 ÷ 7 = 10,7 dias.
        Assert.Equal((75m, 70m, 7m, 10.714m), (sheet.Kpis.Total, sheet.Kpis.Usable, sheet.Kpis.Average90, sheet.Kpis.Coverage));
        Assert.Equal(SheetStatus.Critico, sheet.Status);
        Assert.Equal(("A", "Medicamento"), (sheet.Product.Abc, sheet.Product.Type));
        Assert.Equal(40 * 2m + 20 * 2.5m, sheet.Kpis.Value);
        Assert.True(sheet.Kpis.PartialValue);
        Assert.Equal(("FARMACIA", "Medicamento"), (sheet.Rules.DefaultStockName, sheet.Rules.Section));

        // O mesmo cálculo do painel do Início para a mesma família. Só a data muda: a lista de críticos conta apenas o estoque de
        // hoje (75 ÷ 7), e a ficha soma a SC de 30 AMP que chega em 5 dias (105 ÷ 7).
        var critical = Assert.Single(HomeDashboardService.Build(Scenario().Home).Critical);
        Assert.Equal((critical.Stock, critical.Coverage, critical.DailyAverage), (sheet.Kpis.Total, sheet.Kpis.Coverage, sheet.Kpis.Rate));
        Assert.Equal((Today.AddDays(10), Today.AddDays(15)), (critical.RuptureOn, sheet.Kpis.RuptureOn));
    }

    [Fact]
    public void FamilyTableSplitsStockAndConsumptionByMember()
    {
        var family = ProductSheetService.Build(Scenario()).Family;
        Assert.Equal(["10001", "10002", "10003", "10004"], family.Members.Select(m => m.Code));
        Assert.True(family.Members[0].IsMaster);
        Assert.Equal([0m, 40m, 20m, 15m], family.Members.Select(m => m.Stock));
        Assert.Equal([0m, 40m, 20m, 10m], family.Members.Select(m => m.Usable));
        Assert.Equal([0m, 0.5714m, 0.2857m, 0.1429m], family.Members.Select(m => m.Share ?? 0));
        Assert.Equal((90, false), (family.ShareDays, family.ShareMonthly));
        Assert.Equal(3.00m, family.Members[1].LastPurchase!.UnitPrice);
        Assert.Null(family.Members[3].LastPurchase);
        Assert.Equal("10009", Assert.Single(family.Suggestions).Code);
    }

    [Fact]
    public void ProjectionFollowsTheDashboardRuleWithArrivalsExpiryAndRupture()
    {
        var sheet = ProductSheetService.Build(Scenario());
        var projection = sheet.Projection;
        Assert.True(projection.Available);
        Assert.Equal((7m, 105m), (projection.Rate, projection.Level));
        Assert.Equal(90, projection.Points.Count);
        Assert.Equal(sheet.Kpis.RuptureOn, projection.RuptureOn);
        // 75 AMP de todos os locais, menos 7 do primeiro dia.
        Assert.Equal(68m, projection.Points[0].Stock);
        var arrival = Assert.Single(projection.Events, e => e.Kind == ProjectionEventKind.Chegada);
        Assert.Equal((Today.AddDays(5), 30m, "7007"), (arrival.Date, arrival.Quantity, arrival.Reference));
        Assert.Contains(projection.Events, e => e.Kind == ProjectionEventKind.Ruptura && e.Date == projection.RuptureOn);
        // A SC atrasada não entra na curva.
        Assert.DoesNotContain(projection.Events, e => e.Reference == "7003");
    }

    [Fact]
    public void ConsumptionKeepsGapsZerosAndTheTrend()
    {
        var consumption = ProductSheetService.Build(Scenario()).Consumption;
        Assert.Equal(12, consumption.Months.Count);
        Assert.Equal(new DateOnly(2025, 12, 1), consumption.Months[0].Month);
        Assert.Null(consumption.Months[3].Quantity);
        Assert.Equal(0m, consumption.Months[5].Quantity);
        Assert.Equal(150m, consumption.Months[0].Quantity);
        Assert.Equal(TrendDirection.Alta, consumption.Trend!.Direction);
        Assert.Equal(60, consumption.Days.Count);
        Assert.Equal(Today.AddDays(-1), consumption.Days[^1].Date);
        Assert.Null(consumption.Days.Single(x => x.Date == Today.AddDays(-20)).Quantity);
        Assert.Equal(0m, consumption.Days.Single(x => x.Date == Today.AddDays(-10)).Quantity);
        Assert.Equal(6m, consumption.Days.Single(x => x.Date == Today.AddDays(-11)).Quantity);
        Assert.Equal([("UTI ADULTO", 0.75m), ("CENTRO CIRURGICO", 0.25m)], consumption.Sectors.Select(x => (x.Name, x.Share)));
    }

    [Fact]
    public void StockByLocationAndLotsFlagExpiryAndWhichStocksCountInTheOrder()
    {
        var sheet = ProductSheetService.Build(Scenario());
        Assert.Equal([("997", 60m, true), ("999", 10m, true), ("3001", 5m, false), ("996", 0m, true)],
            sheet.Locations.Select(l => (l.Code, l.Quantity, l.Counts)));
        Assert.Equal(3m, sheet.Locations.Single(l => l.Code == "996").Expired);
        var soon = sheet.Lots.Single(l => l.Batch == "L-20");
        Assert.Equal((LotState.VenceEmBreve, 20, 6m), (soon.State, soon.Days, soon.AtRisk));
        Assert.Equal(LotState.Vencido, sheet.Lots.Single(l => l.Batch == "L-OLD").State);
        Assert.Equal("L-OLD", sheet.Lots[0].Batch);
    }

    [Fact]
    public void PurchasesShowOpenOrdersPricesAndApprovedRequests()
    {
        var purchases = ProductSheetService.Build(Scenario()).Purchases;
        Assert.Equal([("7003", true, 12m), ("7007", false, 30m)], purchases.Orders.Select(o => (o.Number, o.Late, o.Remaining)));
        Assert.Equal(RequestState.AprovadoSemSc, Assert.Single(purchases.Requests).State);
        Assert.Equal(["10004", "10002", "10003", "10002"], purchases.Entries.Select(e => e.Code));
        // Doze meses em ampola: (100 × 2,40 + 50 × 3,00) ÷ 150 = 2,60; a entrada em caixa e a de 400 dias ficam fora.
        Assert.Equal((2.6m, 3.00m, 2.40m, 2), (purchases.Prices.Average, purchases.Prices.Last, purchases.Prices.Previous, purchases.Prices.Entries));
        Assert.Equal(0.1538m, purchases.Prices.Variation);
    }

    [Fact]
    public void AlertsCoverCoverageLateOrdersPlaceExpiryAndDataQuality()
    {
        var alerts = ProductSheetService.Build(Scenario()).Alerts;
        Assert.Equal(AlertKind.Cobertura, alerts[0].Kind);
        Assert.Equal(AlertLevel.Critico, alerts[0].Level);
        var late = alerts.Single(a => a.Kind == AlertKind.EntregaVencida);
        Assert.Equal((12m, "7003"), (late.Quantity, late.Reference));
        var transfer = alerts.Single(a => a.Kind == AlertKind.Transferencia);
        Assert.Equal((10m, "999", "997 · FARMACIA"), (transfer.Quantity, transfer.Reference, transfer.Target));
        Assert.Equal(6m, alerts.Single(a => a.Kind == AlertKind.Validade).Quantity);
        Assert.Equal(3m, alerts.Single(a => a.Kind == AlertKind.LoteVencido).Quantity);
        Assert.Equal("CX", alerts.Single(a => a.Kind == AlertKind.UnidadeEntrada).Reference);
        Assert.Equal("10003", alerts.Single(a => a.Kind == AlertKind.PrecoAusente).Reference);
        Assert.Contains(alerts, a => a.Kind == AlertKind.Sugestoes && a.Count == 1);
        Assert.DoesNotContain(alerts, a => a.Kind == AlertKind.Ruptura);
    }

    [Fact]
    public void MasterOpenedDirectlyHasNoHighlight()
    {
        var sheet = ProductSheetService.Build(Scenario(requested: 1));
        Assert.Null(sheet.Highlight);
        Assert.Equal("10001", sheet.Product.Code);
    }

    [Fact]
    public void StatusFollowsCoverageBands()
    {
        var baseState = HomeDashboardService.Evaluate(Scenario().Home, 1);
        Assert.Equal(SheetStatus.Urgente, ProductSheetService.Status(baseState with { Coverage = 6.9m }));
        Assert.Equal(SheetStatus.Regular, ProductSheetService.Status(baseState with { Coverage = 15m }));
        Assert.Equal(SheetStatus.Excesso, ProductSheetService.Status(baseState with { Coverage = 91m }));
        Assert.Equal(SheetStatus.SemConsumo, ProductSheetService.Status(baseState with { Coverage = null, Rate = 0, Average90 = 0, Recurring = false }));
        Assert.Equal(SheetStatus.SemMovimento, ProductSheetService.Status(baseState with { Coverage = null, Rate = 0, Average90 = 0, Total = 0 }));
        Assert.Equal(SheetStatus.UnidadeDivergente, ProductSheetService.Status(baseState with { CompatibleUnit = false }));
        Assert.Equal(SheetStatus.SobDemanda, ProductSheetService.Status(baseState with { Recurring = false }));
    }

    [Fact]
    public void SporadicProductHasNoProjectionAndExplainsWhyItIsOrIsNotCritical()
    {
        // A mesma família saindo só na última semana: 75 AMP ÷ 7 AMP/dia dariam 10 dias, mas a média não prevê quando acaba.
        var data = Scenario();
        var sporadic = data with { Home = data.Home with { Usage = data.Home.Usage.Select(u => u with { Weeks = 1 }).ToList() } };
        var sheet = ProductSheetService.Build(sporadic);
        Assert.Equal((SheetStatus.SobDemanda, false, 1, 13), (sheet.Status, sheet.Kpis.Recurring, sheet.Kpis.ActivePeriods, sheet.Kpis.Periods));
        Assert.False(sheet.Projection.Available);
        Assert.Null(sheet.Kpis.RuptureOn);
        Assert.Equal((AlertLevel.Informativo, 1), (sheet.Alerts.Single(a => a.Kind == AlertKind.SobDemanda).Level, sheet.Alerts.Single(a => a.Kind == AlertKind.SobDemanda).Count));
        Assert.DoesNotContain(sheet.Alerts, a => a.Kind is AlertKind.Cobertura or AlertKind.Ruptura or AlertKind.Essencial);

        var minimum = ProductSheetService.Build(sporadic with
        {
            Home = sporadic.Home with { Minimums = new Dictionary<int, DashboardMinimum> { [1] = new(100, "997") } },
        });
        Assert.Equal(SheetStatus.Critico, minimum.Status);
        Assert.Equal((AlertKind.Essencial, 100m, "997"), (minimum.Alerts[0].Kind, minimum.Alerts[0].Quantity, minimum.Alerts[0].Reference));
    }

    [Fact]
    public void TrendNeedsSixCompleteMonths()
    {
        var month = new DateOnly(2026, 1, 1);
        Assert.Null(ProductSheetService.Trend([(0, month, 10m), (1, month.AddMonths(1), 12m)]));
        var flat = ProductSheetService.Trend(Enumerable.Range(0, 6).Select(i => (i, month.AddMonths(i), 100m + (i % 2))).ToList());
        Assert.Equal(TrendDirection.Estavel, flat!.Direction);
        var down = ProductSheetService.Trend(Enumerable.Range(0, 6).Select(i => (i, month.AddMonths(i), 200m - 20 * i)).ToList());
        Assert.Equal((TrendDirection.Queda, -20m, 200m, 100m), (down!.Direction, down.Slope, down.FromValue, down.ToValue));
    }

    [Fact]
    public void SearchFindsCodesWithLeadingZerosNamesWithoutAccentsAndShowsTheMaster()
    {
        var items = new[]
        {
            new FamilyMember(1, "00123", "DIPIRONA SÓDICA 500MG/ML 2ML INJ (M)", "AMP", true),
            new FamilyMember(2, "01230", "DIPIRONA SODICA 500MG/ML 2ML INJ FABRICANTE", "AMP", true),
            new FamilyMember(3, "123", "AGULHA 25X7", "UN", false),
            new FamilyMember(4, "55123", "SERINGA 10ML", "UN", true),
        };
        var families = ProductFamilies.From([(2, 1, "01230", "00123")]);
        Assert.Equal(["123", "00123", "55123", "01230"], ProductSheetService.Search(items, families, "123").Select(h => h.Code));
        var hits = ProductSheetService.Search(items, families, "dipirona sodica");
        Assert.Equal(["00123", "01230"], hits.Select(h => h.Code));
        Assert.Equal(("00123", null), (hits[1].MasterCode, hits[0].MasterCode));
        Assert.Empty(ProductSheetService.Search(items, families, "   "));
    }

    [PostgresFact]
    public async Task ReadsTheSheetFromTheDatabase()
    {
        await database.ClearAsync();
        int master, child;
        await using (var db = database.CreateDbContext())
        {
            async Task<Location> Place(string code, string name) =>
                await db.Locations.SingleOrDefaultAsync(l => l.Code == code) ?? db.Locations.Add(new Location { Code = code, Name = name, PurchaseRole = PurchaseStockRole.Purchase }).Entity;
            var pharmacy = await Place("997", "FARMACIA");
            var caf = await Place("999", "CAF");
            Item New(string code, string name) => new() { Code = code, Name = name, Unit = "AMP", CreatedAt = DateTime.UtcNow };
            var head = New("030001", "ONDANSETRONA 4MG/2ML INJ (M)");
            var a = New("030002", "ONDANSETRONA 4MG/2ML INJ FABRICANTE A");
            var b = New("030003", "ONDANSETRONA 4MG/2ML INJ FABRICANTE B");
            db.Items.AddRange(head, a, b);
            await db.SaveChangesAsync();
            var expiry = new DateTime(2028, 1, 31, 0, 0, 0, DateTimeKind.Utc);
            foreach (var (item, site, quantity) in new[] { (a, pharmacy, 40m), (b, caf, 20m) })
                db.Add(new StockBalance { Item = item, Location = site, Quantity = quantity, UpdatedAt = new DateTime(2026, 12, 17, 10, 0, 0, DateTimeKind.Utc),
                    Batch = new() { Item = item, BatchNumber = "L" + item.Code, Validity = expiry } });
            for (var day = 1; day <= 90; day++)
                db.DailyConsumptions.AddRange(new DailyConsumption { ItemId = a.Id, Date = Today.AddDays(-day), Quantity = 4 },
                    new DailyConsumption { ItemId = b.Id, Date = Today.AddDays(-day), Quantity = 1 });
            db.MonthlyConsumptions.Add(new MonthlyConsumption { ItemId = a.Id, Year = 2026, Month = 11, TotalQuantity = 120, RecordedDays = 30, IsComplete = true, ReportUnit = "AMP" });
            var import = new StockEntryImport { Id = Guid.NewGuid(), ReferenceMonth = new(2026, 12, 1), SourceFileName = "entradas.csv", ImportedAt = DateTimeOffset.UtcNow, EntryCount = 1 };
            db.Add(import);
            db.StockEntries.Add(new StockEntry { ImportId = import.Id, ItemId = b.Id, EntryDate = Today.AddDays(-15), DocumentTypeCode = "1",
                ProductDescription = b.Name, Unit = "AMP", Supplier = "FORNECEDOR TESTE", InvoiceNumber = "123", Sector = "CAF", UnitPrice = 1.5m, Quantity = 100, TotalValue = 150 });
            // A SC traz o código sem o zero à esquerda; a data prevista foi digitada pelo comprador.
            var solicitation = new PurchaseSolicitation { Number = "5500", Quotation = "1234567", IssuedOn = Today.AddDays(-3), Source = "Arquivo", FileName = "sc.pdf",
                ReadBy = "teste", ReadAt = DateTimeOffset.UtcNow, Lines = [new() { Position = 1, Code = "30002", Description = a.Name, Unit = "AMP", Quantity = 100 }] };
            db.Add(solicitation);
            await db.SaveChangesAsync();
            db.Add(new SolicitationItemUpdate { SolicitationId = solicitation.Id, Code = "30002", Unit = "AMP", Version = 1, Expected = Today.AddDays(4),
                Supplier = "FORNECEDOR TESTE", CreatedBy = "teste", CreatedAt = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync();
            (master, child) = (head.Id, b.Id);
            var links = new ProductFamilyService(database, TimeProvider.System);
            Assert.Null(await links.ConfirmAsync(new(a.Id, head.Id), "Farmácia", default));
            Assert.Null(await links.ConfirmAsync(new(b.Id, head.Id), "Farmácia", default));
        }

        var service = new ProductSheetService(database, new Clock());
        var sheet = await service.ReadAsync("030003", default);
        Assert.NotNull(sheet);
        Assert.Equal((master, "030001", "030003"), (sheet.Product.ItemId, sheet.Product.Code, sheet.Highlight));
        Assert.Equal((60m, 60m, 5m, 12m), (sheet.Kpis.Total, sheet.Kpis.Usable, sheet.Kpis.Average90, sheet.Kpis.Coverage));
        var order = Assert.Single(sheet.Purchases.Orders);
        Assert.Equal(("5500", "030002", false, 100m, Today.AddDays(4)), (order.Number, order.Code, order.Late, order.Remaining, order.Expected));
        Assert.Equal(1.5m, sheet.Kpis.LastPurchase!.UnitPrice);
        Assert.Equal(["030001", "030002", "030003"], sheet.Family.Members.Select(m => m.Code));
        Assert.Equal(0.2m, sheet.Family.Members.Single(m => m.ItemId == child).Share);
        Assert.Equal(120m, sheet.Consumption.Months.Single(m => m.Month == new DateOnly(2026, 11, 1)).Quantity);
        Assert.Equal(60, sheet.Consumption.Days.Count);
        Assert.True(sheet.Projection.Available);
        Assert.Null(await service.ReadAsync("999999", default));
        Assert.Equal(["030003"], (await service.SearchAsync("030003", default)).Select(h => h.Code));
        Assert.Equal("030001", (await service.SearchAsync("fabricante b", default)).Single().MasterCode);
    }
}
