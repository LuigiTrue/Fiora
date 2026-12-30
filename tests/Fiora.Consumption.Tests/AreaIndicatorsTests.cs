using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Infrastructure.Json;
using Fiora.Services.Intelligence;
using Fiora.Services.Opme;
using Fiora.Services.Purchasing;
using Fiora.Services.Replenishment;
using Fiora.Services.Tracking;
using Xunit;

namespace Fiora.Consumption.Tests;

/// <summary>Indicadores das áreas na Visão geral. SCs, notas e fornecedores inventados.</summary>
public sealed class AreaIndicatorsTests : IDisposable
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
        new CardTracking(null!, null!, null!, vault, new OpmeStore(vault, config), null!, null!, db, new CardBoard(clock), new TrackingClock(clock, config)),
        new ReplenishmentPlanService(db, clock));

    private sealed class Env : IWebHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Testing";
        public string WebRootPath { get; set; } = "";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public string ApplicationName { get; set; } = "Test";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private readonly string folder = Directory.CreateTempSubdirectory().FullName;
    private readonly IConfiguration config;
    private readonly SigningStore vault;
    public AreaIndicatorsTests()
    {
        config = new ConfigurationBuilder().AddInMemoryCollection([new("Autentique:StoragePath", folder)]).Build();
        vault = new(config, new EphemeralDataProtectionProvider(), new Env());
    }
    public void Dispose() => Directory.Delete(folder, true);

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
        // Sem nenhuma verificação de assinaturas, não há data: a tela diz que falta verificar.
        Assert.Equal(new InvoiceArea(0, 0, null), invoices.Invoices);
        Assert.Null(invoices.Purchases);
    }
}
