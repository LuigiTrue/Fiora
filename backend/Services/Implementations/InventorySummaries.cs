using Fiora.Models;
using Fiora.Models.Analytics;

namespace Fiora.Services.Implementatios;

public static class InventorySummaries
{
    public sealed record CategoryShare(string Name, decimal Value, decimal Share);
    public static CategoryShare[] Categories(InventoryPanel panel)
    {
        var groups = panel.Lines.GroupBy(l => l.Category)
            .Select(g => (Name: ItemTypeLabels.GetLabel(g.Key), Value: g.Sum(l => l.Value ?? 0)))
            .Where(g => g.Value > 0).OrderByDescending(g => g.Value).ThenBy(g => g.Name).ToList();
        var total = groups.Sum(g => g.Value);
        if (groups.Count > 5) groups = [.. groups.Take(4), ("Demais categorias", groups.Skip(4).Sum(g => g.Value))];
        return groups.Select(g => new CategoryShare(g.Name, g.Value, g.Value / total * 100)).ToArray();
    }

    public static decimal? Change(decimal?[] series, bool comparable) =>
        comparable && series.Length >= 2 && series[^2] > 0 ? 100 * (series[^1] - series[^2]) / series[^2] : null;

    public static decimal? StockChange(InventoryMonth[] months) =>
        Change(months.Select(m => m.Stock).ToArray(), months.TakeLast(2).All(m => m.Unpriced == 0));

    public static IReadOnlyDictionary<string, Dictionary<string, int>> Availability(InventoryPanel panel) =>
        panel.Lines.GroupBy(l => l.Criticality).OrderByDescending(g => g.Key)
            .ToDictionary(g => g.Key?.ToString() ?? "Sem XYZ", g => g.GroupBy(l => l.Status).ToDictionary(s => s.Key, s => s.Count()));

    public static DateOnly? InitialAbcMonth(IReadOnlyList<AbcMonthOption> months) =>
        (months.FirstOrDefault(m => m.Complete && m.HasAvailablePrice) ?? months.FirstOrDefault(m => m.Complete)
            ?? months.FirstOrDefault())?.Month;

    public static decimal? PriorYear(ConsumptionItemHistory item, DateOnly month)
    {
        MonthlyConsumptionDto? At(DateOnly d) => item.Months.FirstOrDefault(m => m.Month == d.Month && m.Year == d.Year);
        return At(month)?.IsComplete == true && At(month.AddYears(-1)) is { IsComplete: true } prior ? prior.TotalQuantity : null;
    }
}
