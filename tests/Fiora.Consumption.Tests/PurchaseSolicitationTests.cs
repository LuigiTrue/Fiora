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

    // ------------------------------------------------------------------ layout de colunas do Soul MV (sintético)

    private static void Put(PdfPageBuilder page, PdfDocumentBuilder.AddedFont font, double x, double top, string text) =>
        page.AddText(text, 7, new PdfPoint(x, 595 - top), font);

    /// <summary>Página no arranjo do "Relatório de Solicitação de Compras": colunas, quebras de linha, rateio e especificação.</summary>
    private static byte[] MvReport()
    {
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        var first = builder.AddPage(PageSize.A4, false);
        void Head(PdfPageBuilder page, int number)
        {
            Put(page, font, 0, 8, "HOSPITAL DE TESTE");
            Put(page, font, 683, 8, "Pagina: " + number + " /2");
            Put(page, font, 2, 32, "Relatorio de Solicitacao de Compras");
        }
        Head(first, 1);
        Put(first, font, 40, 52, "Solicitacao:900001");
        Put(first, font, 562, 62, "Data Solic.:01/12/2026");
        Put(first, font, 704, 62, "Data Maxima:08/12/2026");
        Put(first, font, 41, 62, "Solicitante: PESSOA DE TESTE");
        Put(first, font, 59, 72, "Setor: 1234");
        Put(first, font, 123, 72, "SETOR DE TESTE");
        Put(first, font, 533, 72, "Data da Impressao: 02/12/2026");
        Put(first, font, 54, 82, "Motivo: 22");
        Put(first, font, 123, 82, "COMPRA DE ROTINA");
        Put(first, font, 570, 82, "Situacao: NAO ATENDIDA");
        foreach (var (x, t) in new[] { (6.4, "Seq"), (106.0, "Produto"), (216.2, "Clas.ABC"), (264.1, "Unidade"), (311.3, "Quantidade"), (369.2, "Cons."),
            (392.3, "Med"), (410.1, "Mensal"), (461.0, "Est.Atual"), (527.4, "Quantidade"), (594.1, "Data"), (640.2, "Vlr"), (652.2, "Unitario"), (745.0, "Fornecedor") })
            Put(first, font, x, 140, t);
        void Item(PdfPageBuilder page, double top, string seq, string code, string[] product, string abc, string[] unit, string qty, string date,
            string price, string supplier, string rateio)
        {
            Put(page, font, 10.8, top, seq);
            Put(page, font, 26, top, code);
            for (var i = 0; i < product.Length; i++) Put(page, font, 63, top + i * 9, product[i]);
            Put(page, font, 230.6, top, abc);
            for (var i = 0; i < unit.Length; i++) Put(page, font, 258, top + i * 9, unit[i]);
            Put(page, font, 320, top, qty);
            Put(page, font, 395, top, "0,00");
            Put(page, font, 466, top, "10,00");
            Put(page, font, 530, top, qty);
            Put(page, font, 582.5, top, date);
            Put(page, font, 648, top, price);
            Put(page, font, 700, top, supplier);
            Put(page, font, 0, top + 33, "Rateio:");
            Put(page, font, 30, top + 39, "1234 - SETOR DE TESTE");
            Put(page, font, 125, top + 39, rateio);
            Put(page, font, 318, top + 39, qty);
        }
        Item(first, 152, "1", "000123", ["SORO DE TESTE SOL INJ", "500ML"], "A", ["SISTEMA", "FECHADO 500ML"], "1.000,00", "20/11/2026", "4,5000",
            "DISTRIBUIDORA ALFA DE TESTE", "SISTEMA FECHADO 500ML");
        Put(first, font, 90, 205, "Especificacao: TEXTO DE TESTE QUE NAO E ITEM 999 UN 10,00");
        Item(first, 222, "2", "4567", ["COMPRIMIDO DE TESTE 20MG"], "C", ["COMPRIMID", "O"], "300,00", "18/11/2026", "0,2500", "FORNECEDOR BETA",
            "COMPRIMIDO");
        var second = builder.AddPage(PageSize.A4, false);
        Head(second, 2);
        Item(second, 70, "3", "89012", ["AMPOLA DE TESTE 10MG/ML", "2ML (M)"], "B", ["AMPOLA DE", "2 ML"], "50,00", "15/11/2026", "3,1000",
            "DISTRIBUIDORA ALFA DE TESTE", "AMPOLA DE 2 ML");
        Put(second, font, 150, 160, "Valor Total");
        Put(second, font, 150, 170, "4.730,00");
        Put(second, font, 130, 180, "Valor Total da Solicitacao");
        return builder.Build();
    }

    [Fact]
    public void SoulMvReportIsReadByColumns()
    {
        var read = Assert.Single(SolicitationPdf.Read(MvReport(), "R_SOL_COM_ANA_900001.pdf"));
        Assert.Equal("900001", read.Number);
        Assert.Equal(new DateOnly(2026, 12, 1), read.IssuedOn);
        Assert.Equal(new DateOnly(2026, 12, 8), read.Deadline);
        Assert.Equal("SETOR DE TESTE", read.Requester);
        Assert.Equal("COMPRA DE ROTINA", read.Reason);
        Assert.Equal("NAO ATENDIDA", read.MvStatus);
        Assert.Equal(4730m, read.Total);
        Assert.Equal(2, read.Pages);
        Assert.Null(read.Warning);
        Assert.Equal(new[] { "000123", "4567", "89012" }, read.Items.Select(i => i.Code));
        Assert.Equal(new[] { "SORO DE TESTE SOL INJ 500ML", "COMPRIMIDO DE TESTE 20MG", "AMPOLA DE TESTE 10MG/ML 2ML (M)" },
            read.Items.Select(i => i.Description));
        // A unidade vem da linha de rateio, inteira, e não das duas metades quebradas na coluna.
        Assert.Equal(new[] { "SISTEMA FECHADO 500ML", "COMPRIMIDO", "AMPOLA DE 2 ML" }, read.Items.Select(i => i.Unit));
        Assert.Equal(new[] { 1000m, 300m, 50m }, read.Items.Select(i => i.Quantity));
        Assert.Equal(new[] { "A", "C", "B" }, read.Items.Select(i => i.Abc));
        Assert.Equal(new[] { "DISTRIBUIDORA ALFA DE TESTE", "FORNECEDOR BETA", "DISTRIBUIDORA ALFA DE TESTE" }, read.Items.Select(i => i.LastSupplier));
        Assert.Equal(new decimal?[] { 4.5m, .25m, 3.1m }, read.Items.Select(i => i.LastPrice));
        Assert.Equal(new DateOnly(2026, 11, 18), read.Items[1].LastPurchaseOn);
        // Conferência do próprio relatório: soma de quantidade × último preço igual ao total impresso.
        Assert.Equal(read.Total, read.Items.Sum(i => i.Quantity * i.LastPrice!.Value));
    }

    [Fact]
    public void SoulMvUnitsAreComparedByKind()
    {
        Assert.Equal("AMP", SolicitationCheck.UnitKey("AMPOLA DE 1 ML"));
        Assert.Equal("AMP", SolicitationCheck.UnitKey("AMP 250MG"));
        Assert.Equal("FR", SolicitationCheck.UnitKey("FR 100 ML"));
        Assert.Equal("FA", SolicitationCheck.UnitKey("FRASCO/AMPOLA"));
        Assert.Equal("FA", SolicitationCheck.UnitKey("FR/AMP 500MG"));
        Assert.Equal("CP", SolicitationCheck.UnitKey("COMPRIMIDO"));
        Assert.True(SolicitationCheck.Comparable("UN", "AMP 250MG"));
        Assert.True(SolicitationCheck.Comparable("FA", "FR/AMP 500MG"));
        Assert.False(SolicitationCheck.Comparable("CX", "AMP 250MG"));
    }

    [Fact]
    public void BoxWithoutContentsConvertsByPriceAndAsksToCheck()
    {
        var lines = new[] { new SolicitationLineRef(1, "1", "6068", "ANTIBIOTICO DE TESTE PO P/ SOL INJ 500MG", "FR 500MG", 800, 0, 4.33m, "ALFA") };
        var match = Assert.Single(SolicitationCheck.Match(lines, [new("X", "Antibiotico de teste 500mg po liof", "CX", 10, 216.5m)]));
        Assert.Equal(50, match.Factor);
        Assert.Equal("preço", match.Basis);
        Assert.Equal(500, match.Counted);
        Assert.Contains("pela razão de preço: confira", Assert.Single(SolicitationCheck.Findings(lines, [match]).Findings).Text);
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
    public async Task SoulMvUploadNeedsTheQuotationAndKeepsTheLastPurchase()
    {
        var factory = new Factory();
        var service = Service(factory);
        await Assert.ThrowsAsync<SupportingPdfException>(() => service.ImportFileAsync(MvReport(), "R_SOL_COM_ANA_900001.pdf", null, "teste", CancellationToken.None));
        await service.ImportFileAsync(MvReport(), "R_SOL_COM_ANA_900001.pdf", "7654321", "teste", CancellationToken.None);
        var stored = Assert.Single((await service.ReadAsync(false, true, CancellationToken.None)).Solicitations);
        Assert.Equal("7654321", stored.Quotation);
        Assert.Equal("NAO ATENDIDA", stored.MvStatus);
        Assert.Equal(new DateOnly(2026, 12, 8), stored.Deadline);
        Assert.Equal(4730m, stored.Total);
        Assert.Equal(new[] { "A", "C", "B" }, stored.Lines.Select(l => l.Abc));
        Assert.Equal(.25m, stored.Lines[1].LastPrice);
        Assert.Equal("SISTEMA FECHADO 500ML", stored.Lines[0].Unit);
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
