using Fiora.Services.Import;
using Fiora.Domain.Entities;
using Fiora.Models.Analytics;
using Fiora.Services.Implementatios;
using Fiora.Services.Interfaces;
using Xunit;

namespace Fiora.Consumption.Tests;

public class StockConsumptionQueryTests(ConsumptionDatabase database) : IClassFixture<ConsumptionDatabase>
{
    private readonly StockConsumptionQueryService _service = new(database);
    private static readonly DateOnly August = new(2026, 8, 1);
    private static Item NewItem(string code) => new() { Code = code, Name = "Produto " + code, Unit = "UN", CreatedAt = DateTime.UtcNow };
    private static MonthlyConsumption Monthly(Item item, int month, decimal total, int days, bool complete = true) =>
        new() { Item = item, Year = 2026, Month = month, TotalQuantity = total, AverageDailyConsumption = total / days,
            RecordedDays = days, IsComplete = complete };

    [PostgresFact]
    public async Task OverviewUsesTheReferenceMonthAndValuesEachProductWithItsOwnMonthPrice()
    {
        await database.ClearAsync();
        var empty = await _service.GetOverviewAsync(August.AddDays(10), "", ConsumptionRowFilter.All, 1);
        Assert.Equal(August, empty.Month);
        Assert.Empty(empty.History);
        Assert.Empty(empty.Rows.Items);
        await using var db = database.CreateDbContext();
        var a = NewItem("001");
        a.IsActive = false;
        var b = NewItem("002");
        db.MonthlyConsumptions.AddRange(Monthly(a, 7, 10m, 31), Monthly(a, 8, 12.5m, 31), Monthly(b, 8, -2m, 5, false));
        db.MonthlyItemPrices.AddRange(
            new() { ProductCode = a.Code, ReferenceMonth = August.AddMonths(-1), UnitPurchasePrice = 2m },
            new() { ProductCode = a.Code, ReferenceMonth = August, UnitPurchasePrice = 3.5m },
            new() { ProductCode = "003", ReferenceMonth = August.AddMonths(1), UnitPurchasePrice = 99m });
        await db.SaveChangesAsync();
        var result = await _service.GetOverviewAsync(August.AddDays(30), "", ConsumptionRowFilter.All, 1);
        Assert.Equal(August, result.Month);
        Assert.Equal(20m, result.History[0].KnownValue);
        Assert.Equal(new ConsumptionMonth(August, 2, 1, 1, 43.75m), result.History.Last());
        Assert.Equal(25m, result.Rows.Items.Single(r => r.Code == a.Code).Variation);
        var partial = await _service.GetOverviewAsync(August, "002", ConsumptionRowFilter.MissingPrice, 1);
        Assert.Null(Assert.Single(partial.Rows.Items).Value);
        Assert.Null(partial.Rows.Items[0].Variation);
        Assert.Equal(2, partial.History.Last().ItemCount);
        var higher = await _service.GetOverviewAsync(August, "", ConsumptionRowFilter.Increase, 1);
        Assert.Equal(a.Code, Assert.Single(higher.Rows.Items).Code);
    }

    [PostgresFact]
    public async Task DetailDistinguishesGapsFromZeroAndComputesMovingAveragesAcrossMonthBoundaries()
    {
        await database.ClearAsync();
        await using var db = database.CreateDbContext();
        var item = NewItem("101");
        db.MonthlyConsumptions.Add(Monthly(item, 8, -1.25m, 2, false));
        for (int i = -7; i < 0; i++)
            db.DailyConsumptions.Add(new() { Item = item, Date = August.AddDays(i), Quantity = 2m });
        db.DailyConsumptions.Add(new() { Item = item, Date = August, Quantity = 0 });
        db.DailyConsumptions.Add(new() { Item = item, Date = August.AddDays(2), Quantity = -1.25m });
        await db.SaveChangesAsync();
        var asOf = August.AddDays(4);
        var detail = (await _service.GetItemAsync(asOf, item.Id))!;
        Assert.Equal(asOf, detail.Through);
        Assert.Equal(asOf, detail.Days[^1].Date);
        Assert.Null(detail.Days[^1].Quantity);
        var zero = detail.Days.Single(d => d.Date == August);
        Assert.Equal(0m, zero.Quantity);
        Assert.Equal(1.714m, zero.Average7);
        Assert.Null(detail.Days.Single(d => d.Date == August.AddDays(1)).Quantity);
        var signed = detail.Days.Single(d => d.Date == August.AddDays(2));
        Assert.Null(signed.Average7);
        Assert.Equal(-1.25m, signed.Quantity);
        Assert.Null(Assert.Single(detail.Months).UnitPurchasePrice);
        var result = await _service.GetOverviewAsync(August, "", ConsumptionRowFilter.All, 1);
        Assert.Null(result.History.Single().KnownValue);
    }

    [Fact]
    public void BusinessDateRollsOverAtMidnightInBrasilia()
    {
        var midnight = new DateTimeOffset(2027, 1, 1, 3, 0, 0, TimeSpan.Zero);
        Assert.Equal(new DateOnly(2026, 12, 31), ReportCalendar.Today(new FixedClock(midnight.AddMinutes(-1))));
        Assert.Equal(new DateOnly(2027, 1, 1), ReportCalendar.Today(new FixedClock(midnight)));
    }

    [PostgresFact]
    public async Task PagingAndSearchUseTheFullMonthAndPreserveKnownZero()
    {
        await database.ClearAsync();
        await using var db = database.CreateDbContext();
        for (int i = 1; i <= 31; i++)
        {
            var item = NewItem(i.ToString("00"));
            db.MonthlyConsumptions.Add(Monthly(item, 8, i == 1 ? 0 : 1, 31));
        }
        db.MonthlyItemPrices.Add(new() { ProductCode = "01", ReferenceMonth = August, UnitPurchasePrice = 2 });
        await db.SaveChangesAsync();
        var last = await _service.GetOverviewAsync(August, "", ConsumptionRowFilter.All, 999);
        Assert.Equal(31, last.Rows.TotalCount);
        Assert.Equal(6, last.Rows.Items.Count);
        Assert.Equal(2, last.Rows.PageNumber);
        Assert.Equal(0m, last.History.Single().KnownValue);
        var found = await _service.GetOverviewAsync(August, "PRODUTO 31", ConsumptionRowFilter.All, 1);
        Assert.Equal("31", Assert.Single(found.Rows.Items).Code);
    }

    [PostgresFact]
    public async Task MonthWithoutFinancialPriceInheritsThePreviousValueAndShowsItsOrigin()
    {
        await database.ClearAsync();
        await using var db = database.CreateDbContext();
        var item = NewItem("0099");
        db.MonthlyConsumptions.AddRange(Monthly(item, 7, 4m, 31), Monthly(item, 8, 10m, 31));
        db.MonthlyItemPrices.Add(new() { ProductCode = item.Code, ReferenceMonth = August.AddMonths(-1), ReportMonth = August.AddMonths(-1), UnitPurchasePrice = 1.5m });
        await db.SaveChangesAsync();
        var result = await _service.GetOverviewAsync(August, "", ConsumptionRowFilter.All, 1);
        var row = Assert.Single(result.Rows.Items);
        Assert.Equal((1.5m, UnitPriceSource.Financial, August.AddMonths(-1), 15m),
            (row.Price!.Value, row.PriceSource!.Value, row.PriceMonth!.Value, row.Value!.Value));
        Assert.DoesNotContain("Preço indisponível", row.Signals());
        Assert.Equal(new ConsumptionMonth(August, 1, 1, 0, 15m), result.History.Last());
        Assert.Empty((await _service.GetOverviewAsync(August, "", ConsumptionRowFilter.MissingPrice, 1)).Rows.Items);
        Assert.Equal(1.5m, (await _service.GetItemAsync(August.AddDays(5), item.Id))!.Months.Last().UnitPurchasePrice);
    }
}
