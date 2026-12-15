using System.Data;
using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Models.Analytics;
using Fiora.Services.Interfaces;

namespace Fiora.Services.Implementatios;

public sealed class StockConsumptionQueryService(IDbContextFactory<AppDbContext> factory) : IStockConsumptionQueryService
{
    private const int PageSize = 25;

    public async Task<ConsumptionOverview> GetOverviewAsync(DateOnly asOf, string search, ConsumptionRowFilter filter,
        int page, CancellationToken token = default)
    {
        await using var db = await factory.CreateDbContextAsync(token);
        // Cards, gráfico e página da grade devem refletir a mesma versão de uma reimportação.
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        var selected = new DateOnly(asOf.Year, asOf.Month, 1);
        var start = selected.AddMonths(-11);
        var months = await Months(db).Where(m => m.PeriodKey >= Key(start) && m.PeriodKey <= Key(selected)).ToListAsync(token);
        var book = await UnitPriceBook.ReadAsync(db, months.Select(m => m.ItemId).Distinct().ToArray(), selected, token);
        var history = months.GroupBy(m => new DateOnly(m.Year, m.Month, 1)).OrderBy(g => g.Key).Select(g =>
        {
            var valued = g.Select(m => (m.Complete, Value: m.Quantity * book.UnitPrice(m.ItemId, g.Key))).ToList();
            var priced = valued.Count(v => v.Value != null);
            return new ConsumptionMonth(g.Key, valued.Count, priced, valued.Count(v => !v.Complete),
                priced > 0 ? valued.Sum(v => v.Value ?? 0m) : null);
        }).ToArray();

        var rows = await Rows(db, book, selected, token);
        var term = search.Trim().ToLowerInvariant();
        if (term.Length > 0)
            rows = rows.Where(r => r.Code.ToLower().Contains(term) || r.Name.ToLower().Contains(term)).ToList();
        rows = (filter switch
        {
            ConsumptionRowFilter.Signals => rows.Where(r => !r.Complete || r.Price == null ||
                (r.PreviousQuantity > 0 && r.Quantity != r.PreviousQuantity)),
            ConsumptionRowFilter.MissingPrice => rows.Where(r => r.Price == null),
            ConsumptionRowFilter.Partial => rows.Where(r => !r.Complete),
            ConsumptionRowFilter.Increase => rows.Where(r => r.PreviousQuantity > 0 && r.Quantity > r.PreviousQuantity),
            ConsumptionRowFilter.Decrease => rows.Where(r => r.PreviousQuantity > 0 && r.Quantity < r.PreviousQuantity),
            _ => rows
        }).ToList();
        var count = rows.Count;
        var pageNumber = Math.Clamp(page, 1, Math.Max(1, (int)Math.Ceiling(count / (decimal)PageSize)));
        var items = rows.OrderBy(r => r.Name, StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("pt-BR"), false)).ThenBy(r => r.ItemId).Skip((pageNumber - 1) * PageSize)
            .Take(PageSize).ToList();
        return new(selected, history,
            new() { Items = items, PageSize = PageSize, PageNumber = pageNumber, TotalCount = count });
    }

    public async Task<ConsumptionItemHistory?> GetItemAsync(DateOnly asOf, int itemId, CancellationToken token = default)
    {
        await using var db = await factory.CreateDbContextAsync(token);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        var month = new DateOnly(asOf.Year, asOf.Month, 1);
        var book = await UnitPriceBook.ReadAsync(db, [itemId], month, token);
        var item = (await Rows(db, book, month, token, itemId)).SingleOrDefault();
        if (item is null) return null;
        var first = asOf.AddDays(-89);
        var startWithAverages = first.AddDays(-29);
        var records = await db.DailyConsumptions.AsNoTracking()
            .Where(d => d.ItemId == itemId && d.Date >= startWithAverages && d.Date <= asOf)
            .ToDictionaryAsync(d => d.Date, d => d.Quantity, token);
        var days = new List<ConsumptionDay>(90);
        for (var date = first; date <= asOf; date = date.AddDays(1))
            days.Add(new(date, records.TryGetValue(date, out var quantity) ? quantity : null,
                MovingAverage(records, date, 7), MovingAverage(records, date, 30)));

        var startKey = Key(month.AddMonths(-23));
        var endKey = Key(month);
        var months = (await Months(db).Where(m => m.ItemId == itemId && m.PeriodKey >= startKey && m.PeriodKey <= endKey)
            .OrderBy(m => m.Year).ThenBy(m => m.Month).ToListAsync(token))
            .Select(m => new MonthlyConsumptionDto { ItemId = m.ItemId, Year = m.Year, Month = m.Month,
                TotalQuantity = m.Quantity, AverageDailyConsumption = m.Average, RecordedDays = m.Days,
                IsComplete = m.Complete, UnitPurchasePrice = book.UnitPrice(m.ItemId, new DateOnly(m.Year, m.Month, 1)) }).ToArray();
        return new(item, asOf, days, months);
    }

    private static decimal? MovingAverage(Dictionary<DateOnly, decimal> records, DateOnly end, int days)
    {
        decimal sum = 0;
        for (var i = 0; i < days; i++)
        {
            if (!records.TryGetValue(end.AddDays(-i), out var value)) return null;
            sum += value;
        }
        return decimal.Round(sum / days, 3, MidpointRounding.AwayFromZero);
    }

    private static async Task<List<ConsumptionItemRow>> Rows(AppDbContext db, UnitPriceBook book, DateOnly month,
        CancellationToken token, int? itemId = null)
    {
        var previous = month.AddMonths(-1);
        var query = from m in Months(db)
                    where m.Year == month.Year && m.Month == month.Month && (itemId == null || m.ItemId == itemId)
                    join prior in db.MonthlyConsumptions.Where(p => p.Year == previous.Year && p.Month == previous.Month && p.IsComplete)
                        on m.ItemId equals prior.ItemId into priorMonths
                    from prior in priorMonths.DefaultIfEmpty()
                    select new { m, Prior = m.Complete ? (decimal?)prior.TotalQuantity : null };
        return (await query.ToListAsync(token)).Select(r =>
        {
            var m = r.m;
            var price = book.Resolve(m.ItemId, month);
            return new ConsumptionItemRow { ItemId = m.ItemId, Code = m.Code, Name = m.Name, Unit = m.Unit,
                Quantity = m.Quantity, Average = m.Average, Days = m.Days, Complete = m.Complete,
                Price = book.UnitPrice(m.ItemId, month), PriceSource = price?.Source, PriceMonth = price?.Origin,
                PreviousQuantity = r.Prior };
        }).ToList();
    }

    private static IQueryable<ConsumptionMonthRow> Months(AppDbContext db) =>
        from m in db.MonthlyConsumptions.AsNoTracking()
        select new ConsumptionMonthRow { ItemId = m.ItemId, Code = m.Item.Code, Name = m.Item.Name, Unit = m.Item.Unit,
            Year = m.Year, Month = m.Month, PeriodKey = m.Year * 100 + m.Month, Quantity = m.TotalQuantity,
            Average = m.RecordedDays > 0 ? m.AverageDailyConsumption : null, Days = m.RecordedDays,
            Complete = m.IsComplete };

    private static int Key(DateOnly month) => month.Year * 100 + month.Month;

    private sealed class ConsumptionMonthRow
    {
        public int ItemId { get; init; }
        public string Code { get; init; } = "";
        public string Name { get; init; } = "";
        public string Unit { get; init; } = "";
        public int Year { get; init; }
        public int Month { get; init; }
        public int PeriodKey { get; init; }
        public decimal Quantity { get; init; }
        public decimal? Average { get; init; }
        public int Days { get; init; }
        public bool Complete { get; init; }
    }
}
