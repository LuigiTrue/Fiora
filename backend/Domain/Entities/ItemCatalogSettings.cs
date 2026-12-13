namespace Fiora.Domain.Entities;

public sealed class ItemCatalogSettings
{
    public int ItemId { get; set; }
    public int Version { get; set; }
    public bool LocationOnly { get; set; }
    public int? DefaultLocationId { get; set; }
    public decimal? MaximumStock { get; set; }
    public decimal? MillilitersPerPackage { get; set; }
}
