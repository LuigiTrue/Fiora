using Microsoft.EntityFrameworkCore;
using Fiora.Domain.Entities;
using Fiora.Models.Analytics;
using Fiora.Services.Import;
using Xunit;

namespace Fiora.Consumption.Tests;

public class StockEntryImportTests(ConsumptionDatabase database) : IClassFixture<ConsumptionDatabase>
{
    private const string Header = "Dt Entrada,CTD ,Produto,Unidade,,Fornecedor,,Nota Fiscal,,Setor,Custo Médio,,Vl Unitário,,Qtd Entrada ,,,Vl Total\n";
    private const string Row = "03/08/2026,1,001 - PAPEL,,RESMA,EMPRESA,0007,,CAF,,,\"2,20\",,\"2,1500\",,\"10,0000\",,\"21,50\"\n";
    private static readonly DateOnly August = new(2026, 8, 1);
    private StockEntryImportService Service() => new(database, new FixedClock(ConsumptionImportTests.Now), CombinedTestServices.Options());

    private static async Task<MonthlyImportPreviewDto> Preview(StockEntryImportService service, string text, DateOnly month)
    {
        using var stream = ConsumptionImportTests.Csv(text);
        return await service.PrepareImportAsync(stream, "arquivo-renomeado.csv", month);
    }

    [Theory]
    [InlineData("03/09/2026", "fora da competência")]
    [InlineData("03/08/2025", "fora da competência")]
    [InlineData("31/02/2026", "Dt Entrada inválida")]
    public async Task RejectsEntireFileWithOneIncorrectDate(string date, string message)
    {
        var preview = await Preview(Service(), Header + Row + Row.Replace("03/08/2026", date), August);
        Assert.False(preview.CanConfirm);
        Assert.Contains(message, Assert.Single(preview.Issues).Message);
    }

    [PostgresFact]
    public async Task ReplacesOnlySelectedMonthAndResolvesItemsByExactCode()
    {
        var service = Service();
        await using (var db = database.CreateDbContext())
        {
            db.Items.Add(new Item { Code = "002", Name = "Cadastro original", Unit = "ORIGINAL", CreatedAt = DateTime.UtcNow });
            await db.SaveChangesAsync();
        }
        var september = await Preview(service, Header + Row.Replace("03/08", "02/09"), August.AddMonths(1));
        Assert.True(september.CanConfirm);
        await service.ConfirmImportAsync(september.ValidationId);
        var newRow = Row.Replace("001", "003");
        var report = Header + newRow + Header + ",,BRANCO,,,LTDA,,,,,,,,,,,,\n" + Row.Replace("001", "002");
        var preview = await Preview(service, report, August);
        Assert.True(preview.CanConfirm, string.Join(" ", preview.Issues.Select(i => i.Message)));
        Assert.True(preview.Products.Single(p => p.ProductCode == "003").WillCreateItem);
        Assert.False(preview.Products.Single(p => p.ProductCode == "002").WillCreateItem);
        await using (var db = database.CreateDbContext()) Assert.False(await db.Items.AnyAsync(i => i.Code == "003"));
        await service.ConfirmImportAsync(preview.ValidationId);
        Assert.Equal(ConsumptionOperationStatus.Failed, (await service.ConfirmImportAsync(preview.ValidationId)).Status);
        await using (var db = database.CreateDbContext())
        {
            var entry = await db.StockEntries.Include(e => e.Item).SingleAsync(e => e.Item.Code == "003");
            Assert.Equal("PAPEL BRANCO", entry.Item.Name);
            Assert.Equal("EMPRESA LTDA", entry.Supplier);
            Assert.Equal("0007", entry.InvoiceNumber);
            Assert.Equal(2.15m, entry.UnitPrice);
            Assert.Equal("Cadastro original", (await db.Items.SingleAsync(i => i.Code == "002")).Name);
        }
        var replacement = await Preview(service, Header + newRow + newRow, August);
        await service.ConfirmImportAsync(replacement.ValidationId);
        await using var after = database.CreateDbContext();
        Assert.Equal(2, await after.StockEntries.CountAsync(e => e.Item.Code == "003"));
        Assert.False(await after.StockEntries.AnyAsync(e => e.Item.Code == "002"));
        Assert.Single(await after.StockEntries.Where(e => e.EntryDate.Month == 9).ToArrayAsync());
        Assert.Equal(3, (await service.GetImportsAsync()).Count);
    }
}
