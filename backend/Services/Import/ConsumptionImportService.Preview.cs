using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Fiora.Models.Analytics;

namespace Fiora.Services.Import;

public partial class ConsumptionImportService
{
    private readonly ConcurrentDictionary<Guid, (ParsedImport Parsed, DateTimeOffset Expires)> _previews = new();
    public void DiscardPreview(Guid validationId) => _previews.TryRemove(validationId, out _);

    public async Task<MonthlyImportPreviewDto> PrepareImportAsync(Stream stream, string fileName, DateOnly referenceMonth,
        CancellationToken cancellationToken = default)
    {
        foreach (var preview in _previews)
            if (preview.Value.Expires <= clock.GetUtcNow()) _previews.TryRemove(preview.Key, out _);
        var parsed = await ReadAndValidateAsync(stream, fileName, new() { ReferenceMonth = referenceMonth }, cancellationToken);
        var codes = parsed.Monthly.Select(m => m.SoulMvProductCode!).ToArray();
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var known = await context.Items.AsNoTracking().Where(i => codes.Contains(i.Code)).Select(i => i.Code).ToArrayAsync(cancellationToken);
        var id = Guid.NewGuid();
        var expires = clock.GetUtcNow().AddMinutes(reportOptions.Value.PreviewLifetimeMinutes);
        var valid = parsed.Result.Status == ConsumptionOperationStatus.Pending;
        if (valid) _previews[id] = (parsed, expires);
        return new() { ValidationId = id, ReferenceMonth = referenceMonth, SourceFileName = parsed.Result.SourceFileName,
            ExpiresAt = expires, CanConfirm = valid, Issues = parsed.Result.Issues.ToArray(),
            Products = parsed.Monthly.Select(m => new MonthlyImportProductDto(m.SoulMvProductCode!, m.Description!,
                m.TotalQuantity, m.AverageDailyConsumption, WillCreateItem: !known.Contains(m.SoulMvProductCode!))).ToArray() };
    }

    public async Task<ConsumptionImportResultDto> ConfirmImportAsync(Guid validationId, CancellationToken cancellationToken = default)
    {
        if (!_previews.TryRemove(validationId, out var snapshot) || snapshot.Expires <= clock.GetUtcNow())
            return new() { Status = ConsumptionOperationStatus.Failed,
                Issues = [new() { Code = "InvalidPreview", Severity = AnalysisSeverity.Error, Message = "Prévia expirada ou já utilizada. Processe o arquivo novamente." }] };
        // The private snapshot contains the validated daily data; caller only supplies its token.
        try { await PersistAsync(snapshot.Parsed, cancellationToken); }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { snapshot.Parsed.Result.Status = ConsumptionOperationStatus.Cancelled; }
        catch (Exception ex) when (ex is DbUpdateException or Npgsql.NpgsqlException or InvalidOperationException)
        {
            logger.LogError(ex, "Falha ao confirmar consumo. A transação foi revertida.");
            snapshot.Parsed.Result.Status = ConsumptionOperationStatus.Failed;
            snapshot.Parsed.Result.Issues = snapshot.Parsed.Result.Issues.Append(new() { Code = "PersistenceFailure",
                Severity = AnalysisSeverity.Error, Message = "Não foi possível gravar o consumo. Nenhuma alteração foi confirmada." }).ToArray();
        }
        return snapshot.Parsed.Result;
    }
}
