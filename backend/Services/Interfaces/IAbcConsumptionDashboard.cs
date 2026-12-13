using Fiora.Domain.Entities;
using Fiora.Models.Analytics;

namespace Fiora.Services.Interfaces;

public interface IAbcConsumptionDashboard
{
    Task<ItemType[]> GetCategoriesAsync(CancellationToken token);
    Task<AbcMonthOption[]> GetMonthsAsync(CancellationToken token);
    Task<AbcDashboardResult> AnalyzeAsync(DateOnly from, DateOnly to, ItemType? category, CancellationToken token);
}
