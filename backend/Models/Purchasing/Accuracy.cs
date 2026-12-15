namespace Fiora.Models.Purchasing;

/// <summary>Um ensaio: previsão para os 30 dias depois da origem, pelo Fiora e pela regra da planilha, e o consumo realizado.</summary>
public sealed record Trial(int ItemId, DateOnly Origin, decimal Actual, decimal Fiora, decimal Sheet);
public sealed record AccuracyRow(string Group, int Items, int Trials, decimal Actual, decimal? FioraWape, decimal? FioraBias,
    decimal? SheetWape, decimal? SheetBias, int FioraBetter);

/// <summary>
/// P8: avaliação retrospectiva da previsão. Em cada origem, o Fiora escolhe a janela de 30, 60 ou 90 dias pelo menor erro
/// absoluto médio dos ensaios anteriores, como no pedido (<c>PurchaseCalculator.SelectForecast</c>, com defasagem de 1 dia).
/// A planilha usa o maior mês dos 3 meses completos anteriores. Erros são ponderados pelo preço (WAPE e viés em R$).
/// </summary>
public static class Accuracy
{
    public const int Horizon = 30, Step = 15, MaxOrigins = 12, Lag = 1;
    private static readonly int[] Windows = [30, 60, 90];

    /// <summary>Série diária de um produto sobre um calendário comum de dias cobertos pelas importações.</summary>
    public sealed class Series
    {
        private readonly decimal[] sums;
        private readonly int[] gaps;
        public DateOnly First { get; }
        public DateOnly Last { get; }

        public Series(DateOnly first, DateOnly last, ISet<DateOnly> covered, IReadOnlyDictionary<DateOnly, decimal> quantities)
        {
            First = first;
            Last = last;
            var length = last.DayNumber - first.DayNumber + 1;
            sums = new decimal[length + 1];
            gaps = new int[length + 1];
            for (var i = 0; i < length; i++)
            {
                var day = first.AddDays(i);
                var ok = covered.Contains(day);
                sums[i + 1] = sums[i] + (ok ? quantities.GetValueOrDefault(day) : 0);
                gaps[i + 1] = gaps[i] + (ok ? 0 : 1);
            }
        }

        /// <summary>Soma dos <paramref name="length"/> dias que terminam em <paramref name="end"/>; nula se algum dia não estiver coberto.</summary>
        public decimal? Total(DateOnly end, int length)
        {
            var hi = end.DayNumber - First.DayNumber + 1;
            var lo = hi - length;
            if (lo < 0 || hi >= sums.Length || length <= 0) return null;
            return gaps[hi] - gaps[lo] > 0 ? null : sums[hi] - sums[lo];
        }
    }

    /// <summary>Origens a cada 15 dias, da mais recente com 30 dias realizados para trás, com 90 dias de treino completos.</summary>
    public static List<DateOnly> Origins(DateOnly first, DateOnly last)
    {
        var list = new List<DateOnly>();
        for (var o = last.AddDays(-Horizon); list.Count < MaxOrigins && o.AddDays(-Lag - 89) >= first; o = o.AddDays(-Step)) list.Add(o);
        list.Reverse();
        return list;
    }

    /// <summary>Previsão do Fiora para os 30 dias depois de <paramref name="origin"/>, com os dados disponíveis até a origem.</summary>
    public static decimal? Fiora(Series s, DateOnly origin)
    {
        var cutoff = origin.AddDays(-Lag);
        var errors = Windows.ToDictionary(w => w, _ => new List<decimal>());
        for (var t = origin.AddDays(-Step); t.AddDays(-Lag - 89) >= s.First; t = t.AddDays(-Step))
        {
            var end = t.AddDays(Horizon);
            if (end > cutoff || s.Total(end, Horizon) is not decimal observed) continue;
            var train = Windows.Select(w => s.Total(t.AddDays(-Lag), w)).ToArray();
            if (train.Any(x => x == null)) continue;
            for (var i = 0; i < Windows.Length; i++) errors[Windows[i]].Add(Math.Max(0, train[i]!.Value) * Horizon / Windows[i] - observed);
        }
        var scores = Windows.Select(w => (Days: w, Errors: errors[w], Current: s.Total(cutoff, w))).ToList();
        var best = scores.Where(x => x.Current.HasValue && x.Errors.Count > 0)
            .OrderBy(x => x.Errors.Average(Math.Abs)).ThenBy(x => x.Errors.Count(e => e < 0)).ThenBy(x => x.Days).FirstOrDefault();
        if (best.Current is null) best = scores.FirstOrDefault(x => x.Current.HasValue);
        return best.Current is decimal total ? Math.Max(0, total) / best.Days * Horizon : null;
    }

    /// <summary>Regra da planilha: maior consumo mensal entre os 3 meses completos antes do mês da origem.</summary>
    public static decimal? Sheet(Series s, DateOnly origin)
    {
        var month = new DateOnly(origin.Year, origin.Month, 1);
        decimal? largest = null;
        for (var k = 1; k <= 3; k++)
        {
            var start = month.AddMonths(-k);
            var total = s.Total(start.AddMonths(1).AddDays(-1), DateTime.DaysInMonth(start.Year, start.Month));
            if (total is not decimal t) return null;
            largest = Math.Max(largest ?? 0, Math.Max(0, t));
        }
        return largest;
    }

    public static IEnumerable<Trial> Trials(int item, Series s, IEnumerable<DateOnly> origins)
    {
        foreach (var o in origins)
            if (s.Total(o.AddDays(Horizon), Horizon) is decimal actual && Fiora(s, o) is decimal f && Sheet(s, o) is decimal sheet)
                yield return new(item, o, Math.Max(0, actual), f, sheet);
    }

    /// <summary>WAPE = Σ|erro| ÷ Σ realizado e viés = Σ erro ÷ Σ realizado, em R$. Nulo sem consumo realizado.</summary>
    public static AccuracyRow Summarize(string group, IEnumerable<(Trial Trial, decimal Price)> rows)
    {
        var list = rows.ToList();
        var actual = list.Sum(r => r.Trial.Actual * r.Price);
        decimal? Ratio(decimal value) => actual > 0 ? value / actual : null;
        var better = list.GroupBy(r => r.Trial.ItemId).Count(g =>
            g.Sum(r => Math.Abs(r.Trial.Fiora - r.Trial.Actual)) < g.Sum(r => Math.Abs(r.Trial.Sheet - r.Trial.Actual)));
        return new(group, list.Select(r => r.Trial.ItemId).Distinct().Count(), list.Count, actual,
            Ratio(list.Sum(r => Math.Abs(r.Trial.Fiora - r.Trial.Actual) * r.Price)), Ratio(list.Sum(r => (r.Trial.Fiora - r.Trial.Actual) * r.Price)),
            Ratio(list.Sum(r => Math.Abs(r.Trial.Sheet - r.Trial.Actual) * r.Price)), Ratio(list.Sum(r => (r.Trial.Sheet - r.Trial.Actual) * r.Price)), better);
    }
}
