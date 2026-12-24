using Fiora.Services.Implementatios;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Services.Import;

namespace Fiora.Api;

[ApiController, Route("api/estoque")]
public sealed class StockController : ControllerBase
{
    [HttpGet("indicadores"), Requires(Feature.AnalysisView, Feature.PurchasingView)]
    public async Task<ActionResult<StockIndicators>> Indicators([FromServices] StockDashboard dashboard,
        [FromServices] TimeProvider clock, CancellationToken token, [FromQuery] DateOnly? mes = null)
    {
        var today = ReportCalendar.Today(clock);
        var current = new DateOnly(today.Year, today.Month, 1);
        var month = mes ?? current.AddMonths(-1);
        if (month.Day != 1 || month.Year < 1900 || month > current)
            return BadRequest("Informe uma competência válida, até o mês atual.");
        return await dashboard.ReadAsync(month, token);
    }

    /// <summary>
    /// Tipo e espécies em vigor de cada produto que o usuário vê, para o filtro geral das tabelas. Traz só os tipos, as espécies
    /// e os grupos em uso por esses produtos. Só leitura.
    /// </summary>
    [HttpGet("classificacao")]
    [Requires(Feature.OverviewView, Feature.StockView, Feature.AnalysisView, Feature.CriticalityView, Feature.ReplenishmentView, Feature.CountsView,
        Feature.PurchasingView, Feature.SolicitationsView, Feature.ImportsView)]
    public async Task<Fiora.Services.Replenishment.ProductClasses> Classes([FromServices] IDbContextFactory<AppDbContext> factory, CancellationToken token)
    {
        await using var db = await factory.CreateDbContextAsync(token);
        return await Fiora.Services.Replenishment.ProductClasses.LoadAsync(db, token);
    }

    /// <summary>
    /// Itens em estoque: um produto por família, com busca e filtros combináveis (docs/itens-em-estoque.md). Só leitura.
    /// </summary>
    [HttpGet("itens"), Requires(Feature.StockView)]
    public Task<Fiora.Services.Intelligence.StockItemsPage> Items([FromServices] Fiora.Services.Intelligence.StockItemsService service,
        [FromQuery] Fiora.Services.Intelligence.StockItemsFilter filter, CancellationToken token) => service.ReadAsync(filter, token);
}
