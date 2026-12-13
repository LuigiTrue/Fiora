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
        var history = await ValuedMonths(db)
            .Where(m => m.PeriodKey >= Key(start) && m.PeriodKey <= Key(selected))
            .GroupBy(m => new { m.Year, m.Month })
            .Select(g => new { g.Key.Year, g.Key.Month, Count = g.Count(), Priced = g.Count(m => m.Price != null),
                Partial = g.Count(m => !m.Complete), Value = g.Sum(m => m.Price * m.Quantity) })
            .OrderBy(m => m.Year).ThenBy(m => m.Month).ToListAsync(token);

        var rows = Rows(db, selected);
        var term = search.Trim().ToLowerInvariant();
        if (term.Length > 0)
            rows = rows.Where(r => r.Code.ToLower().Contains(term) || r.Name.ToLower().Contains(term));
        rows = filter switch
        {
            ConsumptionRowFilter.Signals => rows.Where(r => !r.Complete || r.Price == null ||
                (r.PreviousQuantity > 0 && r.Quantity != r.PreviousQuantity)),
            ConsumptionRowFilter.MissingPrice => rows.Where(r => r.Price == null),
            ConsumptionRowFilter.Partial => rows.Where(r => !r.Complete),
            ConsumptionRowFilter.Increase => rows.Where(r => r.PreviousQuantity > 0 && r.Quantity > r.PreviousQuantity),
            ConsumptionRowFilter.Decrease => rows.Where(r => r.PreviousQuantity > 0 && r.Quantity < r.PreviousQuantity),
            _ => rows
        };
        var count = await rows.CountAsync(token);
        var pageNumber = Math.Clamp(page, 1, Math.Max(1, (int)Math.Ceiling(count / (decimal)PageSize)));
        var items = await rows.OrderBy(r => r.Name).ThenBy(r => r.ItemId).Skip((pageNumber - 1) * PageSize)
            .Take(PageSize).ToListAsync(token);
        return new(selected, history.Select(m => new ConsumptionMonth(new(m.Year, m.Month, 1),
            m.Count, m.Priced, m.Partial, m.Priced > 0 ? m.Value : null)).ToArray(),
            new() { Items = items, PageSize = PageSize, PageNumber = pageNumber, TotalCount = count });
    }

    public async Task<ConsumptionItemHistory?> GetItemAsync(DateOnly asOf, int itemId, CancellationToken token = default)
    {
        await using var db = await factory.CreateDbContextAsync(token);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        var month = new DateOnly(asOf.Year, asOf.Month, 1);
        var item = await Rows(db, month).SingleOrDefaultAsync(r => r.ItemId == itemId, token);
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
        var months = await ValuedMonths(db).Where(m => m.ItemId == itemId && m.PeriodKey >= startKey && m.PeriodKey <= endKey)
            .OrderBy(m => m.Year).ThenBy(m => m.Month)
            .Select(m => new MonthlyConsumptionDto { ItemId = m.ItemId, Year = m.Year, Month = m.Month,
                TotalQuantity = m.Quantity, AverageDailyConsumption = m.Average, RecordedDays = m.Days,
                IsComplete = m.Complete, UnitPurchasePrice = m.Price }).ToArrayAsync(token);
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

    private static IQueryable<ConsumptionItemRow> Rows(AppDbContext db, DateOnly month)
    {
        var previous = month.AddMonths(-1);
        return from m in ValuedMonths(db)
               where m.Year == month.Year && m.Month == month.Month
               join prior in db.MonthlyConsumptions.Where(p => p.Year == previous.Year && p.Month == previous.Month && p.IsComplete)
                   on m.ItemId equals prior.ItemId into priorMonths
               from prior in priorMonths.DefaultIfEmpty()
               select new ConsumptionItemRow { ItemId = m.ItemId, Code = m.Code, Name = m.Name, Unit = m.Unit,
                   Quantity = m.Quantity, Average = m.Average, Days = m.Days, Complete = m.Complete,
                   Price = m.Price, PreviousQuantity = m.Complete ? (decimal?)prior.TotalQuantity : null };
    }

    private static IQueryable<ValuedMonth> ValuedMonths(AppDbContext db) =>
        from m in db.MonthlyConsumptions.AsNoTracking()
        join price in db.MonthlyItemPrices.AsNoTracking()
            on new { Code = m.Item.Code, m.Year, m.Month }
            equals new { Code = price.ProductCode, price.ReferenceMonth.Year, price.ReferenceMonth.Month } into prices
        from price in prices.DefaultIfEmpty()
        select new ValuedMonth { ItemId = m.ItemId, Code = m.Item.Code, Name = m.Item.Name, Unit = m.Item.Unit,
            Year = m.Year, Month = m.Month, PeriodKey = m.Year * 100 + m.Month, Quantity = m.TotalQuantity,
            Average = m.RecordedDays > 0 ? m.AverageDailyConsumption : null, Days = m.RecordedDays,
            Complete = m.IsComplete, Price = price.UnitPurchasePrice };

    private static int Key(DateOnly month) => month.Year * 100 + month.Month;

    private sealed class ValuedMonth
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
        public decimal? Price { get; init; }
    }
}
