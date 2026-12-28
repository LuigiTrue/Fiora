using Fiora.Domain.Entities;

namespace Fiora.Services.Replenishment;

/// <summary>Produtos de um tipo num estoque, por faixa de cobertura. <c>NoConsumption</c>: sem consumo atribuído nem mínimo.</summary>
public sealed record CoverageBands(ProductKind? Kind, int Empty, int Critical, int Attention, int Regular, int NoConsumption);

/// <summary>
/// Cobertura de um estoque, por tipo. A meta cobre <c>RegularFrom</c> dias (2 no 997 e no 998, a semana no 1059); abaixo de
/// <c>CriticalBelow</c> dias dela, o produto é crítico.
/// </summary>
public sealed record StockCoverage(string Site, int CriticalBelow, int RegularFrom, CoverageBands[] Kinds);

/// <summary>
/// Um dia num destino. <c>Products</c>: produtos com meta; <c>Stocked</c>: quantos tinham saldo para ela no espelho do dia
/// (os dois nulos em dia sem espelho). <c>FromHub</c> e <c>FromSuppliers</c>: produtos marcados no dia, vindos do 1059 e da
/// CAF ou do Almoxarifado.
/// </summary>
public sealed record SupplyDay(DateOnly Day, string Site, int? Products, int? Stocked, int FromHub, int FromSuppliers);

/// <summary>Produto a repor com a menor cobertura no destino.</summary>
public sealed record PriorityProduct(string Site, int ItemId, string Code, string Name, string Unit, decimal? Coverage,
    ReplenishmentStatus Status, decimal Need, decimal Shortfall);

/// <summary>Indicadores da reposição: cobertura por tipo no 997, no 998 e no 1059, os últimos dias e as prioridades.</summary>
public sealed record ReplenishmentIndicators(DateOnly Today, DateTime? MirrorAt, int HistoryDays, StockCoverage[] Stocks,
    SupplyDay[] History, PriorityProduct[] Priorities);

/// <summary>Regras dos indicadores, sem banco. Ver docs/reposicao.md.</summary>
public static class ReplenishmentIndicatorRules
{
    public const int HistoryDays = 14;

    private enum Band { Empty, Critical, Attention, Regular, NoConsumption }

    /// <summary>Saldo de um produto num destino no espelho de um dia (só lotes dentro da validade).</summary>
    public sealed record DayStock(DateOnly Day, string Site, int ItemId, decimal Quantity);

    /// <summary>Separação marcada num dia (data de Brasília).</summary>
    public sealed record DayPick(DateOnly Day, string Site, string Source, int ItemId);

    /// <summary>
    /// Limites, em dias: o 997 e o 998 miram 2 dias e ficam críticos abaixo de 1; o 1059 mira a semana e fica crítico abaixo
    /// de 2 dias dela, quando já não completa a meta dos destinos.
    /// </summary>
    public static (int CriticalBelow, int RegularFrom) Limits(string site) => site == ReplenishmentSites.Hub ? (2, 7) : (1, 2);

    public static StockCoverage Coverage(string site, IEnumerable<DailyProduct> products)
    {
        var (critical, regular) = Limits(site);
        // Sem meta conhecida (parte dos estoques fora do acesso), o produto não tem faixa.
        var bands = products.Where(p => p.Status != ReplenishmentStatus.Unavailable || p.Target > 0).Select(p => (p.Kind, Band: BandOf(p, critical, regular))).ToList();
        var kinds = new ProductKind?[] { ProductKind.Medication, ProductKind.Solution, ProductKind.Material, null };
        // Sem tipo só aparece quando há produto sem tipo.
        return new(site, critical, regular, kinds.Select(kind =>
        {
            var mine = bands.Where(b => b.Kind == kind).Select(b => b.Band).ToList();
            return new CoverageBands(kind, mine.Count(b => b == Band.Empty), mine.Count(b => b == Band.Critical),
                mine.Count(b => b == Band.Attention), mine.Count(b => b == Band.Regular), mine.Count(b => b == Band.NoConsumption));
        }).Where(k => k.Kind != null || k.Empty + k.Critical + k.Attention + k.Regular + k.NoConsumption > 0).ToArray());
    }

    /// <summary>
    /// Faixa pela meta do estoque (<c>Target</c>), contando como estoque o que já foi separado para ele: sem necessidade
    /// restante, regular; coberto abaixo da fração crítica da meta (1 de 2 dias no 997 e no 998, 2 de 7 no 1059), crítico;
    /// entre as duas, abaixo da meta. Sem meta, sem consumo; sem saldo nem separação, sem saldo.
    /// </summary>
    private static Band BandOf(DailyProduct product, int criticalBelow, int regularFrom)
    {
        if (product.Target <= 0) return Band.NoConsumption;
        var picked = product.Lines.Where(l => l.Pick != null).Sum(l => l.Quantity);
        var remaining = product.Need - picked;
        if (remaining <= 0) return Band.Regular;
        if (product.Usable + picked <= 0) return Band.Empty;
        return product.Target - remaining < product.Target * criticalBelow / regularFrom ? Band.Critical : Band.Attention;
    }

    /// <summary>Os produtos a repor nos dois destinos, da menor cobertura para a maior; sem saldo e parciais desempatam primeiro. A tela mostra o começo da lista, depois do filtro por tipo e espécie.</summary>
    public static PriorityProduct[] Priorities(IEnumerable<DailySite> sites) => sites
        .SelectMany(site => site.Products
            .Where(p => p.Status is ReplenishmentStatus.NoStock or ReplenishmentStatus.Partial or ReplenishmentStatus.Replenish
                or ReplenishmentStatus.Unavailable)
            .Select(p => (Site: site.Code, Product: p)))
        .OrderBy(x => x.Product.Coverage ?? decimal.MaxValue).ThenBy(x => DailyPlanner.Rank(x.Product.Status))
        .ThenBy(x => x.Product.Name, StringComparer.CurrentCulture).ThenBy(x => x.Site, StringComparer.Ordinal)
        .Select(x => new PriorityProduct(x.Site, x.Product.ItemId, x.Product.Code, x.Product.Name, x.Product.Unit, x.Product.Coverage,
            x.Product.Status, x.Product.Need, x.Product.Shortfall))
        .ToArray();

    /// <summary>
    /// Os últimos <see cref="HistoryDays"/> dias de cada destino. A meta de cada produto é a de hoje: o histórico mostra se o
    /// saldo de cada dia cobriria a meta atual.
    /// </summary>
    public static SupplyDay[] History(DateOnly today, IReadOnlySet<DateOnly> mirrorDays, IEnumerable<DailySite> sites,
        IEnumerable<DayStock> stock, IEnumerable<DayPick> picks)
    {
        var targets = sites.ToDictionary(s => s.Code, s => s.Products.Where(p => p.Target > 0).ToDictionary(p => p.ItemId, p => p.Target));
        var balances = stock.ToLookup(s => (s.Day, s.Site));
        var marked = picks.ToLookup(p => (p.Day, p.Site));
        var result = new List<SupplyDay>();
        for (var day = today.AddDays(1 - HistoryDays); day <= today; day = day.AddDays(1))
            foreach (var site in ReplenishmentSites.Destinations.Where(targets.ContainsKey))
            {
                var goals = targets.GetValueOrDefault(site) ?? [];
                int? products = null, stocked = null;
                if (mirrorDays.Contains(day))
                {
                    var onHand = balances[(day, site)].GroupBy(s => s.ItemId).ToDictionary(g => g.Key, g => g.Sum(s => s.Quantity));
                    products = goals.Count;
                    stocked = goals.Count(g => onHand.GetValueOrDefault(g.Key) >= g.Value);
                }
                var mine = marked[(day, site)].ToList();
                result.Add(new(day, site, products, stocked,
                    mine.Where(p => p.Source == ReplenishmentSites.Hub).Select(p => p.ItemId).Distinct().Count(),
                    mine.Where(p => p.Source != ReplenishmentSites.Hub).Select(p => p.ItemId).Distinct().Count()));
            }
        return result.ToArray();
    }
}
