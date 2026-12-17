using Fiora.Domain.Entities;
using Fiora.Models.Purchasing;

namespace Fiora.Services.Interfaces;

public record RequestSummary(Guid Id, string Description, DateTimeOffset Created, string Owner, bool Complete,
    int Finished, decimal? Cost, bool Partial, int Stages);
public record PendingStock(string Code, string Name);
/// <summary>
/// Produto cuja configuração de estoque mudou depois da criação do pedido: <c>To</c> −5 quando passou a ser pedido pelo
/// setor (com os estoques), ou a etapa para onde volta quando deixou de ser.
/// </summary>
public record ConfigChange(int ItemId, string Code, string Name, int From, int To, string[] Stocks);
public record PurchaseMonthConsumption(int ItemId, DateOnly Month, int Days, decimal Total)
{
    public bool Partial => Days < DateTime.DaysInMonth(Month.Year, Month.Month);
}

public record RequestView(PurchaseRequest Header, List<PurchaseLine> Lines, DateOnly[] HistoryMonths,
    IReadOnlyDictionary<(int ItemId, DateOnly Month), PurchaseMonthConsumption> Consumption)
{
    /// <summary>Espécie da posição mensal com etapa correspondente, para os produtos sem etapa.</summary>
    public IReadOnlyDictionary<int, Fiora.Services.Import.ItemFamily> Families { get; init; } = new Dictionary<int, Fiora.Services.Import.ItemFamily>();
    /// <summary>Estoques com saldo e sem papel no pedido: o saldo deles fica fora até a classificação.</summary>
    public IReadOnlyList<PendingStock> PendingStocks { get; init; } = [];
    /// <summary>Diferenças entre o pedido em revisão e a configuração atual dos estoques.</summary>
    public IReadOnlyList<ConfigChange> ConfigChanges { get; init; } = [];
    /// <summary>Nome atual dos estoques das linhas pedidas pelo setor.</summary>
    public IReadOnlyDictionary<string, string> StockNames { get; init; } = new Dictionary<string, string>();
    /// <summary>Última importação do espelho de estoque.</summary>
    public DateTimeOffset? MirrorImportedAt { get; init; }
    /// <summary>O espelho foi importado antes da conferência das transferências: o saldo pode não incluir as recebidas.</summary>
    public bool MirrorBeforeTransfers => Header.TransfersCheckedAt is DateTimeOffset checkedAt && MirrorImportedAt < checkedAt;
    public bool CurrentProjection { get; } = Header.Stages.All(s => s.Generated.HasValue &&
        System.Text.Json.JsonSerializer.Deserialize<Coverage>(s.Policy)!.ThirtyDayProjection);
}

public interface IPurchaseRequestService
{
    Task<List<RequestSummary>> ListAsync(bool completed);
    Task<RequestView> OpenAsync(Guid id);
    Task CreateAsync(PurchaseRequest request, Coverage[] policies);
    Task ClassifyAsync(Guid id, int version, int item, int section);
    Task ApplyConfigurationAsync(Guid id, int version);
    Task GenerateAsync(Guid id, int version, int section, Coverage policy);
    Task<PurchaseCalculation> DetailAsync(Guid id, int item, int expectedVersion);
    Task VerifyAsync(Guid id, int version, int item, BuyerEvidence evidence, string actor);
    Task AdjustAsync(Guid id, int version, int item, decimal approved, string reason);
    Task SaveReviewAsync(Guid id, int version, IReadOnlyDictionary<int, decimal> quantities, bool approve);
    Task FinishAsync(Guid id, int version, int section);
}
