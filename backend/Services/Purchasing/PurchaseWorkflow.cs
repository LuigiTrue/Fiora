using System.Text.Json;
using Fiora.Domain.Entities;
using Fiora.Models.Purchasing;
using Fiora.Services.Import;
using Fiora.Services.Interfaces;

namespace Fiora.Services.Purchasing;

public sealed class PurchaseWorkflow(IPurchaseRequestService requests, TimeProvider clock)
{
    public PurchaseRequest NewDraft(string actor) => new() { Id = Guid.NewGuid(), Owner = actor, Reference = ReportCalendar.Today(clock) };

    public async Task<RequestView> CreateAndGenerateAsync(PurchaseRequest draft)
    {
        await requests.CreateAsync(draft, Sections.Current.Select(_ => new Coverage()).ToArray());
        return await GenerateAllAsync(await requests.OpenAsync(draft.Id));
    }

    public async Task<RequestView> GenerateAllAsync(RequestView view)
    {
        // Percorre as etapas do próprio pedido: os pedidos anteriores a 14/12/2026 ainda têm a etapa CME.
        foreach (var section in view.Header.Stages.Select(s => s.Section).Order().ToArray())
        {
            var stage = view.Header.Stages.Single(s => s.Section == section);
            var policy = JsonSerializer.Deserialize<Coverage>(stage.Policy)!;
            await requests.GenerateAsync(view.Header.Id, view.Header.Version, section, policy);
            view = await requests.OpenAsync(view.Header.Id);
        }
        return view;
    }

    public static IEnumerable<PurchaseLine> Pending(RequestView view) =>
        view.Lines.Where(l => l.Suggested == null && view.Header.Stages.Any(s => s.Section == l.Section && s.Generated.HasValue));

    public static string Status(PurchaseLine line) => line.Recheck ? "Ajuste requer conferência" :
        line.Reason != null ? (line.Approved == 0 ? "Excluído" : "Ajustado") :
        line.Suggested == null ? "Conferência pendente" : line.Shortage.HasValue ? "Risco de ruptura" :
        line.Suggested > 0 ? "Compra sugerida" : "Sem necessidade";

    public static (decimal? Amount, int Unpriced) Total(IEnumerable<PurchaseLine> lines, IReadOnlyDictionary<int, decimal?> edits)
    {
        var selected = lines.Select(l => (Quantity: edits.GetValueOrDefault(l.ItemId, l.Approved), l.Price))
            .Where(l => l.Quantity > 0).ToList();
        var missing = selected.Count(l => !l.Price.HasValue);
        return (missing > 0 && missing == selected.Count ? null : selected.Sum(l => (l.Quantity * l.Price).GetValueOrDefault()), missing);
    }

    public static PurchaseMonthConsumption[] AnnualConsumption(int itemId, PurchaseCalculation calculation)
    {
        var reference = calculation.Reference;
        var history = calculation.History.Where(d => d.Date.Year == reference.Year && d.Date <= reference).ToLookup(d => d.Date.Month);
        return Enumerable.Range(1, 12).Select(m => new PurchaseMonthConsumption(itemId, new(reference.Year, m, 1),
            history[m].Count(), history[m].Sum(d => d.Quantity))).ToArray();
    }
}
