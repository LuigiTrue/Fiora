namespace Fiora.Domain.Entities;

/// <summary>
/// Posição de estoque consolidada (Soul MV, R_POS_EST) que a gestora gera no início do mês (Fase 5, P9).
/// Serve para conferir o espelho do mesmo dia e traz a hierarquia espécie → classe → subclasse.
/// Uma nova importação da mesma data substitui a anterior.
/// </summary>
public sealed class StockPositionImport
{
    public Guid Id { get; set; }
    public DateOnly PositionDate { get; set; }
    public string SourceFileName { get; set; } = string.Empty;
    public DateTime ImportedAt { get; set; }
    public string ImportedBy { get; set; } = string.Empty;
    public decimal Total { get; set; }
    public List<StockPositionLine> Lines { get; set; } = [];
}

/// <summary>Um produto em um estoque, como saiu no relatório. O código fica como texto, sem perder zeros.</summary>
public sealed class StockPositionLine
{
    public long Id { get; set; }
    public Guid ImportId { get; set; }
    public string Code { get; set; } = string.Empty;
    /// <summary>Produto do cadastro com o mesmo código; nulo quando o Fiora ainda não conhece o produto.</summary>
    public int? ItemId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string StockCode { get; set; } = string.Empty;
    public string Unit { get; set; } = string.Empty;
    public string Species { get; set; } = string.Empty;
    public string Class { get; set; } = string.Empty;
    public string Subclass { get; set; } = string.Empty;
    public decimal Minimum { get; set; }
    public decimal Maximum { get; set; }
    public decimal ReorderPoint { get; set; }
    public decimal Quantity { get; set; }
    public decimal AverageCost { get; set; }
    public decimal Value { get; set; }
}
