using System.Globalization;
using System.Text.RegularExpressions;
using Fiora.Services.Tracking;
using UglyToad.PdfPig;

namespace Fiora.Services.Documents;

public sealed record SolicitationItem(int Position, string Code, string Description, string Unit, decimal Quantity);

/// <summary>Uma solicitação lida do PDF. Um arquivo pode trazer mais de uma, cada uma com o seu número.</summary>
public sealed record SolicitationRead(string Number, string? Quotation, DateOnly? IssuedOn, string? Requester, int Pages,
    SolicitationItem[] Items, string? Warning);

/// <summary>
/// Lê o relatório de solicitação de compra do Soul MV (R_SOL_COM). O layout não é fixo no código: o leitor remonta as
/// linhas do PDF pela posição das palavras e reconhece como item a linha que começa pelo código do produto e termina
/// pela unidade e pela quantidade (com valores opcionais depois). Cabeçalho, número e data vêm por rótulos tolerantes.
/// Nada é inventado: sem número ou sem itens, o arquivo não vira solicitação.
/// </summary>
public static class SolicitationPdf
{
    private static Regex Rx(string pattern) => new(pattern, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(250));

    // "SOLICITACAO DE COMPRA N: 000123", "SOLICITACAO: 123", "COD. SOLICITACAO 123", "SOL. COMPRA 123", "Nº SOLICITAÇÃO 123".
    private static readonly Regex Number = Rx(
        @"(?:SOLICITACAO|SOLIC\.?|SOL\.)\s*(?:DE\s*)?(?:COMPRAS?\s*)?(?:N[°º.O]?\s*|NR\.?\s*|NUMERO\s*|COD(?:IGO)?\.?\s*)?[:#-]?\s*(\d{1,10})(?![\d/,.])");
    private static readonly Regex NumberBefore = Rx(@"(?:N[°º.O]?|NR\.?|NUMERO|COD(?:IGO)?\.?)\s*(?:DA\s*)?SOLICITACAO\s*[:#-]?\s*(\d{1,10})(?![\d/,.])");
    private static readonly Regex FileNumber = Rx(@"R_SOL_COM[_\s-]*0*(\d{1,10})");
    private static readonly Regex Quotation = Rx(@"COTACAO\s*(?:N[°º.O]?\s*|NR\.?\s*)?[:#-]?\s*(\d{7})(?!\d)");
    private static readonly Regex Issued = Rx(@"(?:DATA\s*(?:DA\s*)?(?:DE\s*)?(?:EMISSAO|SOLICITACAO|PEDIDO)|DT\.?\s*(?:EMISSAO|SOLICITACAO)|EMISSAO|DATA)\s*[:.-]?\s*(\d{2}/\d{2}/\d{4})");
    private static readonly Regex AnyDate = Rx(@"(?<!\d)(\d{2}/\d{2}/\d{4})(?!\d)");
    private static readonly Regex Requester = Rx(@"(?:SETOR\s*SOLICITANTE|SOLICITANTE|SETOR|ESTOQUE)\s*:\s*(?:\d{1,6}\s*-?\s*)?([A-Z][A-Z0-9 ./()-]{1,80}?)(?=\s{2,}|\s+(?:DATA|DT\.?|EMISSAO|ESTOQUE|SETOR|USUARIO|SOLICITANTE|N[°º]|$))");
    private static readonly Regex Code = Rx(@"^\d{3,10}$");
    private static readonly Regex Sequence = Rx(@"^\d{1,3}$");
    private static readonly Regex UnitToken = Rx(@"^[A-Z][A-Z0-9]{0,5}(?:[/.][A-Z0-9]{1,6})?\.?$");
    // Quantidade em formato brasileiro: 1.234,567 ou 12 ou 12,5.
    private static readonly Regex Amount = Rx(@"^\d{1,3}(?:\.\d{3})*(?:,\d{1,4})?$|^\d+(?:,\d{1,4})?$");
    private static readonly HashSet<string> Stop = new(StringComparer.Ordinal)
    {
        "TOTAL", "SUBTOTAL", "PAGINA", "PAG", "PAG.", "EMISSAO", "IMPRESSO", "USUARIO", "SOLICITANTE", "OBSERVACAO", "OBSERVACOES", "CNPJ", "CEP"
    };

    public static decimal? Decimal(string token)
    {
        if (!Amount.IsMatch(token)) return null;
        return decimal.TryParse(token.Replace(".", "").Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var d) ? d : null;
    }

    /// <summary>Linhas de cada página, remontadas pela altura das palavras (tolerância de 2,5 pt) e ordenadas da esquerda para a direita.</summary>
    public static List<string[]> Lines(byte[] pdf)
    {
        if (pdf.Length is 0 or > SupportingPdf.MaxBytes || !pdf.AsSpan().StartsWith("%PDF-"u8))
            throw new SupportingPdfException(400, "Envie um PDF de até 20 MiB.");
        try
        {
            using var doc = PdfDocument.Open(pdf);
            if (doc.NumberOfPages is < 1 or > SupportingPdf.MaxPages) throw new SupportingPdfException(400, "O PDF deve ter entre 1 e 300 páginas.");
            var pages = new List<string[]>();
            foreach (var page in doc.GetPages())
            {
                var rows = new List<(double Y, List<(double X, string Text)> Words)>();
                foreach (var word in page.GetWords().Where(w => !string.IsNullOrWhiteSpace(w.Text)).OrderByDescending(w => w.BoundingBox.Bottom))
                {
                    var y = word.BoundingBox.Bottom;
                    var row = rows.FirstOrDefault(r => Math.Abs(r.Y - y) <= 2.5);
                    if (row.Words == null) rows.Add((y, [(word.BoundingBox.Left, word.Text)]));
                    else row.Words.Add((word.BoundingBox.Left, word.Text));
                }
                pages.Add(rows.Select(r => string.Join(" ", r.Words.OrderBy(w => w.X).Select(w => w.Text))).ToArray());
            }
            return pages;
        }
        catch (SupportingPdfException) { throw; }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        { throw new SupportingPdfException(400, "Não foi possível ler o PDF. Confira se ele não está protegido ou corrompido."); }
    }

    public static SolicitationRead[] Read(byte[] pdf, string? fileName) => Parse(Lines(pdf), fileName);

    /// <summary>Item: [sequência] código descrição unidade quantidade [valores…]. Devolve nulo para cabeçalhos, totais e rodapés.</summary>
    public static (string Code, string Description, string Unit, decimal Quantity)? Item(string rawLine)
    {
        var tokens = InvoiceRules.Normalize(rawLine).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var original = rawLine.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length < 4 || tokens.Length != original.Length) return null;
        var start = 0;
        if (Sequence.IsMatch(tokens[0]) && tokens.Length > 4 && Code.IsMatch(tokens[1])) start = 1;
        if (!Code.IsMatch(tokens[start])) return null;
        if (tokens.Any(t => Stop.Contains(t.TrimEnd(':')))) return null;
        // A unidade é o último token alfabético curto seguido de um número; tudo antes dela, depois do código, é a descrição.
        for (var u = tokens.Length - 2; u > start + 1; u--)
        {
            if (!UnitToken.IsMatch(tokens[u]) || Decimal(tokens[u + 1]) is not decimal quantity) continue;
            // Depois da quantidade só valores numéricos (preço estimado, total, saldo).
            if (tokens.Skip(u + 2).Any(t => Decimal(t.Replace("R$", "")) == null && t != "R$")) continue;
            var description = string.Join(' ', original[(start + 1)..u]).Trim();
            if (description.Length < 2 || !description.Any(char.IsLetter)) return null;
            return (tokens[start], description.Length > 500 ? description[..500] : description, tokens[u].TrimEnd('.'), quantity);
        }
        return null;
    }

    public static SolicitationRead[] Parse(IReadOnlyList<string[]> pages, string? fileName)
    {
        var fromFile = FileNumber.Match(InvoiceRules.Normalize(fileName ?? "")) is { Success: true } f ? f.Groups[1].Value : null;
        var groups = new List<(string? Number, List<int> Pages, List<string> Text, List<(string, string, string, decimal)> Items)>();
        var skipped = 0;
        for (var p = 0; p < pages.Count; p++)
        {
            var text = InvoiceRules.Normalize(string.Join("  ", pages[p]));
            var number = Group(Number, text) ?? Group(NumberBefore, text);
            var current = groups.Count == 0 ? default : groups[^1];
            if (groups.Count == 0 || (number != null && current.Number != null && Trim(number) != Trim(current.Number)))
                groups.Add((number, [], [], []));
            else if (current.Number == null && number != null)
                groups[^1] = current with { Number = number };
            var group = groups[^1];
            group.Pages.Add(p + 1);
            group.Text.Add(text);
            foreach (var line in pages[p])
            {
                if (Item(line) is { } item) group.Items.Add(item);
                else if (LooksLikeItem(line)) skipped++;
            }
        }
        if (groups.Count == 1 && groups[0].Number == null && fromFile != null) groups[0] = groups[0] with { Number = fromFile };
        return groups.Where(g => g.Number != null && g.Items.Count > 0).Select(g =>
        {
            var text = string.Join("  ", g.Text);
            var issued = Group(Issued, text) ?? Group(AnyDate, text);
            DateOnly? date = DateOnly.TryParseExact(issued, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
            var requester = Group(Requester, text);
            // Mesmo produto em duas linhas: soma, para a conferência ver uma só quantidade pedida.
            var items = g.Items.GroupBy(i => (i.Item1, i.Item3)).Select((x, i) => new SolicitationItem(i + 1, x.Key.Item1, x.First().Item2,
                x.Key.Item2, x.Sum(y => y.Item4))).ToArray();
            string? warning = skipped > 0 ? $"{skipped} linha(s) parecida(s) com item não foram lidas. Confira a solicitação no PDF." : null;
            return new SolicitationRead(Trim(g.Number!), Group(Quotation, text), date, requester?.Trim(), g.Pages.Count, items, warning);
        }).ToArray();
    }

    private static string Trim(string number) => number.TrimStart('0') is { Length: > 0 } n ? n : "0";

    /// <summary>Começa por código e tem número no fim, mas não fechou como item: conta como aviso.</summary>
    private static bool LooksLikeItem(string line)
    {
        var tokens = InvoiceRules.Normalize(line).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return tokens.Length >= 3 && Code.IsMatch(tokens[0]) && tokens[0].Length >= 4 && Decimal(tokens[^1]) != null &&
            !tokens.Any(t => Stop.Contains(t.TrimEnd(':')));
    }

    private static string? Group(Regex regex, string text) => regex.Match(text) is { Success: true } m ? m.Groups[1].Value.Trim() : null;
}
