using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Fiora.Services.Replenishment;

namespace Fiora.Api;

/// <summary>Sugestão diária do 997 e do 998 e separações. Ver docs/reposicao.md.</summary>
[ApiController, Authorize(Policy = Access.ReadModules), Route("api/reposicao")]
public sealed class ReplenishmentPlanController(ReplenishmentPlanService plans, IAuthorizationService authorization) : ControllerBase
{
    /// <summary>
    /// O que repor hoje no 997 e no 998 para dois dias de consumo, de qual estoque pedir (1059, CAF ou Almoxarifado) e
    /// quais lotes separar, em ordem FEFO. Controlados e produtos de abastecimento direto no 997 ficam fora.
    /// </summary>
    [HttpGet("diaria")]
    public async Task<DailyPlan> Daily(CancellationToken token) =>
        await plans.DailyAsync((await authorization.AuthorizeAsync(User, Access.EditOperations)).Succeeded, token);

    /// <summary>
    /// Marca a parte de uma origem como separada, com os lotes. Ela sai da lista de separação até a próxima importação do
    /// espelho. Repetir o envio com o mesmo Id não duplica.
    /// </summary>
    [HttpPost("separacoes"), Authorize(Policy = Access.EditOperations)]
    public async Task<IActionResult> Pick(PickInput input, CancellationToken token)
    {
        if (ReplenishmentPlanService.Validate(input) is { } message) return Problem(statusCode: 400, title: message);
        return Result(await plans.PickAsync(input, Actor, token));
    }

    /// <summary>Desfaz a separação enquanto o espelho não foi importado de novo.</summary>
    [HttpPost("separacoes/{id:guid}/exclusao"), Authorize(Policy = Access.EditOperations)]
    public async Task<IActionResult> Undo(Guid id, CancellationToken token) => Result(await plans.UndoAsync(id, token));

    private IActionResult Result(PickOutcome outcome) => outcome.Status switch
    {
        204 => NoContent(),
        404 => NotFound(),
        _ => Problem(statusCode: outcome.Status, title: outcome.Message),
    };

    private string Actor => User.FindFirstValue(ClaimTypes.Name) ?? User.Identity?.Name ?? "";
}
