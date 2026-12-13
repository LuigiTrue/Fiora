namespace Fiora.Models.Analytics;

public sealed record ConsumptionMonth(DateOnly Month, int ItemCount, int PricedItems, int PartialItems, decimal? KnownValue);

public sealed class ConsumptionItemRow
{
    public int ItemId { get; init; }
    public string Code { get; init; } = "";
    public string Name { get; init; } = "";
    public string Unit { get; init; } = "";
    public decimal Quantity { get; init; }
    public decimal? Average { get; init; }
    public int Days { get; init; }
    public bool Complete { get; init; }
    public decimal? Price { get; init; }
    public decimal? PreviousQuantity { get; init; }
    public decimal? Value => Quantity * Price;
    public IEnumerable<string> Signals()
    {
        if (!Complete) yield return "Competência parcial";
        if (Price is null) yield return "Preço indisponível";
        if (Variation > 0) yield return "Aumento";
        if (Variation < 0) yield return "Redução";
    }
    public decimal? Variation => PreviousQuantity is > 0m ? (Quantity - PreviousQuantity.Value) / PreviousQuantity.Value * 100m : null;
}

public enum ConsumptionRowFilter { All, Signals, MissingPrice, Partial, Increase, Decrease }

public sealed record ConsumptionOverview(DateOnly Month,
    IReadOnlyList<ConsumptionMonth> History, PagedResultDto<ConsumptionItemRow> Rows);

public sealed record ConsumptionDay(DateOnly Date, decimal? Quantity, decimal? Average7, decimal? Average30);

public sealed record ConsumptionItemHistory(ConsumptionItemRow Item, DateOnly Through,
    IReadOnlyList<ConsumptionDay> Days, IReadOnlyList<MonthlyConsumptionDto> Months);
