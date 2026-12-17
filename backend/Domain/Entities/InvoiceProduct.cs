namespace Fiora.Domain.Entities;

/// <summary>
/// Produto que chegou numa nota fiscal, registrado à mão no card da NF (aba Registro de Produtos).
/// Alimenta o acompanhamento de chegadas do pedido de compras. A OC é o número do Soul MV, opcional,
/// e se liga à OC registrada no Fiora pelo número e pelo produto.
/// </summary>
public sealed class InvoiceProduct
{
    public int Id { get; set; }
    public int DanfeId { get; set; }
    public int ItemId { get; set; }
    public decimal Quantity { get; set; }
    public DateOnly ReceivedOn { get; set; }
    public string? OrderNumber { get; set; }
    public string CreatedBy { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
}
