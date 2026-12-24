using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Services.Intelligence;
using Fiora.Services.Purchasing;
using Fiora.Services.Replenishment;
using Fiora.Services.Tracking;
using Xunit;

namespace Fiora.Consumption.Tests;

/// <summary>Indicadores das áreas na Visão geral. SCs, notas e fornecedores inventados.</summary>
public class AreaIndicatorsTests
{
    private static readonly DateOnly Today = new(2026, 12, 21);
    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 12, 21, 15, 0, 0, TimeSpan.Zero);
    }

    private sealed class Factory : IDbContextFactory<AppDbContext>
    {
        private readonly DbContextOptions<AppDbContext> options = new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        public AppDbContext CreateDbContext() => new(options);
    }

    private readonly Factory db = new();
    private readonly Clock clock = new();
    private AreaIndicatorsService Service() => new(db, clock,
        new TrackingDashboard(db, new TrackingClock(clock, new ConfigurationBuilder().Build()), new MemoryCache(new MemoryCacheOptions()), new TrackingCache()),
        new ReplenishmentPlanService(db, clock));

    private static PurchaseSolicitation Solicitation(string number, DateOnly issued, DateOnly? deadline, params string[] codes) => new()
    {
        Number = number, IssuedOn = issued, Deadline = deadline, ReadAt = new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero),
        Lines = codes.Select((code, i) => new PurchaseSolicitationLine { Position = i, Code = code, Description = "ITEM " + code, Unit = "UN", Quantity = 10 }).ToList(),
    };

    [Fact]
    public async Task CountsOpenSolicitationsAndLateItemsLikeTheDeliveriesScreen()
    {
        await using (var context = db.CreateDbContext())
        {
            context.AddRange(Solicitation("900001", Today.AddDays(-40), Today.AddDays(-5), "101", "102"),
                Solicitation("900002", Today.AddDays(-10), Today.AddDays(20), "103"),
                // Fora dos últimos 3 meses: a SC antiga não conta.
                Solicitation("900003", Today.AddMonths(-3).AddDays(-1), Today.AddDays(-60), "104"));
            await context.SaveChangesAsync();
        }
        var areas = await Service().ReadAsync(true, true, true, default);
        Assert.Equal(new PurchaseArea(2, 3, 2, 3), areas.Purchases);
        var screen = await new DeliveryTracking(db, clock).ReadAsync(null, null, false, default);
        Assert.Equal(screen.Rows.Count(r => r.DaysLate > 0), areas.Purchases!.Late);
        Assert.Equal(screen.Rows.Count(r => r.Missing > 0 && r.Expected == null), areas.Purchases!.WithoutTerm);
    }

    [Fact]
    public async Task EachAreaStaysOutForWhoCannotOpenItsScreen()
    {
        var none = await Service().ReadAsync(false, false, false, default);
        Assert.Null(none.Purchases);
        Assert.Null(none.Invoices);
        Assert.Null(none.Replenishment);
        var invoices = await Service().ReadAsync(false, true, false, default);
        Assert.Equal(new InvoiceArea(0, 0, null), invoices.Invoices);
        Assert.Null(invoices.Purchases);
    }
}
