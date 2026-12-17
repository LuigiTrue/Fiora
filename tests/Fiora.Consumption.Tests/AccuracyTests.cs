using Fiora.Domain.Entities;
using Fiora.Models.Purchasing;
using Fiora.Services.Purchasing;
using Xunit;

namespace Fiora.Consumption.Tests;

public class AccuracyModelTests
{
    private static readonly DateOnly First = new(2026, 1, 1), Last = new(2026, 11, 30);
    private static HashSet<DateOnly> All() => Enumerable.Range(0, Last.DayNumber - First.DayNumber + 1).Select(First.AddDays).ToHashSet();

    [Fact]
    public void SeriesSumsCoveredDaysAndRefusesGaps()
    {
        var covered = All();
        covered.Remove(new(2026, 3, 10));
        var s = new Accuracy.Series(First, Last, covered, new Dictionary<DateOnly, decimal> { [new(2026, 3, 1)] = 5, [new(2026, 3, 2)] = -1 });
        Assert.Equal(4m, s.Total(new(2026, 3, 5), 5));
        Assert.Null(s.Total(new(2026, 3, 12), 5));
        Assert.Null(s.Total(new(2026, 1, 3), 5));
        Assert.Null(s.Total(new(2026, 12, 1), 1));
    }

    [Fact]
    public void OriginsStepBackFifteenDaysWithNinetyDaysOfTraining()
    {
        var origins = Accuracy.Origins(First, Last);
        Assert.Equal(Accuracy.MaxOrigins, origins.Count);
        Assert.Equal(Last.AddDays(-30), origins[^1]);
        Assert.Equal(15, origins[^1].DayNumber - origins[^2].DayNumber);
        Assert.Empty(Accuracy.Origins(First, First.AddDays(100)));
        Assert.Single(Accuracy.Origins(First, First.AddDays(121)));
    }

    [Fact]
    public void FioraFollowsTheRecentLevelWhileTheSheetBuysTheLargestMonth()
    {
        // 10 por dia até junho; depois 4 por dia. A planilha segue no maior mês dos 3 anteriores.
        var quantities = All().ToDictionary(d => d, d => d < new DateOnly(2026, 7, 1) ? 10m : 4m);
        var s = new Accuracy.Series(First, Last, All(), quantities);
        var origin = new DateOnly(2026, 10, 15);
        Assert.Equal(120m, Accuracy.Fiora(s, origin));
        Assert.Equal(124m, Accuracy.Sheet(s, origin)); // julho, agosto e setembro: maior com 31 dias × 4
        Assert.Equal(310m, Accuracy.Sheet(s, new DateOnly(2026, 7, 20))); // abril, maio (31 dias) e junho
        var trial = Assert.Single(Accuracy.Trials(1, s, [origin]));
        Assert.Equal((120m, 120m, 124m), (trial.Actual, trial.Fiora, trial.Sheet));
    }

    [Fact]
    public void WapeAndBiasAreWeightedByPrice()
    {
        var o = new DateOnly(2026, 9, 1);
        var row = Accuracy.Summarize("Todos", [(new Trial(1, o, 100, 110, 150), 2m), (new Trial(2, o, 10, 0, 10), 10m)]);
        // Realizado: 200 + 100. Fiora: |20| + |−100| = 120; viés 20 − 100. Planilha: 100 + 0; viés +100.
        Assert.Equal((2, 2, 300m, 0.4m, -80m / 300, 100m / 300, 100m / 300, 1), (row.Items, row.Trials, row.Actual, row.FioraWape!.Value, row.FioraBias!.Value,
            row.SheetWape!.Value, row.SheetBias!.Value, row.FioraBetter));
        Assert.Null(Accuracy.Summarize("Vazio", []).FioraWape);
    }
}

public class AccuracyServiceTests(ConsumptionDatabase database) : IClassFixture<ConsumptionDatabase>
{
    [PostgresFact]
    public async Task ReportComparesMethodsAndMeasuresStockLossesAndAvailability()
    {
        await database.ClearAsync();
        await using var db = database.CreateDbContext();
        var today = new DateOnly(2026, 12, 15);
        var caf = db.Locations.FirstOrDefault(l => l.Code == "999") ?? new Location { Code = "999", Name = "CAF", PurchaseRole = PurchaseStockRole.Purchase };
        var outside = db.Locations.FirstOrDefault(l => l.Code == "7777") ?? new Location { Code = "7777", Name = "Carrinho" };
        var drug = new Item { Code = "0042", Name = "Dipirona", Unit = "AMP", ItemType = ItemType.Antibiotic, CreatedAt = DateTime.UtcNow };
        var glove = new Item { Code = "0077", Name = "Luva", Unit = "CX", ItemType = ItemType.Material, CreatedAt = DateTime.UtcNow };
        db.AddRange(caf, outside, drug, glove);
        await db.SaveChangesAsync();
        for (var m = 1; m <= 11; m++)
        {
            var month = new DateOnly(2026, m, 1);
            db.Add(new ConsumptionImportRecord { Id = Guid.NewGuid(), ReferenceMonth = month, RecordedThrough = month.AddMonths(1).AddDays(-1), SourceFileName = "diario.csv", ImportedAt = DateTimeOffset.UtcNow });
        }
        for (var d = new DateOnly(2026, 1, 1); d <= new DateOnly(2026, 11, 30); d = d.AddDays(1))
        {
            db.Add(new DailyConsumption { ItemId = drug.Id, Date = d, Quantity = d < new DateOnly(2026, 7, 1) ? 10 : 4 });
            if (d.Day % 2 == 0) db.Add(new DailyConsumption { ItemId = glove.Id, Date = d, Quantity = 1 });
        }
        db.Add(new MonthlyItemPrice { ProductCode = "0042", ReferenceMonth = new(2026, 11, 1), UnitPurchasePrice = 2 });
        // Saldo do CAF: 120 ampolas. O carrinho não conta no estoque do pedido.
        var batch = new Batch { ItemId = drug.Id, BatchNumber = "L1", Validity = new DateTime(2027, 6, 1, 0, 0, 0, DateTimeKind.Utc) };
        db.Add(batch);
        await db.SaveChangesAsync();
        db.Add(new StockBalance { ItemId = drug.Id, BatchId = batch.Id, LocationId = caf.Id, Quantity = 120, UpdatedAt = DateTime.UtcNow });
        db.Add(new StockBalance { ItemId = drug.Id, BatchId = batch.Id, LocationId = outside.Id, Quantity = 999, UpdatedAt = DateTime.UtcNow });
        // Lote que venceu em 10/11 ainda com 6 ampolas no espelho do dia 11; outro que zerou antes da validade.
        foreach (var (day, batchNumber, validity, quantity, location) in new[] {
            (new DateOnly(2026, 11, 9), "V1", new DateOnly(2026, 11, 10), 6m, caf.Id), (new DateOnly(2026, 11, 11), "V1", new DateOnly(2026, 11, 10), 6m, caf.Id),
            (new DateOnly(2026, 11, 9), "V2", new DateOnly(2026, 11, 10), 3m, caf.Id),
            (new DateOnly(2026, 11, 11), "V3", new DateOnly(2026, 11, 10), 50m, outside.Id),
            (new DateOnly(2026, 12, 1), "L1", new DateOnly(2027, 6, 1), 120m, caf.Id), (new DateOnly(2026, 12, 2), "L1", new DateOnly(2027, 6, 1), 0m, caf.Id) })
            db.Add(new StockSnapshot { Day = day, LocationId = location, ItemId = drug.Id, BatchNumber = batchNumber, Validity = validity, Quantity = quantity, Unit = "AMP", CapturedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();

        var report = await new AccuracyService(database, new FixedClock(new DateTimeOffset(2026, 12, 15, 15, 0, 0, TimeSpan.Zero))).ReadAsync(default);
        Assert.Equal((12, 30, 1), (report.Origins, report.Horizon, report.Unpriced));
        Assert.Equal(new DateOnly(2026, 11, 30), report.To);
        var overall = report.Overall!;
        Assert.Equal((1, 12), (overall.Items, overall.Trials));
        Assert.True(overall.FioraWape < overall.SheetWape);
        Assert.True(overall.SheetBias > 0);
        Assert.Equal(["Medicamentos"], report.ByStage.Select(r => r.Group));
        Assert.Equal(["Suave"], report.ByPattern.Select(r => r.Group));

        var stage = Assert.Single(report.Stocks);
        Assert.Equal(("Medicamentos", 240m, 8m, 30m), (stage.Stage, stage.StockValue, stage.DailyValue, stage.CoverageDays!.Value));
        var november = report.Losses.Single(l => l.Month == new DateOnly(2026, 11, 1));
        Assert.Equal((1, 12m), (november.Lots, november.Value));
        Assert.Equal(6, report.Losses.Length);
        // Dias 01, 02, 09 e 11 com espelho nos últimos 90 dias; a dipirona teve saldo no CAF em 01, 09 e 11.
        Assert.Equal(4, report.Availability.Days);
        var all = report.Availability.Rows.First();
        Assert.Equal(("Todos", 2, 8), (all.Group, all.Items, all.ItemDays));
        Assert.Equal(3m / 8, all.Share);
    }
}
