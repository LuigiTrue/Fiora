using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Fiora.Services.Intelligence;

namespace Fiora.Api;

/// <summary>Painel de BI do Início: críticos, ruptura em 6 meses, baixo giro e transferências, tudo por mestre de família.</summary>
[ApiController, Authorize(Policy = Access.ReadModules), Route("api/inicio")]
public sealed class DashboardController(HomeDashboardService service) : ControllerBase
{
    /// <summary>Painel completo calculado no servidor, com as regras e a atualidade das fontes. Regras em docs/dashboard-bi.md.</summary>
    [HttpGet("painel")]
    public Task<HomePanel> Read(CancellationToken token) => service.ReadAsync(token);
}
