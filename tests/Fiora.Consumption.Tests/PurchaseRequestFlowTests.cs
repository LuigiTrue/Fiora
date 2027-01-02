using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Fiora.Domain.Entities;
using Fiora.Models.Purchasing;
using Fiora.Services.Purchasing;
using Xunit;

namespace Fiora.Consumption.Tests;

public class PurchaseRequestFlowTests(ConsumptionDatabase database) : IClassFixture<ConsumptionDatabase>
{
    [PostgresFact]
    public async Task RetriedCreationClassificationSnapshotReviewAndCompletionSurviveReload()
    {
        var reference = new DateOnly(2026,1,1);
        var service = new PurchaseRequestService(database, TimeProvider.System);
        await using var db = database.CreateDbContext();
        var item = new Item { Code = "FLOW", Name = "Teste de fluxo", Unit = "UN", CreatedAt = DateTime.UtcNow };
        db.Add(item);
        await db.SaveChangesAsync();
        var day = new DailyConsumption { ItemId = item.Id, Date = reference.AddDays(-1), Quantity = 2 };
        db.Add(day);
        await db.SaveChangesAsync();
        var request = new PurchaseRequest { Id = Guid.NewGuid(), Description = "Teste", Owner = "Compras", Reference = reference };
        var policy = new Coverage { Days = 45, Lead = 2 };
        int medication = CatalogType.IdOf(ProductKind.Medication), material = CatalogType.IdOf(ProductKind.Material);
        await Task.WhenAll(service.CreateAsync(request,policy), service.CreateAsync(request,policy));
        Assert.Single(await service.ListAsync(false));
        var version = 0;
        await service.GenerateAsync(request.Id,version++,medication,policy);
        var first = await service.DetailAsync(request.Id,item.Id,version);
        Assert.Equal(60,first.Demand);
        var evidence = first.Evidence;
        evidence.FinalUse = evidence.StockChecked = evidence.ReplaceStock = evidence.OrdersChecked = true;
        evidence.Pack = 10;
        await service.VerifyAsync(request.Id,version++,item.Id,evidence,"Testador");
        await service.AdjustAsync(request.Id,version++,item.Id,80,"Revisado pelo comprador");
        day.Quantity = 4;
        await db.SaveChangesAsync();
        var saved = await service.DetailAsync(request.Id,item.Id,version);
        Assert.Equal(2,saved.Forecast.Rate);
        Assert.Equal("Testador",saved.Evidence.By);
        Assert.Equal(78,saved.Projection[1].Simulated);
        Assert.Equal(0,saved.Projection[1].Balance);
        Assert.Equal(60,saved.Suggested);
        await service.GenerateAsync(request.Id,version++,medication,new Coverage { Days = 20, Lead = 2 });
        var view = await service.OpenAsync(request.Id);
        Assert.Equal(80,view.Lines.Single().Approved);
        Assert.Equal(60,view.Lines.Single().BeforeAdjustment);
        Assert.True(view.Lines.Single().Recheck);
        Assert.Equal(120,view.Lines.Single().Suggested);
        // Só há etapa para o tipo que tem produto.
        Assert.Equal((medication, "Medicamento"), (view.Header.Stages.Single().Section, view.Header.Stages.Single().Name));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.FinishAsync(request.Id,version,medication));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.GenerateAsync(request.Id,0,medication,new()));
        await service.AdjustAsync(request.Id,version++,item.Id,0,"Excluído após conferência");
        await service.FinishAsync(request.Id,version++,medication);
        Assert.Single(await service.ListAsync(true));
        Assert.Empty(await service.ListAsync(false));

        // A second request reuses the mapping and pack, while confirmations are specific to its reference.
        var second = new Item { Code = "UNPRICED", Name = "Luva sem preço", Unit = "UN", CreatedAt = DateTime.UtcNow };
        db.Add(second);
        db.Add(new MonthlyItemPrice { ProductCode = item.Code, ReferenceMonth = reference.AddMonths(-1), UnitPurchasePrice = 1.25m });
        db.Add(new MonthlyItemPrice { ProductCode = item.Code, ReferenceMonth = reference, UnitPurchasePrice = 99m });
        await db.SaveChangesAsync();
        db.Add(new DailyConsumption { ItemId = second.Id, Date = day.Date, Quantity = 1 });
        await db.SaveChangesAsync();
        request.Id = Guid.NewGuid();
        await service.CreateAsync(request,policy);
        version = 0;
        await service.GenerateAsync(request.Id,version++,medication,policy);
        // Com um tipo ainda sem cálculo, o pedido não conclui.
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.SaveReviewAsync(request.Id, version, new Dictionary<int, decimal>(), true));
        await service.GenerateAsync(request.Id,version++,material,policy);
        foreach (var id in new[] { item.Id, second.Id })
        {
            var inputs = (await service.DetailAsync(request.Id,id,version)).Evidence;
            Assert.False(inputs.OrdersChecked);
            if (id == item.Id) Assert.Equal(10, inputs.Pack);
            inputs.Pack ??= 1;
            inputs.ReplaceStock = inputs.StockChecked = inputs.OrdersChecked = inputs.FinalUse = true;
            await service.VerifyAsync(request.Id,version++,id,inputs,"Testador");
        }
        var priced = Assert.Single(await service.ListAsync(false));
        Assert.Equal(reference, (await service.DetailAsync(request.Id,item.Id,version)).PriceMonth);
        Assert.True(priced.Partial);
        Assert.Equal(120 * 99,priced.Cost);
        db.Add(new MonthlyItemPrice { ProductCode = second.Code, ReferenceMonth = reference, UnitPurchasePrice = null });
        db.Add(new MonthlyItemPrice { ProductCode = second.Code, ReferenceMonth = reference.AddMonths(-1), UnitPurchasePrice = 2.5m });
        await db.SaveChangesAsync();
        await service.GenerateAsync(request.Id, version++, medication, policy);
        await service.GenerateAsync(request.Id, version++, material, policy);
        Assert.Equal(reference.AddMonths(-1), (await service.DetailAsync(request.Id, second.Id, version)).PriceMonth);
        var ready = await service.OpenAsync(request.Id);
        Assert.True(ready.CurrentProjection);
        Assert.All(ready.Lines, l => Assert.Equal(l.Suggested, l.Approved));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.SaveReviewAsync(request.Id, version,
            ready.Lines.ToDictionary(l => l.ItemId, _ => 0m), true));
        Assert.Equal(120, (await service.OpenAsync(request.Id)).Lines.Single(l => l.ItemId == item.Id).Approved);
        await service.SaveReviewAsync(request.Id, version++, new Dictionary<int, decimal> { [second.Id] = 8 }, false);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.SaveReviewAsync(request.Id, version - 1,
            new Dictionary<int, decimal> { [item.Id] = 50 }, true));
        await service.SaveReviewAsync(request.Id, version++, new Dictionary<int, decimal> { [item.Id] = 0 }, true);
        var approved = await service.OpenAsync(request.Id);
        Assert.True(approved.Header.Complete);
        Assert.All(approved.Header.Stages, s => Assert.True(s.Complete));
        Assert.Equal(0, approved.Lines.Single(l => l.ItemId == item.Id).Approved);
        Assert.Equal(8, approved.Lines.Single(l => l.ItemId == second.Id).Approved);
        var total = (await service.ListAsync(true)).Single(r => r.Id == request.Id);
        Assert.False(total.Partial);
        Assert.Equal(20, total.Cost);
        Assert.Equal(7, (await service.DetailAsync(request.Id, second.Id, version)).Projection[1].Simulated);

        // A SC vinculada aprova só o que traz, mesmo com a revisão concluída. O item zerado não conta na situação.
        Assert.Equal((SuggestionStatus.AguardandoSc, 0, 1), (total.Status, total.Approved, total.Pending));
        var solicitation = new PurchaseSolicitation { Number = "900001", Source = PurchaseSolicitationService.FromFile, FileName = "sc.pdf",
            ReadAt = DateTimeOffset.UtcNow, Lines = [new() { Position = 1, Code = "00" + second.Code, Description = second.Name, Unit = "UN", Quantity = 8 }] };
        db.Add(solicitation);
        await db.SaveChangesAsync();
        for (var i = 0; i < 2; i++) await service.LinkAsync(request.Id, ["900001"], default);
        var linked = await service.OpenAsync(request.Id);
        Assert.Equal("900001", Assert.Single(linked.Solicitations).Number);
        Assert.Equal([second.Id], linked.ApprovedItems);
        Assert.Equal(SuggestionStatus.Aprovado, linked.Status);
        Assert.Equal(SuggestionStatus.Aprovado, (await service.ListAsync()).Single(r => r.Id == request.Id).Status);
        await service.UnlinkAsync(request.Id, solicitation.Id, default);
        Assert.Empty((await service.OpenAsync(request.Id)).ApprovedItems);

        await service.LinkAsync(request.Id, ["900001"], default);
        Assert.True(await service.DeleteAsync(request.Id, default));
        Assert.False(await service.DeleteAsync(request.Id, default));
        Assert.DoesNotContain(await service.ListAsync(), r => r.Id == request.Id);
        Assert.False(await db.Set<PurchaseRequestSolicitation>().AnyAsync(s => s.RequestId == request.Id));
        Assert.True(await db.Set<PurchaseSolicitation>().AnyAsync(s => s.Number == "900001"));
    }
}
