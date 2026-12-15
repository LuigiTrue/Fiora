using Fiora.Domain.Entities;
using Fiora.Models.Analytics;
using Fiora.Services.Implementatios;
using Xunit;

namespace Fiora.Consumption.Tests;

public class UnitPriceBookTests(ConsumptionDatabase database) : IClassFixture<ConsumptionDatabase>
{
    private static DateOnly M(int month) => new(2026, month, 1);

    private static readonly StockEntryImport Import = new() { Id = Guid.NewGuid(), ReferenceMonth = M(7), ImportedAt = DateTimeOffset.UtcNow, SourceFileName = "entradas.csv" };

    private static StockEntry Receipt(Item item, DateOnly day, decimal quantity, decimal price, string type = "1", string? invoice = "NF1") => new()
    {
        Item = item, ImportId = Import.Id, EntryDate = day, Unit = item.Unit, DocumentTypeCode = type,
        InvoiceNumber = invoice, Quantity = quantity, UnitPrice = price, Supplier = "Fornecedor sintético"
    };

    private static StockSnapshot Snapshot(Item item, Location site, DateOnly day, decimal quantity, string batch = "L1") => new()
    {
        Day = day, LocationId = site.Id, ItemId = item.Id, BatchNumber = batch, Validity = new(2030, 1, 1),
        Quantity = quantity, Unit = item.Unit, CapturedAt = DateTime.UtcNow
    };

    [PostgresFact]
    public async Task FollowsManualFinancialWeightedEntriesAndPreviousMonthInThisOrder()
    {
        await database.ClearAsync();
        await using var db = database.CreateDbContext();
        var site = new Location { Code = "PB1", Name = "Central" };
        var other = new Location { Code = "PB2", Name = "Farmácia" };
        var item = new Item { Code = "00042", Name = "Seringa sintética", Unit = "UN", CreatedAt = DateTime.UtcNow };
        var unrelated = new Item { Code = "00043", Name = "Outro", Unit = "UN", CreatedAt = DateTime.UtcNow };
        db.AddRange(site, other, item, unrelated);
        if (!db.StockEntryImports.Any(i => i.Id == Import.Id)) db.StockEntryImports.Add(Import);
        await db.SaveChangesAsync();
        db.MonthlyItemPrices.AddRange(
            new() { ProductCode = item.Code, ReferenceMonth = M(6), ReportMonth = M(6), UnitPurchasePrice = 10 },
            // O relatório atribui o preço a agosto: não vale para setembro.
            new() { ProductCode = item.Code, ReferenceMonth = M(9), ReportMonth = M(8), UnitPurchasePrice = 99 },
            new() { ProductCode = item.Code, ReferenceMonth = M(10), ReportMonth = M(10), UnitPurchasePrice = 9 },
            new() { ProductCode = item.Code, ReferenceMonth = M(11), UnitPurchasePrice = 8 },
            new() { ProductCode = item.Code, ReferenceMonth = M(12), ReportMonth = M(12), UnitPurchasePrice = 0 });
        db.StockEntries.AddRange(
            Receipt(item, M(7).AddDays(4), 60, 12), Receipt(item, M(7).AddDays(9), 40, 12),
            // Não elegíveis: outro tipo de documento, sem nota, preço zero.
            Receipt(item, M(7).AddDays(5), 500, 1, type: "4"), Receipt(item, M(7).AddDays(5), 500, 1, invoice: " "),
            Receipt(item, M(7).AddDays(5), 500, 0),
            Receipt(item, M(12).AddDays(2), 50, 20));
        // Duas fotografias em junho: vale a última antes de julho, somando os estoques.
        db.StockSnapshots.AddRange(Snapshot(item, site, M(6).AddDays(10), 999),
            Snapshot(item, site, M(6).AddDays(29), 200), Snapshot(item, other, M(6).AddDays(29), 100),
            Snapshot(unrelated, site, M(7).AddDays(2), 5));
        db.ManualItemPrices.Add(new() { ItemId = item.Id, Month = M(10), UnitPrice = 11, UpdatedBy = "teste", UpdatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();

        var book = await UnitPriceBook.ReadAsync(db, null, M(12).AddDays(20), default);
        Assert.Null(book.Resolve(item.Id, M(5)));
        Assert.Equal(new ResolvedUnitPrice(M(6), 10, UnitPriceSource.Financial, M(6)), book.Resolve(item.Id, M(6)));
        // (300 em estoque a 10 + 100 recebidos a 12) / 400.
        var july = book.Resolve(item.Id, M(7))!;
        Assert.Equal(new ResolvedUnitPrice(M(7), 10.5m, UnitPriceSource.StockEntries, M(7), 300, 100, 10), july);
        var august = book.Resolve(item.Id, M(8))!;
        Assert.True(august.Inherited);
        Assert.Equal((10.5m, M(7)), (august.Price, august.Origin));
        Assert.Equal((10.5m, M(7)), (book.Resolve(item.Id, M(9))!.Price, book.Resolve(item.Id, M(9))!.Origin));
        Assert.Equal((11m, UnitPriceSource.Manual), (book.Resolve(item.Id, M(10))!.Price, book.Resolve(item.Id, M(10))!.Source));
        Assert.Equal((8m, UnitPriceSource.Financial), (book.Resolve(item.Id, M(11))!.Price, book.Resolve(item.Id, M(11))!.Source));
        // Preço zero não conta; sem fotografia em novembro, o estoque de abertura é desconhecido e só as notas definem o valor.
        Assert.Equal(new ResolvedUnitPrice(M(12), 20, UnitPriceSource.StockEntries, M(12), null, 50, null), book.Resolve(item.Code, M(12)));
        Assert.Null(book.Resolve(unrelated.Id, M(12)));
    }

    [PostgresFact]
    public async Task ConvertsOpeningStockInMillilitersAndIgnoresStockWhenTheProductWasAbsent()
    {
        await database.ClearAsync();
        await using var db = database.CreateDbContext();
        var site = new Location { Code = "PB3", Name = "Central" };
        var volume = new Item { Code = "0700", Name = "Solução 500 mL", Unit = "mL", CreatedAt = DateTime.UtcNow,
            CatalogSettings = new() { MillilitersPerPackage = 500 } };
        var absent = new Item { Code = "0701", Name = "Sem saldo", Unit = "UN", CreatedAt = DateTime.UtcNow };
        db.AddRange(site, volume, absent);
        if (!db.StockEntryImports.Any(i => i.Id == Import.Id)) db.StockEntryImports.Add(Import);
        await db.SaveChangesAsync();
        db.MonthlyItemPrices.AddRange(
            new() { ProductCode = volume.Code, ReferenceMonth = M(6), ReportMonth = M(6), UnitPurchasePrice = 20 },
            new() { ProductCode = absent.Code, ReferenceMonth = M(6), ReportMonth = M(6), UnitPurchasePrice = 5 });
        db.StockEntries.AddRange(Receipt(volume, M(7), 10, 26), Receipt(absent, M(7), 4, 7));
        db.StockSnapshots.Add(Snapshot(volume, site, M(6).AddDays(29), 5000));
        await db.SaveChangesAsync();

        var book = await UnitPriceBook.ReadAsync(db, [volume.Id, absent.Id], M(7), default);
        // 5.000 mL = 10 frascos a 20 + 10 frascos a 26.
        Assert.Equal(23m, book.Resolve(volume.Id, M(7))!.Price);
        Assert.Equal(10m, book.Resolve(volume.Id, M(7))!.Opening);
        Assert.Equal(0.046m, book.UnitPrice(volume.Id, M(7)));
        // A fotografia existe, mas o produto não tinha saldo: só as notas definem o valor.
        var received = book.Resolve(absent.Id, M(7))!;
        Assert.Equal((7m, 0m, (decimal?)null), (received.Price, received.Opening!.Value, received.PreviousPrice));
    }
}

public class ManualUnitPriceTests(ConsumptionDatabase database) : IClassFixture<ConsumptionDatabase>
{
    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 12, 15, 15, 0, 0, TimeSpan.Zero);
    }

    [PostgresFact]
    public async Task ManualValueOverridesTheMonthIsInheritedAndRemovalReturnsToTheHierarchy()
    {
        await database.ClearAsync();
        await using var db = database.CreateDbContext();
        var item = new Item { Code = "000123", Name = "Luva sintética", Unit = "PAR", CreatedAt = DateTime.UtcNow };
        db.Add(item);
        await db.SaveChangesAsync();
        db.MonthlyItemPrices.Add(new() { ProductCode = item.Code, ReferenceMonth = new(2026, 9, 1), ReportMonth = new(2026, 9, 1), UnitPurchasePrice = 2 });
        await db.SaveChangesAsync();
        var service = new ManualUnitPrices(database, new Clock());
        var october = new DateOnly(2026, 10, 1);

        Assert.NotNull(service.Validate(new(new(2027, 1, 1), 1)));
        Assert.NotNull(service.Validate(new(october.AddDays(1), 1)));
        Assert.NotNull(service.Validate(new(october, 0)));
        Assert.NotNull(service.Validate(new(october, 1.0000001m)));
        Assert.Null(service.Validate(new(october, 2.5m)));
        Assert.False(await service.SaveAsync(item.Id + 99, new(october, 2.5m), "teste", default));

        Assert.True(await service.SaveAsync(item.Id, new(october, 2.5m), "teste", default));
        Assert.True(await service.SaveAsync(item.Id, new(october, 3m), "teste", default));
        var read = (await service.ReadAsync(item.Id, null, default))!;
        Assert.Equal(12, read.Months.Count);
        Assert.Equal(new DateOnly(2026, 12, 1), read.Months[0].Month);
        var typed = read.Months.Single(m => m.Month == october);
        Assert.Equal((3m, UnitPriceSource.Manual, 3m, "teste"), (typed.Price!.Value, typed.Source!.Value, typed.Manual!.Value, typed.ManualBy));
        // Novembro e dezembro herdam o valor manual de outubro.
        Assert.Equal((3m, october), (read.Months[0].Price!.Value, read.Months[0].Origin!.Value));
        Assert.Equal(2m, read.Months.Single(m => m.Month == new DateOnly(2026, 9, 1)).Price);
        Assert.Null(read.Months.Single(m => m.Month == new DateOnly(2026, 8, 1)).Price);

        Assert.True(await service.SaveAsync(item.Id, new(october, null), "teste", default));
        var reverted = (await service.ReadAsync(item.Id, october, default))!;
        Assert.Equal(october, reverted.Months[0].Month);
        Assert.Equal((2m, UnitPriceSource.Financial, (decimal?)null), (reverted.Months[0].Price!.Value, reverted.Months[0].Source!.Value, reverted.Months[0].Manual));
    }
}
