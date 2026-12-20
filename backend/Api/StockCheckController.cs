using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Fiora.Domain.Entities;
using Fiora.Services.Replenishment;

namespace Fiora.Api;

/// <summary>Contagens físicas do 997, do 998 e do 1059 (Operacional → Registro de erros de estoque). Ver docs/reposicao.md.</summary>
[ApiController, Authorize(Policy = Access.ReadModules), Route("api/reposicao/{estoque}/contagens")]
public sealed class StockCheckController(StockCheckService checks) : ControllerBase
{
    /// <summary>Produtos que podem ser contados no estoque, com o saldo no sistema e as contagens dos últimos 28 dias.</summary>
    [HttpGet]
    public async Task<ActionResult<StockCheckSheet>> Read(string estoque, CancellationToken token)
    {
        if (!SupplyLocations.Includes(estoque)) return InvalidSite();
        return await checks.SheetAsync(estoque, token);
    }

    /// <summary>
    /// Registra a contagem física. Recusa (409) quando o saldo no sistema ou a unidade mudaram desde a consulta. Repetir o envio
    /// com o mesmo Id não duplica.
    /// </summary>
    [HttpPost, Authorize(Policy = Access.EditOperations)]
    public async Task<IActionResult> Count(string estoque, PhysicalCheck input, CancellationToken token)
    {
        if (!SupplyLocations.Includes(estoque)) return InvalidSite();
        if (input.Id == Guid.Empty || input.ItemId <= 0 || input.Counted is < 0 or >= 1_000_000_000_000_000m ||
            decimal.Round(input.Counted, 3) != input.Counted || string.IsNullOrWhiteSpace(input.Unit))
            return Problem(statusCode: 400, title: "Informe uma contagem válida com até três casas decimais.");
        var actor = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (actor == null) return Unauthorized();
        return await checks.CountAsync(estoque, input, actor, token) switch
        {
            204 => NoContent(),
            404 => NotFound(),
            _ => Problem(statusCode: 409, title: "Os dados da conferência mudaram. Atualize a lista e confira o saldo."),
        };
    }

    private ObjectResult InvalidSite() => Problem(statusCode: 400, title: "Selecione o estoque 997, 998 ou 1059.");
}
