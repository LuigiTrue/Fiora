using Xunit;
using Microsoft.Extensions.Caching.Memory;
using Fiora.Domain.Entities;
using Fiora.Models.Analytics;
using Fiora.Services.Implementatios;
using Fiora.Services.Intelligence;
using Fiora.Services.Purchasing;
using Fiora.Services.Replenishment;

namespace Fiora.Consumption.Tests;

/// <summary>Itens em estoque: um produto por família, filtros combinados, SC aberta e paginação. Dados inventados.</summary>
public sealed class StockItemsTests(ConsumptionDatabase database) : IClassFixture<ConsumptionDatabase>
{
    private static readonly DateOnly Today = new(2026, 12, 17);
    private const int EveryWeek = (1 << StockRules.DemandWeeks) - 1;
    private static readonly DateOnly Far = new(2028, 1, 31);

    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 12, 17, 15, 0, 0, TimeSpan.Zero);
    }

    private static DashboardItem Item(int id, string name, ItemType type, XyzCriticality? xyz = null) =>
        new(id, "00" + id, name, "UN", type, true, null, xyz, false);

    private static StockItemsBase Source(int syringeWeeks = EveryWeek)
    {
        DashboardItem[] items =
        [
            Item(101, "SERINGA DE TESTE 10ML (M)", ItemType.MedicalSupplies, XyzCriticality.X),
            Item(102, "SERINGA DE TESTE 10ML FABRICANTE A", ItemType.MedicalSupplies),
            Item(103, "LUVA DE TESTE", ItemType.ProtectiveEquipmentAndClothing, XyzCriticality.Z),
            Item(104, "AVENTAL DE TESTE", ItemType.ProtectiveEquipmentAndClothing),
            Item(105, "EQUIPO DE TESTE", ItemType.MedicalSupplies),
            Item(106, "GORRO DE TESTE", ItemType.ProtectiveEquipmentAndClothing),
        ];
        DashboardLocation[] locations = [new("996", "ALMOXARIFADO", PurchaseStockRole.Purchase), new("997", "FARMACIA", PurchaseStockRole.Purchase)];
        DashboardBalance[] balances =
        [
            new(102, "996", 30, Today.AddDays(20)), new(102, "997", 20, Far),
            new(103, "996", 1000, Far), new(104, "996", 5, Far), new(105, "997", 320, Far), new(106, "996", 9, Today.AddDays(-3)),
        ];
        // Média de 3 meses: seringa 10/dia (5 dias, urgente); luva 1/dia (1000 dias); equipo 4/dia (80 dias, dentro da previsão de 3 meses).
        DashboardUsage[] usage =
        [
            new(102, 900, 300, 1800, Today.AddDays(-1), syringeWeeks), new(103, 90, 30, 180, Today.AddDays(-1), EveryWeek),
            new(105, 360, 120, 720, Today.AddDays(-1), EveryWeek),
        ];
        var home = new HomeData(Today, null, Today.AddDays(-1), 90, 30, items, ProductFamilies.From([(102, 101, "00102", "00101")]), locations, balances,
            usage, [], [], [], null, null, [], new Dictionary<string, string> { ["00101"] = "A", ["00103"] = "B" },
            code => code == "00103" ? 0.5m : null, Covered180: 180);
        StockLinks.Link[] links = [new(101, 1, "996", true), new(101, 2, "997", false), new(103, 1, "996", true), new(105, 2, "997", true)];
        OpenSolicitationLine[] requests =
        [
            // Código sem os zeros à esquerda, como o relatório pode trazer, no filho da família.
            new(1, 11, "700", Today.AddDays(-40), null, Today.AddDays(-5), "102", 100, 40, 60, null),
            new(2, 12, "701", Today.AddDays(-10), Today.AddDays(5), Today.AddDays(-2), "00105", 50, 0, 50, null),
        ];
        return StockItemsService.Prepare(home, links, requests, [(102, Today.AddDays(-30), "FORNECEDOR A"), (101, Today.AddDays(-90), "FORNECEDOR B"),
            (105, Today.AddDays(-9), "Fornecedor Ç")]);
    }

    private static string[] Codes(StockItemsFilter filter) => StockItemsService.Page(Source(), filter).Rows.Select(r => r.Code).ToArray();

    /// <summary>Filtro geral: tipo, sem tipo e espécies (qualquer uma do grupo, uma de cada grupo), combinados com os outros.</summary>
    [Fact]
    public void FiltersByTypeAndSpeciesTogetherWithTheOthers()
    {
        var source = Source().Classified(new([new(1, "Medicamento"), new(3, "Material")],
            [new(2, "Antibiótico", 10), new(1, "Controlado", 10), new(3, "Refrigerado", null)], [new(10, "Controle")],
            [new("00101", 3, [1, 3]), new("00103", 3, [2]), new("00104", 1, []), new("00105", 1, [2, 3])]));
        string[] Found(StockItemsFilter filter) => StockItemsService.Page(source, filter).Rows.Select(r => r.Code).ToArray();
        Assert.Equal(["00101", "00103"], Found(new() { Type = "3" }));
        // 00106 não tem classificação nenhuma: conta como sem tipo e sem espécie.
        Assert.Equal(["00106"], Found(new() { Type = StockItemsFilter.None }));
        Assert.Equal(["00104", "00106"], Found(new() { NoSpecies = true }));
        Assert.Equal(["00101", "00105", "00103"], Found(new() { Species = [1, 2] }));
        Assert.Equal(["00101", "00105"], Found(new() { Species = [1, 2, 3] }));
        Assert.Equal(["00105"], Found(new() { Type = "1", Species = [2] }));
        Assert.Equal(["00101"], Found(new() { Type = "3", Situations = [StockSituation.Critico] }));
        // Espécie excluída de um endereço antigo não esvazia a lista; tipo que não existe, sim.
        Assert.Equal(5, Found(new() { Species = [99] }).Length);
        Assert.Empty(Found(new() { Type = "99" }));
        // Cada linha traz os nomes do cadastro, não a categoria antiga do produto.
        var rows = StockItemsService.Page(source, new()).Rows.ToDictionary(r => r.Code);
        Assert.Equal(("Material", "Controlado, Refrigerado"), (rows["00101"].Type, string.Join(", ", rows["00101"].Species)));
        Assert.Null(rows["00106"].Type);
        Assert.Empty(rows["00106"].Species);
        // Totais e contadores seguem o filtro.
        var page = StockItemsService.Page(source, new() { Type = "1" });
        Assert.Equal((2, 5), (page.Summary.Products, page.Summary.Catalog));
    }

    [Fact]
    public void ListsOneRowPerFamilyByCoverageWithMissingCoverageLast()
    {
        var page = StockItemsService.Page(Source(), new());
        Assert.Equal(["00101", "00105", "00103", "00104", "00106"], page.Rows.Select(r => r.Code));
        var syringe = page.Rows[0];
        Assert.Equal((SheetStatus.Urgente, 50m, 5m, 10m), (syringe.Status, syringe.Stock, syringe.Coverage, syringe.DailyAverage));
        Assert.Equal(["996", "997"], syringe.Stocks.Select(s => s.Code));
        Assert.Equal((1, "700", 60m, Today.AddDays(-5), true),
            (syringe.Request!.Count, syringe.Request.Number, syringe.Request.Missing, syringe.Request.Expected, syringe.Request.Late));
        Assert.Equal(("FORNECEDOR A", Today.AddDays(20)), (syringe.Supplier, syringe.NextExpiry));
        Assert.Equal((5, 5, 500m, 0, 1), (page.Summary.Products, page.Summary.Catalog, page.Summary.Value, page.Summary.CriticalUncovered, page.Summary.Late));
        Assert.Equal(["996", "997"], page.Options.Places.Select(p => p.Code));
        Assert.Equal(["FORNECEDOR A", "Fornecedor Ç"], page.Options.Suppliers);
    }

    [Fact]
    public void EachFilterNarrowsTheList()
    {
        Assert.Equal(["00101"], Codes(new() { Situations = [StockSituation.Critico] }));
        Assert.Equal(["00105", "00103", "00104"], Codes(new() { Situations = [StockSituation.Ruptura, StockSituation.Parado] }));
        Assert.Equal(["00101", "00105"], Codes(new() { Stock = "997" }));
        Assert.Equal(["00101", "00103", "00104"], Codes(new() { Place = "996" }));
        Assert.Equal(["00106"], Codes(new() { Balance = "sem" }));
        Assert.Equal(["00105"], Codes(new() { CoverageFrom = 15, CoverageTo = 100 }));
        Assert.Equal(["00101"], Codes(new() { Expiry = "30" }));
        Assert.Equal(["00106"], Codes(new() { Expiry = "vencido" }));
        Assert.Equal(["00103"], Codes(new() { Abc = "B" }));
        Assert.Equal(["00105", "00104", "00106"], Codes(new() { Abc = "sem" }));
        Assert.Equal(["00103"], Codes(new() { Xyz = "Z" }));
        Assert.Equal(["00103", "00104", "00106"], Codes(new() { Request = "sem" }));
        Assert.Equal(["00101", "00105"], Codes(new() { Request = "com" }));
        Assert.Equal(["00101"], Codes(new() { Request = "atrasada" }));
        Assert.Equal(["00105"], Codes(new() { Supplier = "fornecedor c" }));
    }

    [Fact]
    public void FiltersCombineAndSearchFindsTheFamilyByAChild()
    {
        Assert.Equal(["00101"], Codes(new() { Stock = "997", Request = "com", Abc = "A" }));
        Assert.Empty(Codes(new() { Stock = "997", Abc = "B" }));
        var byChild = Assert.Single(StockItemsService.Page(Source(), new() { Search = "00102" }).Rows);
        Assert.Equal(("00101", "00102"), (byChild.Code, byChild.Match));
        var byName = Assert.Single(StockItemsService.Page(Source(), new() { Search = "ser tes 10" }).Rows);
        Assert.Null(byName.Match);
        Assert.Equal(30m, Assert.Single(StockItemsService.Page(Source(), new() { Search = "seringa", Place = "996" }).Rows).PlaceStock);
    }

    [Fact]
    public void SituationCountsIgnoreTheSituationFilterAndFollowTheOthers()
    {
        int Count(StockItemsFilter filter, StockSituation situation) =>
            StockItemsService.Page(Source(), filter).Summary.Situations.Single(s => s.Situation == situation).Products;
        var idle = new StockItemsFilter { Situations = [StockSituation.Parado] };
        Assert.Equal((1, 1, 1, 2), (Count(idle, StockSituation.Critico), Count(idle, StockSituation.Urgente), Count(idle, StockSituation.Ruptura), Count(idle, StockSituation.Parado)));
        Assert.Equal((2, 5), (StockItemsService.Page(Source(), idle).Summary.Products, StockItemsService.Page(Source(), idle).Summary.Catalog));
        Assert.Equal(0, Count(new() { Abc = "B" }, StockSituation.Critico));
    }

    [Fact]
    public void SporadicProductLeavesTheCriticalFilterAndHasItsOwn()
    {
        // A seringa dura 5 dias pela média, mas saiu em 2 das 13 semanas.
        var source = Source(syringeWeeks: 0b11);
        Assert.Empty(StockItemsService.Page(source, new() { Situations = [StockSituation.Critico] }).Rows);
        var row = Assert.Single(StockItemsService.Page(source, new() { Situations = [StockSituation.SobDemanda] }).Rows);
        Assert.Equal(("00101", SheetStatus.SobDemanda, false, null), (row.Code, row.Status, row.Rupture, row.RuptureOn));
    }

    [Fact]
    public void SortsAndPagesKeepingRowsWithoutTheValueAtTheEnd()
    {
        Assert.Equal(["00103", "00105", "00101", "00104", "00106"], Codes(new() { Descending = true }));
        Assert.Equal(["00104", "00105", "00106", "00103", "00101"], Codes(new() { Order = StockItemOrder.Nome }));
        Assert.Equal("00103", Codes(new() { Order = StockItemOrder.Valor, Descending = true })[0]);
        var last = StockItemsService.Page(Source(), new() { Page = 9, PageSize = 2 });
        Assert.Equal((3, 3, 5), (last.Page, last.Pages, last.Summary.Products));
        Assert.Single(last.Rows);
    }

    [Fact]
    public void OpenSolicitationNeedsBalanceAndUpToThreeMonths()
    {
        PurchaseSolicitation Request(int id, DateOnly issued, bool closed = false) => new()
        {
            Id = id, Number = "SC" + id, IssuedOn = issued, Deadline = issued.AddDays(10), ClosedAt = closed ? new Clock().GetUtcNow() : null,
            Lines = [new() { Id = id * 10, Code = "00101", Position = 1, Quantity = 10 }, new() { Id = id * 10 + 1, Code = "00103", Position = 2, Quantity = 10 }],
        };
        LineState State(decimal received) => new(10, new(received, null, Today, [], []), LineTerms.None, false);
        var progress = new[] { 10, 11, 20, 21, 30, 31 }.ToDictionary(id => id, id => State(id == 11 ? 10 : id == 10 ? 4 : 0));
        var open = OpenSolicitations.Select([Request(1, new(2026, 9, 17)), Request(2, new(2026, 9, 16)), Request(3, Today.AddDays(-5), closed: true)], progress, Today);
        // A SC 1 está no limite dos 3 meses e só o item com saldo entra; a 2 passou do limite; a 3 foi encerrada.
        var line = Assert.Single(open);
        Assert.Equal(("SC1", "00101", 6m, true), (line.Number, line.Code, line.Missing, line.Late(Today)));
    }

    [PostgresFact]
    public async Task ReadsTheListFromTheDatabase()
    {
        await database.ClearAsync();
        await using (var db = database.CreateDbContext())
        {
            var warehouse = new Location { Code = "I996", Name = "ALMOXARIFADO DE TESTE", PurchaseRole = PurchaseStockRole.Purchase };
            var item = new Item { Code = "30001", Name = "CATETER DE TESTE", Unit = "UN", ItemType = ItemType.MedicalSupplies, CreatedAt = DateTime.UtcNow };
            db.AddRange(warehouse, item);
            await db.SaveChangesAsync();
            db.Add(new StockBalance { Item = item, Location = warehouse, Quantity = 40, UpdatedAt = DateTime.UtcNow,
                Batch = new() { Item = item, BatchNumber = "L1", Validity = new DateTime(2028, 1, 31, 0, 0, 0, DateTimeKind.Utc) } });
            for (var day = 1; day <= 60; day++) db.DailyConsumptions.Add(new() { ItemId = item.Id, Date = Today.AddDays(-day), Quantity = 4 });
            await db.SaveChangesAsync();
        }
        using var memory = new MemoryCache(new MemoryCacheOptions());
        var service = new StockItemsService(database, new Clock(), memory);
        var row = Assert.Single((await service.ReadAsync(new() { Search = "30001" }, default)).Rows);
        Assert.Equal((SheetStatus.Critico, 40m, 10m, "I996"), (row.Status, row.Stock, row.Coverage, Assert.Single((await service.ReadAsync(new() { Place = "I996" }, default)).Options.Places).Code));
        Assert.Null(row.Request);
    }

    /// <summary>Vale o cadastro de Configurações: a categoria antiga do produto (<see cref="ItemType"/>) não aparece nem filtra.</summary>
    [PostgresFact]
    public async Task TypeAndSpeciesComeFromTheSettingsAndNotFromTheOldCategory()
    {
        await database.ClearAsync();
        await using (var db = database.CreateDbContext())
        {
            // Os dois têm a mesma categoria antiga. Só o primeiro foi classificado em Configurações.
            var saved = new Item { Code = "30002", Name = "PRODUTO DE TESTE A", Unit = "UN", ItemType = ItemType.CommonMedication, CreatedAt = DateTime.UtcNow };
            var suggested = new Item { Code = "30003", Name = "PRODUTO DE TESTE B", Unit = "UN", ItemType = ItemType.CommonMedication, CreatedAt = DateTime.UtcNow };
            db.AddRange(saved, suggested);
            await db.SaveChangesAsync();
            var row = new ItemClassification { ItemId = saved.Id, UpdatedBy = "teste" };
            row.Classify(CatalogType.IdOf(ProductKind.Material), ProductKind.Material, [CatalogSpecies.IdOf(ProductSpecies.HighAlert)]);
            db.Add(row);
            await db.SaveChangesAsync();
        }
        using var memory = new MemoryCache(new MemoryCacheOptions());
        var service = new StockItemsService(database, new Clock(), memory);
        async Task<StockItemRow> Only(StockItemsFilter filter) => Assert.Single((await service.ReadAsync(filter, default)).Rows);
        var material = await Only(new() { Type = CatalogType.IdOf(ProductKind.Material).ToString() });
        Assert.Equal(("30002", "Material", "Alta vigilância"), (material.Code, material.Type, Assert.Single(material.Species)));
        var medication = await Only(new() { Type = CatalogType.IdOf(ProductKind.Medication).ToString() });
        Assert.Equal(("30003", "Medicamento"), (medication.Code, medication.Type));
        Assert.Empty(medication.Species);
    }
}
