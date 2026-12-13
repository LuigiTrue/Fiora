using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Models.Purchasing;
using Fiora.Services.Implementatios;
using Fiora.Services.Purchasing;
using Fiora.Models.Analytics;
using Fiora.Services.Import;
using Xunit;

namespace Fiora.Consumption.Tests;

public class MigrationRegressionTests
{
    [Fact]
    public void RelationalModelMatchesExistingSnapshotOffline()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql("Host=127.0.0.1;Port=1;Database=offline").Options;
        using var db = new AppDbContext(options);
        Assert.False(db.Database.HasPendingModelChanges());
    }

    [Fact]
    public void OnlyConsumptionNeedsDailyCoverageToRemainCurrent()
    {
        var today = new DateOnly(2026, 12, 5);
        var record = new ReportRegistration(ReportKind.Consumo, new(2026, 12, 1), today, default, "s.csv", Guid.Empty,
            ConsumptionOperationStatus.Completed, null);
        Assert.True(ReportCalendar.IsCurrent(record, today));
        Assert.False(ReportCalendar.IsCurrent(record, today.AddDays(1)));
        Assert.True(ReportCalendar.IsCurrent(record with { Kind = ReportKind.Financeiro }, today.AddDays(1)));
        Assert.False(ReportCalendar.IsCurrent(record with { Status = ConsumptionOperationStatus.Failed }, today));
        Assert.Equal(2024, ReportCalendar.FirstYear(today, [record with { Month = new(2024, 9, 1) }]));
    }

    [Fact]
    public void SyntheticPdfKeepsCodeLotLocationAndFractionalStock()
    {
        var path = StockPdfFixture.Create();
        try
        {
            var parser = new PdfParserService();
            Assert.True(parser.ValidateStockMirrorPdf(path).IsValid);
            var product = Assert.Single(parser.ParseProducts(path));
            Assert.Equal("138", product.Code);
            var lot = Assert.Single(product.Batches);
            Assert.Equal("L001", lot.Batch);
            var location = Assert.Single(lot.Locations);
            Assert.Equal("997", location.LocationId);
            Assert.Equal(10.5m, location.Quantity);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task InvoiceRejectsNegativeValuesAndDueDateBeforeReceiptBeforeOpeningDatabase()
    {
        var service = new DanfeService(new NoDatabaseFactory());
        var invoice = new Danfe { SupplierId = 1, QuotationId = 1, DanfeNumber = "1",
            Value = -1, ReceivedAt = new(2026, 8, 10), PaymentDueAt = new(2026, 8, 9) };
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.CreateDanfeAsync(invoice));
        invoice.Value = 0;
        await Assert.ThrowsAsync<ArgumentException>(() => service.CreateDanfeAsync(invoice));
    }

    [Fact]
    public void PurchaseTotalsKeepUnknownPricesAndAnnualHistoryHonorsReferenceDate()
    {
        var priced = new PurchaseLine { ItemId = 1, Approved = 4, Price = 2.5m };
        var unknown = new PurchaseLine { ItemId = 2, Approved = 3 };
        Assert.Equal((7.5m, 1), PurchaseWorkflow.Total([priced, unknown], new Dictionary<int, decimal?> { [1] = 3 }));
        Assert.Null(PurchaseWorkflow.Total([unknown], new Dictionary<int, decimal?>()).Amount);
        var day = new DateOnly(2026, 8, 1);
        var months = PurchaseWorkflow.AnnualConsumption(1, new PurchaseCalculation { Reference = day,
            History = [new(day, -2.5m, day), new(day.AddDays(1), 20, day.AddDays(1))] });
        Assert.Equal(12, months.Length);
        Assert.Equal(-2.5m, months[7].Total);
        Assert.Equal(1, months[7].Days);
        Assert.True(months[7].Partial);
    }

    [Fact]
    public void ExecutiveCategorySharesUsePositiveKnownValuesAndGroupTheTail()
    {
        var lines = Enum.GetValues<ItemType>().Take(6).Select((t, i) =>
            new InventoryLine(i.ToString(), "Item", t, "UN", 1, null, null, i + 1)).ToArray();
        var shares = InventorySummaries.Categories(new(lines, [], null, null, false));
        Assert.Equal(5, shares.Length);
        Assert.Equal("Demais categorias", shares[^1].Name);
        Assert.Equal(3m, shares[^1].Value);
        Assert.Equal(3m / 21m * 100m, shares[^1].Share);
        Assert.Null(InventorySummaries.Change([0, 10], true));
        Assert.Equal(50m, InventorySummaries.Change([10, 15], true));
    }
}
