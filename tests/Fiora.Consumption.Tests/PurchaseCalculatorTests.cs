using Fiora.Models.Purchasing;
using Fiora.Services.Purchasing;
using Xunit;

namespace Fiora.Consumption.Tests;

public class PurchaseCalculatorTests
{
    private static readonly DateOnly Reference = new(2026, 10, 1);
    private static List<Observation> History(int days, decimal rate) => Enumerable.Range(1, days)
        .Select(i => new Observation(Reference.AddDays(-i), rate, Reference.AddDays(1-i))).ToList();

    [Theory]
    [InlineData(60, 0)]
    [InlineData(61, 0)]
    [InlineData(40, 20)]
    public void ThirtyDayShortfallUsesAvailableStockWithoutIndividualApproval(int stock, int suggestion)
    {
        var m = PurchaseCalculator.Calculate(Reference, new(), new(), History(30, 2),
            [new("996", "L", Reference.AddDays(40), stock, Reference, true)], null, null, null, null);
        Assert.Equal(60, m.Demand);
        Assert.Equal(suggestion, m.Suggested);
        Assert.Null(m.Incoming);
        Assert.True(m.IncompleteData);
    }

    [Fact]
    public void LateEligibleDeliveryStillLeavesNeedBeforeArrival()
    {
        var evidence = new BuyerEvidence { OrdersChecked = true,
            Receipts = [new() { Number = "OC", Ordered = 70, Received = 10, Due = Reference.AddDays(10) }] };
        var m = PurchaseCalculator.Calculate(Reference, new(), evidence, History(30, 2),
            [new("996", "L", Reference.AddDays(40), 10, Reference, true)], null, null, null, null);
        Assert.Equal(60, m.Incoming);
        Assert.Equal(8, m.Suggested);
    }

    [Fact]
    public void ImmediateReplenishmentIsAvailableFromFirstProjectedDay()
    {
        var policy = new Coverage { Manual = false, Review = 15, Lead = 0 };
        var evidence = new BuyerEvidence { Pack = 1, FinalUse = true, OrdersChecked = true,
            StockChecked = true, ReplaceStock = true };
        var m = PurchaseCalculator.Calculate(Reference, policy, evidence, History(30, 2), [],
            null, null, null, null);

        Assert.Equal(15, m.Policy.Horizon);
        Assert.Equal(30, m.Suggested);
        Assert.Equal(28, m.Projection[0].Simulated);
        Assert.Equal(0, m.Projection[0].SimulatedUnmet);
    }

    [Fact]
    public void CoverageValidationExplainsTheActualInvalidParameter()
    {
        Assert.Contains("prazo de reposição", new Coverage { Manual = false }.ValidationError());
        Assert.Contains("soma", new Coverage { Manual = false, Review = 365, Lead = 1 }.ValidationError());
        Assert.Null(new Coverage { Manual = true, Lead = null }.ValidationError());
        Assert.Null(new Coverage { Manual = false, Lead = 0 }.ValidationError());
        Assert.Contains("defasagem", new Coverage { Lag = 91 }.ValidationError());
    }

    [Fact]
    public void RepeatingDailyRateDoesNotRoundAnExactPackageUpTwice()
    {
        var days = History(30,0);
        days[0] = days[0] with { Quantity = 5 };
        var m = PurchaseCalculator.Calculate(Reference,new Coverage { Days = 6 },new BuyerEvidence
            { Pack = 1, FinalUse = true, StockChecked = true, ReplaceStock = true, OrdersChecked = true },
            days,[],null,null,null,null);
        Assert.Equal(1,m.Demand);
        Assert.Equal(1,m.Packs);
    }

    [Fact]
    public void UntrackedLotNeverExpiresWhileExpiringLotsReturnToTheNeed()
    {
        var policy = new Coverage { Days = 30, Lead = 0, Safety = 0 };
        var evidence = new BuyerEvidence { FinalUse = true, OrdersChecked = true, StockChecked = true };
        var noExpiry = DateOnly.FromDateTime(Fiora.Domain.Entities.Batch.NoExpiry);
        var untracked = PurchaseCalculator.Calculate(Reference, policy, evidence, History(240, 2),
            [new("996", Fiora.Domain.Entities.Batch.Untracked, noExpiry, 40, Reference, true)], null, null, null, null);
        Assert.Equal(0, untracked.Expired);
        Assert.Equal(20, untracked.Net);
        // O mesmo saldo com validade no 5º dia: 32 vencem antes do uso e voltam para a necessidade.
        var dated = PurchaseCalculator.Calculate(Reference, policy, evidence, History(240, 2),
            [new("996", "L1", Reference.AddDays(4), 40, Reference, true)], null, null, null, null);
        Assert.Equal(32, dated.Expired);
        Assert.Equal(52, dated.Net);
    }

    [Fact]
    public void UsesComparableWindowsFefoRemainingReceiptsAndOneSafetyAllowance()
    {
        var policy = new Coverage { Days = 45, Review = 15, Lead = 7, Percent = true, Safety = 20 };
        var evidence = new BuyerEvidence { Pack = 10, Minimum = 12, FinalUse = true, OrdersChecked = true, StockChecked = true,
            Receipts = [new() { Number = "P", Ordered = 12, Received = 4, Due = Reference.AddDays(8) },
                new() { Number = "V", Ordered = 70, Due = Reference.AddDays(-1) }, new() { Number = "S", Ordered = 40 }] };
        var m = PurchaseCalculator.Calculate(Reference, policy, evidence, History(240, 2),
            [new("996","L1", Reference.AddDays(2),14,Reference,true)], 1.25m, new(2026,10,1), "B","Z");
        Assert.Equal(30,m.Forecast.Window);
        Assert.All(m.Forecast.Scores, s => { Assert.Equal(0,s.Mae); Assert.Equal(7,s.Trials); });
        Assert.Equal(90,m.Demand);
        Assert.Equal(18,m.Reserve);
        Assert.Equal(108,m.Target);
        Assert.Equal(10,m.Expired);
        Assert.Equal(8,m.Incoming);
        Assert.Equal(96,m.Net);
        Assert.Equal(10,m.Packs);
        Assert.Equal(100,m.Suggested);
        Assert.Equal(125,m.Suggested * m.Price);
        Assert.Equal(Reference.AddDays(3),m.Shortage);
        Assert.Equal(2,m.Projection[2].SimulatedUnmet);
        Assert.Equal(0,m.Projection[6].SimulatedUnmet);
        Assert.Equal(0,m.Fortnights.Cv);
        Assert.Equal(5,m.CoverageVariation!.Valid);
        Assert.Contains(m.Alerts,a => a.Contains("antes da chegada"));
    }

    [Fact]
    public void CensoredDaysGapsAndLateImportsAreNotImplicitZeros()
    {
        var days = History(90,0);
        days.RemoveAt(5);
        days[0] = days[0] with { Quantity = 200, Available = Reference.AddDays(1) };
        days[1] = days[1] with { Quantity = 20 };
        var m = PurchaseCalculator.Calculate(Reference, new Coverage { Manual = false, Review = 7, Lead = 3 },
            new BuyerEvidence { StockoutFrom = Reference.AddDays(-2), StockoutTo = Reference.AddDays(-2) },
            days, [], null,null,null,"Z");
        Assert.Equal(10,m.Policy.Horizon);
        Assert.Contains("87 dias",m.Forecast.Reason);
        Assert.Equal(0,m.Forecast.Rate);
        Assert.Equal(5,m.Fortnights.Valid);
        Assert.Equal(0,m.Fortnights.Positive);
        Assert.Null(m.Fortnights.Cv);
        Assert.Empty(m.Projection);
        Assert.Null(m.Stock);
        Assert.Null(m.Price);
        Assert.Null(m.Incoming);
        Assert.Null(m.Suggested);
        Assert.Contains(m.Alerts,a => a.Contains("Conversão"));
    }

    [Fact]
    public void HistoricalOriginsCannotTrainOnBackfilledOrCensoredReports()
    {
        var days = History(210,2).Select(d => d with { Available = Reference }).ToList();
        var m = PurchaseCalculator.Calculate(Reference,new(),new(),days,[],null,null,null,null);
        Assert.All(m.Forecast.Scores,s => Assert.Equal(0,s.Trials));
        Assert.True(m.Forecast.Limited);
        Assert.Equal(30,m.Forecast.Window);
        Assert.Equal(2,m.Forecast.Rate);
    }

    [Fact]
    public void SampleVariationUsesNonOverlappingCompletePeriodsAndShowsZeroPeriods()
    {
        var days = History(30,0).Select(d => d.Date > Reference.AddDays(-16) ? d with { Quantity = 2 } : d).ToList();
        var m = PurchaseCalculator.Calculate(Reference,new Coverage { Safety = 2 },new BuyerEvidence
            { Minimum = 8, ReplaceStock = true, StockChecked = true, OrdersChecked = true, FinalUse = true },days,[],null,null,null,null);
        Assert.Equal(2,m.Fortnights.Valid);
        Assert.Equal(1,m.Fortnights.Positive);
        Assert.Equal(15,m.Fortnights.Mean);
        Assert.InRange(m.Fortnights.Cv!.Value,141.42m,141.43m);
        Assert.Equal(38,m.Net);
        Assert.Null(m.Packs);
        Assert.Equal(38,m.Suggested);
    }
}
