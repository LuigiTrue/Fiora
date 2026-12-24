using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Models.Analytics;
using Fiora.Services.Replenishment;
using Xunit;

namespace Fiora.Consumption.Tests;

/// <summary>Tabelas de tipos e espécies: o ponto de partida e a gravação junto com as colunas antigas.</summary>
public class ProductCatalogTests
{
    private readonly DbContextOptions<AppDbContext> options =
        new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;

    [Fact]
    public async Task StartsWithTheTypesAndSpeciesTheSystemAlreadyUsed()
    {
        await using var db = new AppDbContext(options);
        await db.Database.EnsureCreatedAsync();
        var types = await db.Set<CatalogType>().ToDictionaryAsync(t => t.Id);
        var species = await db.Set<CatalogSpecies>().ToDictionaryAsync(s => s.Id);
        var groups = await db.Set<CatalogSpeciesGroup>().OrderBy(g => g.Order).ToListAsync();
        // Os códigos antigos levam ao registro certo: a cópia da migration depende disso.
        Assert.Equal(Enum.GetValues<ProductKind>(), types.Values.OrderBy(t => t.Id).Select(t => t.Kind));
        Assert.All(Enum.GetValues<ProductKind>(), kind => Assert.Equal(kind, types[CatalogType.IdOf(kind)].Kind));
        Assert.Equal(["Controlado", "Antibiótico", "Antifúngico", "Antiviral", "Alta vigilância"],
            Enum.GetValues<ProductSpecies>().Select(s => species[CatalogSpecies.IdOf(s)].Name));
        // Só o controlado sai da Reposição, como na regra atual.
        Assert.Equal(CatalogSpecies.IdOf(ProductSpecies.Controlled), Assert.Single(species.Values, s => !s.InReplenishment).Id);
        Assert.Equal(["Controle", "Segurança", "Classe terapêutica", "Mecanismo de ação"], groups.Select(g => g.Name));
        Assert.All(species.Values, s => Assert.Contains(groups, g => g.Id == s.GroupId));
        // A chave sem acento é a que impede nomes repetidos.
        Assert.All(types.Values.Select(t => (t.Name, t.Key)).Concat(species.Values.Select(s => (s.Name, s.Key))).Concat(groups.Select(g => (g.Name, g.Key))),
            x => Assert.Equal(Plain(x.Name), x.Key));
        static string Plain(string name) => string.Concat(name.Normalize(NormalizationForm.FormD)
            .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)).ToUpperInvariant();
    }

    /// <summary>A fonte são tipo e espécies; as colunas antigas seguem junto para a versão anterior funcionar no mesmo banco.</summary>
    [Fact]
    public async Task ClassifyingWritesEverySpeciesAndMirrorsTheOldColumns()
    {
        await using (var db = new AppDbContext(options))
        {
            var row = new ItemClassification { ItemId = 7, UpdatedBy = "teste" };
            row.Classify(1, ProductKind.Medication, [2, 40, 1]);
            db.ItemClassifications.Add(row);
            await db.SaveChangesAsync();
        }
        async Task Check(int typeId, ProductKind kind, ProductSpecies? old, params int[] species)
        {
            await using var db = new AppDbContext(options);
            var row = await db.ItemClassifications.SingleAsync();
            Assert.Equal((typeId, kind, old), (row.TypeId!.Value, row.Kind, row.Species));
            Assert.Equal(species, await db.Set<ItemSpecies>().Where(l => l.ItemId == 7).OrderBy(l => l.SpeciesId).Select(l => l.SpeciesId).ToArrayAsync());
        }
        async Task Change(int typeId, ProductKind kind, params int[] species)
        {
            await using var db = new AppDbContext(options);
            (await db.ItemClassifications.Include(c => c.SpeciesLinks).SingleAsync()).Classify(typeId, kind, species);
            await db.SaveChangesAsync();
        }
        // O controlado tem prioridade na coluna antiga: é ele que tira o produto da reposição.
        await Check(1, ProductKind.Medication, ProductSpecies.Controlled, 1, 2, 40);
        await Change(12, ProductKind.Medication, 40, 5);
        await Check(12, ProductKind.Medication, ProductSpecies.HighAlert, 5, 40);
        // Material também pode ter espécie; a versão anterior não aceita, então a coluna dela fica vazia.
        await Change(3, ProductKind.Material, 5, 40);
        await Check(3, ProductKind.Material, null, 5, 40);
        await Change(2, ProductKind.Solution);
        await Check(2, ProductKind.Solution, null);
        await using var last = new AppDbContext(options);
        last.ItemClassifications.Remove(await last.ItemClassifications.Include(c => c.SpeciesLinks).SingleAsync());
        await last.SaveChangesAsync();
        Assert.Empty(await last.Set<ItemSpecies>().ToListAsync());
    }

    private static CatalogProduct Product(int id, int? type, int[] species, TypeBasis basis = TypeBasis.Saved, XyzCriticality? level = null,
        RestockMode restock = RestockMode.Automatic, string[]? stocks = null, bool excluded = false, int alerts = 0, bool active = true) =>
        new(id, id.ToString("D4"), $"Produto {id}", "UN", active, type, species, basis, null, level, restock, stocks?.FirstOrDefault(), stocks ?? [], excluded, alerts);

    [Fact]
    public void FiltersCombineAndSpeciesUseAnyInsideAGroupAndAllAcrossGroups()
    {
        // 1 e 2 no mesmo grupo; 3 em outro; 4 sem grupo ("Outras").
        var groups = new Dictionary<int, int?> { [1] = 10, [2] = 10, [3] = 20, [4] = null };
        CatalogProduct[] all =
        [
            Product(1, 1, [1, 3], level: XyzCriticality.Z, stocks: ["997"]), Product(2, 1, [2], stocks: ["2210"]),
            Product(3, 3, [], TypeBasis.Name, restock: RestockMode.OnDemand, stocks: ["1059", "2210"]), Product(4, null, [], TypeBasis.None, alerts: 1),
            Product(5, 3, [2, 3, 4], excluded: true), Product(6, null, [], TypeBasis.None, active: false),
        ];
        int[] Ids(CatalogFilter filter) => filter.Apply(all, groups).Select(p => p.ItemId).ToArray();
        Assert.Equal([1, 2, 3, 4, 5, 6], Ids(new()));
        Assert.Equal([1, 2, 5], Ids(new(Species: [1, 2])));
        Assert.Equal([1, 5], Ids(new(Species: [1, 2, 3])));
        Assert.Equal([5], Ids(new(Species: [2, 3, 4])));
        Assert.Equal([3], Ids(new(TypeId: 3, NoSpecies: true)));
        // Espécie excluída que ficou num endereço antigo não esvazia a lista.
        Assert.Equal(6, Ids(new(Species: [99])).Length);
        Assert.Equal([1], Ids(new(Criticality: XyzCriticality.Z)));
        Assert.Equal([2, 3, 4, 5, 6], Ids(new(NoCriticality: true)));
        Assert.Equal([3], Ids(new(Restock: RestockMode.OnDemand)));
        Assert.Equal([2, 3], Ids(new(Stock: "2210")));
        Assert.Equal([1, 3], Ids(new(Stock: CatalogFilter.Supply)));
        Assert.Equal([3], Ids(new(Situation: ProductSituation.Review)));
        // Inativo sem tipo não é pendência de ninguém.
        Assert.Equal([4], Ids(new(Situation: ProductSituation.NoType)));
        Assert.Equal([4], Ids(new(Situation: ProductSituation.Alert)));
        Assert.Equal([5], Ids(new(Situation: ProductSituation.Excluded)));
        Assert.Equal([1, 2, 5], Ids(new(Situation: ProductSituation.Saved)));
        // Busca pelo código guarda os zeros e se combina com o resto.
        Assert.Equal([3], Ids(new("0003", TypeId: 3)));
        Assert.Empty(Ids(new("0003", TypeId: 1)));
    }

    [Fact]
    public void BulkChangesKeepTheSuggestedSpeciesAndSayWhoStaysOut()
    {
        var suggested = new Classified(1, [1], false);
        var saved = new Classified(1, [2, 40], true);
        var none = new Classified(null, [], false);
        void Expect((BulkEffect Effect, int TypeId, int[] Species) result, BulkEffect effect, int type, params int[] species)
        {
            Assert.Equal((effect, type), (result.Effect, result.TypeId));
            Assert.Equal(species, result.Species);
        }
        // O controlado sugerido continua controlado depois de ganhar outra espécie ou outro tipo.
        Expect(BulkRules.Apply(suggested, BulkAction.AddSpecies, null, [40]), BulkEffect.Changed, 1, 1, 40);
        Expect(BulkRules.Apply(suggested, BulkAction.SetType, 9, []), BulkEffect.Changed, 9, 1);
        Expect(BulkRules.Apply(suggested, BulkAction.SetType, 1, []), BulkEffect.Changed, 1, 1);
        Expect(BulkRules.Apply(suggested, BulkAction.Confirm, null, []), BulkEffect.Changed, 1, 1);
        Expect(BulkRules.Apply(saved, BulkAction.Confirm, null, []), BulkEffect.Same, 1, 2, 40);
        Expect(BulkRules.Apply(saved, BulkAction.SetType, 1, []), BulkEffect.Same, 1, 2, 40);
        Expect(BulkRules.Apply(saved, BulkAction.AddSpecies, null, [2]), BulkEffect.Same, 1, 2, 40);
        Expect(BulkRules.Apply(saved, BulkAction.AddSpecies, null, [2, 3]), BulkEffect.Changed, 1, 2, 40, 3);
        Expect(BulkRules.Apply(saved, BulkAction.RemoveSpecies, null, [40, 7]), BulkEffect.Changed, 1, 2);
        Expect(BulkRules.Apply(saved, BulkAction.RemoveSpecies, null, [7]), BulkEffect.Same, 1, 2, 40);
        Assert.Equal(BulkEffect.NoType, BulkRules.Apply(none, BulkAction.AddSpecies, null, [2]).Effect);
        Assert.Equal(BulkEffect.NoType, BulkRules.Apply(none, BulkAction.Confirm, null, []).Effect);
        Expect(BulkRules.Apply(none, BulkAction.SetType, 3, []), BulkEffect.Changed, 3);
    }

    [Theory]
    [InlineData("  Via   oral ", "Via oral", "VIA ORAL")]
    [InlineData("Cirúrgico", "Cirúrgico", "CIRURGICO")]
    [InlineData("   ", null, null)]
    [InlineData(null, null, null)]
    public void NamesAreTrimmedAndComparedWithoutAccents(string? typed, string? name, string? key)
    {
        Assert.Equal(name, TermName.Clean(typed));
        if (name != null) Assert.Equal(key, TermName.Key(name));
        Assert.Null(TermName.Clean(new string('a', TermName.Maximum + 1)));
    }
}
