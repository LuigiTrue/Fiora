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
    /// <summary>A configuração que vinha pronta até 17/12/2026, agora salva à mão: oito estoques no pedido e três de setor.</summary>
    private static readonly PurchaseScope Configured = new(PurchaseScope.FormerPurchaseCodes
        .ToDictionary(c => c, _ => (PurchaseStockRole?)PurchaseStockRole.Purchase)
        .Concat(new Dictionary<string, PurchaseStockRole?>
        {
            ["1137"] = PurchaseStockRole.Nutrition, ["1055"] = PurchaseStockRole.Sterilization, ["2390"] = PurchaseStockRole.Hemodialysis,
        }).ToDictionary(p => p.Key, p => p.Value));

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
        // Sem configuração, nenhum estoque conta: nem os que entravam no pedido até 17/12/2026.
        Assert.False(PurchaseScope.Default.Counts(" 1458 "));
        Assert.True(PurchaseScope.Default.Pending("996"));
        Assert.True(Configured.Counts(" 1458 "));
        Assert.False(Configured.Counts("1137"));
    }

    [Fact]
    public void StockSuggestsASectorOnlyForProductsOutsideThePurchaseStocks()
    {
        Assert.Equal(Sections.Sterilization, Configured.SectorOf([("1055", 4), ("1121", 9)]));
        Assert.Null(Configured.SectorOf([("1055", 4), ("996", 1)]));
        Assert.Null(Configured.SectorOf([("1121", 9)]));
        Assert.Null(Configured.SectorOf([("1055", 0)]));
        Assert.Equal(Sections.Nutrition, Configured.SectorOf([("1055", 2), ("1137", 5)]));
        Assert.Null(PurchaseScope.Default.SectorOf([("1055", 4)]));
        // Saldo contrário ao tipo pede confirmação; a favor do tipo, vai direto; escolha manual prevalece.
        Assert.Equal(Sections.Unclassified, Sections.Resolve(null, ItemType.Material, Sections.Sterilization));
        Assert.Equal(Sections.Sterilization, Sections.Resolve(null, ItemType.SterilizationAndProcessControl, Sections.Sterilization));
        Assert.Equal(1, Sections.Resolve(1, ItemType.Material, Sections.Sterilization));
        Assert.Equal(1, Sections.Resolve(null, ItemType.Material, null));
    }

    [Fact]
    public void OnlySavedRolesCountAndUnknownStocksStayPending()
    {
        var scope = new PurchaseScope(new Dictionary<string, PurchaseStockRole?>
        {
            ["1234"] = PurchaseStockRole.Purchase, ["997"] = PurchaseStockRole.Other, ["1121"] = PurchaseStockRole.Sterilization, ["996"] = null,
        });
        Assert.True(scope.Counts("1234"));
        Assert.False(scope.Counts("997"));
        Assert.False(scope.Counts("996"));
        Assert.True(scope.Pending("996"));
        Assert.True(scope.Pending("4321"));
        Assert.False(scope.Counts("4321"));
        Assert.Null(scope.Role("2390"));
        Assert.Equal(Sections.Sterilization, scope.SectorOf([("1121", 3)]));
        // Saldo num estoque pendente não indica setor nem conta no pedido.
        Assert.Null(scope.SectorOf([("4321", 3)]));
        Assert.Null(scope.SectorOf([("1121", 3), ("1234", 1)]));
    }

    [PostgresFact]
    public async Task ProductsOnlyInASectorStockWaitForConfirmationWithTheSuggestion()
    {
        await database.ClearAsync();
        var reference = new DateOnly(2026, 11, 1);
        var created = DateTime.UtcNow;
        await using var db = database.CreateDbContext();
        // A limpeza da base não remove os estoques: reaproveita os que já existirem.
        var cme = await db.Locations.SingleOrDefaultAsync(l => l.Code == "1055") ?? new Location { Code = "1055", Name = "CME", PurchaseRole = PurchaseStockRole.Sterilization };
        var warehouse = await db.Locations.SingleOrDefaultAsync(l => l.Code == "996") ?? new Location { Code = "996", Name = "Almoxarifado", PurchaseRole = PurchaseStockRole.Purchase };
        Item New(string code) => new() { Code = code, Name = code, Unit = "UN", ItemType = ItemType.Material, CreatedAt = created };
        var onlyCme = New("EST-CME");
        var shared = New("EST-COMP");
        StockBalance Balance(Item item, Location location) => new() { Item = item, Location = location, Quantity = 3, UpdatedAt = created,
            Batch = new Batch { Item = item, BatchNumber = Batch.Untracked + location.Code, Validity = Batch.NoExpiry, CreatedAt = created } };
        db.AddRange(Balance(onlyCme, cme), Balance(shared, cme), Balance(shared, warehouse));
        await db.SaveChangesAsync();

        var service = new PurchaseRequestService(database, TimeProvider.System);
        var request = new PurchaseRequest { Id = Guid.NewGuid(), Owner = "Compras", Description = "Estoques", Reference = reference };
        await service.CreateAsync(request, Sections.Current.Select(_ => new Coverage()).ToArray());
        var view = await service.OpenAsync(request.Id);
        Assert.Equal(Sections.Unclassified, view.Lines.Single(l => l.ItemId == onlyCme.Id).Section);
        Assert.Equal(1, view.Lines.Single(l => l.ItemId == shared.Id).Section);
        Assert.Equal(Sections.Sterilization, view.StockSectors[onlyCme.Id]);
        Assert.False(view.StockSectors.ContainsKey(shared.Id));

        await service.ClassifyAsync(request.Id, 0, onlyCme.Id, Sections.Sterilization);
        Assert.Empty((await service.OpenAsync(request.Id)).StockSectors);
    }

    [PostgresFact]
    public async Task SectorProductsStayOutOfTheSuggestionAndCanMoveBetweenStageAndSector()
    {
        await database.ClearAsync();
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
        db.Add(new StockBalance { Item = glove, Location = await db.Locations.SingleOrDefaultAsync(l => l.Code == "996") ?? new Location { Code = "996", Name = "Almoxarifado", PurchaseRole = PurchaseStockRole.Purchase },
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
