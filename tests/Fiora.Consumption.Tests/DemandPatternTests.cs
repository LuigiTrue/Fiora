using Fiora.Domain.Entities;
using Fiora.Models.Purchasing;
using Fiora.Services.Intelligence;
using Fiora.Services.Purchasing;
using Xunit;

namespace Fiora.Consumption.Tests;

public class DemandPatternTests
{
    private static List<decimal> Repeat(int count, params decimal[] cycle) => Enumerable.Range(0, count).Select(i => cycle[i % cycle.Length]).ToList();

    [Fact]
    public void ClassifiesSyntheticSeriesOfEachPattern()
    {
        Assert.Equal(DemandKind.Suave, DemandPattern.Classify(Repeat(52, 10, 12, 9, 11)).Kind);
        Assert.Equal(DemandKind.Erratico, DemandPattern.Classify(Repeat(52, 1, 30, 2, 25)).Kind);
        Assert.Equal(DemandKind.Intermitente, DemandPattern.Classify(Repeat(52, 5, 0, 0, 6)).Kind);
        Assert.Equal(DemandKind.Irregular, DemandPattern.Classify(Repeat(52, 1, 0, 0, 40)).Kind);
        Assert.Equal(DemandKind.Esporadico, DemandPattern.Classify([.. Repeat(51, 0), 7]).Kind);
        var shortHistory = DemandPattern.Classify(Repeat(7, 3));
        Assert.Null(shortHistory.Kind);
        Assert.Equal(7, shortHistory.Weeks);
        var smooth = DemandPattern.Classify(Repeat(52, 10, 12, 9, 11));
        Assert.Equal((52, 52, 1m), (smooth.Weeks, smooth.WeeksWithDemand, smooth.Adi!.Value));
    }

    [Fact]
    public void WeeksSkipIncompleteWeeksAndClipReturns()
    {
        var end = new DateOnly(2026, 10, 31);
        var days = Enumerable.Range(0, 21).ToDictionary(i => end.AddDays(-i), i => i < 7 ? 2m : i < 14 ? -5m : 1m);
        days.Remove(end.AddDays(-16));
        Assert.Equal([14m, 0m], DemandPattern.Weeks(days, end));
    }

    [Fact]
    public void MatrixZAndQuantileFollowThePlan()
    {
        Assert.Equal(0.99m, ServiceLevel.For("C", "Z"));
        Assert.Equal(0.97m, ServiceLevel.For("A", "Y"));
        Assert.Equal(0.95m, ServiceLevel.For("C", "Y"));
        Assert.Equal(0.95m, ServiceLevel.For("A", null));
        Assert.Equal(0.93m, ServiceLevel.For("B", "X"));
        Assert.Equal(0.90m, ServiceLevel.For(null, null));
        Assert.Equal(1.6449, ServiceLevel.Z(0.95), 4);
        Assert.Equal(2.3263, ServiceLevel.Z(0.99), 4);
        Assert.Equal(-1.2816, ServiceLevel.Z(0.10), 4);
        Assert.Equal(9m, ServiceLevel.Quantile(Enumerable.Range(1, 10).Select(i => (decimal)i).ToList(), 0.9m));
        Assert.Equal(10m, ServiceLevel.Quantile(Enumerable.Range(1, 10).Select(i => (decimal)i).ToList(), 0.91m));
    }

    [Fact]
    public void ProtectionChoosesTheMethodByPattern()
    {
        var smooth = DemandPattern.Classify(Repeat(52, 10, 12, 9, 11));
        var errors = new List<decimal> { 3, -3, 4, -4 };
        var byError = ServiceLevel.Compute(smooth, "A", null, errors, [], 40);
        Assert.Equal("Erro de previsão", byError.Method);
        Assert.Equal(Math.Round(1.644854m * 3.5355339m, 2), Math.Round(byError.Reserve!.Value, 2));

        var lumpy = DemandPattern.Classify(Repeat(52, 1, 0, 0, 40));
        var blocks = Enumerable.Range(1, 100).Select(i => (decimal)i).ToList();
        var byQuantile = ServiceLevel.Compute(lumpy, "C", null, errors, blocks, 50);
        Assert.Equal(("Quantil empírico", 40m), (byQuantile.Method, byQuantile.Reserve));
        Assert.Equal(0m, ServiceLevel.Compute(lumpy, "C", null, errors, blocks, 95).Reserve);

        var sporadic = ServiceLevel.Compute(DemandPattern.Classify(Repeat(52, 0)), "A", "Z", [], blocks, 1);
        Assert.Equal(("Sem previsão", 0m), (sporadic.Method, sporadic.Reserve));
        Assert.Null(ServiceLevel.Compute(DemandPattern.Classify(Repeat(4, 1)), "A", null, errors, blocks, 1).Reserve);
        // Suave sem ensaios suficientes usa o quantil.
        Assert.Equal("Quantil empírico", ServiceLevel.Compute(smooth, "A", null, [1], blocks, 10).Method);
    }

    [Fact]
    public void StageAdoptsTheStatisticalReserveOnlyWhenChosen()
    {
        var reference = new DateOnly(2026, 10, 1);
        var history = Enumerable.Range(1, 364).Select(i => new Observation(reference.AddDays(-i), (i - 1) % 14 < 7 ? 2 : 0, reference.AddDays(1 - i))).ToList();
        Lot[] lots = [new("996", "L", reference.AddDays(200), 0, reference, true)];
        var manual = PurchaseCalculator.Calculate(reference, new() { Safety = 5 }, new(), history, [.. lots], null, null, "A", null);
        var statistical = PurchaseCalculator.Calculate(reference, new() { Safety = 5, ServiceLevel = true }, new(), history, [.. lots], null, null, "A", null);
        Assert.Equal(DemandKind.Intermitente, manual.Protection!.Pattern.Kind);
        Assert.Equal(manual.Protection, statistical.Protection with { });
        Assert.Equal(Math.Round(5 * manual.Forecast.Rate!.Value, 6), Math.Round(manual.Reserve!.Value, 6));   // 5 dias de consumo
        Assert.Equal(manual.Demand + manual.Protection.Reserve, statistical.Target);
        Assert.NotEqual(manual.Target, statistical.Target);
    }
}

public class DemandPatternReportTests(ConsumptionDatabase database) : IClassFixture<ConsumptionDatabase>
{
    [PostgresFact]
    public async Task PatternsCountCoveredDaysWithoutRecordsAsZero()
    {
        await database.ClearAsync();
        await using var db = database.CreateDbContext();
        var regular = new Item { Code = "SUA", Name = "Regular", Unit = "UN", CreatedAt = DateTime.UtcNow };
        var rare = new Item { Code = "ESP", Name = "Raro", Unit = "UN", CreatedAt = DateTime.UtcNow };
        db.Items.AddRange(regular, rare);
        for (var m = new DateOnly(2025, 11, 1); m <= new DateOnly(2026, 10, 1); m = m.AddMonths(1))
            db.ConsumptionImports.Add(new() { Id = Guid.NewGuid(), ReferenceMonth = m, RecordedThrough = m.AddMonths(1).AddDays(-1),
                SourceFileName = $"diario-{m:yyyyMM}.csv", ImportedAt = DateTimeOffset.UtcNow });
        var last = new DateOnly(2026, 10, 31);
        for (var d = last.AddDays(-363); d <= last; d = d.AddDays(1))
            db.DailyConsumptions.Add(new() { Item = regular, Date = d, Quantity = 3 });
        db.DailyConsumptions.Add(new() { Item = rare, Date = last.AddDays(-30), Quantity = 9 });
        await db.SaveChangesAsync();

        var patterns = await AbcXyzService.PatternsAsync(db, last, default);
        var smooth = patterns(regular.Id);
        Assert.Equal((DemandKind.Suave, 52, 52), (smooth.Kind!.Value, smooth.Weeks, smooth.WeeksWithDemand));
        Assert.Equal(DemandKind.Esporadico, patterns(rare.Id).Kind);
        Assert.Equal(DemandKind.Esporadico, patterns(-1).Kind);
    }
}
