using System.Text;
using Fiora.Domain.Entities;
using Fiora.Models.Purchasing;
using Fiora.Services.Import;
using Fiora.Services.Purchasing;
using Xunit;

namespace Fiora.Consumption.Tests;

public class StockPositionReaderTests
{
    internal const string Head = ",,,Estoq,Unidade,Est. Mínimo,Est. Máximo,P. Pedido,Estoque Atual,Custo Médio,Vl. Total\n,Produto,,,,,,,,,\n";
    // Posição sintética: duas espécies, código com zeros à esquerda e o mesmo produto em dois estoques.
    internal static string Sample(string grand = "1.258,50") =>
        "Espécie:,,  1   MATERIAL HOSPITALAR,,,,,,,,\nClasse:,,  1   MATERIAL DE LABORATORIO,,,,,,,,\nSub-Classe:,,  4   VIDRARIA,,,,,,,,\n" + Head +
        ",,  0042   LUVA  DE PROCEDIMENTO M,999,CX,\"10,0000\",\"40,0000\",\"15,0000\",\"20,0000\",\"12,5000\",\"250,0000\"\n" +
        ",,  0042   LUVA  DE PROCEDIMENTO M,996,CX,\"0,0000\",\"0,0000\",\"0,0000\",\"8,0000\",\"12,5000\",\"100,0000\"\n" +
        ",,Total da Espécie:,,,,,,,,\"350,00\"\n" +
        "Espécie:,,  12   MEDICAMENTOS,,,,,,,,\nClasse:,,  1   AP DIGEST METAB E NUTRIENTES,,,,,,,,\nSub-Classe:,,  16   HEMODIALISE,,,,,,,,\n" + Head +
        ",,\"  7001   BICARBONATO 8,4%\",999,FR,\"0,0000\",\"0,0000\",\"0,0000\",\"1.000,0000\",\"0,9085\",\"908,5000\"\n" +
        ",,Total da Espécie:,,,,,,,,\"908,50\"\n,,Total Geral:,,,,,,,,\"" + grand + "\"\n";

    internal static MemoryStream Csv(string text)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return new(Encoding.GetEncoding(1252).GetBytes(text));
    }

    [Fact]
    public async Task ReadsHierarchyKeepsLeadingZerosAndChecksTotals()
    {
        var file = await StockPositionCsvReader.ReadAsync(Csv(Sample()), default);
        Assert.Equal(1258.50m, file.Total);
        var glove = file.Rows[0];
        Assert.Equal(("0042", "LUVA DE PROCEDIMENTO M", "999", "1 MATERIAL HOSPITALAR", "1 MATERIAL DE LABORATORIO", "4 VIDRARIA"),
            (glove.Code, glove.Name, glove.StockCode, glove.Species, glove.Class, glove.Subclass));
        Assert.Equal((10m, 40m, 15m, 20m, 12.5m, 250m), (glove.Minimum, glove.Maximum, glove.ReorderPoint, glove.Quantity, glove.AverageCost, glove.Value));
        Assert.Equal(1000m, file.Rows[2].Quantity);
    }

    [Theory]
    [InlineData("1.258,60", "Total geral de 1.258,60 não confere")]
    public async Task RejectsTotalsThatDoNotMatch(string grand, string message) =>
        Assert.Contains(message, (await Assert.ThrowsAsync<InvalidDataException>(() => StockPositionCsvReader.ReadAsync(Csv(Sample(grand)), default))).Message);

    [Fact]
    public async Task RejectsBrokenFiles()
    {
        async Task<string> Fail(string text) => (await Assert.ThrowsAsync<InvalidDataException>(() => StockPositionCsvReader.ReadAsync(Csv(text), default))).Message;
        var duplicated = Sample().Replace(",996,CX,", ",999,CX,");
        Assert.Contains("Produto 0042 repetido no estoque 999", await Fail(duplicated));
        Assert.Contains("Total geral da posição de estoque não encontrado", await Fail(Sample()[..Sample().IndexOf(",,Total Geral", StringComparison.Ordinal)]));
        Assert.Contains("Cabeçalho da posição de estoque", await Fail(Sample().Replace(Head, "")));
        Assert.Contains("Total da espécie 1 MATERIAL HOSPITALAR", await Fail(Sample().Replace("\"350,00\"", "\"351,00\"")));
        Assert.Contains("Estrutura inesperada", await Fail("Produto,Unidade\n"));
    }

    [Fact]
    public void SpeciesSuggestsTheStageOnlyWhenTheMatchIsClear()
    {
        Assert.Equal(0, StockFamily.Section("12 MEDICAMENTOS", "1 ANTIBIOTICOS"));
        Assert.Equal(Sections.Hemodialysis, StockFamily.Section("12 MEDICAMENTOS", "16 HEMODIALISE"));
        Assert.Equal(1, StockFamily.Section("1 MATERIAL HOSPITALAR"));
        Assert.Equal(2, StockFamily.Section("3 MATERIAL DE HIGIENE E LIMPEZA"));
        Assert.Equal(3, StockFamily.Section("4 IMPRESSOS E MAT. DE EXPEDIENTE"));
        Assert.Equal(Sections.Nutrition, StockFamily.Section("79 DIETAS ENTERAIS"));
        Assert.Null(StockFamily.Section("25 EQUIP COPA / NUTRICAO PERMANENTE"));
        Assert.Null(StockFamily.Section("2 PRODUTO QUIMICO"));
    }
}

public class StockPositionServiceTests(ConsumptionDatabase database) : IClassFixture<ConsumptionDatabase>
{
    [PostgresFact]
    public async Task ImportComparesWithTheSameDayMirrorAndSuggestsTheStage()
    {
        await database.ClearAsync();
        var day = new DateOnly(2026, 12, 1);
        await using var db = database.CreateDbContext();
        var caf = db.Locations.FirstOrDefault(l => l.Code == "999") ?? new Location { Code = "999", Name = "CAF" };
        var almox = db.Locations.FirstOrDefault(l => l.Code == "996") ?? new Location { Code = "996", Name = "Almoxarifado" };
        var glove = new Item { Code = "0042", Name = "Luva", Unit = "CX", ItemType = ItemType.UnconfirmedUse, CreatedAt = DateTime.UtcNow };
        var gauze = new Item { Code = "0099", Name = "Gaze", Unit = "PCT", ItemType = ItemType.Material, CreatedAt = DateTime.UtcNow };
        var lookalike = new Item { Code = "42", Name = "Outro produto", Unit = "UN", ItemType = ItemType.Material, CreatedAt = DateTime.UtcNow };
        db.AddRange(glove, gauze, lookalike);
        db.AddRange(caf, almox);
        await db.SaveChangesAsync();
        db.AddRange(
            new StockSnapshot { Day = day, LocationId = caf.Id, ItemId = glove.Id, BatchNumber = "L1", Validity = day.AddYears(1), Quantity = 12, Unit = "CX", CapturedAt = DateTime.UtcNow },
            new StockSnapshot { Day = day, LocationId = caf.Id, ItemId = glove.Id, BatchNumber = "L2", Validity = day.AddYears(1), Quantity = 8, Unit = "CX", CapturedAt = DateTime.UtcNow },
            new StockSnapshot { Day = day, LocationId = almox.Id, ItemId = glove.Id, BatchNumber = "L1", Validity = day.AddYears(1), Quantity = 5, Unit = "CX", CapturedAt = DateTime.UtcNow },
            new StockSnapshot { Day = day, LocationId = almox.Id, ItemId = gauze.Id, BatchNumber = "L9", Validity = day.AddYears(1), Quantity = 30, Unit = "PCT", CapturedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();

        var positions = new StockPositionService(database, TimeProvider.System);
        await Assert.ThrowsAsync<InvalidDataException>(() => positions.ImportAsync(StockPositionReaderTests.Csv(StockPositionReaderTests.Sample()), "pos.csv",
            DateOnly.FromDateTime(DateTime.UtcNow).AddDays(2), "Gestora", default));
        var summary = await positions.ImportAsync(StockPositionReaderTests.Csv(StockPositionReaderTests.Sample()), "R_POS_EST.csv", day, "Gestora", default);
        Assert.Equal((3, 2, 1, 1, (DateOnly?)day, 2), (summary.Lines, summary.Products, summary.Unknown, summary.WithSection, summary.MirrorDay, summary.Compared));
        // 999: 20 = 12 + 8, confere. 996: posição 8 contra 5 no espelho. A gaze tem saldo no espelho e não está na posição.
        Assert.Equal([("0099", "996", (decimal?)null, (decimal?)30m, -30m), ("0042", "996", 8m, 5m, 3m)],
            summary.Differences.Select(d => (d.Code, d.StockCode, d.Position, d.Mirror, d.Difference)));
        Assert.Equal([("996", "Almoxarifado"), ("999", "CAF")], summary.Stocks.Select(s => (s.Code, s.Name)));
        Assert.All(summary.Differences, d => Assert.Equal("Almoxarifado", d.StockName));
        Assert.Equal((10m, 40m, 15m), (summary.References.Single().Minimum, summary.References.Single().Maximum, summary.References.Single().ReorderPoint));

        // Reimportar a mesma data substitui a posição; o código 42 não casa com 0042.
        await positions.ImportAsync(StockPositionReaderTests.Csv(StockPositionReaderTests.Sample()), "R_POS_EST (2).csv", day, "Gestora", default);
        var overview = await positions.ReadAsync(true, default);
        Assert.Equal([day], overview.Dates);
        Assert.Equal(("R_POS_EST (2).csv", 3), (overview.Latest!.FileName, overview.Latest.Lines));
        Assert.Equal(3, db.Set<StockPositionLine>().Count());
        Assert.DoesNotContain(db.Set<StockPositionLine>(), l => l.ItemId == lookalike.Id);

        // A luva não tem tipo nem setor pelo saldo: a espécie sugere Materiais na aba Sem etapa.
        var requests = new PurchaseRequestService(database, TimeProvider.System);
        var request = new PurchaseRequest { Id = Guid.NewGuid(), Owner = "Compras", Description = "Teste", Reference = day };
        await requests.CreateAsync(request, Sections.Current.Select(_ => new Coverage()).ToArray());
        var view = await requests.OpenAsync(request.Id);
        Assert.Equal(Sections.Unclassified, view.Lines.Single(l => l.ItemId == glove.Id).Section);
        var family = view.Families[glove.Id];
        Assert.Equal((1, "1 MATERIAL HOSPITALAR", day), (family.Section!.Value, family.Species, family.PositionDate));
        Assert.False(view.Families.ContainsKey(gauze.Id));
    }
}
