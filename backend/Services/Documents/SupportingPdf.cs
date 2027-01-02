using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using Fiora.Models;
using Fiora.Services.Tracking;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Writer;

namespace Fiora.Services.Documents;

/// <summary>Área da assinatura em pontos, com origem no canto superior esquerdo da página visível.</summary>
public sealed record SupportingBox(
    [property: Required] int Page,
    [property: Required] double PageWidth,
    [property: Required] double PageHeight,
    [property: Required] double X,
    [property: Required] double Y,
    [property: Required] double Width,
    [property: Required] double Height);

public sealed record QuotationPage(
    [property: Required] int Page,
    string? Cnpj,
    string? Supplier,
    string? Order,
    [property: Required] bool Totals,
    [property: Required] SupportingBox Placement);

public sealed record QuotationAnalysis(
    [property: Required] int Pages,
    string? Quotation,
    [property: Required] bool QuotationMatches,
    [property: Required] int[] Suggested,
    [property: Required] string Match,
    [property: Required] QuotationPage[] Details,
    string? Warning);

public sealed record EntryAnalysis(
    [property: Required] int Pages,
    string? Number,
    string? Cnpj,
    string? Supplier,
    string? Total,
    [property: Required] bool NumberMatches,
    [property: Required] bool CnpjMatches,
    SupportingBox? Placement,
    string? Warning,
    /// <summary>Código da entrada, códigos das SCs e usuário do Soul MV, quando o comprovante os traz com rótulo.</summary>
    string? EntryCode,
    [property: Required] string[] Solicitations,
    string? RegisteredBy);

public sealed class SupportingPdfException(int status, string message) : Exception(message)
{
    public int Status { get; } = status;
}

/// <summary>
/// Leitura dos documentos de apoio da NF: relatório de produtos confirmados da cotação (uma página por fornecedor)
/// e comprovante de entrada do Soul MV (assinatura do recebimento na última página).
/// Nada é gravado: o serviço só lê o PDF recebido e devolve sugestões que a pessoa confere.
/// </summary>
public sealed class SupportingPdf
{
    public const int MaxBytes = 20 * 1024 * 1024, MaxPages = 300;
    public const double BoxWidth = 200, BoxHeight = 60;
    private static Regex Rx(string pattern) => new(pattern, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(250));
    private static readonly Regex CnpjText = Rx(@"(?<!\d)(\d{2})\.?(\d{3})\.?(\d{3})\s*/?\s*(\d{4})\s*-?\s*(\d{2})(?!\d)");
    private static readonly Regex SupplierCnpj = Rx(@"DADOS DO FORNECEDOR\s*CNPJ\s*:?\s*(\d{2}\.?\d{3}\.?\d{3}\s*/?\s*\d{4}\s*-?\s*\d{2})");
    private static readonly Regex SupplierName = Rx(@"CEP\s*:?\s*\d{5}-?\d{3}\s+(.{2,160}?)\s+DADOS DO FORNECEDOR");
    private static readonly Regex Order = Rx(@"COD\.?\s*ORDEM DE COMPRA\s*:?\s*(\d{3,10})");
    private static readonly Regex QuotationNumber = Rx(@"(?<![A-Z0-9])N\s*[°º.]?\s*(\d{7})(?!\d)");
    private static readonly Regex EntryNumber = Rx(@"(?:NR\.?\s*DOC|NUMERO)\s*:?\s*(\d{1,9})(?!\d)");
    private static readonly Regex EntryCnpj = Rx(@"CNPJ\s*/\s*CPF?\s*:?\s*(\d{2}\.?\d{3}\.?\d{3}\s*/?\s*\d{4}\s*-?\s*\d{2})");
    private static readonly Regex EntrySupplier = Rx(@"FORNECEDOR\s*:?\s*\d{1,9}\s+(.{2,160}?)\s+CNPJ");
    private static readonly Regex EntryTotal = Rx(@"VL\.?\s*TOTAL\s*:\s*([\d.]+,\d{2})");
    // Rótulos do comprovante. O número não pode ser parte de uma data ("ENTRADA: 21/12/2026").
    private static readonly Regex EntryCodeLabel = Rx(@"(?:(?:COD(?:IGO)?|CD|NR|NUM(?:ERO)?|N[°º]?)\.?\s*(?:D[AE]\s+)?ENTRADA|(?<!PELA\s)(?<!DE\s)ENTRADA\s*:)\s*:?\s*(\d{1,12})(?![\d/.,])");
    private static readonly Regex EntrySolicitation = Rx(@"(?:SOLICITACAO|SOLIC\.?|SOL\.)\s*(?:DE\s*)?(?:COMPRAS?\s*)?(?:(?:N[°º.]?|NR\.?|NUMERO|COD(?:IGO)?\.?)\s*)?[:#-]?\s*(\d{1,10})(?![\d/.,])");
    private static readonly Regex EntryUser = Rx(@"(?:USUARIO(?:\s+(?:DA|DE)\s+ENTRADA|\s+RESPONSAVEL)?|(?:REGISTRAD|LANCAD|DIGITAD|CADASTRAD)[OA]\s+POR)\s*:?\s*([A-Z][A-Z0-9._-]*(?:\s+[A-Z][A-Z.]*){0,7}?)(?=\s+[A-Z][A-Z./]*\s*:|\s+(?:DATA|DT|HORA|EMISSAO|EMITIDO|PAGINA|PAG|RESPONSAVEL|USUARIO|ENTRADA)\b|\s+\d|\s*$)");
    private static readonly HashSet<string> Generic = new(StringComparer.Ordinal)
    {
        "LTDA", "EPP", "ME", "EIRELI", "SA", "S/A", "S.A", "S.A.", "DE", "DA", "DO", "DOS", "DAS", "E", "EM", "COMERCIO", "COMERCIAL",
        "PRODUTOS", "PRODUTO", "DISTRIBUIDORA", "DISTRIBUICAO", "DISTRIBUIDOR", "HOSPITALARES", "HOSPITALAR", "MEDICOS", "MEDICO",
        "MEDICAMENTOS", "MATERIAIS", "MATERIAL", "IMPORTACAO", "EXPORTACAO", "INDUSTRIA", "SERVICOS", "FARMACEUTICA", "FARMACEUTICOS",
        "LABORATORIO", "CIA", "GRUPO", "BRASIL", "NACIONAL", "-", "&"
    };

    /// <summary>Tipo de sociedade, conectivo ou termo comum do ramo, que não identifica o fornecedor.</summary>
    internal static bool IsGeneric(string token) => Generic.Contains(token);

    /// <summary>CNPJ (só dígitos) e nome do fornecedor do bloco "Dados do fornecedor", no texto normalizado da página.</summary>
    internal static (string? Cnpj, string? Name) SupplierOf(string text) =>
        (Group(SupplierCnpj, text) is { } cnpj ? Digits(cnpj) : null, Group(SupplierName, text));

    /// <summary>Número da cotação no texto normalizado da página.</summary>
    internal static string? QuotationOf(string text) => Group(QuotationNumber, text);

    public static string Digits(string? value) => new((value ?? "").Where(char.IsAsciiDigit).ToArray());

    private sealed record PageText(int Number, double Width, double Height, string Text, IReadOnlyList<Word> Words);

    private static List<PageText> Read(byte[] pdf)
    {
        if (pdf.Length is 0 or > MaxBytes || !pdf.AsSpan().StartsWith("%PDF-"u8))
            throw new SupportingPdfException(400, "Envie um PDF de até 20 MiB.");
        try
        {
            using var doc = PdfDocument.Open(pdf);
            if (doc.NumberOfPages is < 1 or > MaxPages) throw new SupportingPdfException(400, "O PDF deve ter entre 1 e 300 páginas.");
            var pages = new List<PageText>();
            foreach (var page in doc.GetPages())
            {
                var words = page.GetWords().ToList();
                pages.Add(new(page.Number, page.Width, page.Height,
                    InvoiceRules.Normalize(string.Join(" ", words.Select(w => w.Text))), words));
            }
            return pages;
        }
        catch (SupportingPdfException) { throw; }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        { throw new SupportingPdfException(400, "Não foi possível ler o PDF. Confira se ele não está protegido ou corrompido."); }
    }

    private static string? Group(Regex regex, string text) => regex.Match(text) is { Success: true } m ? m.Groups[1].Value.Trim() : null;

    public static string FormatCnpj(string digits) => digits.Length == 14
        ? $"{digits[..2]}.{digits[2..5]}.{digits[5..8]}/{digits[8..12]}-{digits[12..]}" : digits;

    private static string[] Tokens(string? name) => InvoiceRules.Normalize(name ?? "")
        .Split(new[] { ' ', ',', '.', '/', '(', ')', '-' }, StringSplitOptions.RemoveEmptyEntries)
        .Where(t => t.Length >= 2).Distinct().ToArray();

    /// <summary>Fração dos termos distintivos do fornecedor da NF presentes no nome lido na página.</summary>
    public static double NameScore(string? expected, string? found)
    {
        var wanted = Tokens(expected);
        var distinct = wanted.Where(t => !Generic.Contains(t)).ToArray();
        if (distinct.Length > 0) wanted = distinct;
        if (wanted.Length == 0 || string.IsNullOrWhiteSpace(found)) return 0;
        var present = Tokens(found).ToHashSet(StringComparer.Ordinal);
        return wanted.Count(present.Contains) / (double)wanted.Length;
    }

    private static SupportingBox Box(PageText page, double centerX, double top)
    {
        var x = Math.Clamp(centerX - BoxWidth / 2, 8, Math.Max(8, page.Width - BoxWidth - 8));
        var y = Math.Clamp(top, 8, Math.Max(8, page.Height - BoxHeight - 8));
        return new(page.Number, page.Width, page.Height, Math.Round(x, 2), Math.Round(y, 2), BoxWidth, BoxHeight);
    }

    /// <summary>Abaixo do último "Subtotal" da página, centralizada. Sem espaço, rente ao rodapé.</summary>
    private static (SupportingBox Box, bool Tight) QuotationBox(PageText page)
    {
        var subtotal = page.Words.Where(w => InvoiceRules.Normalize(w.Text) == "SUBTOTAL").OrderBy(w => w.BoundingBox.Bottom).FirstOrDefault();
        var footer = page.Height - 28;
        if (subtotal == null) return (Box(page, page.Width / 2, footer - BoxHeight - 12), false);
        var top = page.Height - subtotal.BoundingBox.Bottom + 16;
        if (top + BoxHeight <= footer) return (Box(page, page.Width / 2, top), false);
        return (Box(page, page.Width / 2, footer - BoxHeight), true);
    }

    public QuotationAnalysis AnalyzeQuotation(byte[] pdf, string? cnpj, string? supplier, string? quotation)
    {
        var pages = Read(pdf);
        var expected = Digits(cnpj);
        if (quotation != null && !Regex.IsMatch(quotation, "^[0-9]{7}$")) quotation = null;
        var details = new List<QuotationPage>();
        var tight = new HashSet<int>();
        foreach (var page in pages)
        {
            var text = page.Text;
            var found = Group(SupplierCnpj, text);
            var name = Group(SupplierName, text);
            if (name != null && name.Length > 120) name = name[..120];
            var totals = text.Contains("TOTAL COTACAO", StringComparison.Ordinal) && found == null;
            var (box, isTight) = QuotationBox(page);
            if (isTight) tight.Add(page.Number);
            details.Add(new(page.Number, found == null ? null : FormatCnpj(Digits(found)), name, Group(Order, text), totals, box));
        }
        var numbers = pages.SelectMany(p => QuotationNumber.Matches(p.Text).Select(m => m.Groups[1].Value)).Distinct().ToList();
        var number = quotation != null && (numbers.Contains(quotation) ||
            pages.Any(p => Regex.IsMatch(p.Text, @"(?<!\d)" + quotation + @"(?!\d)"))) ? quotation : numbers.FirstOrDefault();

        int? start = null;
        var match = "Nenhuma";
        if (expected.Length == 14)
        {
            var hits = details.Where(d => d.Cnpj != null && Digits(d.Cnpj) == expected).Select(d => d.Page).ToArray();
            if (hits.Length == 0)
                // Layout diferente: aceite o CNPJ em qualquer posição, exceto o de faturamento do hospital.
                hits = pages.Where(p => CnpjText.Matches(p.Text).Any(m => string.Concat(m.Groups.Values.Skip(1).Select(g => g.Value)) == expected &&
                        !p.Text[Math.Max(0, m.Index - 30)..m.Index].Contains("FATURAMENTO", StringComparison.Ordinal)))
                    .Select(p => p.Number).ToArray();
            if (hits.Length > 0)
            {
                start = hits[0];
                match = "CNPJ";
            }
        }
        if (start == null && !string.IsNullOrWhiteSpace(supplier))
        {
            var scored = details.Where(d => d.Supplier != null).Select(d => (d.Page, Score: NameScore(supplier, d.Supplier)))
                .OrderByDescending(x => x.Score).ToList();
            if (scored.Count > 0 && scored[0].Score >= .6 && (scored.Count == 1 || scored[1].Score < scored[0].Score))
            {
                start = scored[0].Page;
                match = "Nome";
            }
        }
        var suggested = new List<int>();
        if (start != null)
        {
            suggested.Add(start.Value);
            // Páginas seguintes sem bloco de fornecedor continuam a relação de itens.
            foreach (var d in details.Where(d => d.Page > start))
            {
                if (d.Cnpj != null || d.Totals || pages[d.Page - 1].Text.Contains("DADOS DO FORNECEDOR", StringComparison.Ordinal)) break;
                suggested.Add(d.Page);
            }
        }
        string? warning = null;
        if (start == null)
            warning = details.Count(d => d.Cnpj != null) == 0
                ? "Não encontrei os blocos de fornecedor neste PDF. Escolha a página manualmente."
                : "Não encontrei o fornecedor da NF neste relatório. Confira o arquivo ou escolha a página manualmente.";
        else if (quotation != null && number != quotation)
            warning = "O número da cotação no PDF não confere com o da NF. Confira o arquivo.";
        else if (tight.Contains(suggested[^1]))
            warning = "Pouco espaço livre abaixo do subtotal. Confira o local da assinatura.";
        else if (match == "Nome")
            warning = "Fornecedor localizado pelo nome, sem o CNPJ. Confira a página.";
        return new(pages.Count, number, quotation == null || number == quotation, suggested.ToArray(), match, details.ToArray(), warning);
    }

    /// <summary>Linha "Responsável Pela Entrada": a assinatura fica logo acima, na última página que a contém.</summary>
    private static SupportingBox? EntryBox(PageText page)
    {
        var words = page.Words;
        for (var i = 0; i + 2 < words.Count; i++)
        {
            if (InvoiceRules.Normalize(words[i].Text) != "RESPONSAVEL" || InvoiceRules.Normalize(words[i + 1].Text) != "PELA" ||
                !InvoiceRules.Normalize(words[i + 2].Text).StartsWith("ENTRADA", StringComparison.Ordinal)) continue;
            var first = words[i].BoundingBox;
            var last = words[i + 2].BoundingBox;
            if (Math.Abs(first.Bottom - last.Bottom) > 3) continue;
            var center = (first.Left + last.Right) / 2;
            var top = page.Height - Math.Max(first.Top, last.Top) - 4 - BoxHeight;
            return Box(page, center, top);
        }
        return null;
    }

    public EntryAnalysis AnalyzeEntry(byte[] pdf, string? number, string? cnpj)
    {
        var pages = Read(pdf);
        var text = pages[0].Text;
        var found = EntryNumber.Matches(text).Select(m => m.Groups[1].Value.TrimStart('0')).Where(n => n.Length > 0).Distinct().ToArray();
        var expectedNumber = Digits(number).TrimStart('0');
        var foundCnpj = Group(EntryCnpj, text);
        var cnpjDigits = Digits(foundCnpj);
        var expectedCnpj = Digits(cnpj);
        SupportingBox? box = null;
        for (var i = pages.Count - 1; i >= 0 && box == null; i--) box = EntryBox(pages[i]);
        var numberMatches = expectedNumber.Length > 0 && found.Contains(expectedNumber);
        var cnpjMatches = expectedCnpj.Length == 14 && cnpjDigits == expectedCnpj;
        var shown = numberMatches ? expectedNumber : found.FirstOrDefault();
        string? warning = null;
        if (!numberMatches || !cnpjMatches)
            warning = shown == null && cnpjDigits.Length == 0
                ? "Não reconheci este PDF como comprovante de entrada do Soul MV."
                : "O comprovante não confere com a NF (número ou CNPJ). Confira o arquivo.";
        else if (box == null)
        {
            var last = pages[^1];
            box = Box(last, last.Width * .35, last.Height - BoxHeight - 40);
            warning = "Não encontrei a linha \"Responsável pela entrada\". Posicione a assinatura manualmente.";
        }
        var supplier = Group(EntrySupplier, text);
        var all = string.Join(" ", pages.Select(p => p.Text));
        var user = Group(EntryUser, all);
        return new(pages.Count, shown, cnpjDigits.Length == 14 ? FormatCnpj(cnpjDigits) : null,
            supplier is { Length: > 120 } ? supplier[..120] : supplier, Group(EntryTotal, text), numberMatches, cnpjMatches, box, warning,
            Group(EntryCodeLabel, all)?.TrimStart('0') is { Length: > 0 } code ? code : null,
            EntrySolicitation.Matches(all).Select(m => m.Groups[1].Value.TrimStart('0')).Where(n => n.Length > 0).Distinct().Take(10).ToArray(),
            user is { Length: > 120 } ? user[..120] : user);
    }

    /// <summary>Copia as páginas escolhidas, na ordem crescente, para um novo PDF.</summary>
    public byte[] Extract(byte[] pdf, int[] pages)
    {
        if (pdf.Length is 0 or > MaxBytes || !pdf.AsSpan().StartsWith("%PDF-"u8))
            throw new SupportingPdfException(400, "Envie um PDF de até 20 MiB.");
        if (pages is not { Length: > 0 and <= 50 } || pages.Distinct().Count() != pages.Length)
            throw new SupportingPdfException(400, "Escolha de 1 a 50 páginas, sem repetição.");
        try
        {
            using var doc = PdfDocument.Open(pdf);
            if (pages.Any(p => p < 1 || p > doc.NumberOfPages))
                throw new SupportingPdfException(400, "Página fora do documento.");
            var builder = new PdfDocumentBuilder();
            foreach (var page in pages.Order()) builder.AddPage(doc, page);
            var result = builder.Build();
            if (!result.AsSpan().StartsWith("%PDF-"u8) || result.AsSpan().IndexOf("%%EOF"u8) < 0)
                throw new SupportingPdfException(500, "Não foi possível separar as páginas.");
            return result;
        }
        catch (SupportingPdfException) { throw; }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        { throw new SupportingPdfException(400, "Não foi possível separar as páginas deste PDF."); }
    }

    /// <summary>Confere a área da assinatura no PDF que será enviado e devolve a região no formato do Autentique.</summary>
    public static StampRegion Region(byte[] pdf, SupportingBox box)
    {
        static SupportingPdfException Invalid() => new(400, "Confira a página e o local da assinatura.");
        if (!double.IsFinite(box.X) || !double.IsFinite(box.Y) || !double.IsFinite(box.Width) || !double.IsFinite(box.Height))
            throw Invalid();
        try
        {
            using var doc = PdfDocument.Open(pdf);
            if (box.Page < 1 || box.Page > doc.NumberOfPages) throw Invalid();
            var page = doc.GetPage(box.Page);
            if (Math.Abs(page.Width - box.PageWidth) > .5 || Math.Abs(page.Height - box.PageHeight) > .5 ||
                box.Width < 96 || box.Height < 36 || box.Width > 400 || box.Height > 160 || box.X < 0 || box.Y < 0 ||
                box.X + box.Width > page.Width + .01 || box.Y + box.Height > page.Height + .01) throw Invalid();
            var signature = new SigningBox(box.X, box.Y, box.Width, box.Height);
            return new("RECEBIMENTO", box.Page, page.Width, page.Height, page.Rotation.Value,
                "visible-page-pt-top-left-x-right-y-down", box.X, box.Y, box.Width, box.Height, signature);
        }
        catch (SupportingPdfException) { throw; }
        catch (Exception ex) when (ex is not OutOfMemoryException) { throw Invalid(); }
    }
}
