using Microsoft.EntityFrameworkCore;
using Fiora.Domain.Entities;
using Fiora.Services.Implementatios;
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
        Assert.Equal(204, await settings.SaveAsync(item.Id, Input(0, 0, "1102", "998", "1102", "997"), CancellationToken.None));
        var product = Assert.Single((await settings.ReadAsync(true, CancellationToken.None)).Products, p => p.Id == item.Id);
        Assert.Equal("1102", product.Settings.DefaultStock);
        Assert.Equal(["1102", "997", "998"], product.Settings.Stocks!);
        Assert.Equal(1, product.Settings.CatalogVersion);

        // Mesmos vínculos em outra ordem não mudam a versão do catálogo.
        Assert.Equal(204, await settings.SaveAsync(item.Id, Input(1, 1, "1102", "997", "998", "1102"), CancellationToken.None));
        Assert.Equal(1, (await Catalog()).Version);
        // Código desconhecido ou estoque desativado que não estava vinculado: recusa sem gravar.
        Assert.Equal(400, await settings.SaveAsync(item.Id, Input(2, 1, "1102", "1102", "9999"), CancellationToken.None));
        Assert.Equal(400, await settings.SaveAsync(item.Id, Input(2, 1, "1102", "1102", "2210"), CancellationToken.None));
        Assert.Equal(3, await Links());

        // O 998 vinculado aceita contagem; o 1059 também, por haver estoque de reposição vinculado.
        var replenishment = new ReplenishmentService(database, TimeProvider.System);
        Assert.Equal(204, await replenishment.CountAsync("998", new PhysicalCheck(Guid.NewGuid(), item.Id, 0, 0, "UN"), "teste", CancellationToken.None));
        Assert.Equal(204, await replenishment.CountAsync("1059", new PhysicalCheck(Guid.NewGuid(), item.Id, 0, 0, "UN"), "teste", CancellationToken.None));

        // Retirar o 997 e o 998 desfaz o vínculo e a contagem deixa de valer ali.
        Assert.Equal(204, await settings.SaveAsync(item.Id, Input(2, 1, "1102", "1102"), CancellationToken.None));
        Assert.Equal((2, 1), ((await Catalog()).Version, await Links()));
        Assert.Equal(404, await replenishment.CountAsync("998", new PhysicalCheck(Guid.NewGuid(), item.Id, 0, 0, "UN"), "teste", CancellationToken.None));

        // Sem a lista (cliente antigo), os vínculos ficam como estão; trocar o padrão inclui o novo.
        Assert.Equal(204, await settings.SaveAsync(item.Id, Input(3, 2, "997", null), CancellationToken.None));
        product = Assert.Single((await settings.ReadAsync(true, CancellationToken.None)).Products, p => p.Id == item.Id);
        Assert.Equal(["997", "1102"], product.Settings.Stocks!);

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
}
