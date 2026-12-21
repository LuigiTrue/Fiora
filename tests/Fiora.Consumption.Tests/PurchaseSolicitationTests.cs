using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Fiora.Data;
using Fiora.Infrastructure.Json;
using Fiora.Models;
using Fiora.Models.Purchasing;
using Fiora.Services.Documents;
using Fiora.Services.Drive;
using Fiora.Services.Purchasing;
using Fiora.Services.Tracking;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;
using Xunit;

namespace Fiora.Consumption.Tests;

// Solicitações, NFs e produtos sintéticos. Nenhum documento real do hospital entra nos testes.
public class PurchaseSolicitationTests
{
    /// <summary>Relatório no formato de colunas: cada célula é um texto solto na mesma altura, como o PDF do Soul MV.</summary>
    private static byte[] Pdf(params (double X, string Text)[][][] pages)
    {
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        foreach (var lines in pages)
        {
            var page = builder.AddPage(PageSize.A4, false);
            var y = page.PageSize.Height - 40;
            foreach (var cells in lines)
            {
                foreach (var (x, text) in cells) page.AddText(text, 8, new PdfPoint(x, y), font);
                y -= 16;
            }
        }
        return builder.Build();
    }

    private static (double, string)[] Row(params string[] cells) => cells.Select((c, i) => (30 + i * 90.0, c)).ToArray();
    private static (double, string)[] Text(string text) => [(30, text)];

    private static (double, string)[] Item(string seq, string code, string description, string unit, string quantity) =>
        [(30, seq), (60, code), (110, description), (480, unit), (540, quantity)];

    private static byte[] Solicitation(string number, params (double, string)[][] items) => Pdf(
        new[] { Text("HOSPITAL DE TESTE - SOUL MV"), Text($"SOLICITACAO DE COMPRA N: {number}"),
            Row("Data Emissao: 10/12/2026", "Setor Solicitante: ALMOXARIFADO CENTRAL"), Text("Cotacao: 1234567"),
            Row("Item", "Produto", "Descricao", "Unidade", "Qtde") }.Concat(items)
            .Append(Text("Total de itens: " + items.Length)).Append(Text("Pagina 1 de 1")).ToArray());

    [Fact]
    public void ReaderRebuildsLinesAndKeepsLeadingZeros()
    {
        var pdf = Solicitation("000321",
            Item("1", "001234", "LUVA PROCEDIMENTO LATEX M", "CX", "100"),
            Item("2", "004321", "SERINGA DESCARTAVEL 10 ML", "UN", "1.500"),
            Item("3", "000777", "AGULHA HIPODERMICA 25X7", "UN", "2.000,5"));

        var read = Assert.Single(SolicitationPdf.Read(pdf, "R_SOL_COM_000321.pdf"));

        Assert.Equal("321", read.Number);
        Assert.Equal("1234567", read.Quotation);
        Assert.Equal(new DateOnly(2026, 12, 10), read.IssuedOn);
        Assert.Equal(new[] { "001234", "004321", "000777" }, read.Items.Select(i => i.Code));
        Assert.Equal(new[] { 100m, 1500m, 2000.5m }, read.Items.Select(i => i.Quantity));
        Assert.Equal("SERINGA DESCARTAVEL 10 ML", read.Items[1].Description);
        Assert.Equal("CX", read.Items[0].Unit);
        Assert.Null(read.Warning);
    }

    [Fact]
    public void ItemLinesAcceptValuesAfterTheQuantityAndIgnoreTotals()
    {
        Assert.Equal(("001234", "Luva proced. M", "CX", 10m), SolicitationPdf.Item("1 001234 Luva proced. M CX 10 12,50 125,00"));
        Assert.Equal(("123456", "Soro fisiologico 0,9% 500 ml", "FR", 48m), SolicitationPdf.Item("123456 Soro fisiologico 0,9% 500 ml FR 48"));
        Assert.Null(SolicitationPdf.Item("Total de itens 3 UN 10"));
        Assert.Null(SolicitationPdf.Item("Pagina 1 de 2"));
        Assert.Null(SolicitationPdf.Item("12/12/2026 Usuario TESTE UN 1"));
    }

    [Fact]
    public void FileNumberIsUsedWhenTheHeaderHasNone()
    {
        var pdf = Pdf(new[] { Text("RELATORIO DE ITENS"), Item("1", "001234", "LUVA PROCEDIMENTO M", "CX", "5") });
        Assert.Equal("55", Assert.Single(SolicitationPdf.Read(pdf, "R_SOL_COM_00055.pdf")).Number);
        Assert.Empty(SolicitationPdf.Read(pdf, "relatorio.pdf"));
    }

    [Fact]
    public void TwoSolicitationsInOneFileAreSplitByNumber()
    {
        var pdf = Pdf(
            new[] { Text("SOLICITACAO DE COMPRA N: 10"), Item("1", "001234", "LUVA PROCEDIMENTO M", "CX", "5") },
            new[] { Text("SOLICITACAO DE COMPRA N: 11"), Item("1", "004321", "SERINGA 10 ML", "UN", "50") });
        var read = SolicitationPdf.Read(pdf, null);
        Assert.Equal(new[] { "10", "11" }, read.Select(r => r.Number));
        Assert.Equal("004321", Assert.Single(read[1].Items).Code);
    }

    [Fact]
    public void FolderFilesNamedAsSolicitationAreRecognized()
    {
        Assert.Equal("Pedido de compras", QuotationFolders.Classify("R_SOL_COM_000321.pdf", "1234567").Kind);
        Assert.Equal("Pedido de compras", QuotationFolders.Classify("Solicitação de compra 321.pdf", null).Kind);
    }

    private static SolicitationLineRef Line(int id, string code, string description, string unit, decimal quantity, decimal delivered = 0) =>
        new(id, "321", code, description, unit, quantity, delivered);

    [Fact]
    public void MatchingUsesTheDescriptionAndFlagsEveryKindOfDivergence()
    {
        var lines = new[]
        {
            Line(1, "001234", "LUVA PROCEDIMENTO LATEX M", "CX", 100),
            Line(2, "004321", "SERINGA DESCARTAVEL 10 ML", "UN", 1500, delivered: 500),
            Line(3, "000777", "AGULHA HIPODERMICA 25X7", "UN", 2000),
            Line(4, "000888", "ALCOOL ETILICO 70% 1 L", "FR", 24),
        };
        var invoice = SolicitationCheck.Group(new[]
        {
            new InvoiceXmlItem("L-M", "Luva de procedimento latex tam M c/100", "CX", 60, 25m, 1500m),
            new InvoiceXmlItem("L-M", "Luva de procedimento latex tam M c/100", "CX", 20, 25m, 500m),
            new InvoiceXmlItem("SER10", "Seringa descartavel 10ml sem agulha", "UND", 1200, .3m, 360m),
            new InvoiceXmlItem("AG", "Agulha hipodermica 25x7 cx c/ 100 un", "CX", 20, 10m, 200m),
            new InvoiceXmlItem("GAZE", "Compressa de gaze 7,5x7,5", "PCT", 10, 5m, 50m),
        });
        Assert.Equal(80, invoice.Single(i => i.Code == "L-M").Quantity);

        var matches = SolicitationCheck.Match(lines, invoice);
        Assert.Equal(1, matches.Single(m => m.Invoice.Code == "L-M").Line!.Id);
        var needle = matches.Single(m => m.Invoice.Code == "AG");
        Assert.Equal(3, needle.Line!.Id);
        Assert.Equal(100, needle.Factor);
        Assert.Equal(2000, needle.Counted);
        Assert.Null(matches.Single(m => m.Invoice.Code == "GAZE").Line);

        var (findings, waiting) = SolicitationCheck.Findings(lines, matches);
        Assert.Contains(findings, f => f.Kind == SolicitationCheck.Short && f.Code == "001234" && f.Missing == 20);
        // Saldo da seringa: 1.500 pedidos, 500 já entregues por outra NF. Vieram 1.200: 200 a mais.
        Assert.Contains(findings, f => f.Kind == SolicitationCheck.Over && f.Code == "004321" && f.Missing == -200);
        Assert.Contains(findings, f => f.Kind == SolicitationCheck.Outside && f.Description.StartsWith("Compressa"));
        Assert.DoesNotContain(findings, f => f.Code == "000777");
        Assert.Equal("000888", Assert.Single(waiting).Code);

        var block = SolicitationCheck.Block(["321"], "1234567", findings, waiting, matches.Count(m => m.Line != null));
        Assert.StartsWith("Solicitação 321 · cotação 1234567\n3 divergências", block);
        Assert.Contains("Faltam 20.", block);
        Assert.Contains("200 a mais", block);
        Assert.Contains("Sem entrega nesta NF: 1 item(ns)", block);
        Assert.True(block.Length <= SolicitationCheck.MaxBlock);
    }

    [Fact]
    public void DifferentMeasuresAreNotTheSameProduct()
    {
        Assert.True(SolicitationCheck.Score("SERINGA DESCARTAVEL 10 ML", "SERINGA DESCARTAVEL 20ML") < SolicitationCheck.MinScore);
        Assert.True(SolicitationCheck.Score("SERINGA DESCARTAVEL 10 ML", "Seringa descart. 10ml") >= SolicitationCheck.MinScore);
        Assert.Equal(0, SolicitationCheck.Score("LUVA PROCEDIMENTO", "Seringa 10 ml"));
    }

    [Fact]
    public void UnitWithoutKnownPackSizeIsFlaggedAndNotCounted()
    {
        var lines = new[] { Line(1, "000777", "AGULHA HIPODERMICA 25X7", "UN", 2000) };
        var matches = SolicitationCheck.Match(lines, [new("AG", "Agulha hipodermica 25x7", "CX", 20)]);
        Assert.Equal(0, matches[0].Counted);
        var finding = Assert.Single(SolicitationCheck.Findings(lines, matches).Findings);
        Assert.Equal(SolicitationCheck.Unit, finding.Kind);
    }

    [Fact]
    public void LongListsAreCutWithinTheCardLimit()
    {
        var findings = Enumerable.Range(1, 60).Select(i => new CheckFinding(SolicitationCheck.Outside,
            $"Produto sintético número {i} com descrição comprida: fora da solicitação (1 UN).", null, "x", null, 1, null, "UN")).ToArray();
        var block = SolicitationCheck.Block(["1"], "1234567", findings, [], 0);
        Assert.True(block.Length <= SolicitationCheck.MaxBlock);
        Assert.Contains("Veja Compras → OC no Fiora.", block);
    }

    // ------------------------------------------------------------------ serviço com banco em memória

    private sealed class Factory : IDbContextFactory<AppDbContext>
    {
        private readonly DbContextOptions<AppDbContext> options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        public AppDbContext CreateDbContext() => new(options);
    }

    private sealed class TestEnvironment : IWebHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Testing";
        public string WebRootPath { get; set; } = "";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public string ApplicationName { get; set; } = "Test";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private static PurchaseSolicitationService Service(Factory factory)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection().Build();
        config["Autentique:StoragePath"] = Directory.CreateTempSubdirectory().FullName;
        var store = new SigningStore(config, new EphemeralDataProtectionProvider(), new TestEnvironment());
        var state = new DriveState(TimeProvider.System);
        // Drive sem credenciais: o serviço trabalha só com o que já está guardado e com PDFs enviados.
        var drive = new GoogleDriveService(new HttpClient(), Options.Create(new GoogleDriveOptions()), state, store, TimeProvider.System);
        return new(factory, new DriveIndex(drive, state, TimeProvider.System), drive, TimeProvider.System,
            NullLogger<PurchaseSolicitationService>.Instance);
    }

    private static string Key(string number)
    {
        var prefix = "35" + "2612" + "11222333000181" + "55" + "001" + number.PadLeft(9, '0') + "1" + "12345678";
        var sum = prefix.Reverse().Select((ch, i) => (ch - '0') * (i % 8 + 2)).Sum();
        return prefix + ((11 - sum % 11) % 11 % 10);
    }

    private static string Xml(string key, string number, params (string Code, string Name, string Unit, string Qty)[] items) =>
        $"""
        <nfeProc xmlns="http://www.portalfiscal.inf.br/nfe"><NFe><infNFe Id="NFe{key}">
        <ide><nNF>{number}</nNF><serie>1</serie></ide><emit><CNPJ>11222333000181</CNPJ><xNome>FORNECEDOR TESTE LTDA</xNome></emit>
        {string.Concat(items.Select((i, n) => $"<det nItem=\"{n + 1}\"><prod><cProd>{i.Code}</cProd><xProd>{i.Name}</xProd><uCom>{i.Unit}</uCom><qCom>{i.Qty}</qCom><vUnCom>1.00</vUnCom><vProd>{i.Qty}</vProd></prod></det>"))}
        </infNFe></NFe></nfeProc>
        """;

    [Fact]
    public async Task StoredSolicitationTracksDeliveriesAcrossInvoices()
    {
        var factory = new Factory();
        var service = Service(factory);
        var pdf = Solicitation("000321",
            Item("1", "001234", "LUVA PROCEDIMENTO LATEX M", "CX", "100"),
            Item("2", "004321", "SERINGA DESCARTAVEL 10 ML", "UN", "1.500"));
        var import = await service.ImportFileAsync(pdf, "R_SOL_COM_000321.pdf", null, "teste", CancellationToken.None);
        Assert.Equal(new[] { "321" }, import.Numbers);

        var first = Key("1001");
        var check = await service.CheckAsync(new(first, "1234567", Xml(first, "1001",
            ("L-M", "Luva de procedimento latex M", "CX", "60.0000"), ("SER", "Seringa descartavel 10ml", "UN", "1500.0000"))),
            "teste", CancellationToken.None);
        Assert.Equal("divergente", check.Status);
        Assert.Equal(new[] { "321" }, check.Solicitations);
        Assert.Contains("Faltam 40.", check.Block);

        // Repetir a preparação do cartão não soma de novo.
        await service.CheckAsync(new(first, "1234567", Xml(first, "1001",
            ("L-M", "Luva de procedimento latex M", "CX", "60.0000"), ("SER", "Seringa descartavel 10ml", "UN", "1500.0000"))),
            "teste", CancellationToken.None);
        var open = Assert.Single((await service.ReadAsync(false, true, CancellationToken.None)).Solicitations);
        Assert.Equal(PurchaseSolicitationService.Partial, open.Status);
        Assert.Equal(new[] { 40m, 0m }, open.Lines.Select(l => l.Missing));
        Assert.Single(open.Invoices);

        var second = Key("1002");
        var rest = await service.CheckAsync(new(second, "1234567", Xml(second, "1002", ("L-M", "Luva de procedimento latex M", "CX", "40"))),
            "teste", CancellationToken.None);
        Assert.Equal("confere", rest.Status);
        Assert.StartsWith("Solicitação 321 · cotação 1234567\nSem divergências", rest.Block);
        Assert.Empty((await service.ReadAsync(false, true, CancellationToken.None)).Solicitations);
        Assert.Equal(PurchaseSolicitationService.Delivered,
            Assert.Single((await service.ReadAsync(true, true, CancellationToken.None)).Solicitations).Status);
    }

    [Fact]
    public async Task CheckWithoutStoredSolicitationExplainsWhatIsMissing()
    {
        var service = Service(new Factory());
        var key = Key("1003");
        var result = await service.CheckAsync(new(key, "7654321", Xml(key, "1003", ("X", "Produto", "UN", "1"))), "teste", CancellationToken.None);
        Assert.Equal("sem-solicitacao", result.Status);
        Assert.Empty(result.Block);
        await Assert.ThrowsAsync<TrackingException>(() => service.CheckAsync(new(key, "7654321", Xml(Key("1004"), "1004")),
            "teste", CancellationToken.None));
    }
}
