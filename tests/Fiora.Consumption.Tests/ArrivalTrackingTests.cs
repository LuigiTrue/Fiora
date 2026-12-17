using Fiora.Domain.Entities;
using Fiora.Services.Purchasing;
using Xunit;

namespace Fiora.Consumption.Tests;

/// <summary>Acompanhamento de chegadas do pedido aprovado, com dados sintéticos.</summary>
public class ArrivalTrackingTests(ConsumptionDatabase database) : IClassFixture<ConsumptionDatabase>
{
    [PostgresFact]
    public async Task ArrivalsComeFromTheInvoiceRegisterLinkedToTheOrderPurchaseOrders()
    {
        await database.ClearAsync();
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo")));
        await using var db = database.CreateDbContext();
        Item Product(string code, string name) => new() { Code = code, Name = name, Unit = "UN", ItemType = ItemType.Material, CreatedAt = DateTime.UtcNow };
        var gloves = Product("000101", "Luva de teste");
        var gauze = Product("000102", "Gaze de teste");
        var mask = Product("000103", "Máscara de teste");
        var soap = Product("000104", "Sabonete de teste");
        var pen = Product("000105", "Caneta de teste");
        var cut = Product("000106", "Item excluído de teste");
        var note = new Danfe { DanfeNumber = "7001", Value = 10, Supplier = new Supplier { Name = "Fornecedor A de teste" } };
        db.AddRange(gloves, gauze, mask, soap, pen, cut, note);
        var older = new PurchaseRequest { Id = Guid.NewGuid(), Description = "Pedido antigo de teste", Owner = "teste", Reference = today.AddDays(-40),
            Created = DateTimeOffset.UtcNow.AddDays(-40), Complete = true };
        var request = new PurchaseRequest { Id = Guid.NewGuid(), Description = "Pedido de teste", Owner = "teste", Reference = today.AddDays(-20),
            Created = DateTimeOffset.UtcNow.AddDays(-20), Complete = true };
        var draft = new PurchaseRequest { Id = Guid.NewGuid(), Description = "Em revisão de teste", Owner = "teste", Reference = today, Created = DateTimeOffset.UtcNow };
        db.AddRange(older, request, draft);
        await db.SaveChangesAsync();
        PurchaseLine Line(Item item, int section, decimal approved, decimal? price) => new()
        {
            RequestId = request.Id, ItemId = item.Id, Section = section, Code = item.Code, Name = item.Name, Unit = item.Unit, Approved = approved, Price = price,
        };
        db.AddRange(Line(gloves, 1, 100, 2), Line(gauze, 1, 50, 1), Line(mask, 1, 30, 3), Line(soap, 2, 10, null), Line(pen, 3, 5, 1), Line(cut, 3, 0, 1),
            new PurchaseLine { RequestId = older.Id, ItemId = gloves.Id, Section = 1, Code = gloves.Code, Name = gloves.Name, Unit = "UN", Approved = 10 });
        PurchaseOrder Order(string number, Item item, decimal quantity, int promised, string supplier = "Fornecedor A de teste") => new()
        {
            Number = number, ItemId = item.Id, RequestId = request.Id, Supplier = supplier, Quantity = quantity, IssuedOn = today.AddDays(-15),
            PromisedOn = today.AddDays(promised), CreatedBy = "teste", CreatedAt = DateTimeOffset.UtcNow,
        };
        db.AddRange(Order("OC-1", gloves, 100, -5), Order("OC-2", gauze, 50, -3), Order("OC-3", mask, 30, 10, "fornecedor b de teste "),
            Order("OC-4", soap, 10, 5, "Fornecedor B de teste"),
            new PurchaseOrder { Number = "OC-9", ItemId = pen.Id, RequestId = request.Id, Supplier = "Fornecedor A de teste", Quantity = 5,
                IssuedOn = today.AddDays(-15), PromisedOn = today, CreatedBy = "teste", CreatedAt = DateTimeOffset.UtcNow, CancelledAt = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync();
        InvoiceProduct Arrival(Item item, decimal quantity, int day, string? order) => new()
        {
            DanfeId = note.Id, ItemId = item.Id, Quantity = quantity, ReceivedOn = today.AddDays(day), OrderNumber = order, CreatedBy = "teste", CreatedAt = DateTimeOffset.UtcNow,
        };
        db.AddRange(Arrival(gloves, 60, -4, "OC-1"), Arrival(gloves, 40, -1, "OC-1"), Arrival(gauze, 20, -2, "OC-2"), Arrival(mask, 12, -1, "OC-3"),
            // Sem OC ligada: sem número, número de outro produto e chegada anterior à referência (essa fica fora).
            Arrival(pen, 5, -2, null), Arrival(soap, 3, -1, "OC-1"), Arrival(pen, 1, -30, null));
        await db.SaveChangesAsync();

        var tracking = new ArrivalTracking(database, TimeProvider.System);
        var overview = await tracking.ReadAsync(null, default);

        // Só pedidos aprovados; o mais recente abre primeiro e conta só os itens aprovados acima de zero.
        Assert.Equal([request.Id, older.Id], overview.Requests.Select(r => r.Id));
        Assert.Equal((request.Id, 5), (overview.Selected!.Id, overview.Selected.Items));
        var lines = overview.Lines.ToDictionary(l => l.Code);
        Assert.Equal(5, lines.Count);
        Assert.Equal((ArrivalStatus.Recebido, 100m, 0m, today.AddDays(-1)), (lines["000101"].Status, lines["000101"].Received, lines["000101"].Missing, lines["000101"].LastArrival));
        Assert.Equal((ArrivalStatus.Atrasado, 20m, 30m, 3), (lines["000102"].Status, lines["000102"].Received, lines["000102"].Missing, lines["000102"].DaysLate));
        Assert.Equal((ArrivalStatus.Parcial, 12m, today.AddDays(10)), (lines["000103"].Status, lines["000103"].Received, lines["000103"].PromisedOn));
        // A chegada com a OC de outro produto não conta para o sabonete.
        Assert.Equal((ArrivalStatus.Aguardando, 0m), (lines["000104"].Status, lines["000104"].Received));
        // OC cancelada não conta: a caneta fica sem OC.
        Assert.Equal((ArrivalStatus.SemOc, 0m, 0m), (lines["000105"].Status, lines["000105"].Ordered, lines["000105"].Received));
        Assert.Equal("000102", overview.Lines[0].Code);

        var materials = Assert.Single(overview.Stages, s => s.Section == 1);
        Assert.Equal(("Materiais", 3, 1, 1, 1, 0, 0), (materials.Name, materials.Items, materials.Received, materials.Partial, materials.Late, materials.Waiting, materials.WithoutOrder));
        // Fornecedor agrupado sem diferença de caixa e espaços.
        Assert.Equal(2, overview.Suppliers.Length);
        var b = Assert.Single(overview.Suppliers, s => s.Supplier.Equals("fornecedor b de teste", StringComparison.OrdinalIgnoreCase));
        Assert.Equal((2, 0, 0, 2), (b.Orders, b.Delivered, b.Late, b.Open));
        var a = Assert.Single(overview.Suppliers, s => s.Supplier == "Fornecedor A de teste");
        Assert.Equal((2, 1, 1, 1, today.AddDays(-1)), (a.Orders, a.Delivered, a.Late, a.Open, a.LastArrival));

        Assert.Equal(4, overview.Recent.Length);
        Assert.Equal(("7001", "Fornecedor A de teste"), (overview.Recent[0].Invoice, overview.Recent[0].Supplier));
        Assert.Equal(["000104", "000105"], overview.Loose.Select(l => l.Code).Order());

        // Valor pelo preço do pedido; o recebido vai até a quantidade aprovada; sem preço deixa o valor parcial.
        Assert.Equal(100 * 2 + 50 * 1 + 30 * 3 + 5 * 1, overview.ApprovedValue);
        Assert.Equal(100 * 2 + 20 * 1 + 12 * 3, overview.ReceivedValue);
        Assert.True(overview.PartialValue);

        var chosen = await tracking.ReadAsync(older.Id, default);
        Assert.Equal(older.Id, chosen.Selected!.Id);
        Assert.Equal(ArrivalStatus.SemOc, Assert.Single(chosen.Lines).Status);
        var unknown = await tracking.ReadAsync(draft.Id, default);
        Assert.Null(unknown.Selected);
        Assert.Empty(unknown.Lines);
    }
}
