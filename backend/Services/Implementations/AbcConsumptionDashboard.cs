using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Models.Analytics;
using Fiora.Services.Interfaces;

namespace Fiora.Services.Implementatios;

public sealed class AbcConsumptionDashboard(IDbContextFactory<AppDbContext> factory) : IAbcConsumptionDashboard
{
    public async Task<ItemType[]> GetCategoriesAsync(CancellationToken token)
    {
        await using var db = await factory.CreateDbContextAsync(token);
        return await db.MonthlyConsumptions.Select(m => m.Item.ItemType).Distinct().ToArrayAsync(token);
    }

    public async Task<AbcMonthOption[]> GetMonthsAsync(CancellationToken token)
    {
        await using var db = await factory.CreateDbContextAsync(token);
        var months = await db.MonthlyConsumptions.GroupBy(m => new { m.Year, m.Month })
            .Select(g => new { g.Key.Year, g.Key.Month, Complete = g.All(m => m.IsComplete) })
            .OrderByDescending(m => m.Year).ThenByDescending(m => m.Month).ToListAsync(token);
        // Com a herança do mês anterior, toda competência a partir do primeiro valor conhecido tem preço disponível.
        var financial = await db.MonthlyItemPrices.Where(p => p.UnitPurchasePrice > 0 && (p.ReportMonth == null || p.ReportMonth == p.ReferenceMonth))
            .MinAsync(p => (DateOnly?)p.ReferenceMonth, token);
        var receipt = await EligibleReceipts(db).MinAsync(e => (DateOnly?)e.EntryDate, token);
        var manual = await db.ManualItemPrices.MinAsync(p => (DateOnly?)p.Month, token);
        var first = new[] { financial, receipt, manual }.OfType<DateOnly>().Select(d => (DateOnly?)new DateOnly(d.Year, d.Month, 1)).Min();
        return months.Select(m => new AbcMonthOption(new(m.Year, m.Month, 1), m.Complete,
            first.HasValue && new DateOnly(m.Year, m.Month, 1) >= first)).ToArray();
    }

    public async Task<AbcDashboardResult> AnalyzeAsync(DateOnly from, DateOnly to, ItemType? category, CancellationToken token)
    {
        if (from.Day != 1 || to.Day != 1 || from > to) throw new ArgumentException("Intervalo de competências inválido.");
        await using var db = await factory.CreateDbContextAsync(token);
        return await AnalyzeAsync(db, from, to, category, token);
    }

    internal static async Task<AbcDashboardResult> AnalyzeAsync(AppDbContext db, DateOnly from, DateOnly to,
        ItemType? category, CancellationToken token)
    {
        var consumption = db.MonthlyConsumptions.AsNoTracking().Where(m =>
            (m.Year > from.Year || m.Year == from.Year && m.Month >= from.Month) &&
            (m.Year < to.Year || m.Year == to.Year && m.Month <= to.Month));
        if (category.HasValue) consumption = consumption.Where(m => m.Item.ItemType == category);
        var rows = await consumption.Select(m => new
        {
            m.ItemId, m.Item.Code, m.Item.Name, m.Item.ItemType, m.Year, m.Month, m.TotalQuantity, m.IsComplete, m.Item.Unit,
            Criticality = m.Item.CriticalityChanges.OrderByDescending(h => h.Version).Select(h => h.Criticality).FirstOrDefault(),
            Volume = m.Item.CatalogSettings!.MillilitersPerPackage
        }).ToListAsync(token);
        var ids = rows.Select(r => r.ItemId).Distinct().ToArray();
        var book = await UnitPriceBook.ReadAsync(db, ids, to, token);
        var resolved = rows.Select(r => (Row: r, Price: book.Resolve(r.ItemId, new DateOnly(r.Year, r.Month, 1)))).ToList();
        // As notas mostradas como evidência são as da competência em que o valor das entradas foi definido.
        var origins = resolved.Where(r => r.Price?.Source == UnitPriceSource.StockEntries)
            .Select(r => (r.Row.ItemId, r.Price!.Origin)).Distinct().ToList();
        var receipts = new Dictionary<(int, DateOnly), List<AbcPriceReceipt>>();
        if (origins.Count > 0)
        {
            var first = origins.Min(o => o.Origin);
            var items = origins.Select(o => o.ItemId).Distinct().ToArray();
            var wanted = origins.ToHashSet();
            foreach (var e in await EligibleReceipts(db).AsNoTracking().Where(e => items.Contains(e.ItemId) && e.EntryDate >= first && e.EntryDate < to.AddMonths(1))
                         .OrderBy(e => e.EntryDate).ThenBy(e => e.Id).ToListAsync(token))
            {
                var key = (e.ItemId, new DateOnly(e.EntryDate.Year, e.EntryDate.Month, 1));
                if (!wanted.Contains(key)) continue;
                if (!receipts.TryGetValue(key, out var list)) receipts[key] = list = [];
                list.Add(new(e.EntryDate, e.InvoiceNumber!, e.Supplier, e.Unit, e.Quantity, e.UnitPrice));
            }
        }
        var source = resolved.Select(r => new AbcMonthSource(r.Row.Code, r.Row.Name, r.Row.ItemType, new DateOnly(r.Row.Year, r.Row.Month, 1),
            r.Row.TotalQuantity, r.Row.IsComplete, r.Row.Unit, r.Price?.Price, r.Price?.Origin)
        {
            Source = r.Price?.Source switch
            {
                UnitPriceSource.Manual => AbcPriceSource.Manual,
                UnitPriceSource.StockEntries => AbcPriceSource.StockEntries,
                UnitPriceSource.Financial => AbcPriceSource.Financial,
                _ => AbcPriceSource.Unavailable
            },
            Criticality = r.Row.Criticality,
            MillilitersPerPackage = r.Row.Volume,
            Receipts = r.Price is { Source: UnitPriceSource.StockEntries } p ? receipts.GetValueOrDefault((r.Row.ItemId, p.Origin)) ?? [] : []
        }).ToArray();
        return Calculate(source, from, to);
    }

    public static AbcDashboardResult Calculate(IReadOnlyList<AbcMonthSource> source, DateOnly from, DateOnly to)
    {
        var months = new List<DateOnly>();
        for (var m = from; m <= to; m = m.AddMonths(1)) months.Add(m);
        var observed = source.Select(r => r.Month).ToHashSet();
        var products = source.GroupBy(r => r.Code).Select(group =>
        {
            var byMonth = group.ToDictionary(r => r.Month);
            return new AbcProduct(group.Key, group.First().Name, months.Select(m => byMonth.TryGetValue(m, out var row)
                ? Detail(row) : new AbcMonthDetail(m, null, null, null, null, null, "Sem registro de consumo")).ToArray()) { Criticality = group.First().Criticality };
        }).OrderByDescending(p => p.Value).ThenBy(p => p.Code, StringComparer.Ordinal).ToArray();
        // Devoluções reduzem o valor do produto ao longo do período. Saldos líquidos credores
        // permanecem auditáveis, fora do denominador da curva de consumo positivo.
        var eligible = products.Where(p => p.Value >= 0).ToArray();
        var total = eligible.Sum(p => p.Value!.Value);
        decimal running = 0;
        if (total > 0)
        {
            for (var i = 0; i < eligible.Length; i++)
            {
                var product = eligible[i];
                product.Rank = i + 1;
                product.Class = running < total * 0.80m ? "A" : running < total * 0.95m ? "B" : "C";
                running += product.Value!.Value;
                product.Share = product.Value / total * 100m;
                product.Cumulative = running / total * 100m;
            }
        }
        var classes = new[] { "A", "B", "C" }.Select(c =>
        {
            var members = eligible.Where(p => p.Class == c).ToArray();
            var value = members.Sum(p => p.Value!.Value);
            return new AbcClassSummary(c, members.Length, value, total > 0 ? value / total * 100m : null);
        }).ToArray();
        var missing = months.Where(m => !observed.Contains(m)).ToArray();
        return new(products, classes, missing, total, missing.Length > 0 || products.Any(p => p.HasIssues));
    }

    private static IQueryable<StockEntry> EligibleReceipts(AppDbContext db) =>
        db.StockEntries.Where(e => e.DocumentTypeCode == "1" && e.InvoiceNumber != null && e.InvoiceNumber.Trim() != ""
            && e.Quantity > 0 && e.UnitPrice > 0);

    private static AbcMonthDetail Detail(AbcMonthSource row)
    {
        var priced = row.Price > 0 && row.Source != AbcPriceSource.Unavailable;
        decimal? price = priced ? row.Price : null;
        var source = priced ? row.Source : AbcPriceSource.Unavailable;
        string? issue = priced ? null : "Preço indisponível";
        if (!row.Complete) issue = issue == null ? "Consumo com cobertura parcial" : issue + " · cobertura parcial";
        var unitPrice = row.MillilitersPerPackage is decimal volume ? price / volume : price;
        return new(row.Month, row.Quantity, row.ItemUnit, unitPrice, priced ? row.PriceMonth ?? row.Month : null, row.Quantity * unitPrice, issue, source)
        {
            SourcePrice = price,
            MillilitersPerPackage = row.MillilitersPerPackage,
            Receipts = source == AbcPriceSource.StockEntries ? row.Receipts : []
        };
    }
}
