using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Fiora.Domain.Entities;
using Fiora.Services.Implementatios;
using Fiora.Services.Purchasing;

namespace Fiora.Api;

public sealed record PurchaseRoleInput(PurchaseStockRole? Role);
public sealed record StockNameInput(string? Name);

[ApiController, Route("api/estoque/configuracoes")]
public sealed class ProductSettingsController(StockProductSettings settings) : ControllerBase
{
    /// <summary>Linhas por pedido: a tela começa com 40 e pede mais com "Mostrar mais".</summary>
    public const int MaximumRows = 1000;

    [HttpGet("estoques"), Requires(Feature.CatalogView)]
    public async Task<StockSites> Sites(CancellationToken token) =>
        await settings.SitesAsync(this.Can(Feature.CatalogEdit), token);

    /// <summary>
    /// Papel do estoque no pedido de compras: 0 incluído (o saldo conta), 4 carrinho/maleta/kit e 5 outro (fora do saldo).
    /// Vazio deixa o estoque pendente. 1, 2 e 3 são os setores antigos: continuam legíveis, mas não podem ser gravados,
    /// porque o setor agora é marcado por produto, em Produtos vinculados.
    /// </summary>
    [HttpPost("estoques/{id:int}/pedido"), Requires(Feature.CatalogEdit)]
    public async Task<IActionResult> SavePurchaseRole(int id, PurchaseRoleInput input, CancellationToken token)
    {
        if (input.Role is PurchaseStockRole role && !Enum.IsDefined(role)) return Problem(statusCode: 400, title: "Papel de estoque inválido.");
        if (input.Role is PurchaseStockRole.Nutrition or PurchaseStockRole.Sterilization or PurchaseStockRole.Hemodialysis)
            return Problem(statusCode: 400, title: "Inclua o estoque no pedido e marque, em Produtos vinculados, os que o setor pede.");
        return await settings.SavePurchaseRoleAsync(id, input.Role, token) ? NoContent() : NotFound();
    }

    /// <summary>Nome do estoque nas telas do Fiora. De 1 a 120 caracteres, sem quebra de linha.</summary>
    [HttpPost("estoques/{id:int}/nome"), Requires(Feature.CatalogEdit)]
    public async Task<IActionResult> SaveStockName(int id, StockNameInput input, CancellationToken token)
    {
        var name = input.Name?.Trim() ?? "";
        if (name.Length is 0 or > 120 || name.Any(char.IsControl)) return Problem(statusCode: 400, title: "Informe um nome de até 120 caracteres.");
        return await settings.SaveNameAsync(id, name, token) ? NoContent() : NotFound();
    }

    /// <summary>
    /// Produtos vinculados ao estoque e, sem vínculo, os que têm saldo nele ou que a aba "Quem pede" mandava para o setor dele.
    /// <c>busca</c> filtra os vinculados; <c>limite</c> e <c>soltos</c> dizem quantas linhas de cada lista voltam.
    /// </summary>
    [HttpGet("estoques/{id:int}/produtos"), Requires(Feature.CatalogView)]
    public async Task<ActionResult<StockProducts>> StockProducts(int id, [FromQuery, StringLength(100)] string? busca = null,
        [FromQuery, Range(1, MaximumRows)] int limite = 40, [FromQuery, Range(1, MaximumRows)] int soltos = 40, CancellationToken token = default) =>
        await settings.StockProductsAsync(id, token, busca, limite, soltos) is { } products ? products : NotFound();

    /// <summary>Vincula ou desvincula o produto do estoque; <c>sectorOrder</c> marca o produto como pedido pelo setor do estoque.</summary>
    [HttpPost("estoques/{id:int}/produtos/{itemId:int}"), Requires(Feature.CatalogEdit)]
    public async Task<IActionResult> SaveStockProduct(int id, int itemId, StockProductInput input, CancellationToken token) =>
        (await settings.SaveStockProductAsync(id, itemId, input, token)) switch
        {
            StockProductResult.Saved => NoContent(),
            StockProductResult.IsDefault => Problem(statusCode: 422, title: "Este é o estoque padrão do produto. Troque o padrão em Produtos antes de desvincular."),
            StockProductResult.NotIncluded => Problem(statusCode: 422, title: "Inclua o estoque no pedido de compras antes de marcar produtos do setor."),
            StockProductResult.Inactive => Problem(statusCode: 400, title: "Este estoque está desativado."),
            _ => NotFound(),
        };

    /// <summary>Vincula de uma vez os produtos informados (até 5.000), como "Vincular todos" na tela do estoque.</summary>
    [HttpPost("estoques/{id:int}/produtos/vinculos"), Requires(Feature.CatalogEdit)]
    public async Task<IActionResult> LinkStockProducts(int id, StockLinksInput input, CancellationToken token)
    {
        if (input.ItemIds is not { Length: > 0 and <= 5000 } ids) return Problem(statusCode: 400, title: "Informe de 1 a 5.000 produtos para vincular.");
        var saved = await settings.LinkStockProductsAsync(id, ids, token);
        return saved.Result switch
        {
            StockProductResult.Saved => Ok(new { linked = saved.Linked }),
            StockProductResult.Inactive => Problem(statusCode: 400, title: "Este estoque está desativado."),
            _ => NotFound(),
        };
    }

    /// <summary>Carrinhos, maletas e kits: tipos confirmados, grupos sugeridos e lotes que vencem em 90 dias (P3b).</summary>
    [HttpGet("carrinhos"), Requires(Feature.AnalysisView, Feature.CatalogView)]
    public async Task<KitOverview> Kits([FromServices] KitService kits, CancellationToken token) =>
        await kits.ReadAsync(this.Can(Feature.CatalogEdit) && this.HasCompleteAccess(), token);

    /// <summary>A montagem de um carrinho junta produtos de vários setores: exige acesso completo.</summary>
    [HttpPost("carrinhos"), Requires(Feature.CatalogEdit), CompleteAccess(Unfiltered = true)]
    public Task<IActionResult> CreateKit([FromServices] KitService kits, KitTypeInput input, CancellationToken token) => SaveKit(kits, null, input, token);

    [HttpPost("carrinhos/{id:int}"), Requires(Feature.CatalogEdit), CompleteAccess(Unfiltered = true)]
    public Task<IActionResult> UpdateKit([FromServices] KitService kits, int id, KitTypeInput input, CancellationToken token) => SaveKit(kits, id, input, token);

    [HttpPost("carrinhos/{id:int}/exclusao"), Requires(Feature.CatalogEdit), CompleteAccess(Unfiltered = true)]
    public async Task<IActionResult> RemoveKit([FromServices] KitService kits, int id, CancellationToken token) =>
        await kits.RemoveAsync(id, token) ? NoContent() : NotFound();

    private async Task<IActionResult> SaveKit(KitService kits, int? id, KitTypeInput input, CancellationToken token)
    {
        var by = User.FindFirstValue(ClaimTypes.Name) ?? User.Identity?.Name ?? "";
        try { return await kits.SaveAsync(id, input, by, token) is int saved ? Ok(new { id = saved }) : NotFound(); }
        catch (InvalidOperationException ex) { return Problem(statusCode: 400, title: ex.Message); }
    }
}
