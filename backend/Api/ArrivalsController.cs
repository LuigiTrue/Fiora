using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Fiora.Services.Purchasing;

namespace Fiora.Api;

/// <summary>Acompanhamento da chegada dos produtos dos pedidos aprovados, pelo Registro de Produtos das NFs.</summary>
[ApiController, Authorize(Policy = Access.ReadModules), Route("api/compras/acompanhamento")]
public sealed class ArrivalsController(ArrivalTracking arrivals) : ControllerBase
{
    /// <summary>Sem <paramref name="pedido"/>, abre o pedido aprovado mais recente.</summary>
    [HttpGet]
    public Task<ArrivalOverview> Read([FromQuery] Guid? pedido, CancellationToken token) => arrivals.ReadAsync(pedido, token);
}
