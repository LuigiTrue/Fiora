using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Fiora.Domain.Entities;
using Fiora.Services.Intelligence;

namespace Fiora.Api;

/// <summary>Painel de BI do Início: críticos, ruptura em 3 meses, baixo giro e transferências, tudo por mestre de família.</summary>
[ApiController, Route("api/inicio")]
public sealed class DashboardController(HomeDashboardService service, AreaIndicatorsService areas) : ControllerBase
{
    /// <summary>Painel completo calculado no servidor, com as regras e a atualidade das fontes. Regras em docs/dashboard-bi.md.</summary>
    [HttpGet("painel"), Requires(Feature.OverviewView, Feature.AnalysisView)]
    public Task<HomePanel> Read(CancellationToken token) => service.ReadAsync(token);

    /// <summary>SCs em aberto, notas com pendência e faltas da reposição. Cada área só vem para quem pode consultá-la.</summary>
    [HttpGet("areas"), Requires(Feature.OverviewView)]
    public Task<AreaIndicators> Areas(CancellationToken token) =>
        areas.ReadAsync(this.Can(Feature.SolicitationsView), this.Can(Feature.InvoicesView), this.Can(Feature.ReplenishmentView), token);
}
