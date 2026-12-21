namespace Fiora.Domain.Entities;

/// <summary>
/// Produto que chegou numa nota fiscal, registrado à mão no card da NF (aba Registro de Produtos).
/// É uma das fontes do recebido das SCs. <see cref="OrderNumber"/> guarda o número da SC, opcional, que se liga à SC lida pelo
/// Fiora pelo número e pelo produto; registros antigos podem ter o número de uma OC.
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
