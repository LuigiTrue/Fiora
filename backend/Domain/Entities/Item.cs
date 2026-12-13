namespace Fiora.Domain.Entities;

public class Item
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Unit { get; set; } = string.Empty;
    public ItemType ItemType { get; set; } = ItemType.CommonMedication;
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }

    public ItemCatalogSettings? CatalogSettings { get; set; }

    public ICollection<ItemCriticalityChange> CriticalityChanges { get; set; } = new List<ItemCriticalityChange>();
    public ICollection<Batch> Batches { get; set; } = new List<Batch>();
    public ICollection<StockBalance> StockBalances { get; set; } = new List<StockBalance>();
    public ICollection<DailyConsumption> DailyConsumptions { get; set; } = new List<DailyConsumption>();
    public ICollection<MonthlyConsumption> MonthlyConsumptions { get; set; } = new List<MonthlyConsumption>();
    public ICollection<AbcClassificationResult> AbcClassificationResults { get; set; } = new List<AbcClassificationResult>();
}
