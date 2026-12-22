using System.Data;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Models;
using Fiora.Models.Analytics;
using Fiora.Models.Purchasing;
using Fiora.Services.Implementatios;
using Fiora.Services.Import;
using Fiora.Services.Purchasing;

namespace Fiora.Services.Intelligence;

// Contrato do painel de BI do Início (docs/dashboard-bi.md). Tudo por mestre de família, calculado no servidor.

/// <summary>Atualidade das fontes que alimentam o painel.</summary>
/// <c>CoverageFrom</c> e <c>CoverageTo</c> delimitam o consumo da média da cobertura: do primeiro dia com registro nos
/// últimos 180 até o último importado, ou as 6 competências fechadas na base mensal.
public sealed record DashboardFreshness(DateTime? MirrorAt, DateOnly? ConsumptionThrough, int CoveredDays, bool MonthlyBasis,
    DateOnly? SectorFrom, DateOnly? SectorTo, int UnitMismatch, DateOnly? CoverageFrom, DateOnly? CoverageTo);

/// <summary>Limiares em uso, para a tela explicar cada bloco sem repetir regra.</summary>
public sealed record DashboardRules(int CriticalDays, int UrgentDays, int WindowDays, int HorizonDays, int SlowCoverageDays,
    int SlowWindowDays, decimal Concentration, int ExpiryDays, int CoverageDays);

public sealed record DashboardKpis(int Critical, int Urgent, int Rupture, decimal? IdleValue, int IdleItems, int IdleUnpriced,
    int Transfers, int TransferProducts);

/// <summary>Produto com cobertura abaixo do limite crítico.</summary>
public sealed record CriticalProduct(int ItemId, string Code, string Name, string Unit, string Category, decimal Stock,
    decimal DailyAverage, decimal Coverage, DateOnly? RuptureOn, decimal Incoming, DateOnly? NextDelivery, decimal LateQuantity,
    string? Abc, XyzCriticality? Xyz, bool MonthlyBasis);

/// <summary>Produto que zera em até 180 dias mesmo contando as SCs com entrega prevista, fora da lista de críticos.</summary>
public sealed record RuptureProduct(int ItemId, string Code, string Name, string Unit, string Category, decimal Stock,
    decimal DailyRate, DateOnly RuptureOn, int Days, int Month, decimal Incoming, decimal LateQuantity, string? Abc, XyzCriticality? Xyz);

/// <summary>Janela de 30 dias da projeção (Mês 1 a Mês 6) e quantos produtos zeram nela.</summary>
public sealed record RuptureWindow(int Month, DateOnly From, DateOnly To, int Products);

/// <summary>Produto de baixo giro com estoque: cobertura acima de 180 dias ou sem consumo em 6 meses.</summary>
public sealed record SlowProduct(int ItemId, string Code, string Name, string Unit, string Category, decimal Stock, decimal? Value,
    bool PartialValue, decimal DailyAverage, decimal? Coverage, DateOnly? LastConsumption, decimal ExpiringQuantity,
    decimal? ExpiringValue, DateOnly? NextExpiry, string? Abc);

/// <summary>Saldo que deveria estar em outro estoque, com a regra que levou à sugestão.</summary>
public sealed record TransferSuggestion(int ItemId, string Code, string Name, string Unit, string FromCode, string FromName,
    decimal Quantity, string ToCode, string ToName, string Rule, string Reason);

/// <summary>Produto crítico que alguém retirou da lista. Volta sozinho em <c>ReturnsOn</c>.</summary>
public sealed record DismissedProduct(CriticalProduct Product, string? Reason, string By, DateTimeOffset At, DateOnly ReturnsOn);

public sealed record HomePanel(DateOnly Today, DashboardFreshness Freshness, DashboardRules Rules, DashboardKpis Kpis,
    IReadOnlyList<CriticalProduct> Critical, IReadOnlyList<DismissedProduct> Dismissed, IReadOnlyList<RuptureProduct> Rupture, IReadOnlyList<RuptureWindow> RuptureWindows,
    IReadOnlyList<SlowProduct> Slow, IReadOnlyList<TransferSuggestion> Transfers);

// Entradas do cálculo, já lidas do banco. Permitem testar as regras com dados sintéticos sem PostgreSQL.
public sealed record DashboardItem(int Id, string Code, string Name, string Unit, ItemType Type, bool Active, decimal? Milliliters,
    XyzCriticality? Criticality, bool DirectTo997);
public sealed record DashboardLocation(string Code, string Name, PurchaseStockRole? Role);
public sealed record DashboardBalance(int ItemId, string Location, decimal Quantity, DateOnly Expiry);
public sealed record DashboardUsage(int ItemId, decimal Sum90, decimal Sum30, decimal Sum180, DateOnly? LastPositive);
public sealed record DashboardMonth(int ItemId, DateOnly Month, decimal Quantity, int Days, string? ReportUnit);
/// <summary>Saldo de uma SC aberta do produto. Sem <c>Expected</c>, a entrega ainda não tem data combinada e não entra na projeção.</summary>
public sealed record DashboardOrder(int ItemId, string Number, decimal Remaining, DateOnly? Expected, string? Supplier = null, decimal Quantity = 0,
    decimal Received = 0, DateOnly? Deadline = null)
{
    /// <summary>Data que diz se atrasou: a prevista ou, sem ela, a máxima da SC.</summary>
    public DateOnly? Due => Expected ?? Deadline;
}
public sealed record DashboardSector(string ProductCode, string SectorCode, string SectorName, decimal Quantity);
public sealed record DashboardExpiry(string Code, decimal Quantity, decimal? Value, DateOnly Expiry, string? Batch = null);

/// <summary>Destino sugerido para o saldo guardado fora do lugar, com a regra que levou à sugestão.</summary>
public sealed record TransferTarget(string To, string Rule, string Reason);

/// <summary>
/// Situação de um mestre pelas regras do painel. O Início e a ficha do produto usam o mesmo cálculo, para os números
/// baterem entre as telas. <c>Stock</c> é o saldo utilizável nos estoques do pedido (informativo e base das transferências);
/// <c>Total</c>, o saldo válido em todos os locais, base da cobertura, da ruptura e do baixo giro. Cobertura e ruptura ficam
/// vazias sem consumo ou com unidade divergente.
/// </summary>
public sealed record ProductState(int MasterId, IReadOnlyList<int> Members, decimal Average180, decimal Average90, decimal Average30, decimal Rate,
    bool MonthlyBasis, decimal Sum180, DateOnly? LastPositive, bool CompatibleUnit, IReadOnlyList<DashboardBalance> Valid,
    IReadOnlyList<DashboardBalance> Usable, decimal Stock, decimal Total, decimal? Coverage, DateOnly? RuptureOn,
    IReadOnlyList<DashboardOrder> Orders, IReadOnlyList<DashboardOrder> Incoming, IReadOnlyList<DashboardOrder> Late, bool Idle, decimal? Value, bool PartialValue,
    IReadOnlyList<DashboardExpiry> Expiry, TransferTarget? Target);

/// <summary>Um dia da projeção: saldo ao fim do dia, o que chegou, o que venceu sem uso e o consumo que faltou.</summary>
public sealed record ProjectionDay(DateOnly Date, decimal Stock, decimal Arriving, decimal Expired, decimal Unmet);

public sealed record HomeData(DateOnly Today, DateTime? MirrorAt, DateOnly? Through, int Covered90, int Covered30,
    IReadOnlyList<DashboardItem> Items, ProductFamilies Families, IReadOnlyList<DashboardLocation> Locations,
    IReadOnlyList<DashboardBalance> Balances, IReadOnlyList<DashboardUsage> Usage, IReadOnlyList<DashboardMonth> Months,
    IReadOnlyList<DashboardOrder> Orders, IReadOnlyList<DashboardSector> Sectors, DateOnly? SectorFrom, DateOnly? SectorTo,
    IReadOnlyList<DashboardExpiry> Expiry, IReadOnlyDictionary<string, string> Abc, Func<string, decimal?> Price,
    IReadOnlyDictionary<int, int>? Linked = null, int Covered180 = 0, DateOnly? CoverageFrom = null)
{
    /// <summary>As SCs abertas de onde saiu <see cref="Orders"/>, para as telas que mostram a SC inteira.</summary>
    public IReadOnlyList<OpenSolicitationLine> Solicitations { get; init; } = [];
}

public sealed partial class HomeDashboardService(IDbContextFactory<AppDbContext> factory, TimeProvider clock)
{
    public async Task<HomePanel> ReadAsync(CancellationToken token)
    {
        var today = ReportCalendar.Today(clock);
        await using var db = await factory.CreateDbContextAsync(token);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        var data = await LoadAsync(db, today, token);
        var dismissals = await CriticalDismissals.ActiveAsync(db, today, token);
        await tx.CommitAsync(token);
        return Build(data, dismissals);
    }

    /// <summary>
    /// Lê as entradas do cálculo. Com <paramref name="only"/>, restringe produtos, saldos, consumo, pedidos, setores e
    /// validade a esses itens (a ficha lê só a família); a curva ABC e os dias cobertos continuam globais.
    /// </summary>
    internal static async Task<HomeData> LoadAsync(AppDbContext db, DateOnly today, CancellationToken token, int[]? only = null)
    {
        var families = await ProductFamilies.LoadAsync(db, token);
        var items = await db.Items.AsNoTracking().Where(i => only == null || only.Contains(i.Id)).Select(i => new DashboardItem(i.Id, i.Code, i.Name, i.Unit, i.ItemType, i.IsActive,
            i.CatalogSettings != null ? i.CatalogSettings.MillilitersPerPackage : null,
            i.CriticalityChanges.OrderByDescending(h => h.Version).Select(h => h.Criticality).FirstOrDefault(),
            db.Set<StockExportRule>().Any(r => r.ItemId == i.Id && r.DirectTo997 == true))).ToListAsync(token);
        var locations = await db.Locations.AsNoTracking().Select(l => new DashboardLocation(l.Code, l.Name, l.PurchaseRole)).ToListAsync(token);
        var balances = (await db.StockBalances.AsNoTracking().Where(b => b.Quantity > 0 && (only == null || only.Contains(b.ItemId)))
                .Select(b => new { b.ItemId, Location = b.Location.Code, b.Quantity, b.Batch.Validity }).ToListAsync(token))
            .Select(b => new DashboardBalance(b.ItemId, b.Location, b.Quantity, DateOnly.FromDateTime(b.Validity))).ToList();
        var mirrorAt = await db.StockBalances.MaxAsync(b => (DateTime?)b.UpdatedAt, token);

        var through = await db.DailyConsumptions.Where(d => d.Date <= today).MaxAsync(d => (DateOnly?)d.Date, token);
        List<DashboardUsage> usage = [];
        int covered90 = 0, covered30 = 0, covered180 = 0;
        DateOnly? coverageFrom = null;
        if (through is DateOnly last)
        {
            var s180 = last.AddDays(-(StockRules.SlowWindowDays - 1));
            var s90 = last.AddDays(-(StockRules.AverageWindowDays - 1));
            var s30 = last.AddDays(-29);
            usage = await db.DailyConsumptions.AsNoTracking().Where(d => d.Date >= s180 && d.Date <= last && (only == null || only.Contains(d.ItemId)))
                .GroupBy(d => d.ItemId)
                .Select(g => new DashboardUsage(g.Key, g.Sum(d => d.Date >= s90 ? d.Quantity : 0m), g.Sum(d => d.Date >= s30 ? d.Quantity : 0m),
                    g.Sum(d => d.Quantity), g.Max(d => d.Quantity > 0 ? (DateOnly?)d.Date : null))).ToListAsync(token);
            covered180 = await db.DailyConsumptions.Where(d => d.Date >= s180 && d.Date <= last).Select(d => d.Date).Distinct().CountAsync(token);
            coverageFrom = await db.DailyConsumptions.Where(d => d.Date >= s180 && d.Date <= last).MinAsync(d => (DateOnly?)d.Date, token);
            covered90 = await db.DailyConsumptions.Where(d => d.Date >= s90 && d.Date <= last).Select(d => d.Date).Distinct().CountAsync(token);
            covered30 = await db.DailyConsumptions.Where(d => d.Date >= s30 && d.Date <= last).Select(d => d.Date).Distinct().CountAsync(token);
        }

        var current = new DateOnly(today.Year, today.Month, 1);
        var firstKey = Key(current.AddMonths(-StockRules.FallbackMonths));
        var currentKey = Key(current);
        var months = await db.MonthlyConsumptions.AsNoTracking()
            .Where(m => m.IsComplete && m.Year * 12 + m.Month >= firstKey && m.Year * 12 + m.Month < currentKey && (only == null || only.Contains(m.ItemId)))
            .Select(m => new { m.ItemId, m.Year, m.Month, m.TotalQuantity, m.RecordedDays, m.ReportUnit }).ToListAsync(token);

        var solicitations = await OpenSolicitations.ReadAsync(db, today, token);
        var orders = OpenSolicitations.ByItem(solicitations, items.Select(i => (i.Id, i.Code))).SelectMany(g => g.Select(l =>
            new DashboardOrder(g.Key, l.Number, l.Missing, l.Expected, l.Supplier, l.Requested, l.Received, l.Deadline))).ToList();

        // Seis competências de consumo por setor terminando na mais recente importada.
        var sectorTo = await db.SectorConsumptions.MaxAsync(c => (DateOnly?)c.ReferenceMonth, token);
        DateOnly? sectorFrom = sectorTo?.AddMonths(-(StockRules.TransferWindowMonths - 1));
        var memberCodes = only == null ? null : families.Expand(items.Select(i => i.Code));
        var sectors = sectorTo is null ? [] : await db.SectorConsumptions.AsNoTracking()
            .Where(c => c.ReferenceMonth >= sectorFrom && c.ReferenceMonth <= sectorTo && (memberCodes == null || memberCodes.Contains(c.ProductCode)))
            .Select(c => new DashboardSector(c.ProductCode, c.SectorCode, c.SectorName, c.Quantity)).ToListAsync(token);

        var horizon = await StockExpiryRiskService.GetHorizonAsync(db, today, null, token);
        var expiry = horizon.Lots.Where(l => memberCodes == null || memberCodes.Contains(l.Lot.Code))
            .Select(l => new DashboardExpiry(l.Lot.Code, l.Lot.QuantityAtRisk, l.Value, l.Lot.Expiry, l.Lot.BatchNumber)).ToList();
        var abc = (await AbcXyzService.ClassesAsync(db, today, token))?.Classes ?? new Dictionary<string, string>();

        var stocked = balances.Select(b => b.ItemId).ToHashSet();
        var codes = items.Where(i => stocked.Contains(i.Id)).Select(i => i.Code).Distinct().ToArray();
        var costs = await InventoryCosts.ReadAsync(db, codes, today, token);
        var linked = (await StockLinks.ReadAsync(db, token, only)).GroupBy(l => l.ItemId).ToDictionary(g => g.Key, g => g.Count());
        return new(today, mirrorAt, through, covered90, covered30, items, families, locations, balances, usage,
            months.Select(m => new DashboardMonth(m.ItemId, new DateOnly(m.Year, m.Month, 1), m.TotalQuantity, m.RecordedDays, m.ReportUnit)).ToList(),
            orders, sectors, sectorFrom, sectorTo, expiry, abc, code => costs.UnitPrice(code, current), linked, covered180, coverageFrom)
            { Solicitations = solicitations };
    }

    private static int Key(DateOnly month) => month.Year * 12 + month.Month;

    [GeneratedRegex(@"(^|\W)(dietas?|f[oó]rmulas?|nutri[cç][aã]o)($|\W)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Nutrition();

    [GeneratedRegex(@"(^|\W)entera(l|is)($|\W)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Enteral();

    private sealed class Lot(DateOnly expiry, decimal quantity)
    {
        public DateOnly Expiry { get; } = expiry;
        public decimal Quantity { get; set; } = quantity;
    }

    /// <summary>
    /// Projeção diária do saldo: entram as SCs na data prevista de entrega, sai o consumo diário pelos lotes que vencem
    /// primeiro (FEFO) e o que vence antes de ser usado se perde. Retorna o primeiro dia em que o saldo não cobre o consumo.
    /// </summary>
    public static DateOnly? Project(IEnumerable<(decimal Quantity, DateOnly Expiry)> lots, IEnumerable<(decimal Quantity, DateOnly Arrival)> incoming,
        decimal rate, DateOnly today, int horizon) =>
        rate <= 0 ? null : Simulate(lots, incoming, rate, today, horizon).RuptureOn;

    /// <summary>
    /// A mesma projeção de <see cref="Project"/>, dia a dia até o horizonte: depois da ruptura o saldo fica em zero até a
    /// próxima entrega. A ficha do produto desenha a curva com estes dias.
    /// </summary>
    public static (DateOnly? RuptureOn, IReadOnlyList<ProjectionDay> Days) Simulate(IEnumerable<(decimal Quantity, DateOnly Expiry)> lots,
        IEnumerable<(decimal Quantity, DateOnly Arrival)> incoming, decimal rate, DateOnly today, int horizon)
    {
        var stock = lots.Where(l => l.Quantity > 0).OrderBy(l => l.Expiry).Select(l => new Lot(l.Expiry, l.Quantity)).ToList();
        var arrivals = incoming.Where(i => i.Quantity > 0).GroupBy(i => i.Arrival).ToDictionary(g => g.Key, g => g.Sum(i => i.Quantity));
        var days = new List<ProjectionDay>(horizon);
        DateOnly? rupture = null;
        for (var day = 0; day < horizon; day++)
        {
            var date = today.AddDays(day);
            var arriving = arrivals.GetValueOrDefault(date);
            if (arriving > 0) stock.Add(new Lot(DateOnly.MaxValue, arriving));
            var expired = stock.Where(l => l.Expiry < date).Sum(l => l.Quantity);
            stock.RemoveAll(l => l.Expiry < date);
            var need = Math.Max(0, rate);
            foreach (var lot in stock)
            {
                var take = Math.Min(lot.Quantity, need);
                lot.Quantity -= take;
                need -= take;
                if (need == 0) break;
            }
            stock.RemoveAll(l => l.Quantity == 0);
            if (need > 0) rupture ??= date;
            days.Add(new(date, stock.Sum(l => l.Quantity), arriving, expired, need));
        }
        return (rupture, days);
    }

    private sealed record Rates(decimal Average180, decimal Average90, decimal Average30, decimal Sum180, bool Monthly, DateOnly? LastPositive);

    /// <summary>Consultas do cálculo montadas uma vez para todos os mestres.</summary>
    private sealed class Context
    {
        public Context(HomeData d)
        {
            Data = d;
            Scope = new PurchaseScope(d.Locations.GroupBy(l => l.Code).ToDictionary(g => g.Key, g => g.First().Role));
            ById = d.Items.ToDictionary(i => i.Id);
            Usage = d.Usage.ToDictionary(u => u.ItemId);
            Months = d.Months.ToLookup(m => m.ItemId);
            Balances = d.Balances.ToLookup(b => b.ItemId);
            Orders = d.Orders.ToLookup(o => o.ItemId);
            Daily = d.Through.HasValue && d.Covered90 >= StockRules.MinimumCoveredDays;
            Expiry = d.Expiry.GroupBy(e => d.Families.MasterOf(e.Code)).ToDictionary(g => g.Key, g => g.ToList());
            Concentration = HomeDashboardService.Concentration(d, d.Families);
            // O espelho de estoque inativa o item que não vem no relatório (saldo zerado). Item inativo com consumo nos
            // últimos 6 meses continua no painel: sem saldo e com média, ele é o mais crítico de todos (decisão de 21/12/2026).
            var consumed = Daily
                ? d.Usage.Where(u => u.Sum180 > 0).Select(u => u.ItemId).ToHashSet()
                : d.Months.Where(m => m.Quantity > 0).Select(m => m.ItemId).ToHashSet();
            Masters = d.Items.Where(i => i.Active || consumed.Contains(i.Id)).Select(i => d.Families.MasterOf(i.Id)).Distinct()
                .Where(ById.ContainsKey).ToList();
        }
        public HomeData Data { get; }
        public PurchaseScope Scope { get; }
        public Dictionary<int, DashboardItem> ById { get; }
        public Dictionary<int, DashboardUsage> Usage { get; }
        public ILookup<int, DashboardMonth> Months { get; }
        public ILookup<int, DashboardBalance> Balances { get; }
        public ILookup<int, DashboardOrder> Orders { get; }
        public bool Daily { get; }
        public Dictionary<string, List<DashboardExpiry>> Expiry { get; }
        public Dictionary<string, Dominant> Concentration { get; }
        public List<int> Masters { get; }
    }

    /// <summary>Situação de um mestre pelas regras do painel, para a ficha do produto.</summary>
    public static ProductState Evaluate(HomeData d, int masterId) => Evaluate(new Context(d), masterId);

    /// <summary>Situação de todos os mestres do painel de uma vez, para as telas que listam produtos (Itens em estoque).</summary>
    public static IReadOnlyList<(DashboardItem Item, ProductState State)> States(HomeData d)
    {
        var c = new Context(d);
        return c.Masters.Select(id => (c.ById[id], Evaluate(c, id))).ToList();
    }

    private static ProductState Evaluate(Context c, int id)
    {
        var d = c.Data;
        var info = c.ById[id];
        var members = d.Families.MembersOf(id);
        var rates = Rate(members, c.Usage, c.Months, c.Daily, d.Covered180, d.Covered90, d.Covered30);
        var reports = members.SelectMany(m => c.Months[m]).Select(m => m.ReportUnit).Where(u => !string.IsNullOrWhiteSpace(u)).ToList();
        var compatible = reports.All(u => FamilyMatching.SameUnit(u!, info.Unit));
        var valid = members.SelectMany(m => c.Balances[m]).Where(b => b.Expiry >= d.Today).ToList();
        var usable = valid.Where(b => c.Scope.Counts(b.Location)).ToList();
        var stock = usable.Sum(b => b.Quantity);
        var open = members.SelectMany(m => c.Orders[m]).ToList();
        // Em trânsito com data: só isso entra na projeção. SC sem data combinada, ou com a data vencida, não conta como chegada.
        var incoming = open.Where(o => o.Expected >= d.Today).ToList();
        var late = open.Where(o => o.Due < d.Today).ToList();
        // Projeção: a maior média entre 30 e 90 dias; sem consumo nos 90, a de 6 meses (a mesma da cobertura).
        var rate = Math.Max(rates.Average30, rates.Average90) is var recent && recent > 0 ? recent : rates.Average180;
        // Cobertura e ruptura: estoque válido em todos os locais, onde quer que esteja guardado (decisão de 19/12/2026).
        // Antes só os estoques do pedido de compras contavam, e produto guardado em setor ou em estoque sem marcação
        // aparecia com cobertura zero mesmo com saldo.
        var total = valid.Sum(b => b.Quantity);
        decimal? coverage = null;
        DateOnly? ruptureOn = null;
        // Cobertura pela média de 6 meses (decisão de 21/12/2026).
        if (rates.Average180 > 0 && compatible)
        {
            coverage = total / rates.Average180;
            ruptureOn = Project(valid.Select(b => (b.Quantity, b.Expiry)), incoming.Select(o => (o.Remaining, o.Expected!.Value)),
                rate, d.Today, StockRules.RuptureHorizonDays);
        }

        // Baixo giro: estoque válido em todos os locais, valorizado pelo preço de cada filho.
        var idle = rates.Sum180 <= 0 || (rates.Average90 > 0 && total / rates.Average90 > StockRules.SlowCoverageDays);
        decimal value = 0;
        var partial = false;
        foreach (var member in valid.GroupBy(b => b.ItemId))
        {
            var price = d.Price(c.ById[member.Key].Code);
            if (price is null) partial = true;
            else value += member.Sum(b => b.Quantity) * price.Value;
        }
        // Produto vinculado a dois ou mais estoques mora em todos eles: não há transferência a sugerir (decisão de 17/12/2026).
        var spread = members.Any(m => d.Linked?.GetValueOrDefault(m) >= 2);
        var target = spread ? null : Target(info, members.Select(m => c.ById[m]), c.Concentration.GetValueOrDefault(info.Code), d.Locations);
        return new(id, members, rates.Average180, rates.Average90, rates.Average30, rate, rates.Monthly, rates.Sum180, rates.LastPositive, compatible, valid,
            usable, stock, total, coverage, ruptureOn, open, incoming, late, idle, partial && value == 0 ? null : Round(value, 2), partial,
            c.Expiry.GetValueOrDefault(info.Code) ?? [], target);
    }

    public static HomePanel Build(HomeData d, IReadOnlyDictionary<int, CriticalDismissal>? dismissals = null)
    {
        var c = new Context(d);
        var names = d.Locations.GroupBy(l => l.Code).ToDictionary(g => g.Key, g => g.First().Name);
        var critical = new List<CriticalProduct>();
        var dismissed = new List<DismissedProduct>();
        var rupture = new List<RuptureProduct>();
        var slow = new List<SlowProduct>();
        var transfers = new List<TransferSuggestion>();
        var unitMismatch = 0;
        foreach (var id in c.Masters)
        {
            var s = Evaluate(c, id);
            var info = c.ById[id];
            var category = ItemTypeLabels.GetLabel(info.Type);
            var abc = d.Abc.GetValueOrDefault(info.Code);
            var incoming = s.Incoming.Sum(o => o.Remaining);
            var late = s.Late.Sum(o => o.Remaining);
            if (s.Average180 > 0 && !s.CompatibleUnit) unitMismatch++;
            else if (s.Coverage is decimal coverage)
            {
                if (coverage < StockRules.CriticalCoverageDays)
                {
                    var row = new CriticalProduct(id, info.Code, info.Name, info.Unit, category, s.Total, Round(s.Average180), Round(coverage), s.RuptureOn,
                        incoming, s.Incoming.Select(o => o.Expected).Min(), late, abc, info.Criticality, s.MonthlyBasis);
                    if (dismissals?.GetValueOrDefault(id) is { } removed) dismissed.Add(new(row, removed.Reason, removed.DismissedBy, removed.DismissedAt, removed.ReturnsOn));
                    else critical.Add(row);
                }
                else if (s.RuptureOn is DateOnly on)
                {
                    var days = on.DayNumber - d.Today.DayNumber;
                    rupture.Add(new(id, info.Code, info.Name, info.Unit, category, s.Total, Round(s.Rate), on, days,
                        Math.Min(StockRules.RuptureWindows, days / StockRules.RuptureWindowDays + 1), incoming, late, abc, info.Criticality));
                }
            }

            if (s.Total > 0 && s.Idle)
            {
                var risk = s.Expiry;
                slow.Add(new(id, info.Code, info.Name, info.Unit, category, s.Total, s.Value, s.PartialValue,
                    Round(s.Average90), s.Average90 > 0 ? Round(s.Total / s.Average90) : null, s.LastPositive,
                    risk.Sum(r => r.Quantity), risk.Any(r => r.Value.HasValue) ? Round(risk.Sum(r => r.Value ?? 0), 2) : null,
                    risk.Count > 0 ? risk.Min(r => r.Expiry) : null, abc));
            }

            // Transferência: uma regra por produto, aplicada a cada estoque do pedido que guarda o saldo em outro lugar.
            if (s.Target is { } target)
                foreach (var source in s.Usable.Where(b => b.Location != target.To).GroupBy(b => b.Location).OrderBy(g => g.Key, StringComparer.Ordinal))
                    transfers.Add(new(id, info.Code, info.Name, info.Unit, source.Key, names.GetValueOrDefault(source.Key, source.Key),
                        source.Sum(b => b.Quantity), target.To, names.GetValueOrDefault(target.To, target.To), target.Rule, target.Reason));
        }

        var windows = Enumerable.Range(1, StockRules.RuptureWindows).Select(m => new RuptureWindow(m,
            d.Today.AddDays((m - 1) * StockRules.RuptureWindowDays), d.Today.AddDays(m * StockRules.RuptureWindowDays - 1),
            rupture.Count(r => r.Month == m))).ToList();
        var rulesOrder = new[] { "Controlado", "Abastecimento direto no 997", "Consumo concentrado", "Tipo do produto" };
        return new(d.Today,
            Freshness(d, unitMismatch),
            Rules(),
            new(critical.Count, critical.Count(x => x.Coverage < StockRules.UrgentCoverageDays), rupture.Count,
                slow.Any(x => x.Value.HasValue) ? slow.Sum(x => x.Value ?? 0) : null, slow.Count, slow.Count(x => x.PartialValue),
                transfers.Count, transfers.Select(t => t.ItemId).Distinct().Count()),
            critical.OrderBy(x => x.Coverage).ThenBy(x => x.Name, StringComparer.Ordinal).ToList(),
            dismissed.OrderBy(x => x.ReturnsOn).ThenBy(x => x.Product.Name, StringComparer.Ordinal).ToList(),
            rupture.OrderBy(x => x.RuptureOn).ThenBy(x => x.Name, StringComparer.Ordinal).ToList(), windows,
            slow.OrderByDescending(x => x.Value ?? -1).ThenByDescending(x => x.Stock).ThenBy(x => x.Name, StringComparer.Ordinal).ToList(),
            transfers.OrderBy(t => Array.IndexOf(rulesOrder, t.Rule)).ThenBy(t => t.Name, StringComparer.Ordinal).ThenBy(t => t.FromCode, StringComparer.Ordinal).ToList());
    }

    /// <summary>Limiares em uso, devolvidos ao cliente para explicar cada bloco.</summary>
    public static DashboardRules Rules() => new(StockRules.CriticalCoverageDays, StockRules.UrgentCoverageDays, StockRules.AverageWindowDays,
        StockRules.RuptureHorizonDays, StockRules.SlowCoverageDays, StockRules.SlowWindowDays, StockRules.TransferConcentration, StockRules.ExpiryAlertDays,
        StockRules.CoverageWindowDays);

    /// <summary>Atualidade das fontes para uma leitura já feita (a ficha mostra a mesma informação do Início).</summary>
    public static DashboardFreshness Freshness(HomeData d, int unitMismatch = 0)
    {
        var monthly = !(d.Through.HasValue && d.Covered90 >= StockRules.MinimumCoveredDays);
        var current = new DateOnly(d.Today.Year, d.Today.Month, 1);
        var (from, to) = monthly
            ? ((DateOnly?)current.AddMonths(-StockRules.FallbackMonths), (DateOnly?)current.AddDays(-1))
            : (d.CoverageFrom ?? d.Through?.AddDays(-(StockRules.CoverageWindowDays - 1)), d.Through);
        return new(d.MirrorAt, d.Through, d.Covered90, monthly, d.SectorFrom, d.SectorTo, unitMismatch, from, to);
    }

    private static decimal Round(decimal value, int digits = 3) => decimal.Round(value, digits, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Médias diárias da família (180, 90 e 30 dias). Com pelo menos 30 dias cobertos pelo diário nos últimos 90, divide
    /// cada soma pelos dias cobertos na janela (dia sem registro conta como zero). Sem isso, as três usam as competências
    /// completas dos últimos 6 meses.
    /// </summary>
    private static Rates Rate(IReadOnlyList<int> members, IReadOnlyDictionary<int, DashboardUsage> usage, ILookup<int, DashboardMonth> months,
        bool daily, int covered180, int covered90, int covered30)
    {
        var rows = members.Select(m => usage.GetValueOrDefault(m)).OfType<DashboardUsage>().ToList();
        var last = rows.Max(r => r.LastPositive);
        var history = members.SelectMany(m => months[m]).GroupBy(m => m.Month)
            .Select(g => (Quantity: g.Sum(m => m.Quantity), Days: g.Max(m => m.Days > 0 ? m.Days : g.Key.AddMonths(1).AddDays(-1).Day))).ToList();
        var monthlyDays = history.Sum(h => h.Days);
        var monthly = monthlyDays > 0 ? Math.Max(0, history.Sum(h => h.Quantity) / monthlyDays) : 0;
        if (!daily) return new(monthly, monthly, monthly, history.Sum(h => h.Quantity), true, last);
        var average90 = Math.Max(0, rows.Sum(r => r.Sum90) / covered90);
        var average30 = covered30 >= 15 ? Math.Max(0, rows.Sum(r => r.Sum30) / covered30) : average90;
        var average180 = covered180 > 0 ? Math.Max(0, rows.Sum(r => r.Sum180) / covered180) : average90;
        return new(average180, average90, average30, rows.Sum(r => r.Sum180), false, last);
    }

    private sealed record Dominant(string SectorName, decimal Share, string Location);

    /// <summary>
    /// Setor que concentra ao menos 90% do consumo de 6 meses da família, quando existe um estoque desse setor:
    /// pelo papel no pedido (Nutrição, CME, Hemodiálise) ou por nome igual ao do setor.
    /// </summary>
    private static Dictionary<string, Dominant> Concentration(HomeData d, ProductFamilies families)
    {
        var result = new Dictionary<string, Dominant>(StringComparer.Ordinal);
        foreach (var product in d.Sectors.GroupBy(s => families.MasterOf(s.ProductCode)))
        {
            var bySector = product.GroupBy(s => s.SectorCode).Select(g => (Name: g.First().SectorName, Quantity: g.Sum(s => s.Quantity)))
                .Where(s => s.Quantity > 0).ToList();
            var total = bySector.Sum(s => s.Quantity);
            if (total <= 0) continue;
            var top = bySector.MaxBy(s => s.Quantity);
            var share = top.Quantity / total;
            if (share < StockRules.TransferConcentration) continue;
            var location = SectorStock(top.Name, d.Locations);
            if (location != null) result[product.Key] = new(top.Name, share, location);
        }
        return result;
    }

    private static string? SectorStock(string sector, IReadOnlyList<DashboardLocation> locations)
    {
        var name = FamilyMatching.Normalize(sector);
        PurchaseStockRole? role = name.Contains("HEMODI") ? PurchaseStockRole.Hemodialysis
            : name.Contains("CME") || name.Contains("ESTERILIZ") || name.Contains("CENTRAL DE MATERIA") ? PurchaseStockRole.Sterilization
            : name.Contains("NUTRI") || name.Contains("LACTARIO") || name.Contains("DIETETIC") ? PurchaseStockRole.Nutrition : null;
        if (role != null) return RoleStock(role.Value, locations);
        return locations.Where(l => l.Role is not (PurchaseStockRole.Kit or PurchaseStockRole.Purchase) && FamilyMatching.Normalize(l.Name) == name)
            .Select(l => l.Code).Order(StringComparer.Ordinal).FirstOrDefault();
    }

    /// <summary>
    /// Estoque do setor para onde o saldo deve ir. Vale o papel antigo de setor, quando gravado; sem ele, o estoque do setor
    /// no padrão antigo (Nutrição 1137, CME 1055, Hemodiálise 2390), se existir. Desde 17/12/2026 o papel de setor não se
    /// grava mais: o setor passou a marcar produtos no estoque, e a transferência continua a apontar para o estoque dele.
    /// </summary>
    private static string? RoleStock(PurchaseStockRole role, IReadOnlyList<DashboardLocation> locations)
    {
        var saved = locations.Where(l => l.Role == role).Select(l => l.Code).Order(StringComparer.Ordinal).FirstOrDefault();
        if (saved != null || PurchaseScope.SectionOf(role) is not int section) return saved;
        var legacy = PurchaseScope.LegacySectorCodes[section];
        return locations.Any(l => l.Code == legacy) ? legacy : null;
    }

    /// <summary>Destino sugerido: controlado ou "direto no 997" vai ao 997; depois consumo concentrado; por fim o tipo.</summary>
    private static TransferTarget? Target(DashboardItem master, IEnumerable<DashboardItem> members, Dominant? dominant,
        IReadOnlyList<DashboardLocation> locations)
    {
        var pharmacy = locations.Any(l => l.Code == StockRules.PharmacyStockCode) ? StockRules.PharmacyStockCode : null;
        if (pharmacy != null && master.Type == ItemType.Controlled)
            return new(pharmacy, "Controlado", "Medicamento controlado: a guarda fica no 997.");
        if (pharmacy != null && members.Any(m => m.DirectTo997))
            return new(pharmacy, "Abastecimento direto no 997", "O cadastro marca abastecimento direto no 997.");
        if (dominant != null)
            return new(dominant.Location, "Consumo concentrado",
                $"{decimal.Round(dominant.Share * 100, 0, MidpointRounding.AwayFromZero)}% do consumo de 6 meses é do setor {dominant.SectorName}.");
        (PurchaseStockRole Role, string Reason)? byType = master.Type switch
        {
            ItemType.HemodialysisDevicesAndSupplies or ItemType.HemodialysisBaseConcentrate or ItemType.HemodialysisAcidSolution =>
                (PurchaseStockRole.Hemodialysis, "Insumo de hemodiálise: fica no estoque da Hemodiálise."),
            ItemType.SterilizationAndProcessControl => (PurchaseStockRole.Sterilization, "Controle de esterilização: fica no estoque da CME."),
            ItemType.ClinicalNutritionAndFormulas when Nutrition().IsMatch(master.Name) && Enteral().IsMatch(master.Name) =>
                (PurchaseStockRole.Nutrition, "Dieta enteral: fica no estoque da Nutrição."),
            _ => null
        };
        if (byType is { } type && RoleStock(type.Role, locations) is string stock) return new(stock, "Tipo do produto", type.Reason);
        return null;
    }
}
