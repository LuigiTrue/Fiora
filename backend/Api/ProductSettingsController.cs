using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Fiora.Domain.Entities;
using Fiora.Services.Implementatios;

namespace Fiora.Api;

public sealed record PurchaseRoleInput(PurchaseStockRole? Role);

[ApiController, Authorize(Policy = Access.ReadModules), Route("api/estoque/configuracoes")]
public sealed class ProductSettingsController(StockProductSettings settings, IAuthorizationService authorization) : ControllerBase
{
    [HttpGet]
    public async Task<StockSettingsCatalog> Read(CancellationToken token) =>
        await settings.ReadAsync((await authorization.AuthorizeAsync(User, Access.EditOperations)).Succeeded, token);

    /// <summary>Papel do estoque no pedido de compras (0 pedido, 1 Nutrição, 2 CME, 3 Hemodiálise, 4 carrinho/maleta/kit, 5 outro); vazio volta ao padrão.</summary>
    [HttpPost("estoques/{id:int}/pedido"), Authorize(Policy = Access.EditOperations)]
    public async Task<IActionResult> SavePurchaseRole(int id, PurchaseRoleInput input, CancellationToken token)
    {
        if (input.Role is PurchaseStockRole role && !Enum.IsDefined(role)) return Problem(statusCode: 400, title: "Papel de estoque inválido.");
        return await settings.SavePurchaseRoleAsync(id, input.Role, token) ? NoContent() : NotFound();
    }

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
