using Fiora.Domain.Entities;
using Fiora.Models.Purchasing;
using Fiora.Services.Purchasing;

namespace Fiora.Services.Interfaces;

/// <summary><c>Approved</c> e <c>Pending</c>: produtos com compra dentro e fora das SCs vinculadas.</summary>
public record RequestSummary(Guid Id, string Description, DateTimeOffset Created, string Owner, bool Complete,
    int Finished, decimal? Cost, bool Partial, int Stages, SuggestionStatus Status, int Approved, int Pending);
public record PendingStock(string Code, string Name);
/// <summary>
/// Produto cujo tipo ou configuração de estoque mudou depois da criação do pedido: <c>To</c> −5 quando passou a ser pedido
/// pelo setor (com os estoques); senão, o tipo em vigor, ou −1 sem tipo.
/// </summary>
public record ConfigChange(int ItemId, string Code, string Name, int From, int To, string[] Stocks);
/// <summary>Tipo de produto que pode ser escolhido no pedido.</summary>
public record PurchaseType(int Id, string Name);
public record PurchaseMonthConsumption(int ItemId, DateOnly Month, int Days, decimal Total)
{
    public bool Partial => Days < DateTime.DaysInMonth(Month.Year, Month.Month);
}

public record RequestView(PurchaseRequest Header, List<PurchaseLine> Lines, DateOnly[] HistoryMonths,
    IReadOnlyDictionary<(int ItemId, DateOnly Month), PurchaseMonthConsumption> Consumption)
{
    /// <summary>Tipos ativos do cadastro, em ordem.</summary>
    public IReadOnlyList<PurchaseType> Types { get; init; } = [];
    /// <summary>Nome atual de cada tipo, ativo ou não.</summary>
    public IReadOnlyDictionary<int, string> TypeNames { get; init; } = new Dictionary<int, string>();
    /// <summary>Estoques com saldo e sem papel no pedido: o saldo deles fica fora até a classificação.</summary>
    public IReadOnlyList<PendingStock> PendingStocks { get; init; } = [];
    /// <summary>Diferenças entre o pedido em revisão e o tipo e a configuração de estoque atuais dos produtos.</summary>
    public IReadOnlyList<ConfigChange> ConfigChanges { get; init; } = [];
    /// <summary>Nome atual dos estoques das linhas pedidas pelo setor.</summary>
    public IReadOnlyDictionary<string, string> StockNames { get; init; } = new Dictionary<string, string>();
    /// <summary>SCs vinculadas, da mais antiga para a mais nova.</summary>
    public IReadOnlyList<LinkedSolicitation> Solicitations { get; init; } = [];
    /// <summary>Produtos da sugestão que estão nas SCs vinculadas.</summary>
    public IReadOnlySet<int> ApprovedItems { get; init; } = new HashSet<int>();
    public SuggestionStatus Status { get; init; } = SuggestionStatus.AguardandoSc;
    /// <summary>Última importação do espelho de estoque.</summary>
    public DateTimeOffset? MirrorImportedAt { get; init; }
    /// <summary>O espelho foi importado antes da conferência das transferências: o saldo pode não incluir as recebidas.</summary>
    public bool MirrorBeforeTransfers => Header.TransfersCheckedAt is DateTimeOffset checkedAt && MirrorImportedAt < checkedAt;
    public bool CurrentProjection { get; } = Header.Stages.All(s => s.Generated.HasValue &&
        System.Text.Json.JsonSerializer.Deserialize<Coverage>(s.Policy)!.ThirtyDayProjection);
}

public interface IPurchaseRequestService
{
    /// <summary>Sugestões, da mais nova para a mais antiga. <paramref name="completed"/> nulo traz todas.</summary>
    Task<List<RequestSummary>> ListAsync(bool? completed = null);
    Task<RequestView> OpenAsync(Guid id);
    Task CreateAsync(PurchaseRequest request, Coverage policy);
    Task ApplyConfigurationAsync(Guid id, int version, int? item = null);
    Task GenerateAsync(Guid id, int version, int section, Coverage policy);
    Task<PurchaseCalculation> DetailAsync(Guid id, int item, int expectedVersion);
    Task VerifyAsync(Guid id, int version, int item, BuyerEvidence evidence, string actor);
    Task AdjustAsync(Guid id, int version, int item, decimal approved, string reason);
    Task SaveReviewAsync(Guid id, int version, IReadOnlyDictionary<int, decimal> quantities, bool approve);
    Task FinishAsync(Guid id, int version, int section);
    Task LinkAsync(Guid id, IReadOnlyCollection<string> numbers, CancellationToken ct);
    Task UnlinkAsync(Guid id, int solicitation, CancellationToken ct);
    Task<bool> DeleteAsync(Guid id, CancellationToken ct);
    Task<ItemContext?> ContextAsync(Guid id, int item, CancellationToken ct);
}
