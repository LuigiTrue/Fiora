using System.Net;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Xunit;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Models.Analytics;
using Fiora.Services.Implementatios;
using Fiora.Services.Intelligence;
using Fiora.Services.Purchasing;

namespace Fiora.Consumption.Tests;

/// <summary>Análise de estoque: retirada de críticos, ocorrências de atenção e correção pelo IPCA. Dados e índices inventados.</summary>
public sealed class StockAlertTests(ConsumptionDatabase database) : IClassFixture<ConsumptionDatabase>
{
    private static readonly DateOnly Today = new(2026, 12, 17);
    private static readonly DateOnly Far = new(2028, 1, 31);
    private static readonly AlertLimits Limits = new(180, 10);

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class MockStore : IDbContextFactory<AppDbContext>
    {
        private readonly DbContextOptions<AppDbContext> _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        public AppDbContext CreateDbContext() => new(_options);
    }

    private sealed class Bank(string body, HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler
    {
        public List<string> Calls { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Calls.Add(request.RequestUri!.PathAndQuery);
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }

    private static Clock Noon() => new(new(2026, 12, 17, 15, 0, 0, TimeSpan.Zero));

    /// <summary>Consumo igual em todas as semanas de 6 meses para cada produto: <paramref name="stock"/> unidades duram <c>stock / 10</c> dias.</summary>
    private static HomeData Home(params (int Id, decimal Stock, decimal Daily)[] products) => new(Today, null, Today.AddDays(-1), 90, 30,
        products.Select(p => new DashboardItem(p.Id, "00" + p.Id, "PRODUTO DE TESTE " + p.Id, "UN", ItemType.MedicalSupplies, true, null, null, false)).ToList(),
        ProductFamilies.From([]), [new("996", "ALMOXARIFADO", PurchaseStockRole.Purchase)],
        products.Where(p => p.Stock > 0).Select(p => new DashboardBalance(p.Id, "996", p.Stock, Far)).ToList(),
        products.Where(p => p.Daily > 0).Select(p => new DashboardUsage(p.Id, p.Daily * 90, p.Daily * 30, p.Daily * 180, Today.AddDays(-1), (1 << StockRules.DemandWeeks) - 1)).ToList(),
        [], [], [], null, null, [], new Dictionary<string, string>(), _ => 1m, Covered180: 180);

    private static OpenSolicitationLine Request(int id, int item, DateOnly? expected) =>
        new(id, id * 10, "70" + id, Today.AddDays(-20), expected, Today.AddDays(-1), "00" + item, 100, 0, 100, null);

    private static readonly IpcaSeries Ipca = new(new Dictionary<DateOnly, decimal>
    {
        [new(2026, 8, 1)] = 1m, [new(2026, 9, 1)] = 0m, [new(2026, 10, 1)] = 10m, [new(2026, 11, 1)] = 0m,
    });

    [Fact]
    public void EachProductShowsEveryOccurrenceThatRaisedIt()
    {
        var home = Home((101, 50, 10), (102, 50, 10), (103, 300, 10), (104, 300, 10), (105, 300, 10), (106, 9000, 10), (107, 40, 0), (108, 1000, 10));
        OpenSolicitationLine[] requests =
        [
            Request(2, 102, Today.AddDays(12)), // acaba em 5 dias e a entrega é em 12
            Request(3, 103, Today.AddDays(12)), // dura 30 dias: chega a tempo
            Request(4, 104, null),              // acaba em 30 dias e ninguém informou o prazo
            Request(5, 105, Today.AddDays(-2)), // a única entrega prevista venceu
        ];
        PricedEntry[] entries = [new(101, 1, new(2026, 10, 5), 1m, 10, "FORNECEDOR A"), new(101, 2, new(2026, 12, 1), 2m, 10, "FORNECEDOR B")];
        var report = StockAttentionService.Build(home, requests, entries, Ipca, Limits);
        AttentionRow Row(int id) => report.Rows.Single(r => r.ItemId == id);
        Assert.Equal([AttentionKind.CriticoSemSc, AttentionKind.Preco], Row(101).Kinds);
        Assert.Equal([AttentionKind.AcabaAntes], Row(102).Kinds);
        Assert.Equal((Today.AddDays(5), Today.AddDays(12), "702", 100m), (Row(102).RuptureOn, Row(102).Delivery!.Expected, Row(102).Delivery!.Number, Row(102).Delivery!.Missing));
        Assert.DoesNotContain(report.Rows, r => r.ItemId is 103 or 108);
        Assert.Equal([AttentionKind.SemPrazo], Row(104).Kinds);
        Assert.Null(Row(104).Delivery!.Expected);
        Assert.Equal([AttentionKind.AcabaAntes], Row(105).Kinds);
        Assert.Equal(Today.AddDays(-2), Row(105).Delivery!.Expected);
        // 900 dias de cobertura, e saldo sem nenhum consumo em 180 dias.
        Assert.Equal([AttentionKind.Excesso], Row(106).Kinds);
        Assert.Equal([AttentionKind.Excesso], Row(107).Kinds);
        Assert.Equal([1, 2, 1, 1, 2], report.Counts.Select(c => c.Products));
        Assert.Equal([101, 102, 105, 104], report.Rows.Take(4).Select(r => r.ItemId));
    }

    [Fact]
    public void AttentionLooksSixMonthsAheadEvenWithTheShorterForecast()
    {
        // Dura 120 dias: passa da previsão de 3 meses do painel, mas a entrega é só em 130.
        var home = Home((101, 1200, 10));
        Assert.Null(HomeDashboardService.Evaluate(home, 101).RuptureOn);
        Assert.Empty(HomeDashboardService.Build(home).Rupture);
        var row = Assert.Single(StockAttentionService.Build(home, [Request(2, 101, Today.AddDays(130))], [], Ipca, Limits).Rows);
        Assert.Equal((AttentionKind.AcabaAntes, Today.AddDays(120)), (Assert.Single(row.Kinds), row.RuptureOn));
    }

    [Fact]
    public void SporadicProductRaisesNoShortageOccurrence()
    {
        // Os mesmos 5 dias de estoque, com SC sem prazo e sem SC, mas com saída em uma semana só.
        var home = Home((101, 50, 10), (102, 50, 10));
        var sporadic = home with { Usage = home.Usage.Select(u => u with { Weeks = 1 }).ToList() };
        Assert.Equal(2, StockAttentionService.Build(home, [Request(4, 102, null)], [], Ipca, Limits).Rows.Length);
        Assert.Empty(StockAttentionService.Build(sporadic, [Request(4, 102, null)], [], Ipca, Limits).Rows);
        // O que não pode faltar continua avisando que está sem SC.
        var essential = sporadic with { Minimums = new Dictionary<int, DashboardMinimum> { [101] = new(80, null) } };
        var row = Assert.Single(StockAttentionService.Build(essential, [], [], Ipca, Limits).Rows);
        Assert.Equal((101, AttentionKind.CriticoSemSc, null), (row.ItemId, Assert.Single(row.Kinds), row.RuptureOn));
        // Zerado, já acabou: a SC sem prazo dele continua pedindo atenção.
        var empty = essential with { Balances = [] };
        var gone = Assert.Single(StockAttentionService.Build(empty, [Request(4, 101, null)], [], Ipca, Limits).Rows);
        Assert.Equal((AttentionKind.SemPrazo, Today), (Assert.Single(gone.Kinds), gone.RuptureOn));
    }

    [Fact]
    public void LimitsDecideWhatIsHighStockAndRealIncrease()
    {
        var home = Home((101, 1000, 10));
        PricedEntry[] entries = [new(101, 1, new(2026, 11, 5), 1m, 10, "A"), new(101, 2, new(2026, 12, 1), 1.05m, 10, "B")];
        Assert.Empty(StockAttentionService.Build(home, [], entries, Ipca, Limits).Rows);
        Assert.Equal([AttentionKind.Preco, AttentionKind.Excesso], Assert.Single(StockAttentionService.Build(home, [], entries, Ipca, new(90, 4)).Rows).Kinds);
    }

    [Fact]
    public void PriceComparesTheLastPurchaseWithTheCorrectedAverageOfTheYearBefore()
    {
        PricedEntry[] entries =
        [
            new(1, 1, new(2025, 11, 30), 9m, 1000, "FORA DA JANELA"),
            new(1, 2, new(2026, 9, 10), 1m, 30, "A"),    // corrigida por outubro: 1,10
            new(1, 3, new(2026, 10, 20), 1.30m, 10, "B"), // o índice do próprio mês da compra não entra: 1,30
            new(1, 4, new(2026, 12, 2), 1.38m, 5, "C"),
        ];
        var price = StockAttentionService.Compare(entries, Ipca, Today)!;
        // (1,10 × 30 + 1,30 × 10) ÷ 40 = 1,15; 1,38 ÷ 1,15 = +20%.
        Assert.Equal((1.38m, 1.15m, 2, 0.2m), (price.Current, price.Average, price.Purchases, price.Increase));
        Assert.Equal((1.30m, new DateOnly(2026, 10, 20), 1.30m, "C"), (price.Previous, price.PreviousOn, price.PreviousCorrected, price.Supplier));
    }

    [Fact]
    public void PriceNeedsIndexesRecentPurchaseAndSomethingToCompare()
    {
        PricedEntry old = new(1, 1, new(2026, 9, 10), 1m, 1, "A"), last = new(1, 2, new(2026, 12, 2), 2m, 1, "B");
        Assert.Null(StockAttentionService.Compare([old, last], new(new Dictionary<DateOnly, decimal>()), Today));
        Assert.Null(StockAttentionService.Compare([last], Ipca, Today));
        Assert.Null(StockAttentionService.Compare([old, last], Ipca, last.On.AddMonths(12)));
        // Falta outubro entre os índices guardados: melhor não comparar do que comparar errado.
        IpcaSeries gap = new(new Dictionary<DateOnly, decimal> { [new(2026, 9, 1)] = 1m, [new(2026, 11, 1)] = 1m });
        Assert.Null(StockAttentionService.Compare([old, last], gap, Today));
        Assert.Equal(1.1m, Ipca.Factor(new(2026, 9, 30), new(2027, 3, 1)));
    }

    [Fact]
    public async Task IpcaIsStoredOnceAndSurvivesAFailure()
    {
        var store = new MockStore();
        var bank = new Bank("""[{"data":"01/10/2026","valor":"0.56"},{"data":"01/11/2026","valor":"-0.02"},{"data":"mês","valor":"x"}]""");
        IpcaService Service(HttpMessageHandler handler, Clock clock) => new(new(handler) { BaseAddress = new("https://indices.teste/") }, store, clock);
        Assert.Equal(2, await Service(bank, Noon()).RefreshAsync(default));
        Assert.Contains("bcdata.sgs.433", Assert.Single(bank.Calls));
        // O mês anterior já está guardado: nada a buscar.
        Assert.Equal(0, await Service(bank, Noon()).RefreshAsync(default));
        Assert.Single(bank.Calls);
        await Assert.ThrowsAsync<HttpRequestException>(() => Service(new Bank("", HttpStatusCode.ServiceUnavailable), new(new(2027, 2, 3, 12, 0, 0, TimeSpan.Zero))).RefreshAsync(default));
        await using var db = store.CreateDbContext();
        var series = await IpcaService.ReadAsync(db, default);
        Assert.Equal((new DateOnly(2026, 11, 1), 0.9998m), (series.Through, series.Factor(new(2026, 10, 1), new(2026, 11, 30))));
    }

    [Fact]
    public void DismissedProductLeavesTheCriticalListAndCount()
    {
        var home = Home((101, 50, 10), (102, 60, 10));
        var out101 = new CriticalDismissal { ItemId = 101, Reason = "Trocado por similar", DismissedBy = "teste", DismissedAt = Noon().Now, ReturnsOn = Today.AddDays(3) };
        var panel = HomeDashboardService.Build(home, new Dictionary<int, CriticalDismissal> { [101] = out101 });
        Assert.Equal((102, 1, 1), (Assert.Single(panel.Critical).ItemId, panel.Kpis.Critical, panel.Kpis.Urgent));
        var row = Assert.Single(panel.Dismissed);
        Assert.Equal((101, "Trocado por similar", Today.AddDays(3)), (row.Product.ItemId, row.Reason, row.ReturnsOn));
        Assert.DoesNotContain(panel.Rupture, r => r.ItemId == 101);
        // Na aba Atenção ele continua.
        Assert.Contains(StockAttentionService.Build(home, [], [], Ipca, Limits).Rows, r => r.ItemId == 101);
    }

    [PostgresFact]
    public async Task DismissalLastsFifteenDaysAndCanBeUndone()
    {
        await database.ClearAsync();
        int id;
        await using (var db = database.CreateDbContext())
        {
            var item = new Item { Code = "40001", Name = "SONDA DE TESTE", Unit = "UN", ItemType = ItemType.MedicalSupplies, CreatedAt = DateTime.UtcNow };
            db.Add(item);
            await db.SaveChangesAsync();
            id = item.Id;
        }
        var clock = Noon();
        var service = new CriticalDismissals(database, clock);
        async Task<bool> Out(DateOnly day)
        {
            await using var db = database.CreateDbContext();
            return (await CriticalDismissals.ActiveAsync(db, day, default)).ContainsKey(id);
        }
        Assert.False(await service.DismissAsync(-1, null, "teste", default));
        Assert.True(await service.DismissAsync(id, "  ", "teste", default));
        Assert.True(await service.DismissAsync(id, "de novo", "teste", default));
        await using (var db = database.CreateDbContext()) Assert.Null(Assert.Single(await db.Set<CriticalDismissal>().ToListAsync()).Reason);
        Assert.True(await Out(Today.AddDays(14)));
        Assert.False(await Out(Today.AddDays(15)));
        Assert.True(await service.RestoreAsync(id, "outra pessoa", default));
        Assert.False(await Out(Today));
        // Repetir não muda nada; falso é só para produto que não existe.
        Assert.True(await service.RestoreAsync(id, "outra pessoa", default));
        Assert.False(await service.RestoreAsync(-1, "outra pessoa", default));
        Assert.True(await service.DismissAsync(id, "Voltou a faltar", "teste", default));
        Assert.True(await Out(Today));
    }

    [PostgresFact]
    public async Task LimitsStartWithDefaultsAndReportReadsFromTheDatabase()
    {
        await database.ClearAsync();
        var service = new StockAttentionService(database, Noon());
        Assert.Equal(Limits, await service.ReadLimitsAsync(default));
        Assert.Equal(new(120, 12.5m), await service.SaveLimitsAsync(new(120, 12.46m), "teste", default));
        Assert.Equal(new(90, 5m), await service.SaveLimitsAsync(new(90, 5m), "teste", default));
        await using (var db = database.CreateDbContext())
        {
            db.Add(new IpcaIndex { Month = new(2026, 11, 1), Variation = 0.4m, FetchedAt = Noon().Now });
            await db.SaveChangesAsync();
        }
        var report = await service.ReadAsync(default);
        Assert.Equal((new(90, 5m), new DateOnly(2026, 11, 1)), (report.Limits, report.IpcaThrough));
        Assert.Empty(report.Rows);
        await using var clean = database.CreateDbContext();
        await clean.Set<StockAlertSettings>().ExecuteDeleteAsync();
        await clean.Set<IpcaIndex>().ExecuteDeleteAsync();
    }
}
