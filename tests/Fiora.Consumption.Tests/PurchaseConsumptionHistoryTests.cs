using System.Text.Json;
using Fiora.Domain.Entities;
using Fiora.Models.Purchasing;
using Fiora.Services.Purchasing;
using Xunit;

namespace Fiora.Consumption.Tests;

public class PurchaseConsumptionHistoryTests(ConsumptionDatabase database) : IClassFixture<ConsumptionDatabase>
{
    [PostgresFact]
    public async Task GridUsesSavedCalendarMonthsAndDistinguishesMissingPartialAndZero()
    {
        await using var db = database.CreateDbContext();
        var request = new PurchaseRequest { Id = Guid.NewGuid(), Reference = new(2024, 3, 15), Complete = true };
        var item = new Item { Code = "GRID", Name = "Consumo no grid", Unit = "UN", CreatedAt = DateTime.UtcNow };
        db.Add(request);
        db.Add(item);
        await db.SaveChangesAsync();

        var february = new DateOnly(2024, 2, 1);
        var january = february.AddMonths(-1);
        var history = Enumerable.Range(0, 29).Select(day =>
            new Observation(february.AddDays(day), 0, february.AddDays(day))).ToList();
        history.Add(new(january, 2, january));
        history.Add(new(january.AddDays(1), -4.125m, january.AddDays(1)));
        history.Add(new(request.Reference, 50, request.Reference));
        db.Add(new PurchaseLine { RequestId = request.Id, ItemId = item.Id, Approved = 2 });
        db.Add(new PurchaseMemory { RequestId = request.Id, ItemId = item.Id,
            Snapshot = JsonSerializer.Serialize(new { History = history }) });
        db.Add(new DailyConsumption { ItemId = item.Id, Date = january, Quantity = 300 });
        await db.SaveChangesAsync();

        var view = await new PurchaseRequestService(database, TimeProvider.System).OpenAsync(request.Id);
        Assert.Equal(new[] { january.AddMonths(-1), january, february }, view.HistoryMonths);
        Assert.Equal(2, view.Consumption.Count);
        var partial = view.Consumption[(item.Id, january)];
        Assert.True(partial.Partial);
        Assert.Equal(2, partial.Days);
        Assert.Equal(-2.125m, partial.Total);
        var full = view.Consumption[(item.Id, february)];
        Assert.False(full.Partial);
        Assert.Equal(29, full.Days);
        Assert.Equal(0, full.Total);
    }
}
