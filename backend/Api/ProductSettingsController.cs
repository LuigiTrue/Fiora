using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Fiora.Services.Implementatios;

namespace Fiora.Api;

[ApiController, Authorize(Policy = Access.ReadModules), Route("api/estoque/configuracoes")]
public sealed class ProductSettingsController(StockProductSettings settings, IAuthorizationService authorization) : ControllerBase
{
    [HttpGet]
    public async Task<StockSettingsCatalog> Read(CancellationToken token) =>
        await settings.ReadAsync((await authorization.AuthorizeAsync(User, Access.EditOperations)).Succeeded, token);

    [HttpPost("{id:int}"), Authorize(Policy = Access.EditOperations)]
    public async Task<IActionResult> Save(int id, ExportSettings input, CancellationToken token)
    {
        if (input.Validate() is string error) return Problem(statusCode: 400, title: error);
        return (await settings.SaveAsync(id, input, token)) switch
        {
            204 => NoContent(),
            409 => Problem(statusCode: 409, title: "O produto foi alterado em outra sessão. Recarregue os dados."),
            422 => Problem(statusCode: 422, title: "Este produto possui uma conversão de embalagem em mL. Use a unidade mL na correção."),
            404 => NotFound(),
            _ => Problem(statusCode: 400, title: "Selecione um estoque ativo.")
        };
    }
}
