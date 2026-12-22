using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Fiora.Domain.Entities;
using Fiora.Services.Replenishment;

namespace Fiora.Api;

/// <summary>Tipos de produto (medicamento, soro, material) e espécies, usados pela reposição. Ver docs/reposicao.md.</summary>
[ApiController, Authorize(Policy = Access.ReadModules), Route("api/estoque/configuracoes/tipos")]
public sealed class ProductTypesController(ProductTypeService types, IAuthorizationService authorization) : ControllerBase
{
    /// <summary>
    /// Produtos ativos com o tipo em vigor: o gravado ou, sem ele, a sugestão do Fiora e de onde ela veio. Volta só o começo
    /// da lista pedida. Sem <c>situacao</c>, a lista é a dos produtos a confirmar ou, quando não há nenhum, a de todos.
    /// <c>catalogo</c> inclui os produtos fora do 997, 998 e 1059.
    /// </summary>
    [HttpGet]
    public async Task<ProductTypePage> Read([FromQuery] ProductTypeView? situacao = null, [FromQuery] bool catalogo = false,
        [FromQuery, StringLength(100)] string? busca = null, [FromQuery, Range(1, ProductSettingsController.MaximumRows)] int limite = 40,
        CancellationToken token = default) =>
        (await types.ReadAsync((await authorization.AuthorizeAsync(User, Access.EditOperations)).Succeeded, token))
            .Page(situacao, catalogo, busca, limite);

    /// <summary>
    /// Grava tipo e espécie do produto. Tipo vazio apaga o gravado e volta à sugestão. Espécie exige tipo e não vale para
    /// material.
    /// </summary>
    [HttpPost("{itemId:int}"), Authorize(Policy = Access.EditOperations)]
    public async Task<IActionResult> Save(int itemId, ProductTypeInput input, CancellationToken token)
    {
        if (input.Kind is ProductKind kind && !Enum.IsDefined(kind) || input.Species is ProductSpecies species && !Enum.IsDefined(species))
            return Problem(statusCode: 400, title: "Tipo ou espécie inválido.");
        if (input.Species != null && input.Kind is null or ProductKind.Material)
            return Problem(statusCode: 400, title: "A espécie vale só para medicamentos e soros.");
        return await types.SaveAsync(itemId, input, Actor, token) ? NoContent() : NotFound();
    }

    /// <summary>Grava a sugestão dos produtos informados (até 5.000) que ainda não têm tipo gravado. Devolve quantos gravou.</summary>
    [HttpPost("confirmacao"), Authorize(Policy = Access.EditOperations)]
    public async Task<IActionResult> Confirm(ProductTypeConfirmation input, CancellationToken token)
    {
        if (input.ItemIds is not { Length: > 0 and <= 5000 } ids) return Problem(statusCode: 400, title: "Informe de 1 a 5.000 produtos para confirmar.");
        return Ok(new { confirmed = await types.ConfirmAsync(ids, Actor, token) });
    }

    private string Actor => User.FindFirstValue(ClaimTypes.Name) ?? User.Identity?.Name ?? "";
}
