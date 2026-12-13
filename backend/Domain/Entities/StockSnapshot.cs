namespace Fiora.Domain.Entities;

/// <summary>
/// Saldo de um lote em um estoque no fim de um dia de importação do espelho (data de Brasília).
/// Uma nova importação no mesmo dia substitui a fotografia desse dia; dias anteriores são preservados.
/// </summary>
public sealed class StockSnapshot
{
    public DateOnly Day { get; set; }
    public int LocationId { get; set; }
    public int ItemId { get; set; }
    public string BatchNumber { get; set; } = string.Empty;
    public DateOnly Validity { get; set; }
    public decimal Quantity { get; set; }
    public string Unit { get; set; } = string.Empty;
    public DateTime CapturedAt { get; set; }
}
