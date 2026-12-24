using System.Text.Json.Serialization;
using Fiora.Domain.Entities;

namespace Fiora.Services.Replenishment;

/// <summary>
/// Avisos da reposição, do mais grave ao informativo. <c>Expired</c>: lote vencido com saldo. <c>FefoOrder</c>: saiu um lote que
/// vence depois de outro que continua no estoque. <c>ExpiresUnused</c>: no consumo atual, o lote vence antes de acabar.
/// <c>NegativeBalance</c>: lote com saldo negativo. <c>LowAccuracy</c>: contagens físicas com erro. <c>ControlledInHub</c> e
/// <c>DirectInHub</c>: controlado ou de abastecimento direto no 997 com saldo no 1059. <c>UnlinkedBalance</c>: saldo num estoque
/// da reposição ao qual o produto não está vinculado. <c>UnitMismatch</c>: mês de consumo fora da média por causa da unidade.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<ReplenishmentAlertKind>))]
public enum ReplenishmentAlertKind
{
    Expired, FefoOrder, ExpiresUnused, NegativeBalance, LowAccuracy, ControlledInHub, DirectInHub, UnlinkedBalance, UnitMismatch,
}

[JsonConverter(typeof(JsonStringEnumConverter<ReplenishmentAlertLevel>))]
public enum ReplenishmentAlertLevel { Critical, Warning, Info }

/// <summary>Lote citado num aviso. <c>Left</c>: o que sobra no vencimento, no consumo atual.</summary>
public sealed record ReplenishmentAlertLot(string Batch, DateOnly? Expiry, decimal Quantity, decimal? Left = null);

/// <summary>
/// Um aviso de um produto num estoque. <c>First</c> (FEFO): o lote que devia sair antes, com o saldo do último espelho.
/// <c>Day</c> (FEFO): o espelho em que a saída apareceu. <c>Amount</c>: saldo no lugar errado, sem vínculo ou que sobra no
/// vencimento. <c>Rate</c>: consumo diário usado na projeção. <c>Checks</c> e <c>Matches</c>: contagens e acertos.
/// </summary>
public sealed record ReplenishmentAlert(ReplenishmentAlertKind Kind, ReplenishmentAlertLevel Level, string Site, int ItemId,
    string Code, string Name, string Unit, ReplenishmentAlertLot[] Lots, ReplenishmentAlertLot? First = null, DateOnly? Day = null,
    decimal? Amount = null, decimal? Rate = null, int? Checks = null, int? Matches = null);

/// <summary>
/// Avisos do 997, do 998 e do 1059. <c>UsageDays</c>: janela das saídas de lote; <c>MirrorDays</c>: espelhos nessa janela (com
/// menos de dois, não há saída para comparar); <c>ExpiryDays</c>: janela dos vencimentos; <c>AccuracyDays</c> e
/// <c>AccuracyTarget</c>: janela e meta das contagens; <c>Review</c>: produtos com tipo a confirmar.
/// </summary>
public sealed record ReplenishmentAlerts(DateOnly Today, DateTime? MirrorAt, int UsageDays, int MirrorDays, int ExpiryDays,
    int AccuracyDays, int AccuracyTarget, int Review, ReplenishmentAlert[] Alerts);

/// <summary>Regras dos avisos, sem banco. Ver docs/reposicao.md.</summary>
public static class ReplenishmentAlertRules
{
    public const int UsageDays = 7;
    public const int ExpiryDays = 30;
    public const int AccuracyDays = 28;
    public const int AccuracyTarget = 95;
    public static readonly string[] Sites = [ReplenishmentSites.Pharmacy, ReplenishmentSites.Surgical, ReplenishmentSites.Hub];

    /// <summary>Produto citado num aviso.</summary>
    public sealed record Item(int ItemId, string Code, string Name, string Unit);

    /// <summary>Saldo de um lote no espelho de um dia (<c>stock_snapshots</c>).</summary>
    public sealed record SnapshotLot(DateOnly Day, string Site, int ItemId, string Batch, DateOnly Expiry, decimal Quantity);

    /// <summary>Contagens físicas de um produto num estoque e quantas bateram com o saldo do sistema.</summary>
    public sealed record CountTally(string Site, int ItemId, int Checks, int Matches);

    /// <summary>
    /// Saldo positivo de um produto num estoque da reposição, com o que decide se ele está no lugar: o tipo (controlado ou
    /// direto no 997) e os estoques vinculados.
    /// </summary>
    public sealed record Placement(Item Item, string Site, decimal Quantity, ReplenishmentAlertLot[] Lots, bool Controlled,
        bool Direct, string[] Linked);

    /// <summary>Lote com validade conhecida: fora o "SEM LOTE" e a validade 31/12/9999.</summary>
    public static bool Dated(string batch, DateOnly expiry) =>
        batch != Batch.Untracked && expiry != DateOnly.FromDateTime(Batch.NoExpiry);

    /// <summary>
    /// Avisos dos lotes de um produto nos três estoques: vencidos com saldo e saldo negativo em qualquer um deles; vencimento
    /// antes do fim do consumo nos estoques vinculados (o 1059 sempre, com a soma do consumo do 997 e do 998).
    /// </summary>
    public static IEnumerable<ReplenishmentAlert> Lots(DailyPlanner.Product product, IEnumerable<DailyPlanner.Balance> balances,
        DateOnly today)
    {
        var lots = balances.ToLookup(b => b.Site);
        foreach (var site in Sites)
        {
            var mine = lots[site].ToList();
            var expired = mine.Where(l => l.Expiry < today && l.Quantity > 0)
                .OrderBy(l => l.Expiry).ThenBy(l => l.Batch, StringComparer.Ordinal)
                .Select(l => new ReplenishmentAlertLot(l.Batch, l.Expiry, l.Quantity)).ToArray();
            if (expired.Length > 0) yield return Alert(ReplenishmentAlertKind.Expired, product, site, expired);
            var negative = mine.Where(l => l.Quantity < 0).OrderBy(l => l.Batch, StringComparer.Ordinal)
                .Select(l => new ReplenishmentAlertLot(l.Batch, Dated(l.Batch, l.Expiry) ? l.Expiry : null, l.Quantity)).ToArray();
            if (negative.Length > 0) yield return Alert(ReplenishmentAlertKind.NegativeBalance, product, site, negative);
            // Com um destino fora do acesso, falta parte do consumo que esvazia o 1059: não há como projetar a sobra.
            var linked = site == ReplenishmentSites.Hub ? !product.Elsewhere : product.Destinations.Contains(site);
            if (linked && Unused(product, site, mine, today) is { } unused) yield return unused;
        }
    }

    /// <summary>
    /// Consome os lotes em ordem FEFO no ritmo do consumo diário: cada lote começa quando o anterior acaba ou vence. O lote que
    /// vence nos próximos <see cref="ExpiryDays"/> dias com sobra de pelo menos uma unidade (ou embalagem) entra no aviso.
    /// Sem consumo conhecido, o lote todo sobra.
    /// </summary>
    private static ReplenishmentAlert? Unused(DailyPlanner.Product product, string site, List<DailyPlanner.Balance> lots,
        DateOnly today)
    {
        var rate = site == ReplenishmentSites.Hub
            ? Sum(product.Destinations.Select(d => product.Rates.GetValueOrDefault(d)?.Daily))
            : product.Rates.GetValueOrDefault(site)?.Daily;
        var limit = today.AddDays(ExpiryDays);
        // Dias de consumo já ocupados pelos lotes anteriores.
        var used = 0m;
        var left = new List<ReplenishmentAlertLot>();
        foreach (var lot in lots.Where(l => l.Quantity > 0 && l.Expiry >= today && Dated(l.Batch, l.Expiry))
                     .OrderBy(l => l.Expiry).ThenBy(l => l.Batch, StringComparer.Ordinal))
        {
            if (lot.Expiry > limit) break;
            // Dias em que o lote ainda pode sair, contando hoje e o dia do vencimento.
            var life = lot.Expiry.DayNumber - today.DayNumber + 1m;
            var consumed = rate is > 0 ? Math.Min(lot.Quantity, rate.Value * Math.Max(0, life - used)) : 0;
            if (rate is > 0) used += consumed / rate.Value;
            var rest = decimal.Floor((lot.Quantity - consumed) / product.Step) * product.Step;
            if (rest > 0) left.Add(new(lot.Batch, lot.Expiry, lot.Quantity, rest));
        }
        if (left.Count == 0) return null;
        return Alert(ReplenishmentAlertKind.ExpiresUnused, product, site, left.ToArray()) with
        {
            Amount = left.Sum(l => l.Left), Rate = rate is decimal r ? decimal.Round(r, 3) : null,
        };
    }

    /// <summary>
    /// Saídas fora da ordem FEFO entre espelhos seguidos: um lote com validade diminuiu enquanto outro, que vence antes e não
    /// estava vencido, tinha saldo antes e continuou com saldo depois. Vale a última vez em cada produto e estoque, e só se o lote
    /// que devia sair ainda tem saldo no último espelho. <paramref name="days"/> são os dias de espelho da janela, em ordem.
    /// </summary>
    public static IEnumerable<ReplenishmentAlert> FefoOrder(IEnumerable<SnapshotLot> snapshots, IReadOnlyList<DateOnly> days,
        IReadOnlyDictionary<int, Item> items)
    {
        if (days.Count < 2) yield break;
        var latest = days[^1];
        var groups = snapshots.GroupBy(s => (s.Site, s.ItemId))
            .OrderBy(g => g.Key.ItemId).ThenBy(g => Array.IndexOf(Sites, g.Key.Site));
        foreach (var group in groups)
        {
            if (!items.TryGetValue(group.Key.ItemId, out var item)) continue;
            var byDay = group.GroupBy(s => s.Day).ToDictionary(g => g.Key, g => g.ToDictionary(s => s.Batch));
            Dictionary<string, SnapshotLot> At(DateOnly day) => byDay.GetValueOrDefault(day) ?? [];
            (DateOnly Day, ReplenishmentAlertLot[] Out, string First)? found = null;
            for (var i = 1; i < days.Count; i++)
            {
                var before = At(days[i - 1]);
                var after = At(days[i]);
                var waiting = before.Values
                    .Where(l => Dated(l.Batch, l.Expiry) && l.Quantity > 0 && l.Expiry >= days[i] &&
                        after.TryGetValue(l.Batch, out var now) && now.Quantity > 0)
                    .OrderBy(l => l.Expiry).ThenBy(l => l.Batch, StringComparer.Ordinal).FirstOrDefault();
                if (waiting == null) continue;
                var late = before.Values
                    .Where(l => Dated(l.Batch, l.Expiry) && l.Quantity > 0 && l.Expiry > waiting.Expiry)
                    .Select(l => new ReplenishmentAlertLot(l.Batch, l.Expiry,
                        l.Quantity - Math.Max(0, after.GetValueOrDefault(l.Batch)?.Quantity ?? 0)))
                    .Where(l => l.Quantity > 0).OrderBy(l => l.Expiry).ThenBy(l => l.Batch, StringComparer.Ordinal).ToArray();
                if (late.Length > 0) found = (days[i], late, waiting.Batch);
            }
            if (found is not { } last || !At(latest).TryGetValue(last.First, out var first) || first.Quantity <= 0 ||
                first.Expiry < latest)
                continue;
            yield return new(ReplenishmentAlertKind.FefoOrder, ReplenishmentAlertLevel.Warning, group.Key.Site, item.ItemId,
                item.Code, item.Name, item.Unit, last.Out, new ReplenishmentAlertLot(first.Batch, first.Expiry, first.Quantity), last.Day);
        }
    }

    /// <summary>Acurácia abaixo da meta nas contagens da janela.</summary>
    public static IEnumerable<ReplenishmentAlert> Accuracy(IEnumerable<CountTally> counts, IReadOnlyDictionary<int, Item> items) =>
        from c in counts
        where c.Checks > 0 && c.Matches * 100 < AccuracyTarget * c.Checks && items.ContainsKey(c.ItemId)
        let item = items[c.ItemId]
        select new ReplenishmentAlert(ReplenishmentAlertKind.LowAccuracy, ReplenishmentAlertLevel.Warning, c.Site, item.ItemId,
            item.Code, item.Name, item.Unit, [], Checks: c.Checks, Matches: c.Matches);

    /// <summary>
    /// Saldo no lugar errado: controlado ou de abastecimento direto no 997 com saldo no 1059 (o Fracionamento não guarda esses
    /// produtos) e saldo num estoque sem vínculo. No 997 e no 998, conta o vínculo com o próprio estoque; no 1059, com qualquer um
    /// dos três, porque o 1059 abastece os vinculados ao 997 e ao 998.
    /// </summary>
    public static IEnumerable<ReplenishmentAlert> Placements(IEnumerable<Placement> placements)
    {
        foreach (var p in placements.Where(p => p.Quantity > 0))
        {
            var item = p.Item;
            if (p.Controlled || p.Direct)
            {
                if (p.Site == ReplenishmentSites.Hub)
                    yield return new(p.Controlled ? ReplenishmentAlertKind.ControlledInHub : ReplenishmentAlertKind.DirectInHub,
                        ReplenishmentAlertLevel.Warning, p.Site, item.ItemId, item.Code, item.Name, item.Unit, p.Lots, Amount: p.Quantity);
                continue;
            }
            var linked = p.Site == ReplenishmentSites.Hub ? p.Linked.Any(Sites.Contains) : p.Linked.Contains(p.Site);
            if (!linked)
                yield return new(ReplenishmentAlertKind.UnlinkedBalance, ReplenishmentAlertLevel.Info, p.Site, item.ItemId, item.Code,
                    item.Name, item.Unit, p.Lots, Amount: p.Quantity);
        }
    }

    /// <summary>Destinos em que algum mês de consumo ficou fora da média por causa da unidade.</summary>
    public static IEnumerable<ReplenishmentAlert> Units(DailyPlanner.Product product) =>
        product.Destinations.Where(site => product.Rates.GetValueOrDefault(site)?.UnitMismatch == true)
            .Select(site => Alert(ReplenishmentAlertKind.UnitMismatch, product, site, []));

    /// <summary>Do mais grave ao informativo; dentro do mesmo aviso, 997, 998 e 1059, depois o nome.</summary>
    public static ReplenishmentAlert[] Order(IEnumerable<ReplenishmentAlert> alerts) => alerts
        .OrderBy(a => a.Level).ThenBy(a => a.Kind).ThenBy(a => Array.IndexOf(Sites, a.Site))
        .ThenBy(a => a.Name, StringComparer.CurrentCulture).ThenBy(a => a.Code, StringComparer.Ordinal).ToArray();

    private static ReplenishmentAlert Alert(ReplenishmentAlertKind kind, DailyPlanner.Product product, string site,
        ReplenishmentAlertLot[] lots) =>
        new(kind, LevelOf(kind), site, product.ItemId, product.Code, product.Name, product.Unit, lots);

    private static ReplenishmentAlertLevel LevelOf(ReplenishmentAlertKind kind) => kind switch
    {
        ReplenishmentAlertKind.Expired => ReplenishmentAlertLevel.Critical,
        ReplenishmentAlertKind.UnlinkedBalance or ReplenishmentAlertKind.UnitMismatch => ReplenishmentAlertLevel.Info,
        _ => ReplenishmentAlertLevel.Warning,
    };

    private static decimal? Sum(IEnumerable<decimal?> values)
    {
        var known = values.Where(v => v != null).ToList();
        return known.Count == 0 ? null : known.Sum();
    }
}
