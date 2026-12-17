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
    /// <summary>
    /// Produto pedido pelo setor dono deste estoque: fica fora do cálculo do pedido de compras e vai para a aba
    /// Pedidos dos setores. Vale só em estoque incluído no pedido. Vazio: ninguém marcou, e vale a escolha antiga da
    /// aba "Quem pede" quando este é o estoque daquele setor (<c>PurchaseScope.LegacySectorCodes</c>).
    /// </summary>
    public bool? SectorOrder { get; set; }
}
