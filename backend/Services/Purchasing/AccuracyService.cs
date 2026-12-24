using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Models.Purchasing;
using Fiora.Services.Intelligence;

namespace Fiora.Services.Purchasing;

/// <summary>Estoque de uma etapa nos estoques do pedido: cobertura em dias e giro anualizado pelo consumo dos últimos 90 dias.</summary>
public sealed record StageStock(string Stage, int Items, decimal StockValue, decimal DailyValue, decimal? CoverageDays, decimal? Turnover);
/// <summary>Lotes que ainda tinham saldo no dia da validade, pelo histórico diário do espelho.</summary>
public sealed record ExpiryLoss(DateOnly Month, int Lots, decimal Value, int Unpriced);
public sealed record AvailabilityRow(string Group, int Items, int ItemDays, decimal? Share);
public sealed record Availability(int Days, DateOnly? From, DateOnly? To, AvailabilityRow[] Rows);
public sealed record AccuracyReport(DateOnly? From, DateOnly? To, int Origins, int Horizon, int Unpriced, AccuracyRow? Overall,
    AccuracyRow[] ByPattern, AccuracyRow[] ByAbc, AccuracyRow[] ByStage, StageStock[] Stocks, ExpiryLoss[] Losses, Availability Availability);

/// <summary>Fase 5, P8: acurácia da previsão contra a planilha, cobertura, giro, perda por validade e disponibilidade.</summary>
public sealed class AccuracyService(IDbContextFactory<AppDbContext> factory, TimeProvider clock)
{
    private const int RecentDays = 90, LossMonths = 6;
    private static readonly TimeZoneInfo Brasilia = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
    private static readonly DateOnly NoExpiry = new(9999, 1, 1);

    public async Task<AccuracyReport> ReadAsync(CancellationToken token)
    {
        await using var db = await factory.CreateDbContextAsync(token);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), Brasilia).DateTime);
        var prices = (await db.MonthlyItemPrices.AsNoTracking().Where(p => p.UnitPurchasePrice > 0)
                .Select(p => new { p.ProductCode, p.ReferenceMonth, p.UnitPurchasePrice }).ToListAsync(token))
            .GroupBy(p => p.ProductCode).ToDictionary(g => g.Key, g => g.OrderByDescending(p => p.ReferenceMonth).First().UnitPurchasePrice!.Value);
        var items = await (from i in db.Items.AsNoTracking()
                           join c in db.Set<PurchaseProduct>() on i.Id equals c.ItemId into configs
                           from c in configs.DefaultIfEmpty()
                           select new { i.Id, i.Code, i.ItemType, Saved = (int?)c.Section }).ToDictionaryAsync(i => i.Id, token);
        // Séries, estoque e disponibilidade são do mestre: os filhos somam nele (ponto único em ProductFamilies).
        var families = await ProductFamilies.LoadAsync(db, token);
        string Stage(int id) => items.TryGetValue(id, out var i) ? StageName(Sections.Resolve(i.Saved, i.ItemType)) : "Sem etapa";
        decimal? Own(int id) => items.TryGetValue(id, out var i) && prices.TryGetValue(i.Code, out var p) ? p : null;
        // Mestre sem preço próprio usa o primeiro filho com preço: a unidade da família é a mesma.
        decimal? Price(int id) => Own(id) ?? (families.HasChildren(id) ? families.ChildrenOf(id).Select(Own).FirstOrDefault(p => p.HasValue) : null);

        // Calendário coberto pelas importações do diário, desde o piso da análise (perfil de consumo novo em 2026).
        var imports = await db.ConsumptionImports.AsNoTracking().Where(i => i.RecordedThrough >= AbcXyzService.Floor)
            .Select(i => new { i.ReferenceMonth, i.RecordedThrough }).ToListAsync(token);
        var covered = new HashSet<DateOnly>();
        foreach (var i in imports)
            for (var d = i.ReferenceMonth; d <= i.RecordedThrough && d.Month == i.ReferenceMonth.Month && d < today; d = d.AddDays(1))
                if (d >= AbcXyzService.Floor) covered.Add(d);
        var trials = new List<Trial>();
        DateOnly? from = null, to = null;
        var origins = new List<DateOnly>();
        Dictionary<int, decimal> recent = [];
        if (covered.Count > 0)
        {
            var first = covered.Min();
            var last = covered.Max();
            origins = Accuracy.Origins(first, last);
            var daily = (await db.DailyConsumptions.AsNoTracking().Where(d => d.Date >= first && d.Date <= last)
                    .GroupBy(d => new { d.ItemId, d.Date }).Select(g => new { g.Key.ItemId, g.Key.Date, Quantity = g.Sum(x => x.Quantity) })
                    .ToListAsync(token)).GroupBy(d => families.MasterOf(d.ItemId));
            foreach (var group in daily)
            {
                var quantities = group.GroupBy(d => d.Date).ToDictionary(g => g.Key, g => g.Sum(d => d.Quantity));
                var series = new Accuracy.Series(first, last, covered, quantities);
                trials.AddRange(Accuracy.Trials(group.Key, series, origins));
                if (series.Total(last, RecentDays) is decimal sum && sum > 0) recent[group.Key] = sum / RecentDays;
            }
            if (origins.Count > 0) (from, to) = (origins[0], origins[^1].AddDays(Accuracy.Horizon));
        }

        // Cobertura, giro e disponibilidade comparam o consumo do hospital com o saldo: só com o saldo inteiro à vista.
        var whole = recent.Where(r => !families.Partial(db.Access, r.Key)).ToDictionary(r => r.Key, r => r.Value);
        var priced = trials.Where(t => Price(t.ItemId).HasValue).Select(t => (Trial: t, Price: Price(t.ItemId)!.Value)).ToList();
        var unpriced = trials.Where(t => !Price(t.ItemId).HasValue).Select(t => t.ItemId).Distinct().Count();
        var patterns = await AbcXyzService.PatternsAsync(db, to ?? today, token);
        var classes = await AbcXyzService.ClassesAsync(db, today, token);
        string Abc(int id) => items.TryGetValue(id, out var i) && classes?.Classes.TryGetValue(i.Code, out var c) == true ? c! : "Sem classe";
        AccuracyRow[] By(Func<int, string> key, IEnumerable<string>? order = null)
        {
            var groups = priced.GroupBy(r => key(r.Trial.ItemId)).ToDictionary(g => g.Key, g => Accuracy.Summarize(g.Key, g));
            var keys = (order ?? []).Where(groups.ContainsKey).Concat(groups.Keys.Where(k => order?.Contains(k) != true).Order());
            return keys.Select(k => groups[k]).ToArray();
        }

        return new(from, to, origins.Count, Accuracy.Horizon, unpriced, priced.Count == 0 ? null : Accuracy.Summarize("Todos", priced),
            By(id => PatternName(patterns(id).Kind), [.. Enum.GetValues<DemandKind>().Select(k => PatternName(k)), PatternName(null)]),
            By(Abc, ["A", "B", "C", "Sem classe"]),
            By(Stage, [.. Sections.Current.Select(s => Sections.Names[s]), .. Sections.Sectors, Sections.ByStockName, "Sem etapa"]),
            await StocksAsync(db, whole, Stage, Price, families, token), await LossesAsync(db, today, id => Own(id) ?? Price(families.MasterOf(id)), token),
            await AvailabilityAsync(db, today, whole, Abc, families, token));
    }

    private static string StageName(int section) => Sections.StageName(section);
    private static string PatternName(DemandKind? kind) => kind switch
    {
        DemandKind.Suave => "Suave", DemandKind.Erratico => "Errático", DemandKind.Intermitente => "Intermitente",
        DemandKind.Irregular => "Irregular", DemandKind.Esporadico => "Esporádico", _ => "Sem base"
    };

    private static async Task<int[]> PurchaseLocations(AppDbContext db)
    {
        var scope = await PurchaseRequestService.ScopeAsync(db);
        return (await db.Locations.AsNoTracking().Select(l => new { l.Id, l.Code }).ToListAsync()).Where(l => scope.Counts(l.Code)).Select(l => l.Id).ToArray();
    }

    private static async Task<StageStock[]> StocksAsync(AppDbContext db, Dictionary<int, decimal> daily, Func<int, string> stage, Func<int, decimal?> price,
        ProductFamilies families, CancellationToken token)
    {
        var locations = await PurchaseLocations(db);
        var stock = (await db.StockBalances.AsNoTracking().Where(b => b.Quantity > 0 && locations.Contains(b.LocationId))
            .GroupBy(b => b.ItemId).Select(g => new { ItemId = g.Key, Quantity = g.Sum(b => b.Quantity) }).ToListAsync(token))
            .GroupBy(s => families.MasterOf(s.ItemId)).Where(g => !families.Partial(db.Access, g.Key)).ToDictionary(g => g.Key, g => g.Sum(s => s.Quantity));
        return stock.Keys.Union(daily.Keys).Where(id => price(id).HasValue).GroupBy(stage).Select(g =>
        {
            var value = g.Sum(id => stock.GetValueOrDefault(id) * price(id)!.Value);
            var use = g.Sum(id => daily.GetValueOrDefault(id) * price(id)!.Value);
            return new StageStock(g.Key, g.Count(id => stock.ContainsKey(id)), value, use, use > 0 ? value / use : null, value > 0 ? use * 365 / value : null);
        }).OrderByDescending(s => s.StockValue).ToArray();
    }

    private sealed record LotAtExpiry(int ItemId, DateOnly Validity, decimal Quantity);

    private static async Task<ExpiryLoss[]> LossesAsync(AppDbContext db, DateOnly today, Func<int, decimal?> price, CancellationToken token)
    {
        var since = new DateOnly(today.Year, today.Month, 1).AddMonths(1 - LossMonths);
        var locations = await PurchaseLocations(db);
        // Saldo do lote no primeiro espelho do dia da validade em diante: se ainda estava lá, não foi usado a tempo.
        var lots = await db.Database.SqlQuery<LotAtExpiry>($"""
            SELECT DISTINCT ON ("LocationId", "ItemId", "BatchNumber", "Validity") "ItemId", "Validity", "Quantity"
            FROM stock_snapshots
            WHERE "Validity" >= {since} AND "Validity" < {today} AND "Validity" < {NoExpiry} AND "Day" >= "Validity"
              AND "Quantity" > 0 AND "LocationId" = ANY({locations})
              AND (CAST({db.VisibleItems} AS integer[]) IS NULL OR "ItemId" = ANY(CAST({db.VisibleItems} AS integer[])))
            ORDER BY "LocationId", "ItemId", "BatchNumber", "Validity", "Day"
            """).ToListAsync(token);
        return Enumerable.Range(0, LossMonths).Select(i => since.AddMonths(i)).Select(month =>
        {
            var list = lots.Where(l => l.Validity.Year == month.Year && l.Validity.Month == month.Month).ToList();
            return new ExpiryLoss(month, list.Count, list.Sum(l => l.Quantity * (price(l.ItemId) ?? 0)), list.Count(l => price(l.ItemId) == null));
        }).ToArray();
    }

    private sealed record DayStock(DateOnly Day, int ItemId, decimal Quantity);

    /// <summary>
    /// Disponibilidade nos dias com espelho: dos produtos com consumo nos últimos 90 dias, a parte dos produto-dia com saldo
    /// nos estoques do pedido. Aproxima o nível de serviço realizado até haver ciclos de pedido suficientes.
    /// </summary>
    private static async Task<Availability> AvailabilityAsync(AppDbContext db, DateOnly today, Dictionary<int, decimal> daily, Func<int, string> abc,
        ProductFamilies families, CancellationToken token)
    {
        var since = today.AddDays(-RecentDays);
        var locations = await PurchaseLocations(db);
        var days = await db.StockSnapshots.IgnoreQueryFilters().AsNoTracking().Where(s => s.Day >= since && s.Day < today).Select(s => s.Day).Distinct().OrderBy(d => d).ToListAsync(token);
        if (days.Count == 0 || daily.Count == 0) return new(days.Count, null, null, []);
        var items = daily.Keys.ToArray();
        var members = families.Expand(items);
        var stock = (await db.Database.SqlQuery<DayStock>($"""
            SELECT "Day", "ItemId", sum("Quantity") AS "Quantity" FROM stock_snapshots
            WHERE "Day" >= {since} AND "Day" < {today} AND "LocationId" = ANY({locations}) AND "ItemId" = ANY({members})
            GROUP BY 1, 2
            """).ToListAsync(token)).GroupBy(s => (s.Day, ItemId: families.MasterOf(s.ItemId)))
            .Where(g => g.Sum(s => s.Quantity) > 0).Select(g => g.Key).ToHashSet();
        AvailabilityRow Row(string group, IEnumerable<int> ids)
        {
            var list = ids.ToList();
            var possible = list.Count * days.Count;
            var available = list.Sum(id => days.Count(d => stock.Contains((d, id))));
            return new(group, list.Count, possible, possible > 0 ? (decimal)available / possible : null);
        }
        var rows = new[] { Row("Todos", items) }.Concat(items.GroupBy(abc).OrderBy(g => g.Key == "Sem classe" ? "Z" : g.Key).Select(g => Row(g.Key, g))).ToArray();
        return new(days.Count, days[0], days[^1], rows);
    }
}
