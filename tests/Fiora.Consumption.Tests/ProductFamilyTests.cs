using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Models.Analytics;
using Fiora.Models.Purchasing;
using Fiora.Services.Implementatios;
using Fiora.Services.Intelligence;
using Fiora.Services.Purchasing;
using Fiora.Services.Replenishment;
using Xunit;

namespace Fiora.Consumption.Tests;

/// <summary>
/// Família sintética Midazolam 10 mg/2 mL: um mestre "(M)" e três filhos de fabricantes diferentes, com estoques e
/// consumos diferentes. Nenhum dado real: códigos e descrições foram inventados para o teste.
/// </summary>
public sealed class ProductFamilyTests(ConsumptionDatabase database) : IClassFixture<ConsumptionDatabase>
{
    private static readonly FamilyCandidate Master = new(1, "90001", "MIDAZOLAM 10MG/2ML INJ (M)", "AMP");
    private static readonly FamilyCandidate Cristalia = new(2, "90002", "MIDAZOLAM 10MG/2ML INJ CRISTALIA", "AMP");
    private static readonly FamilyCandidate Hipolabor = new(3, "90003", "Midazolam 5 mg/mL 2 mL sol. inj. Hipolabor", "amp");
    private static readonly FamilyCandidate Blau = new(4, "90004", "MIDAZOLAM 10 MG/2 ML AMPOLA BLAU", "AMPOLA");

    private sealed class Memory : IDbContextFactory<AppDbContext>
    {
        private readonly DbContextOptions<AppDbContext> options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        public AppDbContext CreateDbContext() => new(options);
    }

    [Fact]
    public void MidazolamChildrenAreSuggestedAndOtherPresentationsAreNot()
    {
        var items = new[]
        {
            Master, Cristalia, Hipolabor, Blau,
            new FamilyCandidate(5, "90005", "MIDAZOLAM 15MG/3ML INJ UNIAO QUIMICA", "AMP"),
            new FamilyCandidate(6, "90006", "MIDAZOLAM 10MG/2ML INJ CX C/ 50", "CX"),
            new FamilyCandidate(7, "90007", "MIDAZOLAM 50MG/10ML INJ", "AMP"),
            new FamilyCandidate(8, "90008", "DIPIRONA 500MG/ML 2ML INJ", "AMP"),
        };
        var matches = FamilyMatching.Suggest(items, new HashSet<(int, int)>(), new HashSet<int>());
        Assert.Equal([2, 3, 4], matches.Select(m => m.ItemId).Order());
        Assert.All(matches, m => Assert.Equal(1, m.MasterItemId));
        Assert.True(matches.Single(m => m.ItemId == 2).High);
        // "5 mg/mL 2 mL" chega a 10 mg: a mesma apresentação escrita de outro jeito.
        Assert.True(matches.Single(m => m.ItemId == 3).High);
        // Ampola não contradiz injetável, mas a forma fica para a pessoa conferir.
        var blau = matches.Single(m => m.ItemId == 4);
        Assert.False(blau.High);
        Assert.Contains("forma a conferir", blau.Evidence);
        Assert.Contains("unidade AMP", blau.Evidence);
    }

    [Fact]
    public async Task FamilyKindComesFromTheBestSourceAmongItsProducts()
    {
        await using var db = new Memory().CreateDbContext();
        db.Items.AddRange(new Item { Id = 1, Code = "000001", Name = "PRODUTO DE TESTE A (M)", Unit = "UN", ItemType = ItemType.CommonMedication },
            new Item { Id = 2, Code = "000002", Name = "PRODUTO DE TESTE A FABRICANTE", Unit = "UN", ItemType = ItemType.CommonMedication },
            new Item { Id = 3, Code = "000003", Name = "SORO DE TESTE 500ML", Unit = "FR", ItemType = ItemType.CommonMedication },
            new Item { Id = 4, Code = "000004", Name = "PRODUTO DE TESTE B", Unit = "UN", ItemType = ItemType.UnconfirmedUse });
        // O mestre só tem a sugestão pelo nome; o filho tem o tipo gravado.
        db.ItemClassifications.Add(new ItemClassification { ItemId = 2, Kind = ProductKind.Material, UpdatedBy = "teste" });
        await db.SaveChangesAsync();
        var family = ProductFamilies.From([(2, 1, "000002", "000001")]);
        var kinds = await ProductTypeService.FamilyKindsAsync(db, family, [1, 3, 4], default);
        Assert.Equal(new Dictionary<int, ProductKind?> { [1] = ProductKind.Material, [3] = ProductKind.Solution, [4] = null }, kinds);
        // Gravado no mestre, vale o dele.
        db.ItemClassifications.Add(new ItemClassification { ItemId = 1, Kind = ProductKind.Medication, UpdatedBy = "teste" });
        await db.SaveChangesAsync();
        Assert.Equal(ProductKind.Medication, (await ProductTypeService.FamilyKindsAsync(db, family, [1], default))[1]);
    }

    /// <summary>Filtro geral por tipo e espécie: o mestre segue a melhor fonte da família; cada filho, a própria classificação.</summary>
    [Fact]
    public async Task ClassificationForTheFilterUsesTheFamilyForTheMaster()
    {
        await using var db = new Memory().CreateDbContext();
        await db.Database.EnsureCreatedAsync();
        db.Items.AddRange(new Item { Id = 1, Code = "000001", Name = "PRODUTO DE TESTE A (M)", Unit = "UN", ItemType = ItemType.CommonMedication },
            new Item { Id = 2, Code = "000002", Name = "PRODUTO DE TESTE A FABRICANTE", Unit = "UN", ItemType = ItemType.CommonMedication },
            new Item { Id = 4, Code = "000004", Name = "PRODUTO DE TESTE B", Unit = "UN", ItemType = ItemType.UnconfirmedUse });
        db.ItemFamilyLinks.Add(new ItemFamilyLink { ItemId = 2, MasterItemId = 1, Status = FamilyLinkStatus.Confirmed });
        var saved = new ItemClassification { ItemId = 2, UpdatedBy = "teste" };
        saved.Classify(3, ProductKind.Material, [2, 5]);
        db.ItemClassifications.Add(saved);
        await db.SaveChangesAsync();
        var classes = await ProductClasses.LoadAsync(db, default);
        Assert.Equal(["000001 3 2,5", "000002 3 2,5", "000004  "], classes.Products.Select(p => $"{p.Code} {p.TypeId} {string.Join(',', p.Species)}"));
        // Só o que está em uso vira opção do filtro.
        Assert.Equal([3], classes.Types.Select(t => t.Id));
        Assert.Equal([2, 5], classes.Species.Select(s => s.Id).Order());
        Assert.Equal(classes.Species.Select(s => s.GroupId!.Value).Distinct().Order(), classes.Groups.Select(g => g.Id).Order());
    }

    [Fact]
    public void IncompatibleUnitNeverLinks()
    {
        Assert.Null(FamilyMatching.Score(Master, Cristalia with { Unit = "FR" }));
        Assert.Null(FamilyMatching.Score(Master, Cristalia with { Unit = "CX" }));
        Assert.True(FamilyMatching.SameUnit("AMP", "ampola"));
        Assert.False(FamilyMatching.SameUnit("UN", "CX"));
        Assert.False(FamilyMatching.SameUnit("", ""));
    }

    [Fact]
    public void DoseFormAndSizeConflictsAreNotSuggested()
    {
        Assert.Null(FamilyMatching.Score(Master, new(9, "1", "MIDAZOLAM 15MG/3ML INJ", "AMP")));
        Assert.Null(FamilyMatching.Score(Master, new(9, "1", "MIDAZOLAM 5MG/ML 10ML INJ", "AMP")));
        Assert.Null(FamilyMatching.Score(Master, new(9, "1", "MIDAZOLAM INJ GENERICO", "AMP")));
        Assert.Null(FamilyMatching.Score(Master, new(9, "1", "MIDAZOLAM 10MG/2ML CP", "AMP")));
        Assert.Null(FamilyMatching.Score(Master, new(9, "1", "MIDAZOLAM 10MG/2ML INJ (M)", "AMP")));
        Assert.Null(FamilyMatching.Score(Cristalia, Blau));
        // "(M)" também é o tamanho médio: filhos com tamanho não entram em família sugerida.
        var glove = new FamilyCandidate(10, "2", "LUVA PROCEDIMENTO (M)", "UN");
        Assert.Null(FamilyMatching.Score(glove, new(11, "3", "LUVA PROCEDIMENTO M", "UN")));
        Assert.Null(FamilyMatching.Score(glove, new(12, "4", "LUVA PROCEDIMENTO G", "UN")));
        Assert.True(FamilyMatching.IsMaster("Midazolam 10mg ( m ) "));
        Assert.Equal("MIDAZOLAM 10MG/2ML INJ", FamilyMatching.Normalize("Midazolam 10mg/2mL - Inj. (M)"));
    }

    [Fact]
    public void DecidedPairsAndLinkedChildrenAreNotSuggestedAgain()
    {
        var matches = FamilyMatching.Suggest([Master, Cristalia, Hipolabor, Blau], new HashSet<(int, int)> { (2, 1) }, new HashSet<int> { 3 });
        Assert.Equal(4, Assert.Single(matches).ItemId);
    }

    [Fact]
    public void ResolverMapsChildrenToTheMasterAndKeepsItemsWithoutFamily()
    {
        var families = ProductFamilies.From([(2, 1, "90002", "90001"), (3, 1, "90003", "90001"), (4, 1, "90004", "90001")]);
        Assert.Equal(1, families.MasterOf(3));
        Assert.Equal("90001", families.MasterOf("90004"));
        Assert.Equal(77, families.MasterOf(77));
        Assert.Equal("77", families.MasterOf("77"));
        Assert.Equal([1, 2, 3, 4], families.MembersOf(2).Order());
        Assert.Equal([77], families.MembersOf(77));
        Assert.True(families.IsChild(2) && !families.IsChild(1) && families.HasChildren(1));
        Assert.Equal([1, 2, 3, 4, 77], families.Expand([1, 77]).Order());
        Assert.True(ProductFamilies.None.IsEmpty);
    }

    [Fact]
    public void AbcMergesChildrenIntoOneMasterRowAndKeepsOtherProducts()
    {
        var month = new DateOnly(2026, 11, 1);
        AbcMonthSource Row(string code, decimal quantity, decimal? price) =>
            new(code, "Produto " + code, ItemType.MedicationsAndPharmaceuticalSolutions, month, quantity, true, "AMP", price, month);
        // As linhas dos filhos chegam com o código do mestre, como AnalyzeAsync entrega depois de ToMastersAsync.
        var result = AbcConsumptionDashboard.Calculate([Row("90001", 300, 2), Row("90001", 120, 3), Row("90001", 30, 4), Row("80001", 100, 1)],
            month, month);
        var master = result.Products.Single(p => p.Code == "90001");
        Assert.Equal(450m, master.Quantity);
        Assert.Equal(1080m, master.Value);
        Assert.Equal(2, result.Products.Count);
        Assert.Equal(100m, result.Products.Single(p => p.Code == "80001").Value);
        var partial = AbcConsumptionDashboard.Calculate([Row("90001", 300, 2), Row("90001", 120, null)], month, month);
        Assert.Contains("Preço indisponível em parte da família", partial.Products.Single().Months.Single().Issue);
    }

    [Fact]
    public async Task ManualLinksRefuseIncompatibleUnitsChainsAndSecondFamilies()
    {
        var factory = new Memory();
        await using (var db = factory.CreateDbContext())
        {
            db.Items.AddRange(
                new Item { Id = 1, Code = "90001", Name = Master.Name, Unit = "AMP" },
                new Item { Id = 2, Code = "90002", Name = Cristalia.Name, Unit = "AMP" },
                new Item { Id = 3, Code = "90003", Name = Hipolabor.Name, Unit = "amp" },
                new Item { Id = 4, Code = "90004", Name = Blau.Name, Unit = "AMPOLA" },
                new Item { Id = 5, Code = "90005", Name = "MIDAZOLAM 10MG/2ML INJ CX", Unit = "CX" },
                new Item { Id = 6, Code = "90006", Name = "CETAMINA 50MG/ML INJ (M)", Unit = "AMP" });
            await db.SaveChangesAsync();
        }
        var service = new ProductFamilyService(factory, TimeProvider.System);
        var before = await service.ReadAsync(default);
        Assert.Equal(2, before.Masters);
        Assert.Equal([2, 3, 4], before.Suggestions.Select(s => s.Item.ItemId).Order());

        Assert.Null(await service.ConfirmAsync(new(2, 1), "Farmácia", default));
        Assert.Null(await service.ConfirmAsync(new(3, 1), "Farmácia", default));
        Assert.Contains("Unidades diferentes", await service.ConfirmAsync(new(5, 1), "Farmácia", default));
        Assert.Contains("outra família", await service.ConfirmAsync(new(2, 6), "Farmácia", default));
        Assert.Contains("já é filho", await service.ConfirmAsync(new(4, 2), "Farmácia", default));
        Assert.Contains("já é mestre", await service.ConfirmAsync(new(1, 6), "Farmácia", default));
        Assert.Equal("Produto não encontrado.", await service.ConfirmAsync(new(99, 1), "Farmácia", default));
        Assert.Equal("Um produto não pode ser mestre de si mesmo.", await service.ConfirmAsync(new(1, 1), "Farmácia", default));

        var linked = await service.ReadAsync(default);
        Assert.Equal(2, linked.Linked);
        Assert.Equal([4], linked.Suggestions.Select(s => s.Item.ItemId));
        var family = Assert.Single(linked.Families);
        Assert.Equal(1, family.Master.ItemId);
        Assert.Equal("Farmácia", family.LastDecidedBy);

        // Desfazer tira o filho dos cálculos e o par não volta como sugestão.
        Assert.True(await service.RejectAsync(new(3, 1), "Farmácia", default));
        Assert.True(await service.RejectAsync(new(4, 1), "Farmácia", default));
        Assert.False(await service.RejectAsync(new(1, 1), "Farmácia", default));
        var undone = await service.ReadAsync(default);
        Assert.Equal(1, undone.Linked);
        Assert.Empty(undone.Suggestions);
        await using var check = factory.CreateDbContext();
        var families = await ProductFamilies.LoadAsync(check, default);
        Assert.Equal(1, families.MasterOf(2));
        Assert.Equal(3, families.MasterOf(3));
    }

    [PostgresFact]
    public async Task MidazolamFamilyIsOneProductInAbcXyzConsumptionAndPurchase()
    {
        await database.ClearAsync();
        var month = new DateOnly(2026, 11, 1);
        var reference = new DateOnly(2026, 12, 1);
        int master, plain;
        int[] children;
        await using (var db = database.CreateDbContext())
        {
            Item New(string code, string name) => new()
            {
                Code = code, Name = name, Unit = "AMP", CreatedAt = DateTime.UtcNow, ItemType = ItemType.MedicationsAndPharmaceuticalSolutions
            };
            var head = New("90001", Master.Name);
            var kids = new[] { New("90002", Cristalia.Name), New("90003", Hipolabor.Name), New("90004", Blau.Name) };
            var other = New("80001", "DIPIRONA 500MG/ML 2ML INJ");
            db.Items.AddRange([head, .. kids, other]);
            await db.SaveChangesAsync();
            var monthly = new[] { 300m, 120m, 30m };
            var daily = new[] { 10m, 4m, 1m };
            for (var i = 0; i < kids.Length; i++)
            {
                db.MonthlyConsumptions.Add(new() { ItemId = kids[i].Id, Year = month.Year, Month = month.Month, TotalQuantity = monthly[i],
                    IsComplete = true, RecordedDays = 30, ReportUnit = "AMP" });
                db.MonthlyItemPrices.Add(new() { ProductCode = kids[i].Code, ReferenceMonth = month, ReportMonth = month, UnitPurchasePrice = 2 + i });
                for (var day = 1; day <= 30; day++)
                    db.DailyConsumptions.Add(new() { ItemId = kids[i].Id, Date = month.AddDays(day - 1), Quantity = daily[i] });
            }
            db.MonthlyConsumptions.Add(new() { ItemId = other.Id, Year = month.Year, Month = month.Month, TotalQuantity = 100,
                IsComplete = true, RecordedDays = 30, ReportUnit = "AMP" });
            db.MonthlyItemPrices.Add(new() { ProductCode = other.Code, ReferenceMonth = month, ReportMonth = month, UnitPurchasePrice = 1 });
            for (var day = 1; day <= 30; day++)
                db.DailyConsumptions.Add(new() { ItemId = other.Id, Date = month.AddDays(day - 1), Quantity = 3 });
            await db.SaveChangesAsync();
            (master, children, plain) = (head.Id, kids.Select(k => k.Id).ToArray(), other.Id);
        }

        var links = new ProductFamilyService(database, TimeProvider.System);
        foreach (var child in children) Assert.Null(await links.ConfirmAsync(new(child, master), "Farmácia", default));

        var abc = await new AbcConsumptionDashboard(database).AnalyzeAsync(month, month, null, default);
        Assert.Equal(["80001", "90001"], abc.Products.Select(p => p.Code).Order());
        var family = abc.Products.Single(p => p.Code == "90001");
        Assert.Equal(450m, family.Quantity);
        Assert.Equal(300m * 2 + 120m * 3 + 30m * 4, family.Value);
        Assert.Equal(Master.Name, family.Name);
        Assert.Equal(["80001", "90001"], (await new AbcConsumptionDashboard(database)
            .AnalyzeAsync(month, month, ItemType.MedicationsAndPharmaceuticalSolutions, default)).Products.Select(p => p.Code).Order());

        var xyz = await new AbcXyzService(database).ReadAsync(month, month, canEdit: false, default);
        Assert.DoesNotContain(xyz.Items, i => children.Contains(i.ItemId ?? 0));
        Assert.Equal(master, xyz.Items.Single(i => i.Code == "90001").ItemId);

        var purchases = new PurchaseRequestService(database, TimeProvider.System);
        var request = new PurchaseRequest { Id = Guid.NewGuid(), Description = "Família", Owner = "Compras", Reference = reference };
        var policies = Enumerable.Range(0, Sections.Current.Length).Select(_ => new Coverage { Days = 30, Lead = 2 }).ToArray();
        await purchases.CreateAsync(request, policies);
        await purchases.GenerateAsync(request.Id, 0, 0, policies[0]);
        var view = await purchases.OpenAsync(request.Id);
        Assert.DoesNotContain(view.Lines, l => children.Contains(l.ItemId));
        Assert.Contains(view.Lines, l => l.ItemId == plain);
        var detail = await purchases.DetailAsync(request.Id, master, 1);
        Assert.Equal(15m, detail.Forecast.Rate);
    }
}
