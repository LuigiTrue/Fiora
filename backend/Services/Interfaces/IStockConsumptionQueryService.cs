using Fiora.Models.Analytics;

namespace Fiora.Services.Interfaces;

public interface IStockConsumptionQueryService
{
    Task<ConsumptionOverview> GetOverviewAsync(DateOnly asOf, string search, ConsumptionRowFilter filter,
        int page, CancellationToken token = default);
    Task<ConsumptionItemHistory?> GetItemAsync(DateOnly asOf, int itemId, CancellationToken token = default);
}
