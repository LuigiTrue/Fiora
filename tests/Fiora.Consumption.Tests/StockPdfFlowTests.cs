using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fiora.Domain.Entities;
using Fiora.Infrastructure.Json;
using Fiora.Services.Import;
using Xunit;

namespace Fiora.Consumption.Tests;

public class StockPdfFlowTests : IClassFixture<ConsumptionDatabase>
{
    private readonly ConsumptionDatabase _database;
    public StockPdfFlowTests(ConsumptionDatabase database) => _database = database;

    [Fact]
    public async Task InvalidPdfNeverReachesPersistence()
    {
        using var stream = new MemoryStream("not a PDF"u8.ToArray());
        var importer = new StockMirrorImport(new(), new(new NoDatabaseFactory()));
        await Assert.ThrowsAsync<InvalidDataException>(() => importer.ImportAsync(stream, "estoque.pdf"));
    }

    [PostgresFact]
    public async Task ExistingPdfFlowReturnsAfterStockIsCommitted()
    {
        await _database.ClearAsync();
        var path = StockPdfFixture.Create();
        try
        {
            var parser = new PdfParserService();
            var validation = parser.ValidateStockMirrorPdf(path);
            Assert.True(validation.IsValid, validation.Message);
            await using var stream = File.OpenRead(path);
            var count = await new StockMirrorImport(parser, new(_database)).ImportAsync(stream, "Relatorio_Original.PDF");
            Assert.Equal(1, count.Items);
            await using var check = _database.CreateDbContext();
            Assert.Equal(10.5m, (await check.StockBalances.SingleAsync()).Quantity);
            Assert.Equal("138", (await check.Items.SingleAsync()).Code);
            Assert.Equal("RESMA", (await check.Items.SingleAsync()).Unit);
            Assert.Equal("L001", (await check.Batches.SingleAsync()).BatchNumber);
            // Outros testes do mesmo banco deixam locais cadastrados: vale o local do saldo importado.
            Assert.Equal("997", await check.StockBalances.Select(b => b.Location.Code).SingleAsync());
            Assert.Empty(await check.DailyConsumptions.ToListAsync());
        }
        finally { File.Delete(path); }
    }

    [PostgresFact]
    public async Task BothStockImportsKeepTheReviewedUseWhenRefreshingAnExistingItem()
    {
        await _database.ClearAsync();
        await using var db = _database.CreateDbContext();
        db.Items.Add(new() { Code = "138", Name = "Papel A4", Unit = "RESMA",
            ItemType = ItemType.OfficeSuppliesAndStationery, CreatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();

        await new PdfStorageService(_database).SaveAsync([new() { Code = "138", Name = "Papel A4 extra", Unit = "RESMA" }]);
        var afterPdf = await db.Items.AsNoTracking().SingleAsync();
        Assert.Equal(ItemType.OfficeSuppliesAndStationery, afterPdf.ItemType);
        var path = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(path, """[{"Code":"138","Name":"Papel A4 extra branco","Unit":"RESMA"}]""");
            var json = new JsonImportService(_database, NullLogger<JsonImportService>.Instance);
            Assert.Equal(1, (await json.ImportStockAsync(path)).ItemsUpdated);
            var afterJson = await db.Items.AsNoTracking().SingleAsync();
            Assert.Equal(ItemType.OfficeSuppliesAndStationery, afterJson.ItemType);
            Assert.Equal("Papel A4 extra branco", afterJson.Name);
        }
        finally { File.Delete(path); }
    }

    [PostgresFact]
    public async Task StockImportsPreserveManualCatalogSettingsWhenTheReportUsesAnotherUnit()
    {
        await _database.ClearAsync();
        await using var db = _database.CreateDbContext();
        var item = new Item { Code = "138", Name = "Solução cadastrada", Unit = "mL", IsActive = false,
            ItemType = ItemType.MedicalSupplies, CreatedAt = DateTime.UtcNow,
            CatalogSettings = new() { Version = 1, MillilitersPerPackage = 500 } };
        db.Items.Add(item);
        await db.SaveChangesAsync();
        await new PdfStorageService(_database).SaveAsync([new() { Code = "138", Name = "Solução do relatório", Unit = "FR" }]);
        var path = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(path, """[{"Code":"138","Name":"Solução do JSON","Unit":"FR"}]""");
            var json = new JsonImportService(_database, NullLogger<JsonImportService>.Instance);
            Assert.Equal(0, (await json.ImportStockAsync(path)).ItemsUpdated);
            var saved = await db.Items.AsNoTracking().Include(i => i.CatalogSettings).SingleAsync();
            Assert.True(saved.IsActive);
            Assert.Equal("mL", saved.Unit);
            Assert.Equal("Solução cadastrada", saved.Name);
            Assert.Equal(ItemType.MedicalSupplies, saved.ItemType);
            Assert.Equal(500m, saved.CatalogSettings!.MillilitersPerPackage);
        }
        finally { File.Delete(path); }
    }

    [PostgresFact]
    public async Task RepeatExportAppliesEachRuleOnceAndCapturesTheValuation()
    {
        await _database.ClearAsync();
        var service = new PdfStorageService(_database);
        var stock = new ProductStock { Code = "0007", Name = "Galão 50 L", Unit = "L", Batches = [
            new() { Batch = "G1", Validity = new DateTime(2028, 1, 1), Locations = [
                new() { LocationId = "999", Quantity = 6 }, new() { LocationId = "996", Quantity = 2 }] }] };
        await service.SaveAsync([stock]);
        await using var db = _database.CreateDbContext();
        var id = await db.Items.Select(i => i.Id).SingleAsync();
        db.Add(new StockExportRule { ItemId = id, SourceUnit = "L", TargetUnit = "galão",
            Factor = .5m, PriceFactor = 2, Minimum = 4, MinimumLocationId = await db.Locations.Where(l => l.Code == "999").Select(l => l.Id).SingleAsync() });
        await db.SaveChangesAsync();
        await service.SaveAsync([stock]);
        await service.SaveAsync([stock]);
        Assert.Equal("galão", await db.Items.Select(i => i.Unit).SingleAsync());
        Assert.Equal(4m, await db.StockBalances.SumAsync(b => b.Quantity));
        Assert.All(await db.Set<InventoryPosition>().ToArrayAsync(), p => Assert.Equal(2m, p.PriceFactor));
        stock.Unit = "mL";
        await Assert.ThrowsAsync<InvalidDataException>(() => service.SaveAsync([stock]));
        Assert.Equal(4m, await db.StockBalances.SumAsync(b => b.Quantity));
    }

    [PostgresFact]
    public async Task ProgressCountsProcessedProductsBeforeTheTransactionIsCommitted()
    {
        await _database.ClearAsync();
        var progress = new List<(int Processed, int Total)>();
        var service = new PdfStorageService(_database);
        var products = new List<ProductStock>
        {
            new() { Code = "101", Name = "Produto A", Unit = "UN" },
            new() { Code = "102", Name = "Produto B", Unit = "UN" }
        };
        await service.SaveAsync(products, (processed, total) =>
        {
            progress.Add((processed, total));
            if (processed != total) return;
            using var otherConnection = _database.CreateDbContext();
            Assert.Equal(0, otherConnection.Items.Count());
        });

        Assert.Equal(new[] { (0, 2), (1, 2), (2, 2) }, progress);
        await using var check = _database.CreateDbContext();
        Assert.Equal(2, await check.Items.CountAsync());
    }

    [PostgresFact]
    public async Task SaveFailureDoesNotReportSuccessfulPdfImport()
    {
        await _database.ClearAsync();
        await using (var context = _database.CreateDbContext())
            await context.Database.ExecuteSqlRawAsync("ALTER TABLE stock_balances ADD CONSTRAINT fail_stock_import CHECK (false) NOT VALID");
        var path = StockPdfFixture.Create();
        try
        {
            await using var stream = File.OpenRead(path);
            var importer = new StockMirrorImport(new(), new(_database));
            await Assert.ThrowsAsync<DbUpdateException>(() => importer.ImportAsync(stream, "estoque.pdf"));
            await using var context = _database.CreateDbContext();
            Assert.Empty(await context.Items.ToListAsync());
            Assert.Empty(await context.StockBalances.ToListAsync());
        }
        finally
        {
            File.Delete(path);
            await using var context = _database.CreateDbContext();
            await context.Database.ExecuteSqlRawAsync("ALTER TABLE stock_balances DROP CONSTRAINT fail_stock_import");
        }
    }

}

internal static class StockPdfFixture
{
    // Documento mínimo com o contrato visual já lido pelo parser existente, sem biblioteca adicional.
    public static string Create()
    {
        var lines = new (int X, int Y, string Text)[]
        {
            (20,810,"SOULMV - Sistema de Gerenciamento de Estoque"),
            (20,795,"Relatório de Conferência dos Lotes"), (20,780,"Produto"),
            (20,700,"138"), (60,700,"PAPEL A4"), (160,700,"RESMA"),
            (220,700,"10,500"), (260,700,"L001"), (315,700,"31/12/2027"),
            (360,700,"997"), (470,700,"10,500")
        };
        var content = "BT\n/F1 8 Tf\n" + string.Join("\n", lines.Select(l => $"1 0 0 1 {l.X} {l.Y} Tm ({l.Text}) Tj")) + "\nET\n";
        var objects = new[]
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>",
            $"<< /Length {Encoding.Latin1.GetByteCount(content)} >>\nstream\n{content}endstream"
        };
        using var stream = new MemoryStream();
        void Write(string value) => stream.Write(Encoding.Latin1.GetBytes(value));
        Write("%PDF-1.4\n");
        var offsets = new List<long> { 0 };
        for (var i = 0; i < objects.Length; i++) { offsets.Add(stream.Position); Write($"{i + 1} 0 obj\n{objects[i]}\nendobj\n"); }
        var xref = stream.Position;
        Write($"xref\n0 {offsets.Count}\n0000000000 65535 f \n");
        foreach (var offset in offsets.Skip(1)) Write($"{offset:0000000000} 00000 n \n");
        Write($"trailer\n<< /Size {offsets.Count} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        var path = Path.Combine(Path.GetTempPath(), "fiora-stock-" + Guid.NewGuid().ToString("N") + ".pdf");
        File.WriteAllBytes(path, stream.ToArray());
        return path;
    }
}
