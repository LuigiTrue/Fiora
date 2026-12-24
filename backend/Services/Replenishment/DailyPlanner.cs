using System.Text.Json.Serialization;
using Fiora.Domain.Entities;
using Fiora.Models.Analytics;

namespace Fiora.Services.Replenishment;

/// <summary>Estoques da reposição: os que recebem (997, 998) e os que entregam (1059, CAF e Almoxarifado).</summary>
public static class ReplenishmentSites
{
    public const string Pharmacy = ConsumptionSectors.Pharmacy;
    public const string Surgical = ConsumptionSectors.Surgical;
    public const string Hub = SupplyLocations.Hub;
    public const string Caf = Location.CafCode;
    public const string Warehouse = Location.WarehouseCode;
    public static readonly string[] Destinations = [Pharmacy, Surgical];
    public static readonly string[] All = [Pharmacy, Surgical, Hub, Caf, Warehouse];

    /// <summary>Quem entrega o que falta no 1059: a CAF, para medicamentos e soros; o Almoxarifado, para materiais.</summary>
    public static string? SupplierOf(ProductKind? kind) => kind switch
    {
        ProductKind.Material => Warehouse,
        ProductKind.Medication or ProductKind.Solution => Caf,
        _ => null,
    };
}

/// <summary>
/// <c>Replenish</c>: repor, com origem para tudo; <c>Partial</c>: parte sem saldo em nenhuma origem; <c>NoStock</c>: nenhuma
/// origem tem saldo; <c>Separated</c>: tudo separado; <c>Stocked</c>: abastecido para a cobertura; <c>NoConsumption</c>: sem
/// consumo atribuído nem mínimo; <c>UnitMismatch</c>: o consumo veio em outra unidade e não há mínimo; <c>Unavailable</c>: a
/// origem (ou, no pedido do 1059, um dos destinos) está fora do acesso de quem consulta, e não há como sugerir quantidade.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<ReplenishmentStatus>))]
public enum ReplenishmentStatus { Replenish, Partial, NoStock, Separated, Stocked, NoConsumption, UnitMismatch, Unavailable }

/// <summary>Lote e quantidade. A validade fica vazia no lote informado na separação que não está no espelho.</summary>
public sealed record ReplenishmentLot(string Batch, DateOnly? Expiry, decimal Quantity);

/// <summary>Quem marcou a separação e quando.</summary>
public sealed record ReplenishmentPickView(Guid Id, DateTimeOffset At, string Actor);

/// <summary>
/// Parte da reposição que vem de um estoque: a sugestão pelos lotes FEFO ou, depois de marcada, o que foi separado (com
/// <c>Pick</c>). <c>Source</c> vazio: produto sem tipo, que precisa de classificação para saber se vai à CAF ou ao
/// Almoxarifado. Origem fora do acesso aparece só pelo código, com o que falta e sem lotes.
/// </summary>
public sealed record ReplenishmentLine(string? Source, decimal Quantity, ReplenishmentLot[] Lots, ReplenishmentPickView? Pick);

/// <summary>
/// Produto num estoque da reposição. Consumos são por dia. <c>Target</c> cobre <see cref="DailyPlanner.CoverageDays"/> dias
/// (ou o mínimo manual, se maior); <c>Need</c> é o que falta, arredondado para cima (unidade inteira ou embalagem);
/// <c>Shortfall</c>, o que nenhuma origem tem. <c>ExpiresBy</c>: primeira validade, dentro da cobertura, de um lote do
/// próprio estoque.
/// </summary>
public sealed record DailyProduct(int ItemId, string Code, string Name, string Unit, ProductKind? Kind, bool Review,
    decimal Usable, decimal? Daily, decimal? Annual, decimal? Recent, decimal? Minimum, decimal Target, decimal Need,
    decimal? Coverage, ReplenishmentStatus Status, ReplenishmentLine[] Lines, decimal Shortfall, bool UnitMismatch,
    DateOnly? ExpiresBy);

public sealed record DailySite(string Code, DailyProduct[] Products);

/// <summary>
/// Sugestão do dia para o 997 e o 998. <c>MirrorAt</c>: última importação do espelho (sem ela, nada é calculado).
/// <c>Controlled</c> e <c>Direct</c>: produtos vinculados que ficaram fora (controlados; abastecimento direto no 997).
/// <c>Editable</c>: o usuário pode marcar separações.
/// </summary>
public sealed record DailyPlan(DateOnly Today, DateTime? MirrorAt, int CoverageDays, ConsumptionWindow Consumption,
    DailySite[] Sites, int Controlled, int Direct, bool Editable);

/// <summary>Cálculo da sugestão diária, sem banco: entra o produto com consumo e lotes, saem as linhas por origem.</summary>
public static class DailyPlanner
{
    /// <summary>Quatro plantões de 12 horas.</summary>
    public const int CoverageDays = 2;

    public sealed record Product(int ItemId, string Code, string Name, string Unit, ProductKind? Kind, bool Review, decimal Step,
        IReadOnlyDictionary<string, SiteRate> Rates, IReadOnlyDictionary<string, decimal> Minimums, string[] Destinations)
    {
        /// <summary>Estoques da reposição fora do acesso de quem consulta.</summary>
        public IReadOnlySet<string> Hidden { get; init; } = new HashSet<string>();
        /// <summary>O produto também vai para um destino fora do acesso: o consumo que o 1059 atende não está todo aqui.</summary>
        public bool Elsewhere { get; init; }
    }

    public sealed record Balance(string Site, string Batch, DateOnly Expiry, decimal Quantity);

    public sealed record Pick(Guid Id, string Destination, string Source, decimal Quantity, ReplenishmentLot[] Lots, DateTimeOffset At,
        string Actor);

    /// <summary>
    /// Passo do arredondamento: a embalagem para produto em mL (volume cadastrado ou, sem ele, o único volume do nome);
    /// senão, uma unidade.
    /// </summary>
    public static decimal Step(string unit, string name, decimal? millilitersPerPackage)
    {
        if (!PackagePricing.IsMilliliter(unit)) return 1m;
        if (millilitersPerPackage is > 0) return millilitersPerPackage.Value;
        var volumes = PackagePricing.Volumes(name).Distinct().ToList();
        return volumes.Count == 1 ? volumes[0] : 1m;
    }

    /// <summary>
    /// Planeja o produto nos estoques em que ele está vinculado. Os destinos com menos estoque em relação à meta recebem
    /// primeiro os lotes do 1059; o que faltar vai à CAF (medicamentos e soros) ou ao Almoxarifado (materiais). Separações
    /// ainda não refletidas no espelho saem dos lotes das origens e da necessidade do destino.
    /// </summary>
    public static Dictionary<string, DailyProduct> Plan(Product product, IEnumerable<Balance> balances, IEnumerable<Pick> picks, DateOnly today)
    {
        var lots = balances.ToLookup(b => b.Site);
        var active = picks.ToList();
        var sources = new[] { ReplenishmentSites.Hub, ReplenishmentSites.Caf, ReplenishmentSites.Warehouse }
            .ToDictionary(site => site, site => new LotStock(lots[site], today));
        foreach (var pick in active)
            if (sources.TryGetValue(pick.Source, out var stock)) stock.Remove(pick.Lots, pick.Quantity);
        var supplier = ReplenishmentSites.SupplierOf(product.Kind);
        var states = product.Destinations.Select(site => new State(site, product, lots[site], today))
            .OrderBy(s => s.Fill).ThenBy(s => s.Site, StringComparer.Ordinal).ToList();
        var result = new Dictionary<string, DailyProduct>();
        foreach (var state in states)
        {
            var mine = active.Where(p => p.Destination == state.Site).ToList();
            var lines = new List<ReplenishmentLine>();
            var remaining = state.Need - mine.Sum(p => p.Quantity);
            var hidden = false;
            // O 1059 primeiro; depois a CAF ou o Almoxarifado; sem tipo, o que faltar aguarda a classificação.
            foreach (var source in new[] { ReplenishmentSites.Hub, supplier })
            {
                if (source != null && mine.FirstOrDefault(p => p.Source == source) is { } done)
                {
                    lines.Add(Done(done));
                    continue;
                }
                if (remaining <= 0) continue;
                var quantity = RoundUp(remaining, product.Step);
                if (source != null && product.Hidden.Contains(source))
                {
                    // Sem ver o saldo da origem, só dá para dizer a quem pedir.
                    lines.Add(new(source, quantity, [], null));
                    (remaining, hidden) = (0, true);
                    continue;
                }
                if (source == null)
                {
                    lines.Add(new(null, quantity, [], null));
                    remaining = 0;
                    continue;
                }
                var taken = sources[source].Take(quantity, product.Step);
                var amount = taken.Sum(l => l.Quantity);
                if (amount <= 0) continue;
                lines.Add(new(source, amount, taken.ToArray(), null));
                remaining -= amount;
            }
            // Separação de outra origem (o tipo mudou depois dela, por exemplo) continua valendo.
            lines.AddRange(mine.Where(p => p.Source != ReplenishmentSites.Hub && p.Source != supplier).Select(Done));
            var shortfall = Math.Max(0, remaining);
            result[state.Site] = state.Result(lines.ToArray(), shortfall, mine.Sum(p => p.Quantity), hidden);
        }
        return result;
    }

    public static decimal RoundUp(decimal value, decimal step) => value <= 0 ? 0 : decimal.Ceiling(value / step) * step;

    internal static ReplenishmentLine Done(Pick pick) =>
        new(pick.Source, pick.Quantity, pick.Lots, new ReplenishmentPickView(pick.Id, pick.At, pick.Actor));

    internal static int Rank(ReplenishmentStatus status) => status switch
    {
        ReplenishmentStatus.NoStock => 0,
        ReplenishmentStatus.Partial => 1,
        ReplenishmentStatus.Replenish => 2,
        ReplenishmentStatus.Unavailable => 3,
        ReplenishmentStatus.Separated => 4,
        ReplenishmentStatus.UnitMismatch => 5,
        ReplenishmentStatus.Stocked => 6,
        _ => 7,
    };

    /// <summary>Urgentes primeiro (sem saldo, parcial, repor), depois a menor cobertura e o nome.</summary>
    public static IEnumerable<DailyProduct> Order(IEnumerable<DailyProduct> products) => products
        .OrderBy(p => Rank(p.Status)).ThenBy(p => p.Coverage ?? decimal.MaxValue)
        .ThenBy(p => p.Name, StringComparer.CurrentCulture).ThenBy(p => p.Code, StringComparer.Ordinal);

    private sealed class State
    {
        private readonly Product product;
        private readonly SiteRate rate;
        private readonly decimal? minimum;
        private readonly DateOnly? expiresBy;
        public string Site { get; }
        public decimal Usable { get; }
        public decimal Target { get; }
        public decimal Need { get; }
        /// <summary>Estoque em relação à meta: quem tem menos recebe primeiro.</summary>
        public decimal Fill => Target > 0 ? Usable / Target : decimal.MaxValue;

        public State(string site, Product product, IEnumerable<Balance> balances, DateOnly today)
        {
            this.product = product;
            Site = site;
            rate = product.Rates.GetValueOrDefault(site) ?? SiteRate.Unknown;
            minimum = product.Minimums.TryGetValue(site, out var value) ? value : null;
            var usable = balances.Where(b => b.Expiry >= today && b.Quantity > 0).ToList();
            Usable = usable.Sum(b => b.Quantity);
            expiresBy = usable.Where(b => b.Expiry <= today.AddDays(CoverageDays)).Select(b => (DateOnly?)b.Expiry).Min();
            Target = Math.Max(CoverageDays * (rate.Daily ?? 0), minimum ?? 0);
            Need = Target > Usable ? RoundUp(Target - Usable, product.Step) : 0;
        }

        public DailyProduct Result(ReplenishmentLine[] lines, decimal shortfall, decimal picked, bool hidden)
        {
            var pending = lines.Where(l => l.Pick == null).Sum(l => l.Quantity);
            var status = Need == 0
                ? Target > 0 ? ReplenishmentStatus.Stocked : rate.UnitMismatch ? ReplenishmentStatus.UnitMismatch : ReplenishmentStatus.NoConsumption
                : hidden ? ReplenishmentStatus.Unavailable
                : shortfall == 0 ? pending == 0 ? ReplenishmentStatus.Separated : ReplenishmentStatus.Replenish
                : pending + picked > 0 ? ReplenishmentStatus.Partial : ReplenishmentStatus.NoStock;
            var daily = rate.Daily;
            return new DailyProduct(product.ItemId, product.Code, product.Name, product.Unit, product.Kind, product.Review, Usable,
                Round(daily), Round(rate.Annual), Round(rate.Recent), minimum, Round(Target)!.Value, Need,
                daily is > 0 ? decimal.Round(Usable / daily.Value, 1) : null, status, lines, shortfall, rate.UnitMismatch, expiresBy);
        }

        private static decimal? Round(decimal? value) => value is decimal v ? decimal.Round(v, 3) : null;
    }

    /// <summary>Lotes utilizáveis de uma origem (validade a partir de hoje, saldo positivo), em ordem FEFO.</summary>
    internal sealed class LotStock
    {
        private readonly List<(string Batch, DateOnly Expiry, decimal Quantity)> lots;

        public LotStock(IEnumerable<Balance> balances, DateOnly today) => lots = balances
            .Where(b => b.Expiry >= today && b.Quantity > 0)
            .GroupBy(b => (b.Batch, b.Expiry)).Select(g => (g.Key.Batch, g.Key.Expiry, Quantity: g.Sum(b => b.Quantity)))
            .OrderBy(l => l.Expiry).ThenBy(l => l.Batch, StringComparer.Ordinal).ToList();

        /// <summary>Tira em múltiplos do passo, do lote que vence primeiro.</summary>
        public List<ReplenishmentLot> Take(decimal quantity, decimal step)
        {
            var taken = new List<ReplenishmentLot>();
            for (var i = 0; i < lots.Count && quantity > 0; i++)
            {
                var lot = lots[i];
                var amount = Math.Min(quantity, decimal.Floor(lot.Quantity / step) * step);
                if (amount <= 0) continue;
                taken.Add(new(lot.Batch, lot.Expiry, amount));
                lots[i] = lot with { Quantity = lot.Quantity - amount };
                quantity -= amount;
            }
            return taken;
        }

        /// <summary>Desconta uma separação: dos lotes informados e, o que não casar com nenhum, na ordem FEFO.</summary>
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
            for (var i = 0; i < lots.Count && left > 0; i++)
            {
                var amount = Math.Min(left, lots[i].Quantity);
                lots[i] = lots[i] with { Quantity = lots[i].Quantity - amount };
                left -= amount;
            }
        }
    }
}
