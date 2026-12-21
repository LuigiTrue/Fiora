using System.Globalization;
using System.Text.RegularExpressions;
using Fiora.Services.Tracking;

namespace Fiora.Services.Documents;

/// <summary>Produto confirmado no relatório da cotação. <c>TermDays</c>: dias corridos depois da confirmação.</summary>
public sealed record QuotationReportItem(string Code, string? Supplier, string? Cnpj, decimal? Quantity, decimal? UnitPrice,
    DateOnly? ConfirmedOn, int? TermDays);

/// <summary><c>Solicitation</c> é o número da SC impresso no título, "(SOL.123)".</summary>
public sealed record QuotationReportRead(string Quotation, string? Solicitation, QuotationReportItem[] Items);

/// <summary>
/// Leitura do "relatório de produtos confirmados" da cotação (Apoio Cotações): um bloco por fornecedor, com o prazo de entrega
/// no campo próprio e a tabela dos produtos. Só o campo "Prazo de entrega" conta; prazo escrito em observação é ignorado, e sem
/// o campo no formato conhecido o prazo fica vazio para o comprador preencher. Telefones, e-mails e nomes não são guardados.
/// </summary>
public static class QuotationReportPdf
{
    private static Regex Rx(string pattern) => new(pattern, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(250));
    private static readonly Regex Term = Rx(@"PRAZO DE ENTREGA\s*:\s*(\d{1,3})\s+DIAS?\s+APOS A CONFIRMACAO");
    private static readonly Regex Solicitation = Rx(@"\(\s*SOL[. ]*(\d{1,10})\s*\)");
    private static readonly Regex Code = Rx(@"^\d{3,10}$");
    private static readonly Regex DateToken = Rx(@"^\d{2}/\d{2}/\d{4}$");
    private static readonly Regex PriceToken = Rx(@"^\d{1,3}(?:\.\d{3})*,\d{1,5}$|^\d+(?:,\d{1,5})?$");

    /// <summary>Posições dos títulos da tabela, que valem até a próxima página com títulos.</summary>
    private sealed record Columns(double CodeRight, double Quantity, double Price, double Confirmed, double Top);

    private static string Text(IEnumerable<PdfWord> page) => InvoiceRules.Normalize(string.Join(" ", page.Select(w => w.Text)));

    /// <summary>O arquivo é um relatório de cotação: tem o bloco do fornecedor e o dos dados da cotação.</summary>
    public static bool Recognizes(IReadOnlyList<List<PdfWord>> pages) => pages.Any(p =>
        Text(p) is var text && text.Contains("DADOS DO FORNECEDOR", StringComparison.Ordinal) && text.Contains("DADOS DA COTACAO", StringComparison.Ordinal));

    public static QuotationReportRead? Read(byte[] pdf) => Parse(SolicitationPdf.Words(pdf));

    public static QuotationReportRead? Parse(IReadOnlyList<List<PdfWord>> pages)
    {
        if (!Recognizes(pages)) return null;
        string? quotation = null, solicitation = null, supplier = null, cnpj = null;
        int? term = null;
        Columns? columns = null;
        var items = new List<QuotationReportItem>();
        foreach (var page in pages)
        {
            var text = Text(page);
            quotation ??= SupportingPdf.QuotationOf(text);
            solicitation ??= Solicitation.Match(text) is { Success: true } s ? s.Groups[1].Value.TrimStart('0') : null;
            if (text.Contains("DADOS DO FORNECEDOR", StringComparison.Ordinal))
            {
                // Bloco novo: nada do fornecedor anterior passa para este.
                (cnpj, supplier) = SupportingPdf.SupplierOf(text);
                term = Term.Match(text) is { Success: true } t ? int.Parse(t.Groups[1].Value, CultureInfo.InvariantCulture) : null;
                columns = null;
            }
            var rows = SolicitationPdf.Rows(page);
            var top = double.MaxValue;
            if (Header(page, rows) is { } found) { columns = found; top = found.Top; }
            if (columns is not { } c) continue;
            var dates = page.Where(w => DateToken.IsMatch(w.Text) && Math.Abs(w.Left - c.Confirmed) <= 25).ToList();
            foreach (var row in rows)
            {
                if (row[0].Y >= top || row[0].Left > c.CodeRight || !Code.IsMatch(row[0].Text)) continue;
                var money = row.FindIndex(w => w.Text == "R$");
                var quantity = row.Skip(1).TakeWhile(w => w.Text != "R$").Where(w => w.Left >= c.Quantity - 15)
                    .Select(w => SolicitationPdf.Decimal(w.Text)).FirstOrDefault(q => q != null);
                if (money < 0 && quantity == null) continue;
                // A data sai pouco acima da linha do código e a hora pouco abaixo.
                var date = dates.Where(w => Math.Abs(w.Y - row[0].Y) <= 10).MinBy(w => Math.Abs(w.Y - row[0].Y))?.Text;
                items.Add(new(row[0].Text, supplier, cnpj, quantity, money >= 0 && money + 1 < row.Count ? Price(row[money + 1].Text) : null,
                    DateOnly.TryParseExact(date, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var on) ? on : null, term));
            }
        }
        // O mesmo produto em duas linhas do fornecedor soma; a confirmação mais recente é a que conta o prazo.
        return quotation == null ? null : new(quotation, solicitation, items.GroupBy(i => (i.Code, i.Cnpj, i.Supplier)).Select(g => g.First() with
        {
            Quantity = g.Any(i => i.Quantity == null) ? null : g.Sum(i => i.Quantity),
            ConfirmedOn = g.Max(i => i.ConfirmedOn)
        }).ToArray());
    }

    /// <summary>Títulos em três alturas próximas: "Código do / produto", "Quantidade", "Valor unitário" e "Confirmado / em".</summary>
    private static Columns? Header(List<PdfWord> page, List<List<PdfWord>> rows)
    {
        foreach (var row in rows)
        {
            if (row.FirstOrDefault(w => w.Plain == "QUANTIDADE") is not { } quantity || row.FirstOrDefault(w => w.Plain == "VALOR" && w.Left > quantity.Left) is not { } price)
                continue;
            var near = page.Where(w => Math.Abs(w.Y - quantity.Y) <= 8).ToList();
            if (near.FirstOrDefault(w => w.Plain == "CONFIRMADO") is not { } confirmed || near.Where(w => w.Plain == "CODIGO").MinBy(w => w.Left) is not { } code)
                continue;
            return new(code.Left + 35, quantity.Left, price.Left, confirmed.Left, quantity.Y);
        }
        return null;
    }

    private static decimal? Price(string token) => PriceToken.IsMatch(token) &&
        decimal.TryParse(token.Replace(".", "").Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value) ? value : null;
}
