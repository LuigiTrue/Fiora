using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Fiora.Services.Purchasing;

namespace Fiora.Api;

/// <summary>Fase 5, P7: OCs do Soul MV, entregas conciliadas e prazo real por fornecedor.</summary>
[ApiController, Authorize(Policy = Access.ReadModules), Route("api/compras/ocs")]
public sealed class PurchaseOrdersController(PurchaseOrderService orders, IAuthorizationService authorization) : ControllerBase
{
    [HttpGet]
    public async Task<OrdersOverview> Read(CancellationToken token) =>
        await orders.ReadAsync((await authorization.AuthorizeAsync(User, Access.EditOperations)).Succeeded, token);

    [HttpPost, Authorize(Policy = Access.EditOperations)]
    public async Task<IActionResult> Register(OrderInput input, CancellationToken token)
    {
        var by = User.FindFirstValue(ClaimTypes.Name) ?? User.Identity?.Name ?? "";
        try { return Ok(new { id = await orders.RegisterAsync(input, by, token) }); }
        catch (InvalidOperationException ex) { return Problem(statusCode: 400, title: ex.Message); }
    }

    [HttpPost("{id:int}/cancelamento"), Authorize(Policy = Access.EditOperations)]
    public async Task<IActionResult> Cancel(int id, CancellationToken token) =>
        await orders.CancelAsync(id, token) ? NoContent() : NotFound();
}
