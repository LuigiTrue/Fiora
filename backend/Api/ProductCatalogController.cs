using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Fiora.Domain.Entities;
using Fiora.Infrastructure.Identity;
using Fiora.Models.Analytics;
using Fiora.Services.Replenishment;

namespace Fiora.Api;

/// <summary>Produtos, tipos, espécies e grupos em Configurações. Ver docs/api.md e docs/reposicao.md.</summary>
[ApiController, Authorize(Policy = Access.ReadModules), Route("api/estoque/configuracoes")]
public sealed class ProductCatalogController(ProductCatalogService catalog, IAuthorizationService authorization) : ControllerBase
{
    /// <summary>Tipos, espécies e grupos com o uso de cada um, e as contagens do catálogo.</summary>
    [HttpGet("classificacao")]
    public async Task<CatalogTerms> Terms(CancellationToken token) =>
        await catalog.TermsAsync((await authorization.AuthorizeAsync(User, Access.EditOperations)).Succeeded, CanEditCriticality, token);

    /// <summary>
    /// Começo da lista de produtos que atende aos filtros, em ordem de nome, com o total e os códigos de todos. <c>tipo</c> e
    /// <c>especie</c> recebem ids; <c>semEspecie</c> e <c>semCriticidade</c>, os produtos sem essa informação. <c>estoque</c>
    /// recebe o código do estoque vinculado ou <c>reposicao</c> (997, 998 e 1059).
    /// </summary>
    [HttpGet("produtos")]
    public Task<CatalogPage> Products([FromQuery, StringLength(100)] string? busca = null, [FromQuery] int? tipo = null,
        [FromQuery, MaxLength(100)] int[]? especie = null, [FromQuery] bool semEspecie = false, [FromQuery] XyzCriticality? criticidade = null,
        [FromQuery] bool semCriticidade = false, [FromQuery] RestockMode? reposicao = null, [FromQuery, StringLength(50)] string? estoque = null,
        [FromQuery] ProductSituation? situacao = null, [FromQuery, Range(1, ProductSettingsController.MaximumRows)] int limite = 40,
        CancellationToken token = default) =>
        catalog.PageAsync(new(busca, tipo, especie, semEspecie, criticidade, semCriticidade, reposicao, estoque, situacao), limite, token);

    /// <summary>Produto pelo código exato, com zeros à esquerda.</summary>
    [HttpGet("produtos/{codigo}")]
    public async Task<ActionResult<CatalogProductDetail>> Product(string codigo, CancellationToken token) =>
        await catalog.ProductAsync(codigo, token) is { } product ? product : NotFound();

    /// <summary>
    /// Grava o cadastro do produto de uma vez: estoques, mínimo, unidade, tipo, espécies, forma de reposição e, para Farmácia ou
    /// Administração, a criticidade. As versões lidas voltam aqui: se outra pessoa gravou no meio, responde 409 e nada muda.
    /// </summary>
    [HttpPost("produtos/{itemId:int}"), Authorize(Policy = Access.EditOperations)]
    public Task<IActionResult> Save(int itemId, CatalogProductInput input, CancellationToken token)
    {
        if (input.Criticality != null && !CanEditCriticality)
            return Task.FromResult<IActionResult>(Problem(statusCode: 403, title: "A criticidade é definida pela Farmácia ou pela Administração."));
        return Run(async () => { await catalog.SaveAsync(itemId, input, Actor, User.FindFirstValue(ClaimTypes.NameIdentifier), token); return NoContent(); });
    }

    /// <summary>Efeito da mudança em lote, sem gravar: quantos mudam, quantos já estão assim e quantos ficam de fora.</summary>
    [HttpPost("produtos/lote/previa"), Authorize(Policy = Access.EditOperations)]
    [ProducesResponseType<BulkResult>(200)]
    public Task<IActionResult> Preview(BulkInput input, CancellationToken token) =>
        Run(async () => Ok(await catalog.BulkAsync(input, false, Actor, token)));

    /// <summary>Grava a mudança em até 20.000 produtos e devolve o que é preciso para desfazer.</summary>
    [HttpPost("produtos/lote"), Authorize(Policy = Access.EditOperations)]
    [ProducesResponseType<BulkResult>(200)]
    public Task<IActionResult> Bulk(BulkInput input, CancellationToken token) =>
        Run(async () => Ok(await catalog.BulkAsync(input, true, Actor, token)));

    /// <summary>Desfaz a mudança em lote nos produtos que ninguém alterou depois.</summary>
    [HttpPost("produtos/lote/desfazer"), Authorize(Policy = Access.EditOperations)]
    [ProducesResponseType<BulkUndone>(200)]
    public Task<IActionResult> Undo(BulkUndo input, CancellationToken token) =>
        Run(async () => Ok(await catalog.UndoAsync(input, Actor, token)));

    [HttpPost("tipos"), Authorize(Policy = Access.EditOperations)]
    [ProducesResponseType<SavedTerm>(200)]
    public Task<IActionResult> CreateType(TypeInput input, CancellationToken token) => Term(() => catalog.SaveTypeAsync(null, input, Actor, token));

    /// <summary>Altera o tipo. Trocar quem abastece vale também para os produtos que já o têm.</summary>
    [HttpPost("tipos/{id:int}"), Authorize(Policy = Access.EditOperations)]
    [ProducesResponseType<SavedTerm>(200)]
    public Task<IActionResult> UpdateType(int id, TypeInput input, CancellationToken token) => Term(() => catalog.SaveTypeAsync(id, input, Actor, token));

    /// <summary>Exclui o tipo que nenhum produto usa.</summary>
    [HttpPost("tipos/{id:int}/exclusao"), Authorize(Policy = Access.EditOperations)]
    public Task<IActionResult> RemoveType(int id, CancellationToken token) => Run(async () => { await catalog.RemoveTypeAsync(id, token); return NoContent(); });

    [HttpPost("especies"), Authorize(Policy = Access.EditOperations)]
    [ProducesResponseType<SavedTerm>(200)]
    public Task<IActionResult> CreateSpecies(SpeciesInput input, CancellationToken token) => Term(() => catalog.SaveSpeciesAsync(null, input, Actor, token));

    [HttpPost("especies/{id:int}"), Authorize(Policy = Access.EditOperations)]
    [ProducesResponseType<SavedTerm>(200)]
    public Task<IActionResult> UpdateSpecies(int id, SpeciesInput input, CancellationToken token) => Term(() => catalog.SaveSpeciesAsync(id, input, Actor, token));

    /// <summary>Exclui a espécie que nenhum produto usa.</summary>
    [HttpPost("especies/{id:int}/exclusao"), Authorize(Policy = Access.EditOperations)]
    public Task<IActionResult> RemoveSpecies(int id, CancellationToken token) => Run(async () => { await catalog.RemoveSpeciesAsync(id, token); return NoContent(); });

    [HttpPost("grupos"), Authorize(Policy = Access.EditOperations)]
    [ProducesResponseType<SavedTerm>(200)]
    public Task<IActionResult> CreateGroup(GroupInput input, CancellationToken token) => Term(() => catalog.SaveGroupAsync(null, input, Actor, token));

    [HttpPost("grupos/{id:int}"), Authorize(Policy = Access.EditOperations)]
    [ProducesResponseType<SavedTerm>(200)]
    public Task<IActionResult> UpdateGroup(int id, GroupInput input, CancellationToken token) => Term(() => catalog.SaveGroupAsync(id, input, Actor, token));

    /// <summary>Exclui o grupo sem espécies.</summary>
    [HttpPost("grupos/{id:int}/exclusao"), Authorize(Policy = Access.EditOperations)]
    public Task<IActionResult> RemoveGroup(int id, CancellationToken token) => Run(async () => { await catalog.RemoveGroupAsync(id, token); return NoContent(); });

    /// <summary>Grava a ordem dos grupos. A lista traz todos eles.</summary>
    [HttpPost("grupos/ordem"), Authorize(Policy = Access.EditOperations)]
    public Task<IActionResult> OrderGroups(GroupOrderInput input, CancellationToken token) =>
        Run(async () => { await catalog.OrderGroupsAsync(input.Ids ?? [], Actor, token); return NoContent(); });

    private bool CanEditCriticality => User.IsInRole(AuthRoles.Farmacia) || User.IsInRole(AuthRoles.Admin);
    private string Actor => User.FindFirstValue(ClaimTypes.Name) ?? User.Identity?.Name ?? "";
    private Task<IActionResult> Term(Func<Task<int>> work) => Run(async () => Ok(new SavedTerm(await work())));

    private async Task<IActionResult> Run(Func<Task<IActionResult>> work)
    {
        try { return await work(); }
        catch (CatalogRefused ex) { return Problem(statusCode: ex.Status, title: ex.Message); }
    }
}

/// <summary>Id do tipo, da espécie ou do grupo gravado.</summary>
public sealed record SavedTerm(int Id);
