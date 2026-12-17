using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Models.Purchasing;

namespace Fiora.Services.Purchasing;

public sealed record OrderView(int Id, string Number, int ItemId, string Code, string Name, string Unit, string Supplier, decimal Quantity,
    decimal Received, DateOnly IssuedOn, DateOnly PromisedOn, DateOnly? CompletedOn, string Status, int? LeadDays, bool? OnTime, int DaysLate,
    bool Emergency, string? EmergencyReason, string? Note, Guid? RequestId, string? Request, bool Cancelled, Delivery[] Deliveries);
public sealed record ApprovedWithoutOrder(Guid RequestId, string Request, DateOnly Reference, int ItemId, string Code, string Name, string Unit, decimal Approved);
public sealed record OrdersOverview(DateOnly Today, OrderView[] Orders, SupplierLead[] Suppliers, ApprovedWithoutOrder[] Pending, string[] Reasons, bool Editable);
public sealed record OrderInput(string? Number, string? Code, Guid? RequestId, string? Supplier, decimal Quantity, DateOnly IssuedOn,
    DateOnly PromisedOn, bool Emergency, string? EmergencyReason, string? Note);
/// <summary>OC aberta para o trânsito do pedido seguinte e desvio do prazo do fornecedor (σ_L).</summary>
public sealed record OpenOrder(string Number, decimal Quantity, decimal Received, DateOnly PromisedOn, string Supplier);

/// <summary>Fase 5, P7: OCs do Soul MV, entregas conciliadas com as entradas e prazo real por fornecedor.</summary>
public sealed class PurchaseOrderService(IDbContextFactory<AppDbContext> factory, TimeProvider clock)
{
    /// <summary>Lista fechada de motivos do pedido emergencial (Fase 4, próximos passos).</summary>
    public static readonly string[] Reasons = ["Ruptura ou risco imediato", "Consumo acima do previsto", "Atraso de fornecedor",
        "Fechamento contábil", "Precaução logística", "Item novo ou não padronizado", "Outro motivo"];
    /// <summary>Janela das OCs mostradas e usadas no prazo por fornecedor.</summary>
    public const int Days = 365;
    private static readonly TimeZoneInfo Brasilia = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
    private DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), Brasilia).DateTime);

    private static async Task<(List<PurchaseOrder> Orders, Dictionary<int, OrderProgress> Progress)> LoadAsync(AppDbContext db, DateOnly today,
        int[]? items = null)
    {
        var since = today.AddDays(-Days);
        var orders = await db.Set<PurchaseOrder>().AsNoTracking()
            .Where(o => o.CancelledAt == null && (o.IssuedOn >= since || o.PromisedOn >= since) && (items == null || items.Contains(o.ItemId)))
            .ToListAsync();
        if (orders.Count == 0) return (orders, []);
        var ids = orders.Select(o => o.ItemId).Distinct().ToArray();
        var first = orders.Min(o => o.IssuedOn);
        var entries = await db.StockEntries.AsNoTracking().Where(e => e.DocumentTypeCode == "1" && ids.Contains(e.ItemId) && e.EntryDate >= first)
            .Select(e => new EntryRef(e.Id, e.ItemId, e.Supplier, e.EntryDate, e.Quantity, e.InvoiceNumber)).ToListAsync();
        return (orders, OrderMatching.Match(orders.Select(Ref).ToList(), entries, today));
    }

    private static OrderRef Ref(PurchaseOrder o) => new(o.Id, o.ItemId, o.Supplier, o.Quantity, o.IssuedOn, o.PromisedOn);

    /// <summary>OCs abertas por produto e desvio do prazo realizado por fornecedor, para a geração do pedido.</summary>
    internal static async Task<(ILookup<int, OpenOrder> Open, Func<string, decimal?> Deviation)> TransitAsync(AppDbContext db, int[] items, DateOnly today)
    {
        var (orders, progress) = await LoadAsync(db, today);
        var suppliers = OrderMatching.Suppliers(orders.Select(Ref).ToList(), progress)
            .ToDictionary(s => OrderMatching.Normalize(s.Supplier), s => s.Orders >= 3 ? s.Deviation : null);
        var open = orders.Where(o => items.Contains(o.ItemId) && progress[o.Id].Status != OrderStatus.Entregue)
            .ToLookup(o => o.ItemId, o => new OpenOrder(o.Number, o.Quantity, progress[o.Id].Received, o.PromisedOn, o.Supplier));
        return (open, supplier => suppliers.GetValueOrDefault(OrderMatching.Normalize(supplier)));
    }

    /// <summary>Fornecedor da OC mais recente do produto, para o desvio do prazo na proteção estatística.</summary>
    internal static async Task<Dictionary<int, string>> LastSupplierAsync(AppDbContext db, int[] items) =>
        (await db.Set<PurchaseOrder>().AsNoTracking().Where(o => o.CancelledAt == null && items.Contains(o.ItemId))
            .Select(o => new { o.ItemId, o.Supplier, o.IssuedOn, o.Id }).ToListAsync())
        .GroupBy(o => o.ItemId).ToDictionary(g => g.Key, g => g.OrderByDescending(o => o.IssuedOn).ThenByDescending(o => o.Id).First().Supplier);

    public async Task<OrdersOverview> ReadAsync(bool editable, CancellationToken token)
    {
        await using var db = await factory.CreateDbContextAsync(token);
        var today = Today;
        var (orders, progress) = await LoadAsync(db, today);
        var cancelled = await db.Set<PurchaseOrder>().AsNoTracking().Where(o => o.CancelledAt != null && o.IssuedOn >= today.AddDays(-Days)).ToListAsync(token);
        var all = orders.Concat(cancelled).ToList();
        var itemIds = all.Select(o => o.ItemId).Distinct().ToArray();
        var items = await db.Items.AsNoTracking().Where(i => itemIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id, i => new { i.Code, i.Name, i.Unit }, token);
        var requestIds = all.Where(o => o.RequestId != null).Select(o => o.RequestId!.Value).Distinct().ToArray();
        var requests = await db.Set<PurchaseRequest>().AsNoTracking().Where(r => requestIds.Contains(r.Id)).ToDictionaryAsync(r => r.Id, r => r.Description, token);
        var views = all.Select(o =>
        {
            var p = progress.GetValueOrDefault(o.Id);
            var item = items[o.ItemId];
            return new OrderView(o.Id, o.Number, o.ItemId, item.Code, item.Name, item.Unit, o.Supplier, o.Quantity, p?.Received ?? 0, o.IssuedOn,
                o.PromisedOn, p?.CompletedOn, o.CancelledAt != null ? "Cancelada" : p!.Status.ToString(), p?.LeadDays, p?.OnTime, p?.DaysLate ?? 0,
                o.Emergency, o.EmergencyReason, o.Note, o.RequestId, o.RequestId is Guid r ? requests.GetValueOrDefault(r) : null, o.CancelledAt != null,
                p?.Deliveries.ToArray() ?? []);
        }).OrderBy(v => v.Cancelled).ThenBy(v => v.Status == "Entregue").ThenByDescending(v => v.Status == "Atrasada")
            .ThenBy(v => v.PromisedOn).ThenBy(v => v.Number).ToArray();
        var pending = await PendingAsync(db, today, null, token);
        return new(today, views, OrderMatching.Suppliers(orders.Select(Ref).ToList(), progress).ToArray(), pending, Reasons, editable);
    }

    /// <summary>Itens aprovados nos últimos 60 dias que ainda não têm OC registrada para o mesmo pedido.</summary>
    internal static async Task<ApprovedWithoutOrder[]> PendingAsync(AppDbContext db, DateOnly today, int[]? items, CancellationToken token)
    {
        var recent = today.AddDays(-60);
        var withOrder = await db.Set<PurchaseOrder>().Where(o => o.RequestId != null && o.CancelledAt == null && (items == null || items.Contains(o.ItemId)))
            .Select(o => new { o.RequestId, o.ItemId }).ToListAsync(token);
        var covered = withOrder.Select(o => (o.RequestId!.Value, o.ItemId)).ToHashSet();
        return (await (from l in db.Set<PurchaseLine>()
                       join r in db.Set<PurchaseRequest>() on l.RequestId equals r.Id
                       where r.Complete && r.Reference >= recent && l.Approved > 0 && (items == null || items.Contains(l.ItemId))
                       select new { l.RequestId, r.Description, r.Reference, l.ItemId, l.Code, l.Name, l.Unit, Approved = l.Approved!.Value }).ToListAsync(token))
            .Where(l => !covered.Contains((l.RequestId, l.ItemId)))
            .OrderByDescending(l => l.Reference).ThenBy(l => l.Name)
            .Select(l => new ApprovedWithoutOrder(l.RequestId, l.Description, l.Reference, l.ItemId, l.Code, l.Name, l.Unit, l.Approved)).ToArray();
    }

    public async Task<int> RegisterAsync(OrderInput input, string by, CancellationToken token)
    {
        var number = input.Number?.Trim() ?? "";
        var supplier = input.Supplier?.Trim() ?? "";
        var code = input.Code?.Trim() ?? "";
        if (number.Length is 0 or > 50) throw new InvalidOperationException("Informe o número da OC do Soul MV, com até 50 caracteres.");
        if (supplier.Length is 0 or > 255) throw new InvalidOperationException("Informe o fornecedor da OC.");
        if (input.Quantity <= 0 || decimal.Round(input.Quantity, 3) != input.Quantity)
            throw new InvalidOperationException("Informe uma quantidade positiva, com até 3 casas decimais.");
        if (input.PromisedOn < input.IssuedOn) throw new InvalidOperationException("A previsão de entrega não pode ser anterior à emissão da OC.");
        if (input.IssuedOn > Today) throw new InvalidOperationException("A emissão da OC não pode estar no futuro.");
        var reason = input.Emergency ? input.EmergencyReason?.Trim() : null;
        if (input.Emergency && !Reasons.Contains(reason)) throw new InvalidOperationException("Escolha o motivo do pedido emergencial.");
        var note = input.Note?.Trim();
        if (reason == "Outro motivo" && string.IsNullOrEmpty(note)) throw new InvalidOperationException("Descreva o motivo na observação.");
        if (note?.Length > 500) throw new InvalidOperationException("A observação tem até 500 caracteres.");
        if (!input.Emergency && input.RequestId == null)
            throw new InvalidOperationException("Ligue a OC a um pedido aprovado ou marque como emergencial.");
        await using var db = await factory.CreateDbContextAsync(token);
        var item = await db.Items.AsNoTracking().Where(i => i.Code == code).Select(i => (int?)i.Id).SingleOrDefaultAsync(token)
            ?? throw new InvalidOperationException($"Produto {code} não encontrado. Confira o código, com os zeros iniciais.");
        if (input.RequestId is Guid request && !await db.Set<PurchaseRequest>().AnyAsync(r => r.Id == request && r.Complete, token))
            throw new InvalidOperationException("O pedido de origem precisa estar aprovado.");
        if (await db.Set<PurchaseOrder>().AnyAsync(o => o.Number == number && o.ItemId == item, token))
            throw new InvalidOperationException("Essa OC já está registrada para o produto.");
        var order = new PurchaseOrder { Number = number, ItemId = item, RequestId = input.RequestId, Supplier = supplier, Quantity = input.Quantity,
            IssuedOn = input.IssuedOn, PromisedOn = input.PromisedOn, Emergency = input.Emergency, EmergencyReason = reason,
            Note = string.IsNullOrEmpty(note) ? null : note, CreatedBy = by, CreatedAt = clock.GetUtcNow() };
        db.Add(order);
        await db.SaveChangesAsync(token);
        return order.Id;
    }

    public async Task<bool> CancelAsync(int id, CancellationToken token)
    {
        await using var db = await factory.CreateDbContextAsync(token);
        var now = clock.GetUtcNow();
        return await db.Set<PurchaseOrder>().Where(o => o.Id == id && o.CancelledAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.CancelledAt, now), token) == 1;
    }
}
