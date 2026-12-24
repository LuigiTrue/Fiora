using Microsoft.EntityFrameworkCore;
using Fiora.Domain.Entities;
using Fiora.Models.Purchasing;
using Fiora.Services.Implementatios;
using Fiora.Services.Replenishment;
using Xunit;

namespace Fiora.Consumption.Tests;

public class StockLinkSettingsTests(ConsumptionDatabase database) : IClassFixture<ConsumptionDatabase>
{
    [Fact]
    public void ValidationRequiresTheDefaultAmongTheLinkedStocks()
    {
        ExportSettings Input(string? home, params string[]? stocks) =>
            new(0, null, null, 1, null, null, DefaultStock: home, CatalogVersion: 0, Stocks: stocks);
        Assert.Null(Input("997", "997", "1102").Validate());
        Assert.Null(Input(null).Validate());
        Assert.Null(Input("1102", null).Validate());
        Assert.Equal("O estoque padrão precisa estar entre os estoques vinculados.", Input("997", "998").Validate());
        Assert.Equal("Escolha o estoque padrão entre os vinculados: é ele que recebe o consumo diário.", Input(null, "998").Validate());
        Assert.Equal("Confira os estoques vinculados.", Input("997", "997", "997").Validate());
        Assert.Equal("Confira os estoques vinculados.", Input("997", "997", " ").Validate());
    }

    [PostgresFact]
    public async Task SavesAnyActiveStockAsLinkAndCountsAtLinkedSupplySites()
    {
        await database.ClearAsync();
        await using var db = database.CreateDbContext();
        var ward = new Location { Code = "1102", Name = "Hemodiálise" };
        var closed = new Location { Code = "2210", Name = "Carrinho antigo", IsActive = false };
        var item = new Item { Code = "0042", Name = "Equipo", Unit = "UN", ItemType = ItemType.Material };
        db.AddRange(ward, closed, item);
        await db.SaveChangesAsync();
        var settings = new StockProductSettings(database, TimeProvider.System);
        ExportSettings Input(int version, int catalog, string? home, params string[]? stocks) =>
            new(version, null, null, 1, null, null, DefaultStock: home, CatalogVersion: catalog, Stocks: stocks);

        // Padrão fora da reposição, também no 998 e no 997: os dois são criados se faltarem.
        Assert.Equal(204, await Save(Input(0, 0, "1102", "998", "1102", "997")));
        var product = (await settings.ConfiguredAsync(CancellationToken.None)).Single(p => p.Code == "0042");
        Assert.Equal("1102", product.Settings.DefaultStock);
        Assert.Equal(["1102", "997", "998"], product.Settings.Stocks!);
        Assert.Equal(1, product.Settings.CatalogVersion);

        // Mesmos vínculos em outra ordem não mudam a versão do catálogo.
        Assert.Equal(204, await Save(Input(1, 1, "1102", "997", "998", "1102")));
        Assert.Equal(1, (await Catalog()).Version);
        // Código desconhecido ou estoque desativado que não estava vinculado: recusa sem gravar.
        Assert.Equal(400, await Save(Input(2, 1, "1102", "1102", "9999")));
        Assert.Equal(400, await Save(Input(2, 1, "1102", "1102", "2210")));
        Assert.Equal(3, await Links());

        // O 998 vinculado aceita contagem; o 1059 também, por haver estoque de reposição vinculado.
        var replenishment = new StockCheckService(database, TimeProvider.System);
        Assert.Equal(204, await replenishment.CountAsync("998", new PhysicalCheck(Guid.NewGuid(), item.Id, 0, 0, "UN"), "teste", CancellationToken.None));
        Assert.Equal(204, await replenishment.CountAsync("1059", new PhysicalCheck(Guid.NewGuid(), item.Id, 0, 0, "UN"), "teste", CancellationToken.None));

        // Retirar o 997 e o 998 desfaz o vínculo e a contagem deixa de valer ali.
        Assert.Equal(204, await Save(Input(2, 1, "1102", "1102")));
        Assert.Equal((2, 1), ((await Catalog()).Version, await Links()));
        Assert.Equal(404, await replenishment.CountAsync("998", new PhysicalCheck(Guid.NewGuid(), item.Id, 0, 0, "UN"), "teste", CancellationToken.None));

        // Sem a lista (cliente antigo), os vínculos ficam como estão; trocar o padrão inclui o novo.
        Assert.Equal(204, await Save(Input(3, 2, "997", null)));
        product = (await settings.ConfiguredAsync(CancellationToken.None)).Single(p => p.Code == "0042");
        Assert.Equal(["997", "1102"], product.Settings.Stocks!);

        async Task<int> Save(ExportSettings input)
        {
            await using var write = database.CreateDbContext();
            await using var tx = await write.Database.BeginTransactionAsync();
            var status = await StockProductSettings.ApplyAsync(write, item.Id, input, CancellationToken.None);
            if (status == 204) await tx.CommitAsync();
            return status;
        }
        async Task<ItemCatalogSettings> Catalog()
        {
            await using var read = database.CreateDbContext();
            return await read.Set<ItemCatalogSettings>().SingleAsync(c => c.ItemId == item.Id);
        }
        async Task<int> Links()
        {
            await using var read = database.CreateDbContext();
            return await read.ItemStockLinks.CountAsync(l => l.ItemId == item.Id);
        }
    }

    /// <summary>A tela recebe só o começo de cada lista; as contagens e os códigos para vincular de uma vez vêm completos.</summary>
    [PostgresFact]
    public async Task ListsArriveInPartsWithFullCounts()
    {
        await database.ClearAsync();
        await using var db = database.CreateDbContext();
        var ward = new Location { Code = "2310", Name = "Higienização de teste", PurchaseRole = PurchaseStockRole.Purchase };
        Item New(string code, string name) => new() { Code = code, Name = name, Unit = "UN", ItemType = ItemType.Material, CreatedAt = DateTime.UtcNow };
        var items = new[] { New("0301", "Avental"), New("0302", "Balde"), New("0303", "Esponja"), New("0304", "Luva de borracha"), New("0305", "Sabonete líquido") };
        db.Add(ward);
        db.AddRange(items);
        await db.SaveChangesAsync();
        db.Add(new ItemCatalogSettings { ItemId = items[1].Id, LocationOnly = true, DefaultLocationId = ward.Id });
        foreach (var loose in items.Take(1).Concat(items.Skip(2).Take(1)))
            db.Add(new StockBalance { Item = loose, Location = ward, Quantity = 5, UpdatedAt = DateTime.UtcNow,
                Batch = new Batch { Item = loose, BatchNumber = "L" + loose.Code, Validity = Batch.NoExpiry, CreatedAt = DateTime.UtcNow } });
        await db.SaveChangesAsync();
        var settings = new StockProductSettings(database, TimeProvider.System);
        var token = CancellationToken.None;
        await settings.LinkStockProductsAsync(ward.Id, [items[3].Id, items[4].Id], token);

        // Catálogo: o começo em ordem de nome, com o total e quantos têm alerta (todos sem estoque padrão, menos o balde).
        var catalog = new ProductCatalogService(database, settings, TimeProvider.System);
        var page = await catalog.PageAsync(new(), 2, token);
        Assert.Equal((5, 4), (page.Total, (await catalog.TermsAsync(true, true, true, token)).Counts.Alerts));
        Assert.Equal(["0301", "0302"], page.Products.Select(p => p.Code));
        page = await catalog.PageAsync(new(Situation: ProductSituation.Alert), 2, token);
        Assert.Equal((4, 4), (page.Total, page.ItemIds.Length));
        Assert.Equal(["0301", "0303"], page.Products.Select(p => p.Code));

        // Um produto pelo código exato: sem o zero inicial é outro código.
        Assert.Equal("2310", (await catalog.ProductAsync("0302", token))!.Settings.DefaultStock);
        Assert.Null(await catalog.ProductAsync("302", token));

        // Estoque: a busca filtra só os vinculados; as contagens não mudam com ela.
        var sheet = (await settings.StockProductsAsync(ward.Id, token, limit: 1, loose: 1))!;
        Assert.Equal((3, 3, 1, 1), (sheet.Linked, sheet.Found, sheet.Products.Length, sheet.Loose.Length));
        Assert.Equal(new[] { items[0].Id, items[2].Id }, sheet.LooseIds);
        sheet = (await settings.StockProductsAsync(ward.Id, token, "liquido"))!;
        Assert.Equal((3, 1, "0305"), (sheet.Linked, sheet.Found, Assert.Single(sheet.Products).Code));
    }

    /// <summary>
    /// Configuração do estoque (17/12/2026): nome, produtos vinculados e a marcação "pedido pelo setor", que só vale com o
    /// estoque incluído no pedido de compras. Sem marcação gravada, herda a escolha antiga da aba "Quem pede".
    /// </summary>
    [PostgresFact]
    public async Task LinksManyProductsAtOnceWithoutTouchingSectorMarks()
    {
        await database.ClearAsync();
        await using var db = database.CreateDbContext();
        var ward = await db.Locations.SingleOrDefaultAsync(l => l.Code == "1765") ?? new Location { Code = "1765", Name = "Higienização" };
        ward.PurchaseRole = PurchaseStockRole.Purchase;
        var closed = new Location { Code = "2212", Name = "Carrinho desativado", IsActive = false };
        Item New(string code, string name) => new() { Code = code, Name = name, Unit = "UN", ItemType = ItemType.Material, CreatedAt = DateTime.UtcNow };
        var (soap, glove, mop, bucket) = (New("0201", "Sabonete líquido"), New("0202", "Luva de borracha"), New("0203", "Mop"), New("0204", "Balde"));
        db.AddRange(ward, closed, soap, glove, mop, bucket);
        await db.SaveChangesAsync();
        db.Add(new ItemCatalogSettings { ItemId = bucket.Id, LocationOnly = true, DefaultLocationId = ward.Id });
        await db.SaveChangesAsync();
        var settings = new StockProductSettings(database, TimeProvider.System);
        var token = CancellationToken.None;
        Assert.Equal(StockProductResult.Saved, await settings.SaveStockProductAsync(ward.Id, glove.Id, new(true, true), token));

        // A luva já vinculada fica como está, com a marcação do setor; o código inexistente é ignorado.
        var saved = await settings.LinkStockProductsAsync(ward.Id, [soap.Id, glove.Id, mop.Id, mop.Id, -1], token);
        Assert.Equal(new StockLinksResult(StockProductResult.Saved, 2), saved);
        var sheet = (await settings.StockProductsAsync(ward.Id, token))!;
        Assert.All(sheet.Products, p => Assert.True(p.Linked));
        Assert.Equal((4, 1, 0), (sheet.Linked, sheet.SectorOrders, sheet.LooseIds.Length));
        Assert.True(Assert.Single(sheet.Products, p => p.ItemId == glove.Id).SectorOrder);
        Assert.False(Assert.Single(sheet.Products, p => p.ItemId == soap.Id).SectorOrder);
        Assert.Equal(1, await CatalogVersion(soap.Id));
        Assert.Equal(1, await CatalogVersion(glove.Id));

        // O padrão vira vínculo sem mudar a versão do catálogo; repetir não grava nada.
        Assert.Equal(new StockLinksResult(StockProductResult.Saved, 0), await settings.LinkStockProductsAsync(ward.Id, [bucket.Id], token));
        Assert.Equal(0, await CatalogVersion(bucket.Id));
        Assert.Equal(new StockLinksResult(StockProductResult.Saved, 0), await settings.LinkStockProductsAsync(ward.Id, [soap.Id, mop.Id], token));
        Assert.Equal(1, await CatalogVersion(mop.Id));

        // Estoque desativado não recebe vínculo novo; estoque inexistente é 404.
        Assert.Equal(StockProductResult.Inactive, (await settings.LinkStockProductsAsync(closed.Id, [soap.Id], token)).Result);
        Assert.Equal(StockProductResult.NotFound, (await settings.LinkStockProductsAsync(-1, [soap.Id], token)).Result);

        async Task<int> CatalogVersion(int id)
        {
            await using var read = database.CreateDbContext();
            return await read.Set<ItemCatalogSettings>().Where(c => c.ItemId == id).Select(c => c.Version).SingleAsync();
        }
    }

    [PostgresFact]
    public async Task StockSheetRenamesLinksAndMarksProductsOrderedByTheSector()
    {
        await database.ClearAsync();
        await using var db = database.CreateDbContext();
        var cme = await db.Locations.SingleOrDefaultAsync(l => l.Code == "1055") ?? new Location { Code = "1055", Name = "1055" };
        cme.PurchaseRole = null;
        var closed = await db.Locations.SingleOrDefaultAsync(l => l.Code == "2211") ?? new Location { Code = "2211", Name = "Maleta antiga", IsActive = false };
        Item New(string code, string name) => new() { Code = code, Name = name, Unit = "UN", ItemType = ItemType.Material, CreatedAt = DateTime.UtcNow };
        var (enzyme, wrap, tape, box) = (New("0101", "Detergente enzimático"), New("0102", "Papel grau cirúrgico"), New("0103", "Fita zebrada"), New("0104", "Caixa de instrumental"));
        db.AddRange(cme, closed, enzyme, wrap, tape, box);
        await db.SaveChangesAsync();
        db.Add(new StockBalance { Item = wrap, Location = cme, Quantity = 12, UpdatedAt = DateTime.UtcNow,
            Batch = new Batch { Item = wrap, BatchNumber = "P1", Validity = Batch.NoExpiry, CreatedAt = DateTime.UtcNow } });
        db.Add(new PurchaseProduct { ItemId = enzyme.Id, Section = Sections.Sterilization });
        db.Add(new ItemCatalogSettings { ItemId = box.Id, LocationOnly = true, DefaultLocationId = cme.Id });
        await db.SaveChangesAsync();
        var settings = new StockProductSettings(database, TimeProvider.System);
        var token = CancellationToken.None;
        StockProductInput Link(bool? sector = null) => new(true, sector);

        // Nome mostrado nas telas; o código continua o do espelho.
        Assert.True(await settings.SaveNameAsync(cme.Id, " CME Central ", token));
        Assert.False(await settings.SaveNameAsync(-1, "Outro", token));

        // Sem vínculo, aparecem os produtos com saldo aqui e os que a aba "Quem pede" mandava para a CME; o padrão já é vínculo.
        var sheet = (await settings.StockProductsAsync(cme.Id, token))!;
        Assert.Equal(("1055", "CME Central", (PurchaseStockRole?)null), (sheet.Code, sheet.Name, sheet.Role));
        Assert.True(Assert.Single(sheet.Products) is { Code: "0104", Linked: true, IsDefault: true, SectorOrder: false });
        Assert.Equal(["0101", "0102"], sheet.Loose.Select(p => p.Code));
        Assert.Equal("A aba Quem pede mandava este produto para o setor deste estoque.", sheet.Loose[0].Hint);
        Assert.Equal(("Tem saldo neste estoque.", 12m), (sheet.Loose[1].Hint, sheet.Loose[1].Balance));
        Assert.Null(await settings.StockProductsAsync(-1, token));

        // Vincular muda a versão do catálogo do produto; marcar o setor exige o estoque incluído no pedido.
        Assert.Equal(StockProductResult.Saved, await settings.SaveStockProductAsync(cme.Id, enzyme.Id, Link(), token));
        Assert.Equal(1, await CatalogVersion(enzyme.Id));
        Assert.Equal(StockProductResult.NotIncluded, await settings.SaveStockProductAsync(cme.Id, enzyme.Id, Link(true), token));
        Assert.Empty(await SectorOrders());
        Assert.True(Single(await settings.StockProductsAsync(cme.Id, token), enzyme) is { Linked: true, SectorOrder: false, Inherited: false });

        // Incluído no pedido, o produto vinculado herda a escolha antiga até alguém gravar outra.
        Assert.True(await settings.SavePurchaseRoleAsync(cme.Id, PurchaseStockRole.Purchase, token));
        Assert.True(Single(await settings.StockProductsAsync(cme.Id, token), enzyme) is { SectorOrder: true, Inherited: true });
        Assert.Equal([new SectorStock("1055", "CME Central")], (await SectorOrders())[enzyme.Id]);
        Assert.Equal(StockProductResult.Saved, await settings.SaveStockProductAsync(cme.Id, enzyme.Id, Link(false), token));
        Assert.True(Single(await settings.StockProductsAsync(cme.Id, token), enzyme) is { SectorOrder: false, Inherited: false });
        Assert.Equal(2, await CatalogVersion(enzyme.Id));
        Assert.Empty(await SectorOrders());
        // Repetir a mesma marcação não muda a versão.
        Assert.Equal(StockProductResult.Saved, await settings.SaveStockProductAsync(cme.Id, enzyme.Id, Link(false), token));
        Assert.Equal(2, await CatalogVersion(enzyme.Id));

        // O mesmo produto pode ser do setor em mais de um estoque; o padrão também pode ser marcado.
        Assert.Equal(StockProductResult.Saved, await settings.SaveStockProductAsync(cme.Id, tape.Id, Link(true), token));
        Assert.Equal(StockProductResult.Saved, await settings.SaveStockProductAsync(cme.Id, box.Id, Link(true), token));
        Assert.Equal(new[] { tape.Id, box.Id }.Order(), (await SectorOrders()).Keys.Order());
        var site = Assert.Single((await settings.SitesAsync(true, token)).Sites, s => s.Code == "1055");
        Assert.Equal(("CME Central", 3, 2), (site.Name, site.Linked, site.SectorOrders));

        // O padrão só sai pela tela do produto; estoque desativado não recebe vínculo novo.
        Assert.Equal(StockProductResult.IsDefault, await settings.SaveStockProductAsync(cme.Id, box.Id, new(false, null), token));
        Assert.Equal(StockProductResult.Inactive, await settings.SaveStockProductAsync(closed.Id, tape.Id, Link(), token));
        Assert.Equal(StockProductResult.NotFound, await settings.SaveStockProductAsync(-1, tape.Id, Link(), token));
        Assert.Equal(StockProductResult.NotFound, await settings.SaveStockProductAsync(cme.Id, -1, Link(), token));

        // Desvincular apaga a marcação: o produto volta à lista sem vínculo com a dica da escolha antiga.
        Assert.Equal(StockProductResult.Saved, await settings.SaveStockProductAsync(cme.Id, enzyme.Id, new(false, null), token));
        Assert.True(Single(await settings.StockProductsAsync(cme.Id, token), enzyme) is { Linked: false, SectorOrder: false, Hint: not null });

        // Fora do pedido, nenhuma marcação vale, mas fica gravada para quando o estoque voltar.
        Assert.True(await settings.SavePurchaseRoleAsync(cme.Id, PurchaseStockRole.Other, token));
        Assert.Empty(await SectorOrders());
        Assert.True(await settings.SavePurchaseRoleAsync(cme.Id, PurchaseStockRole.Purchase, token));
        Assert.Equal(2, (await SectorOrders()).Count);

        static StockProduct Single(StockProducts? sheet, Item item) => Assert.Single(sheet!.Products.Concat(sheet.Loose), p => p.ItemId == item.Id);
        async Task<int> CatalogVersion(int id)
        {
            await using var read = database.CreateDbContext();
            return await read.Set<ItemCatalogSettings>().Where(c => c.ItemId == id).Select(c => c.Version).SingleAsync();
        }
        async Task<Dictionary<int, SectorStock[]>> SectorOrders()
        {
            await using var read = database.CreateDbContext();
            return await StockLinks.SectorOrdersAsync(read, token);
        }
    }
}
