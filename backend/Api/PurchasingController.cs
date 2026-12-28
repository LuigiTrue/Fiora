using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Models.Purchasing;
using Fiora.Services.Interfaces;
using Fiora.Services.Purchasing;
using Fiora.Services.Replenishment;

namespace Fiora.Api;

public sealed record OrderSummaryDto(Guid Id, string Description, DateTimeOffset Created, string Owner, bool Complete,
    int FinishedStages, decimal? Cost, bool Partial, int Stages);
public sealed record StageDto(int Section, string Name, DateTimeOffset? Generated, bool Complete, int? Lead, decimal Safety,
    bool Percent, int Lag, int Pending, bool ServiceLevel);
public sealed record MonthTotalDto(DateOnly Month, decimal Total, int Days, bool Partial);
public sealed record OrderLineDto(int ItemId, int Section, string Code, string Name, string Unit, decimal? Demand, decimal? Stock,
    decimal? Incoming, decimal? Suggested, decimal? Approved, decimal? Price, DateOnly? Shortage, bool Critical, bool Limited,
    bool Recheck, string? Reason, decimal? BeforeAdjustment, string Status, MonthTotalDto?[] History);
/// <summary>Produto sem tipo no cadastro: fica fora do cálculo até alguém escolher um.</summary>
public sealed record PendingItemDto(int ItemId, string Code, string Name, string Unit);
/// <summary>Tipo de produto do cadastro. Com <c>Active</c> falso, só nomeia produtos que já o têm.</summary>
public sealed record OrderTypeDto(int Id, string Name, bool Active);
/// <summary>
/// Produto pedido pelo setor, fora da sugestão. <c>Stocks</c> são os códigos dos estoques que o marcam (seção −5); vazio
/// nas linhas dos setores antigos (−2 Nutrição, −3 CME, −4 Hemodiálise), cujo nome vem em <c>Sector</c>.
/// </summary>
public sealed record SectorItemDto(int ItemId, string Code, string Name, string Unit, int Section, string Sector, string[] Stocks);
/// <summary>Estoque cujo setor pede produtos deste pedido.</summary>
public sealed record SectorDto(string Code, string Name);
/// <summary>Produto cujo tipo ou configuração de estoque mudou depois da criação do pedido (ver <c>ConfigChange</c>).</summary>
public sealed record ConfigChangeDto(int ItemId, string Code, string Name, int From, int To, string[] Stocks);
public sealed record OrderDto(Guid Id, string Description, string Owner, string Notes, DateOnly Reference, DateTimeOffset Created,
    bool Complete, int Version, bool CurrentProjection, bool CanEdit, DateOnly[] HistoryMonths, StageDto[] Stages,
    OrderLineDto[] Lines, PendingItemDto[] Unclassified, int WithoutNeed, SectorDto[] Sectors, SectorItemDto[] SectorItems,
    DateTimeOffset? TransfersCheckedAt, string? TransfersCheckedBy, DateTimeOffset? MirrorImportedAt, bool MirrorBeforeTransfers,
    PendingStockDto[] PendingStocks, ConfigChangeDto[] ConfigChanges,
    OrderTypeDto[] Types, bool CanClassify);
/// <summary>Estoque com saldo e sem papel no pedido: fica fora do saldo até ser classificado nas configurações.</summary>
public sealed record PendingStockDto(string Code, string Name);

/// <summary><c>TransfersCheckedAt</c>: quando as transferências em aberto foram conferidas no Soul MV, antes de gerar o espelho.</summary>
public sealed record CreateOrderInput(Guid Id, string Description, DateOnly Reference, string? Notes, DateTimeOffset? TransfersCheckedAt);
public sealed record VersionInput(int Version);
public sealed record StageInput(int Version, int? Lead, decimal Safety, bool Percent, int Lag, bool ServiceLevel = false);
public sealed record ReviewInput(int Version, Dictionary<int, decimal> Quantities, bool Approve);
public sealed record AdjustInput(int Version, decimal Approved, string Reason);
public sealed record ClassifyInput(int Version, int TypeId);
public sealed record VerifyInput(int Version, decimal? Pack, decimal Minimum, bool OrdersChecked, bool StockChecked,
    List<ConfirmedReceipt> Receipts);

/// <summary>
/// Pedido de compras: sugestão, conferência, ajuste e aprovação interna. Só para quem tem todos os estoques e tipos liberados.
/// Regras em docs/intelligence/phase-04-pedido-de-compras.md.
/// </summary>
[ApiController, Requires(Feature.PurchasingView), CompleteAccess(Unfiltered = true), Route("api/compras/pedidos")]
public sealed class PurchasingController(IPurchaseRequestService requests, PurchaseWorkflow workflow,
    IDbContextFactory<AppDbContext> factory) : ControllerBase
{
    [HttpGet]
    public async Task<OrderSummaryDto[]> List([FromQuery] bool concluidos = false) =>
        (await requests.ListAsync(concluidos)).Select(r => new OrderSummaryDto(r.Id, r.Description, r.Created, r.Owner,
            r.Complete, r.Finished, r.Cost, r.Partial, r.Stages)).ToArray();

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<OrderDto>> Open(Guid id) => await Run(id, () => Task.CompletedTask);

    [HttpPost, Requires(Feature.PurchasingEdit)]
    public async Task<ActionResult<OrderDto>> Create(CreateOrderInput input, [FromServices] UserManager<ApplicationUser> users)
    {
        var user = await users.GetUserAsync(User);
        var owner = string.IsNullOrWhiteSpace(user?.Name) ? user?.UserName ?? "" : user.Name;
        if (input.TransfersCheckedAt is null)
            return Problem(statusCode: 400, title: "Informe quando as transferências em aberto foram conferidas no Soul MV.");
        var draft = new PurchaseRequest { Id = input.Id, Description = input.Description ?? "", Reference = input.Reference,
            Notes = input.Notes ?? "", Owner = owner, TransfersCheckedAt = input.TransfersCheckedAt, TransfersCheckedBy = owner };
        try { await workflow.CreateAndGenerateAsync(draft); }
        catch (InvalidOperationException ex) { return Problem(statusCode: 400, title: ex.Message); }
        return await View(input.Id);
    }

    [HttpPost("{id:guid}/recalcular"), Requires(Feature.PurchasingEdit)]
    public Task<ActionResult<OrderDto>> Recalculate(Guid id, VersionInput input) => Run(id, async () =>
    {
        var view = await requests.OpenAsync(id);
        if (view.Header.Version != input.Version) throw new InvalidOperationException(Stale);
        await workflow.GenerateAllAsync(view);
    });

    [HttpPost("{id:guid}/etapas/{section:int}"), Requires(Feature.PurchasingEdit)]
    public Task<ActionResult<OrderDto>> Stage(Guid id, int section, StageInput input) => Run(id, async () =>
    {
        var view = await requests.OpenAsync(id);
        var stage = view.Header.Stages.SingleOrDefault(s => s.Section == section)
            ?? throw new InvalidOperationException("Etapa inexistente.");
        var policy = JsonSerializer.Deserialize<Coverage>(stage.Policy)!;
        policy.Lead = input.Lead;
        policy.Safety = input.Safety;
        policy.Percent = input.Percent;
        policy.Lag = input.Lag;
        policy.ServiceLevel = input.ServiceLevel;
        await requests.GenerateAsync(id, input.Version, section, policy);
    });

    [HttpPost("{id:guid}/etapas/{section:int}/conclusao"), Requires(Feature.PurchasingApprove)]
    public Task<ActionResult<OrderDto>> Finish(Guid id, int section, VersionInput input) =>
        Run(id, () => requests.FinishAsync(id, input.Version, section));

    [HttpPost("{id:guid}/revisao"), Requires(Feature.PurchasingEdit)]
    public async Task<ActionResult<OrderDto>> Review(Guid id, ReviewInput input) =>
        input.Approve && !this.Can(Feature.PurchasingApprove) ? Forbid()
            : await Run(id, () => requests.SaveReviewAsync(id, input.Version, input.Quantities ?? [], input.Approve));

    [HttpGet("{id:guid}/itens/{itemId:int}")]
    public async Task<ActionResult<PurchaseCalculation>> Detail(Guid id, int itemId, [FromQuery] int versao)
    {
        try { return await requests.DetailAsync(id, itemId, versao); }
        catch (InvalidOperationException ex) { return Problem(statusCode: 409, title: ex.Message); }
    }

    [HttpPost("{id:guid}/itens/{itemId:int}/ajuste"), Requires(Feature.PurchasingEdit)]
    public Task<ActionResult<OrderDto>> Adjust(Guid id, int itemId, AdjustInput input) =>
        Run(id, () => requests.AdjustAsync(id, input.Version, itemId, input.Approved, input.Reason ?? ""));

    /// <summary>
    /// Grava o tipo do produto no cadastro, mantendo as espécies, e leva o produto à parte do pedido desse tipo. O cadastro
    /// vale para o sistema inteiro, por isso exige também a permissão de alterar produtos.
    /// </summary>
    [HttpPost("{id:guid}/itens/{itemId:int}/tipo"), Requires(Feature.PurchasingEdit), Requires(Feature.CatalogEdit)]
    public Task<ActionResult<OrderDto>> Classify(Guid id, int itemId, ClassifyInput input, [FromServices] ProductCatalogService catalog,
        CancellationToken token) => Run(id, async () =>
    {
        // O cadastro só muda se o pedido ainda estiver como a pessoa o viu.
        await using (var db = await factory.CreateDbContextAsync(token))
        {
            var open = await db.Set<PurchaseRequest>().AsNoTracking().Where(r => r.Id == id).Select(r => new { r.Version, r.Complete }).SingleAsync(token);
            if (open.Complete) throw new InvalidOperationException("O pedido já foi concluído.");
            if (open.Version != input.Version) throw new InvalidOperationException(Stale);
            if (!await db.Set<PurchaseLine>().AnyAsync(l => l.RequestId == id && l.ItemId == itemId, token))
                throw new InvalidOperationException("O produto não está neste pedido.");
        }
        try { await catalog.BulkAsync(new([itemId], BulkAction.SetType, input.TypeId), true, User.FindFirstValue(ClaimTypes.Name) ?? "", token); }
        catch (CatalogRefused ex) { throw new InvalidOperationException(ex.Message); }
        await requests.ApplyConfigurationAsync(id, input.Version, itemId);
    });

    /// <summary>Aplica ao pedido em revisão os tipos e as marcações de estoque mudados depois da criação (<c>configChanges</c>).</summary>
    [HttpPost("{id:guid}/configuracao"), Requires(Feature.PurchasingEdit)]
    public Task<ActionResult<OrderDto>> ApplyConfiguration(Guid id, VersionInput input) =>
        Run(id, () => requests.ApplyConfigurationAsync(id, input.Version));

    /// <summary>Conferência do comprador. Mantém a contagem por lote e o intervalo de ruptura já registrados.</summary>
    [HttpPost("{id:guid}/itens/{itemId:int}/conferencia"), Requires(Feature.PurchasingEdit)]
    public Task<ActionResult<OrderDto>> Verify(Guid id, int itemId, VerifyInput input) => Run(id, async () =>
    {
        var evidence = (await requests.DetailAsync(id, itemId, input.Version)).Evidence;
        evidence.Pack = input.Pack;
        evidence.Minimum = input.Minimum;
        evidence.OrdersChecked = input.OrdersChecked;
        evidence.StockChecked = input.StockChecked || evidence.ReplaceStock;
        evidence.Receipts = (input.Receipts ?? []).Select(r => new ConfirmedReceipt
            { Number = r.Number.Trim(), Ordered = r.Ordered, Received = r.Received, Due = r.Due }).ToList();
        var user = User.FindFirstValue(ClaimTypes.Name) ?? User.Identity?.Name ?? "";
        await requests.VerifyAsync(id, input.Version, itemId, evidence, user);
    });

    private const string Stale = "O pedido foi atualizado em outra sessão. Recarregue o pedido.";

    private async Task<ActionResult<OrderDto>> Run(Guid id, Func<Task> action)
    {
        await using (var db = await factory.CreateDbContextAsync())
            if (!await db.Set<PurchaseRequest>().AnyAsync(r => r.Id == id))
                return Problem(statusCode: 404, title: "Pedido não encontrado.");
        try { await action(); }
        catch (InvalidOperationException ex) { return Problem(statusCode: 409, title: ex.Message); }
        return await View(id);
    }

    private async Task<OrderDto> View(Guid id)
    {
        var view = await requests.OpenAsync(id);
        var header = view.Header;
        var canEdit = !header.Complete && this.Can(Feature.PurchasingEdit);
        var shown = view.Lines.Where(l => header.Complete ? l.Approved > 0 || l.Reason != null : PurchaseRequestService.Reviewable(l)).ToArray();
        var stages = header.Stages.OrderBy(s => s.Section).Select(s =>
        {
            var policy = JsonSerializer.Deserialize<Coverage>(s.Policy)!;
            var pending = view.Lines.Count(l => l.Section == s.Section && (l.Recheck ||
                (l.Reason == null && (l.Limited || l.Shortage.HasValue || (s.Generated.HasValue && l.Suggested == null)))));
            return new StageDto(s.Section, s.Name, s.Generated, s.Complete, policy.Lead, policy.Safety,
                policy.Percent, policy.Lag, pending, policy.ServiceLevel);
        }).ToArray();
        var lines = shown.Select(l => new OrderLineDto(l.ItemId, l.Section, l.Code, l.Name, l.Unit, l.Demand, l.Stock, l.Incoming,
            l.Suggested, l.Approved, l.Price, l.Shortage, l.Critical, l.Limited, l.Recheck, l.Reason, l.BeforeAdjustment,
            PurchaseWorkflow.Status(l), view.HistoryMonths.Select(m => view.Consumption.TryGetValue((l.ItemId, m), out var c)
                ? new MonthTotalDto(m, c.Total, c.Days, c.Partial) : null).ToArray())).ToArray();
        var unclassified = view.Lines.Where(l => l.Section == Sections.Unclassified)
            .Select(l => new PendingItemDto(l.ItemId, l.Code, l.Name, l.Unit)).ToArray();
        string StockName(string code) => view.StockNames.GetValueOrDefault(code, code);
        var sectorItems = view.Lines.Where(l => Sections.IsSectorOrder(l.Section)).Select(l =>
        {
            var stocks = l.Sectors?.Split(',') ?? [];
            return new SectorItemDto(l.ItemId, l.Code, l.Name, l.Unit, l.Section,
                stocks.Length > 0 ? string.Join(", ", stocks.Select(StockName)) : Sections.SectorName(l.Section)!, stocks);
        }).ToArray();
        var sectors = sectorItems.SelectMany(i => i.Stocks).Distinct().OrderBy(c => c.Length).ThenBy(c => c, StringComparer.Ordinal)
            .Select(c => new SectorDto(c, StockName(c))).ToArray();
        return new(header.Id, header.Description, header.Owner, header.Notes, header.Reference, header.Created, header.Complete,
            header.Version, view.CurrentProjection, canEdit, view.HistoryMonths, stages, lines, unclassified,
            view.Lines.Count(l => Sections.IsStage(l.Section)) - shown.Count(l => Sections.IsStage(l.Section)), sectors, sectorItems,
            header.TransfersCheckedAt, header.TransfersCheckedBy, view.MirrorImportedAt, view.MirrorBeforeTransfers,
            view.PendingStocks.Select(s => new PendingStockDto(s.Code, s.Name)).ToArray(),
            view.ConfigChanges.Select(c => new ConfigChangeDto(c.ItemId, c.Code, c.Name, c.From, c.To, c.Stocks)).ToArray(),
            view.TypeNames.OrderBy(t => t.Key).Select(t => new OrderTypeDto(t.Key, t.Value, view.Types.Any(a => a.Id == t.Key))).ToArray(),
            canEdit && this.Can(Feature.CatalogEdit));
    }
}
