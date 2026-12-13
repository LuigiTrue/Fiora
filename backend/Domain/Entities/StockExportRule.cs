namespace Fiora.Domain.Entities;

public sealed class StockExportRule
{
    public int ItemId { get; set; }
    public bool? DirectTo997 { get; set; }
    public int Version { get; set; }
    public string? SourceUnit { get; set; }
    public string? TargetUnit { get; set; }
    public decimal Factor { get; set; } = 1m;
    public decimal PriceFactor { get; set; } = 1m;
    public int? MinimumLocationId { get; set; }
    public decimal? Minimum { get; set; }

    public void CheckSourceUnit(string unit, string code)
    {
        if (SourceUnit != null && !string.Equals(SourceUnit, unit.Trim(), StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"O produto {code} veio em {unit}, mas a regra espera {SourceUnit}. Revise a configuração.");
    }

    public decimal ConvertQuantity(decimal quantity, string code)
    {
        if (SourceUnit == null) return quantity;
        if (Math.Abs(quantity) >= 1_000_000_000_000_000m / Factor)
            throw new InvalidDataException($"A conversão de {code} excede o limite do saldo. Revise o fator.");
        var value = quantity * Factor;
        if (decimal.Round(value, 3) != value)
            throw new InvalidDataException($"A conversão de {code} excede a precisão do saldo. Revise o fator.");
        return value;
    }
}
