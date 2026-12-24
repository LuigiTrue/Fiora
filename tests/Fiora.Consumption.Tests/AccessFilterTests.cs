using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;
using Xunit;

namespace Fiora.Consumption.Tests;

/// <summary>
/// O filtro por estoque e tipo é um só (AppDbContext.Access.cs). Estes testes acusam o que nascer fora dele: tabela nova com
/// produto ou estoque, SQL direto e leitura sem filtro.
/// </summary>
public sealed class AccessFilterTests
{
    private static readonly string[] Scoped = ["ItemId", "MasterItemId", "LocationId", "DefaultLocationId", "MinimumLocationId", "ProductCode", "StockCode"];

    [Fact]
    public void EveryTableWithProductOrStockHasTheCentralFilter()
    {
        using var db = new ApiTestApp.MockStore().CreateDbContext();
        var filtered = db.Model.GetEntityTypes().Where(e => e.GetQueryFilter() != null).Select(e => e.ClrType).ToHashSet();
        var missing = db.Model.GetEntityTypes()
            .Where(e => e.GetProperties().Any(p => Scoped.Contains(p.Name)) && !filtered.Contains(e.ClrType))
            .Select(e => e.ClrType).Except([typeof(UserLocation)]).Select(t => t.Name).Order();
        Assert.Empty(missing);
        foreach (var type in new[] { typeof(Item), typeof(Location), typeof(CatalogType), typeof(PurchaseSolicitationLine), typeof(QuotationOffer),
            typeof(SolicitationItemUpdate), typeof(ReplenishmentPickLot) })
            Assert.Contains(type, filtered);
    }

    // SQL direto não recebe o filtro do EF. Cada arquivo da lista ou filtra por VisibleItems/VisibleLocations, ou só roda sem restrição.
    [Fact]
    public void DirectSqlUsesTheVisibleProductsOrIsKnownToRunUnrestricted()
    {
        string[] unrestricted =
        [
            "PurchaseRequestService.cs",   // pedido de compras: exige acesso completo
            "ExecutiveInventory.cs",       // sem rota; usado só pelos testes de cálculo
            "InventoryPositionCapture.cs", // gravação da importação, no escopo do sistema
        ];
        var loose = Sources().Where(f => Regex.IsMatch(File.ReadAllText(f), @"SqlQuery|FromSql|INSERT INTO|UPDATE |DELETE FROM"))
            .Where(f => !File.ReadAllText(f).Contains("VisibleItems"))
            .Select(Path.GetFileName).Except(unrestricted).Order();
        Assert.Empty(loose);
    }

    // Cada leitura sem o filtro foi conferida: datas do hospital, nomes de estoque, vínculos de produto já permitido ou checagem de duplicidade.
    [Fact]
    public void ReadsWithoutTheFilterAreOnlyTheReviewedOnes()
    {
        var expected = new Dictionary<string, int>
        {
            ["AbcConsumptionDashboard.cs"] = 2, ["AbcXyz.cs"] = 2, ["AccuracyService.cs"] = 1, ["AppDbContext.Access.cs"] = 1, ["DataHealth.cs"] = 3,
            ["HomeDashboard.cs"] = 5, ["ProductFamilies.cs"] = 2, ["ProductSheet.cs"] = 3, ["PurchaseSolicitationService.cs"] = 1,
            ["ReplenishmentPlanService.cs"] = 7, ["StockChecks.cs"] = 1, ["StockExpiryRiskService.cs"] = 1, ["StockLinks.cs"] = 4,
            ["StockPositionService.cs"] = 1, ["XyzCriticalityService.cs"] = 1,
        };
        var found = Sources().Select(f => (Name: Path.GetFileName(f), Count: Regex.Matches(File.ReadAllText(f), @"IgnoreQueryFilters\(\)").Count))
            .Where(f => f.Count > 0).ToDictionary(f => f.Name, f => f.Count);
        Assert.Equal(expected.OrderBy(e => e.Key, StringComparer.Ordinal), found.OrderBy(e => e.Key, StringComparer.Ordinal));
    }

    [Fact]
    public async Task ContextRefusesWritesOutsideTheScopeEvenWithoutReading()
    {
        var store = new ApiTestApp.MockStore();
        await using (var db = store.CreateDbContext())
        {
            db.AddRange(new Item { Id = 1, Code = "1", Name = "A", Unit = "UN" }, new Item { Id = 2, Code = "2", Name = "B", Unit = "UN" },
                new Location { Id = 1, Code = "2001", Name = "Copa" }, new Location { Id = 2, Code = "997", Name = "Farmácia" },
                new ItemCatalogSettings { ItemId = 1, DefaultLocationId = 2 });
            await db.SaveChangesAsync();
        }
        var scope = new AccessScope { Items = [1], ItemCodes = ["1"], ItemKeys = ["1"], Locations = [1], LocationCodes = ["2001"], Types = [9] };
        using var _ = AccessContext.Enter(scope);
        async Task Refused(object entity)
        {
            await using var db = store.CreateDbContext();
            db.Add(entity);
            await Assert.ThrowsAsync<OutOfScopeException>(() => db.SaveChangesAsync());
        }
        await Refused(new ItemStockLink { ItemId = 2, LocationId = 1 });
        await Refused(new ItemStockLink { ItemId = 1, LocationId = 2 });
        await Refused(new ItemClassification { ItemId = 1, TypeId = 8 });
        await Refused(new LocationStockCheck { Id = Guid.NewGuid(), ItemId = 1, StockCode = "997" });
        await Refused(new Item { Code = "3", Name = "C", Unit = "UN" });
        await Refused(new Location { Code = "3", Name = "C" });
        await Refused(new CatalogType { Name = "C" });
        await using (var db = store.CreateDbContext())
        {
            // Alterar outro campo preserva o estoque padrão que o usuário não vê; trocá-lo por um não liberado é recusado.
            var settings = await db.Set<ItemCatalogSettings>().SingleAsync();
            settings.MaximumStock = 5;
            db.Add(new ItemStockLink { ItemId = 1, LocationId = 1 });
            await db.SaveChangesAsync();
            settings.DefaultLocationId = 3;
            await Assert.ThrowsAsync<OutOfScopeException>(() => db.SaveChangesAsync());
        }
    }

    [Fact]
    public async Task ScopeFollowsTheRequestAndNeverLeaksOutOfIt()
    {
        var store = new ApiTestApp.MockStore();
        await using (var db = store.CreateDbContext())
        {
            db.AddRange(new Item { Id = 1, Code = "1", Name = "A", Unit = "UN" }, new Item { Id = 2, Code = "2", Name = "B", Unit = "UN" });
            await db.SaveChangesAsync();
        }
        async Task<int> Count() { await using var db = store.CreateDbContext(); return await db.Items.CountAsync(); }
        Assert.Equal(2, await Count());
        await Task.WhenAll(
            Task.Run(async () => { using var _ = AccessContext.Enter(AccessScope.Denied); await Task.Delay(5); Assert.Equal(0, await Count()); }),
            Task.Run(async () => { using var _ = AccessContext.Enter(new() { Items = [2] }); await Task.Delay(1); Assert.Equal(1, await Count()); }));
        using (AccessContext.Enter(AccessScope.Denied))
        {
            using (AccessContext.Unfiltered()) Assert.Equal(2, await Count());
            Assert.Equal(0, await Count());
        }
        Assert.Equal(2, await Count());
    }

    [Fact]
    public void FeatureNeedsItsReadPermissionAndPurchasingNeedsEverything()
    {
        Assert.Equal(Enum.GetValues<Feature>(), FeatureCatalog.All.Select(f => f.Feature));
        // Alterar sempre depende de consultar.
        Assert.All(FeatureCatalog.All, f => Assert.Equal(f.Edit, f.Requires != null));
        AccessScope With(bool complete, params Feature[] features) => new() { Complete = complete, Features = features.ToHashSet() };
        Assert.False(With(true, Feature.StockEdit).Allows(Feature.StockEdit));
        Assert.True(With(false, Feature.StockEdit, Feature.StockView).Allows(Feature.StockEdit));
        Feature[] purchasing = [Feature.PurchasingView, Feature.PurchasingEdit, Feature.PurchasingApprove];
        Assert.All(purchasing, f => Assert.False(With(false, purchasing).Allows(f)));
        Assert.All(purchasing, f => Assert.True(With(true, purchasing).Allows(f)));
        Assert.All(Enum.GetValues<Feature>(), f => Assert.False(AccessScope.Denied.Allows(f)));
    }

    private static IEnumerable<string> Sources() =>
        Directory.EnumerateFiles(Path.GetFullPath("../../../../../backend", AppContext.BaseDirectory), "*.cs", SearchOption.AllDirectories)
            .Where(f => !Regex.IsMatch(f, @"[\\/](Migrations|obj|bin)[\\/]"));
}
