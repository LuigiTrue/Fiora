using Fiora.Models.Analytics;

namespace Fiora.Services.Interfaces;

public interface IStockTransferQueryService
{
    Task<IReadOnlyList<StockTransferRow>> GetCurrentAsync(CancellationToken token = default);
}
