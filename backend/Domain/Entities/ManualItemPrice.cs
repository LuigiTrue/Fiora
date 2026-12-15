namespace Fiora.Domain.Entities;

/// <summary>
/// Valor unitário informado pela equipe para um produto em uma competência. Prevalece sobre o relatório
/// financeiro, as entradas e o valor herdado do mês anterior, e sobrevive a reimportações.
/// </summary>
public sealed class ManualItemPrice
{
    public int ItemId { get; set; }
    public Item Item { get; set; } = null!;
    public DateOnly Month { get; set; }
    public decimal UnitPrice { get; set; }
    public string UpdatedBy { get; set; } = string.Empty;
    public DateTime UpdatedAt { get; set; }
}
