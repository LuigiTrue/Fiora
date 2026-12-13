namespace Fiora.Domain.Entities;

public class FinancialImportRecord
{
    public Guid Id { get; set; }
    public DateOnly ReferenceMonth { get; set; }
    public string SourceFileName { get; set; } = "";
    public DateTimeOffset ImportedAt { get; set; }
}
