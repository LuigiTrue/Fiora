using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Fiora.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Fiora.Infrastructure.Identity;
using Fiora.Models.Analytics;
using Fiora.Services.Intelligence;
using Fiora.Services.Interfaces;

namespace Fiora.Api;

[ApiController, Route("api/inteligencia")]
public sealed class IntelligenceController : ControllerBase
{
    /// <summary>Atualidade das fontes e verificações de qualidade dos dados (S9).</summary>
    [HttpGet("saude-dados"), Requires(Feature.ImportsView)]
    public Task<DataHealthReport> DataHealth([FromServices] DataHealthService service, CancellationToken token) =>
        service.ReadAsync(token);

    /// <summary>Curva ABC, regularidade do consumo e criticidade XYZ por produto (S10). Competências no formato AAAA-MM-01.</summary>
    [HttpGet("abc-xyz"), Requires(Feature.AnalysisView, Feature.CriticalityView)]
    public Task<AbcXyzReport> AbcXyz([FromServices] AbcXyzService service, [FromQuery] DateOnly? de,
        [FromQuery] DateOnly? ate, CancellationToken token) =>
        service.ReadAsync(de, ate, this.Can(Feature.CriticalityEdit), token);

    /// <summary>Acurácia da previsão contra a regra da planilha, cobertura, giro, perda por validade e disponibilidade (Fase 5, P8).</summary>
    [HttpGet("acuracia"), Requires(Feature.AnalysisView)]
    public Task<Fiora.Services.Purchasing.AccuracyReport> Accuracy([FromServices] Fiora.Services.Purchasing.AccuracyService service, CancellationToken token) =>
        service.ReadAsync(token);

    [HttpGet("criticidade/{itemId:int}/historico"), Requires(Feature.CriticalityView), ProducesResponseType<CriticalityHistoryEntry[]>(200), ProducesResponseType(404)]
    public async Task<ActionResult<CriticalityHistoryEntry[]>> CriticalityHistory([FromServices] AbcXyzService service, int itemId,
        CancellationToken token) => await service.HistoryAsync(itemId, token) is { } history ? history : NotFound();

    /// <summary>Define ou retira a criticidade XYZ. A versão esperada evita sobrescrever outra decisão.</summary>
    [HttpPost("criticidade/{itemId:int}"), Requires(Feature.CriticalityEdit)]
    public async Task<ActionResult<ItemCriticalityDto>> SetCriticality([FromServices] IXyzCriticalityService service, int itemId,
        UpdateItemCriticalityDto input, CancellationToken token)
    {
        try { return await service.UpdateItemCriticalityAsync(itemId, input, token); }
        catch (UnauthorizedAccessException ex) { return Problem(statusCode: 403, title: ex.Message); }
        catch (ArgumentException ex) { return Problem(statusCode: 400, title: ex.Message); }
        catch (KeyNotFoundException ex) { return Problem(statusCode: 404, title: ex.Message); }
        catch (DbUpdateConcurrencyException)
        {
            return Problem(statusCode: 409, title: "A criticidade foi alterada por outro profissional. Recarregue os dados.");
        }
    }
}
