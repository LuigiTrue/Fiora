using System.Text;
using Microsoft.EntityFrameworkCore;
using Fiora.Domain.Entities;
using Fiora.Infrastructure.Json;
using Fiora.Services.Import;
using Xunit;

namespace Fiora.Consumption.Tests;

/// <summary>Espelho de estoque (R_CONF_LOTE) em CSV, com fixtures sintéticas no leiaute exportado pelo Soul MV.</summary>
public class StockMirrorCsvTests(ConsumptionDatabase database) : IClassFixture<ConsumptionDatabase>
{
    private const string Header = "Produto,,Unidade,Estoque Atual,,Lote,,Validade,,Est.,,Qt Kit,,Endereço,,Quantidade,,Qt. Dig.,Fabricante";

    private static string Row(string code, string name, string unit, string total, string batch, string validity, string location, string quantity) =>
        $"{code},{name},{unit},,{total},,{batch},,{validity},,{location},,\"0,000\",,,,{quantity},,";

    private static MemoryStream Csv(params string[] lines) => new(Encoding.Latin1.GetBytes(string.Join("\r\n", lines) + "\r\n"));

    // Produto sem lote, produto com lote sem dígito, lote repetido com duas validades e quebra de página.
    private static readonly string[] Mirror =
    [
        Header,
        Row("00777", "ABAIXADOR DE LINGUA SINTETICO", "UNIDADE", "\"1.700,000\"", "", "", "996", "\"1.700,000\""),
        Row("1234", "SORO SINTETICO", "FRASCO", "\"30,500\"", "ABC", "31/08/2027", "997", "\"10,500\""),
        Row("", "", "", "", "ABC", "31/08/2027", "1137", "\"5,000\""),
        Row("", "", "", "", "L2", "30/06/2027", "999", "\"6,000\""),
        Row("", "", "", "", "L2", "31/05/2027", "999", "\"9,000\""),
        Row("555", "LUVA SINTETICA COM NOME", "CAIXA", "\"4,000\"", "X1", "01/01/2028", "998", "\"4,000\""),
        Header,
        Row("555", "QUEBRADO", "", "\"4,000\"", "", "", "", ""),
    ];

    [Fact]
    public async Task ReaderKeepsUntrackedProductsLettersOnlyLotsAndPageBreaks()
    {
        using var stream = Csv(Mirror);
        var products = await StockMirrorCsvReader.ReadAsync(stream, CancellationToken.None);
        Assert.Equal(["00777", "1234", "555"], products.Select(p => p.Code));
        var untracked = Assert.Single(products[0].Batches);
        Assert.Equal("", untracked.Batch);
        Assert.Null(untracked.Validity);
        Assert.Equal(1700m, Assert.Single(untracked.Locations).Quantity);
        Assert.Equal(["ABC", "L2"], products[1].Batches.Select(b => b.Batch));
        Assert.Equal(30.5m, products[1].Batches.SelectMany(b => b.Locations).Sum(l => l.Quantity));
        Assert.Equal("LUVA SINTETICA COM NOME QUEBRADO", products[2].Name);
        Assert.Equal("CAIXA", products[2].Unit);
    }

    // Página só com continuação de produto: o Soul MV omite a coluna vazia da descrição no cabeçalho e nas linhas.
    [Fact]
    public async Task ReaderRealignsPageWithoutEmptyColumns()
    {
        using var stream = Csv(
            Header,
            Row("499", "EPINEFRINA SINTETICA", "AMPOLA", "\"30,000\"", "L1", "31/03/2027", "993", "\"20,000\""),
            "Produto,Unidade,Estoque Atual,,Lote,,Validade,,Est.,,Qt Kit,,Endereço,,Quantidade,,Qt. Dig.,Fabricante",
            "499,,,\"30,000\",,L1,,31/03/2027,,994,,\"0,000\",,,,\"6,000\",,",
            ",,,,,L2,,30/04/2027,,995,,\"0,000\",,,,\"4,000\",,",
            Header,
            Row("500", "LUVA SINTETICA", "CAIXA", "\"2,000\"", "", "", "996", "\"2,000\""));
        var products = await StockMirrorCsvReader.ReadAsync(stream, CancellationToken.None);
        Assert.Equal(["499", "500"], products.Select(p => p.Code));
        Assert.Equal("EPINEFRINA SINTETICA", products[0].Name);
        Assert.Equal(["L1", "L2"], products[0].Batches.Select(b => b.Batch));
        Assert.Equal(["993", "994"], products[0].Batches[0].Locations.Select(l => l.LocationId));
        Assert.Equal(new DateTime(2027, 4, 30), products[0].Batches[1].Validity);
        Assert.Equal(2m, Assert.Single(products[1].Batches).Locations.Single().Quantity);
    }

    // O Soul MV pode informar um estoque atual até 2 unidades (ou 1%) acima da soma dos lotes: vale a soma, com aviso.
    [Fact]
    public async Task ReaderAcceptsSmallGapBetweenCurrentStockAndBatchesWithWarning()
    {
        using var stream = Csv(Header,
            Row("10", "CEFAZOLINA SINTETICA", "FRASCO", "\"590,000\"", "L1", "29/02/2028", "997", "\"588,000\""),
            Row("11", "DIPIRONA SINTETICA", "AMPOLA", "\"10.892,000\"", "L2", "31/12/2027", "999", "\"10.890,000\""),
            Row("12", "LUVA SINTETICA", "CAIXA", "\"4,000\"", "", "", "996", "\"4,000\""));
        var differences = new List<StockMirrorDifference>();
        var products = await StockMirrorCsvReader.ReadAsync(stream, CancellationToken.None, differences);
        Assert.Equal([588m, 10890m, 4m], products.Select(p => p.TotalStock));
        Assert.Equal([("10", 590m, 588m), ("11", 10892m, 10890m)], differences.Select(d => (d.Code, d.Informed, d.Batches)));
    }

    [Theory]
    [InlineData("estoque atual diferente da soma")]
    [InlineData("lotes acima do estoque atual")]
    [InlineData("cabeçalho sem coluna com título")]
    [InlineData("sem cabeçalho")]
    [InlineData("cabeçalho errado")]
    [InlineData("validade inválida")]
    public async Task ReaderRejectsIncompleteOrForeignFiles(string scenario)
    {
        string[] lines = scenario switch
        {
            "estoque atual diferente da soma" => [Header, Row("1", "A", "UN", "\"5,000\"", "L", "01/01/2028", "996", "\"1,000\"")],
            "lotes acima do estoque atual" => [Header, Row("1", "A", "UN", "\"1,000\"", "L", "01/01/2028", "996", "\"2,000\"")],
            "sem cabeçalho" => [Row("1", "A", "UN", "\"1,000\"", "L", "01/01/2028", "996", "\"1,000\"")],
            "cabeçalho errado" => ["Produto,Descrição,Quantidade", "1,A,2"],
            "cabeçalho sem coluna com título" => [Header.Replace("Unidade,", ""), "1,A,,\"1,000\",,L,,01/01/2028,,996,,\"0,000\",,,,\"1,000\",,"],
            _ => [Header, Row("1", "A", "UN", "\"1,000\"", "L", "2028-01-01", "996", "\"1,000\"")],
        };
        using var stream = Csv(lines);
        await Assert.ThrowsAsync<InvalidDataException>(() => StockMirrorCsvReader.ReadAsync(stream, CancellationToken.None));
    }

    [Fact]
    public async Task ImporterAcceptsCsvAndRejectsOtherExtensions()
    {
        var importer = new StockMirrorImport(new(), new(new NoDatabaseFactory()));
        using var text = Csv(Mirror);
        await Assert.ThrowsAsync<InvalidDataException>(() => importer.ImportAsync(text, "espelho.xlsx"));
        using var foreign = Csv("Produto,Descrição,Quantidade", "1,A,2");
        await Assert.ThrowsAsync<InvalidDataException>(() => importer.ImportAsync(foreign, "espelho.csv"));
    }

    [PostgresFact]
    public async Task CsvImportStoresUntrackedBalancesAndSumsRepeatedLots()
    {
        await database.ClearAsync();
        using var stream = Csv(Mirror);
        var count = await new StockMirrorImport(new(), new PdfStorageService(database)).ImportAsync(stream, "R_CONF_LOTE.CSV");
        Assert.Equal(3, count.Items);
        await using var db = database.CreateDbContext();
        var balances = await db.StockBalances.AsNoTracking().Include(b => b.Item).Include(b => b.Batch).Include(b => b.Location).ToListAsync();
        var untracked = Assert.Single(balances, b => b.Item.Code == "00777");
        Assert.Equal(Batch.Untracked, untracked.Batch.BatchNumber);
        Assert.Equal(Batch.NoExpiry, untracked.Batch.Validity);
        Assert.Equal(1700m, untracked.Quantity);
        // As duas linhas do lote L2 no 999 viram um saldo de 15, com a validade mais próxima.
        var repeated = Assert.Single(balances, b => b.Batch.BatchNumber == "L2");
        Assert.Equal(15m, repeated.Quantity);
        Assert.Equal(new DateOnly(2027, 5, 31), DateOnly.FromDateTime(repeated.Batch.Validity));
        Assert.Equal(30.5m, balances.Where(b => b.Item.Code == "1234").Sum(b => b.Quantity));
        Assert.Contains(balances, b => b.Batch.BatchNumber == "ABC" && b.Location.Code == "1137");

        // Reimportar o mesmo espelho não duplica nem soma saldos de importações anteriores.
        using var again = Csv(Mirror);
        await new StockMirrorImport(new(), new PdfStorageService(database)).ImportAsync(again, "R_CONF_LOTE.csv");
        await using var check = database.CreateDbContext();
        Assert.Equal(balances.Count, await check.StockBalances.CountAsync());
        Assert.Equal(15m, (await check.StockBalances.SingleAsync(b => b.Batch.BatchNumber == "L2")).Quantity);
    }
}
