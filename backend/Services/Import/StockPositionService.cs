using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Models.Purchasing;

namespace Fiora.Services.Import;

public sealed record PositionDifference(string Code, string Name, string StockCode, string Unit, decimal? Position, decimal? Mirror, decimal Difference,
    string? StockName = null);
/// <param name="Name">Nome do estoque definido em Configurações → Estoques; vazio quando o estoque não existe no Fiora.</param>
public sealed record PositionStock(string Code, int Products, decimal Value, int Differences, string? Name = null);
public sealed record PositionSummary(DateOnly PositionDate, string FileName, DateTimeOffset ImportedAt, string ImportedBy, decimal Total, int Lines,
    int Products, int Unknown, int WithSection, DateOnly? MirrorDay, int Compared, PositionStock[] Stocks, PositionDifference[] Differences,
    PositionReference[] References);
/// <summary>Mínimo e máximo do CAF (999) informados no Soul MV, só como referência comparativa.</summary>
public sealed record PositionReference(string Code, string Name, string Unit, decimal Minimum, decimal Maximum, decimal ReorderPoint, decimal Quantity);
public sealed record PositionOverview(PositionSummary? Latest, DateOnly[] Dates, bool Editable);
/// <summary>Espécie, classe e subclasse do produto na posição mais recente, com a etapa sugerida.</summary>
public sealed record PositionContext(ItemFamily? Family, PositionReference? Reference);
public sealed record ItemFamily(DateOnly PositionDate, string Species, string Class, string Subclass, int? Section);

/// <summary>Fase 5, P9: posição mensal (R_POS_EST), conferência com o espelho do mesmo dia e hierarquia do cadastro.</summary>
public sealed class StockPositionService(IDbContextFactory<AppDbContext> factory, TimeProvider clock)
{
    public const string CentralPharmacy = "999";
    private const decimal Precision = 0.0001m;
    private static readonly TimeZoneInfo Brasilia = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
    private DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), Brasilia).DateTime);

    public async Task<PositionSummary> ImportAsync(Stream stream, string fileName, DateOnly date, string by, CancellationToken token)
    {
        if (date > Today) throw new InvalidDataException("A data da posição não pode estar no futuro.");
        var file = await StockPositionCsvReader.ReadAsync(stream, token);
        // Grava a posição do hospital inteiro; o resumo devolvido segue o acesso de quem importou.
        using (AccessContext.Unfiltered()) await SaveAsync(file, fileName, date, by, token);
        await using var db = await factory.CreateDbContextAsync(token);
        return (await SummaryAsync(db, date, token))!;
    }

    private async Task SaveAsync(PositionFile file, string fileName, DateOnly date, string by, CancellationToken token)
    {
        await using var db = await factory.CreateDbContextAsync(token);
        var codes = file.Rows.Select(r => r.Code).Distinct().ToArray();
        var items = await db.Items.AsNoTracking().Where(i => codes.Contains(i.Code)).ToDictionaryAsync(i => i.Code, i => i.Id, token);
        await using var tx = await db.Database.BeginTransactionAsync(token);
        await db.Set<StockPositionImport>().Where(i => i.PositionDate == date).ExecuteDeleteAsync(token);
        db.Add(new StockPositionImport
        {
            Id = Guid.NewGuid(), PositionDate = date, SourceFileName = Path.GetFileName(fileName), ImportedAt = clock.GetUtcNow().UtcDateTime,
            ImportedBy = by, Total = file.Total,
            Lines = file.Rows.Select(r => new StockPositionLine
            {
                Code = r.Code, ItemId = items.TryGetValue(r.Code, out var id) ? id : null, Name = r.Name, StockCode = r.StockCode, Unit = r.Unit,
                Species = r.Species, Class = r.Class, Subclass = r.Subclass, Minimum = r.Minimum, Maximum = r.Maximum,
                ReorderPoint = r.ReorderPoint, Quantity = r.Quantity, AverageCost = r.AverageCost, Value = r.Value
            }).ToList()
        });
        await db.SaveChangesAsync(token);
        await tx.CommitAsync(token);
    }

    public async Task<PositionOverview> ReadAsync(bool editable, CancellationToken token)
    {
        await using var db = await factory.CreateDbContextAsync(token);
        var dates = await db.Set<StockPositionImport>().AsNoTracking().OrderByDescending(i => i.PositionDate).Select(i => i.PositionDate).ToArrayAsync(token);
        return new(dates.Length == 0 ? null : await SummaryAsync(db, dates[0], token), dates, editable);
    }

    private static async Task<PositionSummary?> SummaryAsync(AppDbContext db, DateOnly date, CancellationToken token)
    {
        var header = await db.Set<StockPositionImport>().AsNoTracking().SingleOrDefaultAsync(i => i.PositionDate == date, token);
        if (header == null) return null;
        var lines = await db.Set<StockPositionLine>().AsNoTracking().Where(l => l.ImportId == header.Id).ToListAsync(token);
        var stocks = lines.Select(l => l.StockCode).Distinct().ToArray();
        // Espelho do mesmo dia, somado por produto e estoque, só nos estoques que a posição traz.
        var mirror = await (from s in db.StockSnapshots.AsNoTracking()
                            join l in db.Locations on s.LocationId equals l.Id
                            join i in db.Items on s.ItemId equals i.Id
                            where s.Day == date && stocks.Contains(l.Code)
                            group s by new { s.ItemId, i.Code, i.Name, i.Unit, Stock = l.Code } into g
                            select new { g.Key.ItemId, g.Key.Code, g.Key.Name, g.Key.Unit, g.Key.Stock, Quantity = g.Sum(x => x.Quantity) }).ToListAsync(token);
        var hasMirror = mirror.Count > 0 || await db.StockSnapshots.IgnoreQueryFilters().AnyAsync(s => s.Day == date, token);
        var differences = new List<PositionDifference>();
        var compared = 0;
        if (hasMirror)
        {
            var byKey = mirror.ToDictionary(m => (m.Code, m.Stock));
            foreach (var line in lines.Where(l => l.ItemId != null))
            {
                compared++;
                var found = byKey.Remove((line.Code, line.StockCode), out var m);
                var other = found ? m!.Quantity : 0;
                if (Math.Abs(line.Quantity - other) > Precision)
                    differences.Add(new(line.Code, line.Name, line.StockCode, line.Unit, line.Quantity, found ? other : null, line.Quantity - other));
            }
            // No espelho com saldo, mas fora da posição.
            differences.AddRange(byKey.Values.Where(m => Math.Abs(m.Quantity) > Precision)
                .Select(m => new PositionDifference(m.Code, m.Name, m.Stock, m.Unit, null, m.Quantity, -m.Quantity)));
        }
        var names = await db.Locations.AsNoTracking().Where(l => stocks.Contains(l.Code)).ToDictionaryAsync(l => l.Code, l => l.Name, token);
        differences = differences.Select(d => d with { StockName = names.GetValueOrDefault(d.StockCode) }).ToList();
        var known = lines.Where(l => l.ItemId != null).ToList();
        var references = lines.Where(l => l.StockCode == CentralPharmacy && (l.Minimum > 0 || l.Maximum > 0 || l.ReorderPoint > 0))
            .OrderBy(l => l.Name).Select(l => new PositionReference(l.Code, l.Name, l.Unit, l.Minimum, l.Maximum, l.ReorderPoint, l.Quantity)).ToArray();
        return new(date, header.SourceFileName, new DateTimeOffset(DateTime.SpecifyKind(header.ImportedAt, DateTimeKind.Utc)), header.ImportedBy,
            db.Access.All ? header.Total : lines.Sum(l => l.Value),
            lines.Count, lines.Select(l => l.Code).Distinct().Count(), lines.Where(l => l.ItemId == null).Select(l => l.Code).Distinct().Count(),
            known.Where(l => StockFamily.Section(l.Species, l.Subclass) != null).Select(l => l.ItemId).Distinct().Count(),
            hasMirror ? date : null, compared,
            lines.GroupBy(l => l.StockCode).OrderBy(g => g.Key.Length).ThenBy(g => g.Key, StringComparer.Ordinal)
                .Select(g => new PositionStock(g.Key, g.Count(), g.Sum(l => l.Value), differences.Count(d => d.StockCode == g.Key), names.GetValueOrDefault(g.Key))).ToArray(),
            differences.OrderByDescending(d => Math.Abs(d.Difference)).ThenBy(d => d.Code, StringComparer.Ordinal).ToArray(), references);
    }

    /// <summary>Hierarquia dos produtos pela posição mais recente que traz cada um.</summary>
    internal static async Task<Dictionary<int, ItemFamily>> FamiliesAsync(AppDbContext db, int[] items)
    {
        if (items.Length == 0) return [];
        var rows = await (from l in db.Set<StockPositionLine>().AsNoTracking()
                          join i in db.Set<StockPositionImport>() on l.ImportId equals i.Id
                          where l.ItemId != null && items.Contains(l.ItemId.Value)
                          select new { ItemId = l.ItemId!.Value, i.PositionDate, l.Species, l.Class, l.Subclass }).ToListAsync();
        return rows.GroupBy(r => r.ItemId).ToDictionary(g => g.Key, g =>
        {
            var r = g.OrderByDescending(x => x.PositionDate).First();
            return new ItemFamily(r.PositionDate, r.Species, r.Class, r.Subclass, StockFamily.Section(r.Species, r.Subclass));
        });
    }

    /// <summary>Mínimo, máximo e ponto de pedido do CAF na posição mais recente, para a memória do cálculo.</summary>
    internal static async Task<PositionReference?> ReferenceAsync(AppDbContext db, int item) =>
        await (from l in db.Set<StockPositionLine>().AsNoTracking()
               join i in db.Set<StockPositionImport>() on l.ImportId equals i.Id
               where l.ItemId == item && l.StockCode == CentralPharmacy && (l.Minimum > 0 || l.Maximum > 0 || l.ReorderPoint > 0)
               orderby i.PositionDate descending
               select new PositionReference(l.Code, l.Name, l.Unit, l.Minimum, l.Maximum, l.ReorderPoint, l.Quantity)).FirstOrDefaultAsync();
}
