using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Fiora.Models;
using Fiora.Services.Documents;
using Fiora.Services.Implementatios;
using Fiora.Services.Interfaces;
using Fiora.Services.Tracking;
using UglyToad.PdfPig;

namespace Fiora.Services.Opme;

public sealed record OpmePart(DateOnly? Due, decimal? Amount);

/// <summary>Dados lidos do DANFE original. O que não foi encontrado fica nulo e a pessoa completa na tela.</summary>
public sealed record OpmeInvoice(
    [property: Required] string File,
    string? Key,
    string? Number,
    string? Series,
    string? Supplier,
    string? Cnpj,
    DateOnly? Issued,
    decimal? Total,
    [property: Required] OpmePart[] Parts,
    string? Patient,
    DateOnly? Surgery,
    string? Notice,
    string? Attendance,
    [property: Required] string[] Lots,
    string? Payment,
    [property: Required] int Pages,
    string? Warning);

/// <summary>Boleto. <c>Origin</c> é o prefixo do nº do documento: "NF" traz a nota; "PV" traz só o pedido de venda.</summary>
public sealed record OpmeSlip(
    [property: Required] string File,
    string? Document,
    string? Origin,
    string? Number,
    decimal? Amount,
    DateOnly? Due,
    DateOnly? Issued,
    [property: Required] string[] Cnpjs,
    string? Beneficiary,
    [property: Required] int Pages,
    string? Warning);

/// <summary>Relatório do Soul MV comparado com a nota e o paciente do processo.</summary>
public sealed record OpmeReport(
    [property: Required] string File,
    [property: Required] string Kind,
    [property: Required] int Pages,
    [property: Required] bool Matches,
    [property: Required] string[] Evidence,
    string? Number,
    string? Supplier,
    string? Total,
    SupportingBox? Placement,
    string? Warning);

public sealed record OpmeReportQuery(string? Kind, string? Number, string? Cnpj, string? Patient, string? Notice, string? Attendance, string[]? Lots);

/// <summary>
/// Leitura dos documentos do OPME: DANFE enviado pelo fornecedor, boleto e relatórios de entrada e saída do Soul MV.
/// Só lê o PDF recebido e devolve sugestões. Nada é gravado e nenhum texto livre volta para a tela.
/// </summary>
public sealed class OpmePdf(SupportingPdf supporting)
{
    public const string Entry = "entrada", Exit = "saida";
    private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");
    private static Regex Rx(string pattern) => new(pattern, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(250));

    private static readonly Regex KeyText = Rx(@"(?<!\d)\d(?:[ .]{0,2}\d){43}(?![ .]?\d)");
    private static readonly Regex Issuer = Rx(@"RECEBEMOS\s+DE\s+(.{3,120}?)\s+OS\s+PRODUTOS");
    private static readonly Regex Installment = Rx(@"(\d{2}/\d{2}/\d{4})\s+(?:R\$\s*)?(\d{1,3}(?:\.?\d{3})*,\d{2})(?!\d)");
    private static readonly Regex Money = Rx(@"(?<![\d.,])\d{1,3}(?:\.?\d{3})*,\d{2}(?!\d)");
    private static readonly Regex Date = Rx(@"(?<!\d)\d{2}/\d{2}/\d{4}(?!\d)");
    private static readonly Regex PatientName = Rx(@"\bPAC(?:IENTE)?\b\s*[.:]*\s*([A-Z][A-Z .'-]{2,99}?)\s*(?=[,;/:(]|\bDT\b|\bDATA\b|\bMED\b|\bAVISO\b|\bHOSP\b|$)");
    private static readonly Regex SurgeryDate = Rx(@"\b(?:DT|DATA)\b\s*[.:]*\s*(?:D[AEO]\s+)?(?:CIR(?:URGIA)?|PROC(?:EDIMENTO)?)\b\s*[.:]*\s*(\d{1,2})\s*/\s*(\d{1,2})\s*/\s*(\d{4}|\d{2})(?!\d)");
    private static readonly Regex NoticeNumber = Rx(@"\bAVISO\b\s*(?:D[AE]\s+CIRURGIA)?\s*[.:]*\s*(\d{3,12})(?!\d)");
    private static readonly Regex AttendanceNumber = Rx(@"\bAT(?:END(?:IMENTO)?)?\b\s*[.:]*\s*(\d{4,12})(?!\d)");
    private static readonly Regex Lot = Rx(@"\bLOTE\b\s*:?\s*([A-Z0-9][A-Z0-9./-]{3,24})(?![A-Z0-9])");
    private static readonly Regex SlipLine = Rx(@"(?<!\d)(\d{5})\.?(\d{5})\s+(\d{5})\.?(\d{6})\s+(\d{5})\.?(\d{6})\s+(\d)\s+(\d{4})(\d{10})(?!\d)");
    private static readonly Regex SlipDocument = Rx(@"(?<![A-Z0-9])(NF-?E?|PV|PED(?:IDO)?)\s*0*(\d{1,9})((?:\s*[-/]\s*\d{1,3}){0,2})(?![A-Z0-9])");
    private static readonly Regex CnpjText = Rx(@"(?<![\d.])\d{2}\.?\d{3}\.?\d{3}/?\d{4}-?\d{2}(?!\d)");
    private static readonly Regex ExitTitle = Rx(@"\bSAIDAS?\b|\bBAIXAS?\b|\bDISPENSACAO\b|\bREQUISICAO\b|\bSOLICITACAO DE PRODUTOS?\b|\bMOVIMENTACAO\b|\bTRANSFERENCIA\b");
    // O campo Observação do relatório de saída vai até os dados de recebimento e a tabela de produtos.
    private static readonly Regex Observation = Rx(@"\bOBSERVAC(?:AO|OES)\b\s*:?(.{0,2000}?)(?=\bUSUARIO\s+RECEBIMENTO\b|\bPRODUTO\s+LOTE\b|$)");
    // "NF 24680", "NF: 24.680", "NF-e nº 024680" ou "NF 24680, 24681". O número solto, sem "NF", não vale.
    private static readonly Regex CitedNote = Rx(@"(?<![A-Z0-9])NFS?(?:-?E)?[\s.:#-]{0,4}(?:N[Oº°]?(?![A-Z])[\s.:º°]{0,3})?((?:\d{1,3}(?:\.\d{3})+|\d{1,9})(?![\d])(?:\s*(?:[,;/]|\bE\b)\s*\d{4,9}(?![\d/]))*)(?![A-Z0-9])");
    private static readonly Regex EntryTitle = Rx(@"\bENTRADA DE PRODUTOS?\b|\bCOMPROVANTE DE ENTRADA\b|\bRESPONSAVEL PELA ENTRADA\b|\bDOCUMENTO DE ENTRADA\b");

    /// <summary>Linha visual da página. Cada caractere guarda a própria posição, para achar o valor abaixo de um rótulo.</summary>
    private sealed record Line(string Text, string Plain, double[] X, double Y);

    private static List<Line> Lines(UglyToad.PdfPig.Content.Page page, double left = double.MinValue, double right = double.MaxValue, double top = double.MaxValue)
    {
        var rows = new List<(double Y, List<UglyToad.PdfPig.Content.Letter> Letters)>();
        foreach (var letter in page.Letters)
        {
            var (x, y) = (letter.StartBaseLine.X, letter.StartBaseLine.Y);
            if (x < left || x >= right || y >= top || letter.Value.Length == 0) continue;
            var row = rows.FindIndex(r => Math.Abs(r.Y - y) < 1.6);
            if (row < 0) rows.Add((y, [letter]));
            else rows[row].Letters.Add(letter);
        }
        return rows.OrderByDescending(r => r.Y).Select(r =>
        {
            var (text, plain, xs) = (new StringBuilder(), new StringBuilder(), new List<double>());
            double? end = null;
            void Add(string value, double x)
            {
                foreach (var c in value.Normalize(NormalizationForm.FormC))
                {
                    var bare = InvoiceRules.Normalize(c.ToString());
                    text.Append(char.IsControl(c) || c == '\u00a0' ? ' ' : c);
                    // Um caractere por posição: o texto sem acentos continua alinhado ao original.
                    plain.Append(bare.Length == 1 && !char.IsControl(bare[0]) && bare[0] != '\u00a0' ? bare[0] : ' ');
                    xs.Add(x);
                }
            }
            foreach (var letter in r.Letters.OrderBy(l => l.StartBaseLine.X))
            {
                var x = letter.StartBaseLine.X;
                var size = Math.Max(3, letter.PointSize > 0 ? letter.PointSize : letter.FontSize);
                // Colunas vizinhas não têm espaço no arquivo; só a distância as separa.
                if (end is { } last && x - last > size * .22 && text.Length > 0 && text[^1] != ' ') Add(x - last > size * 1.5 ? "  " : " ", last);
                Add(letter.Value, x);
                end = letter.EndBaseLine.X;
            }
            return new Line(text.ToString(), plain.ToString(), xs.ToArray(), r.Y);
        }).ToList();
    }

    private static T Open<T>(byte[] pdf, Func<PdfDocument, T> read)
    {
        if (pdf.Length is 0 or > SupportingPdf.MaxBytes || !pdf.AsSpan().StartsWith("%PDF-"u8))
            throw new SupportingPdfException(400, "Envie um PDF de até 20 MiB.");
        try
        {
            using var doc = PdfDocument.Open(pdf);
            if (doc.NumberOfPages is < 1 or > SupportingPdf.MaxPages) throw new SupportingPdfException(400, "O PDF deve ter entre 1 e 300 páginas.");
            return read(doc);
        }
        catch (SupportingPdfException) { throw; }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        { throw new SupportingPdfException(400, "Não foi possível ler o PDF. Confira se ele não está protegido ou corrompido."); }
    }

    private static decimal? Amount(string? value) =>
        decimal.TryParse(value, NumberStyles.Number, Br, out var amount) && amount is > 0 and < 1000000000m ? amount : null;

    private static DateOnly? Day(string? value) =>
        DateOnly.TryParseExact(value, "dd/MM/yyyy", Br, DateTimeStyles.None, out var day) ? day : null;

    /// <summary>Valor mais próximo logo abaixo do rótulo, como nos quadros do DANFE e do boleto.</summary>
    private static string? Below(List<Line> lines, Regex label, Regex value, double reach = 26)
    {
        foreach (var line in lines)
        {
            if (label.Match(line.Plain) is not { Success: true } found) continue;
            var x = line.X[found.Index];
            var best = lines.Where(l => l.Y < line.Y - 1 && l.Y > line.Y - reach)
                .SelectMany(l => value.Matches(l.Plain).Select(m => (m.Value, Near: Math.Abs(l.X[m.Index] - x), Down: line.Y - l.Y)))
                .Where(c => c.Near < 95).OrderBy(c => Math.Round(c.Down / 4)).ThenBy(c => c.Near).FirstOrDefault();
            if (best.Value != null) return best.Value;
        }
        return null;
    }

    private static readonly Regex TotalLabel = Rx(@"VALOR\s+TOTAL\s+DA\s+NOTA"), IssuedLabel = Rx(@"DATA\s+D[AE]\s+EMISSAO"),
        DocumentDate = Rx(@"DATA\s+DO\s+DOCUMENTO"), Notes = Rx(@"INFORMACOES\s+COMPLEMENTARES"), Reserved = Rx(@"RESERVADO\s+AO\s+FISCO");

    /// <summary>
    /// Informações complementares. O DANFE quebra a linha no meio das palavras: as linhas se juntam sem espaço, porque o
    /// espaço verdadeiro já está no arquivo.
    /// </summary>
    private static (string Text, string Plain) Complement(PdfDocument doc)
    {
        foreach (var page in doc.GetPages())
        {
            var all = Lines(page);
            if (all.LastOrDefault(l => Notes.IsMatch(l.Plain)) is not { } heading) continue;
            var limit = all.Where(l => Math.Abs(l.Y - heading.Y) < 12).Select(l => (l, m: Reserved.Match(l.Plain)))
                .Where(c => c.m.Success).Select(c => c.l.X[c.m.Index] - 2).DefaultIfEmpty(double.MaxValue).Min();
            var block = Lines(page, right: limit, top: heading.Y - 1);
            if (block.Count == 0) continue;
            return (string.Concat(block.Select(l => l.Text)), string.Concat(block.Select(l => l.Plain)));
        }
        return ("", "");
    }

    public OpmeInvoice ReadInvoice(string file, byte[] pdf) => Open(pdf, doc =>
    {
        var pages = doc.GetPages().Select(p => Lines(p)).ToList();
        var lines = pages.SelectMany(p => p).ToList();
        var keys = lines.SelectMany(l => KeyText.Matches(l.Plain).Select(m => SupportingPdf.Digits(m.Value))).Distinct().Where(Valid).ToArray();
        var key = keys.Length == 1 ? keys[0] : null;
        var issuer = lines.Select(l => (l, m: Issuer.Match(l.Plain))).FirstOrDefault(c => c.m.Success);
        var supplier = issuer.m is { Success: true } g ? issuer.l.Text.Substring(g.Groups[1].Index, g.Groups[1].Length).Trim() : null;
        var (text, plain) = Complement(doc);
        var name = PatientName.Match(plain);
        var patient = name.Success ? Regex.Replace(text.Substring(name.Groups[1].Index, name.Groups[1].Length), @"\s+", " ").Trim(' ', '.', '-').ToUpperInvariant() : null;
        var parts = Installments(pages[0]);
        var total = Amount(pages.Select(p => Below(p, TotalLabel, Money)).FirstOrDefault(v => v != null))
            ?? (parts.Length > 0 && parts.All(p => p.Amount != null) ? parts.Sum(p => p.Amount) : null);
        var warning = lines.Count == 0 ? "Este PDF é uma imagem, sem texto para ler. Informe a chave e o paciente."
            : key == null ? "Não encontrei a chave de acesso neste PDF. Confira se ele é uma NF-e."
            : patient == null || Surgery(plain) == null ? "Não encontrei o paciente ou a data da cirurgia nas informações complementares." : null;
        return new OpmeInvoice(file, key, key == null ? null : int.Parse(key[25..34]).ToString(), key == null ? null : int.Parse(key[22..25]).ToString(),
            supplier, key?[6..20], Day(Below(pages[0], IssuedLabel, Date)), total, parts, patient is { Length: >= 3 } ? patient : null, Surgery(plain),
            Group(NoticeNumber, plain), Group(AttendanceNumber, plain),
            lines.SelectMany(l => Lot.Matches(l.Plain).Select(m => m.Groups[1].Value.TrimEnd('.', '-', '/'))).Where(l => l.Any(char.IsAsciiDigit))
                .Distinct().Take(40).ToArray(),
            PaymentDetails.Parse(text) is { Lines.Length: > 1 } details ? details.Block : null, doc.NumberOfPages, warning);
    });

    /// <summary>Texto das informações complementares da nota, onde vêm a cotação e os dados de pagamento.</summary>
    public string ReadInformation(byte[] pdf) => Open(pdf, doc => Complement(doc).Text);

    private static bool Valid(string key)
    {
        try { PortalDanfeService.ValidateKey(key); return true; }
        catch (CaptureException) { return false; }
    }

    private static DateOnly? Surgery(string plain)
    {
        if (SurgeryDate.Match(plain) is not { Success: true } m) return null;
        var year = int.Parse(m.Groups[3].Value);
        try { return new DateOnly(year < 100 ? 2000 + year : year, int.Parse(m.Groups[2].Value), int.Parse(m.Groups[1].Value)); }
        catch (ArgumentOutOfRangeException) { return null; }
    }

    // As duplicatas ficam entre o quadro "FATURA" e o quadro de impostos ou totais.
    private static OpmePart[] Installments(List<Line> page)
    {
        var start = page.FindIndex(l => Regex.IsMatch(l.Plain, @"^\s*(?:FATURA|DUPLICATAS?)\b"));
        if (start < 0) return [];
        var end = page.FindIndex(start + 1, l => Regex.IsMatch(l.Plain, @"CALCULO DO IMPOSTO|TOTAL DOS PRODUTOS|BASE DE CALCULO"));
        return page.Skip(start).Take((end < 0 ? Math.Min(page.Count, start + 12) : end) - start)
            .SelectMany(l => Installment.Matches(l.Plain).Select(m => new OpmePart(Day(m.Groups[1].Value), Amount(m.Groups[2].Value)))).Take(24).ToArray();
    }

    private static string? Group(Regex regex, string text) => regex.Match(text) is { Success: true } m ? m.Groups[1].Value : null;

    private static int Mod10(string digits)
    {
        var sum = 0;
        for (var i = 0; i < digits.Length; i++)
        {
            var n = (digits[digits.Length - 1 - i] - '0') * (i % 2 == 0 ? 2 : 1);
            sum += n / 10 + n % 10;
        }
        return (10 - sum % 10) % 10;
    }

    /// <summary>Vencimento e valor da linha digitável, iguais em qualquer banco. O fator de vencimento reiniciou em 22/02/2025.</summary>
    public static (decimal? Amount, DateOnly? Due)? Payable(string text)
    {
        foreach (Match m in SlipLine.Matches(text))
        {
            string Part(int a, int b) => m.Groups[a].Value + m.Groups[b].Value;
            if (new[] { Part(1, 2), Part(3, 4), Part(5, 6) }.Any(p => Mod10(p[..^1]) != p[^1] - '0')) continue;
            var factor = int.Parse(m.Groups[8].Value);
            return (long.Parse(m.Groups[9].Value) is > 0 and var cents ? cents / 100m : null,
                factor < 1000 ? null : new DateOnly(2025, 2, 22).AddDays(factor - 1000));
        }
        return null;
    }

    public OpmeSlip ReadSlip(string file, byte[] pdf) => Open(pdf, doc =>
    {
        var lines = doc.GetPages().SelectMany(p => Lines(p)).ToList();
        var plain = string.Join("\n", lines.Select(l => l.Plain));
        var payable = Payable(plain);
        var document = SlipDocument.Match(plain);
        var origin = !document.Success ? null : document.Groups[1].Value.StartsWith("NF", StringComparison.Ordinal) ? "NF" : "PV";
        var cnpjs = CnpjText.Matches(plain).Select(m => SupportingPdf.Digits(m.Value)).Where(c => c.Length == 14).Distinct().Take(6).ToArray();
        var owner = lines.Select(l => (l, i: l.Plain.IndexOf("CNPJ", StringComparison.Ordinal))).FirstOrDefault(c => c.i > 3);
        var beneficiary = owner.l == null ? null : owner.l.Text[..owner.i].Trim(' ', ':', '-');
        return new OpmeSlip(file, document.Success ? Regex.Replace(document.Value, @"\s+", "") : null, origin, document.Success ? document.Groups[2].Value : null,
            payable?.Amount, payable?.Due, Day(Below(lines, DocumentDate, Date)), cnpjs, beneficiary is { Length: > 2 } ? beneficiary[..Math.Min(120, beneficiary.Length)] : null,
            doc.NumberOfPages, payable == null ? "Não encontrei a linha digitável. Confira se o arquivo é um boleto." : null);
    });

    /// <summary>
    /// Compara um relatório do Soul MV com o processo. A entrada confere por número da NF e CNPJ. A saída só confere quando as
    /// Observações citam "NF" e o número da nota: o mesmo paciente pode ter notas de mais de um procedimento. Paciente, aviso,
    /// atendimento e lote aparecem como apoio, para quem escolhe o arquivo à mão.
    /// </summary>
    public OpmeReport ReadReport(string file, byte[] pdf, OpmeReportQuery query)
    {
        var (plain, pages) = Open(pdf, doc => (string.Join("\n", doc.GetPages().SelectMany(p => Lines(p)).Select(l => l.Plain)), doc.NumberOfPages));
        var flat = Regex.Replace(plain, @"\s+", " ");
        var kind = EntryTitle.IsMatch(flat) ? Entry : ExitTitle.IsMatch(flat) ? Exit : "outro";
        if (query.Kind == Entry)
        {
            var entry = supporting.AnalyzeEntry(pdf, query.Number, query.Cnpj);
            var found = new[] { entry.NumberMatches ? "Número da NF" : null, entry.CnpjMatches ? "CNPJ do fornecedor" : null }.OfType<string>().ToArray();
            return new(file, found.Length == 2 ? Entry : kind, pages, found.Length == 2, found, entry.Number, entry.Supplier, entry.Total, entry.Placement, entry.Warning);
        }
        bool Has(string? number, int length) => SupportingPdf.Digits(number).TrimStart('0') is { } n && n.Length >= length && Regex.IsMatch(flat, @"(?<![A-Z0-9])0*" + n + @"(?![A-Z0-9])");
        var patient = Regex.Replace(InvoiceRules.Normalize(query.Patient ?? ""), @"[^A-Z]+", " ").Trim();
        var cited = Observation.Matches(flat).SelectMany(o => CitedNote.Matches(o.Groups[1].Value)).SelectMany(m => Regex.Split(m.Groups[1].Value, @"[^\d.]+"))
            .Select(n => SupportingPdf.Digits(n).TrimStart('0')).Where(n => n.Length > 0).Distinct().Take(6).ToArray();
        var number = SupportingPdf.Digits(query.Number).TrimStart('0');
        var noted = number.Length > 0 && cited.Contains(number);
        var evidence = new[]
        {
            noted ? "NF nas observações" : null,
            patient.Contains(' ') && (" " + Regex.Replace(flat, @"[^A-Z]+", " ") + " ").Contains(" " + patient + " ", StringComparison.Ordinal) ? "Nome do paciente" : null,
            Has(query.Notice, 4) ? "Aviso de cirurgia" : null, Has(query.Attendance, 5) ? "Atendimento" : null,
            (query.Lots ?? []).Take(40).Any(l => l is { Length: >= 4 and <= 25 } && Regex.IsMatch(flat, @"(?<![A-Z0-9])" + Regex.Escape(InvoiceRules.Normalize(l)) + @"(?![A-Z0-9])")) ? "Lote do produto" : null,
        }.OfType<string>().ToArray();
        return new(file, kind, pages, kind == Exit && noted, evidence, noted ? number : cited.Length > 0 ? string.Join(", ", cited) : null, null, null, null,
            flat.Trim().Length == 0 ? "Este PDF é uma imagem, sem texto para ler." : kind == Entry ? "Este relatório é de entrada, não de saída."
            : kind != Exit || noted ? null : cited.Length > 0 ? "As observações citam a NF " + string.Join(", ", cited) + "." : "As observações não citam o número da NF.");
    }
}
