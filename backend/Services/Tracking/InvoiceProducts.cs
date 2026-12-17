using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Services.Purchasing;

namespace Fiora.Services.Tracking;

public sealed record InvoiceProductInput([property: Required] int ItemId, [property: Required] decimal Quantity,
    [property: Required] DateOnly ReceivedOn, string? OrderNumber);
public sealed record InvoiceProductView([property: Required] int Id, [property: Required] int ItemId,
    [property: Required] string Code, [property: Required] string Name, [property: Required] string Unit,
    [property: Required] decimal Quantity, [property: Required] DateOnly ReceivedOn, string? OrderNumber,
    int? OrderId, string? OrderSupplier, decimal? OrderQuantity, DateOnly? PromisedOn,
    [property: Required] string CreatedBy, [property: Required] DateTimeOffset CreatedAt);
public sealed record InvoiceProductList([property: Required] DateOnly Today, DateOnly? Issued, [property: Required] InvoiceProductView[] Rows);
/// <summary>OC registrada do produto, com o que as NFs já registraram contra ela.</summary>
public sealed record OrderOption([property: Required] int Id, [property: Required] string Number, [property: Required] string Supplier,
    [property: Required] decimal Quantity, [property: Required] decimal Registered, [property: Required] DateOnly PromisedOn);

/// <summary>
/// Registro de Produtos do card da NF: o que chegou na nota, quanto e por qual OC. É a fonte do acompanhamento de
/// chegadas do pedido de compras. A OC se liga à registrada no Fiora pelo número e pelo produto, sem chave estrangeira,
/// porque nem toda OC do Soul MV está cadastrada aqui.
/// </summary>
public sealed class InvoiceProducts(IDbContextFactory<AppDbContext> factory, TimeProvider clock)
{
    private static readonly TimeZoneInfo Brasilia = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
    private DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), Brasilia).DateTime);
    private static TrackingException Missing() => new("Nota não encontrada.", 404);

    public async Task<InvoiceProductList> ReadAsync(int danfeId, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var note = await db.Danfes.Where(n => n.Id == danfeId).Select(n => new { n.Issued }).SingleOrDefaultAsync(ct) ?? throw Missing();
        var rows = await (from p in db.Set<InvoiceProduct>().AsNoTracking()
                          join i in db.Items on p.ItemId equals i.Id
                          where p.DanfeId == danfeId
                          orderby p.CreatedAt, p.Id
                          select new { Product = p, i.Code, i.Name, i.Unit }).ToListAsync(ct);
        var numbers = rows.Where(r => r.Product.OrderNumber != null).Select(r => r.Product.OrderNumber!).Distinct().ToArray();
        var items = rows.Select(r => r.Product.ItemId).Distinct().ToArray();
        var orders = numbers.Length == 0 ? [] : await db.Set<PurchaseOrder>().AsNoTracking()
            .Where(o => o.CancelledAt == null && numbers.Contains(o.Number) && items.Contains(o.ItemId)).ToListAsync(ct);
        return new(Today, note.Issued, rows.Select(r =>
        {
            var p = r.Product;
            var order = orders.Where(o => o.Number == p.OrderNumber && o.ItemId == p.ItemId).OrderByDescending(o => o.IssuedOn).FirstOrDefault();
            return new InvoiceProductView(p.Id, p.ItemId, r.Code, r.Name, r.Unit, p.Quantity, p.ReceivedOn, p.OrderNumber,
                order?.Id, order?.Supplier, order?.Quantity, order?.PromisedOn, p.CreatedBy, p.CreatedAt);
        }).ToArray());
    }

    /// <summary>OCs do produto registradas no último ano, as que ainda esperam entrega primeiro.</summary>
    public async Task<OrderOption[]> OrdersAsync(int itemId, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var since = Today.AddDays(-PurchaseOrderService.Days);
        var orders = await db.Set<PurchaseOrder>().AsNoTracking()
            .Where(o => o.ItemId == itemId && o.CancelledAt == null && (o.IssuedOn >= since || o.PromisedOn >= since)).ToListAsync(ct);
        var numbers = orders.Select(o => o.Number).Distinct().ToArray();
        var registered = (await db.Set<InvoiceProduct>().AsNoTracking()
                .Where(p => p.ItemId == itemId && p.OrderNumber != null && numbers.Contains(p.OrderNumber))
                .Select(p => new { p.OrderNumber, p.Quantity }).ToListAsync(ct))
            .GroupBy(p => p.OrderNumber!).ToDictionary(g => g.Key, g => g.Sum(p => p.Quantity));
        return orders.Select(o => new OrderOption(o.Id, o.Number, o.Supplier, o.Quantity, registered.GetValueOrDefault(o.Number), o.PromisedOn))
            .OrderBy(o => o.Registered >= o.Quantity).ThenBy(o => o.PromisedOn).ThenBy(o => o.Number).ToArray();
    }

    public async Task<InvoiceProductList> AddAsync(int danfeId, InvoiceProductInput input, string by, CancellationToken ct)
    {
        await using (var db = await factory.CreateDbContextAsync(ct))
        {
            if (!await db.Danfes.AnyAsync(n => n.Id == danfeId, ct)) throw Missing();
            if (!await db.Items.AnyAsync(i => i.Id == input.ItemId, ct)) throw new TrackingException("Produto não encontrado. Escolha o produto na busca.");
            if (input.Quantity <= 0) throw new TrackingException("Informe a quantidade recebida, maior que zero.");
            if (decimal.Round(input.Quantity, 3) != input.Quantity) throw new TrackingException("Use no máximo três casas decimais na quantidade.");
            if (input.ReceivedOn > Today) throw new TrackingException("A data de recebimento não pode estar no futuro.");
            var number = string.IsNullOrWhiteSpace(input.OrderNumber) ? null : input.OrderNumber.Trim();
            if (number?.Length > 50) throw new TrackingException("O número da OC tem no máximo 50 caracteres.");
            db.Add(new InvoiceProduct
            {
                DanfeId = danfeId, ItemId = input.ItemId, Quantity = input.Quantity, ReceivedOn = input.ReceivedOn,
                OrderNumber = number, CreatedBy = by, CreatedAt = clock.GetUtcNow(),
            });
            await db.SaveChangesAsync(ct);
        }
        return await ReadAsync(danfeId, ct);
    }

    public async Task<InvoiceProductList> RemoveAsync(int danfeId, int productId, CancellationToken ct)
    {
        await using (var db = await factory.CreateDbContextAsync(ct))
        {
            if (!await db.Danfes.AnyAsync(n => n.Id == danfeId, ct)) throw Missing();
            var removed = await db.Set<InvoiceProduct>().Where(p => p.Id == productId && p.DanfeId == danfeId).ExecuteDeleteAsync(ct);
            if (removed == 0) throw new TrackingException("Este registro já tinha sido removido. A lista foi atualizada.", 404);
        }
        return await ReadAsync(danfeId, ct);
    }
}
