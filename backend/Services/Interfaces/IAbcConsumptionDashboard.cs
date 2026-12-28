using Fiora.Domain.Entities;
using Fiora.Models.Analytics;

namespace Fiora.Services.Interfaces;

public interface IAbcConsumptionDashboard
{
    Task<AbcMonthOption[]> GetMonthsAsync(CancellationToken token);
    Task<AbcDashboardResult> AnalyzeAsync(DateOnly from, DateOnly to, CancellationToken token);
}
