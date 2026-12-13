namespace Fiora.Models.Analytics;

public sealed record StockTransferRow(
    int BalanceId, string Code, string Name, string Unit, string BatchNumber,
    DateOnly Expiry, string Source, string Destination, decimal Quantity);
