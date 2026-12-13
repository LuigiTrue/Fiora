using Fiora.Domain.Entities;

namespace Fiora.Models.Analytics;

public sealed record InventoryLocation(int Id, string Name);
public sealed record InventoryOptions(InventoryLocation[] Locations, ItemType[] Categories, DateOnly[] EndMonths)
{
    public DateOnly Latest => EndMonths[0];
}
public sealed record InventoryLine(string Code, string Name, ItemType Category, string Unit, decimal Quantity,
    decimal? Minimum, decimal? Maximum, decimal? UnitPrice)
{
    public XyzCriticality? Criticality { get; init; }
    public decimal? Value => Quantity == 0 ? 0 : Quantity * UnitPrice;
    public string Status => Quantity <= 0 ? "Ruptura" : Minimum > 0 && Quantity <= Minimum ? "Reposição"
        : Maximum > 0 && Quantity > Maximum ? "Acima do máximo" : Minimum > 0 ? "Saudável" : "Sem mínimo";
}
public sealed record InventoryMonth(DateOnly Month, DateTime? Capture, decimal? Stock, int Unpriced, int? Shortages,
    decimal? Receipts, decimal? Consumption, bool Partial, decimal? Turnover, decimal? Accuracy, int Counted);
public sealed record InventoryPanel(InventoryLine[] Lines, InventoryMonth[] Months, AbcDashboardResult? Abc,
    DateTimeOffset? Updated, bool Local);

