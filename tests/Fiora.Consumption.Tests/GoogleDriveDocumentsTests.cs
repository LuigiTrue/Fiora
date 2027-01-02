using Fiora.Services.Documents;
using Fiora.Services.Drive;
using Fiora.Services.Tracking;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;
using Xunit;

namespace Fiora.Consumption.Tests;

// Somente documentos sintéticos, gerados em memória. Nenhum PDF real do hospital entra nos testes.
public class GoogleDriveDocumentsTests
{
    private const string Alfa = "11.222.333/0001-81", Beta = "44.555.666/0001-99";

    private static byte[] Pdf(bool portrait, params string[][] pages)
    {
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        foreach (var lines in pages)
        {
            var page = builder.AddPage(PageSize.A4, portrait);
            var y = page.PageSize.Height - 50;
            foreach (var line in lines)
            {
                if (line.Length > 0) page.AddText(line, 10, new PdfPoint(40, y), font);
                y -= 20;
            }
        }
        return builder.Build();
    }

    private static string[] Supplier(string name, string cnpj, string order) =>
        ["RELATORIO DE PRODUTOS CONFIRMADOS COTACAO N. 1234567", "CEP: 72800-000", name, "DADOS DO FORNECEDOR", "CNPJ: " + cnpj,
         "COD. ORDEM DE COMPRA: " + order, "ITEM 1 LUVA DE PROCEDIMENTO 10 CX"];

    // Página 1: Alfa. Páginas 2 e 3: Beta (a 3 continua a relação de itens). Página 4: total da cotação.
    private static byte[] Quotation() => Pdf(true,
        Supplier("FORNECEDOR ALFA COMERCIO LTDA", Alfa, "900001").Append("Subtotal 100,00").ToArray(),
        Supplier("EMPRESA BETA SA", Beta, "900002"),
        new[] { "ITEM 2 SERINGA 10 ML 50 UN", "ITEM 3 AGULHA 25X7 100 UN", "Subtotal 250,00" },
        new[] { "TOTAL COTACAO 350,00" });

    [Fact]
    public void FolderNamesUseTheNumberAfterIdAndIgnoreOrders()
    {
        Assert.Equal(new[] { ("1234567", true) }, QuotationFolders.Numbers("ID 1234567 - PEDIDO 0012026 - MATERIAL HOSPITALAR"));
        Assert.Equal(new[] { ("7654321", false) }, QuotationFolders.Numbers("COTACAO 7654321 PEDIDO 0012026"));
        Assert.Empty(QuotationFolders.Numbers("PEDIDO 0012026 - LUVAS"));
        Assert.Equal(new[] { "1234567", "2345678" }, QuotationFolders.Numbers("ID 1234567 E ID: 2345678").Select(n => n.Number));
    }

    [Fact]
    public void OnlyTheConfirmedProductsReportIsSignable()
    {
        var report = QuotationFolders.Classify("Cotacao_1234567_relatorio_de_produtos_confirmados_2026-11-27.pdf", "1234567");
        Assert.True(report.Signable);
        Assert.Equal(0, report.Rank);
        Assert.True(QuotationFolders.Classify("Relatório de produtos confirmados.pdf", null).Signable);
        Assert.Equal("Pedido de compras", QuotationFolders.Classify("R_SOL_COM_000123.pdf", null).Kind);
        Assert.Equal("Ata", QuotationFolders.Classify("ATA DE REGISTRO DE PRECOS.pdf", null).Kind);
        Assert.Equal("Banco de Preços", QuotationFolders.Classify("Banco de Preços - luvas.pdf", null).Kind);
        Assert.Equal("Diário Oficial", QuotationFolders.Classify("Diário Oficial 2026-11-20.pdf", null).Kind);
        Assert.False(QuotationFolders.Classify("Diário Oficial 2026-11-20.pdf", null).Signable);
        Assert.Equal("Outro documento", QuotationFolders.Classify("foto.png", null).Kind);
    }

    [Fact]
    public void PaymentDetailsAreReadFromAdditionalInformation()
    {
        var details = PaymentDetails.Parse("Dados bancarios: Banco do Brasil Ag: 1234-5 C/C: 67890-1 Favorecido: Empresa Teste Ltda, PIX: 11.222.333/0001-81");
        Assert.Equal(new[] { "Banco: Banco do Brasil (001)", "Agência: 1234-5", "Conta: 67890-1", "Favorecido: EMPRESA TESTE LTDA",
            "Pix: 11.222.333/0001-81" }, details.Lines);
        Assert.Equal(string.Join("\n", details.Lines), details.Block);
        Assert.Empty(PaymentDetails.Parse("Entrega no almoxarifado central. Pedido 123.").Lines);
        Assert.Empty(PaymentDetails.Parse(null).Block);
    }

    [Fact]
    public void PaymentBlockStaysBeforeTheFioraMarker()
    {
        var marker = "Fiora · " + new string('a', 32);
        var description = "Fornecedor: EMPRESA TESTE\nTotal: R$ 10,00\n\n" + marker;
        var first = PaymentDetails.Apply(description, "Banco: Banco do Brasil (001)");
        Assert.Equal("Fornecedor: EMPRESA TESTE\nTotal: R$ 10,00\n\n" + PaymentDetails.Start + "\nBanco: Banco do Brasil (001)\n" +
            PaymentDetails.End + "\n\n" + marker, first);
        var second = PaymentDetails.Apply(first, "Pix: teste@exemplo.com");
        Assert.DoesNotContain("Banco do Brasil", second);
        Assert.Contains(PaymentDetails.Start + "\nPix: teste@exemplo.com\n" + PaymentDetails.End, second);
        Assert.EndsWith(marker, second);
        Assert.Equal(description, PaymentDetails.Apply(second, ""));
        Assert.Throws<TrackingException>(() => PaymentDetails.Validate(PaymentDetails.Start));
        Assert.Throws<TrackingException>(() => PaymentDetails.Validate(new string('x', 601)));
    }

    [Fact]
    public void QuotationPageIsFoundByCnpjWithItsContinuation()
    {
        var analysis = new SupportingPdf().AnalyzeQuotation(Quotation(), "44555666000199", "EMPRESA BETA SA", "1234567");
        Assert.Equal(4, analysis.Pages);
        Assert.Equal("CNPJ", analysis.Match);
        Assert.Equal(new[] { 2, 3 }, analysis.Suggested);
        Assert.Equal("1234567", analysis.Quotation);
        Assert.True(analysis.QuotationMatches);
        Assert.Null(analysis.Warning);
        Assert.Equal(Beta, analysis.Details[1].Cnpj);
        Assert.Equal("900002", analysis.Details[1].Order);
        Assert.True(analysis.Details[3].Totals);
        var box = analysis.Details[2].Placement;
        Assert.Equal(3, box.Page);
        Assert.Equal(200, box.Width);
        Assert.True(box.Y > 50 + 2 * 20, "A assinatura fica abaixo do subtotal.");
        Assert.True(box.Y + box.Height <= box.PageHeight);
    }

    [Fact]
    public void QuotationPageFallsBackToTheSupplierName()
    {
        var reader = new SupportingPdf();
        var byName = reader.AnalyzeQuotation(Quotation(), null, "Fornecedor Alfa Comércio Ltda", null);
        Assert.Equal("Nome", byName.Match);
        Assert.Equal(new[] { 1 }, byName.Suggested);
        Assert.NotNull(byName.Warning);

        var missing = reader.AnalyzeQuotation(Quotation(), "99888777000166", null, "7654321");
        Assert.Equal("Nenhuma", missing.Match);
        Assert.Empty(missing.Suggested);
        Assert.False(missing.QuotationMatches);
        Assert.NotNull(missing.Warning);
    }

    [Fact]
    public void EntryReceiptIsCheckedAndSignedOnTheLastPage()
    {
        var pdf = Pdf(false,
            new[] { "COMPROVANTE DE ENTRADA DE PRODUTOS", "NR. DOC: 456789", "FORNECEDOR: 123 EMPRESA BETA SA CNPJ/CPF: " + Beta, "VL. TOTAL: 1.234,56" },
            new[] { "ITEM 2 SERINGA 10 ML 50 UN", "", "", "Responsavel Pela Entrada" });
        var analysis = new SupportingPdf().AnalyzeEntry(pdf, "0456789", "44555666000199");
        Assert.True(analysis.NumberMatches);
        Assert.True(analysis.CnpjMatches);
        Assert.Equal("456789", analysis.Number);
        Assert.Equal(Beta, analysis.Cnpj);
        Assert.Equal("EMPRESA BETA SA", analysis.Supplier);
        Assert.Equal("1.234,56", analysis.Total);
        Assert.Null(analysis.Warning);
        var box = Assert.IsType<SupportingBox>(analysis.Placement);
        Assert.Equal(2, box.Page);
        Assert.True(box.PageWidth > box.PageHeight, "Página em paisagem.");
        // A linha fica a 50 + 3 × 20 pt do topo: a área termina logo acima dela.
        Assert.InRange(box.Y + box.Height, 50 + 3 * 20 - 20, 50 + 3 * 20);

        var other = new SupportingPdf().AnalyzeEntry(pdf, "111", "11222333000181");
        Assert.False(other.NumberMatches);
        Assert.False(other.CnpjMatches);
        Assert.NotNull(other.Warning);
    }

    [Fact]
    public void EntryReceiptSuggestsTheEntryTheSolicitationsAndTheSoulMvUser()
    {
        EntryAnalysis Read(params string[] lines) => new SupportingPdf().AnalyzeEntry(Pdf(false, lines), "456789", "44555666000199");
        var full = Read("COMPROVANTE DE ENTRADA DE PRODUTOS", "COD. ENTRADA: 0778899   DATA ENTRADA: 21/12/2026", "NR. DOC: 456789",
            "SOLICITACAO DE COMPRA: 0900001", "SOLICITACAO DE COMPRA: 900002   ORDEM DE COMPRA: 555", "USUARIO: MARIA.TESTE   DATA: 21/12/2026");
        Assert.Equal("778899", full.EntryCode);
        Assert.Equal(["900001", "900002"], full.Solicitations);
        Assert.Equal("MARIA.TESTE", full.RegisteredBy);
        // Data não é código, e o que não está escrito fica em branco para a pessoa preencher.
        var bare = Read("COMPROVANTE DE ENTRADA DE PRODUTOS", "ENTRADA: 21/12/2026", "NR. DOC: 456789", "DATA SOLICITACAO: 20/12/2026");
        Assert.Null(bare.EntryCode);
        Assert.Empty(bare.Solicitations);
        Assert.Null(bare.RegisteredBy);
    }

    [Fact]
    public void ExtractedPagesKeepOrderAndAcceptTheSignatureRegion()
    {
        var reader = new SupportingPdf();
        var source = Quotation();
        var extracted = reader.Extract(source, new[] { 3, 2 });
        using (var doc = PdfDocument.Open(extracted))
        {
            Assert.Equal(2, doc.NumberOfPages);
            Assert.Contains(Beta, string.Join(" ", doc.GetPage(1).GetWords().Select(w => w.Text)));
            Assert.Contains("250,00", string.Join(" ", doc.GetPage(2).GetWords().Select(w => w.Text)));
        }
        var box = reader.AnalyzeQuotation(source, "44555666000199", null, null).Details[2].Placement with { Page = 2 };
        var region = SupportingPdf.Region(extracted, box);
        Assert.Equal("RECEBIMENTO", region.Id);
        Assert.Equal(2, region.Page);

        Assert.Equal(400, Assert.Throws<SupportingPdfException>(() => reader.Extract(source, new[] { 5 })).Status);
        Assert.Equal(400, Assert.Throws<SupportingPdfException>(() => reader.Extract(source, new[] { 1, 1 })).Status);
        Assert.Throws<SupportingPdfException>(() => SupportingPdf.Region(extracted, box with { Width = 20 }));
        Assert.Throws<SupportingPdfException>(() => SupportingPdf.Region(extracted, box with { X = box.PageWidth }));
        Assert.Throws<SupportingPdfException>(() => SupportingPdf.Region(extracted, box with { Page = 3 }));
    }
}
