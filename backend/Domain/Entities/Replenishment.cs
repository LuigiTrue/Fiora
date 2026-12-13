namespace Fiora.Domain.Entities;

public static class SupplyLocations
{
    public const string Hub = "1059";
    public static bool Includes(string? code) => code is "997" or "998" or Hub;
}

public sealed class LocationStockCheck
{
    public Guid Id { get; set; }
    public string StockCode { get; set; } = "";
    public int ItemId { get; set; }
    public DateOnly Day { get; set; }
    public decimal Book { get; set; }
    public decimal Counted { get; set; }
    public string Unit { get; set; } = "";
    public string Actor { get; set; } = "";
}
