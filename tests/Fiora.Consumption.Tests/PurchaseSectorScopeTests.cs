using Microsoft.EntityFrameworkCore;
using Fiora.Domain.Entities;
using Fiora.Models.Purchasing;
using Fiora.Services.Implementatios;
using Fiora.Services.Purchasing;
using Xunit;

namespace Fiora.Consumption.Tests;

/// <summary>
/// Desde 17/12/2026 todo produto entra no pedido de compras, menos os marcados como "Pedido pelo setor" num estoque incluído
/// no pedido (Configurações → Estoques). Os marcados vão para Pedidos dos setores, fora da sugestão.
/// </summary>
public class PurchaseSectorScopeTests(ConsumptionDatabase database) : IClassFixture<ConsumptionDatabase>
{
    [Fact]
    public void StagesComeFromTheManualChoiceOrTheTypeAndSectorsOnlyFromTheStockConfiguration()
    {
        Assert.Equal(new[] { 0, 1, 2, 3 }, Sections.Current);
        Assert.Equal(1, Sections.Resolve(null, ItemType.Material));
        Assert.Equal(2, Sections.Resolve(2, ItemType.Material));
        Assert.Equal(1, Sections.Resolve(99, ItemType.Material));
        // Escolhas antigas de setor (e a antiga etapa CME) e tipos de setor não tiram o produto do pedido: ele fica sem etapa.
        Assert.Equal(1, Sections.Resolve(Sections.Nutrition, ItemType.Material));
        Assert.Equal(1, Sections.Resolve(4, ItemType.Material));
        Assert.Equal(Sections.Unclassified, Sections.Resolve(null, ItemType.ClinicalNutritionAndFormulas));
        Assert.Equal(Sections.Unclassified, Sections.Resolve(Sections.Sterilization, ItemType.SterilizationAndProcessControl));
        Assert.Equal(0, Sections.Resolve(0, ItemType.HemodialysisAcidSolution));
        // Seção −5: pedido pelo setor pela configuração; −2 a −4 ficam para os pedidos antigos.
        Assert.True(Sections.IsSectorOrder(Sections.ByStock));
        Assert.False(Sections.IsSector(Sections.ByStock));
        Assert.True(Sections.IsSectorOrder(Sections.Hemodialysis));
        Assert.False(Sections.IsSectorOrder(Sections.Unclassified));
        Assert.Equal(["Pedido pelo setor", "CME", "Sem etapa", "Escritório"],
            new[] { Sections.ByStock, Sections.Sterilization, Sections.Unclassified, 3 }.Select(Sections.StageName));
        // Sem configuração, nenhum estoque conta: nem os que entravam no pedido até 17/12/2026.
        Assert.False(PurchaseScope.Default.Counts(" 1458 "));
        Assert.True(PurchaseScope.Default.Pending("996"));
    }

    [Fact]
    public void OnlySavedRolesCountAndUnknownStocksStayPending()
    {
        var scope = new PurchaseScope(new Dictionary<string, PurchaseStockRole?>
        {
            ["1234"] = PurchaseStockRole.Purchase, ["997"] = PurchaseStockRole.Other, ["1121"] = PurchaseStockRole.Sterilization, ["996"] = null,
        });
        Assert.True(scope.Counts(" 1234 "));
        Assert.False(scope.Counts("997"));
        Assert.False(scope.Counts("1121"));
        Assert.False(scope.Counts("996"));
        Assert.True(scope.Pending("996"));
        Assert.True(scope.Pending("4321"));
        Assert.Null(scope.Role("2390"));
    }

    [PostgresFact]
    public async Task MarkedProductsGoToTheSectorTabAndChangesInTheConfigurationReachTheOrderOnRequest()
    {
        await database.ClearAsync();
        var reference = new DateOnly(2026, 11, 1);
        var created = DateTime.UtcNow;
        await using var db = database.CreateDbContext();
        // A limpeza da base não remove os estoques: reaproveita os que já existirem e define o papel aqui.
        async Task<Location> Stock(string code, string name, PurchaseStockRole? role)
        {
            var site = await db.Locations.SingleOrDefaultAsync(l => l.Code == code) ?? db.Locations.Add(new Location { Code = code, Name = name }).Entity;
            site.PurchaseRole = role;
            return site;
        }
        var warehouse = await Stock("996", "Almoxarifado", PurchaseStockRole.Purchase);
        var cme = await Stock("1055", "CME", PurchaseStockRole.Purchase);
        var dialysis = await Stock("2390", "Hemodiálise", null);
        Item New(string code, ItemType type) => new() { Code = code, Name = code, Unit = "UN", ItemType = type, CreatedAt = created };
        var glove = New("SET-LUVA", ItemType.Material);
        var diet = New("SET-DIETA", ItemType.ClinicalNutritionAndFormulas);
        var enzyme = New("SET-ENZIMA", ItemType.SterilizationAndProcessControl);
        var filter = New("SET-FILTRO", ItemType.HemodialysisDevicesAndSupplies);
        var legacy = New("SET-LEGADO", ItemType.Material);
        var wrap = New("SET-PAPEL", ItemType.Material);
        var items = new[] { glove, diet, enzyme, filter, legacy, wrap };
        db.AddRange(items);
        await db.SaveChangesAsync();
        // Escolha antiga da aba "Quem pede" (etapa CME): vale porque o produto está vinculado ao estoque da CME.
        db.Add(new PurchaseProduct { ItemId = legacy.Id, Section = 4 });
        db.AddRange(new ItemStockLink { ItemId = enzyme.Id, LocationId = cme.Id, SectorOrder = true },
            new ItemStockLink { ItemId = legacy.Id, LocationId = cme.Id },
            new ItemStockLink { ItemId = wrap.Id, LocationId = cme.Id },
            // Hemodiálise fora do pedido: a marcação fica gravada, mas não vale.
            new ItemStockLink { ItemId = filter.Id, LocationId = dialysis.Id, SectorOrder = true });
        db.Add(new StockBalance { Item = glove, Location = warehouse, Quantity = 5, UpdatedAt = created,
            Batch = new Batch { Item = glove, BatchNumber = "L1", Validity = created.AddYears(1), CreatedAt = created } });
        db.AddRange(items.Select(i => new DailyConsumption { ItemId = i.Id, Date = reference.AddDays(-1), Quantity = 2 }));
        await db.SaveChangesAsync();

        var service = new PurchaseRequestService(database, TimeProvider.System);
        var request = new PurchaseRequest { Id = Guid.NewGuid(), Owner = "Compras", Description = "Setores", Reference = reference };
        var policies = Sections.Current.Select(_ => new Coverage()).ToArray();
        await service.CreateAsync(request, policies);
        var version = 0;
        foreach (var section in Sections.Current)
            await service.GenerateAsync(request.Id, version++, section, policies[section]);

        var view = await service.OpenAsync(request.Id);
        PurchaseLine Line(Item item) => view.Lines.Single(l => l.ItemId == item.Id);
        Assert.Equal([1, Sections.Unclassified, Sections.ByStock, Sections.Unclassified, Sections.ByStock, 1],
            items.Select(i => Line(i).Section));
        Assert.Equal(("1055", "1055"), (Line(enzyme).Sectors, Line(legacy).Sectors));
        Assert.Null(Line(wrap).Sectors);
        Assert.Null(Line(enzyme).Demand);
        Assert.NotNull(Line(wrap).Demand);
        Assert.Empty(view.ConfigChanges);
        Assert.Equal("CME", view.StockNames["1055"]);

        // Produto do setor não muda de etapa pelo pedido nem recebe ajuste; o sem etapa vai para uma etapa e é calculado.
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.ClassifyAsync(request.Id, version, enzyme.Id, 1));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.ClassifyAsync(request.Id, version, diet.Id, Sections.Nutrition));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.AdjustAsync(request.Id, version, enzyme.Id, 5, "Setor faz o próprio pedido"));
        await service.ClassifyAsync(request.Id, version++, diet.Id, 1);
        // Troca entre etapas: sai do cálculo da etapa 1, que volta a ficar aberta, e é calculado na etapa 2.
        await service.AdjustAsync(request.Id, version++, glove.Id, 30, "Conferido pelo comprador");
        await service.ClassifyAsync(request.Id, version++, glove.Id, 2);
        view = await service.OpenAsync(request.Id);
        Assert.Equal((1, 2), (Line(diet).Section, Line(glove).Section));
        Assert.NotNull(Line(diet).Demand);
        Assert.NotNull(Line(glove).Demand);
        Assert.Null(Line(glove).Reason);

        // A configuração muda depois: a luva passa a ser da CME, a enzima deixa de ser e a Hemodiálise entra no pedido.
        var settings = new StockProductSettings(database, TimeProvider.System);
        var token = CancellationToken.None;
        Assert.Equal(StockProductResult.Saved, await settings.SaveStockProductAsync(cme.Id, glove.Id, new(true, true), token));
        Assert.Equal(StockProductResult.Saved, await settings.SaveStockProductAsync(cme.Id, enzyme.Id, new(true, false), token));
        Assert.True(await settings.SavePurchaseRoleAsync(dialysis.Id, PurchaseStockRole.Purchase, token));
        view = await service.OpenAsync(request.Id);
        Assert.Equal([(enzyme.Code, Sections.ByStock, Sections.Unclassified, ""), (filter.Code, Sections.Unclassified, Sections.ByStock, "2390"),
                (glove.Code, 2, Sections.ByStock, "1055")],
            view.ConfigChanges.Select(c => (c.Code, c.From, c.To, string.Join(",", c.Stocks))).OrderBy(c => c.Code));
        // Nada muda no pedido até alguém aplicar.
        Assert.Equal(2, Line(glove).Section);

        await service.ApplyConfigurationAsync(request.Id, version++);
        view = await service.OpenAsync(request.Id);
        Assert.Empty(view.ConfigChanges);
        Assert.Equal((Sections.ByStock, "1055"), (Line(glove).Section, Line(glove).Sectors));
        Assert.Null(Line(glove).Demand);
        Assert.False(await db.Set<PurchaseMemory>().AnyAsync(m => m.RequestId == request.Id && m.ItemId == glove.Id));
        Assert.False(view.Header.Stages.Single(s => s.Section == 2).Complete);
        Assert.Equal((Sections.Unclassified, (string?)null), (Line(enzyme).Section, Line(enzyme).Sectors));
        Assert.Equal((Sections.ByStock, "2390"), (Line(filter).Section, Line(filter).Sectors));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.ApplyConfigurationAsync(request.Id, version));

        // Desmarcar devolve o produto à etapa escolhida, calculado na hora.
        Assert.Equal(StockProductResult.Saved, await settings.SaveStockProductAsync(cme.Id, glove.Id, new(true, false), token));
        await service.ApplyConfigurationAsync(request.Id, version++);
        view = await service.OpenAsync(request.Id);
        Assert.Equal(2, Line(glove).Section);
        Assert.NotNull(Line(glove).Demand);

        // O próximo pedido já nasce com a configuração e com as etapas escolhidas.
        var next = new PurchaseRequest { Id = Guid.NewGuid(), Owner = "Compras", Description = "Seguinte", Reference = reference };
        await service.CreateAsync(next, policies);
        var nextView = await service.OpenAsync(next.Id);
        Assert.Equal([2, 1, Sections.Unclassified, Sections.ByStock, Sections.ByStock, 1],
            items.Select(i => nextView.Lines.Single(l => l.ItemId == i.Id).Section));
    }
}
