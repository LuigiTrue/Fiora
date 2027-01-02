using Fiora.Services.Purchasing;
using Xunit;

namespace Fiora.Consumption.Tests;

public class SuggestionApprovalTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 15, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(3, 0, 10, SuggestionStatus.Aprovado)]
    [InlineData(3, 0, 1, SuggestionStatus.Aprovado)]
    [InlineData(2, 1, 49, SuggestionStatus.ProdutosPendentes)]
    [InlineData(0, 3, 48, SuggestionStatus.AguardandoSc)]
    [InlineData(2, 1, 1, SuggestionStatus.AguardandoSc)]
    [InlineData(0, 0, 500, SuggestionStatus.AguardandoSc)]
    public void StatusComesFromTheLinkedSolicitationsAndTheAge(int approved, int pending, int hours, SuggestionStatus expected) =>
        Assert.Equal(expected, SuggestionApproval.Status(approved, pending, Now.AddHours(-hours), Now));

    [Theory]
    [InlineData(null, null)]
    [InlineData("0", "0")]
    [InlineData("0.01", "0.1")]
    [InlineData("0.44", "0.4")]
    [InlineData("0.96", "1")]
    [InlineData("1.4", "1")]
    [InlineData("193.5", "194")]
    [InlineData("1730.49", "1730")]
    public void PrefilledQuantityIsTheOneShownOnScreen(string? suggested, string? expected)
    {
        static decimal? Read(string? text) => text == null ? null : decimal.Parse(text, System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(Read(expected), SuggestionApproval.Shown(Read(suggested)));
        Assert.Equal(Read(expected), SuggestionApproval.Quantity(Read(suggested), Read(suggested), null));
    }

    [Fact]
    public void AdjustedQuantityIsNeverRounded()
    {
        Assert.Equal(193.5m, SuggestionApproval.Quantity(193.5m, 193.5m, "Conferido"));
        Assert.Equal(200m, SuggestionApproval.Quantity(193.5m, 200m, null));
    }
}
