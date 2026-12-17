using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Fiora.Services.Intelligence;

namespace Fiora.Api;

/// <summary>Famílias Mestre/Filho: sugestões do vinculador, vínculos confirmados e decisões (Fase 1 da tarefa noturna).</summary>
[ApiController, Authorize(Policy = Access.ReadModules), Route("api/estoque/familias")]
public sealed class FamiliesController(ProductFamilyService service) : ControllerBase
{
    /// <summary>Sugestões pendentes de confirmação e famílias confirmadas.</summary>
    [HttpGet]
    public Task<FamilyOverview> Read(CancellationToken token) => service.ReadAsync(token);

    /// <summary>Confirma uma sugestão ou vincula manualmente um filho ao mestre. Só os vínculos confirmados entram nos cálculos.</summary>
    [HttpPost("vinculos"), Authorize(Policy = Access.EditOperations)]
    public async Task<IActionResult> Confirm(FamilyLinkInput input, CancellationToken token)
    {
        if (input.ItemId <= 0 || input.MasterItemId <= 0) return Problem(statusCode: 400, title: "Informe o produto e o mestre.");
        var problem = await service.ConfirmAsync(input, Actor, token);
        return problem switch
        {
            null => NoContent(),
            "Produto não encontrado." => Problem(statusCode: 404, title: problem),
            _ => Problem(statusCode: 409, title: problem),
        };
    }

    /// <summary>Recusa a sugestão ou desfaz o vínculo. O par não volta a ser sugerido; o vínculo manual continua possível.</summary>
    [HttpPost("recusas"), Authorize(Policy = Access.EditOperations)]
    public async Task<IActionResult> Reject(FamilyLinkInput input, CancellationToken token)
    {
        if (input.ItemId <= 0 || input.MasterItemId <= 0 || input.ItemId == input.MasterItemId)
            return Problem(statusCode: 400, title: "Informe o produto e o mestre.");
        return await service.RejectAsync(input, Actor, token) ? NoContent() : Problem(statusCode: 404, title: "Produto não encontrado.");
    }

    private string Actor => User.FindFirstValue(ClaimTypes.Name) ?? User.Identity?.Name ?? "";
}
