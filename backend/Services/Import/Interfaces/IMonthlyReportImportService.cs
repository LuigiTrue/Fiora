using Fiora.Models.Analytics;
namespace Fiora.Services.Import.Interfaces;

public interface IMonthlyReportImportService
{
    Task<MonthlyImportPreviewDto> PrepareImportAsync(Stream stream, string fileName, DateOnly referenceMonth, CancellationToken cancellationToken = default);
    Task<ConsumptionImportResultDto> ConfirmImportAsync(Guid validationId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ConsumptionImportResultDto>> GetImportsAsync(CancellationToken cancellationToken = default);
    void DiscardPreview(Guid validationId);
}
