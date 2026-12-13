using System.Data;
using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Models;
using Fiora.Services.Import;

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
    private const int CriticalDays = 7;
    private const int ExcessDays = 90;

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
        var first = today.AddDays(-27);
        var midnight = today.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var diary = await (from d in db.DailyConsumptions
            join m in db.MonthlyConsumptions on new { d.ItemId, d.Date.Year, d.Date.Month } equals new { m.ItemId, m.Year, m.Month } into months
            from m in months.DefaultIfEmpty()
            where d.Date >= first && d.Date <= today
            group new { d.Quantity, Report = m.ReportUnit, d.Item.Unit } by d.ItemId into g
            select new { Id = g.Key, Days = g.Count(), Net = g.Sum(x => x.Quantity),
                Compatible = g.All(x => x.Report != null && x.Report.Trim().ToUpper() == x.Unit.Trim().ToUpper()) })
            .ToDictionaryAsync(x => x.Id, token);
        var scope = db.StockBalances.Select(b => new { b.ItemId, b.LocationId })
            .Union(db.Items.Where(i => i.IsActive && i.CatalogSettings!.DefaultLocationId.HasValue)
                .Select(i => new { ItemId = i.Id, LocationId = i.CatalogSettings!.DefaultLocationId!.Value }));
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
        return source.Select(s =>
        {
            diary.TryGetValue(s.Id, out var d);
            decimal? days = s.Assigned && d is { Compatible: true, Net: > 0 } ? s.Usable * d.Days / d.Net : null;
            return new DashboardRow(s.Code, s.Name, s.Site + " · " + s.SiteName, s.Unit,
                classes.GetValueOrDefault(s.Code), s.Usable, days, CoverageStatus(days, s.Assigned, d?.Compatible, d?.Net));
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
        var types = await db.MonthlyConsumptions.Where(m => m.Year == month.Year && m.Month == month.Month)
            .Select(m => new { m.Item.Code, m.Item.ItemType }).ToDictionaryAsync(x => x.Code, x => x.ItemType, token);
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
