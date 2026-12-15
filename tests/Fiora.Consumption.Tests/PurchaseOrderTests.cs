using Microsoft.EntityFrameworkCore;
using Fiora.Domain.Entities;
using Fiora.Models.Purchasing;
using Fiora.Services.Purchasing;
using Xunit;

namespace Fiora.Consumption.Tests;

public class OrderMatchingTests
{
    private static readonly DateOnly Day = new(2026, 11, 2);

    [Fact]
    public void SupplierNamesMatchWithoutAccentsPunctuationAndCompanySuffixes()
    {
        Assert.Equal("F F DISTRIBUIDORA PRODUTOS FARMACEUTICOS", OrderMatching.Normalize("F & F Distribuidora de Produtos Farmacêuticos Ltda."));
        Assert.True(OrderMatching.SameSupplier("RN Comércio de Produtos Hospitalares LTDA", "RN COMERCIO DE PRODUTOS HOSPITALARES"));
        Assert.True(OrderMatching.SameSupplier("LM3", "LM3 Serviço"));
        Assert.False(OrderMatching.SameSupplier("LM3", "LM"));
        Assert.False(OrderMatching.SameSupplier("", "LM3"));
    }

    [Fact]
    public void PartialDeliveriesFillTheOldestOrderFirstAndMeasureTheLeadTime()
    {
        OrderRef[] orders = [new(1, 10, "Alfa Ltda", 100, Day, Day.AddDays(10)), new(2, 10, "Alfa", 50, Day.AddDays(5), Day.AddDays(15)),
            new(3, 10, "Beta", 20, Day, Day.AddDays(5)), new(4, 11, "Alfa", 30, Day, Day.AddDays(3))];
        EntryRef[] entries = [new(1, 10, "ALFA LTDA", Day.AddDays(4), 60, "NF1"), new(2, 10, "Alfa", Day.AddDays(12), 70, "NF2"),
            new(3, 10, "Gama", Day.AddDays(1), 20, "NF3"), new(4, 10, "Alfa", Day.AddDays(-1), 5, "NF0")];
        var progress = OrderMatching.Match(orders, entries, Day.AddDays(14));
        // OC 1: 60 em 06/11 e 40 em 14/11 → entregue com 12 dias, 2 dias de atraso.
        Assert.Equal((100m, OrderStatus.Entregue, 12, false, 2), (progress[1].Received, progress[1].Status, progress[1].LeadDays!.Value, progress[1].OnTime!.Value, progress[1].DaysLate));
        Assert.Equal(["NF1", "NF2"], progress[1].Deliveries.Select(d => d.Invoice));
        // A sobra da NF2 vai para a OC 2, ainda no prazo.
        Assert.Equal((30m, OrderStatus.Parcial), (progress[2].Received, progress[2].Status));
        // Fornecedor diferente não concilia; a OC 3 está atrasada.
        Assert.Equal((0m, OrderStatus.Atrasada, 9), (progress[3].Received, progress[3].Status, progress[3].DaysLate));
        Assert.Equal(OrderStatus.Atrasada, progress[4].Status);

        var suppliers = OrderMatching.Suppliers(orders, progress);
        var alfa = Assert.Single(suppliers, s => s.Supplier == "Alfa");
        Assert.Equal((1, 12m, (decimal?)null, 0m, 10m, 2, 1), (alfa.Orders, alfa.MeanLead, alfa.Deviation, alfa.OnTime, alfa.MeanPromised, alfa.Open, alfa.Late));
    }

    [Fact]
    public void LeadDeviationRaisesTheStatisticalReserve()
    {
        var smooth = DemandPattern.Classify(Enumerable.Range(0, 52).Select(i => 10m + i % 3).ToList());
        var errors = new List<decimal> { 3, -3, 4, -4 };
        var without = ServiceLevel.Compute(smooth, "A", null, errors, [], 40);
        var with = ServiceLevel.Compute(smooth, "A", null, errors, [], 40, leadDeviation: 2, rate: 2);
        // σ = √(12,5 + (2 × 2)²) = √28,5.
        Assert.Equal(Math.Round(1.644854m * 5.338539m, 3), Math.Round(with.Reserve!.Value, 3));
        Assert.True(with.Reserve > without.Reserve);
        Assert.Equal(2m, with.LeadDeviation);
        Assert.Null(without.LeadDeviation);
    }
}

public class PurchaseOrderServiceTests(ConsumptionDatabase database) : IClassFixture<ConsumptionDatabase>
{
    [PostgresFact]
    public async Task RegisteredOrdersReconcileEntriesAndFeedTheNextOrderAsTransit()
    {
        await database.ClearAsync();
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo")));
        await using var db = database.CreateDbContext();
        var item = new Item { Code = "0042", Name = "Luva", Unit = "CX", ItemType = ItemType.Material, CreatedAt = DateTime.UtcNow };
        db.Add(item);
        db.Add(new DailyConsumption { Item = item, Date = today.AddDays(-1), Quantity = 2 });
        await db.SaveChangesAsync();
        var requests = new PurchaseRequestService(database, TimeProvider.System);
        var approved = new PurchaseRequest { Id = Guid.NewGuid(), Owner = "Compras", Description = "Quinzena", Reference = today.AddDays(-20) };
        var policies = Sections.Current.Select(_ => new Coverage()).ToArray();
        await requests.CreateAsync(approved, policies);
        await db.Set<PurchaseLine>().Where(l => l.RequestId == approved.Id).ExecuteUpdateAsync(s => s.SetProperty(l => l.Approved, 40m));
        await db.Set<PurchaseRequest>().Where(r => r.Id == approved.Id).ExecuteUpdateAsync(s => s.SetProperty(r => r.Complete, true));

        var orders = new PurchaseOrderService(database, TimeProvider.System);
        var overview = await orders.ReadAsync(true, default);
        Assert.Equal(("0042", 40m), (Assert.Single(overview.Pending).Code, overview.Pending[0].Approved));
        Assert.Contains("Fechamento contábil", overview.Reasons);

        var input = new OrderInput(" OC-77 ", "0042", approved.Id, "Alfa Distribuidora Ltda", 40, today.AddDays(-15), today.AddDays(-5), false, null, null);
        var id = await orders.RegisterAsync(input, "Compras", default);
        await Assert.ThrowsAsync<InvalidOperationException>(() => orders.RegisterAsync(input, "Compras", default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => orders.RegisterAsync(input with { Number = "X", Code = "42" }, "Compras", default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => orders.RegisterAsync(input with { Number = "X", RequestId = null }, "Compras", default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => orders.RegisterAsync(input with { Number = "X", RequestId = null, Emergency = true }, "Compras", default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => orders.RegisterAsync(input with { Number = "X", PromisedOn = today.AddDays(-16) }, "Compras", default));
        var emergency = await orders.RegisterAsync(input with { Number = "OC-78", RequestId = null, Emergency = true, EmergencyReason = "Precaução logística",
            Quantity = 10, IssuedOn = today.AddDays(-2), PromisedOn = today.AddDays(5) }, "Compras", default);

        // Entrega parcial importada: 25 das 40 caixas, de outro jeito de escrever o fornecedor.
        var import = new StockEntryImport { Id = Guid.NewGuid(), ReferenceMonth = new(today.Year, today.Month, 1), SourceFileName = "entradas.csv", ImportedAt = DateTimeOffset.UtcNow };
        db.Add(import);
        db.Add(new StockEntry { ImportId = import.Id, ItemId = item.Id, EntryDate = today.AddDays(-8), DocumentTypeCode = "1", Supplier = "ALFA DISTRIBUIDORA",
            InvoiceNumber = "123", Quantity = 25, Unit = "CX", ProductDescription = "LUVA", Sector = "CAF" });
        db.Add(new StockEntry { ImportId = import.Id, ItemId = item.Id, EntryDate = today.AddDays(-7), DocumentTypeCode = "4", Supplier = "ALFA DISTRIBUIDORA",
            InvoiceNumber = "124", Quantity = 99, Unit = "CX", ProductDescription = "LUVA", Sector = "CAF" });
        await db.SaveChangesAsync();
        overview = await orders.ReadAsync(false, default);
        Assert.Empty(overview.Pending);
        var late = Assert.Single(overview.Orders, o => o.Id == id);
        Assert.Equal(("OC-77", 25m, "Atrasada", 5, "Quinzena"), (late.Number, late.Received, late.Status, late.DaysLate, late.Request));
        var urgent = Assert.Single(overview.Orders, o => o.Id == emergency);
        Assert.Equal(("Aberta", true, "Precaução logística"), (urgent.Status, urgent.Emergency, urgent.EmergencyReason));

        // No pedido seguinte, a OC emergencial no prazo entra como trânsito; a atrasada fica como alerta.
        var next = new PurchaseRequest { Id = Guid.NewGuid(), Owner = "Compras", Description = "Seguinte", Reference = today };
        await requests.CreateAsync(next, policies);
        var section = Sections.FromType(ItemType.Material);
        await requests.GenerateAsync(next.Id, 0, section, policies[section]);
        var view = await requests.OpenAsync(next.Id);
        Assert.Equal(10m, Assert.Single(view.Lines).Incoming);
        var detail = await requests.DetailAsync(next.Id, item.Id, view.Header.Version);
        Assert.True(detail.Evidence.OrdersChecked);
        Assert.Contains(detail.Alerts, a => a.StartsWith("Trânsito pelas OCs registradas no Fiora: OC-77, OC-78"));
        Assert.Contains(detail.Alerts, a => a == "OC pendente sem previsão futura elegível.");

        Assert.True(await orders.CancelAsync(emergency, default));
        Assert.False(await orders.CancelAsync(emergency, default));
        Assert.Equal("Cancelada", (await orders.ReadAsync(false, default)).Orders.Single(o => o.Id == emergency).Status);
    }
}
