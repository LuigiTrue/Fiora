namespace Fiora.Models.Analytics;

public sealed record StockExpiryRisk(DateOnly HistoryStart, DateOnly AsOf, IReadOnlyList<StockExpiryRiskLot> Lots, int SharedLots = 0);

public sealed record StockExpiryRiskLot(string Code, string Name, string Unit, string BatchNumber, DateOnly Expiry,
    decimal Stock, int RecordedDays, decimal? NetConsumption, decimal? ProjectedUse, decimal QuantityAtRisk)
{
    public decimal? MillilitersPerPackage { get; init; }
}

public sealed record ValuedRiskLot(StockExpiryRiskLot Lot, decimal? UnitPrice)
{
    public decimal? Value => Lot.QuantityAtRisk * UnitPrice;
}

public sealed record ExpiryBand(string Label, ValuedRiskLot[] Lots)
{
    public int Unpriced => Lots.Count(l => l.Value == null);
    public decimal? Value => Lots.Length > 0 && Lots.Length == Unpriced ? null : Lots.Sum(l => l.Value ?? 0m);
}

public sealed record ExpiryHorizon(DateOnly AsOf, DateTime? Updated, IReadOnlyList<ValuedRiskLot> Lots, int SharedLots = 0)
{
    public ExpiryBand[] Bands() => [Band("0–30", 0, 30), Band("31–60", 31, 60), Band("61–90", 61, 90)];
    private ExpiryBand Band(string label, int first, int last) => new(label,
        Lots.Where(l => l.Lot.Expiry >= AsOf.AddDays(first) && l.Lot.Expiry <= AsOf.AddDays(last)).ToArray());
}
