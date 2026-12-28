using System.Data;
using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Models;
using Fiora.Services.Import;
using Fiora.Services.Intelligence;
using Fiora.Services.Replenishment;

namespace Fiora.Services.Implementatios;

public sealed record AccuracyPoint(DateOnly Month, int CheckedItems, int Scope, int Checks, decimal? Percent);
/// <param name="Type">Nome do tipo do cadastro; nulo para os produtos sem tipo.</param>
public sealed record TypeTurn(string? Type, decimal? Turns, string? Reason);
/// <param name="SharedLots">Lotes fora do risco: o produto também está em estoque fora do acesso, e o consumo é do hospital inteiro.</param>
public sealed record StockIndicators(DateOnly Today, DateTime? Updated, DateOnly Month, AccuracyPoint[] Accuracy,
    decimal? Turnover, string? TurnoverReason, TypeTurn[] Types, decimal? Risk, int UnpricedLots, int RiskLots,
    int SharedLots = 0);

public sealed class StockDashboard(IDbContextFactory<AppDbContext> factory, TimeProvider clock)
{
    public async Task<StockIndicators> ReadAsync(DateOnly month, CancellationToken token)
    {
        var today = ReportCalendar.Today(clock);
        var start = month.AddMonths(-5);
        await using var db = await factory.CreateDbContextAsync(token);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        var abc = await AbcConsumptionDashboard.AnalyzeAsync(db, month, month, token);
        var risk = await StockExpiryRiskService.GetHorizonAsync(db, today, token);
        var accuracy = await Accuracy(db, start, month.AddMonths(1), token);
        var turns = await Turnover(db, month, today, abc.Products, token);
        var unpriced = risk.Lots.Count(l => l.Value == null);
        decimal? riskValue = risk.Updated == null || (unpriced > 0 && unpriced == risk.Lots.Count)
            ? null : risk.Lots.Sum(l => l.Value ?? 0);
        await tx.CommitAsync(token);
        return new(today, risk.Updated, month, accuracy, turns.Total, turns.Reason, turns.Types, riskValue,
            unpriced, risk.Lots.Count, risk.SharedLots);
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

    private sealed record Position(DateOnly Month, int ItemId, string Code, decimal Quantity, decimal? Volume, DateTime Capture);
    private static async Task<(decimal? Total, string? Reason, TypeTurn[] Types)> Turnover(AppDbContext db, DateOnly month,
        DateOnly today, IReadOnlyList<Models.Analytics.AbcProduct> products, CancellationToken token)
    {
        var previous = month.AddMonths(-1);
        var positions = await db.Set<InventoryPosition>().Where(p => p.Month == previous || p.Month == month)
            .GroupBy(p => new { p.Month, p.ItemId, p.Item.Code, p.Item.CatalogSettings!.MillilitersPerPackage })
            .Select(g => new Position(g.Key.Month, g.Key.ItemId, g.Key.Code, g.Sum(p => p.Quantity),
                g.Key.MillilitersPerPackage, g.Max(p => p.CapturedAt))).ToArrayAsync(token);
        // Produtos da curva já estão no mestre, e o saldo do filho conta no tipo da família.
        var curveCodes = products.Select(p => p.Code).Distinct().ToArray();
        var curve = await db.Items.AsNoTracking().Where(i => curveCodes.Contains(i.Code)).ToDictionaryAsync(i => i.Code, i => i.Id, token);
        var families = await ProductFamilies.LoadAsync(db, token);
        var resolved = await ProductTypeService.FamilyTypesAsync(db, families,
            curve.Values.Concat(positions.Select(p => p.ItemId)).Select(families.MasterOf).Distinct().ToArray(), token);
        int? TypeOf(int item) => resolved[families.MasterOf(item)]?.TypeId;
        // O consumo é do hospital inteiro: com saldo em estoque fora do acesso, o giro sairia errado.
        var shared = families.Expand(db.Access.SharedCodes).ToHashSet();
        var costs = await InventoryCosts.ReadAsync(db, positions.Select(p => p.Code).Distinct().ToArray(), month.AddMonths(1).AddDays(-1), token);
        var types = positions.Select(p => TypeOf(p.ItemId)).Union(curve.Values.Select(TypeOf)).Distinct().OrderBy(t => t ?? int.MaxValue).ToArray();
        var names = await ProductTypeService.NamesAsync(db, token);
        (decimal? Value, string? Reason) Calculate(bool all, int? type)
        {
            var stock = positions.Where(p => all || TypeOf(p.ItemId) == type).ToArray();
            var usage = products.Where(p => all || TypeOf(curve[p.Code]) == type).ToArray();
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
            if (usage.Any(p => shared.Contains(p.Code)) || stock.Any(p => shared.Contains(p.Code)))
                return (null, "Há produtos que também estão em estoques fora do seu acesso.");
            if (usage.Any(p => p.HasIssues)) return (null, "Consumo parcial ou sem preço na competência.");
            var values = stock.Select(p => p.Quantity == 0 ? 0m : p.Quantity * costs.UnitPrice(p.Code, p.Month)).ToArray();
            if (values.Any(v => v == null)) return (null, "Há saldo sem preço nos fechamentos.");
            var average = values.Sum() / 2m;
            if (average is not > 0) return (null, "Estoque médio sem valor positivo.");
            return (usage.Sum(p => p.Value) / average, null);
        }
        var total = Calculate(true, null);
        var groups = types.Select(t =>
        {
            var result = Calculate(false, t);
            return new TypeTurn(t is int id ? names.GetValueOrDefault(id) : null, result.Value, result.Reason);
        }).ToArray();
        return (total.Value, total.Reason, groups);
    }
}
