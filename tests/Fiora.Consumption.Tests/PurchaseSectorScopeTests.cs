using Microsoft.EntityFrameworkCore;
using Fiora.Domain.Entities;
using Fiora.Models.Purchasing;
using Fiora.Services.Purchasing;
using Xunit;

namespace Fiora.Consumption.Tests;

/// <summary>
/// Nutrição, CME e Hemodiálise fazem pedido próprio: seus produtos ficam fora das quatro etapas e da sugestão.
/// </summary>
public class PurchaseSectorScopeTests(ConsumptionDatabase database) : IClassFixture<ConsumptionDatabase>
{
    [Fact]
    public void SectorsHaveTheirOwnCodesAndLegacyCmeStageBecomesTheCmeSector()
    {
        Assert.Equal(new[] { 0, 1, 2, 3 }, Sections.Current);
        Assert.Equal(Sections.Nutrition, Sections.FromType(ItemType.ClinicalNutritionAndFormulas));
        Assert.Equal(Sections.Sterilization, Sections.FromType(ItemType.SterilizationAndProcessControl));
        Assert.All(new[] { ItemType.HemodialysisDevicesAndSupplies, ItemType.HemodialysisBaseConcentrate, ItemType.HemodialysisAcidSolution },
            type => Assert.Equal(Sections.Hemodialysis, Sections.FromType(type)));
        Assert.Equal("Nutrição", Sections.SectorName(Sections.Nutrition));
        Assert.Equal("CME", Sections.SectorName(Sections.Sterilization));
        Assert.Equal("Hemodiálise", Sections.SectorName(Sections.Hemodialysis));
        Assert.Null(Sections.SectorName(Sections.Unclassified));
        Assert.Null(Sections.SectorName(0));
        Assert.False(Sections.IsSector(-5));
        // A escolha antiga "etapa CME" vira o setor CME; uma escolha manual de etapa ou setor prevalece sobre o tipo.
        Assert.Equal(Sections.Sterilization, Sections.Resolve(4, ItemType.Material));
        Assert.Equal(1, Sections.Resolve(1, ItemType.ClinicalNutritionAndFormulas));
        Assert.Equal(Sections.Hemodialysis, Sections.Resolve(Sections.Hemodialysis, ItemType.Material));
        Assert.Equal(1, Sections.Resolve(null, ItemType.Material));
        Assert.Equal(1, Sections.Resolve(99, ItemType.Material));
        Assert.True(PurchaseLocations.Counts(" 1458 "));
        Assert.False(PurchaseLocations.Counts("1137"));
    }

    [PostgresFact]
    public async Task SectorProductsStayOutOfTheSuggestionAndCanMoveBetweenStageAndSector()
    {
        var reference = new DateOnly(2026, 11, 1);
        var created = DateTime.UtcNow;
        await using var db = database.CreateDbContext();
        Item New(string code, ItemType type) => new() { Code = code, Name = code, Unit = "UN", ItemType = type, CreatedAt = created };
        var glove = New("SET-LUVA", ItemType.Material);
        var diet = New("SET-DIETA", ItemType.ClinicalNutritionAndFormulas);
        var enzyme = New("SET-ENZIMA", ItemType.SterilizationAndProcessControl);
        var filter = New("SET-FILTRO", ItemType.HemodialysisDevicesAndSupplies);
        var legacy = New("SET-LEGADO", ItemType.Material);
        var items = new[] { glove, diet, enzyme, filter, legacy };
        db.AddRange(items);
        await db.SaveChangesAsync();
        db.Add(new PurchaseProduct { ItemId = legacy.Id, Section = 4 });
        db.Add(new StockBalance { Item = glove, Location = new Location { Code = "996", Name = "Almoxarifado" },
            Batch = new Batch { Item = glove, BatchNumber = "L1", Validity = created.AddYears(1), CreatedAt = created },
            Quantity = 5, UpdatedAt = created });
        db.AddRange(items.Select(i => new DailyConsumption { ItemId = i.Id, Date = reference.AddDays(-1), Quantity = 2 }));
        await db.SaveChangesAsync();

        var service = new PurchaseRequestService(database, TimeProvider.System);
        var request = new PurchaseRequest { Id = Guid.NewGuid(), Owner = "Compras", Description = "Setores", Reference = reference };
        var policies = Sections.Current.Select(_ => new Coverage()).ToArray();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.CreateAsync(request, [.. policies, new Coverage()]));
        await service.CreateAsync(request, policies);
        var version = 0;
        foreach (var section in Sections.Current)
            await service.GenerateAsync(request.Id, version++, section, policies[section]);

        var view = await service.OpenAsync(request.Id);
        Assert.Equal(Sections.Current, view.Header.Stages.Select(s => s.Section).Order());
        int SectionOf(Item item) => view.Lines.Single(l => l.ItemId == item.Id).Section;
        Assert.Equal(1, SectionOf(glove));
        Assert.Equal(Sections.Nutrition, SectionOf(diet));
        Assert.Equal(Sections.Sterilization, SectionOf(enzyme));
        Assert.Equal(Sections.Sterilization, SectionOf(legacy));
        Assert.Equal(Sections.Hemodialysis, SectionOf(filter));
        Assert.All(view.Lines.Where(l => l.ItemId != glove.Id), l => Assert.Null(l.Suggested));
        Assert.NotNull(view.Lines.Single(l => l.ItemId == glove.Id).Demand);

        // Produtos de setor não ficam pendentes: as etapas podem ser concluídas sem classificá-los.
        await service.AdjustAsync(request.Id, version++, glove.Id, 30, "Conferido pelo comprador");
        await service.FinishAsync(request.Id, version++, 1);
        Assert.True((await service.OpenAsync(request.Id)).Header.Stages.Single(s => s.Section == 1).Complete);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.ClassifyAsync(request.Id, version, diet.Id, 4));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.ClassifyAsync(request.Id, version, diet.Id, Sections.Nutrition));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.AdjustAsync(request.Id, version, diet.Id, 5, "Setor faz o próprio pedido"));

        // A luva passa para o pedido da CME: sai da etapa, perde o cálculo e a etapa volta a ficar aberta.
        await service.DetailAsync(request.Id, glove.Id, version);
        await service.ClassifyAsync(request.Id, version++, glove.Id, Sections.Sterilization);
        view = await service.OpenAsync(request.Id);
        var moved = view.Lines.Single(l => l.ItemId == glove.Id);
        Assert.Equal(Sections.Sterilization, moved.Section);
        Assert.Null(moved.Demand);
        Assert.Null(moved.Suggested);
        Assert.False(view.Header.Stages.Single(s => s.Section == 1).Complete);
        Assert.False(await db.Set<PurchaseMemory>().AnyAsync(m => m.RequestId == request.Id && m.ItemId == glove.Id));
        Assert.Equal(Sections.Sterilization, (await db.Set<PurchaseProduct>().AsNoTracking().SingleAsync(p => p.ItemId == glove.Id)).Section);

        // A dieta volta para o nosso pedido: entra na etapa escolhida e é calculada na hora.
        await service.ClassifyAsync(request.Id, version++, diet.Id, 1);
        var diets = (await service.OpenAsync(request.Id)).Lines.Single(l => l.ItemId == diet.Id);
        Assert.Equal(1, diets.Section);
        Assert.NotNull(diets.Demand);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.ClassifyAsync(request.Id, version, diet.Id, 2));

        // A escolha vale para o próximo pedido.
        var next = new PurchaseRequest { Id = Guid.NewGuid(), Owner = "Compras", Description = "Seguinte", Reference = reference };
        await service.CreateAsync(next, policies);
        var nextView = await service.OpenAsync(next.Id);
        Assert.Equal(Sections.Sterilization, nextView.Lines.Single(l => l.ItemId == glove.Id).Section);
        Assert.Equal(1, nextView.Lines.Single(l => l.ItemId == diet.Id).Section);
    }
}
