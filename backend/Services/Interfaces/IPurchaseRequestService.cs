using Fiora.Domain.Entities;
using Fiora.Models.Purchasing;

namespace Fiora.Services.Interfaces;

public record RequestSummary(Guid Id, string Description, DateTimeOffset Created, string Owner, bool Complete,
    int Finished, decimal? Cost, bool Partial, int Stages);
public record PurchaseMonthConsumption(int ItemId, DateOnly Month, int Days, decimal Total)
{
    public bool Partial => Days < DateTime.DaysInMonth(Month.Year, Month.Month);
}

public record RequestView(PurchaseRequest Header, List<PurchaseLine> Lines, DateOnly[] HistoryMonths,
    IReadOnlyDictionary<(int ItemId, DateOnly Month), PurchaseMonthConsumption> Consumption)
{
    public bool CurrentProjection { get; } = Header.Stages.All(s => s.Generated.HasValue &&
        System.Text.Json.JsonSerializer.Deserialize<Coverage>(s.Policy)!.ThirtyDayProjection);
}

public interface IPurchaseRequestService
{
    Task<List<RequestSummary>> ListAsync(bool completed);
    Task<RequestView> OpenAsync(Guid id);
    Task CreateAsync(PurchaseRequest request, Coverage[] policies);
    Task ClassifyAsync(Guid id, int version, int item, int section);
    Task GenerateAsync(Guid id, int version, int section, Coverage policy);
    Task<PurchaseCalculation> DetailAsync(Guid id, int item, int expectedVersion);
    Task VerifyAsync(Guid id, int version, int item, BuyerEvidence evidence, string actor);
    Task AdjustAsync(Guid id, int version, int item, decimal approved, string reason);
    Task SaveReviewAsync(Guid id, int version, IReadOnlyDictionary<int, decimal> quantities, bool approve);
    Task FinishAsync(Guid id, int version, int section);
}
