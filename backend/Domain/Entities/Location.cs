namespace Fiora.Domain.Entities;

public class Location
{
    public const string WarehouseCode = "996";
    public const string CafCode = "999";

    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;

    public ICollection<StockBalance> StockBalances { get; set; } = new List<StockBalance>();
}
