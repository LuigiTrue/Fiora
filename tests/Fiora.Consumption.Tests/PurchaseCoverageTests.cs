using Fiora.Domain.Entities;
using Fiora.Models.Purchasing;
using Fiora.Services.Purchasing;
using Xunit;

namespace Fiora.Consumption.Tests;

public class PurchaseCoverageRuleTests
{
    private static readonly DateOnly Reference = new(2026, 10, 1);

    [Fact]
    public void ProductAbsentFromAnImportedMirrorHasZeroStock()
    {
        var history = Enumerable.Range(1, 30).Select(i => new Observation(Reference.AddDays(-i), 2, Reference.AddDays(1 - i))).ToList();
        var unknown = PurchaseCalculator.Calculate(Reference, new(), new(), history, [], null, null, null, null);
        Assert.Null(unknown.Stock);
        Assert.Null(unknown.Suggested);
        var known = PurchaseCalculator.Calculate(Reference, new(), new(), history, [], null, null, null, null, stockKnown: true);
        Assert.Equal(0, known.Stock);
        Assert.Equal(60, known.Suggested);
        Assert.Equal(Reference.AddDays(1), known.Shortage);
    }

    [Fact]
    public void ProcessAlertsDoNotMarkTheBaseAsInsufficient()
    {
        // 210 dias de histórico permitem comparação retrospectiva; faltam OCs, embalagem, preço e prazo.
        var history = Enumerable.Range(1, 210).Select(i => new Observation(Reference.AddDays(-i), 2, Reference.AddDays(1 - i))).ToList();
        var m = PurchaseCalculator.Calculate(Reference, new(), new(), history,
            [new("997", "L", Reference.AddDays(90), 100, Reference, true)], null, null, null, null);
        Assert.False(m.Forecast.Limited);
        Assert.NotEmpty(m.Alerts);
        Assert.DoesNotContain(m.Alerts, a => a.Contains("transferências"));
        Assert.False(m.IncompleteData);
    }
}

public class PurchaseCoverageTests(ConsumptionDatabase database) : IClassFixture<ConsumptionDatabase>
{
    [PostgresFact]
    public async Task ImportedDaysWithoutRecordCountAsZeroAndGridMonthsAreComplete()
    {
        await database.ClearAsync();
        var reference = new DateOnly(2026, 6, 30);
        await using (var db = database.CreateDbContext())
        {
            Item New(string code) => new() { Code = code, Name = "Produto " + code, Unit = "UN", ItemType = ItemType.Material, CreatedAt = DateTime.UtcNow };
            var withStock = New("INT");
            var noStock = New("OUT");
            db.Items.AddRange(withStock, noStock);
            var location = new Location { Code = "997", Name = "Farmácia Central", PurchaseRole = PurchaseStockRole.Purchase };
            db.StockBalances.Add(new() { Item = withStock, Location = location, Quantity = 5, UpdatedAt = DateTime.UtcNow,
                Batch = new() { Item = withStock, BatchNumber = "L1", Validity = new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc), CreatedAt = DateTime.UtcNow } });
            for (var month = 1; month <= 6; month++)
            {
                var first = new DateOnly(2026, month, 1);
                db.ConsumptionImports.Add(new() { Id = Guid.NewGuid(), ReferenceMonth = first, SourceFileName = "diario.csv",
                    RecordedThrough = first.AddMonths(1).AddDays(-1), ImportedAt = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero) });
                foreach (var (item, price) in new[] { (withStock, 10m), (noStock, 1m) })
                {
                    db.DailyConsumptions.Add(new() { Item = item, Date = first.AddDays(9), Quantity = 30 });
                    if (month == 6) continue;
                    db.MonthlyConsumptions.Add(new() { Item = item, Year = 2026, Month = month, TotalQuantity = 30, IsComplete = true });
                    db.MonthlyItemPrices.Add(new() { ProductCode = item.Code, ReferenceMonth = first, ReportMonth = first, UnitPurchasePrice = price });
                }
            }
            await db.SaveChangesAsync();
        }

        var service = new PurchaseRequestService(database, TimeProvider.System);
        var request = new PurchaseRequest { Id = Guid.NewGuid(), Description = "Cobertura", Owner = "Compras", Reference = reference };
        await new PurchaseWorkflow(service, TimeProvider.System).CreateAndGenerateAsync(request);
        var view = await service.OpenAsync(request.Id);
        var stocked = view.Lines.Single(l => l.Code == "INT");
        var absent = view.Lines.Single(l => l.Code == "OUT");

        // Um registro mensal de 30 unidades vira cerca de 1 unidade por dia, não 30 por dia.
        Assert.InRange(stocked.Demand!.Value, 25, 35);
        Assert.False(stocked.Limited);
        Assert.Equal(5, stocked.Stock);
        Assert.Equal(0, absent.Stock);
        Assert.Equal(absent.Demand, absent.Suggested);
        Assert.Equal(reference.AddDays(1), absent.Shortage);

        var detail = await service.DetailAsync(request.Id, stocked.ItemId, view.Header.Version);
        Assert.Equal("A", detail.Abc);
        Assert.Equal("Curva calculada de 01/2026 a 05/2026", detail.AbcAnalysis);
        Assert.Equal(6, detail.History.Count);
        Assert.Equal("B", (await service.DetailAsync(request.Id, absent.ItemId, view.Header.Version)).Abc);

        foreach (var month in view.HistoryMonths)
        {
            var total = view.Consumption[(absent.ItemId, month)];
            Assert.Equal((30m, DateTime.DaysInMonth(month.Year, month.Month), false), (total.Total, total.Days, total.Partial));
        }
    }
}
