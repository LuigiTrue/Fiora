using Fiora.Domain.Entities;

namespace Fiora.Models;

public sealed class ItemCatalogForm
{
    public int Id { get; set; }
    public int Version { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Unit { get; set; } = "";
    public ItemType ItemType { get; set; }
    public int? DefaultLocationId { get; set; }
    public decimal? MaximumStock { get; set; }
    public decimal? MillilitersPerPackage { get; set; }
}

public sealed record CatalogLocation(int Id, string Code, string Name, bool Active, int Assigned);
public sealed record CatalogMatch(int Id, string Code, string Name);
