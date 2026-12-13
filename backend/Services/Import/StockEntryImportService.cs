using System.Collections.Concurrent;
using CsvHelper;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Models.Analytics;
using Fiora.Services.Import.Interfaces;

namespace Fiora.Services.Import;

public sealed class StockEntryImportService(IDbContextFactory<AppDbContext> factory, TimeProvider clock,
    IOptions<ConsumptionReportsImportOptions> options) : IStockEntryImportService
{
    private sealed record Pending(string File, DateOnly Month, DateTimeOffset ExpiresAt, List<StockEntryCsvReader.Row> Rows);
    private readonly ConcurrentDictionary<Guid, Pending> _pending = new();

    public void DiscardPreview(Guid validationId) => _pending.TryRemove(validationId, out _);

    public async Task<MonthlyImportPreviewDto> PrepareImportAsync(Stream stream, string fileName, DateOnly referenceMonth,
        CancellationToken cancellationToken = default)
    {
        var now = clock.GetUtcNow();
        foreach (var pair in _pending.Where(p => p.Value.ExpiresAt <= now)) DiscardPreview(pair.Key);
        var today = TimeZoneInfo.ConvertTimeBySystemTimeZoneId(now, "America/Sao_Paulo");
        var month = new DateOnly(referenceMonth.Year, referenceMonth.Month, 1);
        var preview = new MonthlyImportPreviewDto
        {
            ValidationId = Guid.NewGuid(), ReferenceMonth = month, SourceFileName = Path.GetFileName(fileName),
            ExpiresAt = now.AddMinutes(options.Value.PreviewLifetimeMinutes)
        };
        try
        {
            if (month > new DateOnly(today.Year, today.Month, 1))
                throw new InvalidDataException("Selecione uma competência até o mês atual.");
            if (!stream.CanRead || !string.Equals(Path.GetExtension(fileName), ".csv", StringComparison.OrdinalIgnoreCase)
                || preview.SourceFileName.Length > 255 || (stream.CanSeek && stream.Length > options.Value.MaximumFileSize))
                throw new InvalidDataException("Selecione um arquivo CSV de até 10 MB com nome de até 255 caracteres.");

            var rows = await StockEntryCsvReader.ReadAsync(stream, month, cancellationToken);
            var groups = rows.ToLookup(r => r.Code);
            var codes = groups.Select(g => g.Key).ToArray();
            await using var db = await factory.CreateDbContextAsync(cancellationToken);
            var known = (await db.Items.Where(i => codes.Contains(i.Code)).Select(i => i.Code)
                .ToListAsync(cancellationToken)).ToHashSet();
            var products = groups.Select(g =>
            {
                var entry = g.First().Entry;
                var create = !known.Contains(g.Key);
                if (create && (entry.ProductDescription.Length > 255 || entry.Unit.Length > 100))
                    throw new InvalidDataException($"Descrição ou unidade excede o limite de cadastro do produto {g.Key}.");
                return new MonthlyImportProductDto(g.Key, entry.ProductDescription, TotalQuantity: g.Sum(r => r.Entry.Quantity),
                    WillCreateItem: create);
            }).ToArray();
            _pending[preview.ValidationId] = new(preview.SourceFileName, month, preview.ExpiresAt, rows);
            return preview with { CanConfirm = true, Products = products, EntryCount = rows.Count };
        }
        catch (Exception ex) when (ex is InvalidDataException or CsvFormatException or System.Text.DecoderFallbackException or OverflowException)
        {
            return preview with { Issues = [Error(ex is InvalidDataException ? ex.Message : "Confira a estrutura e os valores do CSV de entradas.")] };
        }
    }

    public async Task<ConsumptionImportResultDto> ConfirmImportAsync(Guid validationId, CancellationToken cancellationToken = default)
    {
        if (!_pending.TryRemove(validationId, out var pending) || pending.ExpiresAt <= clock.GetUtcNow())
            return new() { Status = ConsumptionOperationStatus.Failed, Issues = [Error("Prévia expirada ou já utilizada. Processe o arquivo novamente.")] };

        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        // Compartilhado com o cadastro automático do consumo. Os itens são consultados novamente sob o lock.
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(1380997444)", cancellationToken);
        var codes = pending.Rows.Select(r => r.Code).Distinct().ToArray();
        var items = await db.Items.Where(i => codes.Contains(i.Code)).ToDictionaryAsync(i => i.Code, cancellationToken);
        var import = new StockEntryImport
        {
            Id = Guid.NewGuid(), ReferenceMonth = pending.Month, SourceFileName = pending.File,
            ImportedAt = clock.GetUtcNow(), EntryCount = pending.Rows.Count
        };
        var nextMonth = pending.Month.AddMonths(1);
        await db.StockEntries.Where(e => e.EntryDate >= pending.Month && e.EntryDate < nextMonth).ExecuteDeleteAsync(cancellationToken);
        db.StockEntryImports.Add(import);
        foreach (var row in pending.Rows)
        {
            if (!items.TryGetValue(row.Code, out var item))
            {
                item = new Item { Code = row.Code, Name = row.Entry.ProductDescription, Unit = row.Entry.Unit, CreatedAt = import.ImportedAt.UtcDateTime };
                items.Add(item.Code, item);
                db.Items.Add(item);
            }
            row.Entry.Item = item;
            row.Entry.ImportId = import.Id;
            db.StockEntries.Add(row.Entry);
        }
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Result(import);
    }

    public async Task<IReadOnlyList<ConsumptionImportResultDto>> GetImportsAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var imports = await db.StockEntryImports.AsNoTracking().OrderByDescending(i => i.ImportedAt).ToListAsync(cancellationToken);
        return imports.Select(Result).ToArray();
    }

    private static ConsumptionImportResultDto Result(StockEntryImport import) => new()
    {
        ImportId = import.Id, CompletedAt = import.ImportedAt, Status = ConsumptionOperationStatus.Completed,
        SourceFileName = import.SourceFileName, EntryCount = import.EntryCount,
        ConsumptionPeriod = new() { StartDate = import.ReferenceMonth, EndDate = import.ReferenceMonth.AddMonths(1).AddDays(-1) }
    };

    private static ConsumptionImportIssueDto Error(string message) => new()
        { Code = "StockEntryImport", Severity = AnalysisSeverity.Error, Message = message };
}
