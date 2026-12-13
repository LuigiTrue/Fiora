using Fiora.Domain.Entities;
using Fiora.Services.Implementatios;
using Xunit;

namespace Fiora.Consumption.Tests;

public class StockExportRuleTests
{
    [Fact]
    public void OneReportedLiterCanRepresentOneWholeContainer()
    {
        var rule = new StockExportRule { SourceUnit = "L", TargetUnit = "galão", Factor = 1, PriceFactor = 50 };
        rule.CheckSourceUnit(" l ", "0007");
        Assert.Equal(3m, rule.ConvertQuantity(3, "0007"));
        Assert.Throws<InvalidDataException>(() => rule.CheckSourceUnit("mL", "0007"));
    }

    [Fact]
    public void ConversionPreservesStockPrecision()
    {
        var rule = new StockExportRule { SourceUnit = "L", TargetUnit = "galão", Factor = .02m };
        Assert.Equal(3m, rule.ConvertQuantity(150, "0007"));
        Assert.Throws<InvalidDataException>(() => rule.ConvertQuantity(.001m, "0007"));
    }

    [Fact]
    public void MinimumIsOptionalAndMayApplyToOneSite()
    {
        var settings = new ExportSettings(0, null, null, 1, null, null);
        Assert.Null(settings.Validate());
        Assert.NotNull((settings with { MinimumLocationId = 3 }).Validate());
        Assert.Null((settings with { MinimumLocationId = 3, Minimum = 1.4m }).Validate());
        Assert.NotNull((settings with { Minimum = .0001m }).Validate());
        Assert.NotNull((settings with { PriceFactor = 50 }).Validate());
    }
}
