using System.Data;
using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Models;
using Fiora.Services.Import;
using Fiora.Services.Intelligence;

namespace Fiora.Services.Implementatios;

public sealed record DashboardRow(string Code, string Name, string Site, string Unit, string? Abc,
    decimal Usable, decimal? Coverage, string Status);
public sealed record AccuracyPoint(DateOnly Month, int CheckedItems, int Scope, int Checks, decimal? Percent);
public sealed record CategoryTurn(string Category, decimal? Turns, string? Reason);
public sealed record StockIndicators(DateOnly Today, DateTime? Updated, DateOnly Month, AccuracyPoint[] Accuracy,
    decimal? Turnover, string? TurnoverReason, CategoryTurn[] Categories, decimal? Risk, int UnpricedLots, int RiskLots,
    int Critical, int Evaluable, int CriticalDays, int ExcessDays, DashboardRow[] Rows);

public sealed class StockDashboard(IDbContextFactory<AppDbContext> factory, TimeProvider clock)
{
    private const int CriticalDays = StockRules.CriticalCoverageDays;
    private const int ExcessDays = StockRules.ExcessCoverageDays;

    public async Task<StockIndicators> ReadAsync(DateOnly month, CancellationToken token)
    {
        var today = ReportCalendar.Today(clock);
        var start = month.AddMonths(-5);
        await using var db = await factory.CreateDbContextAsync(token);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        var abc = await AbcConsumptionDashboard.AnalyzeAsync(db, month, month, null, token);
        var classes = abc.Products.ToDictionary(p => p.Code, p => p.HasIssues ? null : p.Class);
        var risk = await StockExpiryRiskService.GetHorizonAsync(db, today, null, token);
        var rows = await CurrentRows(db, today, classes, risk.Updated.HasValue, token);
        var accuracy = await Accuracy(db, start, month.AddMonths(1), token);
        var turns = await Turnover(db, month, today, abc.Products, token);
        var unpriced = risk.Lots.Count(l => l.Value == null);
        decimal? riskValue = risk.Updated == null || (unpriced > 0 && unpriced == risk.Lots.Count)
            ? null : risk.Lots.Sum(l => l.Value ?? 0);
        await tx.CommitAsync(token);
        return new(today, risk.Updated, month, accuracy, turns.Total, turns.Reason, turns.Categories, riskValue,
            unpriced, risk.Lots.Count, rows.Count(r => r.Status == "Crítico"), rows.Count(r => r.Coverage.HasValue), CriticalDays, ExcessDays, rows);
    }

    private static async Task<DashboardRow[]> CurrentRows(AppDbContext db, DateOnly today,
        Dictionary<string, string?> classes, bool hasMirror, CancellationToken token)
    {
        if (!hasMirror) return [];
        // Filhos de família somam no mestre: a linha é do mestre em cada local, com estoque e consumo da família.
        var families = await ProductFamilies.LoadAsync(db, token);
        var first = today.AddDays(-27);
        var midnight = today.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var records = await (from d in db.DailyConsumptions
            join m in db.MonthlyConsumptions on new { d.ItemId, d.Date.Year, d.Date.Month } equals new { m.ItemId, m.Year, m.Month } into months
            from m in months.DefaultIfEmpty()
            where d.Date >= first && d.Date <= today
            select new { d.ItemId, d.Date, d.Quantity, Report = m.ReportUnit, d.Item.Unit }).ToListAsync(token);
        var diary = records.GroupBy(r => families.MasterOf(r.ItemId)).ToDictionary(g => g.Key, g => new
        {
            Days = g.Select(x => x.Date).Distinct().Count(), Net = g.Sum(x => x.Quantity),
            Compatible = g.All(x => x.Report != null && x.Report.Trim().ToUpperInvariant() == x.Unit.Trim().ToUpperInvariant())
        });
        var scope = db.StockBalances.Select(b => new { b.ItemId, b.LocationId })
            .Union(db.Items.Where(i => i.IsActive && i.CatalogSettings!.DefaultLocationId.HasValue)
                .Select(i => new { ItemId = i.Id, LocationId = i.CatalogSettings!.DefaultLocationId!.Value }))
            // Estoques vinculados aparecem mesmo zerados; a demanda continua só no padrão (Assigned).
            .Union(from link in db.ItemStockLinks
                   join i in db.Items on link.ItemId equals i.Id
                   where i.IsActive
                   select new { link.ItemId, link.LocationId });
        var balances = db.StockBalances.Where(b => b.Quantity > 0 && b.Batch.Validity >= midnight)
            .GroupBy(b => new { b.ItemId, b.LocationId }).Select(g => new { g.Key.ItemId, g.Key.LocationId, Usable = g.Sum(b => b.Quantity) });
        var source = await (from key in scope
            join item in db.Items on key.ItemId equals item.Id
            join site in db.Locations on key.LocationId equals site.Id
            join balance in balances on key equals new { balance.ItemId, balance.LocationId } into stock
            from balance in stock.DefaultIfEmpty()
            orderby item.Name, item.Code, site.Code
            select new { item.Id, item.Code, item.Name, item.Unit, Site = site.Code, SiteName = site.Name,
                Assigned = item.CatalogSettings!.DefaultLocationId == site.Id, Usable = (decimal?)balance.Usable ?? 0 })
            .ToListAsync(token);
        var masterIds = source.Select(s => families.MasterOf(s.Id)).Where(families.HasChildren).Distinct().ToArray();
        var heads = await db.Items.AsNoTracking().Where(i => masterIds.Contains(i.Id))
            .Select(i => new { i.Id, i.Code, i.Name, i.Unit }).ToDictionaryAsync(i => i.Id, token);
        return source.GroupBy(s => (Id: families.MasterOf(s.Id), s.Site)).Select(g =>
        {
            var s = g.First();
            var (code, name, unit) = heads.TryGetValue(g.Key.Id, out var head) ? (head.Code, head.Name, head.Unit) : (s.Code, s.Name, s.Unit);
            var usable = g.Sum(x => x.Usable);
            var assigned = g.Any(x => x.Assigned);
            diary.TryGetValue(g.Key.Id, out var d);
            decimal? days = assigned && d is { Compatible: true, Net: > 0 } ? usable * d.Days / d.Net : null;
            return new DashboardRow(code, name, s.Site + " · " + s.SiteName, unit,
                classes.GetValueOrDefault(code), usable, days, CoverageStatus(days, assigned, d?.Compatible, d?.Net));
        }).ToArray();
    }

    private static string CoverageStatus(decimal? days, bool assigned, bool? compatible, decimal? net)
    {
        if (!assigned) return "Sem demanda local";
        if (compatible == false) return "Unidade incompatível";
        if (net <= 0) return "Sem consumo positivo";
        if (days == null) return "Sem histórico";
        return days < CriticalDays ? "Crítico" : days > ExcessDays ? "Excesso" : "Regular";
    }

    private static async Task<AccuracyPoint[]> Accuracy(AppDbContext db, DateOnly start, DateOnly after, CancellationToken token)
    {
        var checks = await db.Set<LocationStockCheck>().Where(c => c.Day >= start && c.Day < after)
            .GroupBy(c => new { c.Day.Year, c.Day.Month, c.ItemId })
            .Select(g => new { g.Key.Year, g.Key.Month, g.Key.ItemId, Total = g.Count(), Matches = g.Count(c => c.Book == c.Counted) })
            .ToListAsync(token);
        var positions = await db.Set<InventoryPosition>().Where(p => p.Month >= start && p.Month < after)
            .Select(p => new { p.Month, p.ItemId }).Distinct().ToListAsync(token);
        return Enumerable.Range(0, 6).Select(start.AddMonths).Select(m =>
        {
            var checkedItems = checks.Where(c => c.Year == m.Year && c.Month == m.Month).ToArray();
            var count = checkedItems.Sum(c => c.Total);
            var scope = positions.Where(p => p.Month == m).Select(p => p.ItemId).Union(checkedItems.Select(c => c.ItemId)).Count();
            return new AccuracyPoint(m, checkedItems.Length, scope, count, count == 0 ? null : 100m * checkedItems.Sum(c => c.Matches) / count);
        }).ToArray();
    }

    private sealed record Position(DateOnly Month, string Code, ItemType Category, decimal Quantity, decimal? Volume, DateTime Capture);
    private static async Task<(decimal? Total, string? Reason, CategoryTurn[] Categories)> Turnover(AppDbContext db, DateOnly month,
        DateOnly today, IReadOnlyList<Models.Analytics.AbcProduct> products, CancellationToken token)
    {
        var previous = month.AddMonths(-1);
        var positions = await db.Set<InventoryPosition>().Where(p => p.Month == previous || p.Month == month)
            .GroupBy(p => new { p.Month, p.Item.Code, p.Item.ItemType, p.Item.CatalogSettings!.MillilitersPerPackage })
            .Select(g => new Position(g.Key.Month, g.Key.Code, g.Key.ItemType, g.Sum(p => p.Quantity),
                g.Key.MillilitersPerPackage, g.Max(p => p.CapturedAt))).ToArrayAsync(token);
        // Produtos da curva já estão no mestre; o tipo vem do cadastro do próprio código, mesmo sem consumo direto.
        var curveCodes = products.Select(p => p.Code).Distinct().ToArray();
        var types = (await db.Items.AsNoTracking().Where(i => curveCodes.Contains(i.Code)).Select(i => new { i.Code, i.ItemType }).ToListAsync(token))
            .GroupBy(x => x.Code).ToDictionary(g => g.Key, g => g.First().ItemType);
        var costs = await InventoryCosts.ReadAsync(db, positions.Select(p => p.Code).Distinct().ToArray(), month.AddMonths(1).AddDays(-1), token);
        var categories = positions.Select(p => p.Category).Union(types.Values).Distinct().Order().ToArray();
        (decimal? Value, string? Reason) Calculate(ItemType? category)
        {
            var stock = positions.Where(p => category == null || p.Category == category).ToArray();
            var usage = products.Where(p => category == null || types[p.Code] == category).ToArray();
            if (month.AddMonths(1) > today) return (null, "Competência em andamento.");
            foreach (var reference in new[] { previous, month })
            {
                var closing = stock.Where(p => p.Month == reference).ToArray();
                var lastDay = reference.AddMonths(1).AddDays(-1);
                if (closing.Length == 0 || closing.Any(p =>
                    DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(p.Capture, ReportCalendar.Brasilia)) != lastDay))
                    return (null, $"Fechamento de {reference:MM/yyyy} indisponível.");
            }
            if (usage.Length == 0) return (null, "Sem consumo registrado na competência.");
            if (usage.Any(p => p.HasIssues)) return (null, "Consumo parcial ou sem preço na competência.");
            var values = stock.Select(p => p.Quantity == 0 ? 0m : p.Quantity * costs.UnitPrice(p.Code, p.Month, p.Volume)).ToArray();
            if (values.Any(v => v == null)) return (null, "Há saldo sem preço nos fechamentos.");
            var average = values.Sum() / 2m;
            if (average is not > 0) return (null, "Estoque médio sem valor positivo.");
            return (usage.Sum(p => p.Value) / average, null);
        }
        var total = Calculate(null);
        var groups = categories.Select(c =>
        {
            var result = Calculate(c);
            return new CategoryTurn(ItemTypeLabels.GetLabel(c), result.Value, result.Reason);
        }).ToArray();
        return (total.Value, total.Reason, groups);
    }
}
