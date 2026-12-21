using Microsoft.EntityFrameworkCore;
using Fiora.Domain.Entities;
using Fiora.Services.Tracking;
using Xunit;

namespace Fiora.Consumption.Tests;

/// <summary>Registro de Produtos do card da NF, com dados sintéticos.</summary>
public class InvoiceProductTests(ConsumptionDatabase database) : IClassFixture<ConsumptionDatabase>
{
    [PostgresFact]
    public async Task ProductsArrivingOnAnInvoiceLinkToTheSolicitationByNumberAndProduct()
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
        PurchaseSolicitation Request(string number, decimal quantity, DateTimeOffset? closed = null) => new()
        {
            Number = number, Quotation = "1234567", IssuedOn = today.AddDays(-10), Source = "Arquivo", FileName = "sc.pdf", ReadBy = "teste", ReadAt = DateTimeOffset.UtcNow,
            ClosedAt = closed, Lines = [new() { Position = 1, Code = "42", Description = "Luva de teste", Unit = "CX", Quantity = quantity }],
        };
        var solicitation = Request("77", 100);
        db.AddRange(solicitation, Request("78", 10, DateTimeOffset.UtcNow));
        await db.SaveChangesAsync();
        db.Add(new SolicitationItemUpdate { SolicitationId = solicitation.Id, Code = "42", Unit = "CX", Version = 1, Supplier = "FORNECEDOR DE TESTE LTDA",
            CreatedBy = "teste", CreatedAt = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync();

        var products = new InvoiceProducts(database, TimeProvider.System);
        var empty = await products.ReadAsync(note.Id, default);
        Assert.Empty(empty.Rows);
        Assert.Equal(today.AddDays(-2), empty.Issued);

        // A SC se liga pelo número (sem zeros à esquerda) e pelo produto; a mesma SC em outro produto não se liga.
        await products.AddAsync(note.Id, new(gloves.Id, 60, today, " 0077 "), "compras", default);
        await products.AddAsync(note.Id, new(gauze.Id, 12.5m, today.AddDays(-1), "77"), "compras", default);
        var list = await products.AddAsync(note.Id, new(gloves.Id, 15, today, null), "compras", default);
        Assert.Equal(3, list.Rows.Length);
        var first = list.Rows[0];
        Assert.Equal(("000042", 60m, "77", solicitation.Id, "FORNECEDOR DE TESTE LTDA", 100m, "compras"),
            (first.Code, first.Quantity, first.Solicitation, first.SolicitationId, first.SolicitationSupplier, first.SolicitationQuantity, first.CreatedBy));
        Assert.Null(list.Rows[1].SolicitationId);
        Assert.Equal(12.5m, list.Rows[1].Quantity);
        Assert.Null(list.Rows[2].Solicitation);

        // As SCs do produto mostram o que falta: 60 pela SC informada e 15 pelo fornecedor igual. A encerrada fica fora.
        var option = Assert.Single(await products.SolicitationsAsync(gloves.Id, default));
        Assert.Equal(("77", 100m, 25m), (option.Number, option.Quantity, option.Missing));

        await Assert.ThrowsAsync<TrackingException>(() => products.AddAsync(note.Id, new(gloves.Id, 0, today, null), "compras", default));
        await Assert.ThrowsAsync<TrackingException>(() => products.AddAsync(note.Id, new(gloves.Id, 1.2345m, today, null), "compras", default));
        await Assert.ThrowsAsync<TrackingException>(() => products.AddAsync(note.Id, new(gloves.Id, 1, today.AddDays(1), null), "compras", default));
        await Assert.ThrowsAsync<TrackingException>(() => products.AddAsync(note.Id, new(gloves.Id, 1, today, "SC 77/2026"), "compras", default));
        await Assert.ThrowsAsync<TrackingException>(() => products.AddAsync(note.Id, new(-1, 1, today, null), "compras", default));
        var missing = await Assert.ThrowsAsync<TrackingException>(() => products.AddAsync(-5, new(gloves.Id, 1, today, null), "compras", default));
        Assert.Equal(404, missing.Status);

        // Remoção só pela própria NF; repetir avisa que já tinha saído.
        var wrong = await Assert.ThrowsAsync<TrackingException>(() => products.RemoveAsync(other.Id, first.Id, default));
        Assert.Equal(404, wrong.Status);
        var after = await products.RemoveAsync(note.Id, first.Id, default);
        Assert.Equal(2, after.Rows.Length);
        Assert.Equal(85m, Assert.Single(await products.SolicitationsAsync(gloves.Id, default)).Missing);
        await Assert.ThrowsAsync<TrackingException>(() => products.RemoveAsync(note.Id, first.Id, default));
        Assert.Equal(2, await db.Set<InvoiceProduct>().CountAsync());
    }
}
