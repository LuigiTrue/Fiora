namespace Fiora.Domain.Entities;

/// <summary>
/// OC do Soul MV registrada no Fiora para um produto (Fase 5, P7). As entregas vêm das entradas importadas
/// (R_RESUMO_ENTRADA), conciliadas por produto, fornecedor e data; o prazo prometido é o informado pelo setor de compras.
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
