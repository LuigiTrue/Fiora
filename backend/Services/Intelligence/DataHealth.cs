using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Services.Import;
using Fiora.Services.Replenishment;

namespace Fiora.Services.Intelligence;

[JsonConverter(typeof(JsonStringEnumConverter<SourceStatus>))]
public enum SourceStatus { EmDia, Atencao, Atrasado, SemDados }

[JsonConverter(typeof(JsonStringEnumConverter<CheckSeverity>))]
public enum CheckSeverity { Alta, Media }

/// <summary>Atualidade de uma fonte de dados em relação à rotina esperada.</summary>
public sealed record SourceHealth(string Key, string Name, string Cadence, SourceStatus Status, DateOnly? CoveredThrough,
    DateTimeOffset? ImportedAt, int? LagDays, string Detail, string Impact);

public sealed record CheckExample(string Code, string Name, string Detail);

/// <summary>Uma verificação de qualidade com a contagem total e até dez exemplos.</summary>
public sealed record QualityCheck(string Key, string Title, CheckSeverity Severity, int Count, string Impact,
    IReadOnlyList<CheckExample> Examples);

/// <summary>Unidade como está gravada e onde aparece. O cliente mostra as que ainda não têm sigla.</summary>
public sealed record UnitUse(string Unit, int Products, string ExampleCode, string ExampleName);

public sealed record DataHealthReport(DateOnly AsOf, IReadOnlyList<SourceHealth> Sources, IReadOnlyList<QualityCheck> Checks,
    IReadOnlyList<UnitUse> Units);

/// <summary>
/// S9: atualidade das fontes e qualidade dos dados usados pelos serviços analíticos.
/// Somente leitura. As regras estão em docs/intelligence/phase-02-data-health.md.
/// </summary>
public sealed class DataHealthService(IDbContextFactory<AppDbContext> factory, TimeProvider clock)
{
    public const int ExampleLimit = 10;
    public const int UnitWindowMonths = 3;
    public const int EntryWindowDays = 90;
    public const int PlausibleValidityYears = 20;
    public const int PriceGraceDay = 10;

    public async Task<DataHealthReport> ReadAsync(CancellationToken token)
    {
        var today = ReportCalendar.Today(clock);
        await using var db = await factory.CreateDbContextAsync(token);
        // Todas as leituras descrevem o mesmo estado do banco.
        await using var tx = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, token) : null;
        var sources = await SourcesAsync(db, today, token);
        var checks = new List<QualityCheck>
        {
            await MissingPricesAsync(db, token),
            await ConsumptionUnitsAsync(db, today, token),
            await EntryUnitsAsync(db, today, token),
        };
        checks.AddRange(await LotChecksAsync(db, today, token));
        checks.Add(await PendingTypesAsync(db, token));
        var units = await UnitsAsync(db, today, token);
        if (tx != null) await tx.CommitAsync(token);
        return new(today, sources, checks, units);
    }

    // ---- Fontes ----

    private static async Task<List<SourceHealth>> SourcesAsync(AppDbContext db, DateOnly today, CancellationToken token)
    {
        var diary = await db.ConsumptionImports.AsNoTracking().OrderByDescending(r => r.RecordedThrough)
            .ThenByDescending(r => r.ImportedAt).Select(r => new { r.RecordedThrough, r.ImportedAt }).FirstOrDefaultAsync(token);
        // A atualidade é do relatório inteiro, mesmo sem produto visível nele.
        var snapshot = await db.StockSnapshots.IgnoreQueryFilters().AsNoTracking().GroupBy(_ => 1)
            .Select(g => new { Day = g.Max(s => s.Day), At = g.Max(s => s.CapturedAt) }).FirstOrDefaultAsync(token);
        var legacyMirror = snapshot == null
            ? await db.StockBalances.IgnoreQueryFilters().AsNoTracking().MaxAsync(b => (DateTime?)b.UpdatedAt, token) : null;
        var entries = await db.StockEntryImports.AsNoTracking().OrderByDescending(r => r.ImportedAt)
            .Select(r => new { r.ReferenceMonth, r.ImportedAt }).FirstOrDefaultAsync(token);
        var prices = await db.FinancialImports.AsNoTracking().OrderByDescending(r => r.ReferenceMonth)
            .ThenByDescending(r => r.ImportedAt).Select(r => new { r.ReferenceMonth, r.ImportedAt }).FirstOrDefaultAsync(token);

        var list = new List<SourceHealth>();
        list.Add(diary == null
            ? Missing("consumo", "Consumo diário (R_CONS_DIARIO)", "Diária", DiaryImpact)
            : Daily("consumo", "Consumo diário (R_CONS_DIARIO)", today, diary.RecordedThrough, diary.ImportedAt,
                $"Consumo registrado até {diary.RecordedThrough:dd/MM/yyyy}.", DiaryImpact));

        if (snapshot != null)
            list.Add(Daily("espelho", "Espelho de estoque (PDF)", today, snapshot.Day, new DateTimeOffset(snapshot.At, TimeSpan.Zero),
                $"Posição por lote de {snapshot.Day:dd/MM/yyyy}.", MirrorImpact));
        else if (legacyMirror is { } updated)
        {
            var day = LocalDay(new DateTimeOffset(DateTime.SpecifyKind(updated, DateTimeKind.Utc)));
            list.Add(Daily("espelho", "Espelho de estoque (PDF)", today, day, new DateTimeOffset(DateTime.SpecifyKind(updated, DateTimeKind.Utc)),
                $"Posição de {day:dd/MM/yyyy}, anterior ao histórico diário. A próxima importação inicia o histórico.", MirrorImpact));
        }
        else list.Add(Missing("espelho", "Espelho de estoque (PDF)", "Diária", MirrorImpact));

        list.Add(entries == null
            ? Missing("entradas", "Entradas (R_RESUMO_ENTRADA)", "Diária", EntryImpact)
            : Daily("entradas", "Entradas (R_RESUMO_ENTRADA)", today, LocalDay(entries.ImportedAt), entries.ImportedAt,
                $"Última importação da competência {entries.ReferenceMonth:MM/yyyy}.", EntryImpact));

        list.Add(prices == null
            ? Missing("precos", "Preços (R_SAI_SETOR_ESP_CONSO)", "Mensal", PriceImpact)
            : Monthly("precos", "Preços (R_SAI_SETOR_ESP_CONSO)", today, prices.ReferenceMonth, prices.ImportedAt, PriceImpact));
        return list;
    }

    private const string DiaryImpact = "Picos e reativações, cobertura em dias e curva ABC.";
    private const string MirrorImpact = "Saldo utilizável, risco de ruptura, validade e contagens.";
    private const string EntryImpact = "Itens críticos já recebidos e prazos de entrega.";
    private const string PriceImpact = "Valor consumido, curva ABC e estimativa dos pedidos.";

    /// <summary>Fontes diárias: em dia na data de hoje, atenção com um dia de atraso, atrasada a partir de dois.</summary>
    public static SourceStatus DailyStatus(DateOnly today, DateOnly covered) => (today.DayNumber - covered.DayNumber) switch
    {
        <= 0 => SourceStatus.EmDia,
        1 => SourceStatus.Atencao,
        _ => SourceStatus.Atrasado,
    };

    /// <summary>
    /// Fontes mensais: em dia quando o mês anterior já foi importado. Até o dia <see cref="PriceGraceDay"/>
    /// a ausência do mês anterior é atenção, depois é atraso.
    /// </summary>
    public static SourceStatus MonthlyStatus(DateOnly today, DateOnly latestMonth)
    {
        var expected = new DateOnly(today.Year, today.Month, 1).AddMonths(-1);
        if (latestMonth >= expected) return SourceStatus.EmDia;
        return latestMonth == expected.AddMonths(-1) && today.Day <= PriceGraceDay ? SourceStatus.Atencao : SourceStatus.Atrasado;
    }

    private static SourceHealth Daily(string key, string name, DateOnly today, DateOnly covered, DateTimeOffset at, string detail, string impact) =>
        new(key, name, "Diária", DailyStatus(today, covered), covered, at, Math.Max(0, today.DayNumber - covered.DayNumber), detail, impact);

    private static SourceHealth Monthly(string key, string name, DateOnly today, DateOnly month, DateTimeOffset at, string impact)
    {
        var end = month.AddMonths(1).AddDays(-1);
        return new(key, name, "Mensal", MonthlyStatus(today, month), end, at, null, $"Competência mais recente: {month:MM/yyyy}.", impact);
    }

    private static SourceHealth Missing(string key, string name, string cadence, string impact) =>
        new(key, name, cadence, SourceStatus.SemDados, null, null, null, "Nenhuma importação registrada.", impact);

    private static DateOnly LocalDay(DateTimeOffset at) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, ReportCalendar.Brasilia).DateTime);

    // ---- Verificações ----

    /// <summary>Unidades iguais ao ignorar caixa e espaços (o PDF às vezes quebra palavras: "COMPRIMI DO").</summary>
    public static bool SameUnit(string? a, string? b) => Normalize(a) == Normalize(b);
    private static string Normalize(string? unit) => string.Concat((unit ?? "").Where(c => !char.IsWhiteSpace(c))).ToUpperInvariant();

    private static async Task<QualityCheck> MissingPricesAsync(AppDbContext db, CancellationToken token)
    {
        const string key = "preco-ausente", title = "Consumo sem preço no último mês fechado";
        const string impact = "O valor desses itens fica fora da curva ABC e da estimativa de pedidos.";
        var last = await db.MonthlyConsumptions.IgnoreQueryFilters().AsNoTracking().Where(m => m.IsComplete)
            .OrderByDescending(m => m.Year).ThenByDescending(m => m.Month).Select(m => new { m.Year, m.Month }).FirstOrDefaultAsync(token);
        if (last == null) return new(key, title, CheckSeverity.Media, 0, impact, []);
        var month = new DateOnly(last.Year, last.Month, 1);
        var rows = await (from m in db.MonthlyConsumptions.AsNoTracking()
            join i in db.Items on m.ItemId equals i.Id
            where m.Year == last.Year && m.Month == last.Month && m.TotalQuantity > 0
            where !db.MonthlyItemPrices.Any(p => p.ProductCode == i.Code && p.ReferenceMonth == month && p.UnitPurchasePrice != null)
            orderby m.TotalQuantity descending, i.Code
            select new { i.Code, i.Name, m.TotalQuantity, m.ReportUnit }).ToListAsync(token);
        var label = $"{month:MM/yyyy}";
        return new(key, $"{title} ({label})", CheckSeverity.Media, rows.Count, impact,
            rows.Take(ExampleLimit).Select(r => new CheckExample(r.Code, r.Name,
                $"{r.TotalQuantity:0.###} {r.ReportUnit} consumidos em {label}, sem preço importado.")).ToList());
    }

    private static async Task<QualityCheck> ConsumptionUnitsAsync(AppDbContext db, DateOnly today, CancellationToken token)
    {
        var since = new DateOnly(today.Year, today.Month, 1).AddMonths(1 - UnitWindowMonths);
        var rows = await (from m in db.MonthlyConsumptions.AsNoTracking()
            join i in db.Items on m.ItemId equals i.Id
            where m.ReportUnit != null && (m.Year > since.Year || (m.Year == since.Year && m.Month >= since.Month))
            select new { i.Code, i.Name, i.Unit, m.ReportUnit, m.Year, m.Month }).ToListAsync(token);
        var divergent = rows.Where(r => !SameUnit(r.Unit, r.ReportUnit))
            .GroupBy(r => r.Code).Select(g => g.OrderByDescending(r => r.Year).ThenByDescending(r => r.Month).First())
            .OrderBy(r => r.Code, StringComparer.Ordinal).ToList();
        return new("unidade-consumo", "Unidade do consumo diferente do cadastro", CheckSeverity.Alta, divergent.Count,
            "Consumo e saldo em unidades diferentes não podem ser comparados: cobertura e reposição ficam incorretas. Defina a conversão.",
            divergent.Take(ExampleLimit).Select(r => new CheckExample(r.Code, r.Name,
                $"Relatório em \"{r.ReportUnit}\" ({r.Month:00}/{r.Year}); cadastro em \"{r.Unit}\".")).ToList());
    }

    private static async Task<QualityCheck> EntryUnitsAsync(AppDbContext db, DateOnly today, CancellationToken token)
    {
        var since = today.AddDays(-EntryWindowDays);
        var rows = await (from e in db.StockEntries.AsNoTracking()
            join i in db.Items on e.ItemId equals i.Id
            where e.EntryDate >= since
            select new { i.Code, i.Name, ItemUnit = i.Unit, e.Unit, e.EntryDate }).ToListAsync(token);
        var divergent = rows.Where(r => !SameUnit(r.ItemUnit, r.Unit))
            .GroupBy(r => r.Code).Select(g => g.OrderByDescending(r => r.EntryDate).First())
            .OrderBy(r => r.Code, StringComparer.Ordinal).ToList();
        return new("unidade-entrada", "Unidade das entradas diferente do cadastro", CheckSeverity.Media, divergent.Count,
            "Recebimentos em outra unidade distorcem a conciliação com pedidos e o saldo projetado.",
            divergent.Take(ExampleLimit).Select(r => new CheckExample(r.Code, r.Name,
                $"Entrada em \"{r.Unit}\" em {r.EntryDate:dd/MM/yyyy}; cadastro em \"{r.ItemUnit}\".")).ToList());
    }

    private static async Task<List<QualityCheck>> LotChecksAsync(AppDbContext db, DateOnly today, CancellationToken token)
    {
        var lots = await db.StockBalances.AsNoTracking()
            .Select(b => new { b.Item.Code, b.Item.Name, Location = b.Location.Code, b.Batch.BatchNumber, b.Batch.Validity, b.Quantity })
            .ToListAsync(token);
        var rows = lots.Select(l => new { l.Code, l.Name, l.Location, l.BatchNumber, Validity = DateOnly.FromDateTime(l.Validity), l.Quantity })
            .OrderBy(l => l.Code, StringComparer.Ordinal).ThenBy(l => l.Location, StringComparer.Ordinal).ToList();
        var limit = today.AddYears(PlausibleValidityYears);
        // O lote SEM LOTE guarda o saldo de produtos sem controle de lote: a validade-sentinela não é erro.
        var implausible = rows.Where(l => l.BatchNumber != Batch.Untracked && (l.Validity.Year < 2000 || l.Validity > limit)).ToList();
        var expired = rows.Where(l => l.Quantity > 0 && l.Validity < today && l.Validity.Year >= 2000).ToList();
        var negative = rows.Where(l => l.Quantity < 0).ToList();
        return
        [
            new("validade-implausivel", "Lote com validade implausível", CheckSeverity.Alta, implausible.Count,
                "A validade parece digitada errado no MV. O lote pode ser tratado como válido por séculos ou como vencido.",
                implausible.Take(ExampleLimit).Select(l => new CheckExample(l.Code, l.Name,
                    $"Lote {l.BatchNumber} no estoque {l.Location}: validade {l.Validity:dd/MM/yyyy}.")).ToList()),
            new("lote-vencido", "Lote vencido com saldo", CheckSeverity.Alta, expired.Count,
                "Saldo que não pode ser usado. Fica fora do saldo utilizável e precisa de baixa ou correção.",
                expired.Take(ExampleLimit).Select(l => new CheckExample(l.Code, l.Name,
                    $"Lote {l.BatchNumber} no estoque {l.Location}: {l.Quantity:0.###} venceu em {l.Validity:dd/MM/yyyy}.")).ToList()),
            new("saldo-negativo", "Lote com saldo negativo", CheckSeverity.Alta, negative.Count,
                "Indica movimento lançado no lote errado. Distorce saldo e acuracidade.",
                negative.Take(ExampleLimit).Select(l => new CheckExample(l.Code, l.Name,
                    $"Lote {l.BatchNumber} no estoque {l.Location}: {l.Quantity:0.###}.")).ToList()),
        ];
    }

    /// <summary>Tipo ainda a confirmar: sugerido só pelo nome, ou sem sugestão. O gravado e o da espécie do Soul MV não pedem conferência.</summary>
    public static bool NeedsType(ResolvedType? type) => type is null || type.Basis is TypeBasis.Name or TypeBasis.None;

    private static async Task<QualityCheck> PendingTypesAsync(AppDbContext db, CancellationToken token)
    {
        var families = await ProductFamilies.LoadAsync(db, token);
        var items = (await db.Items.AsNoTracking().Where(i => i.IsActive).OrderBy(i => i.Code).Select(i => new { i.Id, i.Code, i.Name }).ToListAsync(token))
            .Where(i => !families.IsChild(i.Id)).ToList();
        var types = await ProductTypeService.FamilyTypesAsync(db, families, items.Select(i => i.Id).ToArray(), token);
        var names = await ProductTypeService.NamesAsync(db, token);
        var rows = items.Where(i => NeedsType(types[i.Id])).ToList();
        return new("tipo-pendente", "Produto ativo com tipo a confirmar", CheckSeverity.Media, rows.Count,
            "O tipo separa o pedido de compras e filtra as telas. Confirme em Configurações → Produtos.",
            rows.Take(ExampleLimit).Select(r => new CheckExample(r.Code, r.Name,
                types[r.Id]?.TypeId is int type && names.TryGetValue(type, out var name) ? $"Sugestão pelo nome: {name}." : "Sem sugestão de tipo.")).ToList());
    }

    // ---- Unidades ----

    /// <summary>Unidades distintas do cadastro e das entradas recentes, sem normalizar: a sigla é só de exibição.</summary>
    private static async Task<List<UnitUse>> UnitsAsync(AppDbContext db, DateOnly today, CancellationToken token)
    {
        var since = today.AddDays(-EntryWindowDays);
        var catalog = await db.Items.AsNoTracking().Where(i => i.IsActive)
            .Select(i => new { i.Unit, i.Code, i.Name }).ToListAsync(token);
        var entries = await db.StockEntries.AsNoTracking().Where(e => e.EntryDate >= since && e.Item.IsActive)
            .Select(e => new { e.Unit, e.Item.Code, e.Item.Name }).Distinct().ToListAsync(token);
        return catalog.Concat(entries).GroupBy(r => r.Unit.Trim())
            .Select(g =>
            {
                var example = g.OrderBy(r => r.Code, StringComparer.Ordinal).First();
                return new UnitUse(g.Key, g.Select(r => r.Code).Distinct().Count(), example.Code, example.Name);
            })
            .OrderByDescending(u => u.Products).ThenBy(u => u.Unit, StringComparer.Ordinal).ToList();
    }
}
