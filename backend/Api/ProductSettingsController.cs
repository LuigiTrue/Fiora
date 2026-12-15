using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Fiora.Domain.Entities;
using Fiora.Services.Implementatios;
using Fiora.Services.Purchasing;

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

    /// <summary>Carrinhos, maletas e kits: tipos confirmados, grupos sugeridos e lotes que vencem em 90 dias (P3b).</summary>
    [HttpGet("carrinhos")]
    public async Task<KitOverview> Kits([FromServices] KitService kits, CancellationToken token) =>
        await kits.ReadAsync((await authorization.AuthorizeAsync(User, Access.EditOperations)).Succeeded, token);

    [HttpPost("carrinhos"), Authorize(Policy = Access.EditOperations)]
    public Task<IActionResult> CreateKit([FromServices] KitService kits, KitTypeInput input, CancellationToken token) => SaveKit(kits, null, input, token);

    [HttpPost("carrinhos/{id:int}"), Authorize(Policy = Access.EditOperations)]
    public Task<IActionResult> UpdateKit([FromServices] KitService kits, int id, KitTypeInput input, CancellationToken token) => SaveKit(kits, id, input, token);

    [HttpPost("carrinhos/{id:int}/exclusao"), Authorize(Policy = Access.EditOperations)]
    public async Task<IActionResult> RemoveKit([FromServices] KitService kits, int id, CancellationToken token) =>
        await kits.RemoveAsync(id, token) ? NoContent() : NotFound();

    private async Task<IActionResult> SaveKit(KitService kits, int? id, KitTypeInput input, CancellationToken token)
    {
        var by = User.FindFirstValue(ClaimTypes.Name) ?? User.Identity?.Name ?? "";
        try { return await kits.SaveAsync(id, input, by, token) is int saved ? Ok(new { id = saved }) : NotFound(); }
        catch (InvalidOperationException ex) { return Problem(statusCode: 400, title: ex.Message); }
    }

    /// <summary>
    /// Valor unitário do produto nos 12 meses até <paramref name="competencia"/> (padrão: mês atual): valor vigente pela
    /// hierarquia (manual, relatório financeiro, entradas ponderadas, mês anterior), fonte, competência de origem e valor manual.
    /// </summary>
    [HttpGet("{id:int}/precos")]
    public async Task<ActionResult<ProductPrices>> Prices([FromServices] ManualUnitPrices prices, int id, DateOnly? competencia, CancellationToken token) =>
        await prices.ReadAsync(id, competencia, token) is { } result ? result : NotFound();

    /// <summary>Grava o valor unitário manual da competência (por embalagem); <c>unitPrice</c> nulo remove e volta à hierarquia.</summary>
    [HttpPost("{id:int}/precos"), Authorize(Policy = Access.EditOperations)]
    public async Task<IActionResult> SavePrice([FromServices] ManualUnitPrices prices, int id, ManualPriceInput input, CancellationToken token)
    {
        if (prices.Validate(input) is string error) return Problem(statusCode: 400, title: error);
        var by = User.FindFirstValue(ClaimTypes.Name) ?? User.Identity?.Name ?? "";
        try { return await prices.SaveAsync(id, input, by, token) ? NoContent() : NotFound(); }
        catch (Microsoft.EntityFrameworkCore.DbUpdateException)
        { return Problem(statusCode: 409, title: "O valor foi alterado em outra sessão. Recarregue os dados."); }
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
