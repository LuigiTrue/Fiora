using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;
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

    [Fact]
    public async Task ClassifyingKeepsTheOldColumnsAndTheNewTablesTogether()
    {
        await using (var db = new AppDbContext(options))
        {
            var row = new ItemClassification { ItemId = 7, UpdatedBy = "teste" };
            row.Classify(ProductKind.Medication, ProductSpecies.Controlled);
            db.ItemClassifications.Add(row);
            await db.SaveChangesAsync();
        }
        async Task Check(ProductKind kind, ProductSpecies? species)
        {
            await using var db = new AppDbContext(options);
            var row = await db.ItemClassifications.SingleAsync();
            Assert.Equal((kind, species, CatalogType.IdOf(kind)), (row.Kind, row.Species, row.TypeId));
            int[] expected = species is ProductSpecies s ? [CatalogSpecies.IdOf(s)] : [];
            Assert.Equal(expected, await db.Set<ItemSpecies>().Where(l => l.ItemId == 7).Select(l => l.SpeciesId).ToArrayAsync());
        }
        async Task Change(ProductKind kind, ProductSpecies? species)
        {
            await using var db = new AppDbContext(options);
            (await db.ItemClassifications.Include(c => c.SpeciesLinks).SingleAsync()).Classify(kind, species);
            await db.SaveChangesAsync();
            await Check(kind, species);
        }
        await Check(ProductKind.Medication, ProductSpecies.Controlled);
        await Change(ProductKind.Medication, ProductSpecies.HighAlert);
        await Change(ProductKind.Solution, ProductSpecies.HighAlert);
        await Change(ProductKind.Material, null);
        await Change(ProductKind.Medication, ProductSpecies.Antibiotic);
        // Sem tipo gravado, não sobra espécie.
        await using var last = new AppDbContext(options);
        last.ItemClassifications.Remove(await last.ItemClassifications.Include(c => c.SpeciesLinks).SingleAsync());
        await last.SaveChangesAsync();
        Assert.Empty(await last.Set<ItemSpecies>().ToListAsync());
    }
}
