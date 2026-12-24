using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Fiora.Domain.Entities;
using Fiora.Services.Documents;
using Fiora.Services.Purchasing;
using Fiora.Services.Tracking;

namespace Fiora.Api;

/// <summary>Acompanhamento de Entregas dos itens das SCs: prazo, situação e observação do comprador. Regras em docs/acompanhamento-entregas.md.</summary>
[ApiController, Requires(Feature.SolicitationsView), Route("api/compras/entregas")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(400)]
public sealed class DeliveriesController(DeliveryTracking deliveries) : ControllerBase
{
    /// <summary>Itens das SCs emitidas entre <paramref name="de"/> e <paramref name="ate"/>, no máximo 3 meses; sem datas, os últimos 3.</summary>
    [HttpGet, ProducesResponseType<DeliveryOverview>(200)]
    public Task<IActionResult> Read([FromQuery] DateOnly? de, [FromQuery] DateOnly? ate, CancellationToken token) => Handle(async () =>
        Ok(await deliveries.ReadAsync(de, ate, this.Can(Feature.SolicitationsEdit), token)));

    /// <summary>Guarda data prevista, situação, fornecedor e observação do item. 409: outra pessoa alterou antes.</summary>
    [HttpPost, Requires(Feature.SolicitationsEdit), ProducesResponseType<DeliveryRow>(200), ProducesResponseType<ProblemDetails>(404), ProducesResponseType<ProblemDetails>(409)]
    public Task<IActionResult> Save(DeliveryInput input, CancellationToken token) => Handle(async () =>
        Ok(await deliveries.SaveAsync(input, User.FindFirstValue(ClaimTypes.Name) ?? User.Identity?.Name ?? "", token)));

    /// <summary>Quem alterou o item, quando e para quê.</summary>
    [HttpGet("historico"), ProducesResponseType<DeliveryChange[]>(200), ProducesResponseType<ProblemDetails>(404)]
    public async Task<ActionResult<DeliveryChange[]>> History([FromQuery] int solicitacao, [FromQuery] string codigo, [FromQuery] string? unidade,
        CancellationToken token) => await deliveries.HistoryAsync(solicitacao, codigo, unidade ?? "", token) is { } changes ? changes : NotFound();

    private async Task<IActionResult> Handle(Func<Task<IActionResult>> action)
    {
        try { return await action(); }
        catch (SupportingPdfException ex) { return Problem(statusCode: ex.Status, title: ex.Message); }
        catch (TrackingException ex) { return Problem(statusCode: ex.Status, title: ex.Message); }
    }
}
