using System.Data;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Models;
using Fiora.Models.Analytics;
using Fiora.Models.Purchasing;
using Fiora.Services.Import;
using Fiora.Services.Purchasing;

using Fiora.Services.Implementatios;

namespace Fiora.Services.Intelligence;

// Ficha do produto (docs/ficha-produto.md): tudo resolvido pelo mestre da família e com as regras do painel do Início,
// para os números baterem entre as telas. Os textos ficam no cliente; aqui vão códigos, quantidades e datas.

[JsonConverter(typeof(JsonStringEnumConverter<SheetStatus>))]
public enum SheetStatus { Urgente, Critico, SobDemanda, Regular, Excesso, SemConsumo, SemMovimento, UnidadeDivergente,
    /// <summary>Parte do saldo está em estoque fora do acesso: não há cobertura a calcular.</summary>
    SaldoParcial,
}

[JsonConverter(typeof(JsonStringEnumConverter<AlertLevel>))]
public enum AlertLevel { Critico, Atencao, Informativo }

[JsonConverter(typeof(JsonStringEnumConverter<AlertKind>))]
public enum AlertKind
{
    Cobertura, Essencial, SobDemanda, Ruptura, EntregaVencida, UnidadeConsumo, Transferencia, BaixoGiro, Validade, LoteVencido, SaldoNegativo,
    ValidadeImplausivel, UnidadeEntrada, PrecoAusente, ValorParcial, CategoriaPendente, MediaMensal, Sugestoes, SaldoParcial,
}

[JsonConverter(typeof(JsonStringEnumConverter<LotState>))]
public enum LotState { Vencido, VenceEmBreve, Valido, SemValidade }

[JsonConverter(typeof(JsonStringEnumConverter<TrendDirection>))]
public enum TrendDirection { Alta, Estavel, Queda }

[JsonConverter(typeof(JsonStringEnumConverter<ProjectionEventKind>))]
public enum ProjectionEventKind { Chegada, Vencimento, Ruptura }

[JsonConverter(typeof(JsonStringEnumConverter<RequestState>))]
public enum RequestState { AprovadoSemSc, EmElaboracao }

public sealed record ProductHit(int ItemId, string Code, string Name, string Unit, bool Active, string? MasterCode, string? MasterName);

public sealed record SheetProduct(int ItemId, string Code, string Name, string Unit, string Category, bool Active, string? Abc,
    XyzCriticality? Xyz, bool HasChildren);

/// <summary>Regras do cadastro do mestre: estoque padrão, mínimo, máximo, embalagem, conversão do espelho e etapa do pedido.</summary>
public sealed record SheetRules(string? DefaultStock, string? DefaultStockName, bool DirectTo997, decimal? Minimum, string? MinimumStock,
    decimal? Maximum, decimal? Pack, string Section, string? SourceUnit, string? TargetUnit, decimal Factor, decimal? Milliliters)
{
    /// <summary>Estoques vinculados ao mestre, o padrão primeiro. Só o padrão recebe o consumo diário.</summary>
    public SheetStock[] Stocks { get; init; } = [];
    /// <summary>O estoque padrão existe e está fora do acesso de quem consulta.</summary>
    public bool DefaultElsewhere { get; init; }
}
public sealed record SheetStock(string Code, string? Name);

public sealed record SheetPrice(decimal UnitPrice, DateOnly On, string Code, string Supplier, string Unit);

/// <summary>
/// Números do topo. <c>Total</c> soma todos os locais com lote válido (base da cobertura e da ruptura); <c>Usable</c>, os estoques do
/// pedido. <c>Rate</c> é a média da cobertura. <c>AverageThrough</c> vem preenchida quando o produto está sem saldo e a janela da
/// média termina na última saída.
/// </summary>
public sealed record SheetKpis(decimal Total, decimal Usable, decimal Average90, decimal Average30, decimal Rate, bool MonthlyBasis,
    decimal? Coverage, DateOnly? RuptureOn, decimal? Value, bool PartialValue, SheetPrice? LastPurchase, bool Recurring, int ActivePeriods,
    int Periods, DateOnly? AverageThrough)
{
    /// <summary>Parte do saldo está em estoque fora do acesso: o total é só o dos estoques liberados, e o consumo, do hospital inteiro.</summary>
    public bool Shared { get; init; }
}

public sealed record SheetMember(int ItemId, string Code, string Name, string Unit, bool Active, bool IsMaster, decimal Stock, decimal Usable,
    decimal Consumption, decimal? Share, SheetPrice? LastPurchase);

public sealed record SheetSuggestion(int ItemId, string Code, string Name, string Unit, int MasterItemId, string MasterCode, string MasterName,
    bool High, string Evidence);

/// <summary>Membros (mestre primeiro), base da participação no consumo e sugestões pendentes que envolvem o produto.</summary>
public sealed record SheetFamily(IReadOnlyList<SheetMember> Members, int ShareDays, bool ShareMonthly, IReadOnlyList<SheetSuggestion> Suggestions);

public sealed record SheetLocation(string Code, string Name, string? Role, bool Counts, decimal Quantity, decimal Expired);

public sealed record SheetLot(string Code, string Batch, string Location, string LocationName, decimal Quantity, DateOnly? Expiry, int? Days,
    LotState State, decimal AtRisk);

public sealed record SheetMonth(DateOnly Month, decimal? Quantity, bool Complete);
public sealed record SheetTrend(TrendDirection Direction, decimal Slope, decimal? Percent, DateOnly From, decimal FromValue, DateOnly To, decimal ToValue);
public sealed record SheetDay(DateOnly Date, decimal? Quantity);
public sealed record SheetSector(string Code, string Name, decimal Quantity, decimal Share);

public sealed record SheetConsumption(IReadOnlyList<SheetMonth> Months, decimal? MonthlyAverage, SheetTrend? Trend, IReadOnlyList<SheetDay> Days,
    decimal? DailyAverage, IReadOnlyList<SheetSector> Sectors, DateOnly? SectorFrom, DateOnly? SectorTo);

public sealed record SheetPoint(DateOnly Date, decimal Stock);
public sealed record SheetEvent(DateOnly Date, ProjectionEventKind Kind, decimal Quantity, string? Reference);

/// <summary>Curva de 180 dias (saldo ao fim de cada dia) com o nível de 15 dias de consumo. Vazia sem uso recorrente ou com unidade divergente.</summary>
public sealed record SheetProjection(bool Available, decimal Rate, decimal Level, DateOnly? RuptureOn, IReadOnlyList<SheetPoint> Points,
    IReadOnlyList<SheetEvent> Events);

/// <summary>Saldo de uma SC aberta. Sem <c>Expected</c>, vale para o atraso a data máxima da SC.</summary>
public sealed record SheetOrder(string Number, string Code, string? Supplier, decimal Quantity, decimal Received, decimal Remaining,
    DateOnly? Expected, DateOnly? Deadline, bool Late);
public sealed record SheetRequest(string Request, DateOnly Reference, string Code, decimal? Quantity, RequestState State);
public sealed record SheetEntry(DateOnly Date, string Code, string Supplier, string? Invoice, decimal Quantity, string Unit, decimal UnitPrice,
    decimal Total);
/// <summary>Preço médio ponderado das entradas de 12 meses na unidade do cadastro, último e anterior, e a variação do último sobre a média.</summary>
public sealed record SheetPrices(decimal? Average, decimal? Last, DateOnly? LastOn, decimal? Previous, DateOnly? PreviousOn, decimal? Variation,
    int Entries);
public sealed record SheetPurchases(IReadOnlyList<SheetOrder> Orders, IReadOnlyList<SheetRequest> Requests, IReadOnlyList<SheetEntry> Entries,
    SheetPrices Prices);

/// <summary>Alerta estruturado: o cliente escreve a frase com os campos preenchidos para o tipo.</summary>
public sealed record SheetAlert(AlertKind Kind, AlertLevel Level, decimal? Quantity = null, decimal? Value = null, DateOnly? Date = null,
    int? Count = null, string? Reference = null, string? Target = null, string? Detail = null);

public sealed record ProductSheet(DateOnly Today, SheetProduct Product, string? Highlight, SheetStatus Status, SheetRules Rules, SheetKpis Kpis,
    SheetFamily Family, IReadOnlyList<SheetLocation> Locations, IReadOnlyList<SheetLot> Lots, SheetConsumption Consumption,
    SheetProjection Projection, SheetPurchases Purchases, IReadOnlyList<SheetAlert> Alerts, DashboardRules Thresholds,
    DashboardFreshness Freshness, bool Editable = false);

// Entradas do cálculo, já lidas do banco, para testar as regras sem PostgreSQL.
public sealed record SheetSettings(string? DefaultStock, decimal? Maximum, decimal? Minimum, string? MinimumStock, string? SourceUnit,
    string? TargetUnit, decimal Factor, decimal? Pack, int? Section, string[]? Stocks = null, SectorStock[]? SectorOrders = null, bool DefaultElsewhere = false);
public sealed record SheetLotRow(int ItemId, string Batch, string Location, decimal Quantity, DateOnly Expiry, bool Untracked);
public sealed record SheetMonthRow(int ItemId, DateOnly Month, decimal Quantity, bool Complete, string? ReportUnit);
public sealed record SheetDailyRow(int ItemId, DateOnly Date, decimal Quantity);
public sealed record SheetEntryRow(long Id, int ItemId, DateOnly Date, string Supplier, string? Invoice, decimal Quantity, string Unit,
    decimal UnitPrice, decimal Total);
public sealed record SheetRequestRow(string Request, DateOnly Reference, int ItemId, decimal? Quantity, RequestState State);

public sealed record SheetData(HomeData Home, int MasterId, int RequestedId, SheetSettings Settings, IReadOnlyList<SheetLotRow> Lots,
    IReadOnlyList<SheetMonthRow> History, IReadOnlySet<DateOnly> ImportedMonths, IReadOnlyList<SheetDailyRow> Daily,
    IReadOnlySet<DateOnly> CoveredDates, IReadOnlyList<SheetRequestRow> Requests, IReadOnlyList<SheetEntryRow> Entries,
    IReadOnlyList<SheetSuggestion> Suggestions, DateOnly? LastClosedMonth, IReadOnlySet<string> PricedLastClosed);

public sealed class ProductSheetService(IDbContextFactory<AppDbContext> factory, TimeProvider clock)
{
    public const int MonthsShown = 12;
    /// <summary>Pedido aprovado há mais tempo que isso deixa de cobrar a SC.</summary>
    public const int ApprovedWindowDays = 60;
    public const int DaysShown = 60;
    public const int EntriesShown = 10;
    public const int PriceWindowMonths = 12;
    public const int EntryWindowMonths = 24;
    public const int SearchLimit = 12;
    public const int TrendMinimumMonths = 6;
    public const decimal TrendStableShare = 0.03m;

    /// <summary>Até 12 produtos por código (exato, início, trecho) ou por todas as palavras do nome, sem acento; ativos primeiro.</summary>
    public async Task<IReadOnlyList<ProductHit>> SearchAsync(string term, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(term)) return [];
        await using var db = await factory.CreateDbContextAsync(token);
        var items = await db.Items.AsNoTracking().Select(i => new FamilyMember(i.Id, i.Code, i.Name, i.Unit, i.IsActive)).ToListAsync(token);
        var families = await ProductFamilies.LoadAsync(db, token);
        return Search(items, families, term);
    }

    public static IReadOnlyList<ProductHit> Search(IReadOnlyList<FamilyMember> items, ProductFamilies families, string term)
    {
        var rank = Ranker(term);
        var byId = items.ToDictionary(i => i.ItemId);
        return items.Select(i => (Item: i, Rank: rank(i.Code, i.Name))).Where(x => x.Rank.HasValue)
            .OrderBy(x => x.Rank).ThenByDescending(x => x.Item.Active).ThenBy(x => families.IsChild(x.Item.ItemId))
            .ThenBy(x => FamilyMatching.Normalize(x.Item.Name), StringComparer.Ordinal).ThenBy(x => x.Item.Code, StringComparer.Ordinal)
            .Take(SearchLimit)
            .Select(x =>
            {
                var master = families.MasterOf(x.Item.ItemId);
                var head = master != x.Item.ItemId ? byId.GetValueOrDefault(master) : null;
                return new ProductHit(x.Item.ItemId, x.Item.Code, x.Item.Name, x.Item.Unit, x.Item.Active, head?.Code, head?.Name);
            }).ToList();
    }

    /// <summary>
    /// Regra da busca de produto, a mesma na Ficha e em Itens em estoque. Devolve a ordem de relevância do par código e nome
    /// (0 é o código exato) ou nulo quando não casa.
    /// </summary>
    internal static Func<string, string, int?> Ranker(string term)
    {
        var code = term.Trim();
        var words = Words(code);
        var digits = code.Length > 0 && code.All(char.IsAsciiDigit);
        return (itemCode, name) =>
        {
            if (itemCode == code) return 0;
            if (digits && itemCode.StartsWith(code, StringComparison.Ordinal)) return 1;
            if (digits && itemCode.Contains(code, StringComparison.Ordinal)) return 2;
            if (words.Length == 0) return null;
            // Cada palavra digitada começa alguma palavra do nome: "dipi sod" acha "DIPIRONA SÓDICA", e "B" não acha "FABRICANTE".
            var parts = Words(name);
            if (!words.All(w => parts.Any(p => p.StartsWith(w, StringComparison.Ordinal)))) return null;
            return parts[0].StartsWith(words[0], StringComparison.Ordinal) ? 3 : 4;
        };
    }

    private static readonly char[] Spaces = [' ', '/'];
    private static string[] Words(string text) => FamilyMatching.Normalize(text).Split(Spaces, StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Ficha do mestre da família do código informado; nula quando o código não existe.</summary>
    public async Task<ProductSheet?> ReadAsync(string code, CancellationToken token)
    {
        var today = ReportCalendar.Today(clock);
        await using var db = await factory.CreateDbContextAsync(token);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        var data = await LoadAsync(db, today, code.Trim(), token);
        await tx.CommitAsync(token);
        return data is null ? null : Build(data);
    }

    internal static async Task<SheetData?> LoadAsync(AppDbContext db, DateOnly today, string code, CancellationToken token)
    {
        var requested = await db.Items.AsNoTracking().Where(i => i.Code == code).Select(i => (int?)i.Id).FirstOrDefaultAsync(token);
        if (requested is not int requestedId) return null;
        var families = await ProductFamilies.LoadAsync(db, token);
        var master = families.MasterOf(requestedId);
        var members = families.MembersOf(master).ToArray();
        var home = await HomeDashboardService.LoadAsync(db, today, token, members);

        var catalog = await db.Set<ItemCatalogSettings>().AsNoTracking().Where(c => c.ItemId == master)
            .Select(c => new { c.DefaultLocationId, c.MaximumStock }).FirstOrDefaultAsync(token);
        var rule = await db.Set<StockExportRule>().AsNoTracking().Where(r => r.ItemId == master)
            .Select(r => new { r.Minimum, r.MinimumLocationId, r.SourceUnit, r.TargetUnit, r.Factor }).FirstOrDefaultAsync(token);
        var product = await db.Set<PurchaseProduct>().AsNoTracking().Where(p => p.ItemId == master)
            .Select(p => new { p.Section, p.Pack, p.Minimum }).FirstOrDefaultAsync(token);
        var places = new[] { catalog?.DefaultLocationId, rule?.MinimumLocationId }.OfType<int>().ToArray();
        var placeCodes = await db.Locations.AsNoTracking().Where(l => places.Contains(l.Id)).ToDictionaryAsync(l => l.Id, l => l.Code, token);
        // Sem regra gravada, vale o mínimo antigo do pedido de compras, como nas configurações.
        // Mínimo em estoque fora do acesso não tem saldo para comparar.
        var minimum = rule?.MinimumLocationId is int spot && !placeCodes.ContainsKey(spot) ? null : rule is null ? (product is { Minimum: > 0 } ? product.Minimum : (decimal?)null) : rule.Minimum;

        var lots = (await db.StockBalances.AsNoTracking().Where(b => members.Contains(b.ItemId) && b.Quantity != 0)
                .Select(b => new { b.ItemId, b.Batch.BatchNumber, Location = b.Location.Code, b.Quantity, b.Batch.Validity }).ToListAsync(token))
            .Select(b => new SheetLotRow(b.ItemId, b.BatchNumber, b.Location, b.Quantity, DateOnly.FromDateTime(b.Validity),
                b.BatchNumber == Batch.Untracked || b.Validity >= Batch.NoExpiry)).ToList();

        var current = new DateOnly(today.Year, today.Month, 1);
        var first = current.AddMonths(-MonthsShown);
        int Key(DateOnly month) => month.Year * 12 + month.Month;
        var firstKey = Key(first);
        var currentKey = Key(current);
        var history = (await db.MonthlyConsumptions.AsNoTracking()
                .Where(m => members.Contains(m.ItemId) && m.Year * 12 + m.Month >= firstKey && m.Year * 12 + m.Month < currentKey)
                .Select(m => new { m.ItemId, m.Year, m.Month, m.TotalQuantity, m.IsComplete, m.ReportUnit }).ToListAsync(token))
            .Select(m => new SheetMonthRow(m.ItemId, new DateOnly(m.Year, m.Month, 1), m.TotalQuantity, m.IsComplete, m.ReportUnit)).ToList();
        var imported = (await db.MonthlyConsumptions.IgnoreQueryFilters().AsNoTracking()
                .Where(m => m.Year * 12 + m.Month >= firstKey && m.Year * 12 + m.Month < currentKey)
                .Select(m => new { m.Year, m.Month }).Distinct().ToListAsync(token))
            .Select(m => new DateOnly(m.Year, m.Month, 1)).ToHashSet();

        List<SheetDailyRow> daily = [];
        HashSet<DateOnly> covered = [];
        if (home.Through is DateOnly through)
        {
            var since = through.AddDays(-(DaysShown - 1));
            daily = await db.DailyConsumptions.AsNoTracking().Where(d => members.Contains(d.ItemId) && d.Date >= since && d.Date <= through)
                .Select(d => new SheetDailyRow(d.ItemId, d.Date, d.Quantity)).ToListAsync(token);
            covered = (await db.DailyConsumptions.IgnoreQueryFilters().AsNoTracking().Where(d => d.Date >= since && d.Date <= through)
                .Select(d => d.Date).Distinct().ToListAsync(token)).ToHashSet();
        }

        // Aprovado nos últimos 60 dias e ainda sem SC do produto emitida desde a referência do pedido.
        // Pedido de compras só aparece para quem abre essa área.
        var recent = today.AddDays(-ApprovedWindowDays);
        var purchasing = db.Access.Allows(Feature.PurchasingView);
        var approved = await (from l in db.Set<PurchaseLine>()
                              join r in db.Set<PurchaseRequest>() on l.RequestId equals r.Id
                              where purchasing && r.Complete && r.Reference >= recent && l.Approved > 0 && members.Contains(l.ItemId)
                              select new { Request = r.Description, r.Reference, l.ItemId, l.Approved }).ToListAsync(token);
        var familyCodes = home.Items.Select(i => SolicitationProgress.CodeKey(i.Code)).ToHashSet();
        var asked = approved.Count == 0 ? [] : (await (from l in db.Set<PurchaseSolicitationLine>()
                                                       join s in db.Set<PurchaseSolicitation>() on l.SolicitationId equals s.Id
                                                       where s.IssuedOn >= recent
                                                       select new { l.Code, s.IssuedOn }).ToListAsync(token))
            .Where(l => familyCodes.Contains(SolicitationProgress.CodeKey(l.Code))).Select(l => l.IssuedOn!.Value).ToList();
        var drafts = await (from l in db.Set<PurchaseLine>()
                            join r in db.Set<PurchaseRequest>() on l.RequestId equals r.Id
                            where purchasing && !r.Complete && members.Contains(l.ItemId)
                            select new { r.Description, r.Reference, l.ItemId, Quantity = l.Approved ?? l.Suggested }).ToListAsync(token);
        var requests = approved.Where(a => !asked.Any(on => on >= a.Reference))
            .Select(a => new SheetRequestRow(a.Request, a.Reference, a.ItemId, a.Approved, RequestState.AprovadoSemSc))
            .Concat(drafts.Select(r => new SheetRequestRow(r.Description, r.Reference, r.ItemId, r.Quantity, RequestState.EmElaboracao))).ToList();

        var entriesFrom = today.AddMonths(-EntryWindowMonths);
        var entries = await db.StockEntries.AsNoTracking()
            .Where(e => members.Contains(e.ItemId) && e.DocumentTypeCode == "1" && e.InvoiceNumber != null && e.InvoiceNumber.Trim() != ""
                && e.EntryDate >= entriesFrom && e.EntryDate <= today)
            .Select(e => new SheetEntryRow(e.Id, e.ItemId, e.EntryDate, e.Supplier, e.InvoiceNumber, e.Quantity, e.Unit, e.UnitPrice, e.TotalValue))
            .ToListAsync(token);

        // Sugestões do vinculador que envolvem o produto: filhos sugeridos ao mestre ou o próprio produto sugerido como filho.
        var all = await db.Items.AsNoTracking().Select(i => new FamilyMember(i.Id, i.Code, i.Name, i.Unit, i.IsActive)).ToListAsync(token);
        var decisions = await db.ItemFamilyLinks.AsNoTracking().Select(l => new { l.ItemId, l.MasterItemId, l.Status }).ToListAsync(token);
        var children = await ProductFamilies.ChildrenAsync(db, token);
        var decided = decisions.Select(l => (l.ItemId, l.MasterItemId)).ToHashSet();
        var directory = all.ToDictionary(i => i.ItemId);
        var suggestions = FamilyMatching.Suggest(all.Where(i => i.Active).Select(i => new FamilyCandidate(i.ItemId, i.Code, i.Name, i.Unit)).ToList(),
                decided, children)
            .Where(m => m.MasterItemId == master || m.ItemId == requestedId)
            .Select(m => new SheetSuggestion(m.ItemId, directory[m.ItemId].Code, directory[m.ItemId].Name, directory[m.ItemId].Unit, m.MasterItemId,
                directory[m.MasterItemId].Code, directory[m.MasterItemId].Name, m.High, m.Evidence))
            .OrderByDescending(s => s.High).ThenBy(s => s.Name, StringComparer.Ordinal).ToList();

        // Preço ausente: mesma verificação da saúde dos dados, no último mês com consumo completo.
        var last = await db.MonthlyConsumptions.IgnoreQueryFilters().AsNoTracking().Where(m => m.IsComplete)
            .OrderByDescending(m => m.Year).ThenByDescending(m => m.Month).Select(m => new { m.Year, m.Month }).FirstOrDefaultAsync(token);
        DateOnly? lastClosed = last is null ? null : new DateOnly(last.Year, last.Month, 1);
        var codes = home.Items.Select(i => i.Code).ToArray();
        var priced = lastClosed is DateOnly closed
            ? (await db.MonthlyItemPrices.AsNoTracking().Where(p => codes.Contains(p.ProductCode) && p.ReferenceMonth == closed && p.UnitPurchasePrice != null)
                .Select(p => p.ProductCode).Distinct().ToListAsync(token)).ToHashSet(StringComparer.Ordinal)
            : new HashSet<string>(StringComparer.Ordinal);

        return new(home, master, requestedId,
            new(catalog?.DefaultLocationId is int place ? placeCodes.GetValueOrDefault(place) : null, catalog?.MaximumStock, minimum,
                rule?.MinimumLocationId is int least ? placeCodes.GetValueOrDefault(least) : null, rule?.SourceUnit, rule?.TargetUnit,
                rule?.Factor ?? 1m, product?.Pack, product?.Section, StockLinks.Order(await StockLinks.ReadAsync(db, token, [master])),
                (await StockLinks.SectorOrdersAsync(db, token, members)).Values.SelectMany(v => v).DistinctBy(v => v.Code).ToArray(),
                catalog?.DefaultLocationId is int main && !placeCodes.ContainsKey(main)),
            lots, history, imported, daily, covered, requests, entries, suggestions, lastClosed, priced);
    }

    public static ProductSheet Build(SheetData d)
    {
        var home = d.Home;
        var today = home.Today;
        var state = HomeDashboardService.Evaluate(home, d.MasterId);
        var byId = home.Items.ToDictionary(i => i.Id);
        var info = byId[d.MasterId];
        var scope = new PurchaseScope(home.Locations.GroupBy(l => l.Code).ToDictionary(g => g.Key, g => g.First().Role));
        var names = home.Locations.GroupBy(l => l.Code).ToDictionary(g => g.Key, g => g.First().Name);
        var unitOf = byId.ToDictionary(p => p.Key, p => p.Value.Unit);
        var codeOf = byId.ToDictionary(p => p.Key, p => p.Value.Code);

        var product = new SheetProduct(info.Id, info.Code, info.Name, info.Unit, ItemTypeLabels.GetLabel(info.Type), info.Active,
            home.Abc.GetValueOrDefault(info.Code), info.Criticality, home.Families.HasChildren(d.MasterId));
        var highlight = d.RequestedId != d.MasterId ? codeOf[d.RequestedId] : null;

        // Quem pede: o setor, quando um estoque incluído no pedido marca o produto; senão, a etapa do pedido de compras.
        var sectorOrders = d.Settings.SectorOrders ?? [];
        var section = sectorOrders.Length > 0
            ? Sections.ByStockName + ": " + string.Join(", ", sectorOrders.Select(o => o.Name == o.Code ? o.Code : $"{o.Name} ({o.Code})"))
            : SectionName(Sections.Resolve(d.Settings.Section, info.Type));
        var rules = new SheetRules(d.Settings.DefaultStock, d.Settings.DefaultStock is string stock ? names.GetValueOrDefault(stock) : null,
            info.DirectTo997, d.Settings.Minimum, d.Settings.MinimumStock, d.Settings.Maximum, d.Settings.Pack, section,
            d.Settings.SourceUnit, d.Settings.TargetUnit, d.Settings.Factor, info.Milliliters)
        {
            Stocks = (d.Settings.Stocks ?? (d.Settings.DefaultStock is string only ? [only] : []))
                .Select(code => new SheetStock(code, names.GetValueOrDefault(code))).ToArray(),
            DefaultElsewhere = d.Settings.DefaultElsewhere,
        };

        // Entradas na unidade do cadastro: a média de preço não mistura caixa com unidade.
        var entries = d.Entries.OrderByDescending(e => e.Date).ThenByDescending(e => e.Id).ToList();
        // Nota em embalagem ("FR 500ML") vale para produto em mL quando o volume é conhecido: a ficha mostra a nota como veio,
        // e a média de preço usa a nota convertida para a unidade do cadastro.
        // Fora do mL a ficha segue só com a mesma unidade, como antes: caixa não vira ampola.
        decimal? Factor(SheetEntryRow e) => PackagePricing.EntryFactor(e.Unit, unitOf[e.ItemId], byId[e.ItemId].Name, byId[e.ItemId].Milliliters);
        var comparable = entries.Where(e => e.Quantity > 0 && e.UnitPrice > 0 && Factor(e) is > 0).ToList();
        var converted = comparable.Select(e => Factor(e) is decimal f && f != 1 ? e with { Quantity = e.Quantity * f, UnitPrice = e.UnitPrice / f } : e).ToList();
        SheetPrice? Purchase(SheetEntryRow? e) => e is null ? null : new(e.UnitPrice, e.Date, codeOf[e.ItemId], e.Supplier, e.Unit);
        var kpis = new SheetKpis(Round(state.Total), Round(state.Stock), Round(state.Average90), Round(state.Average30), Round(state.Rate),
            state.MonthlyBasis, state.Coverage is decimal c ? Round(c) : null, state.RuptureOn, state.Value, state.PartialValue,
            Purchase(comparable.FirstOrDefault()), state.Recurring, state.ActivePeriods, state.Periods, state.AverageThrough)
        { Shared = state.Shared };

        var family = Family(d, state, comparable, Purchase);
        var locations = d.Lots.GroupBy(l => l.Location).Select(g => new SheetLocation(g.Key, names.GetValueOrDefault(g.Key, g.Key),
                RoleName(scope.Role(g.Key)), scope.Counts(g.Key),
                Round(g.Where(l => l.Quantity > 0 && l.Expiry >= today).Sum(l => l.Quantity)),
                Round(g.Where(l => l.Quantity > 0 && l.Expiry < today).Sum(l => l.Quantity))))
            .OrderByDescending(l => l.Quantity).ThenBy(l => l.Code, StringComparer.Ordinal).ToList();
        var risk = state.Expiry.Where(e => e.Batch != null).GroupBy(e => (e.Code, e.Batch!)).ToDictionary(g => g.Key, g => g.Sum(e => e.Quantity));
        var lots = d.Lots.Select(l =>
            {
                var days = l.Untracked ? (int?)null : l.Expiry.DayNumber - today.DayNumber;
                var lotState = l.Untracked ? LotState.SemValidade : days < 0 ? LotState.Vencido
                    : days <= StockRules.ExpiryAlertDays ? LotState.VenceEmBreve : LotState.Valido;
                return new SheetLot(codeOf[l.ItemId], l.Batch, l.Location, names.GetValueOrDefault(l.Location, l.Location), Round(l.Quantity),
                    l.Untracked ? null : l.Expiry, days, lotState, Round(risk.GetValueOrDefault((codeOf[l.ItemId], l.Batch))));
            })
            .OrderBy(l => l.Expiry ?? DateOnly.MaxValue).ThenBy(l => l.Location, StringComparer.Ordinal).ThenBy(l => l.Batch, StringComparer.Ordinal).ToList();

        var consumption = Consumption(d, state);
        var projection = Projection(d, state);
        var purchases = Purchases(d, state, entries, converted, codeOf);
        var status = Status(state);
        var alerts = Alerts(d, state, info, family, lots, purchases, entries, names);
        return new(today, product, highlight, status, rules, kpis, family, locations, lots, consumption, projection, purchases, alerts,
            HomeDashboardService.Rules(), HomeDashboardService.Freshness(home, status == SheetStatus.UnidadeDivergente ? 1 : 0));
    }

    private static decimal Round(decimal value, int digits = 3) => decimal.Round(value, digits, MidpointRounding.AwayFromZero);

    private static string SectionName(int section) =>
        section >= 0 && section < Sections.Names.Length ? Sections.Names[section] : Sections.SectorName(section) ?? "Sem etapa definida";

    private static string? RoleName(PurchaseStockRole? role) => role switch
    {
        PurchaseStockRole.Purchase => "Pedido de compras",
        PurchaseStockRole.Nutrition => "Nutrição",
        PurchaseStockRole.Sterilization => "CME",
        PurchaseStockRole.Hemodialysis => "Hemodiálise",
        PurchaseStockRole.Kit => "Carrinho, maleta ou kit",
        PurchaseStockRole.Other => "Setor",
        _ => null,
    };

    /// <summary>
    /// Situação do produto, a mesma em todas as telas. Uso recorrente: crítico com cobertura abaixo de 15 dias (urgente abaixo de 7).
    /// Uso esporádico: só é crítico o que não pode faltar, quando fica abaixo do mínimo (urgente sem saldo); o resto, com a cobertura
    /// abaixo de 15 dias, fica Sob demanda. Acima de 90 dias é excesso. Com parte do saldo fora do acesso, só o mínimo de um
    /// estoque liberado ainda acusa falta.
    /// </summary>
    public static SheetStatus Status(ProductState s)
    {
        if (s.Rate > 0 && !s.CompatibleUnit) return SheetStatus.UnidadeDivergente;
        if (!s.Shared && !s.Recurring && s.Essential && s.Total <= 0) return SheetStatus.Urgente;
        if (!s.Recurring && s.BelowMinimum) return SheetStatus.Critico;
        if (s.Shared && s.Rate > 0) return SheetStatus.SaldoParcial;
        if (s.Coverage is not decimal coverage) return s.Total > 0 ? SheetStatus.SemConsumo : SheetStatus.SemMovimento;
        if (coverage < StockRules.CriticalCoverageDays)
            return !s.Recurring ? SheetStatus.SobDemanda : coverage < StockRules.UrgentCoverageDays ? SheetStatus.Urgente : SheetStatus.Critico;
        return coverage > StockRules.ExcessCoverageDays ? SheetStatus.Excesso : SheetStatus.Regular;
    }

    /// <summary>Participação de cada membro no consumo da mesma base da média: 90 dias do diário ou as competências fechadas.</summary>
    private static SheetFamily Family(SheetData d, ProductState state, IReadOnlyList<SheetEntryRow> comparable, Func<SheetEntryRow?, SheetPrice?> purchase)
    {
        var home = d.Home;
        var byId = home.Items.ToDictionary(i => i.Id);
        var usage = home.Usage.ToDictionary(u => u.ItemId);
        var months = home.Months.ToLookup(m => m.ItemId);
        decimal Used(int id) => state.MonthlyBasis ? months[id].Sum(m => m.Quantity) : usage.GetValueOrDefault(id)?.Sum90 ?? 0;
        var total = state.Members.Sum(m => Math.Max(0, Used(m)));
        var members = state.Members.Select(id =>
        {
            var item = byId[id];
            var used = Math.Max(0, Used(id));
            return new SheetMember(id, item.Code, item.Name, item.Unit, item.Active, id == state.MasterId,
                Round(state.Valid.Where(b => b.ItemId == id).Sum(b => b.Quantity)), Round(state.Usable.Where(b => b.ItemId == id).Sum(b => b.Quantity)),
                Round(used), total > 0 ? Round(used / total, 4) : null, purchase(comparable.FirstOrDefault(e => e.ItemId == id)));
        }).ToList();
        return new(members, state.MonthlyBasis ? StockRules.FallbackMonths * 30 : StockRules.AverageWindowDays, state.MonthlyBasis, d.Suggestions);
    }

    /// <summary>
    /// 12 competências fechadas (mês importado sem registro da família conta como zero; mês não importado fica vazio), média e
    /// tendência linear das completas, 60 dias do diário e quem consome nas competências do consumo por setor.
    /// </summary>
    private static SheetConsumption Consumption(SheetData d, ProductState state)
    {
        var home = d.Home;
        var current = new DateOnly(home.Today.Year, home.Today.Month, 1);
        var rows = d.History.ToLookup(r => r.Month);
        var months = Enumerable.Range(0, MonthsShown).Select(i => current.AddMonths(i - MonthsShown)).Select(month =>
        {
            var list = rows[month].ToList();
            if (list.Count == 0) return new SheetMonth(month, d.ImportedMonths.Contains(month) ? 0 : null, d.ImportedMonths.Contains(month));
            return new SheetMonth(month, Round(list.Sum(r => r.Quantity)), list.All(r => r.Complete));
        }).ToList();
        var complete = months.Select((m, i) => (Index: i, m.Month, m.Quantity, m.Complete)).Where(m => m.Complete && m.Quantity.HasValue).ToList();
        decimal? average = complete.Count > 0 ? Round(complete.Average(m => m.Quantity!.Value)) : null;
        var trend = Trend(complete.Select(m => (m.Index, m.Month, m.Quantity!.Value)).ToList());

        var byDate = d.Daily.GroupBy(r => r.Date).ToDictionary(g => g.Key, g => g.Sum(r => r.Quantity));
        var days = home.Through is DateOnly through
            ? Enumerable.Range(0, DaysShown).Select(i => through.AddDays(i - DaysShown + 1))
                .Select(date => new SheetDay(date, d.CoveredDates.Contains(date) ? Round(byDate.GetValueOrDefault(date)) : null)).ToList()
            : [];

        var sectors = home.Sectors.GroupBy(s => s.SectorCode).Select(g => (Code: g.Key, Name: g.First().SectorName, Quantity: g.Sum(s => s.Quantity)))
            .Where(s => s.Quantity > 0).ToList();
        var total = sectors.Sum(s => s.Quantity);
        return new(months, average, trend, days, state.MonthlyBasis ? null : Round(state.Average30),
            sectors.OrderByDescending(s => s.Quantity).ThenBy(s => s.Name, StringComparer.Ordinal)
                .Select(s => new SheetSector(s.Code, s.Name, Round(s.Quantity), Round(s.Quantity / total, 4))).ToList(),
            home.SectorFrom, home.SectorTo);
    }

    /// <summary>Reta de mínimos quadrados pelas competências completas; exige 6. Estável quando a inclinação fica dentro de 3% da média por mês.</summary>
    public static SheetTrend? Trend(IReadOnlyList<(int Index, DateOnly Month, decimal Quantity)> points)
    {
        if (points.Count < TrendMinimumMonths) return null;
        var meanX = (decimal)points.Average(p => p.Index);
        var meanY = points.Average(p => p.Quantity);
        var spread = points.Sum(p => (p.Index - meanX) * (p.Index - meanX));
        if (spread == 0) return null;
        var slope = points.Sum(p => (p.Index - meanX) * (p.Quantity - meanY)) / spread;
        var intercept = meanY - slope * meanX;
        decimal? percent = meanY > 0 ? Round(slope / meanY, 4) : null;
        var direction = percent > TrendStableShare ? TrendDirection.Alta : percent < -TrendStableShare ? TrendDirection.Queda : TrendDirection.Estavel;
        var first = points[0];
        var last = points[^1];
        return new(direction, Round(slope), percent, first.Month, Round(Math.Max(0, intercept + slope * first.Index)),
            last.Month, Round(Math.Max(0, intercept + slope * last.Index)));
    }

    /// <summary>A mesma projeção FEFO do painel, dia a dia, com as chegadas das SCs que têm entrega prevista, as perdas por validade e a ruptura.</summary>
    private static SheetProjection Projection(SheetData d, ProductState state)
    {
        var level = Round(state.Rate * StockRules.CriticalCoverageDays);
        if (!state.Recurring || !state.CompatibleUnit || state.Shared) return new(false, Round(state.Rate), level, null, [], []);
        var today = d.Home.Today;
        var (rupture, days) = HomeDashboardService.Simulate(state.Valid.Select(b => (b.Quantity, b.Expiry)),
            state.Incoming.Select(o => (o.Remaining, o.Expected!.Value)), state.Rate, today, StockRules.RuptureHorizonDays);
        var end = today.AddDays(StockRules.RuptureHorizonDays);
        var events = state.Incoming.Where(o => o.Expected < end).OrderBy(o => o.Expected)
            .Select(o => new SheetEvent(o.Expected!.Value, ProjectionEventKind.Chegada, Round(o.Remaining), o.Number))
            .Concat(days.Where(x => x.Expired > 0).Select(x => new SheetEvent(x.Date, ProjectionEventKind.Vencimento, Round(x.Expired), null)))
            .Concat(rupture is DateOnly on ? [new SheetEvent(on, ProjectionEventKind.Ruptura, Round(days.First(x => x.Date == on).Unmet), null)] : [])
            .OrderBy(e => e.Date).ThenBy(e => e.Kind).ToList();
        return new(true, Round(state.Rate), level, rupture, days.Select(x => new SheetPoint(x.Date, Round(x.Stock))).ToList(), events);
    }

    private static SheetPurchases Purchases(SheetData d, ProductState state, IReadOnlyList<SheetEntryRow> entries, IReadOnlyList<SheetEntryRow> comparable,
        IReadOnlyDictionary<int, string> codeOf)
    {
        var orders = state.Orders.OrderBy(o => o.Due ?? DateOnly.MaxValue).ThenBy(o => o.Number, StringComparer.Ordinal)
            .Select(o => new SheetOrder(o.Number, codeOf[o.ItemId], o.Supplier, Round(o.Quantity), Round(o.Received), Round(o.Remaining),
                o.Expected, o.Deadline, o.Due < d.Home.Today)).ToList();
        var requests = d.Requests.OrderBy(r => r.State).ThenByDescending(r => r.Reference).ThenBy(r => r.Request, StringComparer.Ordinal)
            .Select(r => new SheetRequest(r.Request, r.Reference, codeOf[r.ItemId], r.Quantity, r.State)).ToList();
        var since = d.Home.Today.AddMonths(-PriceWindowMonths);
        var window = comparable.Where(e => e.Date > since).ToList();
        var quantity = window.Sum(e => e.Quantity);
        decimal? average = quantity > 0 ? Round(window.Sum(e => e.Quantity * e.UnitPrice) / quantity, 4) : null;
        var last = comparable.FirstOrDefault();
        var previous = last is null ? null : comparable.FirstOrDefault(e => e.Date < last.Date);
        decimal? variation = last is not null && average > 0 ? Round(last.UnitPrice / average.Value - 1, 4) : null;
        return new(orders, requests,
            entries.Take(EntriesShown).Select(e => new SheetEntry(e.Date, codeOf[e.ItemId], e.Supplier, e.Invoice, Round(e.Quantity), e.Unit,
                e.UnitPrice, e.Total)).ToList(),
            new(average, last?.UnitPrice, last?.Date, previous?.UnitPrice, previous?.Date, variation, window.Count));
    }

    /// <summary>Alertas por gravidade: cobertura, ruptura, entrega vencida e unidade; depois giro, validade e lugar; por fim a qualidade dos dados.</summary>
    private static List<SheetAlert> Alerts(SheetData d, ProductState s, DashboardItem info, SheetFamily family, IReadOnlyList<SheetLot> lots,
        SheetPurchases purchases, IReadOnlyList<SheetEntryRow> entries, IReadOnlyDictionary<string, string> names)
    {
        var today = d.Home.Today;
        var alerts = new List<SheetAlert>();
        var status = Status(s);
        if (status is SheetStatus.Urgente or SheetStatus.Critico)
            // No uso esporádico o alerta é do mínimo: a quantidade vai vazia quando não há saldo nenhum.
            alerts.Add(s.Recurring ? new(AlertKind.Cobertura, AlertLevel.Critico, Quantity: Round(s.Coverage ?? 0), Date: s.RuptureOn)
                : new(AlertKind.Essencial, AlertLevel.Critico, Quantity: s.Total > 0 ? s.Minimum?.Quantity : null, Reference: s.Minimum?.Location));
        else if (s.RuptureOn is DateOnly on)
            alerts.Add(new(AlertKind.Ruptura, AlertLevel.Atencao, Date: on, Count: on.DayNumber - today.DayNumber));
        var late = purchases.Orders.Where(o => o.Late).ToList();
        if (late.Count > 0)
            alerts.Add(new(AlertKind.EntregaVencida, AlertLevel.Atencao, Quantity: late.Sum(o => o.Remaining), Date: late.Min(o => o.Expected ?? o.Deadline),
                Count: late.Count, Reference: string.Join(", ", late.Select(o => o.Number).Distinct())));
        if (status == SheetStatus.UnidadeDivergente)
        {
            // As mesmas competências que decidem a compatibilidade no painel.
            var reported = d.Home.Months.Select(m => m.ReportUnit).Where(u => !string.IsNullOrWhiteSpace(u) && !FamilyMatching.SameUnit(u!, info.Unit))
                .Select(u => u!.Trim()).Distinct(StringComparer.OrdinalIgnoreCase);
            alerts.Add(new(AlertKind.UnidadeConsumo, AlertLevel.Atencao, Reference: string.Join(", ", reported), Detail: info.Unit));
        }
        if (s.Target is { } target)
        {
            var elsewhere = s.Usable.Where(b => b.Location != target.To).ToList();
            if (elsewhere.Count > 0)
                alerts.Add(new(AlertKind.Transferencia, AlertLevel.Atencao, Quantity: Round(elsewhere.Sum(b => b.Quantity)),
                    Reference: string.Join(", ", elsewhere.Select(b => b.Location).Distinct().Order(StringComparer.Ordinal)),
                    Target: target.To + " · " + names.GetValueOrDefault(target.To, target.To), Detail: target.Reason));
        }
        if (s.Total > 0 && s.Idle)
            alerts.Add(new(AlertKind.BaixoGiro, AlertLevel.Atencao, Quantity: s.Average90 > 0 ? Round(s.Total / s.Average90) : null, Value: s.Value,
                Date: s.LastPositive));
        var risky = lots.Where(l => l.AtRisk > 0).ToList();
        if (risky.Count > 0)
            alerts.Add(new(AlertKind.Validade, AlertLevel.Atencao, Quantity: risky.Sum(l => l.AtRisk),
                Value: s.Expiry.Any(e => e.Value.HasValue) ? Round(s.Expiry.Sum(e => e.Value ?? 0), 2) : null,
                Date: risky.Min(l => l.Expiry), Count: risky.Count));
        var expired = lots.Where(l => l.State == LotState.Vencido && l.Quantity > 0 && l.Expiry?.Year >= 2000).ToList();
        if (expired.Count > 0)
            alerts.Add(new(AlertKind.LoteVencido, AlertLevel.Atencao, Quantity: expired.Sum(l => l.Quantity), Count: expired.Count));
        var negative = lots.Where(l => l.Quantity < 0).ToList();
        if (negative.Count > 0)
            alerts.Add(new(AlertKind.SaldoNegativo, AlertLevel.Atencao, Quantity: negative.Sum(l => l.Quantity), Count: negative.Count));
        if (s.Shared) alerts.Add(new(AlertKind.SaldoParcial, AlertLevel.Informativo));
        if (status == SheetStatus.SobDemanda) alerts.Add(new(AlertKind.SobDemanda, AlertLevel.Informativo, Count: s.ActivePeriods));
        var limit = today.AddYears(DataHealthService.PlausibleValidityYears);
        var implausible = lots.Count(l => l.Expiry is DateOnly e && (e.Year < 2000 || e > limit));
        if (implausible > 0) alerts.Add(new(AlertKind.ValidadeImplausivel, AlertLevel.Informativo, Count: implausible));
        var units = entries.Where(e => e.Date >= today.AddDays(-DataHealthService.EntryWindowDays)
                && d.Home.Items.First(i => i.Id == e.ItemId) is var item && !DataHealthService.SameUnit(e.Unit, item.Unit)
                // Nota por embalagem com volume conhecido em produto de mL já é convertida: não é dado a corrigir.
                && !(PackagePricing.IsMilliliter(item.Unit) && PackagePricing.Factor(e.Unit, item.Unit, item.Name, item.Milliliters) is > 0)).ToList();
        if (units.Count > 0)
            alerts.Add(new(AlertKind.UnidadeEntrada, AlertLevel.Informativo, Date: units.Max(e => e.Date),
                Reference: string.Join(", ", units.Select(e => e.Unit.Trim()).Distinct(StringComparer.OrdinalIgnoreCase)), Detail: info.Unit));
        if (d.LastClosedMonth is DateOnly closed)
        {
            var consumed = d.History.Where(m => m.Month == closed && m.Quantity > 0).Select(m => m.ItemId).Distinct()
                .Select(id => d.Home.Items.First(i => i.Id == id).Code).ToList();
            var missing = consumed.Where(code => !d.PricedLastClosed.Contains(code)).ToList();
            if (missing.Count > 0)
                alerts.Add(new(AlertKind.PrecoAusente, AlertLevel.Informativo, Date: closed, Count: missing.Count, Reference: string.Join(", ", missing)));
        }
        if (s.PartialValue && s.Total > 0) alerts.Add(new(AlertKind.ValorParcial, AlertLevel.Informativo));
        if (DataHealthService.NeedsCategory(info.Type)) alerts.Add(new(AlertKind.CategoriaPendente, AlertLevel.Informativo));
        if (s.MonthlyBasis && s.Average90 > 0) alerts.Add(new(AlertKind.MediaMensal, AlertLevel.Informativo));
        if (family.Suggestions.Count > 0) alerts.Add(new(AlertKind.Sugestoes, AlertLevel.Informativo, Count: family.Suggestions.Count));
        return alerts;
    }
}
