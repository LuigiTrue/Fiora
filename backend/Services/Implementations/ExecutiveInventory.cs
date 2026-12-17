using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Models.Analytics;
using Fiora.Models.Purchasing;
using Fiora.Services.Interfaces;
using Fiora.Services.Intelligence;

namespace Fiora.Services.Implementatios;

public sealed class ExecutiveInventory(IDbContextFactory<AppDbContext> factory, IAbcConsumptionDashboard abc,
    TimeProvider clock) : IExecutiveInventory
{
    public static readonly TimeZoneInfo Brasilia = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
    private static DateOnly Local(DateTimeOffset instant) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, Brasilia).DateTime);
    private static DateOnly Month(DateOnly day) => new(day.Year, day.Month, 1);

    public async Task<InventoryOptions> OptionsAsync(CancellationToken token)
    {
        await using var db = await factory.CreateDbContextAsync(token);
        var locations = await db.Locations.OrderBy(l => l.Name).Select(l => new InventoryLocation(l.Id, l.Name)).ToArrayAsync(token);
        var categories = await db.Items.Select(i => i.ItemType).Distinct().ToArrayAsync(token);
        var available = await db.Database.SqlQuery<DateOnly>($"""
            SELECT "Month" AS "Value" FROM inventory_positions
            UNION SELECT "ReferenceMonth" FROM stock_entry_imports
            UNION SELECT make_date("Year","Month",1) FROM monthly_consumptions
            ORDER BY "Value" DESC
            """).ToArrayAsync(token);
        return new(locations, categories, available.Length > 0 ? available : [Month(Local(clock.GetUtcNow()))]);
    }

    private sealed record Position(DateOnly Month, int Id, string Code, string Name, string Unit, ItemType Category,
        decimal Quantity, DateTime Captured, decimal? Volume, decimal? Minimum, decimal? Maximum, XyzCriticality? Criticality);

    public async Task<InventoryPanel> ReadAsync(DateOnly end, int months, int? location, ItemType? category, CancellationToken token)
    {
        if (end.Day != 1 || months is < 1 or > 12) throw new ArgumentOutOfRangeException(nameof(months));
        var start = end.AddMonths(1 - months);
        var prior = start.AddMonths(-1);
        var after = end.AddMonths(1);
        await using var db = await factory.CreateDbContextAsync(token);
        var positions = db.Set<InventoryPosition>().AsNoTracking().Where(p => p.Month >= prior && p.Month <= end);
        if (location.HasValue) positions = positions.Where(p => p.LocationId == location);
        if (category.HasValue) positions = positions.Where(p => p.Item.ItemType == category);
        var records = await (from p in positions
            join config in db.Set<PurchaseProduct>() on p.ItemId equals config.ItemId into configs
            from c in configs.DefaultIfEmpty()
            join rule in db.Set<StockExportRule>() on p.ItemId equals rule.ItemId into rules
            from r in rules.DefaultIfEmpty()
            select new Position(p.Month, p.ItemId, p.Item.Code, p.Item.Name, p.CapturedUnit ?? p.Item.Unit, p.Item.ItemType,
                p.Quantity, p.CapturedAt, p.Item.CatalogSettings!.MillilitersPerPackage,
                r == null ? (location == null ? (decimal?)c.Minimum : null)
                    : r.MinimumLocationId == location && (r.TargetUnit == null || r.TargetUnit == p.Item.Unit) ? r.Minimum : null,
                p.Item.CatalogSettings.MaximumStock,
                p.Item.CriticalityChanges.OrderByDescending(h => h.Version).Select(h => h.Criticality).FirstOrDefault())).ToListAsync(token);
        var codes = records.Select(p => p.Code).Distinct().ToArray();
        var receipts = db.StockEntries.Where(e => e.DocumentTypeCode == "1" && e.InvoiceNumber != null &&
            e.InvoiceNumber.Trim() != "" && e.EntryDate < after);
        if (category.HasValue) receipts = receipts.Where(e => e.Item.ItemType == category);
        var costs = await InventoryCosts.ReadAsync(db, codes, after.AddDays(-1), token);
        var entryMonths = await db.StockEntryImports.Where(i => i.ReferenceMonth >= start && i.ReferenceMonth <= end)
            .Select(i => i.ReferenceMonth).Distinct().ToListAsync(token);
        var amounts = await receipts.Where(e => e.EntryDate >= start).GroupBy(e => new { e.EntryDate.Year, e.EntryDate.Month })
            .Select(g => new { g.Key.Year, g.Key.Month, Value = g.Sum(e => e.TotalValue) }).ToListAsync(token);
        var totals = amounts.ToDictionary(a => new DateOnly(a.Year, a.Month, 1), a => a.Value);

        var curve = location.HasValue ? null : await abc.AnalyzeAsync(start, end, category, token);
        var consumed = curve?.Products.SelectMany(p => p.Months).Where(m => m.Quantity.HasValue).ToLookup(m => m.Month);
        var checks = location.HasValue ? [] : await CountsAsync(db, start, after, category, token);

        // Filhos de família entram na linha do mestre: quantidade somada e preço ponderado pelos filhos com preço.
        var families = await ProductFamilies.LoadAsync(db, token);
        var masterIds = records.Select(p => families.MasterOf(p.Id)).Where(families.HasChildren).Distinct().ToArray();
        var heads = await db.Items.AsNoTracking().Where(i => masterIds.Contains(i.Id)).Select(i => new
        {
            i.Id, i.Code, i.Name, i.Unit, i.ItemType, Maximum = i.CatalogSettings!.MaximumStock,
            Minimum = db.Set<PurchaseProduct>().Where(c => c.ItemId == i.Id).Select(c => (decimal?)c.Minimum).FirstOrDefault(),
            Criticality = i.CriticalityChanges.OrderByDescending(h => h.Version).Select(h => h.Criticality).FirstOrDefault()
        }).ToDictionaryAsync(i => i.Id, token);

        InventoryLine[] Lines(DateOnly month) => records.Where(p => p.Month == month).GroupBy(p => families.MasterOf(p.Id)).Select(g =>
        {
            var members = g.GroupBy(p => p.Id).Select(m => (First: m.First(), Quantity: m.Sum(v => v.Quantity))).ToArray();
            if (!heads.TryGetValue(g.Key, out var head))
            {
                var p = members[0].First;
                return new InventoryLine(p.Code, p.Name, p.Category, p.Unit, members.Sum(m => m.Quantity),
                    p.Minimum, location.HasValue ? null : p.Maximum, costs.UnitPrice(p.Code, month, p.Volume)) { Criticality = p.Criticality };
            }
            var quantity = members.Sum(m => m.Quantity);
            var prices = members.Select(m => (m.Quantity, Price: costs.UnitPrice(m.First.Code, month, m.First.Volume))).ToArray();
            decimal? price = prices.Any(m => m.Quantity != 0 && m.Price == null) ? null
                : quantity != 0 ? prices.Where(m => m.Quantity != 0).Sum(m => m.Quantity * m.Price!.Value) / quantity
                : prices.Select(m => m.Price).FirstOrDefault(m => m.HasValue);
            var own = members.FirstOrDefault(m => m.First.Id == g.Key).First;
            return new InventoryLine(head.Code, head.Name, head.ItemType, head.Unit, quantity,
                own?.Minimum ?? (location.HasValue ? null : head.Minimum), location.HasValue ? null : head.Maximum, price)
                { Criticality = head.Criticality };
        }).OrderBy(p => p.Name).ThenBy(p => p.Code).ToArray();

        var history = new List<InventoryMonth>();
        InventoryLine[] lines = [];
        foreach (var month in Enumerable.Range(0, months + 1).Select(prior.AddMonths))
        {
            lines = Lines(month);
            var capture = records.Where(p => p.Month == month).Max(p => (DateTime?)p.Captured);
            var unpriced = lines.Count(l => l.Value == null);
            decimal? stock = lines.Any(l => l.Value.HasValue) ? lines.Sum(l => l.Value ?? 0) : null;
            var details = consumed?[month].ToArray() ?? [];
            decimal? outgoing = details.Any(m => m.Value.HasValue) ? details.Sum(m => m.Value ?? 0) : null;
            var partial = details.Any(m => m.Issue != null);
            var previous = history.LastOrDefault();
            decimal? turnover = null;
            if (!partial && unpriced == 0 && previous is { Unpriced: 0 } && Closing(previous.Capture) && Closing(capture)
                && previous.Stock + stock > 0)
                turnover = outgoing / ((previous.Stock + stock) / 2);
            var evaluations = checks.Where(c => Month(Local(c.At)) == month).GroupBy(c => c.ItemId)
                .Select(g => g.OrderByDescending(c => c.At).First()).ToArray();
            var accuracy = evaluations.Length == 0 ? (decimal?)null : 100m * evaluations.Count(c => c.Match) / evaluations.Length;
            history.Add(new(month, capture, stock, unpriced, capture.HasValue ? lines.Count(l => l.Quantity <= 0) : null,
                !location.HasValue && entryMonths.Contains(month) ? totals.GetValueOrDefault(month) : null,
                outgoing, partial, turnover, accuracy, evaluations.Length));
        }

        var importTimes = db.StockEntryImports.Where(i => i.ReferenceMonth >= start && i.ReferenceMonth <= end).Select(i => (DateTimeOffset?)i.ImportedAt)
            .Concat(db.ConsumptionImports.Where(i => i.ReferenceMonth >= start && i.ReferenceMonth <= end).Select(i => (DateTimeOffset?)i.ImportedAt))
            .Concat(db.FinancialImports.Where(i => i.ReferenceMonth <= end).Select(i => (DateTimeOffset?)i.ImportedAt));
        var updated = location.HasValue ? null : await importTimes.MaxAsync(token);
        var last = records.Max(p => (DateTime?)p.Captured);
        if (last.HasValue && (!updated.HasValue || last.Value > updated)) updated = last.Value;
        return new(lines, history.Skip(1).ToArray(), curve, updated, location.HasValue);
    }

    private static bool Closing(DateTime? utc) => utc.HasValue && Local(utc.Value).AddDays(1).Day == 1;

    private sealed record CountResult(int ItemId, DateTimeOffset At, bool Match);
    private sealed class CountSource
    {
        public int ItemId { get; set; }
        public DateTimeOffset At { get; set; }
        public string Physical { get; set; } = "";
        public string Book { get; set; } = "";
        public decimal? BookQuantity { get; set; }
    }

    private static async Task<List<CountResult>> CountsAsync(AppDbContext db, DateOnly from, DateOnly until,
        ItemType? category, CancellationToken token)
    {
        var start = TimeZoneInfo.ConvertTimeToUtc(from.ToDateTime(TimeOnly.MinValue), Brasilia);
        var stop = TimeZoneInfo.ConvertTimeToUtc(until.ToDateTime(TimeOnly.MinValue), Brasilia);
        // Use the actually counted lots and the system lots stored alongside that verification.
        var rows = db.Database.SqlQuery<CountSource>($"""
            SELECT m."ItemId", (s.e->>'At')::timestamptz AS "At",
                   (s.e->>'BookQuantityAtCount')::numeric AS "BookQuantity",
                   (s.e->'Lots')::text AS "Physical", (m."Snapshot"->'Lots')::text AS "Book"
            FROM purchase_memories m
            CROSS JOIN LATERAL (SELECT m."Snapshot"->'Evidence' AS e) s
            WHERE s.e->>'StockChecked' = 'true' AND s.e->>'ReplaceStock' = 'true'
              AND (s.e->>'At')::timestamptz >= {start} AND (s.e->>'At')::timestamptz < {stop}
              AND (s.e->>'BookQuantityAtCount' IS NOT NULL OR
                  ((m."Snapshot"->>'Generated')::timestamptz AT TIME ZONE 'America/Sao_Paulo')::date =
                  ((s.e->>'At')::timestamptz AT TIME ZONE 'America/Sao_Paulo')::date)
            """);
        if (category.HasValue) rows = rows.Where(r => db.Items.Any(i => i.Id == r.ItemId && i.ItemType == category));
        var results = new List<CountResult>();
        foreach (var row in await rows.ToListAsync(token))
        {
            var day = Local(row.At);
            var counted = JsonSerializer.Deserialize<VerifiedLot[]>(row.Physical) ?? [];
            var lots = JsonSerializer.Deserialize<Lot[]>(row.Book) ?? [];
            var system = row.BookQuantity ?? lots.Where(l => l.Eligible && l.Expiry >= day && l.Quantity > 0).Sum(l => l.Quantity);
            var physical = counted.Where(l => l.Expiry >= day && l.Quantity > 0).Sum(l => l.Quantity);
            results.Add(new(row.ItemId, row.At, system == physical));
        }
        return results;
    }
}
