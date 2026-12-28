using Microsoft.EntityFrameworkCore;
using Fiora.Domain.Entities;
using Fiora.Services.Implementatios;
using Fiora.Services.Import;
using Fiora.Services.Replenishment;
using Xunit;

namespace Fiora.Consumption.Tests;

public class ProductTypeTests(ConsumptionDatabase database) : IClassFixture<ConsumptionDatabase>
{
    private static ItemFamily Family(string species, string subclass = "") => new(new(2026, 11, 30), species, "1 GERAL", subclass);

    [Theory]
    [InlineData("SORO FISIOLOGICO 0,9% 500ML", true)]
    [InlineData("CLORETO DE SODIO 0,9% 100 ML SISTEMA FECHADO", true)]
    [InlineData("SF 0,9% 250ML", true)]
    [InlineData("AGUA DESTILADA 500ML", true)]
    [InlineData("GLICOSE 5% 1.000 ML", true)]
    [InlineData("RINGER C/ LACTATO 1L", true)]
    [InlineData("CLORETO DE SODIO 0,9% 10ML", false)]
    [InlineData("AGUA PARA INJECAO 10ML", false)]
    [InlineData("GLICOSE 50% 10ML", false)]
    [InlineData("EQUIPO PARA SORO", false)]
    [InlineData("DIPIRONA 500MG/ML 2ML", false)]
    public void SolutionNeedsTheWordAndAtLeast100Milliliters(string name, bool solution) =>
        Assert.Equal(solution, ProductTypeRules.IsSolution(name));

    [Theory]
    [InlineData("SORO 0,5 L", 500)]
    [InlineData("GLICOSE 5% 1.000ML", 1000)]
    [InlineData("FENTANILA 50MCG/ML 10ML", 10)]
    [InlineData("BOLSA 2 LITROS", 2000)]
    public void VolumeReadsMillilitersAndLiters(string name, decimal volume) => Assert.Equal(volume, ProductTypeRules.Volume(name));

    [Fact]
    public void MvSpeciesDecidesFirstAndTheSolutionByNameAsksForConfirmation()
    {
        Assert.Equal(new ProductTypeSuggestion(ProductKind.Medication, null, TypeBasis.Species),
            ProductTypeRules.Suggest("DIPIRONA 500MG/ML 2ML", Family("12 MEDICAMENTOS")));
        Assert.Equal(new ProductTypeSuggestion(ProductKind.Material, null, TypeBasis.Species),
            ProductTypeRules.Suggest("LUVA DE PROCEDIMENTO M", Family("1 MATERIAL HOSPITALAR")));
        var soro = ProductTypeRules.Suggest("SORO FISIOLOGICO 0,9% 500ML", Family("12 MEDICAMENTOS"));
        Assert.Equal((ProductKind.Solution, TypeBasis.Name, true), (soro.Kind, soro.Basis, soro.Review));
        Assert.Equal(new ProductTypeSuggestion(ProductKind.Solution, null, TypeBasis.Species),
            ProductTypeRules.Suggest("PLASMA 500ML", Family("12 MEDICAMENTOS", "7 SOROS")));
        Assert.Equal(new ProductTypeSuggestion(null, null, TypeBasis.None),
            ProductTypeRules.Suggest("MONITOR MULTIPARAMETRICO", Family("9 MATERIAL PERMANENTE")));
    }

    [Fact]
    public void WithoutMvSpeciesTheNameDecidesAndAsksForConfirmation()
    {
        Assert.Equal(new ProductTypeSuggestion(ProductKind.Material, null, TypeBasis.Name), ProductTypeRules.Suggest("CATETER VENOSO 20G"));
        Assert.Equal(new ProductTypeSuggestion(ProductKind.Material, null, TypeBasis.Name), ProductTypeRules.Suggest("LUVAS DE PROCEDIMENTO"));
        // "LUVA" no meio da palavra não é material, e o nome do remédio vale mais que o do material.
        Assert.Equal(new ProductTypeSuggestion(ProductKind.Medication, null, TypeBasis.Name), ProductTypeRules.Suggest("FLUVASTATINA 40MG"));
        Assert.Equal(new ProductTypeSuggestion(ProductKind.Medication, ProductSpecies.HighAlert, TypeBasis.Name), ProductTypeRules.Suggest("SERINGA P/ INSULINA 1ML"));
        Assert.True(ProductTypeRules.Suggest("OMEPRAZOL 40MG") is { Kind: ProductKind.Medication, Basis: TypeBasis.Name, Review: true });
        Assert.Equal(new ProductTypeSuggestion(null, null, TypeBasis.None), ProductTypeRules.Suggest("DIETA ENTERAL 1L"));
        // Espécie do MV que não diz o tipo só recebe sugestão com termo conhecido no nome.
        Assert.Equal(new ProductTypeSuggestion(null, null, TypeBasis.None), ProductTypeRules.Suggest("DETERGENTE ENZIMATICO", Family("2 PRODUTO QUIMICO")));
        Assert.Equal(new ProductTypeSuggestion(ProductKind.Material, null, TypeBasis.Name), ProductTypeRules.Suggest("PAPEL TOALHA", Family("2 PRODUTO QUIMICO")));
    }

    [Theory]
    [InlineData("12 MEDICAMENTOS", "16 HEMODIALISE", PurchaseStockRole.Hemodialysis)]
    [InlineData("79 DIETAS ENTERAIS", "", PurchaseStockRole.Nutrition)]
    [InlineData("25 EQUIP COPA / NUTRICAO PERMANENTE", "", null)]
    [InlineData("1 MATERIAL HOSPITALAR", "", null)]
    public void MvSpeciesPointsToTheSectorStock(string species, string subclass, PurchaseStockRole? sector) =>
        Assert.Equal(sector, ProductTypeRules.SectorOf(species, subclass));

    [Theory]
    // Morfina também é de alta vigilância: vale o controlado.
    [InlineData("MORFINA 10MG/ML 1ML", ProductSpecies.Controlled)]
    [InlineData("FENTANILA 50MCG/ML 10ML", ProductSpecies.Controlled)]
    [InlineData("MIDAZOLAM 5MG/ML 3ML", ProductSpecies.Controlled)]
    [InlineData("VANCOMICINA 500MG", ProductSpecies.Antibiotic)]
    [InlineData("FLUCONAZOL 2MG/ML 100ML", ProductSpecies.Antifungal)]
    [InlineData("ACICLOVIR 250MG", ProductSpecies.Antiviral)]
    [InlineData("HEPARINA 5.000UI/ML", ProductSpecies.HighAlert)]
    [InlineData("REMIFENTANIL 2MG", ProductSpecies.Controlled)]
    [InlineData("OMEPRAZOL 40MG", null)]
    public void SpeciesComesFromTheName(string name, ProductSpecies? species) =>
        Assert.Equal(species, ProductTypeRules.Suggest(name).Species);

    [Fact]
    public void MvSubclassMarksControlledAndMaterialHasNoSpecies()
    {
        Assert.Equal(ProductSpecies.Controlled, ProductTypeRules.Suggest("PRODUTO X 1MG",
            Family("12 MEDICAMENTOS", "4 PSICOTROPICOS")).Species);
        Assert.Null(ProductTypeRules.Suggest("TUBO ENDOTRAQUEAL MORFINA", Family("1 MATERIAL HOSPITALAR")).Species);
    }

    [Fact]
    public void SavedTypeWinsAndSpeciesOutOfReplenishmentOrDirectSupplyLeaveTheList()
    {
        const int controlled = 1, antibiotic = 2, custom = 40;
        IReadOnlySet<int> outside = new HashSet<int> { controlled, custom };
        ItemClassification Saved(params int[] species) => new() { Kind = ProductKind.Medication, TypeId = 9, SpeciesLinks = [.. species.Select(s => new ItemSpecies { SpeciesId = s })] };
        ResolvedType Resolve(ItemClassification? saved, string name = "OMEPRAZOL 40MG", bool direct = false) =>
            ProductTypeRules.Resolve(saved, name, null, direct, outside);

        var resolved = Resolve(Saved(antibiotic));
        Assert.Equal((ProductKind.Medication, 9, TypeBasis.Saved, false), (resolved.Kind, resolved.TypeId, resolved.Basis, resolved.Excluded));
        Assert.Equal([antibiotic], resolved.Species);
        // Uma espécie marcada como fora tira o produto, mesmo com outras que entram; vale também para espécie criada na tela.
        Assert.True(Resolve(Saved(antibiotic, controlled)).Excluded);
        Assert.True(Resolve(Saved(antibiotic, custom)).Excluded);
        var suggested = Resolve(null, "MORFINA 10MG/ML");
        Assert.True(suggested.Excluded);
        Assert.Equal([controlled], suggested.Species);
        var direct = Resolve(null, direct: true);
        Assert.True(direct is { Excluded: true, OutBySpecies: false });
        // Quem gravou medicamento sem espécie decidiu que não é controlado.
        Assert.False(Resolve(Saved(), "MORFINA 10MG/ML").Excluded);
        // Linha de versão anterior às tabelas: o tipo vem da coluna antiga.
        Assert.Equal(CatalogType.IdOf(ProductKind.Solution), Resolve(new ItemClassification { Kind = ProductKind.Solution }).TypeId);
    }

    [Theory]
    [InlineData("CENTRO CIRURGICO", SectorGroup.Surgical)]
    [InlineData("C.CIRURGICO", SectorGroup.Surgical)]
    [InlineData("KIT CESAREA", SectorGroup.Surgical)]
    [InlineData("KIT DE CIRURGIA", SectorGroup.Surgical)]
    [InlineData("PARTO NORMAL", SectorGroup.Surgical)]
    [InlineData("CLINICA CIRURGICA", SectorGroup.Clinical)]
    [InlineData("UTI ADULTO", SectorGroup.Clinical)]
    [InlineData("HEMODIALISE", SectorGroup.Clinical)]
    [InlineData("FARMACIA CENTRAL", SectorGroup.Support)]
    [InlineData("ALMOXARIFADO", SectorGroup.Support)]
    [InlineData("HIGIENIZACAO", SectorGroup.Support)]
    public void SectorGroupFollowsThePharmacyFlow(string sector, SectorGroup group) => Assert.Equal(group, ConsumptionSectors.GroupOf(sector));

    [Fact]
    public void SectorConsumptionGoesToTheLinkedPharmacyStock()
    {
        Assert.Equal("997", ConsumptionSectors.Destination("UTI ADULTO", true, true, []));
        Assert.Null(ConsumptionSectors.Destination("UTI ADULTO", false, true, []));
        Assert.Equal("998", ConsumptionSectors.Destination("CENTRO CIRURGICO", true, true, []));
        // Centro cirúrgico é a exceção do 997: sem vínculo ao 998, o consumo não vai para a farmácia central.
        Assert.Null(ConsumptionSectors.Destination("CENTRO CIRURGICO", true, false, []));
        Assert.Null(ConsumptionSectors.Destination("ALMOXARIFADO", true, true, []));
        // Setor com estoque próprio vinculado ao produto se abastece dele.
        Assert.Null(ConsumptionSectors.Destination("HEMODIALISE", true, false, ["Hemodiálise"]));
        Assert.Null(ConsumptionSectors.Destination("CME", true, false, ["Central de Esterilização"]));
        Assert.Equal("997", ConsumptionSectors.Destination("HEMODIALISE", true, false, ["Nutrição"]));
    }

    /// <summary>Gravação do painel, lote, desfazer e cadastro de tipos, espécies e grupos no PostgreSQL.</summary>
    [PostgresFact]
    public async Task SavesClassifiesInBulkAndUndoes()
    {
        await database.ClearAsync();
        await using (var db = database.CreateDbContext())
        {
            db.Items.AddRange(
                new Item { Code = "0001", Name = "SORO FISIOLOGICO 0,9% 500ML", Unit = "FR" },
                new Item { Code = "0002", Name = "MORFINA 10MG", Unit = "AMP" },
                new Item { Code = "0003", Name = "DIETA DE TESTE", Unit = "UN" });
            await db.SaveChangesAsync();
        }
        var service = new ProductCatalogService(database, new StockProductSettings(database, TimeProvider.System), TimeProvider.System);
        var token = CancellationToken.None;
        var group = await service.SaveGroupAsync(null, new("Via " + Guid.NewGuid().ToString("N")[..8]), "farmacia", token);
        var species = await service.SaveSpeciesAsync(null, new("Oral " + Guid.NewGuid().ToString("N")[..8], group), "farmacia", token);
        var page = await service.PageAsync(new(), 40, token);
        Assert.Equal(["0003", "0002", "0001"], page.Codes);

        // Dar uma espécie a quem só tinha sugestão grava também o tipo e a espécie sugeridos; sem tipo, fica de fora.
        var input = new BulkInput(page.ItemIds, BulkAction.AddSpecies, Species: [species]);
        Assert.Equal(new BulkResult(2, 0, 1, 2), await service.BulkAsync(input, false, "farmacia", token));
        var done = await service.BulkAsync(input, true, "farmacia", token);
        var morfina = (await service.ProductAsync("0002", token))!;
        Assert.Equal([CatalogSpecies.IdOf(ProductSpecies.Controlled), species], morfina.Product.Species);
        Assert.True(morfina.Product.Excluded);

        // Quem foi alterado depois não volta com o desfazer.
        await service.SaveAsync(morfina.Product.ItemId, new(morfina.Settings, morfina.Product.TypeId, [species], RestockMode.OnDemand, morfina.ClassifiedAt), "outra", null, token);
        Assert.Equal(new BulkUndone(1, 1), await service.UndoAsync(done.Undo!, "farmacia", token));
        Assert.Equal(TypeBasis.Name, (await service.ProductAsync("0001", token))!.Product.Basis);
        morfina = (await service.ProductAsync("0002", token))!;
        Assert.Equal((RestockMode.OnDemand, false, "outra"), (morfina.Product.Restock, morfina.Product.Excluded, morfina.ClassifiedBy));

        // Leitura velha não passa por cima de quem gravou no meio.
        Assert.Equal(409, (await Assert.ThrowsAsync<CatalogRefused>(() => service.SaveAsync(morfina.Product.ItemId,
            new(morfina.Settings, 1, [], RestockMode.Automatic, null), "farmacia", null, token))).Status);
        Assert.Equal(409, (await Assert.ThrowsAsync<CatalogRefused>(() => service.RemoveSpeciesAsync(species, token))).Status);
    }
}
