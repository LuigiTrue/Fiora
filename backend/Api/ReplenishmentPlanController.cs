using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Fiora.Services.Replenishment;

namespace Fiora.Api;

/// <summary>Sugestão diária do 997 e do 998, pedido do 1059, indicadores e separações. Ver docs/reposicao.md.</summary>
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
    /// Pedido do Fracionamento (1059) à CAF e ao Almoxarifado para abastecer o 997 e o 998 por <paramref name="dias"/> dias
    /// (de 1 a 30; 7 se não vier), com os lotes FEFO da origem.
    /// </summary>
    [HttpGet("fracionamento")]
    public async Task<ActionResult<HubPlan>> Hub([FromQuery] int? dias, CancellationToken token)
    {
        var days = dias ?? HubPlanner.DefaultDays;
        if (days is < 1 or > HubPlanner.MaxDays)
            return Problem(statusCode: 400, title: $"Informe a cobertura do 1059 de 1 a {HubPlanner.MaxDays} dias.");
        return await plans.HubAsync(days, (await authorization.AuthorizeAsync(User, Access.EditOperations)).Succeeded, token);
    }

    /// <summary>Cobertura por tipo no 997, no 998 e no 1059, os últimos 14 dias dos destinos e os produtos a repor primeiro.</summary>
    [HttpGet("indicadores")]
    public Task<ReplenishmentIndicators> Indicators(CancellationToken token) => plans.IndicatorsAsync(token);

    /// <summary>
    /// Avisos do 997, do 998 e do 1059: lotes vencidos, lotes que saíram fora da ordem FEFO nos últimos espelhos, lotes que
    /// vencem antes de acabar, saldo negativo, contagens com erro, saldo no lugar errado e consumo em outra unidade.
    /// </summary>
    [HttpGet("avisos")]
    public Task<ReplenishmentAlerts> Alerts(CancellationToken token) => plans.AlertsAsync(token);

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
