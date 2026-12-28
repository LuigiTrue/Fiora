using System.ComponentModel.DataAnnotations;
using System.Data;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Models.Analytics;
using Fiora.Services.Implementatios;
using Fiora.Services.Import;
using Fiora.Services.Purchasing;
using Fiora.Services.Replenishment;

namespace Fiora.Services.Intelligence;

// Itens em estoque (docs/itens-em-estoque.md): lista única de produtos, um por família, com as regras do painel do Início.

/// <summary>Situações que podem ser combinadas no filtro. O produto entra quando atende a pelo menos uma das marcadas.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<StockSituation>))]
public enum StockSituation { Critico, Urgente, SobDemanda, Ruptura, Regular, Excesso, Parado, SemConsumo, SemMovimento, UnidadeDivergente, SaldoParcial }

[JsonConverter(typeof(JsonStringEnumConverter<StockItemOrder>))]
public enum StockItemOrder { Cobertura, Nome, Saldo, Valor, Ruptura, Validade }

/// <summary>Filtros da tela. Vêm do endereço da página, com os mesmos nomes.</summary>
public sealed class StockItemsFilter
{
    public const string None = "sem";

    [FromQuery(Name = "busca"), StringLength(100)] public string? Search { get; set; }
    [FromQuery(Name = "situacao")] public StockSituation[] Situations { get; set; } = [];
    /// <summary>Código do estoque vinculado ao produto (padrão ou adicional).</summary>
    [FromQuery(Name = "estoque"), StringLength(50)] public string? Stock { get; set; }
    /// <summary>Código do local que guarda saldo válido do produto.</summary>
    [FromQuery(Name = "local"), StringLength(50)] public string? Place { get; set; }
    /// <summary><c>com</c> ou <c>sem</c> saldo válido.</summary>
    [FromQuery(Name = "saldo"), RegularExpression("com|sem")] public string? Balance { get; set; }
    [FromQuery(Name = "coberturaMin"), Range(0, 100000)] public int? CoverageFrom { get; set; }
    [FromQuery(Name = "coberturaMax"), Range(0, 100000)] public int? CoverageTo { get; set; }
    /// <summary>Saldo que vence em até 30, 60 ou 90 dias, ou <c>vencido</c>.</summary>
    [FromQuery(Name = "validade"), RegularExpression("30|60|90|vencido")] public string? Expiry { get; set; }
    /// <summary>A, B, C ou <c>sem</c>.</summary>
    [FromQuery(Name = "abc"), RegularExpression("A|B|C|sem")] public string? Abc { get; set; }
    /// <summary>X, Y, Z ou <c>sem</c>.</summary>
    [FromQuery(Name = "xyz"), RegularExpression("X|Y|Z|sem")] public string? Xyz { get; set; }
    /// <summary><c>com</c> ou <c>sem</c> SC aberta; <c>atrasada</c> pede SC aberta com a data de entrega vencida.</summary>
    [FromQuery(Name = "sc"), RegularExpression("com|sem|atrasada")] public string? Request { get; set; }
    [FromQuery(Name = "fornecedor"), StringLength(255)] public string? Supplier { get; set; }
    /// <summary>Id do tipo em vigor do produto, ou <c>sem</c>.</summary>
    [FromQuery(Name = "tipoProduto"), RegularExpression(@"sem|[1-9]\d{0,8}")] public string? Type { get; set; }
    /// <summary>Ids das espécies: vale qualquer uma do mesmo grupo e uma de cada grupo. Espécie que não existe é ignorada.</summary>
    [FromQuery(Name = "especie"), MaxLength(100)] public int[] Species { get; set; } = [];
    [FromQuery(Name = "semEspecie")] public bool NoSpecies { get; set; }
    [FromQuery(Name = "ordem")] public StockItemOrder Order { get; set; } = StockItemOrder.Cobertura;
    [FromQuery(Name = "desc")] public bool Descending { get; set; }
    [FromQuery(Name = "pagina"), Range(1, 100000)] public int Page { get; set; } = 1;
    [FromQuery(Name = "tamanho"), Range(1, 10000)] public int PageSize { get; set; } = StockItemsService.DefaultPageSize;
}

public sealed record StockPlace([property: Required] string Code, [property: Required] string Name);

/// <summary>SCs abertas do produto: quantas, quanto falta chegar, a data mais próxima e se alguma passou da data.</summary>
public sealed record StockItemRequest([property: Required] int Count, [property: Required] string Number, [property: Required] decimal Missing,
    DateOnly? Expected, [property: Required] bool Late);

public sealed record StockItemRow(
    [property: Required] int ItemId,
    [property: Required] string Code,
    [property: Required] string Name,
    [property: Required] string Unit,
    [property: Required] bool Active,
    /// <summary>Nome do tipo em vigor em Configurações; vazio para produto sem tipo.</summary>
    string? Type,
    /// <summary>Nomes das espécies em vigor, de A a Z.</summary>
    [property: Required] string[] Species,
    [property: Required] SheetStatus Status,
    /// <summary>Zera em até 180 dias, fora da faixa crítica.</summary>
    [property: Required] bool Rupture,
    [property: Required] bool Idle,
    [property: Required] decimal Stock,
    /// <summary>Saldo no local escolhido no filtro; vazio sem o filtro.</summary>
    decimal? PlaceStock,
    [property: Required] decimal DailyAverage,
    decimal? Coverage,
    DateOnly? RuptureOn,
    decimal? Value,
    [property: Required] bool PartialValue,
    /// <summary>Estoques vinculados, o padrão primeiro.</summary>
    [property: Required] StockPlace[] Stocks,
    string? Abc,
    XyzCriticality? Xyz,
    /// <summary>Menor validade entre os lotes com saldo válido; vazia quando nenhum lote tem validade.</summary>
    DateOnly? NextExpiry,
    [property: Required] decimal Expired,
    StockItemRequest? Request,
    string? Supplier,
    /// <summary>Código do filho da família que casou com a busca, quando o próprio mestre não casa.</summary>
    string? Match);

/// <summary>Quantos produtos cada situação tem com os outros filtros aplicados (o filtro de situação não entra na conta).</summary>
public sealed record StockSituationCount([property: Required] StockSituation Situation, [property: Required] int Products);

/// <summary>
/// Totais da tela. <c>Products</c> e <c>Value</c> são do resultado filtrado; <c>Catalog</c>, de todos os produtos avaliados.
/// Situações, críticos sem SC aberta e SC atrasada ignoram o filtro de situação, para a escolha não zerar as outras.
/// </summary>
public sealed record StockItemsSummary([property: Required] int Products, [property: Required] int Catalog, decimal? Value,
    [property: Required] int Unpriced, [property: Required] int CriticalUncovered, [property: Required] int Late,
    [property: Required] StockSituationCount[] Situations);

/// <summary>Valores que existem na base, para montar os filtros sem oferecer opção vazia.</summary>
public sealed record StockItemsOptions([property: Required] StockPlace[] Stocks, [property: Required] StockPlace[] Places,
    [property: Required] string[] Suppliers);

public sealed record StockItemsPage([property: Required] DateOnly Today, [property: Required] StockItemRow[] Rows, [property: Required] int Page,
    [property: Required] int Pages, [property: Required] int PageSize, [property: Required] StockItemsSummary Summary,
    [property: Required] StockItemsOptions Options, [property: Required] DashboardRules Rules, [property: Required] DashboardFreshness Freshness);

/// <summary>Produto pronto para filtrar: a linha da tela mais os saldos por local e os nomes da família.</summary>
public sealed record StockItemEntry(StockItemRow Row, IReadOnlyDictionary<string, decimal> Places, IReadOnlyList<DateOnly> Expiries,
    IReadOnlyList<(string Code, string Name)> Members);

public sealed record StockItemsBase(DateOnly Today, IReadOnlyList<StockItemEntry> Entries, StockItemsOptions Options, DashboardFreshness Freshness)
{
    /// <summary>Tipo e espécies pelo código do produto; quem não está aqui não tem tipo.</summary>
    public IReadOnlyDictionary<string, ProductClass> Classes { get; init; } = new Dictionary<string, ProductClass>();
    /// <summary>Grupo de cada espécie em uso.</summary>
    public IReadOnlyDictionary<int, int?> SpeciesGroups { get; init; } = new Dictionary<int, int?>();

    /// <summary>A mesma lista com o tipo e as espécies do cadastro, para filtrar e para mostrar em cada linha.</summary>
    public StockItemsBase Classified(ProductClasses classes)
    {
        var byCode = classes.Products.ToDictionary(p => p.Code, StringComparer.Ordinal);
        var types = classes.Types.ToDictionary(t => t.Id, t => t.Name);
        return this with
        {
            Classes = byCode, SpeciesGroups = classes.Species.ToDictionary(s => s.Id, s => s.GroupId),
            Entries = Entries.Select(e => byCode.GetValueOrDefault(e.Row.Code) is not { } c ? e : e with
            {
                Row = e.Row with
                {
                    Type = c.TypeId is int type ? types.GetValueOrDefault(type) : null,
                    Species = classes.Species.Where(s => c.Species.Contains(s.Id)).Select(s => s.Name).ToArray(),
                },
            }).ToList(),
        };
    }
}

public sealed class StockItemsService(IDbContextFactory<AppDbContext> factory, TimeProvider clock, IMemoryCache memory)
{
    public const int DefaultPageSize = 30;
    public const int SupplierWindowMonths = 24;
    /// <summary>Tempo em que filtros e páginas reaproveitam o mesmo cálculo.</summary>
    public static readonly TimeSpan Reuse = TimeSpan.FromSeconds(30);

    public async Task<StockItemsPage> ReadAsync(StockItemsFilter filter, CancellationToken token)
    {
        var today = ReportCalendar.Today(clock);
        var source = await memory.GetOrCreateAsync(("stock-items", today, AccessContext.Current.Signature), async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = Reuse;
            await using var db = await factory.CreateDbContextAsync(token);
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
            var data = await LoadAsync(db, today, token);
            await tx.CommitAsync(token);
            return data;
        });
        return Page(source!, filter);
    }

    internal static async Task<StockItemsBase> LoadAsync(AppDbContext db, DateOnly today, CancellationToken token)
    {
        var home = await HomeDashboardService.LoadAsync(db, today, token);
        var links = await StockLinks.ReadAsync(db, token);
        var since = today.AddMonths(-SupplierWindowMonths);
        var suppliers = (await db.StockEntries.AsNoTracking()
                .Where(e => e.DocumentTypeCode == "1" && e.Supplier != "" && e.EntryDate >= since && e.EntryDate <= today)
                .GroupBy(e => e.ItemId)
                .Select(g => g.OrderByDescending(e => e.EntryDate).ThenByDescending(e => e.Id)
                    .Select(e => new { e.ItemId, e.EntryDate, e.Supplier }).First()).ToListAsync(token))
            .Select(e => (e.ItemId, e.EntryDate, Supplier: e.Supplier.Trim())).ToList();
        return Prepare(home, links, home.Solicitations, suppliers).Classified(await ProductClasses.LoadAsync(db, token));
    }

    public static StockItemsBase Prepare(HomeData home, IReadOnlyCollection<StockLinks.Link> links, IReadOnlyCollection<OpenSolicitationLine> requests,
        IReadOnlyCollection<(int ItemId, DateOnly On, string Supplier)> suppliers)
    {
        var today = home.Today;
        var names = home.Locations.GroupBy(l => l.Code).ToDictionary(g => g.Key, g => g.First().Name);
        StockPlace Place(string code) => new(code, names.GetValueOrDefault(code, code));
        var balances = home.Balances.ToLookup(b => b.ItemId);
        var linked = links.ToLookup(l => l.ItemId);
        var bought = suppliers.ToLookup(s => s.ItemId);
        var items = home.Items.ToDictionary(i => i.Id);
        // O relatório do Soul MV pode trazer o código sem os zeros à esquerda; a comparação ignora os zeros, o cadastro não muda.
        var open = requests.ToLookup(r => SolicitationProgress.CodeKey(r.Code));
        var entries = HomeDashboardService.States(home).Select(p =>
        {
            var (info, state) = p;
            var members = state.Members.Where(items.ContainsKey).Select(m => items[m]).ToList();
            var status = ProductSheetService.Status(state);
            var critical = status is SheetStatus.Critico or SheetStatus.Urgente;
            var lines = members.SelectMany(m => open[SolicitationProgress.CodeKey(m.Code)]).DistinctBy(l => l.LineId).OrderBy(l => l.IssuedOn).ToList();
            var expiries = state.Valid.Where(b => b.Expiry < DateOnly.FromDateTime(Batch.NoExpiry)).Select(b => b.Expiry).Distinct().Order().ToList();
            var supplier = state.Members.SelectMany(m => bought[m]).OrderByDescending(s => s.On).Select(s => s.Supplier).FirstOrDefault();
            var row = new StockItemRow(info.Id, info.Code, info.Name, info.Unit, info.Active, null, [], status, !critical && state.RuptureOn != null,
                state.Total > 0 && state.Idle, Round(state.Total), null, Round(state.Rate), state.Coverage is decimal c ? Round(c) : null,
                state.RuptureOn, state.Total > 0 ? state.Value : null, state.PartialValue,
                StockLinks.Order(linked[info.Id]).Select(Place).ToArray(), home.Abc.GetValueOrDefault(info.Code), info.Criticality,
                expiries.Count > 0 ? expiries[0] : null,
                Round(state.Members.SelectMany(m => balances[m]).Where(b => b.Expiry < today).Sum(b => b.Quantity)),
                lines.Count == 0 ? null : new(lines.Select(l => l.SolicitationId).Distinct().Count(), lines[^1].Number, Round(lines.Sum(l => l.Missing)),
                    lines.Min(l => l.Due), lines.Any(l => l.Late(today))),
                supplier, null);
            return new StockItemEntry(row, state.Valid.GroupBy(b => b.Location).ToDictionary(g => g.Key, g => Round(g.Sum(b => b.Quantity))),
                expiries, members.Select(m => (m.Code, m.Name)).ToList());
        }).ToList();
        StockPlace[] Known(IEnumerable<string> codes) => codes.Distinct().OrderBy(c => c.Length).ThenBy(c => c, StringComparer.Ordinal).Select(Place).ToArray();
        var options = new StockItemsOptions(Known(entries.SelectMany(e => e.Row.Stocks.Select(s => s.Code))), Known(entries.SelectMany(e => e.Places.Keys)),
            entries.Select(e => e.Row.Supplier).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToArray());
        var mismatch = entries.Count(e => e.Row.Status == SheetStatus.UnidadeDivergente);
        return new(today, entries, options, HomeDashboardService.Freshness(home, mismatch));
    }

    public static StockItemsPage Page(StockItemsBase source, StockItemsFilter f)
    {
        var scope = Filter(source, f).ToList();
        var rows = f.Situations.Length == 0 ? scope : scope.Where(r => f.Situations.Any(s => Is(r, s))).ToList();
        var summary = new StockItemsSummary(rows.Count, source.Entries.Count, rows.Any(r => r.Value.HasValue) ? rows.Sum(r => r.Value ?? 0) : null,
            rows.Count(r => r.Stock > 0 && r.PartialValue), scope.Count(r => IsCritical(r) && r.Request is null),
            scope.Count(r => r.Request is { Late: true }),
            Enum.GetValues<StockSituation>().Select(s => new StockSituationCount(s, scope.Count(r => Is(r, s)))).ToArray());
        var pages = Math.Max(1, (int)Math.Ceiling(rows.Count / (double)f.PageSize));
        var page = Math.Min(f.Page, pages);
        return new(source.Today, Sort(rows, f).Skip((page - 1) * f.PageSize).Take(f.PageSize).ToArray(), page, pages, f.PageSize, summary, source.Options,
            HomeDashboardService.Rules(), source.Freshness);
    }

    private static bool IsCritical(StockItemRow r) => r.Status is SheetStatus.Critico or SheetStatus.Urgente;

    private static bool Is(StockItemRow r, StockSituation situation) => situation switch
    {
        StockSituation.Critico => IsCritical(r),
        StockSituation.Urgente => r.Status == SheetStatus.Urgente,
        StockSituation.SobDemanda => r.Status == SheetStatus.SobDemanda,
        StockSituation.Ruptura => r.Rupture,
        StockSituation.Regular => r.Status == SheetStatus.Regular,
        StockSituation.Excesso => r.Status == SheetStatus.Excesso,
        StockSituation.Parado => r.Idle,
        StockSituation.SemConsumo => r.Status == SheetStatus.SemConsumo,
        StockSituation.SemMovimento => r.Status == SheetStatus.SemMovimento,
        StockSituation.SaldoParcial => r.Status == SheetStatus.SaldoParcial,
        _ => r.Status == SheetStatus.UnidadeDivergente,
    };

    /// <summary>Todos os filtros, menos o de situação.</summary>
    private static IEnumerable<StockItemRow> Filter(StockItemsBase source, StockItemsFilter f)
    {
        var term = f.Search?.Trim() ?? "";
        var rank = ProductSheetService.Ranker(term);
        var supplier = FamilyMatching.Normalize(f.Supplier?.Trim() ?? "");
        var species = new SpeciesChoice(f.Species, source.SpeciesGroups);
        int? type = int.TryParse(f.Type, out var id) ? id : null;
        foreach (var entry in source.Entries)
        {
            var r = entry.Row;
            var classified = source.Classes.GetValueOrDefault(r.Code);
            if (!string.IsNullOrEmpty(f.Type) && classified?.TypeId != type) continue;
            if (f.NoSpecies && classified is { Species.Length: > 0 } || !species.Matches(classified?.Species ?? [])) continue;
            if (!string.IsNullOrEmpty(f.Stock) && r.Stocks.All(s => s.Code != f.Stock)) continue;
            if (!string.IsNullOrEmpty(f.Place) && !entry.Places.ContainsKey(f.Place)) continue;
            if (f.Balance == "com" && r.Stock <= 0 || f.Balance == StockItemsFilter.None && r.Stock > 0) continue;
            // Sem cobertura calculada não dá para dizer que o produto está na faixa pedida.
            if ((f.CoverageFrom != null || f.CoverageTo != null) && r.Coverage is null) continue;
            if (r.Coverage < f.CoverageFrom || r.Coverage > f.CoverageTo) continue;
            if (f.Expiry == "vencido" && r.Expired <= 0) continue;
            if (int.TryParse(f.Expiry, out var days) && !entry.Expiries.Any(e => e <= source.Today.AddDays(days))) continue;
            if (!string.IsNullOrEmpty(f.Abc) && (r.Abc ?? StockItemsFilter.None) != f.Abc) continue;
            if (!string.IsNullOrEmpty(f.Xyz) && (r.Xyz?.ToString() ?? StockItemsFilter.None) != f.Xyz) continue;
            if (f.Request == "com" && r.Request is null || f.Request == StockItemsFilter.None && r.Request != null
                || f.Request == "atrasada" && r.Request is not { Late: true }) continue;
            if (supplier.Length > 0 && !FamilyMatching.Normalize(r.Supplier ?? "").Contains(supplier, StringComparison.Ordinal)) continue;
            string? match = null;
            if (term.Length > 0 && rank(r.Code, r.Name) is null)
            {
                match = entry.Members.Where(m => rank(m.Code, m.Name).HasValue).Select(m => m.Code).FirstOrDefault();
                if (match is null) continue;
            }
            yield return r with { Match = match, PlaceStock = string.IsNullOrEmpty(f.Place) ? null : entry.Places[f.Place] };
        }
    }

    /// <summary>Quem não tem o dado da coluna fica sempre no fim, nas duas direções.</summary>
    private static IEnumerable<StockItemRow> Sort(List<StockItemRow> rows, StockItemsFilter f)
    {
        IOrderedEnumerable<StockItemRow> By<T>(Func<StockItemRow, T?> key) where T : struct, IComparable<T> =>
            f.Descending ? rows.OrderBy(r => key(r) is null).ThenByDescending(key) : rows.OrderBy(r => key(r) is null).ThenBy(key);
        var ordered = f.Order switch
        {
            StockItemOrder.Nome => f.Descending ? rows.OrderByDescending(Name, StringComparer.Ordinal) : rows.OrderBy(Name, StringComparer.Ordinal),
            StockItemOrder.Saldo => By<decimal>(r => r.PlaceStock ?? r.Stock),
            StockItemOrder.Valor => By<decimal>(r => r.Value),
            StockItemOrder.Ruptura => By<DateOnly>(r => r.RuptureOn),
            StockItemOrder.Validade => By<DateOnly>(r => r.NextExpiry),
            _ => By<decimal>(r => r.Coverage),
        };
        return ordered.ThenBy(Name, StringComparer.Ordinal).ThenBy(r => r.Code, StringComparer.Ordinal);
        static string Name(StockItemRow r) => FamilyMatching.Normalize(r.Name);
    }

    private static decimal Round(decimal value) => decimal.Round(value, 3, MidpointRounding.AwayFromZero);
}
