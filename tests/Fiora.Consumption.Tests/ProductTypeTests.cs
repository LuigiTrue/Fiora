using Microsoft.EntityFrameworkCore;
using Fiora.Domain.Entities;
using Fiora.Services.Import;
using Fiora.Services.Replenishment;
using Xunit;

namespace Fiora.Consumption.Tests;

public class ProductTypeTests(ConsumptionDatabase database) : IClassFixture<ConsumptionDatabase>
{
    private static ItemFamily Family(string species, string subclass = "") => new(new(2026, 11, 30), species, "1 GERAL", subclass, null);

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
            ProductTypeRules.Suggest("DIPIRONA 500MG/ML 2ML", ItemType.CommonMedication, Family("12 MEDICAMENTOS")));
        Assert.Equal(new ProductTypeSuggestion(ProductKind.Material, null, TypeBasis.Species),
            ProductTypeRules.Suggest("LUVA DE PROCEDIMENTO M", ItemType.CommonMedication, Family("1 MATERIAL HOSPITALAR")));
        var soro = ProductTypeRules.Suggest("SORO FISIOLOGICO 0,9% 500ML", ItemType.CommonMedication, Family("12 MEDICAMENTOS"));
        Assert.Equal((ProductKind.Solution, TypeBasis.Name, true), (soro.Kind, soro.Basis, soro.Review));
        Assert.Equal(new ProductTypeSuggestion(ProductKind.Solution, null, TypeBasis.Species),
            ProductTypeRules.Suggest("PLASMA 500ML", ItemType.CommonMedication, Family("12 MEDICAMENTOS", "7 SOROS")));
        Assert.Equal(new ProductTypeSuggestion(null, null, TypeBasis.None),
            ProductTypeRules.Suggest("MONITOR MULTIPARAMETRICO", ItemType.CommonMedication, Family("9 MATERIAL PERMANENTE")));
    }

    [Fact]
    public void WithoutMvSpeciesTheCatalogCategoryAndThenTheNameDecide()
    {
        Assert.Equal(new ProductTypeSuggestion(ProductKind.Material, null, TypeBasis.Catalog),
            ProductTypeRules.Suggest("CATETER VENOSO 20G", ItemType.MedicalSupplies));
        Assert.Equal(new ProductTypeSuggestion(ProductKind.Medication, null, TypeBasis.Catalog),
            ProductTypeRules.Suggest("OMEPRAZOL 40MG", ItemType.MedicationsAndPharmaceuticalSolutions));
        var common = ProductTypeRules.Suggest("OMEPRAZOL 40MG", ItemType.CommonMedication);
        Assert.Equal((ProductKind.Medication, TypeBasis.Name, true), (common.Kind, common.Basis, common.Review));
        Assert.Equal(new ProductTypeSuggestion(ProductKind.Material, null, TypeBasis.Name), ProductTypeRules.Suggest("SERINGA 10ML", ItemType.Material));
        Assert.Equal(new ProductTypeSuggestion(null, null, TypeBasis.None), ProductTypeRules.Suggest("DIETA ENTERAL 1L", ItemType.ClinicalNutritionAndFormulas));
    }

    [Theory]
    // O catálogo marca morfina como alta vigilância antes de controlado; a reposição a trata como controlada.
    [InlineData("MORFINA 10MG/ML 1ML", ItemType.HighAlertMedication, ProductSpecies.Controlled)]
    [InlineData("FENTANILA 50MCG/ML 10ML", ItemType.MedicationsAndPharmaceuticalSolutions, ProductSpecies.Controlled)]
    [InlineData("MIDAZOLAM 5MG/ML 3ML", ItemType.Controlled, ProductSpecies.Controlled)]
    [InlineData("VANCOMICINA 500MG", ItemType.MedicationsAndPharmaceuticalSolutions, ProductSpecies.Antibiotic)]
    [InlineData("FLUCONAZOL 2MG/ML 100ML", ItemType.CommonMedication, ProductSpecies.Antifungal)]
    [InlineData("ACICLOVIR 250MG", ItemType.CommonMedication, ProductSpecies.Antiviral)]
    [InlineData("HEPARINA 5.000UI/ML", ItemType.HighAlertMedication, ProductSpecies.HighAlert)]
    [InlineData("REMIFENTANIL 2MG", ItemType.CommonMedication, ProductSpecies.Controlled)]
    [InlineData("OMEPRAZOL 40MG", ItemType.CommonMedication, null)]
    public void SpeciesComesFromCatalogNameAndMv(string name, ItemType type, ProductSpecies? species) =>
        Assert.Equal(species, ProductTypeRules.Suggest(name, type).Species);

    [Fact]
    public void MvSubclassMarksControlledAndMaterialHasNoSpecies()
    {
        Assert.Equal(ProductSpecies.Controlled, ProductTypeRules.Suggest("PRODUTO X 1MG", ItemType.MedicationsAndPharmaceuticalSolutions,
            Family("12 MEDICAMENTOS", "4 PSICOTROPICOS")).Species);
        Assert.Null(ProductTypeRules.Suggest("TUBO ENDOTRAQUEAL MORFINA", ItemType.Material).Species);
    }

    [Fact]
    public void SavedTypeWinsAndControlledOrDirectSupplyLeaveTheList()
    {
        var saved = new ItemClassification { Kind = ProductKind.Solution };
        var resolved = ProductTypeRules.Resolve(saved, "OMEPRAZOL 40MG", ItemType.CommonMedication, null, false);
        Assert.Equal((ProductKind.Solution, (ProductSpecies?)null, TypeBasis.Saved, false), (resolved.Kind, resolved.Species, resolved.Basis, resolved.Excluded));
        Assert.True(ProductTypeRules.Resolve(null, "MORFINA 10MG/ML", ItemType.HighAlertMedication, null, false).Excluded);
        Assert.True(ProductTypeRules.Resolve(null, "OMEPRAZOL 40MG", ItemType.CommonMedication, null, true).Excluded);
        // Quem gravou medicamento sem espécie decidiu que não é controlado.
        Assert.False(ProductTypeRules.Resolve(new ItemClassification { Kind = ProductKind.Medication }, "MORFINA 10MG/ML",
            ItemType.HighAlertMedication, null, false).Excluded);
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

    [PostgresFact]
    public async Task SavesConfirmsAndRemovesTypes()
    {
        await database.ClearAsync();
        await using (var db = database.CreateDbContext())
        {
            db.Items.AddRange(
                new Item { Code = "0001", Name = "SORO FISIOLOGICO 0,9% 500ML", Unit = "FR", ItemType = ItemType.CommonMedication },
                new Item { Code = "0002", Name = "OMEPRAZOL 40MG", Unit = "FA", ItemType = ItemType.CommonMedication },
                new Item { Code = "0003", Name = "MONITOR", Unit = "UN", ItemType = ItemType.UnconfirmedUse },
                new Item { Code = "0004", Name = "ANTIGO", Unit = "UN", ItemType = ItemType.CommonMedication, IsActive = false });
            await db.SaveChangesAsync();
        }
        var service = new ProductTypeService(database, TimeProvider.System);
        var token = CancellationToken.None;
        var catalog = await service.ReadAsync(true, token);
        Assert.Equal(["0003", "0002", "0001"], catalog.Products.Select(p => p.Code));
        var soro = catalog.Products.Single(p => p.Code == "0001");
        Assert.Equal((ProductKind.Solution, TypeBasis.Name, true), (soro.Kind!.Value, soro.Basis, soro.Review));

        // Confirmar grava a sugestão; o produto sem sugestão fica de fora.
        Assert.Equal(2, await service.ConfirmAsync(catalog.Products.Select(p => p.ItemId).ToArray(), "farmacia", token));
        Assert.Equal(0, await service.ConfirmAsync(catalog.Products.Select(p => p.ItemId).ToArray(), "farmacia", token));
        catalog = await service.ReadAsync(true, token);
        Assert.All(catalog.Products.Where(p => p.Code != "0003"), p => Assert.Equal((TypeBasis.Saved, false, "farmacia"), (p.Basis, p.Review, p.UpdatedBy)));

        var omeprazol = catalog.Products.Single(p => p.Code == "0002");
        Assert.True(await service.SaveAsync(omeprazol.ItemId, new(ProductKind.Medication, ProductSpecies.Antibiotic), "outra", token));
        Assert.False(await service.SaveAsync(999_999, new(ProductKind.Medication, null), "outra", token));
        await using (var db = database.CreateDbContext())
        {
            var row = await db.ItemClassifications.SingleAsync(c => c.ItemId == omeprazol.ItemId);
            Assert.Equal((ProductKind.Medication, ProductSpecies.Antibiotic, "outra"), (row.Kind, row.Species!.Value, row.UpdatedBy));
        }

        // Tipo vazio apaga o gravado e volta à sugestão.
        Assert.True(await service.SaveAsync(omeprazol.ItemId, new(null, null), "outra", token));
        omeprazol = (await service.ReadAsync(true, token)).Products.Single(p => p.Code == "0002");
        Assert.Equal((ProductKind.Medication, TypeBasis.Name, (string?)null), (omeprazol.Kind!.Value, omeprazol.Basis, omeprazol.UpdatedBy));

        await using var read = database.CreateDbContext();
        var resolved = await ProductTypeService.ResolveAsync(read, [soro.ItemId, omeprazol.ItemId], token);
        Assert.Equal(TypeBasis.Saved, resolved[soro.ItemId].Basis);
        Assert.Equal(TypeBasis.Name, resolved[omeprazol.ItemId].Basis);
    }

    /// <summary>A tela recebe só o começo da lista; contagens e códigos a confirmar vêm completos.</summary>
    [Fact]
    public void PageFiltersOnTheServerAndKeepsFullCounts()
    {
        static ProductTypeRow Row(int id, string code, string name, ProductKind? kind, TypeBasis basis, string[] stocks,
            ProductSpecies? species = null, bool direct = false) =>
            new(id, code, name, "UN", kind, species, basis, basis is TypeBasis.Name or TypeBasis.None, new(kind, species, basis), stocks, direct, null, null, null);
        var catalog = new ProductTypeCatalog([
            Row(1, "0001", "Água destilada 500 ML", ProductKind.Solution, TypeBasis.Name, ["997"]),
            Row(2, "0002", "Morfina 10 MG", ProductKind.Medication, TypeBasis.Name, ["997"], ProductSpecies.Controlled),
            Row(3, "0003", "Produto sem tipo", null, TypeBasis.None, ["1059"]),
            Row(4, "0004", "Luva", ProductKind.Material, TypeBasis.Saved, ["998"]),
            Row(5, "0005", "Avental", ProductKind.Material, TypeBasis.Name, ["2210"]),
            Row(6, "0006", "Dipirona 500 MG", ProductKind.Medication, TypeBasis.Species, ["997"], direct: true),
        ], true);

        // Sem lista pedida, abre nos que faltam confirmar, só dos estoques da reposição.
        var page = catalog.Page(null, false, null, 2);
        Assert.Equal((ProductTypeView.Review, 3, 5), (page.View, page.Total, page.Scope));
        Assert.Equal([1, 2], page.Products.Select(p => p.ItemId));
        Assert.Equal([1, 2], page.Confirmable);
        Assert.Equal(new ProductTypeCounts(0, 1, 1, 2, 3), page.Counts);

        Assert.Equal([2, 6], catalog.Page(ProductTypeView.Excluded, false, null, 40).Products.Select(p => p.ItemId));
        Assert.Equal([4], catalog.Page(ProductTypeView.Saved, false, "", 40).Products.Select(p => p.ItemId));
        Assert.Equal(6, catalog.Page(ProductTypeView.All, true, null, 40).Total);
        Assert.Equal([1], catalog.Page(ProductTypeView.All, true, "agua dest", 40).Products.Select(p => p.ItemId));
        Assert.Empty(catalog.Page(ProductTypeView.All, true, null, 40).Confirmable);

        // Nada a confirmar: abre em todos.
        var done = new ProductTypeCatalog([.. catalog.Products.Where(p => !p.Review)], false).Page(null, false, null, 40);
        Assert.Equal((ProductTypeView.All, 2, false), (done.View, done.Total, done.Editable));
    }
}
