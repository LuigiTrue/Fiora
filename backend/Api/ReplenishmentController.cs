using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Fiora.Domain.Entities;
using Fiora.Services.Implementatios;

namespace Fiora.Api;

[ApiController, Authorize(Policy = Access.ReadModules), Route("api/reposicao/{estoque}")]
public sealed class ReplenishmentController(ReplenishmentService service) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<SupplyPlan>> Read(string estoque, CancellationToken token)
    {
        if (!SupplyLocations.Includes(estoque)) return InvalidSite();
        return await service.ReadAsync(estoque, token);
    }

    [HttpPost("contagens"), Authorize(Policy = Access.EditOperations)]
    public async Task<IActionResult> Count(string estoque, PhysicalCheck input, CancellationToken token)
    {
        if (!SupplyLocations.Includes(estoque)) return InvalidSite();
        if (input.Id == Guid.Empty || input.ItemId <= 0 || input.Counted is < 0 or >= 1_000_000_000_000_000m ||
            decimal.Round(input.Counted, 3) != input.Counted || string.IsNullOrWhiteSpace(input.Unit))
            return Problem(statusCode: 400, title: "Informe uma contagem válida com até três casas decimais.");
        var actor = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (actor == null) return Unauthorized();
        return (await service.CountAsync(estoque, input, actor, token)) switch
        {
            204 => NoContent(),
            404 => NotFound(),
            _ => Problem(statusCode: 409, title: "Os dados da conferência mudaram. Atualize o painel e confira o saldo.")
        };
    }

    private ObjectResult InvalidSite() => Problem(statusCode: 400, title: "Selecione o estoque 997, 998 ou 1059.");
}
