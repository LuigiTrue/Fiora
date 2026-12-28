using Microsoft.EntityFrameworkCore;
using Fiora.Domain.Entities;
using Fiora.Models.Purchasing;
using Fiora.Services.Implementatios;
using Fiora.Services.Interfaces;
using Fiora.Services.Purchasing;
using Fiora.Services.Replenishment;
using Xunit;

namespace Fiora.Consumption.Tests;

/// <summary>
/// Desde 17/12/2026 todo produto entra no pedido de compras, menos os marcados como "Pedido pelo setor" num estoque incluído
/// no pedido (Configurações → Estoques). Os marcados vão para Pedidos dos setores, fora da sugestão.
/// </summary>
public class PurchaseSectorScopeTests(ConsumptionDatabase database) : IClassFixture<ConsumptionDatabase>
{
    private static readonly int Medication = CatalogType.IdOf(ProductKind.Medication), Material = CatalogType.IdOf(ProductKind.Material);

    [Fact]
    public void StagesAreTypesAndSectorsStayApart()
    {
        Assert.True(Sections.IsStage(Medication));
        Assert.True(Sections.IsStage(Sections.FormerStage));
        Assert.All(new[] { Sections.Unclassified, Sections.ByStock, Sections.Nutrition, 0 }, s => Assert.False(Sections.IsStage(s)));
        // Seção −5: pedido pelo setor pela configuração; −2 a −4 ficam para os pedidos antigos.
        Assert.True(Sections.IsSectorOrder(Sections.ByStock));
        Assert.False(Sections.IsSector(Sections.ByStock));
        Assert.True(Sections.IsSectorOrder(Sections.Hemodialysis));
        Assert.False(Sections.IsSectorOrder(Sections.Unclassified));
        Assert.Equal(["Pedido pelo setor", "CME", null], new[] { Sections.ByStock, Sections.Sterilization, Medication }.Select(Sections.SectorName));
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
        Item New(string code) => new() { Code = code, Name = code, Unit = "UN", CreatedAt = created };
        var glove = New("SET-LUVA");
        var diet = New("SET-DIETA");
        var enzyme = New("SET-ENZIMA");
        var filter = New("SET-FILTRO");
        var legacy = New("SET-LEGADO");
        var wrap = New("SET-PAPEL");
        var items = new[] { glove, diet, enzyme, filter, legacy, wrap };
        db.AddRange(items);
        await db.SaveChangesAsync();
        // O tipo gravado vale mais que o nome; a equipe pode criar os seus, como a antiga etapa Higienização.
        var catalog = new ProductCatalogService(database, new StockProductSettings(database, TimeProvider.System), TimeProvider.System);
        var cleaning = await catalog.SaveTypeAsync(null, new("Higienização", true), "Compras", default);
        async Task Classify(Item item, int type) => await catalog.BulkAsync(new([item.Id], BulkAction.SetType, type), true, "Compras", default);
        await Classify(wrap, Material);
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
        await service.CreateAsync(request, new Coverage { Safety = 3 });
        var version = 0;
        // Uma etapa por tipo em uso, com o nome do cadastro. Soro e Higienização não têm produto neste pedido.
        var stages = (await service.OpenAsync(request.Id)).Header.Stages.OrderBy(x => x.Section).ToArray();
        Assert.Equal([(Medication, "Medicamento"), (Material, "Material")], stages.Select(x => (x.Section, x.Name)));
        foreach (var stage in stages)
            await service.GenerateAsync(request.Id, version++, stage.Section, new Coverage { Safety = 3 });

        var view = await service.OpenAsync(request.Id);
        PurchaseLine Line(Item item) => view.Lines.Single(l => l.ItemId == item.Id);
        Assert.Equal([Material, Sections.Unclassified, Sections.ByStock, Medication, Sections.ByStock, Material],
            items.Select(i => Line(i).Section));
        Assert.Equal(("1055", "1055"), (Line(enzyme).Sectors, Line(legacy).Sectors));
        Assert.Null(Line(wrap).Sectors);
        Assert.Null(Line(enzyme).Demand);
        Assert.NotNull(Line(wrap).Demand);
        Assert.Empty(view.ConfigChanges);
        Assert.Equal("CME", view.StockNames["1055"]);

        // Produto do setor não recebe ajuste; o sem tipo segura a conclusão até alguém escolher um no cadastro.
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.AdjustAsync(request.Id, version, enzyme.Id, 5, "Setor faz o próprio pedido"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.ApplyConfigurationAsync(request.Id, version, diet.Id));
        await Classify(diet, Material);
        await Classify(glove, cleaning);
        await service.AdjustAsync(request.Id, version++, glove.Id, 30, "Conferido pelo comprador");
        view = await service.OpenAsync(request.Id);
        Assert.Equal([(diet.Code, Sections.Unclassified, Material), (glove.Code, Material, cleaning)],
            view.ConfigChanges.Select(c => (c.Code, c.From, c.To)).OrderBy(c => c.Code));
        // Só o produto escolhido muda; o outro espera.
        await service.ApplyConfigurationAsync(request.Id, version++, diet.Id);
        view = await service.OpenAsync(request.Id);
        Assert.Equal((Material, Material), (Line(diet).Section, Line(glove).Section));
        Assert.NotNull(Line(diet).Demand);
        // O tipo novo ganha a etapa dele, com os parâmetros da etapa de origem, já calculada. O ajuste acompanha e pede conferência.
        await service.ApplyConfigurationAsync(request.Id, version++);
        view = await service.OpenAsync(request.Id);
        Assert.Equal(cleaning, Line(glove).Section);
        Assert.NotNull(Line(glove).Demand);
        Assert.Equal((30m, true), (Line(glove).Approved!.Value, Line(glove).Recheck));
        var added = view.Header.Stages.Single(x => x.Section == cleaning);
        Assert.Equal(("Higienização", 3m), (added.Name, System.Text.Json.JsonSerializer.Deserialize<Coverage>(added.Policy)!.Safety));
        Assert.NotNull(added.Generated);

        // A configuração muda depois: a luva passa a ser da CME, a enzima deixa de ser e a Hemodiálise entra no pedido.
        var settings = new StockProductSettings(database, TimeProvider.System);
        var token = CancellationToken.None;
        Assert.Equal(StockProductResult.Saved, await settings.SaveStockProductAsync(cme.Id, glove.Id, new(true, true), token));
        Assert.Equal(StockProductResult.Saved, await settings.SaveStockProductAsync(cme.Id, enzyme.Id, new(true, false), token));
        Assert.True(await settings.SavePurchaseRoleAsync(dialysis.Id, PurchaseStockRole.Purchase, token));
        view = await service.OpenAsync(request.Id);
        Assert.Equal([(enzyme.Code, Sections.ByStock, Medication, ""), (filter.Code, Medication, Sections.ByStock, "2390"),
                (glove.Code, cleaning, Sections.ByStock, "1055")],
            view.ConfigChanges.Select(c => (c.Code, c.From, c.To, string.Join(",", c.Stocks))).OrderBy(c => c.Code));
        // Nada muda no pedido até alguém aplicar.
        Assert.Equal(cleaning, Line(glove).Section);

        await service.ApplyConfigurationAsync(request.Id, version++);
        view = await service.OpenAsync(request.Id);
        Assert.Empty(view.ConfigChanges);
        Assert.Equal((Sections.ByStock, "1055"), (Line(glove).Section, Line(glove).Sectors));
        Assert.Null(Line(glove).Demand);
        Assert.False(await db.Set<PurchaseMemory>().AnyAsync(m => m.RequestId == request.Id && m.ItemId == glove.Id));
        // A etapa que ficou vazia sai do pedido.
        Assert.Equal([Medication, Material], view.Header.Stages.Select(x => x.Section).Order());
        Assert.Equal((Medication, (string?)null), (Line(enzyme).Section, Line(enzyme).Sectors));
        Assert.Equal((Sections.ByStock, "2390"), (Line(filter).Section, Line(filter).Sectors));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.ApplyConfigurationAsync(request.Id, version));

        // Desmarcar devolve o produto ao tipo dele, calculado na hora.
        Assert.Equal(StockProductResult.Saved, await settings.SaveStockProductAsync(cme.Id, glove.Id, new(true, false), token));
        await service.ApplyConfigurationAsync(request.Id, version++);
        view = await service.OpenAsync(request.Id);
        Assert.Equal(cleaning, Line(glove).Section);
        Assert.NotNull(Line(glove).Demand);

        // O próximo pedido já nasce com a configuração e com os tipos do cadastro.
        var next = new PurchaseRequest { Id = Guid.NewGuid(), Owner = "Compras", Description = "Seguinte", Reference = reference };
        await service.CreateAsync(next, new Coverage());
        var nextView = await service.OpenAsync(next.Id);
        Assert.Equal([cleaning, Material, Medication, Sections.ByStock, Sections.ByStock, Material],
            items.Select(i => nextView.Lines.Single(l => l.ItemId == i.Id).Section));

        // Renomear o tipo não reescreve a etapa já calculada; o próximo cálculo usa o nome novo.
        await catalog.SaveTypeAsync(cleaning, new("Limpeza", true), "Compras", default);
        string StageName(RequestView v) => v.Header.Stages.Single(x => x.Section == cleaning).Name;
        Assert.Equal("Higienização", StageName(await service.OpenAsync(request.Id)));
        await service.GenerateAsync(request.Id, version, cleaning, new Coverage());
        Assert.Equal("Limpeza", StageName(await service.OpenAsync(request.Id)));
    }
}
