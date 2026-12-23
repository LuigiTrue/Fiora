using System.ComponentModel.DataAnnotations;
using System.Data;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Models.Analytics;
using Fiora.Services.Import;
using Fiora.Services.Purchasing;

namespace Fiora.Services.Intelligence;

// Aba Atenção da Análise de estoque (docs/analise-estoque.md): um produto por família, com todas as ocorrências dele.

[JsonConverter(typeof(JsonStringEnumConverter<AttentionKind>))]
public enum AttentionKind
{
    /// <summary>Estoque crítico e nenhuma SC aberta.</summary>
    CriticoSemSc,
    /// <summary>O estoque acaba antes da próxima entrega prevista, ou a única entrega prevista já venceu.</summary>
    AcabaAntes,
    /// <summary>Vai acabar em até 180 dias e a SC aberta está sem data prevista de entrega.</summary>
    SemPrazo,
    /// <summary>A última compra ficou acima da média de 12 meses corrigida pelo IPCA.</summary>
    Preco,
    /// <summary>Cobertura acima do limite, ou nenhum consumo em 180 dias.</summary>
    Excesso,
}

/// <summary>SC que explica a ocorrência de entrega. <c>Missing</c> é o que falta receber no item.</summary>
public sealed record AttentionDelivery([property: Required] int SolicitationId, [property: Required] int LineId, [property: Required] string Number,
    [property: Required] decimal Missing, DateOnly? Expected);

/// <summary>Última compra contra a média de 12 meses, e a compra anterior para o detalhe. Preços na unidade do cadastro.</summary>
public sealed record AttentionPrice([property: Required] decimal Current, [property: Required] DateOnly CurrentOn, [property: Required] string Supplier,
    [property: Required] decimal Average, [property: Required] int Purchases, [property: Required] decimal Increase, [property: Required] decimal Previous,
    [property: Required] DateOnly PreviousOn, [property: Required] decimal PreviousCorrected);

public sealed record AttentionRow([property: Required] int ItemId, [property: Required] string Code, [property: Required] string Name,
    [property: Required] string Unit, [property: Required] ItemType Group, [property: Required] decimal Stock, [property: Required] decimal DailyAverage,
    decimal? Coverage,
    /// <summary>Dia em que o estoque de hoje acaba, sem contar o que ainda vai chegar. Vazia no uso esporádico.</summary>
    DateOnly? RuptureOn,
    DateOnly? LastConsumption, decimal? Value, string? Abc, XyzCriticality? Xyz,
    [property: Required] AttentionKind[] Kinds, AttentionDelivery? Delivery, AttentionPrice? Price);

public sealed record AttentionCount([property: Required] AttentionKind Kind, [property: Required] int Products);

public sealed record AlertLimits([Range(1, 3650)] int CoverageDays, [Range(typeof(decimal), "0", "1000")] decimal PriceIncrease);

/// <summary><c>IpcaThrough</c> é o último mês do IPCA guardado; sem índice, a comparação de preço fica desligada.</summary>
public sealed record AttentionReport([property: Required] DateOnly Today, [property: Required] AttentionRow[] Rows, [property: Required] AttentionCount[] Counts,
    [property: Required] AlertLimits Limits, DateOnly? IpcaThrough, [property: Required] DashboardRules Rules, [property: Required] DashboardFreshness Freshness);

/// <summary>Compra com nota, com preço e quantidade já na unidade do cadastro.</summary>
public sealed record PricedEntry(int ItemId, long Id, DateOnly On, decimal UnitPrice, decimal Quantity, string Supplier);

public sealed class StockAttentionService(IDbContextFactory<AppDbContext> factory, TimeProvider clock)
{
    public const int PriceWindowMonths = 12;

    public async Task<AttentionReport> ReadAsync(CancellationToken token)
    {
        var today = ReportCalendar.Today(clock);
        await using var db = await factory.CreateDbContextAsync(token);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        var home = await HomeDashboardService.LoadAsync(db, today, token);
        var entries = await EntriesAsync(db, home, token);
        var ipca = await IpcaService.ReadAsync(db, token);
        var limits = await LimitsAsync(db, token);
        await tx.CommitAsync(token);
        return Build(home, home.Solicitations, entries, ipca, limits);
    }

    public async Task<AlertLimits> ReadLimitsAsync(CancellationToken token)
    {
        await using var db = await factory.CreateDbContextAsync(token);
        return await LimitsAsync(db, token);
    }

    public async Task<AlertLimits> SaveLimitsAsync(AlertLimits limits, string actor, CancellationToken token)
    {
        await using var db = await factory.CreateDbContextAsync(token);
        var row = await db.Set<StockAlertSettings>().SingleOrDefaultAsync(token);
        if (row is null) db.Add(row = new());
        (row.CoverageDays, row.PriceIncrease, row.UpdatedBy, row.UpdatedAt) =
            (limits.CoverageDays, decimal.Round(limits.PriceIncrease, 1, MidpointRounding.AwayFromZero), actor, clock.GetUtcNow());
        await db.SaveChangesAsync(token);
        return new(row.CoverageDays, row.PriceIncrease);
    }

    private static async Task<AlertLimits> LimitsAsync(AppDbContext db, CancellationToken token) =>
        await db.Set<StockAlertSettings>().AsNoTracking().SingleOrDefaultAsync(token) is { } row
            ? new(row.CoverageDays, row.PriceIncrease) : new(StockAlertSettings.DefaultCoverageDays, StockAlertSettings.DefaultPriceIncrease);

    /// <summary>Entradas com nota de 24 meses: 12 para a compra atual e 12 para a média antes dela.</summary>
    private static async Task<IReadOnlyList<PricedEntry>> EntriesAsync(AppDbContext db, HomeData home, CancellationToken token)
    {
        var since = home.Today.AddMonths(-2 * PriceWindowMonths);
        var items = home.Items.ToDictionary(i => i.Id);
        var rows = await db.StockEntries.AsNoTracking()
            .Where(e => e.DocumentTypeCode == "1" && e.EntryDate >= since && e.EntryDate <= home.Today && e.UnitPrice > 0 && e.Quantity > 0)
            .Select(e => new { e.Id, e.ItemId, e.EntryDate, e.UnitPrice, e.Quantity, e.Unit, e.Supplier }).ToListAsync(token);
        return (from e in rows
                let item = items.GetValueOrDefault(e.ItemId)
                where item != null
                let factor = PackagePricing.EntryFactor(e.Unit, item.Unit, item.Name, item.Milliliters)
                where factor > 0
                select new PricedEntry(e.ItemId, e.Id, e.EntryDate, e.UnitPrice / factor.Value, e.Quantity * factor.Value, e.Supplier.Trim())).ToList();
    }

    public static AttentionReport Build(HomeData home, IReadOnlyCollection<OpenSolicitationLine> requests, IReadOnlyCollection<PricedEntry> entries,
        IpcaSeries ipca, AlertLimits limits)
    {
        var today = home.Today;
        var codes = home.Items.ToDictionary(i => i.Id, i => i.Code);
        var open = requests.ToLookup(r => SolicitationProgress.CodeKey(r.Code));
        var bought = entries.ToLookup(e => e.ItemId);
        var rows = new List<AttentionRow>();
        foreach (var (info, state) in HomeDashboardService.States(home))
        {
            var status = ProductSheetService.Status(state);
            var critical = status is SheetStatus.Critico or SheetStatus.Urgente;
            var lines = state.Members.Where(codes.ContainsKey).SelectMany(m => open[SolicitationProgress.CodeKey(codes[m])]).DistinctBy(l => l.LineId)
                .OrderBy(l => l.IssuedOn).ThenBy(l => l.LineId).ToList();
            // A ruptura aqui parte só do que está no estoque: a pergunta é se ele dura até a entrega. O que não pode faltar e está
            // zerado já acabou, mesmo com uso esporádico.
            var rupture = critical && state.Total <= 0 ? today : state.Coverage is null || !state.Recurring ? (DateOnly?)null : HomeDashboardService.Project(state.Valid.Select(b => (b.Quantity, b.Expiry)), [], state.Rate, today,
                StockRules.DeliveryHorizonDays);
            var next = lines.Where(l => l.Expected >= today).MinBy(l => l.Expected);
            var overdue = lines.Where(l => l.Expected < today).MinBy(l => l.Expected);
            var kinds = new List<AttentionKind>();
            OpenSolicitationLine? delivery = null;
            if (critical && lines.Count == 0) kinds.Add(AttentionKind.CriticoSemSc);
            if (rupture is DateOnly end && lines.Count > 0)
            {
                if (next is null && overdue is null)
                {
                    delivery = lines[0];
                    kinds.Add(AttentionKind.SemPrazo);
                }
                else if (next is null || end < next.Expected)
                {
                    delivery = next ?? overdue;
                    kinds.Add(AttentionKind.AcabaAntes);
                }
            }
            var price = Compare(state.Members.SelectMany(m => bought[m]), ipca, today);
            if (price is not null && price.Increase * 100 > limits.PriceIncrease) kinds.Add(AttentionKind.Preco);
            else price = null;
            if (state.Total > 0 && (state.Sum180 <= 0 || state.Coverage > limits.CoverageDays)) kinds.Add(AttentionKind.Excesso);
            if (kinds.Count == 0) continue;
            rows.Add(new(info.Id, info.Code, info.Name, info.Unit, info.Type, Round(state.Total), Round(state.Rate),
                state.Coverage is decimal c ? Round(c) : null, rupture, state.LastPositive, state.Total > 0 ? state.Value : null,
                home.Abc.GetValueOrDefault(info.Code), info.Criticality, [.. kinds],
                delivery is null ? null : new(delivery.SolicitationId, delivery.LineId, delivery.Number, Round(delivery.Missing), delivery.Expected), price));
        }
        // Primeiro o que pode faltar, pela data; depois os preços, do maior aumento para o menor; por fim o estoque alto, por valor.
        var ordered = rows.OrderBy(r => (int)r.Kinds[0]).ThenBy(r => r.Kinds[0] < AttentionKind.Preco ? r.RuptureOn ?? DateOnly.MaxValue : DateOnly.MinValue)
            .ThenByDescending(r => r.Kinds[0] == AttentionKind.Preco ? r.Price!.Increase : r.Value ?? 0).ThenBy(r => r.Name, StringComparer.Ordinal).ToArray();
        return new(today, ordered, Enum.GetValues<AttentionKind>().Select(k => new AttentionCount(k, rows.Count(r => r.Kinds.Contains(k)))).ToArray(),
            limits, ipca.Through, HomeDashboardService.Rules(), HomeDashboardService.Freshness(home));
    }

    /// <summary>
    /// Compra mais recente (dos últimos 12 meses) contra a média, ponderada pela quantidade, das compras dos 12 meses antes
    /// dela, cada uma corrigida pelo IPCA até o mês da compra atual. Nula sem compra para comparar ou sem índice.
    /// </summary>
    public static AttentionPrice? Compare(IEnumerable<PricedEntry> entries, IpcaSeries ipca, DateOnly today)
    {
        var sorted = entries.OrderByDescending(e => e.On).ThenByDescending(e => e.Id).ToList();
        if (sorted.Count < 2 || sorted[0] is not { } current || current.On <= today.AddMonths(-PriceWindowMonths)) return null;
        var since = current.On.AddMonths(-PriceWindowMonths);
        var before = sorted.Where(e => e.On < current.On && e.On >= since)
            .Select(e => (Entry: e, Corrected: e.UnitPrice * ipca.Factor(e.On, current.On))).Where(e => e.Corrected.HasValue).ToList();
        if (before.Count == 0) return null;
        var average = before.Sum(e => e.Corrected!.Value * e.Entry.Quantity) / before.Sum(e => e.Entry.Quantity);
        var (previous, corrected) = before[0];
        return new(Round(current.UnitPrice, 4), current.On, current.Supplier, Round(average, 4), before.Count, Round(current.UnitPrice / average - 1, 4),
            Round(previous.UnitPrice, 4), previous.On, Round(corrected!.Value, 4));
    }

    private static decimal Round(decimal value, int digits = 3) => decimal.Round(value, digits, MidpointRounding.AwayFromZero);
}
