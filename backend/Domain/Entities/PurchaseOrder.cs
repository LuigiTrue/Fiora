namespace Fiora.Domain.Entities;

/// <summary>
/// OC do Soul MV registrada no Fiora até dezembro de 2026. O registro saiu do sistema: o trânsito e as entregas vêm das SCs. A
/// tabela e as linhas gravadas ficam no banco, sem uso nas telas nem nos cálculos.
/// </summary>
public class PurchaseOrder
{
    public int Id { get; set; }
    public string Number { get; set; } = "";
    public int ItemId { get; set; }
    /// <summary>Pedido aprovado de origem. Vazio na OC emergencial ou registrada fora de um pedido.</summary>
    public Guid? RequestId { get; set; }
    public string Supplier { get; set; } = "";
    public decimal Quantity { get; set; }
    public DateOnly IssuedOn { get; set; }
    public DateOnly PromisedOn { get; set; }
    public bool Emergency { get; set; }
    public string? EmergencyReason { get; set; }
    public string? Note { get; set; }
    public string CreatedBy { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? CancelledAt { get; set; }
}
