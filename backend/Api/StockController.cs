using Fiora.Services.Implementatios;
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Fiora.Models.Analytics;
using Fiora.Services.Import;
using Fiora.Services.Interfaces;

namespace Fiora.Api;

[ApiController, Authorize(Policy = Access.ReadModules), Route("api/estoque")]
public sealed class StockController : ControllerBase
{
    [HttpGet("indicadores")]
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
    /// Itens em estoque: um produto por família, com busca e filtros combináveis (docs/itens-em-estoque.md). Só leitura.
    /// </summary>
    [HttpGet("itens")]
    public Task<Fiora.Services.Intelligence.StockItemsPage> Items([FromServices] Fiora.Services.Intelligence.StockItemsService service,
        [FromQuery] Fiora.Services.Intelligence.StockItemsFilter filter, CancellationToken token) => service.ReadAsync(filter, token);

    [HttpGet("consumo")]
    public Task<ConsumptionOverview> Consumption([FromServices] IStockConsumptionQueryService query,
        [FromServices] TimeProvider clock, CancellationToken token, [FromQuery, StringLength(255)] string busca = "",
        [FromQuery, EnumDataType(typeof(ConsumptionRowFilter))] ConsumptionRowFilter filtro = ConsumptionRowFilter.All,
        [FromQuery, Range(1, int.MaxValue)] int pagina = 1) =>
        query.GetOverviewAsync(ReportCalendar.Today(clock), busca, filtro, pagina, token);
}
