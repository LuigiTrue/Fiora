using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Models.Purchasing;

namespace Fiora.Services.Purchasing;

/// <summary>Situação da chegada de um item aprovado.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ArrivalStatus>))]
public enum ArrivalStatus { SemOc, Aguardando, Parcial, Atrasado, Recebido }

public sealed record ArrivalRequest(Guid Id, string Description, DateOnly Reference, int Items);
/// <summary>Produto registrado no card da NF (aba Registro de Produtos).</summary>
public sealed record ArrivalEntry(int ItemId, string Code, string Name, string Unit, DateOnly ReceivedOn, decimal Quantity, string Invoice,
    string Supplier, string? Order);
public sealed record ArrivalLine(int ItemId, string Code, string Name, string Unit, int Section, string Stage, decimal Approved, decimal? Price,
    decimal Ordered, decimal Received, decimal Missing, ArrivalStatus Status, DateOnly? PromisedOn, int DaysLate, DateOnly? LastArrival,
    string[] Orders, string[] Suppliers);
public sealed record ArrivalStage(int Section, string Name, int Items, int Received, int Partial, int Late, int Waiting, int WithoutOrder);
public sealed record ArrivalSupplier(string Supplier, int Orders, int Delivered, int Late, int Open, DateOnly? LastArrival);
public sealed record ArrivalOverview(DateOnly Today, ArrivalRequest[] Requests, ArrivalRequest? Selected, ArrivalLine[] Lines,
    ArrivalStage[] Stages, ArrivalSupplier[] Suppliers, ArrivalEntry[] Recent, ArrivalEntry[] Loose, decimal ApprovedValue,
    decimal ReceivedValue, bool PartialValue);

/// <summary>
/// Acompanhamento da chegada dos produtos de um pedido aprovado. Pedido: quantidade aprovada; OC: as registradas no Fiora
/// para o pedido e o produto; chegada: os produtos que as NFs registraram contra essas OCs (número e produto).
/// Diferente da aba Ordens de compra, que concilia a entrega com as entradas importadas do Soul MV.
/// </summary>
public sealed class ArrivalTracking(IDbContextFactory<AppDbContext> factory, TimeProvider clock)
{
    /// <summary>Pedidos aprovados mostrados no acompanhamento.</summary>
    public const int Days = 365;
    /// <summary>Chegadas mais recentes do pedido.</summary>
    public const int RecentRows = 12;
    private static readonly TimeZoneInfo Brasilia = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
    private DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), Brasilia).DateTime);

    public async Task<ArrivalOverview> ReadAsync(Guid? requestId, CancellationToken token)
    {
        await using var db = await factory.CreateDbContextAsync(token);
        var today = Today;
        var since = today.AddDays(-Days);
        var requests = (await db.Set<PurchaseRequest>().AsNoTracking().Where(r => r.Complete && r.Reference >= since)
                .OrderByDescending(r => r.Reference).ThenByDescending(r => r.Created)
                .Select(r => new { r.Id, r.Description, r.Reference, Items = db.Set<PurchaseLine>().Count(l => l.RequestId == r.Id && l.Approved > 0) })
                .ToListAsync(token))
            .Select(r => new ArrivalRequest(r.Id, r.Description, r.Reference, r.Items)).ToArray();
        var selected = requestId is Guid id ? requests.FirstOrDefault(r => r.Id == id) : requests.FirstOrDefault();
        if (selected is null) return new(today, requests, null, [], [], [], [], [], 0, 0, false);

        var lines = await db.Set<PurchaseLine>().AsNoTracking().Where(l => l.RequestId == selected.Id && l.Approved > 0).ToListAsync(token);
        var items = lines.Select(l => l.ItemId).ToArray();
        var orders = await db.Set<PurchaseOrder>().AsNoTracking()
            .Where(o => o.RequestId == selected.Id && o.CancelledAt == null && items.Contains(o.ItemId)).ToListAsync(token);
        // Toda OC registrada dos produtos, de qualquer pedido: a chegada ligada a uma delas não fica "sem OC".
        var registered = (await db.Set<PurchaseOrder>().AsNoTracking().Where(o => o.CancelledAt == null && items.Contains(o.ItemId))
            .Select(o => new { o.Number, o.ItemId }).ToListAsync(token)).Select(o => (o.Number, o.ItemId)).ToHashSet();
        var entries = (await (from p in db.Set<InvoiceProduct>().AsNoTracking()
                              join n in db.Danfes on p.DanfeId equals n.Id
                              join i in db.Items on p.ItemId equals i.Id
                              where items.Contains(p.ItemId)
                              select new { p.Id, p.ItemId, i.Code, i.Name, i.Unit, p.ReceivedOn, p.Quantity, n.DanfeNumber, Supplier = n.Supplier.Name, p.OrderNumber })
                .ToListAsync(token))
            .Select(e => (e.Id, Entry: new ArrivalEntry(e.ItemId, e.Code, e.Name, e.Unit, e.ReceivedOn, e.Quantity, e.DanfeNumber, e.Supplier, e.OrderNumber)))
            .ToList();
        var ours = orders.Select(o => (o.Number, o.ItemId)).ToHashSet();
        var linked = entries.Where(e => e.Entry.Order is string n && ours.Contains((n, e.Entry.ItemId))).ToList();
        var received = linked.GroupBy(e => (e.Entry.Order!, e.Entry.ItemId)).ToDictionary(g => g.Key, g => g.Sum(e => e.Entry.Quantity));

        var views = lines.Select(l =>
        {
            var own = orders.Where(o => o.ItemId == l.ItemId).ToList();
            var ordered = own.Sum(o => o.Quantity);
            var got = own.Sum(o => received.GetValueOrDefault((o.Number, o.ItemId)));
            var open = own.Where(o => received.GetValueOrDefault((o.Number, o.ItemId)) < o.Quantity).ToList();
            var late = open.Where(o => o.PromisedOn < today).ToList();
            var status = own.Count == 0 ? ArrivalStatus.SemOc
                : got >= ordered ? ArrivalStatus.Recebido
                : late.Count > 0 ? ArrivalStatus.Atrasado
                : got > 0 ? ArrivalStatus.Parcial
                : ArrivalStatus.Aguardando;
            var arrivals = linked.Where(e => e.Entry.ItemId == l.ItemId).Select(e => e.Entry.ReceivedOn).ToList();
            return new ArrivalLine(l.ItemId, l.Code, l.Name, l.Unit, l.Section, Sections.StageName(l.Section), l.Approved!.Value, l.Price, ordered,
                got, Math.Max(0, ordered - got), status, open.Count > 0 ? open.Min(o => o.PromisedOn) : null,
                late.Count > 0 ? late.Max(o => today.DayNumber - o.PromisedOn.DayNumber) : 0, arrivals.Count > 0 ? arrivals.Max() : null,
                own.Select(o => o.Number).Distinct().Order().ToArray(), own.Select(o => o.Supplier).Distinct().Order().ToArray());
        }).OrderByDescending(v => v.Status == ArrivalStatus.Atrasado).ThenByDescending(v => v.DaysLate)
            .ThenBy(v => v.Status switch { ArrivalStatus.SemOc => 0, ArrivalStatus.Parcial => 1, ArrivalStatus.Aguardando => 2, _ => 3 })
            .ThenBy(v => v.PromisedOn ?? DateOnly.MaxValue).ThenBy(v => v.Name).ToArray();

        var stages = views.GroupBy(v => v.Section).OrderBy(g => g.Key < 0 ? 100 - g.Key : g.Key)
            .Select(g => new ArrivalStage(g.Key, Sections.StageName(g.Key), g.Count(), g.Count(v => v.Status == ArrivalStatus.Recebido),
                g.Count(v => v.Status == ArrivalStatus.Parcial), g.Count(v => v.Status == ArrivalStatus.Atrasado),
                g.Count(v => v.Status == ArrivalStatus.Aguardando), g.Count(v => v.Status == ArrivalStatus.SemOc))).ToArray();

        var suppliers = orders.GroupBy(o => o.Supplier.Trim().ToUpperInvariant()).Select(g =>
        {
            var done = g.Count(o => received.GetValueOrDefault((o.Number, o.ItemId)) >= o.Quantity);
            var late = g.Count(o => received.GetValueOrDefault((o.Number, o.ItemId)) < o.Quantity && o.PromisedOn < today);
            var numbers = g.Select(o => (o.Number, o.ItemId)).ToHashSet();
            var last = linked.Where(e => numbers.Contains((e.Entry.Order!, e.Entry.ItemId))).Select(e => (DateOnly?)e.Entry.ReceivedOn).Max();
            return new ArrivalSupplier(g.First().Supplier.Trim(), g.Count(), done, late, g.Count() - done, last);
        }).OrderByDescending(s => s.Late).ThenByDescending(s => s.Open).ThenBy(s => s.Supplier).ToArray();

        var recent = linked.OrderByDescending(e => e.Entry.ReceivedOn).ThenByDescending(e => e.Id).Take(RecentRows).Select(e => e.Entry).ToArray();
        // Chegou depois da referência do pedido e não se liga a nenhuma OC registrada: pode ser deste pedido, mas falta a OC no registro.
        var loose = entries.Where(e => e.Entry.ReceivedOn >= selected.Reference && (e.Entry.Order is not string n || !registered.Contains((n, e.Entry.ItemId))))
            .OrderByDescending(e => e.Entry.ReceivedOn).ThenByDescending(e => e.Id).Select(e => e.Entry).ToArray();

        var priced = views.Where(v => v.Price != null).ToList();
        return new(today, requests, selected, views, stages, suppliers, recent, loose,
            priced.Sum(v => v.Approved * v.Price!.Value), priced.Sum(v => Math.Min(v.Received, v.Approved) * v.Price!.Value), priced.Count < views.Length);
    }
}
