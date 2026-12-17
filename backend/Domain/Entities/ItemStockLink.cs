namespace Fiora.Domain.Entities;

/// <summary>
/// Estoque ao qual o produto está vinculado. Um produto pode ter vários. O estoque padrão
/// (<see cref="ItemCatalogSettings.DefaultLocationId"/>) é um deles e é o único que recebe o consumo diário,
/// porque o relatório de consumo não informa o estoque. Produto antigo, sem linhas aqui, tem só o padrão.
/// </summary>
public sealed class ItemStockLink
{
    public int ItemId { get; set; }
    public int LocationId { get; set; }
}
