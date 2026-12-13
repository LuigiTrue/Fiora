using Fiora.Domain.Entities;
using Fiora.Models.Analytics;

namespace Fiora.Services.Interfaces;

public interface IExecutiveInventory
{
    Task<InventoryOptions> OptionsAsync(CancellationToken token);
    Task<InventoryPanel> ReadAsync(DateOnly end, int months, int? location, ItemType? category, CancellationToken token);
}
