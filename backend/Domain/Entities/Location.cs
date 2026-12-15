namespace Fiora.Domain.Entities;

public class Location
{
    public const string WarehouseCode = "996";
    public const string CafCode = "999";

    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
    /// <summary>Papel no pedido de compras escolhido nas configurações. Vazio: vale o padrão de <c>PurchaseScope</c>.</summary>
    public PurchaseStockRole? PurchaseRole { get; set; }
    /// <summary>Tipo de carrinho, maleta ou kit com composição confirmada, quando o estoque é um deles.</summary>
    public int? KitTypeId { get; set; }

    public ICollection<StockBalance> StockBalances { get; set; } = new List<StockBalance>();
}
