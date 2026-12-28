using System.Data;
using System.Text.Json.Serialization;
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
using Fiora.Services.Replenishment;

namespace Fiora.Services.Intelligence;

// Contrato do painel de BI do Início (docs/dashboard-bi.md). Tudo por mestre de família, calculado no servidor.

/// <summary>Atualidade das fontes que alimentam o painel.</summary>
/// <c>CoverageFrom</c> e <c>CoverageTo</c> delimitam o consumo da média da cobertura: do primeiro dia com registro nos
/// últimos 90 até o último importado, ou as 3 competências fechadas na base mensal.
public sealed record DashboardFreshness(DateTime? MirrorAt, DateOnly? ConsumptionThrough, int CoveredDays, bool MonthlyBasis,
    DateOnly? SectorFrom, DateOnly? SectorTo, int UnitMismatch, DateOnly? CoverageFrom, DateOnly? CoverageTo);

/// <summary>Limiares em uso, para a tela explicar cada bloco sem repetir regra.</summary>
public sealed record DashboardRules(int CriticalDays, int UrgentDays, int WindowDays, int HorizonDays, int SlowCoverageDays,
    int SlowWindowDays, decimal Concentration, int ExpiryDays, int CoverageDays, int RecurringWeeks);

public sealed record DashboardKpis(int Critical, int Urgent, int Rupture, decimal? IdleValue, int IdleItems, int IdleUnpriced,
    int Transfers, int TransferProducts)
{
    /// <summary>
    /// Produtos com consumo que também estão em estoque fora do acesso: sem o saldo inteiro, não entram em críticos, ruptura nem
    /// em baixo giro.
    /// </summary>
    public int Shared { get; init; }
}

/// <summary>O que pôs o produto na lista de críticos.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<CriticalReason>))]
public enum CriticalReason
{
    /// <summary>Uso recorrente com cobertura abaixo do limite crítico.</summary>
    Cobertura,
    /// <summary>Uso esporádico de produto que não pode faltar, com saldo abaixo do mínimo.</summary>
    Minimo,
    /// <summary>Uso esporádico de produto que não pode faltar, sem saldo.</summary>
    SemEstoque,
}

/// <summary>
/// Linha da lista de críticos ou da lista Sob demanda (nesta, sem <c>Reason</c>). <c>RuptureOn</c> é o dia em que o estoque de
/// hoje acaba, sem contar SC: fica vazia quando o uso é esporádico e ainda há saldo. <c>ActivePeriods</c> de <c>Periods</c>
/// são as semanas com saída (na base mensal, as competências).
/// </summary>
public sealed record CriticalProduct(int ItemId, string Code, string Name, string Unit, string? Type, decimal Stock,
    decimal DailyAverage, decimal? Coverage, DateOnly? RuptureOn, string? Abc, XyzCriticality? Xyz, bool MonthlyBasis, bool Urgent,
    CriticalReason? Reason, int ActivePeriods, int Periods, DateOnly? LastConsumption, decimal? Minimum, string? MinimumStock, bool Kit)
{
    /// <summary>Base do tipo em vigor, que separa o PDF em medicamentos e materiais. Vazio sem tipo.</summary>
    public ProductKind? Kind { get; init; }
}

/// <summary>Produto que zera em até 180 dias mesmo contando as SCs com entrega prevista, fora da lista de críticos.</summary>
public sealed record RuptureProduct(int ItemId, string Code, string Name, string Unit, string? Type, decimal Stock,
    decimal DailyRate, DateOnly RuptureOn, int Days, int Month, decimal Incoming, decimal LateQuantity, string? Abc, XyzCriticality? Xyz);

/// <summary>Janela de 30 dias da projeção (Mês 1 a Mês 6) e quantos produtos zeram nela.</summary>
public sealed record RuptureWindow(int Month, DateOnly From, DateOnly To, int Products);

/// <summary>Produto de baixo giro com estoque: cobertura acima de 180 dias ou sem consumo em 6 meses.</summary>
public sealed record SlowProduct(int ItemId, string Code, string Name, string Unit, string? Type, decimal Stock, decimal? Value,
    bool PartialValue, decimal DailyAverage, decimal? Coverage, DateOnly? LastConsumption, decimal ExpiringQuantity,
    decimal? ExpiringValue, DateOnly? NextExpiry, string? Abc);

/// <summary>Saldo que deveria estar em outro estoque, com a regra que levou à sugestão.</summary>
public sealed record TransferSuggestion(int ItemId, string Code, string Name, string Unit, string FromCode, string FromName,
    decimal Quantity, string ToCode, string ToName, string Rule, string Reason);

/// <summary>Produto crítico que alguém retirou da lista. Volta sozinho em <c>ReturnsOn</c>.</summary>
public sealed record DismissedProduct(CriticalProduct Product, string? Reason, string By, DateTimeOffset At, DateOnly ReturnsOn);

public sealed record HomePanel(DateOnly Today, DashboardFreshness Freshness, DashboardRules Rules, DashboardKpis Kpis,
    IReadOnlyList<CriticalProduct> Critical, IReadOnlyList<CriticalProduct> OnDemand, IReadOnlyList<DismissedProduct> Dismissed,
    IReadOnlyList<RuptureProduct> Rupture, IReadOnlyList<RuptureWindow> RuptureWindows,
    IReadOnlyList<SlowProduct> Slow, IReadOnlyList<TransferSuggestion> Transfers);

// Entradas do cálculo, já lidas do banco. Permitem testar as regras com dados sintéticos sem PostgreSQL.
public sealed record DashboardItem(int Id, string Code, string Name, string Unit, bool Active, decimal? Milliliters,
    XyzCriticality? Criticality, bool DirectTo997);
/// <summary>
/// Classificação em vigor da família. <c>Pending</c>: sugerida pelo nome ou inexistente, a confirmar no cadastro. <c>Sector</c>
/// é o setor que a espécie do Soul MV indica (hemodiálise ou nutrição).
/// </summary>
public sealed record DashboardType(string? Name, ProductKind? Kind, bool Pending, bool Controlled = false, PurchaseStockRole? Sector = null)
{
    public static readonly DashboardType Missing = new(null, null, true);
}
public sealed record DashboardLocation(string Code, string Name, PurchaseStockRole? Role);
public sealed record DashboardBalance(int ItemId, string Location, decimal Quantity, DateOnly Expiry);
/// <summary><c>Weeks</c> marca as semanas dos 90 dias em que o produto saiu: o bit 0 é a mais recente. A família une as dos filhos.</summary>
public sealed record DashboardUsage(int ItemId, decimal Sum90, decimal Sum30, decimal Sum180, DateOnly? LastPositive, int Weeks);
/// <summary>
/// Consumo de uma família sem saldo nos 90 dias até a última saída (<c>Through</c>). Sem estoque não há saída, e contar esses
/// dias faria um produto de uso constante parecer esporádico.
/// </summary>
public sealed record DashboardDepletion(int MasterId, DateOnly Through, decimal Sum90, decimal Sum30, int Weeks, int Covered90, int Covered30);
/// <summary>Mínimo do cadastro na unidade do produto. Sem <c>Location</c>, vale para a soma de todos os estoques.</summary>
public sealed record DashboardMinimum(decimal Quantity, string? Location);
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
/// <c>Total</c>, o saldo válido em todos os locais, base da cobertura, da ruptura e do baixo giro. <c>Rate</c> é a média diária
/// da cobertura e da projeção. Cobertura e ruptura ficam vazias sem consumo ou com unidade divergente; a ruptura também fica
/// vazia no uso esporádico, em que a média diária não diz quando o estoque acaba.
/// </summary>
public sealed record ProductState(int MasterId, IReadOnlyList<int> Members, decimal Average90, decimal Average30, decimal Rate,
    bool MonthlyBasis, decimal Sum180, DateOnly? LastPositive, bool CompatibleUnit, IReadOnlyList<DashboardBalance> Valid,
    IReadOnlyList<DashboardBalance> Usable, decimal Stock, decimal Total, decimal? Coverage, DateOnly? RuptureOn,
    IReadOnlyList<DashboardOrder> Orders, IReadOnlyList<DashboardOrder> Incoming, IReadOnlyList<DashboardOrder> Late, bool Idle, decimal? Value, bool PartialValue,
    IReadOnlyList<DashboardExpiry> Expiry, TransferTarget? Target)
{
    /// <summary>Saiu em semanas suficientes para a média diária prever quando acaba (<see cref="StockRules.RecurringWeeks"/>).</summary>
    public bool Recurring { get; init; }
    public int ActivePeriods { get; init; }
    public int Periods { get; init; }
    /// <summary>Fim da janela da média quando ela recua até a última saída, no produto sem saldo.</summary>
    public DateOnly? AverageThrough { get; init; }
    public DashboardMinimum? Minimum { get; init; }
    public bool BelowMinimum { get; init; }
    /// <summary>Faz parte da composição de um carrinho, maleta ou kit.</summary>
    public bool Kit { get; init; }
    /// <summary>Parte do saldo está em estoque fora do acesso: cobertura, ruptura e o mínimo do hospital ficam indisponíveis.</summary>
    public bool Shared { get; init; }
    /// <summary>Não pode faltar mesmo com uso esporádico: criticidade Z, item de carrinho ou maleta, ou com mínimo no cadastro.</summary>
    public bool Essential { get; init; }
}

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
    /// <summary>Famílias sem saldo que pararam de sair antes do último dia importado, pelo mestre.</summary>
    public IReadOnlyDictionary<int, DashboardDepletion> Depletions { get; init; } = new Dictionary<int, DashboardDepletion>();
    public IReadOnlyDictionary<int, DashboardMinimum> Minimums { get; init; } = new Dictionary<int, DashboardMinimum>();
    /// <summary>Tipo de cada família, pelo mestre.</summary>
    public IReadOnlyDictionary<int, DashboardType> Types { get; init; } = new Dictionary<int, DashboardType>();
    public DashboardType TypeOf(int master) => Types.GetValueOrDefault(master, DashboardType.Missing);
    public IReadOnlySet<int> KitItems { get; init; } = new HashSet<int>();
    /// <summary>Produtos com parte do saldo em estoque fora do acesso de quem consulta.</summary>
    public IReadOnlySet<int> Shared { get; init; } = new HashSet<int>();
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
        var panel = Build(data, dismissals);
        await tx.CommitAsync(token);
        return panel;
    }

    /// <summary>
    /// Lê as entradas do cálculo. Com <paramref name="only"/>, restringe produtos, saldos, consumo, pedidos, setores e
    /// validade a esses itens (a ficha lê só a família); a curva ABC e os dias cobertos continuam globais.
    /// As datas das fontes são do relatório inteiro e os estoques vêm todos, pelo nome: um destino de transferência pode estar
    /// fora do acesso. Saldos, consumo e produtos seguem o acesso de quem consulta.
    /// </summary>
    internal static async Task<HomeData> LoadAsync(AppDbContext db, DateOnly today, CancellationToken token, int[]? only = null)
    {
        var families = await ProductFamilies.LoadAsync(db, token);
        var items = await db.Items.AsNoTracking().Where(i => only == null || only.Contains(i.Id)).Select(i => new DashboardItem(i.Id, i.Code, i.Name, i.Unit, i.IsActive,
            i.CatalogSettings != null ? i.CatalogSettings.MillilitersPerPackage : null,
            i.CriticalityChanges.OrderByDescending(h => h.Version).Select(h => h.Criticality).FirstOrDefault(),
            db.Set<StockExportRule>().Any(r => r.ItemId == i.Id && r.DirectTo997 == true))).ToListAsync(token);
        var locations = await db.Locations.IgnoreQueryFilters().AsNoTracking().Select(l => new DashboardLocation(l.Code, l.Name, l.PurchaseRole)).ToListAsync(token);
        var balances = (await db.StockBalances.AsNoTracking().Where(b => b.Quantity > 0 && (only == null || only.Contains(b.ItemId)))
                .Select(b => new { b.ItemId, Location = b.Location.Code, b.Quantity, b.Batch.Validity }).ToListAsync(token))
            .Select(b => new DashboardBalance(b.ItemId, b.Location, b.Quantity, DateOnly.FromDateTime(b.Validity))).ToList();
        // SQL direto não passa pelo filtro do contexto.
        var visible = only ?? db.VisibleItems;
        var mirrorAt = await db.StockBalances.IgnoreQueryFilters().MaxAsync(b => (DateTime?)b.UpdatedAt, token);

        var through = await db.DailyConsumptions.IgnoreQueryFilters().Where(d => d.Date <= today).MaxAsync(d => (DateOnly?)d.Date, token);
        List<DashboardUsage> usage = [];
        Dictionary<int, DashboardDepletion> depletions = [];
        int covered90 = 0, covered30 = 0, covered180 = 0;
        DateOnly? coverageFrom = null;
        if (through is DateOnly last)
        {
            var s180 = last.AddDays(-(StockRules.SlowWindowDays - 1));
            var s90 = last.AddDays(-(StockRules.AverageWindowDays - 1));
            var s30 = last.AddDays(-29);
            // Os dias antes dos 180 só servem ao produto sem saldo, que olha 90 dias a partir da última saída.
            var s270 = s180.AddDays(-(StockRules.AverageWindowDays - 1));
            var dates = await db.DailyConsumptions.IgnoreQueryFilters().Where(d => d.Date >= s270 && d.Date <= last).Select(d => d.Date).Distinct().ToListAsync(token);
            int Covered(DateOnly from, DateOnly to) => dates.Count(d => d >= from && d <= to);
            covered180 = Covered(s180, last);
            covered90 = Covered(s90, last);
            covered30 = Covered(s30, last);
            coverageFrom = dates.Where(d => d >= s90).Select(d => (DateOnly?)d).Min();
            var weeks = (await db.Database.SqlQuery<ItemWeeks>($"""
                SELECT "ItemId", bit_or(1 << "Week") AS "Weeks" FROM (
                    SELECT "ItemId", ({last} - "Date") / 7 AS "Week" FROM daily_consumptions
                    WHERE "Date" >= {s90} AND "Date" <= {last} AND (CAST({visible} AS integer[]) IS NULL OR "ItemId" = ANY(CAST({visible} AS integer[])))
                    GROUP BY 1, 2 HAVING sum("Quantity") > 0) AS w
                GROUP BY 1
                """).ToListAsync(token)).ToDictionary(w => w.ItemId, w => w.Weeks);
            usage = (await db.DailyConsumptions.AsNoTracking().Where(d => d.Date >= s180 && d.Date <= last && (only == null || only.Contains(d.ItemId)))
                .GroupBy(d => d.ItemId)
                .Select(g => new DashboardUsage(g.Key, g.Sum(d => d.Date >= s90 ? d.Quantity : 0m), g.Sum(d => d.Date >= s30 ? d.Quantity : 0m),
                    g.Sum(d => d.Quantity), g.Max(d => d.Quantity > 0 ? (DateOnly?)d.Date : null), 0)).ToListAsync(token))
                .Select(u => u with { Weeks = weeks.GetValueOrDefault(u.ItemId) }).ToList();

            var stockedMasters = balances.Where(b => b.Expiry >= today).Select(b => b.ItemId).Concat(db.Access.Shared).Select(families.MasterOf).ToHashSet();
            var stopped = usage.GroupBy(u => families.MasterOf(u.ItemId)).Select(g => (Master: g.Key, Through: g.Max(u => u.LastPositive)))
                .Where(f => f.Through < last && !stockedMasters.Contains(f.Master))
                .SelectMany(f => families.MembersOf(f.Master).Select(m => (Item: m, f.Master, Through: f.Through!.Value))).ToList();
            if (stopped.Count > 0)
            {
                int[] ids = [.. stopped.Select(f => f.Item)], masters = [.. stopped.Select(f => f.Master)];
                DateOnly[] ends = [.. stopped.Select(f => f.Through)];
                var closing = stopped.DistinctBy(f => f.Master).ToDictionary(f => f.Master, f => f.Through);
                depletions = (await db.Database.SqlQuery<DepletedUsage>($"""
                    SELECT "MasterId", sum("Total") AS "Sum90", sum("Recent") AS "Sum30",
                        bit_or(CASE WHEN "Total" > 0 THEN 1 << "Week" ELSE 0 END) AS "Weeks" FROM (
                        SELECT f."MasterId", (f."Through" - d."Date") / 7 AS "Week", sum(d."Quantity") AS "Total",
                            sum(CASE WHEN d."Date" > f."Through" - 30 THEN d."Quantity" ELSE 0 END) AS "Recent"
                        FROM unnest({ids}, {masters}, {ends}) AS f("ItemId", "MasterId", "Through")
                        JOIN daily_consumptions AS d ON d."ItemId" = f."ItemId" AND d."Date" <= f."Through"
                            AND d."Date" > f."Through" - {StockRules.AverageWindowDays}
                        GROUP BY 1, 2) AS w
                    GROUP BY 1
                    """).ToListAsync(token)).ToDictionary(r => r.MasterId, r => new DashboardDepletion(r.MasterId, closing[r.MasterId], r.Sum90, r.Sum30, r.Weeks,
                        Covered(closing[r.MasterId].AddDays(-(StockRules.AverageWindowDays - 1)), closing[r.MasterId]),
                        Covered(closing[r.MasterId].AddDays(-29), closing[r.MasterId])));
            }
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
        var sectorTo = await db.SectorConsumptions.IgnoreQueryFilters().MaxAsync(c => (DateOnly?)c.ReferenceMonth, token);
        DateOnly? sectorFrom = sectorTo?.AddMonths(-(StockRules.TransferWindowMonths - 1));
        var memberCodes = only == null ? null : families.Expand(items.Select(i => i.Code));
        var sectors = sectorTo is null ? [] : await db.SectorConsumptions.AsNoTracking()
            .Where(c => c.ReferenceMonth >= sectorFrom && c.ReferenceMonth <= sectorTo && (memberCodes == null || memberCodes.Contains(c.ProductCode)))
            .Select(c => new DashboardSector(c.ProductCode, c.SectorCode, c.SectorName, c.Quantity)).ToListAsync(token);

        var horizon = await StockExpiryRiskService.GetHorizonAsync(db, today, token);
        var expiry = horizon.Lots.Where(l => memberCodes == null || memberCodes.Contains(l.Lot.Code))
            .Select(l => new DashboardExpiry(l.Lot.Code, l.Lot.QuantityAtRisk, l.Value, l.Lot.Expiry, l.Lot.BatchNumber)).ToList();
        var abc = (await AbcXyzService.ClassesAsync(db, today, token))?.Classes ?? new Dictionary<string, string>();

        var stocked = balances.Select(b => b.ItemId).ToHashSet();
        var codes = items.Where(i => stocked.Contains(i.Id)).Select(i => i.Code).Distinct().ToArray();
        var costs = await InventoryCosts.ReadAsync(db, codes, today, token);
        var linked = await StockLinks.CountAsync(db, token, only);
        var kits = (await db.Set<KitComponent>().AsNoTracking().Where(c => only == null || only.Contains(c.ItemId)).Select(c => c.ItemId).Distinct()
            .ToListAsync(token)).ToHashSet();
        return new(today, mirrorAt, through, covered90, covered30, items, families, locations, balances, usage,
            months.Select(m => new DashboardMonth(m.ItemId, new DateOnly(m.Year, m.Month, 1), m.TotalQuantity, m.RecordedDays, m.ReportUnit)).ToList(),
            orders, sectors, sectorFrom, sectorTo, expiry, abc, code => costs.UnitPrice(code, current), linked, covered180, coverageFrom)
            {
                Solicitations = solicitations, Depletions = depletions, KitItems = kits, Shared = db.Access.Shared,
                Minimums = await MinimumsAsync(db, items, only, token),
                Types = await TypesAsync(db, families, items, token),
            };
    }

    private static async Task<Dictionary<int, DashboardType>> TypesAsync(AppDbContext db, ProductFamilies families,
        IReadOnlyList<DashboardItem> items, CancellationToken token)
    {
        var masters = items.Select(i => families.MasterOf(i.Id)).Distinct().ToArray();
        var types = await ProductTypeService.FamilyTypesAsync(db, families, masters, token);
        var species = await ProductTypeService.FamiliesAsync(db, families.Expand(masters), token);
        var names = await ProductTypeService.NamesAsync(db, token);
        return masters.ToDictionary(m => m, m => new DashboardType(types[m]?.TypeId is int type ? names.GetValueOrDefault(type) : null, types[m]?.Kind,
            DataHealthService.NeedsType(types[m]), types[m]?.Species.Contains(CatalogSpecies.IdOf(ProductSpecies.Controlled)) == true,
            families.MembersOf(m).Select(species.GetValueOrDefault).OfType<ItemFamily>()
                .Select(f => ProductTypeRules.SectorOf(f.Species, f.Subclass)).FirstOrDefault(s => s != null)));
    }

    private sealed record ItemWeeks(int ItemId, int Weeks);
    private sealed record DepletedUsage(int MasterId, decimal Sum90, decimal Sum30, int Weeks);

    /// <summary>
    /// Mínimo de cada produto como nas configurações: a regra gravada ou, sem ela, o mínimo do pedido de compras. Mínimo em outra
    /// unidade fica de fora, porque não dá para comparar com o saldo.
    /// </summary>
    private static async Task<Dictionary<int, DashboardMinimum>> MinimumsAsync(AppDbContext db, IReadOnlyCollection<DashboardItem> items, int[]? only,
        CancellationToken token)
    {
        var rules = await db.Set<StockExportRule>().AsNoTracking().Where(r => only == null || only.Contains(r.ItemId))
            .Select(r => new { r.ItemId, r.Minimum, r.TargetUnit, r.MinimumLocationId, Location = db.Locations.Where(l => l.Id == r.MinimumLocationId).Select(l => l.Code).FirstOrDefault() })
            .ToDictionaryAsync(r => r.ItemId, token);
        var purchase = await db.Set<PurchaseProduct>().AsNoTracking().Where(p => p.Minimum > 0 && (only == null || only.Contains(p.ItemId)))
            .ToDictionaryAsync(p => p.ItemId, p => p.Minimum, token);
        var result = new Dictionary<int, DashboardMinimum>();
        foreach (var item in items)
        {
            if (!rules.TryGetValue(item.Id, out var rule))
            {
                if (purchase.TryGetValue(item.Id, out var asked)) result[item.Id] = new(asked, null);
            }
            // Mínimo em estoque fora do acesso: não há saldo para comparar.
            else if (rule.MinimumLocationId != null && rule.Location == null) continue;
            else if (rule.Minimum > 0 && (rule.TargetUnit == null || rule.TargetUnit == item.Unit)) result[item.Id] = new(rule.Minimum.Value, rule.Location);
        }
        return result;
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
            // Resto de dízima da média não é falta: o consumo do dia foi atendido.
            if (need > rate * 0.000001m) rupture ??= date;
            days.Add(new(date, stock.Sum(l => l.Quantity), arriving, expired, need));
        }
        return (rupture, days);
    }

    private sealed record Rates(decimal Average180, decimal Average90, decimal Average30, decimal Sum180, bool Monthly, DateOnly? LastPositive,
        int ActivePeriods, int Periods, bool Recurring, DateOnly? Through);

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
            // últimos 6 meses continua na conta: o zerado com saída nos últimos 3 é crítico, e o que não pode faltar, sempre.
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
        var reports = members.SelectMany(m => c.Months[m]).Select(m => m.ReportUnit).Where(u => !string.IsNullOrWhiteSpace(u)).ToList();
        var compatible = reports.All(u => FamilyMatching.SameUnit(u!, info.Unit));
        var valid = members.SelectMany(m => c.Balances[m]).Where(b => b.Expiry >= d.Today).ToList();
        var usable = valid.Where(b => c.Scope.Counts(b.Location)).ToList();
        var stock = usable.Sum(b => b.Quantity);
        var open = members.SelectMany(m => c.Orders[m]).ToList();
        // Em trânsito com data: só isso entra na projeção. SC sem data combinada, ou com a data vencida, não conta como chegada.
        var incoming = open.Where(o => o.Expected >= d.Today).ToList();
        var late = open.Where(o => o.Due < d.Today).ToList();
        // Cobertura e ruptura: estoque válido em todos os locais, onde quer que esteja guardado (decisão de 19/12/2026).
        // Antes só os estoques do pedido de compras contavam, e produto guardado em setor ou em estoque sem marcação
        // aparecia com cobertura zero mesmo com saldo.
        var total = valid.Sum(b => b.Quantity);
        // O mínimo é o do mestre, como na Ficha; o saldo comparado é o da família, no local do mínimo quando ele foi escolhido.
        var minimum = d.Minimums.GetValueOrDefault(id);
        var kit = members.Any(d.KitItems.Contains);
        // Com parte do saldo fora do acesso, o que aparece aqui não diz quanto o hospital tem: zero pode ser saldo em outro estoque.
        var shared = members.Any(d.Shared.Contains);
        var essential = info.Criticality == XyzCriticality.Z || kit || minimum != null;
        var rates = Rate(c, id, members, depleted: total <= 0 && !shared, essential);
        // Cobertura e projeção: a maior média entre 30 e 90 dias, para o consumo recente pesar mais (decisão de 23/12/2026). Produto
        // que ainda tem saldo e não saiu nos 90 dias fica com a média de 6 meses; sem saldo, conta como sem consumo.
        var rate = Math.Max(rates.Average30, rates.Average90) is var recent && recent > 0 ? recent : total > 0 || shared ? rates.Average180 : 0;
        decimal? coverage = null;
        DateOnly? ruptureOn = null;
        if (rate > 0 && compatible && !shared)
        {
            // A média dividida por 30 ou 90 é dízima: sem arredondar, 15 dias exatos viram 14,999… e caem na faixa crítica.
            coverage = Round(total / rate, 9);
            if (rates.Recurring)
                ruptureOn = Project(valid.Select(b => (b.Quantity, b.Expiry)), incoming.Select(o => (o.Remaining, o.Expected!.Value)),
                    rate, d.Today, StockRules.RuptureHorizonDays);
        }

        // Baixo giro: estoque válido em todos os locais, valorizado pelo preço de cada filho.
        var idle = rates.Sum180 <= 0 || (!shared && rates.Average90 > 0 && total / rates.Average90 > StockRules.SlowCoverageDays);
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
        var target = spread ? null : Target(info, d.TypeOf(info.Id), members.Select(m => c.ById[m]), c.Concentration.GetValueOrDefault(info.Code), d.Locations);
        return new(id, members, rates.Average90, rates.Average30, rate, rates.Monthly, rates.Sum180, rates.LastPositive, compatible, valid,
            usable, stock, total, coverage, ruptureOn, open, incoming, late, idle, partial && value == 0 ? null : Round(value, 2), partial,
            c.Expiry.GetValueOrDefault(info.Code) ?? [], target)
        {
            Recurring = rates.Recurring, ActivePeriods = rates.ActivePeriods, Periods = rates.Periods, AverageThrough = rates.Through,
            Minimum = minimum, Kit = kit, Essential = essential, Shared = shared,
            BelowMinimum = minimum != null && !(shared && minimum.Location == null) && valid.Where(b => minimum.Location == null || b.Location == minimum.Location).Sum(b => b.Quantity) < minimum.Quantity,
        };
    }

    /// <summary>Linha de Críticos ou de Sob demanda. A data em que acaba conta só o estoque: a tela não analisa SC.</summary>
    private static CriticalProduct Row(HomeData d, DashboardItem info, ProductState s, SheetStatus status) =>
        new(info.Id, info.Code, info.Name, info.Unit, d.TypeOf(info.Id).Name, s.Total, Round(s.Rate), s.Coverage is decimal c ? Round(c) : null,
            s.Shared ? null : s.Total <= 0 ? d.Today : !s.Recurring ? null
                : Project(s.Valid.Select(b => (b.Quantity, b.Expiry)), [], s.Rate, d.Today, StockRules.RuptureHorizonDays),
            d.Abc.GetValueOrDefault(info.Code), info.Criticality, s.MonthlyBasis, status == SheetStatus.Urgente,
            status == SheetStatus.SobDemanda ? null : s.Recurring ? CriticalReason.Cobertura : s.Total <= 0 && !s.Shared ? CriticalReason.SemEstoque : CriticalReason.Minimo,
            s.ActivePeriods, s.Periods, s.LastPositive, s.Minimum?.Quantity, s.Minimum?.Location, s.Kit) { Kind = d.TypeOf(info.Id).Kind };

    public static HomePanel Build(HomeData d, IReadOnlyDictionary<int, CriticalDismissal>? dismissals = null)
    {
        var c = new Context(d);
        var names = d.Locations.GroupBy(l => l.Code).ToDictionary(g => g.Key, g => g.First().Name);
        var critical = new List<CriticalProduct>();
        var onDemand = new List<CriticalProduct>();
        var dismissed = new List<DismissedProduct>();
        var rupture = new List<RuptureProduct>();
        var slow = new List<SlowProduct>();
        var transfers = new List<TransferSuggestion>();
        var unitMismatch = 0;
        var shared = 0;
        foreach (var id in c.Masters)
        {
            var s = Evaluate(c, id);
            var info = c.ById[id];
            var type = d.TypeOf(id).Name;
            var abc = d.Abc.GetValueOrDefault(info.Code);
            var status = ProductSheetService.Status(s);
            if (status == SheetStatus.UnidadeDivergente) unitMismatch++;
            else if (status == SheetStatus.SaldoParcial) shared++;
            else if (status is SheetStatus.Urgente or SheetStatus.Critico)
            {
                var row = Row(d, info, s, status);
                if (dismissals?.GetValueOrDefault(id) is { } removed) dismissed.Add(new(row, removed.Reason, removed.DismissedBy, removed.DismissedAt, removed.ReturnsOn));
                else critical.Add(row);
            }
            else if (status == SheetStatus.SobDemanda) onDemand.Add(Row(d, info, s, status));
            else if (s.RuptureOn is DateOnly on)
            {
                var days = on.DayNumber - d.Today.DayNumber;
                rupture.Add(new(id, info.Code, info.Name, info.Unit, type, s.Total, Round(s.Rate), on, days,
                    Math.Min(StockRules.RuptureWindows, days / StockRules.RuptureWindowDays + 1), s.Incoming.Sum(o => o.Remaining), s.Late.Sum(o => o.Remaining),
                    abc, info.Criticality));
            }

            if (s.Total > 0 && s.Idle)
            {
                var risk = s.Expiry;
                slow.Add(new(id, info.Code, info.Name, info.Unit, type, s.Total, s.Value, s.PartialValue,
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
        var rulesOrder = new[] { "Controlado", "Abastecimento direto no 997", "Consumo concentrado", "Espécie do Soul MV" };
        return new(d.Today,
            Freshness(d, unitMismatch),
            Rules(),
            new(critical.Count, critical.Count(x => x.Urgent), rupture.Count,
                slow.Any(x => x.Value.HasValue) ? slow.Sum(x => x.Value ?? 0) : null, slow.Count, slow.Count(x => x.PartialValue),
                transfers.Count, transfers.Select(t => t.ItemId).Distinct().Count()) { Shared = shared },
            // Criticidade Z primeiro, depois o que acaba antes, a curva ABC e o nome. Sem data (saldo abaixo do mínimo) vem depois das datas.
            critical.OrderBy(x => x.Xyz != XyzCriticality.Z).ThenBy(x => x.RuptureOn ?? DateOnly.MaxValue).ThenBy(x => x.Abc ?? "D", StringComparer.Ordinal)
                .ThenBy(x => x.Name, StringComparer.Ordinal).ToList(),
            // Sem criticidade definida primeiro: é o que falta decidir se pode ou não faltar.
            onDemand.OrderBy(x => x.Xyz != null).ThenBy(x => x.Coverage).ThenBy(x => x.Abc ?? "D", StringComparer.Ordinal).ThenBy(x => x.Name, StringComparer.Ordinal).ToList(),
            dismissed.OrderBy(x => x.ReturnsOn).ThenBy(x => x.Product.Name, StringComparer.Ordinal).ToList(),
            rupture.OrderBy(x => x.RuptureOn).ThenBy(x => x.Name, StringComparer.Ordinal).ToList(), windows,
            slow.OrderByDescending(x => x.Value ?? -1).ThenByDescending(x => x.Stock).ThenBy(x => x.Name, StringComparer.Ordinal).ToList(),
            transfers.OrderBy(t => Array.IndexOf(rulesOrder, t.Rule)).ThenBy(t => t.Name, StringComparer.Ordinal).ThenBy(t => t.FromCode, StringComparer.Ordinal).ToList());
    }

    /// <summary>Limiares em uso, devolvidos ao cliente para explicar cada bloco.</summary>
    public static DashboardRules Rules() => new(StockRules.CriticalCoverageDays, StockRules.UrgentCoverageDays, StockRules.AverageWindowDays,
        StockRules.RuptureHorizonDays, StockRules.SlowCoverageDays, StockRules.SlowWindowDays, StockRules.TransferConcentration, StockRules.ExpiryAlertDays,
        StockRules.AverageWindowDays, StockRules.RecurringWeeks);

    /// <summary>Atualidade das fontes para uma leitura já feita (a ficha mostra a mesma informação do Início).</summary>
    public static DashboardFreshness Freshness(HomeData d, int unitMismatch = 0)
    {
        var monthly = !(d.Through.HasValue && d.Covered90 >= StockRules.MinimumCoveredDays);
        var current = new DateOnly(d.Today.Year, d.Today.Month, 1);
        var (from, to) = monthly
            ? ((DateOnly?)current.AddMonths(-StockRules.AverageMonths), (DateOnly?)current.AddDays(-1))
            : (d.CoverageFrom ?? d.Through?.AddDays(-(StockRules.AverageWindowDays - 1)), d.Through);
        return new(d.MirrorAt, d.Through, d.Covered90, monthly, d.SectorFrom, d.SectorTo, unitMismatch, from, to);
    }

    private static decimal Round(decimal value, int digits = 3) => decimal.Round(value, digits, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Médias diárias da família (180, 90 e 30 dias) e em quantas semanas ela saiu. Com pelo menos 30 dias cobertos pelo diário
    /// nos últimos 90, divide cada soma pelos dias cobertos na janela (dia sem registro conta como zero). Sem isso, usa as
    /// competências completas: a última, as 3 últimas e as 6 lidas. Sem saldo (<paramref name="depleted"/>), a janela termina na
    /// última saída, desde que ela tenha sido nos últimos 90 dias (decisão de 23/12/2026; eram 180). O que não pode faltar
    /// (<paramref name="essential"/>) não tem esse limite.
    /// </summary>
    private static Rates Rate(Context c, int id, IReadOnlyList<int> members, bool depleted, bool essential)
    {
        var d = c.Data;
        var rows = members.Select(m => c.Usage.GetValueOrDefault(m)).OfType<DashboardUsage>().ToList();
        var last = rows.Max(r => r.LastPositive);
        var lapsed = !essential && !(last >= d.Through?.AddDays(-(StockRules.AverageWindowDays - 1)));
        if (!c.Daily)
        {
            var history = members.SelectMany(m => c.Months[m]).GroupBy(m => m.Month).Select(g => (Month: g.Key, Quantity: g.Sum(m => m.Quantity),
                Days: g.Max(m => m.Days > 0 ? m.Days : g.Key.AddMonths(1).AddDays(-1).Day))).ToList();
            var closed = new DateOnly(d.Today.Year, d.Today.Month, 1).AddMonths(-1);
            var end = depleted ? history.Where(h => h.Quantity > 0).Select(h => (DateOnly?)h.Month).Max() ?? closed : closed;
            if (lapsed && end <= closed.AddMonths(-StockRules.AverageMonths)) end = closed;
            decimal Average(int months)
            {
                var window = history.Where(h => h.Month <= end && h.Month > end.AddMonths(-months)).ToList();
                var days = window.Sum(h => h.Days);
                return days > 0 ? Math.Max(0, window.Sum(h => h.Quantity) / days) : 0;
            }
            var used = history.Count(h => h.Quantity > 0 && h.Month <= end && h.Month > end.AddMonths(-StockRules.AverageMonths));
            return new(Average(StockRules.FallbackMonths), Average(StockRules.AverageMonths), Average(1), history.Sum(h => h.Quantity), true, last,
                used, StockRules.AverageMonths, used >= StockRules.RecurringMonths, end < closed ? end.AddMonths(1).AddDays(-1) : null);
        }
        var stop = depleted && !lapsed ? d.Depletions.GetValueOrDefault(id) : null;
        var (sum90, sum30, weeks, covered90, covered30) = stop != null ? (stop.Sum90, stop.Sum30, stop.Weeks, stop.Covered90, stop.Covered30)
            : (rows.Sum(r => r.Sum90), rows.Sum(r => r.Sum30), rows.Aggregate(0, (mask, r) => mask | r.Weeks), d.Covered90, d.Covered30);
        var average90 = covered90 > 0 ? Math.Max(0, sum90 / covered90) : 0;
        var average30 = covered30 >= 15 ? Math.Max(0, sum30 / covered30) : average90;
        var average180 = d.Covered180 > 0 ? Math.Max(0, rows.Sum(r => r.Sum180) / d.Covered180) : average90;
        var active = System.Numerics.BitOperations.PopCount((uint)weeks);
        // Com menos de 90 dias registrados, a exigência cai na mesma proporção: falta de histórico não tira produto da lista.
        var required = (int)Math.Ceiling(StockRules.RecurringWeeks * covered90 / (decimal)StockRules.AverageWindowDays);
        return new(average180, average90, average30, rows.Sum(r => r.Sum180), false, last, active,
            Math.Clamp((covered90 + 6) / 7, active, StockRules.DemandWeeks), active > 0 && active >= required, stop?.Through);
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

    /// <summary>Destino sugerido: controlado ou "direto no 997" vai ao 997; depois consumo concentrado; por fim a espécie do Soul MV.</summary>
    private static TransferTarget? Target(DashboardItem master, DashboardType type, IEnumerable<DashboardItem> members, Dominant? dominant,
        IReadOnlyList<DashboardLocation> locations)
    {
        var pharmacy = locations.Any(l => l.Code == StockRules.PharmacyStockCode) ? StockRules.PharmacyStockCode : null;
        if (pharmacy != null && type.Controlled)
            return new(pharmacy, "Controlado", "Medicamento controlado: a guarda fica no 997.");
        if (pharmacy != null && members.Any(m => m.DirectTo997))
            return new(pharmacy, "Abastecimento direto no 997", "O cadastro marca abastecimento direto no 997.");
        if (dominant != null)
            return new(dominant.Location, "Consumo concentrado",
                $"{decimal.Round(dominant.Share * 100, 0, MidpointRounding.AwayFromZero)}% do consumo de 6 meses é do setor {dominant.SectorName}.");
        var reason = type.Sector switch
        {
            PurchaseStockRole.Hemodialysis => "Insumo de hemodiálise: fica no estoque da Hemodiálise.",
            PurchaseStockRole.Nutrition when Nutrition().IsMatch(master.Name) && Enteral().IsMatch(master.Name) => "Dieta enteral: fica no estoque da Nutrição.",
            _ => null
        };
        if (reason != null && RoleStock(type.Sector!.Value, locations) is string stock) return new(stock, "Espécie do Soul MV", reason);
        return null;
    }
}
