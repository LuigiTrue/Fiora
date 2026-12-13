using Fiora.Models.Analytics;

namespace Fiora.Services.Import.Interfaces;

public interface IConsumptionImportService : IMonthlyReportImportService
{
    /// <summary>Valida o CSV para o período exigido pelo card, sem gravar nem fechar o fluxo recebido.</summary>
    Task<ConsumptionImportValidationDto> ValidateImportAsync(Stream csvStream, string fileName, ConsumptionImportOptionsDto? options = null, CancellationToken cancellationToken = default);
    /// <summary>Importa somente o consumo diário da competência selecionada.</summary>
    Task<ConsumptionImportResultDto> ImportDailyConsumptionAsync(Stream csvStream, string fileName, ConsumptionImportOptionsDto? options = null, CancellationToken cancellationToken = default);
    Task<ConsumptionImportResultDto?> GetImportResultAsync(Guid importId, CancellationToken cancellationToken = default);
}
