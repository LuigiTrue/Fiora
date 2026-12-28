using Fiora.Models.Analytics;

namespace Fiora.Services.Interfaces;

public interface IStockExpiryRiskService
{
    Task<ExpiryHorizon> GetHorizonAsync(CancellationToken token = default);
    Task<StockExpiryRisk> GetCurrentAsync(CancellationToken token = default);
}
