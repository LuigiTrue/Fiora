namespace Fiora.Services.Replenishment;

/// <summary>
/// Pedido do Fracionamento (1059) para cobrir o 997 e o 998 por <c>CoverageDays</c> dias. Os produtos usam o mesmo formato da
/// sugestão diária: <c>Usable</c> e <c>Coverage</c> são do 1059, <c>Daily</c> soma o consumo dos dois destinos,
/// <c>Target</c> é o que o 1059 entrega na cobertura mais o mínimo que ele guarda e <c>Need</c> é o que pedir à CAF ou ao
/// Almoxarifado.
/// </summary>
public sealed record HubPlan(DateOnly Today, DateTime? MirrorAt, int CoverageDays, ConsumptionWindow Consumption,
    DailyProduct[] Products, int Controlled, int Direct, bool Editable);

/// <summary>Cálculo do pedido do 1059, sem banco. Ver docs/reposicao.md.</summary>
public static class HubPlanner
{
    public const int DefaultDays = 7;
    public const int MaxDays = 30;

    /// <summary>
    /// Simula a cobertura dia a dia. A cada dia saem os lotes vencidos, o 1059 completa a meta de 2 dias de cada destino (o
    /// mais vazio primeiro, lotes FEFO) e cada destino consome a média diária dele. O que o 1059 não tiver em algum dia entra
    /// no pedido; no fim, o 1059 ainda guarda o mínimo manual dele, se houver. Separações em vigor para o 997 e o 998 já
    /// saíram das origens e entraram nos destinos; as do próprio 1059 viram linhas marcadas, como na sugestão diária.
    /// </summary>
    public static DailyProduct Plan(DailyPlanner.Product product, IEnumerable<DailyPlanner.Balance> balances,
        IEnumerable<DailyPlanner.Pick> picks, DateOnly today, int days)
    {
        var lots = balances.ToLookup(b => b.Site);
        var active = picks.ToList();
        var supplier = ReplenishmentSites.SupplierOf(product.Kind);
        if (product.Elsewhere || supplier != null && product.Hidden.Contains(supplier)) return Unavailable(product, lots[ReplenishmentSites.Hub], active, today, days);
        var supply = supplier == null ? null : new DailyPlanner.LotStock(lots[supplier], today);
        var hub = new Shelf(lots[ReplenishmentSites.Hub], today);
        var shelves = product.Destinations.ToDictionary(site => site, site => new Shelf(lots[site], today));
        foreach (var pick in active.Where(p => p.Destination != ReplenishmentSites.Hub))
        {
            if (pick.Source == ReplenishmentSites.Hub) hub.Remove(pick.Lots, pick.Quantity);
            else if (pick.Source == supplier) supply!.Remove(pick.Lots, pick.Quantity);
            if (shelves.TryGetValue(pick.Destination, out var shelf))
                shelf.Add(pick.Lots.Select(l => new Shelf.Lot(l.Batch, l.Expiry ?? DateOnly.MaxValue, l.Quantity)));
        }
        var usable = hub.Usable;
        var expiresBy = hub.FirstExpiry is DateOnly first && first <= today.AddDays(days) ? first : (DateOnly?)null;

        var rates = product.Destinations.ToDictionary(site => site, site => product.Rates.GetValueOrDefault(site) ?? SiteRate.Unknown);
        var targets = product.Destinations.ToDictionary(site => site,
            site => Math.Max(DailyPlanner.CoverageDays * (rates[site].Daily ?? 0), product.Minimums.GetValueOrDefault(site)));
        decimal outflow = 0, external = 0;
        for (var day = 0; day <= days; day++)
        {
            var date = today.AddDays(day);
            hub.Drop(date);
            foreach (var shelf in shelves.Values) shelf.Drop(date);
            foreach (var (site, shelf) in shelves.OrderBy(s => Fill(s.Value.Usable, targets[s.Key])).ThenBy(s => s.Key, StringComparer.Ordinal))
            {
                var deficit = targets[site] - shelf.Usable;
                if (deficit <= 0) continue;
                outflow += deficit;
                var moved = hub.Take(deficit);
                shelf.Add(moved);
                var missing = deficit - moved.Sum(l => l.Quantity);
                if (missing <= 0) continue;
                // O que o 1059 não tinha chega pelo pedido, sem validade conhecida: vai para o fim da fila FEFO.
                external += missing;
                shelf.Add([new Shelf.Lot(string.Empty, DateOnly.MaxValue, missing)]);
            }
            if (day < days)
                foreach (var (site, shelf) in shelves) shelf.Take(rates[site].Daily ?? 0);
        }
        decimal? minimum = product.Minimums.TryGetValue(ReplenishmentSites.Hub, out var value) ? value : null;
        var reserve = Math.Max(0, (minimum ?? 0) - hub.Usable);
        var need = DailyPlanner.RoundUp(external + reserve, product.Step);
        // A meta do 1059 é o que ele entrega na cobertura mais o mínimo que guarda.
        var target = outflow + (minimum ?? 0);

        var mine = active.Where(p => p.Destination == ReplenishmentSites.Hub).ToList();
        var picked = mine.Sum(p => p.Quantity);
        var remaining = need - picked;
        var lines = new List<ReplenishmentLine>();
        if (supplier != null && mine.FirstOrDefault(p => p.Source == supplier) is { } done) lines.Add(DailyPlanner.Done(done));
        else if (remaining > 0)
        {
            var quantity = DailyPlanner.RoundUp(remaining, product.Step);
            if (supply == null)
            {
                lines.Add(new(null, quantity, [], null));
                remaining = 0;
            }
            else
            {
                var taken = supply.Take(quantity, product.Step);
                var amount = taken.Sum(l => l.Quantity);
                if (amount > 0) lines.Add(new(supplier, amount, taken.ToArray(), null));
                remaining -= amount;
            }
        }
        lines.AddRange(mine.Where(p => p.Source != supplier).Select(DailyPlanner.Done));
        var shortfall = Math.Max(0, remaining);

        var pending = lines.Where(l => l.Pick == null).Sum(l => l.Quantity);
        var mismatch = rates.Values.Any(r => r.UnitMismatch);
        var status = need == 0
            ? target > 0 ? ReplenishmentStatus.Stocked : mismatch ? ReplenishmentStatus.UnitMismatch : ReplenishmentStatus.NoConsumption
            : shortfall == 0 ? pending == 0 ? ReplenishmentStatus.Separated : ReplenishmentStatus.Replenish
            : pending + picked > 0 ? ReplenishmentStatus.Partial : ReplenishmentStatus.NoStock;
        var daily = Sum(rates.Values.Select(r => r.Daily));
        return new DailyProduct(product.ItemId, product.Code, product.Name, product.Unit, product.Kind, product.Review, usable,
            Round(daily), Round(Sum(rates.Values.Select(r => r.Annual))), Round(Sum(rates.Values.Select(r => r.Recent))), minimum,
            decimal.Round(target, 3), need, daily is > 0 ? decimal.Round(usable / daily.Value, 1) : null, status, lines.ToArray(),
            shortfall, mismatch, expiresBy);
    }

    /// <summary>Sem ver todos os destinos ou a origem, fica só o saldo do 1059 e o consumo conhecido.</summary>
    private static DailyProduct Unavailable(DailyPlanner.Product product, IEnumerable<DailyPlanner.Balance> balances,
        IReadOnlyList<DailyPlanner.Pick> picks, DateOnly today, int days)
    {
        var hub = new Shelf(balances, today);
        foreach (var pick in picks.Where(p => p.Source == ReplenishmentSites.Hub)) hub.Remove(pick.Lots, pick.Quantity);
        return new DailyProduct(product.ItemId, product.Code, product.Name, product.Unit, product.Kind, product.Review, hub.Usable, null, null,
            null, product.Minimums.TryGetValue(ReplenishmentSites.Hub, out var minimum) ? minimum : null, 0, 0, null,
            ReplenishmentStatus.Unavailable, picks.Where(p => p.Destination == ReplenishmentSites.Hub).Select(DailyPlanner.Done).ToArray(), 0, false,
            hub.FirstExpiry is DateOnly first && first <= today.AddDays(days) ? first : null);
    }

    private static decimal Fill(decimal usable, decimal target) => target > 0 ? usable / target : decimal.MaxValue;

    private static decimal? Sum(IEnumerable<decimal?> values)
    {
        var known = values.Where(v => v != null).ToList();
        return known.Count == 0 ? null : known.Sum();
    }

    private static decimal? Round(decimal? value) => value is decimal v ? decimal.Round(v, 3) : null;

    /// <summary>Lotes de um estoque durante a simulação, em ordem FEFO. O que chega pelo pedido não tem validade e sai por último.</summary>
    private sealed class Shelf
    {
        public sealed record Lot(string Batch, DateOnly Expiry, decimal Quantity);

        private readonly List<Lot> lots;

        public Shelf(IEnumerable<DailyPlanner.Balance> balances, DateOnly today)
        {
            lots = balances.Where(b => b.Expiry >= today && b.Quantity > 0).Select(b => new Lot(b.Batch, b.Expiry, b.Quantity)).ToList();
            Sort();
        }

        public decimal Usable => lots.Sum(l => l.Quantity);

        public DateOnly? FirstExpiry => lots.Where(l => l.Quantity > 0).Select(l => (DateOnly?)l.Expiry).Min();

        /// <summary>Tira os lotes que vencem antes da data.</summary>
        public void Drop(DateOnly date) => lots.RemoveAll(l => l.Expiry < date);

        public void Add(IEnumerable<Lot> added)
        {
            lots.AddRange(added.Where(l => l.Quantity > 0));
            Sort();
        }

        /// <summary>Tira a quantidade do lote que vence primeiro; devolve o que saiu, com a validade de cada lote.</summary>
        public List<Lot> Take(decimal quantity)
        {
            var taken = new List<Lot>();
            for (var i = 0; i < lots.Count && quantity > 0; i++)
            {
                var amount = Math.Min(quantity, lots[i].Quantity);
                if (amount <= 0) continue;
                taken.Add(lots[i] with { Quantity = amount });
                lots[i] = lots[i] with { Quantity = lots[i].Quantity - amount };
                quantity -= amount;
            }
            lots.RemoveAll(l => l.Quantity <= 0);
            return taken;
        }

        /// <summary>Desconta uma separação já feita: dos lotes informados e, o que não casar com nenhum, na ordem FEFO.</summary>
        public void Remove(IEnumerable<ReplenishmentLot> picked, decimal total)
        {
            var left = total;
            foreach (var lot in picked)
            {
                var i = lots.FindIndex(l => l.Batch == lot.Batch);
                if (i < 0) continue;
                var amount = Math.Min(lot.Quantity, lots[i].Quantity);
                lots[i] = lots[i] with { Quantity = lots[i].Quantity - amount };
                left -= amount;
            }
            if (left > 0) Take(left);
            lots.RemoveAll(l => l.Quantity <= 0);
        }

        private void Sort() => lots.Sort((a, b) => a.Expiry != b.Expiry ? a.Expiry.CompareTo(b.Expiry) : string.CompareOrdinal(a.Batch, b.Batch));
    }
}
