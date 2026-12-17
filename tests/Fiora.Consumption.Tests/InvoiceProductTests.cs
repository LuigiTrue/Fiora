using Microsoft.EntityFrameworkCore;
using Fiora.Domain.Entities;
using Fiora.Services.Tracking;
using Xunit;

namespace Fiora.Consumption.Tests;

/// <summary>Registro de Produtos do card da NF, com dados sintéticos.</summary>
public class InvoiceProductTests(ConsumptionDatabase database) : IClassFixture<ConsumptionDatabase>
{
    [PostgresFact]
    public async Task ProductsArrivingOnAnInvoiceLinkToTheRegisteredOrderByNumberAndProduct()
    {
        await database.ClearAsync();
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo")));
        await using var db = database.CreateDbContext();
        var gloves = new Item { Code = "000042", Name = "Luva de teste", Unit = "CX", ItemType = ItemType.Material, CreatedAt = DateTime.UtcNow };
        var gauze = new Item { Code = "000043", Name = "Gaze de teste", Unit = "PCT", ItemType = ItemType.Material, CreatedAt = DateTime.UtcNow };
        var note = new Danfe { DanfeNumber = "9001", Value = 100, Issued = today.AddDays(-2), Supplier = new Supplier { Name = "Fornecedor de teste" } };
        var other = new Danfe { DanfeNumber = "9002", Value = 50, Supplier = new Supplier { Name = "Outro fornecedor de teste" } };
        db.AddRange(gloves, gauze, note, other);
        await db.SaveChangesAsync();
        var order = new PurchaseOrder { Number = "OC-77", ItemId = gloves.Id, Supplier = "Fornecedor de teste", Quantity = 100, IssuedOn = today.AddDays(-10),
            PromisedOn = today.AddDays(-1), CreatedBy = "teste", CreatedAt = DateTimeOffset.UtcNow };
        var cancelled = new PurchaseOrder { Number = "OC-78", ItemId = gloves.Id, Supplier = "Fornecedor de teste", Quantity = 10, IssuedOn = today.AddDays(-10),
            PromisedOn = today, CreatedBy = "teste", CreatedAt = DateTimeOffset.UtcNow, CancelledAt = DateTimeOffset.UtcNow };
        db.AddRange(order, cancelled);
        await db.SaveChangesAsync();

        var products = new InvoiceProducts(database, TimeProvider.System);
        var empty = await products.ReadAsync(note.Id, default);
        Assert.Empty(empty.Rows);
        Assert.Equal(today.AddDays(-2), empty.Issued);

        // A OC se liga pelo número (sem espaços) e pelo produto; a mesma OC em outro produto não se liga.
        await products.AddAsync(note.Id, new(gloves.Id, 60, today, " OC-77 "), "compras", default);
        await products.AddAsync(note.Id, new(gauze.Id, 12.5m, today.AddDays(-1), "OC-77"), "compras", default);
        var list = await products.AddAsync(note.Id, new(gloves.Id, 15, today, null), "compras", default);
        Assert.Equal(3, list.Rows.Length);
        var first = list.Rows[0];
        Assert.Equal(("000042", 60m, "OC-77", order.Id, "Fornecedor de teste", 100m, "compras"),
            (first.Code, first.Quantity, first.OrderNumber, first.OrderId, first.OrderSupplier, first.OrderQuantity, first.CreatedBy));
        Assert.Null(list.Rows[1].OrderId);
        Assert.Equal(12.5m, list.Rows[1].Quantity);
        Assert.Null(list.Rows[2].OrderNumber);

        // As OCs do produto mostram o que as NFs já registraram; a cancelada fica fora.
        var options = await products.OrdersAsync(gloves.Id, default);
        var option = Assert.Single(options);
        Assert.Equal(("OC-77", 100m, 60m), (option.Number, option.Quantity, option.Registered));

        await Assert.ThrowsAsync<TrackingException>(() => products.AddAsync(note.Id, new(gloves.Id, 0, today, null), "compras", default));
        await Assert.ThrowsAsync<TrackingException>(() => products.AddAsync(note.Id, new(gloves.Id, 1.2345m, today, null), "compras", default));
        await Assert.ThrowsAsync<TrackingException>(() => products.AddAsync(note.Id, new(gloves.Id, 1, today.AddDays(1), null), "compras", default));
        await Assert.ThrowsAsync<TrackingException>(() => products.AddAsync(note.Id, new(gloves.Id, 1, today, new string('9', 51)), "compras", default));
        await Assert.ThrowsAsync<TrackingException>(() => products.AddAsync(note.Id, new(-1, 1, today, null), "compras", default));
        var missing = await Assert.ThrowsAsync<TrackingException>(() => products.AddAsync(-5, new(gloves.Id, 1, today, null), "compras", default));
        Assert.Equal(404, missing.Status);

        // Remoção só pela própria NF; repetir avisa que já tinha saído.
        var wrong = await Assert.ThrowsAsync<TrackingException>(() => products.RemoveAsync(other.Id, first.Id, default));
        Assert.Equal(404, wrong.Status);
        var after = await products.RemoveAsync(note.Id, first.Id, default);
        Assert.Equal(2, after.Rows.Length);
        Assert.Equal(0m, Assert.Single(await products.OrdersAsync(gloves.Id, default)).Registered);
        await Assert.ThrowsAsync<TrackingException>(() => products.RemoveAsync(note.Id, first.Id, default));
        Assert.Equal(2, await db.Set<InvoiceProduct>().CountAsync());
    }
}
