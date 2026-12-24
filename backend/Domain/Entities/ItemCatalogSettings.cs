namespace Fiora.Domain.Entities;

public sealed class ItemCatalogSettings
{
    public int ItemId { get; set; }
    public int Version { get; set; }
    public bool LocationOnly { get; set; }
    public int? DefaultLocationId { get; set; }
    public decimal? MaximumStock { get; set; }
    public decimal? MillilitersPerPackage { get; set; }
    /// <summary>Forma de reposição, escolhida em Configurações. Ainda sem efeito em Críticos: todo produto segue a regra automática.</summary>
    public RestockMode Restock { get; set; }
}
