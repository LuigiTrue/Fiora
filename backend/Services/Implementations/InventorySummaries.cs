using Fiora.Models.Analytics;

namespace Fiora.Services.Implementatios;

public static class InventorySummaries
{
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
}
