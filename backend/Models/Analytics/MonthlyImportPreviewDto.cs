namespace Fiora.Models.Analytics;

public sealed record MonthlyImportProductDto(string ProductCode, string Description,
    decimal? TotalQuantity = null, decimal? AverageDailyConsumption = null,
    decimal? UnitPurchasePrice = null, bool WillCreateItem = false, string? ReportUnit = null, DateOnly? ReportMonth = null);

public sealed record MonthlyImportPreviewDto
{
    public Guid ValidationId { get; init; }
    public DateOnly ReferenceMonth { get; init; }
    public string SourceFileName { get; init; } = "";
    public DateTimeOffset ExpiresAt { get; init; }
    public IReadOnlyList<MonthlyImportProductDto> Products { get; init; } = [];
    public IReadOnlyList<ConsumptionImportIssueDto> Issues { get; init; } = [];
    public int? EntryCount { get; init; }
    /// <summary>Produtos do arquivo fora do acesso de quem importa. Entram na gravação e não aparecem na lista.</summary>
    public int HiddenProducts { get; init; }
    public bool CanConfirm { get; init; }
}
