namespace Fiora.Domain.Entities;

/// <summary>
/// Tipo de carrinho, maleta ou kit com composição padrão confirmada (P3b). Os estoques do tipo ficam fora do saldo
/// do pedido, mas o estoque central precisa cobrir a troca dos lotes que vencem e uma recomposição.
/// </summary>
public class KitType
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public DateTimeOffset ConfirmedAt { get; set; }
    public string ConfirmedBy { get; set; } = string.Empty;
    public List<KitComponent> Components { get; set; } = [];
    public List<Location> Locations { get; set; } = [];
}

/// <summary>Quantidade de um produto em cada carrinho, maleta ou kit do tipo.</summary>
public class KitComponent
{
    public int KitTypeId { get; set; }
    public int ItemId { get; set; }
    public decimal Quantity { get; set; }
}
