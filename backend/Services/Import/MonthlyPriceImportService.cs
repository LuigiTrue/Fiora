using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Models.Analytics;
using Fiora.Services.Import.Interfaces;

namespace Fiora.Services.Import;

/// <summary>Importa somente preços por competência; nunca cria ou altera quantidades de consumo.</summary>
public sealed class MonthlyPriceImportService(IDbContextFactory<AppDbContext> contextFactory,
    ISectorConsumptionImportService parser, TimeProvider clock, IOptions<ConsumptionReportsImportOptions> options,
    ILogger<MonthlyPriceImportService> logger) : IMonthlyPriceImportService
{
    private readonly ConcurrentDictionary<Guid, MonthlyImportPreviewDto> _previews = new();
    public void DiscardPreview(Guid validationId) => _previews.TryRemove(validationId, out _);

    public async Task<MonthlyImportPreviewDto> PrepareImportAsync(Stream stream, string fileName, DateOnly referenceMonth,
        CancellationToken cancellationToken = default)
    {
        foreach (var old in _previews)
            if (old.Value.ExpiresAt <= clock.GetUtcNow()) _previews.TryRemove(old.Key, out _);
        var month = new DateOnly(referenceMonth.Year, referenceMonth.Month, 1);
        var today = TimeZoneInfo.ConvertTimeBySystemTimeZoneId(clock.GetUtcNow(), "America/Sao_Paulo");
        var issues = new List<ConsumptionImportIssueDto>();
        if (month > new DateOnly(today.Year, today.Month, 1))
            issues.Add(new() { Code = "FutureMonth", Severity = AnalysisSeverity.Error, Message = "Não é possível importar preços de uma competência futura." });
        if (Path.GetFileName(fileName).Length > 255)
            issues.Add(new() { Code = "InvalidFileName", Severity = AnalysisSeverity.Error, Message = "O nome do arquivo deve ter até 255 caracteres." });
        var report = issues.Count == 0 ? await parser.ProcessSectorConsumptionCsvAsync(stream, fileName, cancellationToken: cancellationToken) : new SectorConsumptionReportDto();
        issues.AddRange(report.Issues);
        foreach (var product in report.Products.Where(p => p.ProductCode.Length > 50))
            issues.Add(new() { Code = "ProductCodeLength", ItemCode = product.ProductCode, Severity = AnalysisSeverity.Error, Message = "Código do produto excede 50 caracteres." });
        var preview = new MonthlyImportPreviewDto { ValidationId = Guid.NewGuid(), ReferenceMonth = month,
            SourceFileName = Path.GetFileName(fileName), ExpiresAt = clock.GetUtcNow().AddMinutes(options.Value.PreviewLifetimeMinutes),
            Products = report.Products.Select(p => new MonthlyImportProductDto(p.ProductCode, p.Description, UnitPurchasePrice: p.UnitPurchasePrice, ReportUnit: p.ReportUnit, ReportMonth: p.ReportMonth)).ToArray(),
            Issues = issues.ToArray(), CanConfirm = report.Products.Count > 0 && issues.All(i => i.Severity < AnalysisSeverity.Error) };
        if (preview.CanConfirm) _previews[preview.ValidationId] = preview with { Products = preview.Products.ToArray(), Issues = preview.Issues.ToArray() };
        return preview;
    }

    public async Task<ConsumptionImportResultDto> ConfirmImportAsync(Guid validationId, CancellationToken cancellationToken = default)
    {
        if (!_previews.TryRemove(validationId, out var preview) || preview.ExpiresAt <= clock.GetUtcNow())
            return new() { Status = ConsumptionOperationStatus.Failed, Issues = [new() { Code = "InvalidPreview", Severity = AnalysisSeverity.Error, Message = "Prévia expirada ou já utilizada. Processe o arquivo novamente." }] };
        var result = new ConsumptionImportResultDto { ImportId = Guid.NewGuid(), SourceFileName = preview.SourceFileName,
            StartedAt = clock.GetUtcNow(), Status = ConsumptionOperationStatus.Failed, Issues = preview.Issues,
            ConsumptionPeriod = new() { StartDate = preview.ReferenceMonth, EndDate = preview.ReferenceMonth.AddMonths(1).AddDays(-1) } };
        try
        {
            await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
            await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
            var month = preview.ReferenceMonth;
            var lockMonth = month.Year * 12 + month.Month;
            // Same lock as consumption, so either import order produces consistent monthly prices.
            await context.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({1380997443}, {lockMonth})", cancellationToken);
            var prices = await context.MonthlyItemPrices.Where(p => p.ReferenceMonth == month).ToDictionaryAsync(p => p.ProductCode, cancellationToken);
            // The report replaces the monthly price set. Absent or unavailable prices become null.
            foreach (var price in prices.Values)
            {
                price.UnitPurchasePrice = null;
                price.ReportUnit = null;
                price.ReportMonth = null;
            }
            foreach (var product in preview.Products)
            {
                if (!prices.TryGetValue(product.ProductCode, out var price))
                {
                    price = new() { ProductCode = product.ProductCode, ReferenceMonth = month };
                    context.MonthlyItemPrices.Add(price);
                    prices.Add(product.ProductCode, price);
                }
                price.UnitPurchasePrice = product.UnitPurchasePrice;
                price.ReportUnit = product.ReportUnit;
                price.ReportMonth = product.ReportMonth;
            }
            var consumptions = await context.MonthlyConsumptions.Include(m => m.Item)
                .Where(m => m.Year == month.Year && m.Month == month.Month).ToListAsync(cancellationToken);
            foreach (var consumption in consumptions)
                consumption.UnitPurchasePrice = prices.TryGetValue(consumption.Item.Code, out var price) ? price.UnitPurchasePrice : null;
            var importedAt = clock.GetUtcNow();
            context.FinancialImports.Add(new() { Id = result.ImportId, ReferenceMonth = month, SourceFileName = preview.SourceFileName, ImportedAt = importedAt });
            await context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            result.Status = ConsumptionOperationStatus.Completed;
            result.CompletedAt = importedAt;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { result.Status = ConsumptionOperationStatus.Cancelled; }
        catch (Exception ex) when (ex is DbUpdateException or Npgsql.NpgsqlException or InvalidOperationException)
        {
            logger.LogError(ex, "Falha ao registrar preços de {Month}. A transação foi revertida.", preview.ReferenceMonth);
            result.Issues = result.Issues.Append(new() { Code = "PersistenceFailure", Severity = AnalysisSeverity.Error,
                Message = "Não foi possível gravar os preços. Nenhuma alteração foi confirmada." }).ToArray();
        }
        return result;
    }

    public async Task<IReadOnlyList<ConsumptionImportResultDto>> GetImportsAsync(CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var records = await context.FinancialImports.AsNoTracking().OrderByDescending(r => r.ImportedAt).ToArrayAsync(cancellationToken);
        return records.Select(r => new ConsumptionImportResultDto { ImportId = r.Id, SourceFileName = r.SourceFileName,
            CompletedAt = r.ImportedAt, Status = ConsumptionOperationStatus.Completed,
            ConsumptionPeriod = new() { StartDate = r.ReferenceMonth, EndDate = r.ReferenceMonth.AddMonths(1).AddDays(-1) } }).ToArray();
    }
}
