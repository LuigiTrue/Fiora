using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Models.Analytics;
using Fiora.Services.Implementatios;

namespace Fiora.Services.Intelligence;

/// <summary>Regularidade do consumo mensal, medida pelo coeficiente de variação. Não é a criticidade XYZ.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ConsumptionRegularity { Regular, Variavel, Irregular, Insuficiente }

public sealed record AbcXyzItem(int? ItemId, string Code, string Name, string? Unit, bool Active,
    string? Class, int? Rank, decimal? Value, decimal? Share, decimal? Cumulative, decimal Quantity,
    int MonthsWithConsumption, decimal? Variation, ConsumptionRegularity Regularity,
    XyzCriticality? Criticality, int CriticalityVersion, int MonthsWithIssues);

public sealed record MonthOption(DateOnly Month, bool Complete);

public sealed record AbcXyzReport(DateOnly From, DateOnly To, IReadOnlyList<MonthOption> Months,
    IReadOnlyList<DateOnly> EmptyMonths, decimal Total, IReadOnlyList<AbcClassSummary> Classes,
    IReadOnlyList<AbcXyzItem> Items, bool CanEditCriticality);

public sealed record CriticalityHistoryEntry(int Version, DateTimeOffset ChangedAt, string ChangedBy,
    XyzCriticality? Previous, XyzCriticality? Current, string? Reason);

/// <summary>
/// S10: curva ABC por valor consumido, regularidade do consumo e fila de criticidade XYZ.
/// Regras em docs/intelligence/phase-03-abc-xyz.md.
/// </summary>
public sealed class AbcXyzService(IDbContextFactory<AppDbContext> factory)
{
    /// <summary>Competências anteriores não entram na análise (decisão de 13/12/2026).</summary>
    public static readonly DateOnly Floor = new(2026, 1, 1);
    public const int DefaultMonths = 12;
    public const int MinimumMonths = 3;
    public const decimal RegularLimit = 0.5m;
    public const decimal VariableLimit = 1.0m;

    public async Task<AbcXyzReport> ReadAsync(DateOnly? from, DateOnly? to, bool canEdit, CancellationToken token)
    {
        await using var db = await factory.CreateDbContextAsync(token);
        var months = await db.MonthlyConsumptions.AsNoTracking()
            .Where(m => m.Year > Floor.Year || m.Year == Floor.Year && m.Month >= Floor.Month)
            .GroupBy(m => new { m.Year, m.Month })
            .Select(g => new { g.Key.Year, g.Key.Month, Complete = g.All(m => m.IsComplete) })
            .ToListAsync(token);
        var options = months.Select(m => new MonthOption(new(m.Year, m.Month, 1), m.Complete))
            .OrderByDescending(m => m.Month).ToArray();
        if (options.Length == 0) return new(Floor, Floor, [], [], 0, [], [], canEdit);

        var (start, end) = Period(options, from, to);
        var abc = await AbcConsumptionDashboard.AnalyzeAsync(db, start, end, null, token);
        var codes = abc.Products.Select(p => p.Code).ToArray();
        var items = await db.Items.AsNoTracking().Where(i => codes.Contains(i.Code))
            .Select(i => new
            {
                i.Id, i.Code, i.Unit, i.IsActive,
                Last = i.CriticalityChanges.OrderByDescending(c => c.Version)
                    .Select(c => new { c.Version, c.Criticality }).FirstOrDefault()
            }).ToDictionaryAsync(i => i.Code, token);
        var empty = abc.EmptyMonths.ToHashSet();
        var rows = abc.Products.Select(p =>
        {
            items.TryGetValue(p.Code, out var item);
            var observed = p.Months.Where(m => !empty.Contains(m.Month)).Select(m => m.Quantity ?? 0).ToArray();
            var (variation, regularity) = Classify(observed);
            return new AbcXyzItem(item?.Id, p.Code, p.Name, item?.Unit, item?.IsActive ?? false, p.Class, p.Rank, p.Value,
                p.Share, p.Cumulative, p.Quantity, observed.Count(q => q != 0), variation, regularity,
                item?.Last?.Criticality, item?.Last?.Version ?? 0, p.Months.Count(m => m.Quantity != null && m.Issue != null));
        }).ToArray();
        return new(start, end, options, abc.EmptyMonths, abc.Total, abc.Classes, rows, canEdit);
    }

    /// <summary>
    /// Classe ABC por código no período padrão anterior ao mês da referência (até 12 competências completas),
    /// para o pedido de compras enquanto não houver classificação registrada. Nulo sem consumo no período.
    /// </summary>
    public static async Task<(Dictionary<string, string> Classes, string Label)?> ClassesAsync(AppDbContext db, DateOnly reference,
        CancellationToken token)
    {
        var limit = new DateOnly(reference.Year, reference.Month, 1);
        var months = (await db.MonthlyConsumptions.AsNoTracking()
            .Where(m => (m.Year > Floor.Year || m.Year == Floor.Year && m.Month >= Floor.Month)
                && (m.Year < limit.Year || m.Year == limit.Year && m.Month < limit.Month))
            .GroupBy(m => new { m.Year, m.Month })
            .Select(g => new { g.Key.Year, g.Key.Month, Complete = g.All(m => m.IsComplete) })
            .ToListAsync(token)).Select(m => new MonthOption(new(m.Year, m.Month, 1), m.Complete)).ToArray();
        if (months.Length == 0) return null;
        var (from, to) = Period(months, null, null);
        var abc = await AbcConsumptionDashboard.AnalyzeAsync(db, from, to, null, token);
        return (abc.Products.Where(p => p.Class != null).ToDictionary(p => p.Code, p => p.Class!),
            $"Curva calculada de {from:MM/yyyy} a {to:MM/yyyy}");
    }

    /// <summary>
    /// Sem período informado, usa até 12 competências completas terminando na última completa.
    /// O mês corrente, ainda parcial, só entra quando escolhido.
    /// </summary>
    public static (DateOnly From, DateOnly To) Period(IReadOnlyList<MonthOption> months, DateOnly? from, DateOnly? to)
    {
        var first = months.Min(m => m.Month);
        var last = months.Max(m => m.Month);
        var end = to ?? months.Where(m => m.Complete).Select(m => (DateOnly?)m.Month).Max() ?? last;
        end = Clamp(end, first, last);
        var start = Clamp(from ?? end.AddMonths(1 - DefaultMonths), first, end);
        return (start, end);
        static DateOnly Clamp(DateOnly value, DateOnly min, DateOnly max)
        {
            var month = new DateOnly(value.Year, value.Month, 1);
            return month < min ? min : month > max ? max : month;
        }
    }

    /// <summary>
    /// Coeficiente de variação amostral das quantidades mensais. Mês importado sem registro do item conta como zero.
    /// Exige três competências e média positiva.
    /// </summary>
    public static (decimal? Variation, ConsumptionRegularity Regularity) Classify(IReadOnlyList<decimal> quantities)
    {
        if (quantities.Count < MinimumMonths) return (null, ConsumptionRegularity.Insuficiente);
        var mean = quantities.Average();
        if (mean <= 0) return (null, ConsumptionRegularity.Insuficiente);
        var variance = quantities.Sum(q => (q - mean) * (q - mean)) / (quantities.Count - 1);
        var cv = Math.Round((decimal)Math.Sqrt((double)variance) / mean, 4);
        return (cv, cv <= RegularLimit ? ConsumptionRegularity.Regular
            : cv <= VariableLimit ? ConsumptionRegularity.Variavel : ConsumptionRegularity.Irregular);
    }

    public async Task<CriticalityHistoryEntry[]> HistoryAsync(int itemId, CancellationToken token)
    {
        await using var db = await factory.CreateDbContextAsync(token);
        return await (from c in db.ItemCriticalityChanges.AsNoTracking()
                      where c.ItemId == itemId
                      join u in db.Users on c.ChangedByUserId equals u.Id into users
                      from u in users.DefaultIfEmpty()
                      orderby c.Version descending
                      select new CriticalityHistoryEntry(c.Version, c.ChangedAt,
                          u == null ? "Usuário removido" : u.Name != "" ? u.Name : u.UserName!,
                          c.PreviousCriticality, c.Criticality, c.Reason))
            .Take(20).ToArrayAsync(token);
    }
}
