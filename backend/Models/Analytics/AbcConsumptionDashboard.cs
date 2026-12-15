using Fiora.Domain.Entities;

namespace Fiora.Models.Analytics;

public sealed record AbcMonthOption(DateOnly Month, bool Complete, bool HasAvailablePrice);
public enum AbcPriceSource { Unavailable, Financial, StockEntries, Manual }
public sealed record AbcPriceReceipt(DateOnly Date, string Invoice, string Supplier, string Unit, decimal Quantity, decimal UnitPrice);
/// <summary>Consumo de um produto na competência com o valor por embalagem já resolvido pela hierarquia de preços.</summary>
/// <param name="Price">Valor por embalagem; nulo quando nenhuma fonte até a competência traz valor.</param>
/// <param name="PriceMonth">Competência em que o valor foi definido; anterior a <paramref name="Month"/> quando herdado.</param>
public sealed record AbcMonthSource(string Code, string Name, ItemType Category, DateOnly Month,
    decimal Quantity, bool Complete, string ItemUnit, decimal? Price, DateOnly? PriceMonth)
{
    public AbcPriceSource Source { get; init; } = AbcPriceSource.Financial;
    public XyzCriticality? Criticality { get; init; }
    public decimal? MillilitersPerPackage { get; init; }
    public IReadOnlyList<AbcPriceReceipt> Receipts { get; init; } = [];
}
public sealed record AbcMonthDetail(DateOnly Month, decimal? Quantity, string? Unit, decimal? Price,
    DateOnly? PriceMonth, decimal? Value, string? Issue, AbcPriceSource PriceSource = AbcPriceSource.Unavailable)
{
    public decimal? SourcePrice { get; init; }
    public decimal? MillilitersPerPackage { get; init; }
    public IReadOnlyList<AbcPriceReceipt> Receipts { get; init; } = [];
}
public sealed record AbcProduct(string Code, string Name, IReadOnlyList<AbcMonthDetail> Months)
{
    public decimal? Value { get; } = Months.Any(m => m.Value.HasValue) ? Months.Sum(m => m.Value ?? 0) : null;
    public XyzCriticality? Criticality { get; init; }
    public string MatrixGroup => Class == null ? "Sem ABC" : Criticality == null ? "Sem XYZ" : $"{Class}{Criticality}";
    public decimal Quantity => Months.Sum(m => m.Quantity ?? 0);
    public bool HasIssues => Months.Any(m => m.Issue != null);
    public int? Rank { get; internal set; }
    public string? Class { get; internal set; }
    public decimal? Share { get; internal set; }
    public decimal? Cumulative { get; internal set; }
}
public sealed record AbcClassSummary(string Class, int Count, decimal Value, decimal? Share);
public sealed record AbcDashboardResult(IReadOnlyList<AbcProduct> Products, IReadOnlyList<AbcClassSummary> Classes,
    IReadOnlyList<DateOnly> EmptyMonths, decimal Total, bool Partial)
{
    public IReadOnlyDictionary<string, int> MatrixCounts => Products.GroupBy(p => p.MatrixGroup).ToDictionary(g => g.Key, g => g.Count());
}
