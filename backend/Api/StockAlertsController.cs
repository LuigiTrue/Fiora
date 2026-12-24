using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Fiora.Domain.Entities;
using Fiora.Services.Intelligence;
using Fiora.Services.Tracking;

namespace Fiora.Api;

public sealed record DismissalInput([MaxLength(CriticalDismissals.ReasonLength)] string? Reason);

/// <summary>Críticos retirados da lista, ocorrências de atenção e os limites delas. Regras em docs/analise-estoque.md.</summary>
[ApiController, Route("api/estoque")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class StockAlertsController(StockAttentionService attention, CriticalDismissals dismissals, InvoiceProducts invoices) : ControllerBase
{
    private string Actor => User.FindFirstValue(ClaimTypes.Name) ?? User.Identity?.Name ?? "";

    /// <summary>Produtos com ao menos uma ocorrência: crítico sem SC, acaba antes da entrega, SC sem prazo, preço e estoque alto.</summary>
    [HttpGet("atencao"), Requires(Feature.AnalysisView)]
    public Task<AttentionReport> Attention(CancellationToken token) => attention.ReadAsync(token);

    [HttpGet("atencao/limites"), Requires(Feature.AnalysisView, Feature.CatalogView)]
    public Task<AlertLimits> Limits(CancellationToken token) => attention.ReadLimitsAsync(token);

    /// <summary>Os limites valem para todos os setores: além de alterar cadastros, exige acesso completo.</summary>
    [HttpPost("atencao/limites"), Requires(Feature.CatalogEdit), CompleteAccess(Unfiltered = true)]
    public Task<AlertLimits> SaveLimits(AlertLimits input, CancellationToken token) => attention.SaveLimitsAsync(input, Actor, token);

    /// <summary>Produtos que já chegaram em NF do acompanhamento com a entrada no sistema pendente, para o PDF de críticos.</summary>
    [HttpGet("criticos/sem-entrada"), Requires(Feature.InvoicesView)]
    public Task<AwaitingEntryList> AwaitingEntry(CancellationToken token) => invoices.AwaitingEntryAsync(token);

    /// <summary>Retira o produto da lista de críticos por 15 dias, para todos os usuários.</summary>
    [HttpPost("criticos/{itemId:int}/retirada"), Requires(Feature.AnalysisEdit)]
    [ProducesResponseType(204), ProducesResponseType<ProblemDetails>(404)]
    public async Task<IActionResult> Dismiss(int itemId, DismissalInput input, CancellationToken token) =>
        await dismissals.DismissAsync(itemId, input.Reason, Actor, token) ? NoContent() : NotFound();

    /// <summary>Devolve à lista um produto retirado. Repetir não faz nada.</summary>
    [HttpPost("criticos/{itemId:int}/retorno"), Requires(Feature.AnalysisEdit), ProducesResponseType(204), ProducesResponseType<ProblemDetails>(404)]
    public async Task<IActionResult> Restore(int itemId, CancellationToken token) =>
        await dismissals.RestoreAsync(itemId, Actor, token) ? NoContent() : NotFound();
}
