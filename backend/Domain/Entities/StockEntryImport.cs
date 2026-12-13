namespace Fiora.Domain.Entities;

public sealed class StockEntryImport
{
    public Guid Id { get; set; }
    public DateOnly ReferenceMonth { get; set; }
    public string SourceFileName { get; set; } = "";
    public DateTimeOffset ImportedAt { get; set; }
    public int EntryCount { get; set; }
}
