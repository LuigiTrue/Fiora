using Fiora.Models.Purchasing;

namespace Fiora.Services.Purchasing;

public static class PurchaseCalculator
{
    private static readonly int[] Windows = [30, 60, 90];

    public static PurchaseCalculation Calculate(DateOnly reference, Coverage policy, BuyerEvidence evidence,
        List<Observation> history, List<Lot> lots, decimal? price, DateOnly? priceMonth, string? abc, string? xyz,
        bool stockKnown = false, KitNeed? kits = null, decimal? leadDeviation = null)
    {
        policy.Validate();
        evidence.Validate(reference);
        var horizon = policy.Horizon;
        var known = history.Where(d => d.Date <= reference && d.Available <= reference).OrderBy(d => d.Date).ToList();
        var days = known.ToDictionary(d => d.Date);
        var cutoff = reference.AddDays(-policy.Lag);
        var forecast = SelectForecast(reference, policy, days, evidence);
        var m = new PurchaseCalculation
        {
            Reference = reference, Policy = policy, Evidence = evidence, History = known, Lots = lots,
            Forecast = forecast, Fortnights = Variability(days, cutoff, 15),
            CoverageVariation = horizon == 15 ? null : Variability(days, cutoff, horizon),
            Price = price, PriceMonth = priceMonth, Abc = abc, Xyz = xyz,
            Kits = kits is { Exchange: > 0 } or { Recomposition: > 0 } ? kits : null
        };
        // O R_CONS_DIARIO não inclui transferências (resposta de 13/12/2026); unidades divergentes aparecem na Situação dos dados.
        if (forecast.Limited) m.Alerts.Add(forecast.Reason);
        if (evidence.StockoutFrom.HasValue) m.Alerts.Add("Consumo possivelmente limitado pela ruptura histórica registrada.");
        if (xyz == "Z" && m.Fortnights.Positive < m.Fortnights.Valid) m.Alerts.Add("Item crítico com quinzenas sem consumo positivo. Conferir mínimo operacional.");
        if (!evidence.OrdersChecked) m.Alerts.Add("Trânsito sem conferência. A estimativa desconta somente recebimentos registrados e elegíveis.");
        var undated = evidence.Receipts.Where(r => r.Remaining > 0 && (!r.Due.HasValue || r.Due <= reference)).Select(r => r.Number.Trim()).Distinct().ToList();
        if (undated.Count > 0) m.Alerts.Add($"SC sem data prevista futura, fora do trânsito: {string.Join(", ", undated)}.");
        if (evidence.Pack == null) m.Alerts.Add("Conversão para embalagem pendente. Sugestão expressa na unidade de consumo.");
        if (!price.HasValue) m.Alerts.Add("Preço indisponível no mês de referência e no mês anterior.");
        if (!policy.Lead.HasValue) m.Alerts.Add("Prazo até disponibilidade para uso não cadastrado.");

        var usable = lots.Where(l => l.Eligible && l.Expiry >= reference && l.Quantity > 0).ToList();
        if (evidence.ReplaceStock)
            usable = evidence.Lots.Where(l => l.Expiry >= reference && l.Quantity > 0)
                .Select(l => new Lot(l.Location, l.Batch, l.Expiry!.Value, l.Quantity, reference, true)).ToList();
        // Com espelho importado, produto ausente do espelho tem saldo zero: o espelho omite itens sem saldo.
        if (evidence.ReplaceStock || stockKnown || lots.Any(l => l.Eligible))
            m.Stock = usable.Sum(l => l.Quantity);
        if (!evidence.StockChecked || m.Stock == null) m.Alerts.Add("Saldo provisório. Conferir lotes disponíveis, reservas e bloqueios.");
        var receipts = evidence.Receipts.Where(r => evidence.OrdersChecked && r.Status(reference, horizon) == "Elegível")
            .GroupBy(r => r.Due!.Value).ToDictionary(g => g.Key, g => g.Sum(r => r.Remaining));
        if (evidence.OrdersChecked) m.Incoming = receipts.Values.Sum();

        // Dados insuficientes descreve a base do cálculo (consumo ou saldo). Alertas de processo, como SCs não
        // conferidas ou embalagem pendente, ficam visíveis na memória sem bloquear a etapa.
        m.IncompleteData = forecast.Limited || m.Stock == null;

        // Work in multiples of the sample denominator. Repeating daily rates must not add a package.
        var scale = forecast.SampleDays;
        var dailyNumerator = Math.Max(0m, forecast.SampleTotal.GetValueOrDefault());
        var demandNumerator = dailyNumerator * horizon;
        m.Protection = ServiceLevel.Compute(DemandPattern.Classify(DemandPattern.Weeks(days.ToDictionary(d => d.Key, d => d.Value.Quantity), cutoff)),
            abc, xyz, forecast.Errors, Blocks(days, cutoff, horizon), scale > 0 ? demandNumerator / scale : null, leadDeviation, forecast.Rate);
        var reserveNumerator = policy.Percent ? demandNumerator * policy.Safety / 100 : dailyNumerator * policy.Safety;
        if (policy.ServiceLevel)
        {
            if (m.Protection.Reserve is decimal statistical) reserveNumerator = statistical * scale;
            else m.Alerts.Add("Proteção estatística sem base (" + m.Protection.Reason + ") Aplicada a segurança manual da etapa.");
        }
        // A troca dos lotes que vencem nos carrinhos sai do estoque central no horizonte e soma à demanda. A recomposição
        // é uma proteção: o mínimo do estoque central cobre ao menos uma (P3b).
        var exchangeNumerator = (m.Kits?.Exchange ?? 0) * scale;
        var floor = Math.Max(evidence.Minimum, m.Kits?.Recomposition ?? 0);
        var targetNumerator = demandNumerator + exchangeNumerator + Math.Max(reserveNumerator, floor * scale);
        if (m.Kits != null)
            m.Alerts.Add("Inclui carrinhos, maletas e kits: " + string.Join(" e ", new[] {
                m.Kits.Exchange > 0 ? $"troca de {m.Kits.Exchange:0.###} que vence nesses estoques" : null,
                m.Kits.Recomposition > 0 ? $"mínimo de uma recomposição ({m.Kits.Recomposition:0.###})" : null }.OfType<string>()) + ".");
        if (scale > 0)
        {
            m.Demand = demandNumerator / scale;
            m.Reserve = reserveNumerator / scale;
            m.Target = targetNumerator / scale;
        }
        if (m.Stock.HasValue && scale > 0)
        {
            m.Projection = Project(reference, horizon, usable, receipts, dailyNumerator, scale, out var expiredNumerator, out var unmetNumerator);
            m.Expired = expiredNumerator / scale;
            var netNumerator = Math.Max(unmetNumerator, targetNumerator - (m.Stock.Value + receipts.Values.Sum()) * scale + expiredNumerator);
            m.Net = netNumerator / scale;
            if (evidence.Pack is decimal pack)
            {
                m.Packs = decimal.Ceiling(netNumerator / (pack * scale));
                m.Suggested = m.Packs * pack;
            }
            else m.Suggested = decimal.Round(m.Net.Value, 6, MidpointRounding.AwayFromZero);
            ApplyDecisionProjection(m, m.Suggested);
            if (m.Shortage is DateOnly first)
                m.Alerts.Add(policy.Lead is int delay && first < reference.AddDays(delay)
                    ? "Possível ruptura antes da chegada do novo pedido." : "Possível ruptura no horizonte com as SCs em trânsito.");
        }
        return m;
    }

    public static void ApplyDecisionProjection(PurchaseCalculation calculation, decimal? approved)
    {
        // Incoming stock has no known expiry. FEFO always consumes dated lots first in both scenarios.
        var arrival = calculation.Policy.Lead is int lead ? calculation.Reference.AddDays(lead) : (DateOnly?)null;
        decimal extra = 0;
        for (int i = 0; i < calculation.Projection.Count; i++)
        {
            var day = calculation.Projection[i];
            if (approved == null || arrival == null)
            {
                calculation.Projection[i] = day with { Simulated = null, SimulatedUnmet = null };
                continue;
            }
            if (day.Date == arrival || (i == 0 && arrival <= calculation.Reference)) extra += approved.Value;
            var covered = Math.Min(extra, day.Unmet);
            extra -= covered;
            calculation.Projection[i] = day with { Simulated = day.Balance + extra, SimulatedUnmet = day.Unmet - covered };
        }
    }

    private static Forecast SelectForecast(DateOnly reference, Coverage policy, Dictionary<DateOnly, Observation> days, BuyerEvidence evidence)
    {
        // A training window must have every date and every day must be observable at origin.
        decimal? Total(DateOnly end, int length, DateOnly asOf)
        {
            decimal sum = 0;
            for (var i = 0; i < length; i++)
            {
                var date = end.AddDays(-i);
                if (!days.TryGetValue(date, out var d) || d.Available > asOf ||
                    (date >= evidence.StockoutFrom && date <= evidence.StockoutTo)) return null;
                sum += d.Quantity;
            }
            return sum;
        }
        var cutoff = reference.AddDays(-policy.Lag);
        var scores = Windows.ToDictionary(w => w, _ => new List<decimal>());
        var first = days.Count == 0 ? reference : days.Keys.Min();
        for (var origin = reference.AddDays(-15); origin.AddDays(-policy.Lag - 89) >= first; origin = origin.AddDays(-15))
        {
            var end = origin.AddDays(policy.Horizon);
            if (end > cutoff || Total(end, policy.Horizon, reference) is not decimal observed) continue;
            var train = Windows.Select(w => Total(origin.AddDays(-policy.Lag), w, origin)).ToArray();
            if (train.Any(t => !t.HasValue)) continue;
            for (var i = 0; i < Windows.Length; i++)
                scores[Windows[i]].Add(Math.Max(0, train[i]!.Value) * policy.Horizon / Windows[i] - observed);
        }
        var metrics = Windows.Select(w =>
        {
            var errors = scores[w];
            var under = errors.Where(e => e < 0).Select(Math.Abs).ToArray();
            var sum = Total(cutoff, w, reference);
            return new WindowScore(w, errors.Count, errors.Count > 0 ? errors.Average(Math.Abs) : null,
                under.Length, under.Length > 0 ? under.Average() : null, sum.HasValue ? Math.Max(0, sum.Value / w) : null);
        }).ToList();
        var best = metrics.Where(s => s.CurrentRate.HasValue && s.Trials > 0).OrderBy(s => s.Mae)
            .ThenBy(s => s.Under).ThenBy(s => s.Days).FirstOrDefault();
        if (best != null) return new(best.CurrentRate, best.Days, "Menor erro absoluto médio entre janelas disponíveis. Empate por menos subestimativas e depois janela mais curta.", false, metrics, Total(cutoff,best.Days,reference), best.Days)
            { Errors = scores[best.Days] };
        var complete = metrics.FirstOrDefault(s => s.CurrentRate.HasValue);
        if (complete != null) return new(complete.CurrentRate, complete.Days, "Sem comparação retrospectiva válida. Aplicada a menor janela completa.", true, metrics, Total(cutoff,complete.Days,reference), complete.Days);
        var sample = days.Values.Where(d => d.Date <= cutoff && d.Date > cutoff.AddDays(-90) &&
            !(d.Date >= evidence.StockoutFrom && d.Date <= evidence.StockoutTo)).ToList();
        return new(sample.Count == 0 ? null : Math.Max(0, sample.Average(d => d.Quantity)), null,
            sample.Count == 0 ? "Sem consumo utilizável nos últimos 90 dias." : $"Média dos {sample.Count} dias registrados e utilizáveis nos últimos 90 dias.", true, metrics, sample.Count == 0 ? null : sample.Sum(d => d.Quantity), sample.Count);
    }

    /// <summary>Somas de todos os blocos completos de <paramref name="length"/> dias no último ano até o corte (P5).</summary>
    private static List<decimal> Blocks(Dictionary<DateOnly, Observation> days, DateOnly cutoff, int length)
    {
        var blocks = new List<decimal>();
        var first = cutoff.AddDays(-364);
        decimal sum = 0;
        var run = 0;
        var window = new Queue<decimal>();
        for (var date = first; date <= cutoff; date = date.AddDays(1))
        {
            if (!days.TryGetValue(date, out var d)) { window.Clear(); sum = 0; run = 0; continue; }
            window.Enqueue(d.Quantity);
            sum += d.Quantity;
            run++;
            if (window.Count > length) sum -= window.Dequeue();
            if (run >= length) blocks.Add(Math.Max(0, sum));
        }
        return blocks;
    }

    private static Variation Variability(Dictionary<DateOnly, Observation> days, DateOnly cutoff, int length)
    {
        var periods = new List<PeriodTotal>();
        var first = days.Count == 0 ? cutoff.AddDays(1) : days.Keys.Min();
        for (var end = cutoff; end.AddDays(1 - length) >= first; end = end.AddDays(-length))
        {
            var start = end.AddDays(1 - length);
            decimal? total = 0;
            for (var i = 0; i < length; i++) total += days.GetValueOrDefault(start.AddDays(i))?.Quantity;
            periods.Add(new(start, end, total));
        }
        periods.Reverse();
        var totals = periods.Where(p => p.Total.HasValue).Select(p => p.Total!.Value).ToList();
        decimal? mean = totals.Count > 0 ? totals.Average() : null;
        decimal? deviation = totals.Count > 1 ? (decimal)Math.Sqrt((double)(totals.Sum(t => (t - mean!.Value) * (t - mean.Value)) / (totals.Count - 1))) : null;
        return new(periods, totals.Count, totals.Count(t => t > 0), mean, deviation, mean.HasValue && mean != 0 ? deviation / mean * 100 : null);
    }

    private static List<ProjectedDay> Project(DateOnly reference, int horizon, List<Lot> lots,
        Dictionary<DateOnly, decimal> incoming, decimal dailyNumerator, int scale, out decimal expiredNumerator, out decimal unmetNumerator)
    {
        var stock = lots.GroupBy(l => l.Expiry).OrderBy(g => g.Key)
            .Select(g => (Expiry: g.Key, Amount: g.Sum(l => l.Quantity) * scale)).ToArray();
        var result = new List<ProjectedDay>(horizon);
        decimal receivedStock = 0, onHand = stock.Sum(l => l.Amount);
        expiredNumerator = 0;
        unmetNumerator = 0;
        int head = 0;
        for (var offset = 1; offset <= horizon; offset++)
        {
            var date = reference.AddDays(offset);
            decimal loss = 0;
            while (head < stock.Length && stock[head].Expiry < date) loss += stock[head++].Amount;
            var arrival = incoming.GetValueOrDefault(date);
            receivedStock += arrival * scale;
            var unmet = dailyNumerator;
            while (head < stock.Length && unmet > 0)
            {
                var take = Math.Min(stock[head].Amount, unmet);
                stock[head].Amount -= take;
                unmet -= take;
                if (stock[head].Amount == 0) head++;
            }
            var fromReceipts = Math.Min(receivedStock, unmet);
            receivedStock -= fromReceipts;
            unmet -= fromReceipts;
            onHand += arrival * scale - loss - (dailyNumerator - unmet);
            expiredNumerator += loss;
            unmetNumerator += unmet;
            result.Add(new(date, arrival, loss / scale, onHand / scale, unmet / scale, null, null));
        }
        return result;
    }
}
