namespace Fiora.Models.Analytics;

public sealed record ConsumptionImportProgressDto(string Message);

/// <summary>Linha de preço do Soul MV. Setor/espécie são somente contexto da leitura.</summary>
public sealed record SectorConsumptionRecordDto
{
    public string? ReportUnit { get; init; }
    public DateOnly? ReportMonth { get; init; }
    public long RowNumber { get; init; }
    public string SectorCode { get; init; } = "";
    public string SectorName { get; init; } = "";
    public string SpeciesCode { get; init; } = "";
    public string SpeciesDescription { get; init; } = "";
    public string ProductCode { get; init; } = "";
    public string Description { get; init; } = "";
    public decimal? UnitValue { get; init; }
    // Utilizados somente quando o produto possui preços positivos distintos.
    public decimal? MovementQuantity { get; init; }
    public decimal? MovementTotalValue { get; init; }
}

/// <summary>Preço positivo único ou custo ponderado setorial para a competência selecionada no card.</summary>
public sealed record MonthlyProductFinancialDto
{
    public string? ReportUnit { get; init; }
    public DateOnly? ReportMonth { get; init; }
    public string ProductCode { get; init; } = "";
    public string Description { get; init; } = "";
    public decimal? UnitPurchasePrice { get; init; }
    public int SectorCount { get; init; }
}

public sealed record SectorConsumptionReportDto
{
    public string SourceFileName { get; init; } = "";
    public IReadOnlyList<SectorConsumptionRecordDto> Records { get; init; } = [];
    public IReadOnlyList<MonthlyProductFinancialDto> Products { get; init; } = [];
    public int SectorCount { get; init; }
    public IReadOnlyList<ConsumptionImportIssueDto> Issues { get; init; } = [];
}

