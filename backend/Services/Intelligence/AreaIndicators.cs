using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Services.Import;
using Fiora.Services.Purchasing;
using Fiora.Services.Replenishment;
using Fiora.Services.Tracking;

namespace Fiora.Services.Intelligence;

// Indicadores das outras áreas na Visão geral (docs/dashboard-bi.md). Cada número repete a regra da tela que ele abre.

/// <summary>SCs abertas (últimos 3 meses, com saldo a receber). <c>Late</c> e <c>WithoutTerm</c> contam itens, como a tela de entregas.</summary>
public sealed record PurchaseArea([property: Required] int Open, [property: Required] int Items, [property: Required] int Late,
    [property: Required] int WithoutTerm);

/// <summary>Notas na lista de origem do Trello e quantas têm pendência. <c>ReadAt</c>: última leitura do quadro.</summary>
public sealed record InvoiceArea([property: Required] int Listed, [property: Required] int Pending, DateTimeOffset? ReadAt);

/// <summary>Produtos críticos ou sem saldo num destino da reposição.</summary>
public sealed record SiteShortage([property: Required] string Site, [property: Required] int Products);

/// <summary><c>Invoices</c> fica vazio para o perfil que não abre o acompanhamento de notas.</summary>
public sealed record AreaIndicators([property: Required] DateOnly Today, [property: Required] PurchaseArea Purchases, InvoiceArea? Invoices,
    [property: Required] SiteShortage[] Replenishment);

public sealed class AreaIndicatorsService(IDbContextFactory<AppDbContext> factory, TimeProvider clock, TrackingDashboard tracking,
    ReplenishmentPlanService replenishment)
{
    public async Task<AreaIndicators> ReadAsync(bool withInvoices, CancellationToken token)
    {
        var today = ReportCalendar.Today(clock);
        await using var db = await factory.CreateDbContextAsync(token);
        var open = await OpenSolicitations.ReadAsync(db, today, token);
        var levels = await replenishment.LevelsAsync(token);
        return new(today, Purchases(open, today), withInvoices ? await InvoicesAsync(token) : null,
            levels.Select(s => new SiteShortage(s.Site, s.Kinds.Sum(k => k.Empty + k.Critical))).ToArray());
    }

    public static PurchaseArea Purchases(IReadOnlyList<OpenSolicitationLine> open, DateOnly today) =>
        new(open.Select(l => l.SolicitationId).Distinct().Count(), open.Count, open.Count(l => l.Late(today)), open.Count(l => l.Expected == null));

    private async Task<InvoiceArea> InvoicesAsync(CancellationToken token)
    {
        var panel = await tracking.Query(new(), token);
        int Read(string metric) => (int)panel.Metrics.Single(m => m.Id == metric).Value;
        return new(Read("all"), Read("open"), panel.Success);
    }
}
