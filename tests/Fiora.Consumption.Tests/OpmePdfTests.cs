using System.Net.Http.Json;
using Fiora.Services.Documents;
using Fiora.Services.Opme;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;
using Xunit;

namespace Fiora.Consumption.Tests;

// Somente documentos sintéticos, gerados em memória. Nenhuma NF, boleto ou nome de paciente real entra nos testes.
public sealed class OpmePdfTests
{
    internal const string Cnpj = "11222333000181";
    private readonly OpmePdf reader = new(new SupportingPdf());

    internal static string Key(int number)
    {
        var prefix = "352612" + Cnpj + "55001" + number.ToString("D9") + "112345678";
        var sum = prefix.Reverse().Select((ch, i) => (ch - '0') * (i % 8 + 2)).Sum();
        return prefix + (11 - sum % 11) % 11 % 10;
    }

    internal static byte[] Pdf(params (double X, double Y, string Text)[] items)
    {
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        var page = builder.AddPage(PageSize.A4, true);
        foreach (var (x, y, text) in items) page.AddText(text, 7, new PdfPoint(x, y), font);
        return builder.Build();
    }

    // O bloco de informações quebra no meio das palavras, como nos DANFEs dos fornecedores.
    private static byte[] Danfe(int number, string[] notes, string due = "14/01/2027", string total = "1.464,84") => Pdf([
        (30, 800, "RECEBEMOS DE FORNECEDOR TESTE LTDA OS PRODUTOS E/OU SERVICOS CONSTANTES DA NOTA FISCAL"),
        (330, 730, string.Join(' ', Key(number).Chunk(4).Select(c => new string(c)))),
        (480, 660, "DATA DA EMISSAO"), (482, 650, "15/12/2026"),
        (30, 620, "FATURA"), (30, 610, "001"), (60, 610, due), (120, 610, total),
        (30, 590, "CALCULO DO IMPOSTO"),
        (470, 570, "VALOR TOTAL DA NOTA"), (500, 560, total),
        (30, 500, "PARAFUSO TESTE Lote: ABC12345 Ref: 1"),
        (30, 200, "INFORMACOES COMPLEMENTARES"), (400, 200, "RESERVADO AO FISCO"),
        .. notes.Select((line, i) => (30d, 190d - i * 8, line)), (400, 190, "TEXTO DO FISCO"),
    ]);

    [Fact]
    public void ReadsPatientSurgeryAndInstallmentFromTheSuppliersDanfe()
    {
        var note = reader.ReadInvoice("900123.pdf", Danfe(900123, ["Cod.Cli.:1 / PAC. PACIENTE DE TES", "TE UM, DT CIR. 05/12/2026, MED. DR EXEMP", "LO, AVISO: 123456, AT. 7654321, PG VIA BOLETO"]));
        Assert.Null(note.Warning);
        Assert.Equal((Key(900123), "900123", "1", Cnpj), (note.Key, note.Number, note.Series, note.Cnpj));
        Assert.Equal("FORNECEDOR TESTE LTDA", note.Supplier);
        Assert.Equal(("PACIENTE DE TESTE UM", new DateOnly(2026, 12, 5)), (note.Patient, note.Surgery));
        Assert.Equal(("123456", "7654321"), (note.Notice, note.Attendance));
        Assert.Equal((new DateOnly(2026, 12, 15), 1464.84m), (note.Issued, note.Total));
        Assert.Equal(new OpmePart(new(2027, 1, 14), 1464.84m), Assert.Single(note.Parts));
        Assert.Equal("ABC12345", Assert.Single(note.Lots));
        Assert.Null(note.Payment);
    }

    [Fact]
    public void MissingDataBecomesAWarningInsteadOfAGuess()
    {
        var note = reader.ReadInvoice("1.pdf", Danfe(900124, ["SEM DADOS DE CIRURGIA"]));
        Assert.Equal("900124", note.Number);
        Assert.Null(note.Patient);
        Assert.Contains("paciente", note.Warning);
        var other = reader.ReadInvoice("2.pdf", Pdf((30, 700, "Relatorio qualquer")));
        Assert.Null(other.Key);
        Assert.Contains("chave", other.Warning);
        Assert.Contains("imagem", reader.ReadInvoice("3.pdf", Pdf()).Warning);
        Assert.Throws<SupportingPdfException>(() => reader.ReadInvoice("4.pdf", "nada"u8.ToArray()));
    }

    /// <summary>Linha digitável com os três dígitos verificadores de campo corretos.</summary>
    internal static string Payable(DateOnly due, decimal amount)
    {
        static string Check(string digits)
        {
            var sum = digits.Reverse().Select((c, i) => (c - '0') * (i % 2 == 0 ? 2 : 1)).Sum(n => n / 10 + n % 10);
            return digits + (10 - sum % 10) % 10;
        }
        var (a, b, c) = (Check("237900000"), Check("0000000012"), Check("0000000034"));
        var factor = due.DayNumber - new DateOnly(2025, 2, 22).DayNumber + 1000;
        return $"{a[..5]}.{a[5..]} {b[..5]}.{b[5..]} {c[..5]}.{c[5..]} 1 {factor:D4}{(long)(amount * 100):D10}";
    }

    internal static byte[] Slip(string document, DateOnly due, decimal amount) => Pdf(
        (30, 800, "FORNECEDOR TESTE LTDA CNPJ: 11.222.333/0001-81"),
        (200, 760, Payable(due, amount)),
        (30, 700, "Data do Documento"), (120, 700, "No do Documento"),
        (30, 690, "15/12/2026"), (120, 690, document));

    [Fact]
    public void ReadsAmountAndDueDateFromThePayableLineOfAnyBank()
    {
        var slip = reader.ReadSlip("pv1-1.pdf", Slip("PV900500-1/1", new(2027, 1, 14), 1464.84m));
        Assert.Equal(("PV", "900500"), (slip.Origin, slip.Number));
        Assert.Equal((1464.84m, new DateOnly(2027, 1, 14)), (slip.Amount, slip.Due));
        Assert.Equal(new DateOnly(2026, 12, 15), slip.Issued);
        Assert.Contains(Cnpj, slip.Cnpjs);
        Assert.Null(slip.Warning);
        Assert.Contains("linha digitável", reader.ReadSlip("x.pdf", Pdf((30, 700, "Outro documento"))).Warning);
        // Dígito verificador errado: não é uma linha digitável.
        Assert.Null(OpmePdf.Payable("23790.00000 00000.000124 00000.000349 1 16910000003900"));
        Assert.Equal((39m, new DateOnly(2027, 1, 14)), OpmePdf.Payable(Payable(new(2027, 1, 14), 39m)));
    }

    private static OpmeLinkInvoice Note(int number, decimal amount, int day = 14) =>
        new(number.ToString(), Cnpj, new(2026, 12, 15), amount, [new(new(2027, 1, day), amount)]);
    private static OpmeLinkSlip Bill(string origin, int number, decimal amount, int day = 14) =>
        new(origin, number.ToString(), amount, new(2027, 1, day), new(2026, 12, 15), [Cnpj]);

    [Fact]
    public void LinksSlipsByCitedInvoiceThenByUniqueValueThenByOrder()
    {
        var notes = new[] { Note(901, 39), Note(902, 39), Note(903, 100), Note(904, 39), Note(905, 55) };
        // O último cita a nota 901, mas com outro valor. O 903 é nº de pedido e, apesar de igual, não é a nota 903.
        var slips = new[] { Bill("PV", 801, 39), Bill("NF", 902, 39), Bill("PV", 903, 39), Bill("PV", 802, 100), Bill("NF", 901, 12) };
        var links = OpmeSlips.Match(notes, slips);
        Assert.Equal([new(0, 0, OpmeSlips.Sequence), new(1, 1, OpmeSlips.Exact), new(3, 2, OpmeSlips.Unique), new(2, 3, OpmeSlips.Sequence)], links);
    }

    [Fact]
    public void DueDateAndSupplierKeepSlipsApart()
    {
        Assert.Empty(OpmeSlips.Match([Note(901, 39)], [Bill("PV", 1, 39, 20)]));
        Assert.Empty(OpmeSlips.Match([Note(901, 39)], [Bill("PV", 1, 39) with { Cnpjs = ["44555666000199"] }]));
        Assert.Empty(OpmeSlips.Match([Note(901, 39)], [Bill("PV", 1, 39) with { Amount = null }]));
        // Boleto a mais: um fica de fora em vez de ir para uma nota qualquer.
        Assert.Single(OpmeSlips.Match([Note(901, 39)], [Bill("PV", 1, 39), Bill("PV", 2, 39)]));
    }

    // Mesma disposição do "Documento de Saída por Setor" do Soul MV: a Observação ocupa várias linhas.
    private static byte[] ExitReport(params string[] notes) => Pdf([
        (15, 820, "HOSPITAL DE TESTE"), (15, 811, "SOULMV - Sistema Controle de Estoque"), (15, 802, "Documento de Saida por Setor"),
        (20, 770, "Codigo : 900001"), (20, 740, "Documento :"), (15, 712, "Cod. Paciente Integra:"),
        (21.66, 700, "Observacao:"), .. notes.Select((line, i) => (72d, 700 - i * 9.2, line)),
        (15, 664, "Aviso Cirurgia:"), (110, 664, "Sala:"), (15, 652, "Usuario Recebimento:"), (300, 652, "CPF:"),
        (11, 637, "Produto"), (142, 637, "Lote"), (200, 637, "Validade"),
        (11, 610, "99777 PLACA NF 24999"), (142, 610, "ABC12345"), (420, 610, "187,40"),
    ]);

    [Fact]
    public void ExitReportMatchesOnlyByTheInvoiceNumberInTheNotes()
    {
        var query = new OpmeReportQuery("saida", "24680", Cnpj, "Paciente de Teste Um", "123456", "7654321", ["ABC12345"]);
        OpmeReport Read(params string[] notes) => reader.ReadReport("saida.pdf", ExitReport(notes), query);

        var right = Read("NF 24680", "MATERIAL DE OPME UTILIZADO PELO PACIENTE: PACIENTE DE TESTE UM", "ATEND: 7654321", "DATA DA CIR: 01/10/2026");
        Assert.Equal(("saida", true, "24680", null), (right.Kind, right.Matches, right.Number, right.Warning));
        Assert.Equal(["NF nas observações", "Nome do paciente", "Atendimento", "Lote do produto"], right.Evidence);

        // Mesmo paciente, atendimento e lote, mas de outra nota: é outro procedimento.
        var other = Read("NF 24700", "PACIENTE: PACIENTE DE TESTE UM", "ATEND: 7654321");
        Assert.Equal((false, "24700"), (other.Matches, other.Number));
        Assert.Contains("citam a NF 24700", other.Warning);
        var none = Read("PACIENTE: PACIENTE DE TESTE UM", "ATEND: 7654321");
        Assert.Equal((false, null), (none.Matches, none.Number));
        Assert.Contains("não citam", none.Warning);
    }

    [Theory]
    [InlineData("NF 24680", true)]
    [InlineData("NF24680", true)]
    [InlineData("NF: 24.680 PACIENTE: TESTE", true)]
    [InlineData("NF-e Nº 024680", true)]
    [InlineData("NF 24679, 24680 E 24681", true)]
    [InlineData("REF. NF 24680 - 01/10/2026", true)]
    [InlineData("24680", false)]
    [InlineData("PEDIDO 24680", false)]
    [InlineData("NF 246800", false)]
    [InlineData("NF 4680", false)]
    [InlineData("CONF 24680", false)]
    [InlineData("NF 1 - 24680", false)]
    public void InvoiceNumberInTheNotesNeedsThePrefixAndTheWholeNumber(string notes, bool matches) =>
        Assert.Equal(matches, reader.ReadReport("saida.pdf", ExitReport(notes), new("saida", "24680", null, null, null, null, null)).Matches);

    [Fact]
    public void NumbersOutsideTheNotesAndEntryReportsDoNotMatchAnExit()
    {
        // O produto cita "NF 24999" e tem o código 99777, fora da Observação.
        Assert.False(reader.ReadReport("s.pdf", ExitReport("SEM NOTA"), new("saida", "24999", null, null, null, null, null)).Matches);
        Assert.False(reader.ReadReport("s.pdf", ExitReport("NF 24680"), new("saida", null, null, null, null, null, null)).Matches);
        var entry = reader.ReadReport("e.pdf", Pdf((30, 800, "ENTRADA DE PRODUTOS"), (30, 780, "Observacao: NF 24680")), new("saida", "24680", null, null, null, null, null));
        Assert.Equal(("entrada", false), (entry.Kind, entry.Matches));
        Assert.Contains("entrada", entry.Warning);
    }
}

/// <summary>As rotas do OPME pela API inteira, como o navegador as chama.</summary>
public sealed class OpmeApiTests
{
    [Fact]
    public async Task ReadsLinksAndRecordsThroughTheApi()
    {
        using var app = new ApiTestApp();
        var user = await ApiTestApp.UserAsync(app, "opme");
        await ApiTestApp.FeaturesAsync(app, user.Id, Fiora.Domain.Entities.Feature.InvoicesView, Fiora.Domain.Entities.Feature.InvoicesEdit);
        using var client = await ApiTestApp.SignInAsync(app, "opme");
        static ByteArrayContent File(byte[] data) => new(data) { Headers = { ContentType = new("application/pdf") } };
        var form = new MultipartFormDataContent
        {
            { File(OpmePdfTests.Slip("PV900500-1/1", new(2027, 1, 14), 39m)), "Pdfs", "pv900500-1.pdf" },
            { File("quebrado"u8.ToArray()), "Pdfs", "quebrado.pdf" },
        };
        var response = await client.PostAsync("/api/opme/boletos", form);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        var slips = await response.Content.ReadFromJsonAsync<OpmeSlip[]>();
        Assert.Equal((39m, null), (slips![0].Amount, slips[0].Warning));
        Assert.NotNull(slips[1].Warning);

        var links = await client.PostAsJsonAsync("/api/opme/vinculos", new OpmeLinkInput(
            [new("900123", OpmePdfTests.Cnpj, new(2026, 12, 15), 39m, [])], [new("PV", "900500", 39m, new(2027, 1, 14), new(2026, 12, 15), [OpmePdfTests.Cnpj])]));
        Assert.Equal(new OpmeSlipLink(0, 0, OpmeSlips.Unique), Assert.Single((await links.Content.ReadFromJsonAsync<OpmeSlipLink[]>())!));

        var report = await client.PostAsync("/api/opme/relatorios", new MultipartFormDataContent
        {
            { File(OpmePdfTests.Pdf((30, 800, "SAIDA DE PRODUTOS"), (30, 780, "Observacao: NF 900123"))), "Pdfs", "saida.pdf" },
            { new StringContent("""{"kind":"saida","number":"900123"}"""), "Metadata" },
        });
        Assert.True(Assert.Single((await report.Content.ReadFromJsonAsync<OpmeReport[]>())!).Matches);
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/opme/registro", new { key = new string('1', 44) })).StatusCode);
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, (await client.GetAsync("/api/opme/processos?ano=1")).StatusCode);
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/opme/reenvio", new { key = new string('1', 44), documentId = "doc" })).StatusCode);
        await ApiTestApp.UserAsync(app, "leitura");
        using var reader = await ApiTestApp.SignInAsync(app, "leitura");
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, (await reader.PostAsJsonAsync("/api/opme/reenvio", new { key = new string('1', 44) })).StatusCode);
    }
}
