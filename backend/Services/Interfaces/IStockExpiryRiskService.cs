using Fiora.Models.Analytics;

namespace Fiora.Services.Interfaces;

public interface IStockExpiryRiskService
{
    Task<ExpiryHorizon> GetHorizonAsync(Fiora.Domain.Entities.ItemType? category, CancellationToken token = default);
    Task<StockExpiryRisk> GetCurrentAsync(CancellationToken token = default);
}
