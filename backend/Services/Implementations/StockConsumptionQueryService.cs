using System.Data;
using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Models.Analytics;
using Fiora.Services.Interfaces;
using Fiora.Services.Intelligence;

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
        // Com famílias confirmadas, as linhas são do mestre (filhos somados) e a agregação acontece antes da paginação.
        var families = await ProductFamilies.LoadAsync(db, token);
        if (!families.IsEmpty) return await FamilyOverviewAsync(db, families, selected, search, filter, page, token);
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
        var families = await ProductFamilies.LoadAsync(db, token);
        if (!families.IsEmpty) return await FamilyItemAsync(db, families, asOf, month, itemId, token);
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

    private sealed record PriorMonth(int ItemId, decimal Quantity);

    /// <summary>Linhas do mês por mestre: quantidade e média somadas; preço ponderado só quando todos os filhos têm preço.</summary>
    private static async Task<List<(ConsumptionItemRow Row, string[] Terms)>> FamilyRowsAsync(AppDbContext db, ProductFamilies families,
        DateOnly month, int[]? only, CancellationToken token)
    {
        var previous = month.AddMonths(-1);
        var current = ValuedMonths(db).Where(m => m.Year == month.Year && m.Month == month.Month);
        if (only != null) current = current.Where(m => only.Contains(m.ItemId));
        var rows = await current.ToListAsync(token);
        var priors = await db.MonthlyConsumptions.AsNoTracking()
            .Where(p => p.Year == previous.Year && p.Month == previous.Month && p.IsComplete)
            .Select(p => new PriorMonth(p.ItemId, p.TotalQuantity)).ToListAsync(token);
        var prior = priors.GroupBy(p => families.MasterOf(p.ItemId)).ToDictionary(g => g.Key, g => g.Sum(p => p.Quantity));
        var masterIds = rows.Select(r => families.MasterOf(r.ItemId)).Distinct().ToArray();
        var masters = await db.Items.AsNoTracking().Where(i => masterIds.Contains(i.Id))
            .Select(i => new { i.Id, i.Code, i.Name, i.Unit }).ToDictionaryAsync(i => i.Id, token);
        return rows.GroupBy(r => families.MasterOf(r.ItemId)).Select(g =>
        {
            var master = masters[g.Key];
            var quantity = g.Sum(r => r.Quantity);
            var complete = g.All(r => r.Complete);
            var averages = g.Where(r => r.Average.HasValue).ToList();
            decimal? price = g.All(r => r.Price.HasValue) && quantity != 0 ? g.Sum(r => r.Price!.Value * r.Quantity) / quantity : null;
            var row = new ConsumptionItemRow
            {
                ItemId = g.Key, Code = master.Code, Name = master.Name, Unit = master.Unit, Quantity = quantity,
                Average = averages.Count > 0 ? averages.Sum(r => r.Average!.Value) : null, Days = g.Max(r => r.Days), Complete = complete,
                Price = price, PreviousQuantity = complete && prior.TryGetValue(g.Key, out var before) ? before : null
            };
            // A busca também encontra a família pelo código ou pela descrição de um filho.
            return (row, g.SelectMany(r => new[] { r.Code, r.Name }).Append(master.Code).Append(master.Name)
                .Select(t => t.ToLowerInvariant()).Distinct().ToArray());
        }).ToList();
    }

    private static async Task<ConsumptionOverview> FamilyOverviewAsync(AppDbContext db, ProductFamilies families, DateOnly selected,
        string search, ConsumptionRowFilter filter, int page, CancellationToken token)
    {
        var start = selected.AddMonths(-11);
        var months = await ValuedMonths(db).Where(m => m.PeriodKey >= Key(start) && m.PeriodKey <= Key(selected))
            .Select(m => new { m.ItemId, m.Year, m.Month, m.Quantity, m.Complete, m.Price }).ToListAsync(token);
        var history = months.GroupBy(m => (m.Year, m.Month)).OrderBy(g => g.Key.Year).ThenBy(g => g.Key.Month).Select(g =>
        {
            var products = g.GroupBy(m => families.MasterOf(m.ItemId)).ToList();
            var priced = products.Count(p => p.All(m => m.Price != null));
            var known = g.Where(m => m.Price != null).ToList();
            return new ConsumptionMonth(new(g.Key.Year, g.Key.Month, 1), products.Count, priced, products.Count(p => p.Any(m => !m.Complete)),
                known.Count > 0 ? known.Sum(m => m.Price!.Value * m.Quantity) : null);
        }).ToArray();
        var rows = await FamilyRowsAsync(db, families, selected, null, token);
        var term = search.Trim().ToLowerInvariant();
        var filtered = rows.Where(r => term.Length == 0 || r.Terms.Any(t => t.Contains(term))).Select(r => r.Row);
        filtered = filter switch
        {
            ConsumptionRowFilter.Signals => filtered.Where(r => !r.Complete || r.Price == null ||
                (r.PreviousQuantity > 0 && r.Quantity != r.PreviousQuantity)),
            ConsumptionRowFilter.MissingPrice => filtered.Where(r => r.Price == null),
            ConsumptionRowFilter.Partial => filtered.Where(r => !r.Complete),
            ConsumptionRowFilter.Increase => filtered.Where(r => r.PreviousQuantity > 0 && r.Quantity > r.PreviousQuantity),
            ConsumptionRowFilter.Decrease => filtered.Where(r => r.PreviousQuantity > 0 && r.Quantity < r.PreviousQuantity),
            _ => filtered
        };
        var list = filtered.OrderBy(r => r.Name, StringComparer.Create(new System.Globalization.CultureInfo("pt-BR"), true)).ThenBy(r => r.ItemId).ToList();
        var pageNumber = Math.Clamp(page, 1, Math.Max(1, (int)Math.Ceiling(list.Count / (decimal)PageSize)));
        return new(selected, history, new()
        {
            Items = list.Skip((pageNumber - 1) * PageSize).Take(PageSize).ToList(), PageSize = PageSize, PageNumber = pageNumber, TotalCount = list.Count
        });
    }

    private static async Task<ConsumptionItemHistory?> FamilyItemAsync(AppDbContext db, ProductFamilies families, DateOnly asOf,
        DateOnly month, int itemId, CancellationToken token)
    {
        var members = families.MembersOf(itemId).ToArray();
        var item = (await FamilyRowsAsync(db, families, month, members, token)).Select(r => r.Row).SingleOrDefault();
        if (item is null) return null;
        var first = asOf.AddDays(-89);
        var startWithAverages = first.AddDays(-29);
        var records = (await db.DailyConsumptions.AsNoTracking()
                .Where(d => members.Contains(d.ItemId) && d.Date >= startWithAverages && d.Date <= asOf)
                .Select(d => new { d.Date, d.Quantity }).ToListAsync(token))
            .GroupBy(d => d.Date).ToDictionary(g => g.Key, g => g.Sum(d => d.Quantity));
        var days = new List<ConsumptionDay>(90);
        for (var date = first; date <= asOf; date = date.AddDays(1))
            days.Add(new(date, records.TryGetValue(date, out var quantity) ? quantity : null,
                MovingAverage(records, date, 7), MovingAverage(records, date, 30)));
        var startKey = Key(month.AddMonths(-23));
        var endKey = Key(month);
        var months = (await ValuedMonths(db).Where(m => members.Contains(m.ItemId) && m.PeriodKey >= startKey && m.PeriodKey <= endKey)
                .ToListAsync(token))
            .GroupBy(m => (m.Year, m.Month)).OrderBy(g => g.Key.Year).ThenBy(g => g.Key.Month).Select(g =>
            {
                var quantity = g.Sum(m => m.Quantity);
                var averages = g.Where(m => m.Average.HasValue).ToList();
                return new MonthlyConsumptionDto
                {
                    ItemId = item.ItemId, Year = g.Key.Year, Month = g.Key.Month, TotalQuantity = quantity,
                    AverageDailyConsumption = averages.Count > 0 ? averages.Sum(m => m.Average!.Value) : null, RecordedDays = g.Max(m => m.Days),
                    IsComplete = g.All(m => m.Complete),
                    UnitPurchasePrice = g.All(m => m.Price.HasValue) && quantity != 0 ? g.Sum(m => m.Price!.Value * m.Quantity) / quantity : null
                };
            }).ToArray();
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
