using Fiora.Models.Analytics;

namespace Fiora.Services.Replenishment;

/// <summary>
/// Meses de consumo por setor usados no cálculo: os fechados entre os 12 anteriores ao mês corrente. <c>Months</c> conta
/// os importados; <c>RecentMonths</c>, os importados entre os 3 últimos; <c>PartialMonths</c>, os importados antes de
/// terminar (contam só até o dia da importação).
/// </summary>
public sealed record ConsumptionWindow(DateOnly? From, DateOnly? Through, int Months, int RecentMonths, int PartialMonths);

/// <summary>Mês fechado com consumo por setor importado e quantos dias o relatório cobre.</summary>
public sealed record CoveredMonth(DateOnly Month, int Days);

/// <summary>Consumo de um produto num setor e mês, como no R_SAI_SETOR_ESP_CONSO (com sinal: devoluções reduzem).</summary>
public sealed record SectorUse(string ProductCode, DateOnly Month, string SectorName, decimal Quantity);

/// <summary>Conversão do espelho para o produto (regra de exportação): uma unidade <c>SourceUnit</c> vale <c>Factor</c> do cadastro.</summary>
public sealed record UnitRule(string? SourceUnit, decimal Factor);

/// <summary>
/// Consumo diário atribuído a um estoque: média dos 12 meses e dos 3 últimos. Vale a maior delas (ou zero). Vazio quando
/// não há mês utilizável. <c>UnitMismatch</c>: algum mês com consumo veio numa unidade sem conversão para a do cadastro e
/// ficou fora da conta.
/// </summary>
public sealed record SiteRate(decimal? Annual, decimal? Recent, bool UnitMismatch)
{
    public static readonly SiteRate Unknown = new(null, null, false);
    public decimal? Daily => Annual is null && Recent is null ? null : Math.Max(0, Math.Max(Annual ?? 0, Recent ?? 0));
}

/// <summary>Consumo por setor atribuído aos estoques da farmácia (997 e 998). Ver docs/reposicao.md.</summary>
public static class ConsumptionRates
{
    public const int AnnualMonths = 12;
    public const int RecentMonths = 3;

    /// <summary>
    /// Meses fechados dos últimos 12 com consumo por setor. Mês importado antes de acabar conta só os dias anteriores ao
    /// da importação; importado no próprio dia 1, fica de fora. <paramref name="importedOn"/> é a data (Brasília) da
    /// última importação de cada mês.
    /// </summary>
    public static List<CoveredMonth> Cover(DateOnly today, IEnumerable<DateOnly> imported, IReadOnlyDictionary<DateOnly, DateOnly> importedOn)
    {
        var current = new DateOnly(today.Year, today.Month, 1);
        var from = current.AddMonths(-AnnualMonths);
        var months = new List<CoveredMonth>();
        foreach (var month in imported.Distinct().Where(m => m >= from && m < current).Order())
        {
            var end = month.AddMonths(1);
            var days = end.DayNumber - month.DayNumber;
            if (importedOn.TryGetValue(month, out var on) && on < end) days = Math.Min(days, on.DayNumber - month.DayNumber);
            if (days > 0) months.Add(new(month, days));
        }
        return months;
    }

    public static ConsumptionWindow Window(DateOnly today, IReadOnlyList<CoveredMonth> months)
    {
        if (months.Count == 0) return new(null, null, 0, 0, 0);
        var recent = RecentStart(today);
        return new(months[0].Month, months[^1].Month.AddMonths(1).AddDays(-1), months.Count, months.Count(m => m.Month >= recent),
            months.Count(m => m.Days < m.Month.AddMonths(1).DayNumber - m.Month.DayNumber));
    }

    /// <summary>
    /// Consumo diário de um produto em cada estoque. <paramref name="destination"/> diz para qual estoque vai o consumo de
    /// um setor (ou nulo); <paramref name="reportUnits"/> traz a unidade do relatório em cada mês.
    /// </summary>
    public static Dictionary<string, SiteRate> Rates(DateOnly today, IReadOnlyList<CoveredMonth> months, IEnumerable<SectorUse> uses,
        Func<string, string?> destination, IReadOnlyDictionary<DateOnly, string?> reportUnits, string itemUnit, UnitRule? rule,
        IEnumerable<string> sites)
    {
        var totals = new Dictionary<(string Site, DateOnly Month), decimal>();
        foreach (var use in uses)
            if (destination(use.SectorName) is { } site)
                totals[(site, use.Month)] = totals.GetValueOrDefault((site, use.Month)) + use.Quantity;
        // Mês com consumo atribuído numa unidade sem conversão fica fora da conta do produto.
        var valid = new List<(CoveredMonth Month, decimal Factor)>();
        var mismatch = false;
        foreach (var month in months)
        {
            var factor = Factor(reportUnits.GetValueOrDefault(month.Month), itemUnit, rule);
            if (factor is decimal f) valid.Add((month, f));
            else if (totals.Any(t => t.Key.Month == month.Month && t.Value != 0)) mismatch = true;
            else valid.Add((month, 1m));
        }
        var recentStart = RecentStart(today);
        return sites.ToDictionary(site => site, site =>
        {
            var annual = Average(valid, site, totals);
            var recent = Average(valid.Where(v => v.Month.Month >= recentStart).ToList(), site, totals);
            return new SiteRate(annual, recent, mismatch);
        });
    }

    /// <summary>
    /// Quantas unidades do cadastro vale uma unidade do relatório: 1 quando é a mesma ou o relatório não diz; o fator da
    /// regra quando o relatório vem na unidade de origem do espelho; nulo quando não há conversão.
    /// </summary>
    public static decimal? Factor(string? reportUnit, string itemUnit, UnitRule? rule)
    {
        if (string.IsNullOrWhiteSpace(reportUnit) || FamilyMatching.SameUnit(reportUnit, itemUnit)) return 1m;
        if (rule?.SourceUnit is { } source && FamilyMatching.SameUnit(reportUnit, source)) return rule.Factor;
        return null;
    }

    private static DateOnly RecentStart(DateOnly today) => new DateOnly(today.Year, today.Month, 1).AddMonths(-RecentMonths);

    private static decimal? Average(IReadOnlyList<(CoveredMonth Month, decimal Factor)> months, string site,
        Dictionary<(string Site, DateOnly Month), decimal> totals)
    {
        var days = months.Sum(m => m.Month.Days);
        if (days == 0) return null;
        return months.Sum(m => totals.GetValueOrDefault((site, m.Month.Month)) * m.Factor) / days;
    }
}
