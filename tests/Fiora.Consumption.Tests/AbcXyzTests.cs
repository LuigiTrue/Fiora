using Fiora.Domain.Entities;
using Fiora.Models.Analytics;
using Fiora.Services.Intelligence;
using Xunit;

namespace Fiora.Consumption.Tests;

public class AbcXyzRuleTests
{
    [Theory]
    [InlineData(new double[] { 10, 10, 10 }, ConsumptionRegularity.Regular)]
    [InlineData(new double[] { 10, 12, 8, 11 }, ConsumptionRegularity.Regular)]
    [InlineData(new double[] { 2, 10, 4 }, ConsumptionRegularity.Variavel)]
    [InlineData(new double[] { 5, 0, 50 }, ConsumptionRegularity.Irregular)]
    [InlineData(new double[] { 10, 10 }, ConsumptionRegularity.Insuficiente)]
    [InlineData(new double[] { 0, 0, 0 }, ConsumptionRegularity.Insuficiente)]
    [InlineData(new double[] { 5, -10, 2 }, ConsumptionRegularity.Insuficiente)]
    public void ClassifiesRegularityByCoefficientOfVariation(double[] quantities, ConsumptionRegularity expected)
    {
        var (variation, regularity) = AbcXyzService.Classify(quantities.Select(q => (decimal)q).ToArray());
        Assert.Equal(expected, regularity);
        Assert.Equal(expected == ConsumptionRegularity.Insuficiente, variation is null);
    }

    [Fact]
    public void BoundariesBelongToTheMoreRegularClass()
    {
        // Média 2 e desvio 1: CV exatamente 0,5.
        Assert.Equal(ConsumptionRegularity.Regular, AbcXyzService.Classify([1m, 2m, 3m]).Regularity);
        Assert.Equal(0.5m, AbcXyzService.Classify([1m, 2m, 3m]).Variation);
    }

    private static MonthOption M(int month, bool complete = true) => new(new(2026, month, 1), complete);

    [Fact]
    public void DefaultPeriodEndsOnLastCompleteMonthAndSpansAtMostTwelve()
    {
        var months = Enumerable.Range(1, 11).Select(m => M(m, m < 11)).Append(new(new(2027, 1, 1), true)).ToArray();
        Assert.Equal((new DateOnly(2026, 2, 1), new DateOnly(2027, 1, 1)), AbcXyzService.Period(months, null, null));
        var partial = new[] { M(1), M(2), M(3, false) };
        Assert.Equal((new DateOnly(2026, 1, 1), new DateOnly(2026, 2, 1)), AbcXyzService.Period(partial, null, null));
    }

    [Fact]
    public void ChosenPeriodIsNormalizedAndKeptInsideAvailableMonths()
    {
        var months = new[] { M(3), M(4), M(5, false) };
        Assert.Equal((new DateOnly(2026, 3, 1), new DateOnly(2026, 5, 1)),
            AbcXyzService.Period(months, new(2025, 6, 15), new(2026, 9, 1)));
        Assert.Equal((new DateOnly(2026, 4, 1), new DateOnly(2026, 4, 1)),
            AbcXyzService.Period(months, new(2026, 5, 1), new(2026, 4, 20)));
    }
}

public class AbcXyzTests(ConsumptionDatabase database) : IClassFixture<ConsumptionDatabase>
{
    [PostgresFact]
    public async Task ReportCombinesAbcRegularityAndLatestCriticality()
    {
        await database.ClearAsync();
        await using (var db = database.CreateDbContext())
        {
            var user = new ApplicationUser { UserName = "farm", Name = "Farmacêutica Teste" };
            db.Users.Add(user);
            Item New(string code) => new() { Code = code, Name = "Produto " + code, Unit = "UN", CreatedAt = DateTime.UtcNow };
            var a = New("A1"); var b = New("B1"); var c = New("C1");
            db.Items.AddRange(a, b, c);
            void Use(Item item, int year, int month, decimal quantity, bool complete = true) =>
                db.MonthlyConsumptions.Add(new() { Item = item, Year = year, Month = month, TotalQuantity = quantity, IsComplete = complete });
            Use(a, 2025, 12, 9999);
            foreach (var month in new[] { 1, 2, 3 }) Use(a, 2026, month, 10);
            Use(a, 2026, 4, 500, complete: false);
            Use(b, 2026, 1, 5);
            Use(b, 2026, 3, 50);
            Use(c, 2026, 2, 7);
            foreach (var month in new[] { 1, 2, 3 })
            {
                var reference = new DateOnly(2026, month, 1);
                db.MonthlyItemPrices.Add(new() { ProductCode = "A1", ReferenceMonth = reference, ReportMonth = reference, UnitPurchasePrice = 10 });
                db.MonthlyItemPrices.Add(new() { ProductCode = "B1", ReferenceMonth = reference, ReportMonth = reference, UnitPurchasePrice = 1 });
            }
            await db.SaveChangesAsync();
            db.ItemCriticalityChanges.AddRange(
                new() { ItemId = a.Id, Version = 1, Criticality = XyzCriticality.Y, ChangedByUserId = user.Id, ChangedAt = DateTimeOffset.UtcNow.AddDays(-1) },
                new() { ItemId = a.Id, Version = 2, PreviousCriticality = XyzCriticality.Y, Criticality = XyzCriticality.Z,
                    ChangedByUserId = user.Id, ChangedAt = DateTimeOffset.UtcNow, Reason = "Sem substituto" });
            await db.SaveChangesAsync();
        }

        var service = new AbcXyzService(database);
        var report = await service.ReadAsync(null, null, canEdit: true, default);

        Assert.Equal(new DateOnly(2026, 1, 1), report.From);
        Assert.Equal(new DateOnly(2026, 3, 1), report.To);
        Assert.Equal([4, 3, 2, 1], report.Months.Select(m => m.Month.Month));
        Assert.False(report.Months[0].Complete);
        Assert.Equal(355m, report.Total);
        Assert.True(report.CanEditCriticality);

        var a1 = report.Items.Single(i => i.Code == "A1");
        Assert.Equal(("A", 1, 300m), (a1.Class, a1.Rank, a1.Value));
        Assert.Equal((ConsumptionRegularity.Regular, 0m, 3), (a1.Regularity, a1.Variation, a1.MonthsWithConsumption));
        Assert.Equal((XyzCriticality.Z, 2), (a1.Criticality, a1.CriticalityVersion));
        Assert.NotNull(a1.ItemId);

        var b1 = report.Items.Single(i => i.Code == "B1");
        Assert.Equal(("B", ConsumptionRegularity.Irregular, 2), (b1.Class, b1.Regularity, b1.MonthsWithConsumption));
        Assert.Null(b1.Criticality);

        var c1 = report.Items.Single(i => i.Code == "C1");
        Assert.Null(c1.Class);
        Assert.Equal(1, c1.MonthsWithIssues);

        var withPartial = await service.ReadAsync(new(2026, 1, 1), new(2026, 4, 1), canEdit: false, default);
        Assert.Equal(new DateOnly(2026, 4, 1), withPartial.To);
        Assert.Equal(530m, withPartial.Items.Single(i => i.Code == "A1").Quantity);

        var history = await service.HistoryAsync(a1.ItemId!.Value, default);
        Assert.NotNull(history);
        Assert.Equal([2, 1], history.Select(h => h.Version));
        Assert.Equal(("Farmacêutica Teste", XyzCriticality.Y, XyzCriticality.Z, "Sem substituto"),
            (history[0].ChangedBy, history[0].Previous, history[0].Current, history[0].Reason));
    }

    [PostgresFact]
    public async Task EmptyDatabaseReturnsAnEmptyReport()
    {
        await database.ClearAsync();
        var report = await new AbcXyzService(database).ReadAsync(null, null, canEdit: false, default);
        Assert.Empty(report.Items);
        Assert.Empty(report.Months);
    }
}
