namespace Fiora.Domain.Entities;

/// <summary>Preço mensal independente da existência de cadastro ou consumo.</summary>
public class MonthlyItemPrice
{
    public long Id { get; set; }
    public string ProductCode { get; set; } = "";
    public DateOnly ReferenceMonth { get; set; }
    public string? ReportUnit { get; set; }
    public DateOnly? ReportMonth { get; set; }
    public decimal? UnitPurchasePrice { get; set; }
}
