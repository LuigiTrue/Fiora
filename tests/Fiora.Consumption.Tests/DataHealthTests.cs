using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Services.Replenishment;
using Fiora.Services.Import;
using Fiora.Services.Intelligence;
using Xunit;

namespace Fiora.Consumption.Tests;

public class DataHealthRuleTests
{
    private static readonly DateOnly Today = new(2026, 12, 13);

    [Theory]
    [InlineData(0, SourceStatus.EmDia)]
    [InlineData(1, SourceStatus.Atencao)]
    [InlineData(2, SourceStatus.Atrasado)]
    [InlineData(14, SourceStatus.Atrasado)]
    public void DailySourcesToleratesOneDay(int lag, SourceStatus expected) =>
        Assert.Equal(expected, DataHealthService.DailyStatus(Today, Today.AddDays(-lag)));

    [Fact]
    public void DailySourceCoveringTodayIsCurrent() =>
        Assert.Equal(SourceStatus.EmDia, DataHealthService.DailyStatus(Today, Today));

    [Theory]
    [InlineData("2026-12-13", "2026-11-01", SourceStatus.EmDia)]
    [InlineData("2026-12-13", "2026-12-01", SourceStatus.EmDia)]
    [InlineData("2026-12-10", "2026-10-01", SourceStatus.Atencao)]
    [InlineData("2026-12-11", "2026-10-01", SourceStatus.Atrasado)]
    [InlineData("2026-12-05", "2026-09-01", SourceStatus.Atrasado)]
    [InlineData("2027-01-05", "2026-11-01", SourceStatus.Atencao)]
    public void MonthlySourceExpectsPreviousMonthAfterGracePeriod(string today, string latest, SourceStatus expected) =>
        Assert.Equal(expected, DataHealthService.MonthlyStatus(DateOnly.Parse(today), DateOnly.Parse(latest)));

    [Theory]
    [InlineData("COMPRIMI DO", "Comprimido", true)]
    [InlineData(" UNIDADE ", "unidade", true)]
    [InlineData("AM P 10ML", "AMP 10ML", true)]
    [InlineData("FR 100 ML", "UNIDADE", false)]
    [InlineData(null, "UN", false)]
    public void UnitsIgnoreCaseAndSpacesOnly(string? a, string b, bool same) =>
        Assert.Equal(same, DataHealthService.SameUnit(a, b));

    [Fact]
    public void TypeSuggestedByNameOrMissingNeedsConfirmation()
    {
        static ResolvedType Type(TypeBasis basis) => new(ProductKind.Material, 3, [], basis, false, false);
        Assert.True(DataHealthService.NeedsType(null));
        Assert.True(DataHealthService.NeedsType(Type(TypeBasis.None)));
        Assert.True(DataHealthService.NeedsType(Type(TypeBasis.Name)));
        Assert.False(DataHealthService.NeedsType(Type(TypeBasis.Species)));
        Assert.False(DataHealthService.NeedsType(Type(TypeBasis.Saved)));
    }
}

public class DataHealthTests(ConsumptionDatabase database) : IClassFixture<ConsumptionDatabase>
{
    // 13/12/2026 15h em Brasília.
    private static readonly FixedClock Clock = new(new DateTimeOffset(2026, 12, 13, 18, 0, 0, TimeSpan.Zero));
    private static readonly DateOnly Today = new(2026, 12, 13);

    [PostgresFact]
    public async Task EmptyDatabaseReportsEverySourceWithoutData()
    {
        await database.ClearAsync();
        await using (var db = database.CreateDbContext())
        {
            await db.Database.ExecuteSqlRawAsync("TRUNCATE stock_entry_imports, stock_snapshots CASCADE");
        }
        var report = await new DataHealthService(database, Clock).ReadAsync(default);
        Assert.Equal(Today, report.AsOf);
        Assert.All(report.Sources, s => Assert.Equal(SourceStatus.SemDados, s.Status));
        Assert.All(report.Checks, c => Assert.Equal(0, c.Count));
    }

    [PostgresFact]
    public async Task MirrorImportKeepsOneSnapshotPerDayAndPreservesEarlierDays()
    {
        await database.ClearAsync();
        await using var db = database.CreateDbContext();
        var item = Product("SNAP", "UN");
        var lot = Lot(item, "L1", Today.AddDays(90));
        var place = new Location { Code = "997", Name = "Farmacia Central" };
        db.StockBalances.Add(new() { Item = item, Batch = lot, Location = place, Quantity = 10, UpdatedAt = Utc(-1) });
        await db.SaveChangesAsync();

        await InventoryPositionCapture.RecordAsync(db, Utc(-1));          // 12/12
        var balance = await db.StockBalances.SingleAsync();
        balance.Quantity = 7;
        await db.SaveChangesAsync();
        await InventoryPositionCapture.RecordAsync(db, Utc(0).AddHours(-5)); // 13/12, manhã
        balance.Quantity = 4;
        await db.SaveChangesAsync();
        await InventoryPositionCapture.RecordAsync(db, Utc(0));           // 13/12, reimportação

        var days = await db.StockSnapshots.AsNoTracking().OrderBy(s => s.Day).ToListAsync();
        Assert.Equal([Today.AddDays(-1), Today], days.Select(s => s.Day));
        Assert.Equal([10m, 4m], days.Select(s => s.Quantity));
        Assert.All(days, s => Assert.Equal(("L1", Today.AddDays(90), "UN"), (s.BatchNumber, s.Validity, s.Unit)));

        var report = await new DataHealthService(database, Clock).ReadAsync(default);
        var mirror = report.Sources.Single(s => s.Key == "espelho");
        Assert.Equal(SourceStatus.EmDia, mirror.Status);
        Assert.Equal(Today, mirror.CoveredThrough);
        Assert.Equal(0, mirror.LagDays);
    }

    [PostgresFact]
    public async Task SourcesReflectImportDatesAndCadence()
    {
        await database.ClearAsync();
        await using var db = database.CreateDbContext();
        db.ConsumptionImports.Add(new() { Id = Guid.NewGuid(), ReferenceMonth = new(2026, 12, 1), RecordedThrough = Today.AddDays(-1),
            SourceFileName = "diario.csv", ImportedAt = Clock.GetUtcNow() });
        db.FinancialImports.Add(new() { Id = Guid.NewGuid(), ReferenceMonth = new(2026, 10, 1), SourceFileName = "precos.csv",
            ImportedAt = Clock.GetUtcNow() });
        db.StockEntryImports.Add(new() { Id = Guid.NewGuid(), ReferenceMonth = new(2026, 12, 1), SourceFileName = "entradas.csv",
            ImportedAt = Clock.GetUtcNow().AddDays(-3) });
        await db.SaveChangesAsync();

        var sources = (await new DataHealthService(database, Clock).ReadAsync(default)).Sources.ToDictionary(s => s.Key);
        Assert.Equal((SourceStatus.Atencao, 1), (sources["consumo"].Status, sources["consumo"].LagDays));
        Assert.Equal((SourceStatus.Atrasado, 3), (sources["entradas"].Status, sources["entradas"].LagDays));
        Assert.Equal(SourceStatus.Atrasado, sources["precos"].Status);
        Assert.Equal(new DateOnly(2026, 10, 31), sources["precos"].CoveredThrough);
    }

    [PostgresFact]
    public async Task ChecksCountProblemsAndIgnoreHealthyRows()
    {
        await database.ClearAsync();
        await using var db = database.CreateDbContext();
        var place = new Location { Code = "998", Name = "Farmacia Centro Cirurgico" };
        var healthy = Product("OK", "UNIDADE");
        var spaced = Product("SPACE", "COMPRIMIDO");
        var unit = Product("UNIT", "UNIDADE");
        var legacy = Product("LEGACY", "UN");
        var unconfirmed = Product("UNCONF", "UN");
        unconfirmed.Name = "DIETA DE TESTE";
        var inactiveLegacy = Product("OLD", "UN");
        inactiveLegacy.IsActive = false;
        db.Items.AddRange(unconfirmed, inactiveLegacy);
        // Tipo gravado não aparece na lista a confirmar; o produto inativo também não.
        foreach (var item in new[] { healthy, spaced, unit })
        {
            var saved = new ItemClassification { UpdatedBy = "teste" };
            saved.Classify(CatalogType.IdOf(ProductKind.Material), ProductKind.Material, []);
            db.Add(item);
            await db.SaveChangesAsync();
            saved.ItemId = item.Id;
            db.Add(saved);
        }

        db.StockBalances.AddRange(
            new() { Item = healthy, Batch = Lot(healthy, "BOM", Today.AddDays(30)), Location = place, Quantity = 5, UpdatedAt = Utc(0) },
            new() { Item = healthy, Batch = Lot(healthy, "VENCIDO", Today.AddDays(-1)), Location = place, Quantity = 3, UpdatedAt = Utc(0) },
            new() { Item = healthy, Batch = Lot(healthy, "ZERADO-VENCIDO", Today.AddDays(-9)), Location = place, Quantity = 0, UpdatedAt = Utc(0) },
            new() { Item = spaced, Batch = Lot(spaced, "3030", new DateOnly(3030, 7, 30)), Location = place, Quantity = 2, UpdatedAt = Utc(0) },
            new() { Item = unit, Batch = Lot(unit, "NEG", Today.AddDays(60)), Location = place, Quantity = -1, UpdatedAt = Utc(0) });

        // Novembro fechado: dois itens consumidos, um com preço; outro só com preço nulo.
        Monthly(db, healthy, 11, 30, "UNIDADE", complete: true);
        Monthly(db, unit, 11, 12, "CAIXA", complete: true);
        Monthly(db, spaced, 11, 4, "COMPRIMI DO", complete: true);
        Monthly(db, legacy, 12, 9, "UN", complete: false);
        db.MonthlyItemPrices.AddRange(
            new() { ProductCode = "OK", ReferenceMonth = new(2026, 11, 1), UnitPurchasePrice = 1.5m },
            new() { ProductCode = "UNIT", ReferenceMonth = new(2026, 11, 1), UnitPurchasePrice = null });
        var import = new StockEntryImport { Id = Guid.NewGuid(), ReferenceMonth = new(2026, 12, 1), SourceFileName = "e.csv", ImportedAt = Clock.GetUtcNow() };
        db.StockEntryImports.Add(import);
        db.StockEntries.AddRange(
            Entry(import, healthy, "UNIDADE", Today.AddDays(-2)),
            Entry(import, unit, "CX C/ 50UN", Today.AddDays(-2)),
            Entry(import, spaced, "CX", Today.AddDays(-120)));
        await db.SaveChangesAsync();

        var report = await new DataHealthService(database, Clock).ReadAsync(default);
        // Unidades como estão gravadas: item inativo e entrada antiga ficam fora.
        Assert.Equal([("UN", 2), ("UNIDADE", 2), ("COMPRIMIDO", 1), ("CX C/ 50UN", 1)], report.Units.Select(u => (u.Unit, u.Products)));
        Assert.Equal("UNIT", report.Units.Single(u => u.Unit == "CX C/ 50UN").ExampleCode);

        var checks = report.Checks.ToDictionary(c => c.Key);
        Assert.Equal(["UNIT", "SPACE"], checks["preco-ausente"].Examples.Select(e => e.Code));
        Assert.Contains("11/2026", checks["preco-ausente"].Title);
        Assert.Equal(["UNIT"], checks["unidade-consumo"].Examples.Select(e => e.Code));
        Assert.Equal(["UNIT"], checks["unidade-entrada"].Examples.Select(e => e.Code));
        Assert.Equal(1, checks["validade-implausivel"].Count);
        Assert.Equal(["OK"], checks["lote-vencido"].Examples.Select(e => e.Code));
        Assert.Equal(1, checks["saldo-negativo"].Count);
        var pending = checks["tipo-pendente"];
        Assert.Equal(["LEGACY", "UNCONF"], pending.Examples.Select(e => e.Code));
        Assert.Equal(["Sugestão pelo nome: Medicamento.", "Sem sugestão de tipo."], pending.Examples.Select(e => e.Detail));
    }

    private static DateTime Utc(int days) => Clock.GetUtcNow().UtcDateTime.AddDays(days);
    private static Item Product(string code, string unit) =>
        new() { Code = code, Name = code, Unit = unit, CreatedAt = Utc(0) };
    private static Batch Lot(Item item, string number, DateOnly date) => new() { Item = item, BatchNumber = number,
        Validity = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc), CreatedAt = Utc(0) };
    private static void Monthly(AppDbContext db, Item item, int month, decimal total, string unit, bool complete) =>
        db.MonthlyConsumptions.Add(new() { Item = item, Year = 2026, Month = month, TotalQuantity = total, ReportUnit = unit,
            AverageDailyConsumption = total / 30, RecordedDays = complete ? 30 : 13, IsComplete = complete });
    private static StockEntry Entry(StockEntryImport import, Item item, string unit, DateOnly day) => new()
    {
        ImportId = import.Id, Item = item, EntryDate = day, DocumentTypeCode = "1", ProductDescription = item.Name, Unit = unit,
        Supplier = "Fornecedor sintético", Sector = "HEL - CAF", AverageCost = 1, UnitPrice = 1, Quantity = 1, TotalValue = 1,
    };
}
