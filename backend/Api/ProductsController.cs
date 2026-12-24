using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Fiora.Domain.Entities;
using Fiora.Services.Intelligence;

namespace Fiora.Api;

/// <summary>Ficha do produto: busca e leitura agregada por mestre de família (docs/ficha-produto.md).</summary>
[ApiController, Route("api/estoque/produtos")]
public sealed class ProductsController(ProductSheetService service) : ControllerBase
{
    /// <summary>Até 12 produtos pelo código (com os zeros iniciais) ou pelas palavras do nome, sem acento.</summary>
    [HttpGet, Requires(Feature.StockView, Feature.InvoicesEdit, Feature.CatalogView)]
    public Task<IReadOnlyList<ProductHit>> Search([FromQuery, StringLength(100)] string busca = "", CancellationToken token = default) =>
        service.SearchAsync(busca ?? "", token);

    /// <summary>
    /// Ficha do mestre da família do código. Código de filho devolve a ficha do mestre com o filho em <c>highlight</c>.
    /// <c>editable</c> diz se o usuário pode confirmar, recusar e desfazer vínculos.
    /// </summary>
    [HttpGet("{codigo}"), Requires(Feature.StockView)]
    public async Task<ActionResult<ProductSheet>> Read([StringLength(50)] string codigo, CancellationToken token)
    {
        if (await service.ReadAsync(codigo, token) is not { } sheet) return Problem(statusCode: 404, title: "Produto não encontrado.");
        return sheet with { Editable = this.Can(Feature.StockEdit) };
    }
}
