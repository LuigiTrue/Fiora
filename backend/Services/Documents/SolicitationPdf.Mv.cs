using System.Globalization;
using System.Text.RegularExpressions;
using Fiora.Services.Tracking;

namespace Fiora.Services.Documents;

/// <summary>
/// Leitura por colunas do "Relatório de Solicitação de Compras" do Soul MV (R_SOL_COM). As colunas saem do cabeçalho
/// da tabela na primeira página (Seq, Produto, Clas.ABC, Unidade, Quantidade, …, Data, Vlr Unitário, Fornecedor) e valem
/// para as páginas seguintes, que não repetem o cabeçalho. Produto e unidade quebram em duas linhas; a linha "Rateio"
/// logo abaixo do item repete a unidade por extenso e é a fonte preferida da unidade. Especificações são ignoradas.
/// </summary>
public static partial class SolicitationPdf
{
    public sealed record Columns(double SeqRight, double ProductRight, double AbcLeft, double AbcRight, double UnitLeft, double UnitRight,
        double QtyLeft, double QtyRight, double DateLeft, double DateRight, double PriceLeft, double PriceRight, double SupplierLeft, double HeaderY)
    {
        /// <summary>Cabeçalho da tabela na página: precisa de Seq, Clas.ABC, Unidade e Quantidade na mesma linha.</summary>
        public static Columns? Find(IReadOnlyList<PdfWord> page)
        {
            foreach (var row in Rows(page))
            {
                PdfWord? Get(string text, int skip = 0) => row.Where(w => w.Plain == text).Skip(skip).FirstOrDefault();
                if (Get("SEQ") is not { } seq || Get("CLAS.ABC") is not { } abc || Get("UNIDADE") is not { } unit ||
                    Get("QUANTIDADE") is not { } qty) continue;
                var date = row.FirstOrDefault(w => w.Plain == "DATA" && w.Left > qty.Right);
                var price = row.FirstOrDefault(w => w.Plain == "VLR" && w.Left > qty.Right);
                var priceEnd = row.FirstOrDefault(w => w.Plain.StartsWith("UNITARIO", StringComparison.Ordinal)) ?? price;
                var supplier = row.FirstOrDefault(w => w.Plain == "FORNECEDOR");
                return new(seq.Right + 4, abc.Left - 2, abc.Left - 4, abc.Right + 4, abc.Right - 2, qty.Left + 2,
                    qty.Left - 12, qty.Right + 6,
                    date == null ? double.NaN : date.Left - 22, date == null ? double.NaN : date.Right + 22,
                    price == null ? double.NaN : price.Left - 16, priceEnd == null ? double.NaN : priceEnd.Right + 6,
                    priceEnd == null ? (supplier?.Left - 60 ?? double.NaN) : priceEnd.Right + 6, row[0].Y);
            }
            return null;
        }
    }

    private static readonly Regex MvSector = Rx(@"SETOR\s*:\s*\d{1,6}\s+(.+?)(?=\s+DATA\b|\s{2,}|$)");
    private static readonly Regex MvReason = Rx(@"MOTIVO\s*:\s*\d{1,4}\s+(.+?)(?=\s+SITUACAO\b|\s{2,}|$)");
    private static readonly Regex MvStatus = Rx(@"SITUACAO\s*:\s*([A-Z][A-Z ]{2,40}?)(?=\s{2,}|$)");
    private static readonly Regex MvDeadline = Rx(@"DATA\s*MAXIMA\s*:?\s*(\d{2}/\d{2}/\d{4})");
    private static readonly Regex DateToken = Rx(@"^\d{2}/\d{2}/\d{4}$");

    private static DateOnly? Date(string? text) =>
        DateOnly.TryParseExact(text, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    private static bool Inside(PdfWord w, double left, double right) => !double.IsNaN(left) && w.Left >= left && w.Right <= right;

    private sealed class Draft
    {
        public required string Code;
        public readonly List<string> Description = [];
        public readonly List<string> UnitParts = [];
        public string? RateioUnit;
        public decimal? Quantity;
        public decimal RateioQuantity;
        public string? Abc;
        public string? Supplier;
        public decimal? Price;
        public DateOnly? Date;
        public bool Closed;
    }

    /// <summary>Linha de item: sequência na primeira coluna e o código do produto logo depois.</summary>
    private static bool IsItem(List<PdfWord> row, Columns c) => row.Count >= 3 && Sequence.IsMatch(row[0].Plain) && row[0].Right <= c.SeqRight + 2 &&
        Code.IsMatch(row[1].Plain) && row[1].Right < c.ProductRight && row[2].Plain != "-";

    /// <summary>Linha de rateio: setor ("3660 - HEL - CAF"), unidade e quantidade, separados por espaços largos.</summary>
    private static (string? Unit, decimal Quantity)? Rateio(List<PdfWord> row, Columns c)
    {
        var words = row.Where(w => w.Plain != "RATEIO:").ToList();
        if (words.Count < 3 || !Regex.IsMatch(words[0].Plain, @"^\d{1,6}$") || words[1].Plain != "-") return null;
        if (words[^1] is not { } last || Decimal(last.Plain) is not decimal quantity || !Inside(last, c.QtyLeft, c.QtyRight)) return null;
        var segments = new List<List<PdfWord>> { new() { words[0] } };
        for (var i = 1; i < words.Count - 1; i++)
        {
            if (words[i].Left - words[i - 1].Right > 12) segments.Add([]);
            segments[^1].Add(words[i]);
        }
        var unit = segments.Count >= 2 ? string.Join(' ', segments[^1].Select(w => w.Text)) : null;
        return (unit, quantity);
    }

    public static SolicitationRead[] ParseMv(IReadOnlyList<List<PdfWord>> pages, Columns c, string? fileName)
    {
        var fromFile = FileNumber.Match(InvoiceRules.Normalize(fileName ?? "")) is { Success: true } f ? f.Groups[1].Value : null;
        var groups = new List<(string? Number, List<int> Pages, List<string> Text, List<Draft> Items, List<List<PdfWord>> Rows)>();
        var skipped = 0;
        for (var p = 0; p < pages.Count; p++)
        {
            var rows = Rows(pages[p]);
            var text = string.Join(RowBreak, rows.Select(r => string.Join(" ", r.Select(w => w.Plain))));
            var number = Group(Number, text) ?? Group(NumberBefore, text);
            var current = groups.Count == 0 ? default : groups[^1];
            if (groups.Count == 0 || (number != null && current.Number != null && Trim(number) != Trim(current.Number)))
                groups.Add((number, [], [], [], []));
            else if (current.Number == null && number != null)
                groups[^1] = current with { Number = number };
            var group = groups[^1];
            group.Pages.Add(p + 1);
            group.Text.Add(text);
            group.Rows.AddRange(rows);
            Draft? open = null;
            var lastY = 0d;
            foreach (var row in rows)
            {
                if (IsItem(row, c))
                {
                    var item = new Draft { Code = row[1].Plain };
                    foreach (var w in row.Skip(2))
                    {
                        if (w.Right <= c.ProductRight) item.Description.Add(w.Text);
                        else if (Inside(w, c.AbcLeft, c.AbcRight) && w.Plain is "A" or "B" or "C") item.Abc = w.Plain;
                        else if (Inside(w, c.UnitLeft, c.UnitRight)) item.UnitParts.Add(w.Text);
                        else if (item.Quantity == null && Inside(w, c.QtyLeft, c.QtyRight) && Decimal(w.Plain) is decimal q) item.Quantity = q;
                        else if (DateToken.IsMatch(w.Plain) && Inside(w, c.DateLeft, c.DateRight)) item.Date = Date(w.Plain);
                        else if (Inside(w, c.PriceLeft, c.PriceRight) && Decimal(w.Plain) is decimal price) item.Price = price;
                        else if (!double.IsNaN(c.SupplierLeft) && w.Left >= c.SupplierLeft) item.Supplier = item.Supplier == null ? w.Text : item.Supplier + " " + w.Text;
                    }
                    if (item.Quantity == null) skipped++;
                    group.Items.Add(item);
                    open = item;
                    lastY = row[0].Y;
                    continue;
                }
                if (open == null) continue;
                if (Rateio(row, c) is { } rateio)
                {
                    open.RateioUnit ??= rateio.Unit;
                    open.RateioQuantity += rateio.Quantity;
                    open.Closed = true;
                    continue;
                }
                // Continuação do produto e da unidade: logo abaixo do item, antes do rateio e das especificações.
                if (open.Closed || lastY - row[0].Y > 14 || row[0].Plain.EndsWith(':')) { open.Closed |= lastY - row[0].Y > 14; continue; }
                foreach (var w in row)
                {
                    if (w.Left > c.SeqRight + 10 && w.Right <= c.ProductRight) open.Description.Add(w.Text);
                    else if (Inside(w, c.UnitLeft, c.UnitRight)) open.UnitParts.Add(w.Text);
                }
                lastY = row[0].Y;
            }
        }
        if (groups.Count == 1 && groups[0].Number == null && fromFile != null) groups[0] = groups[0] with { Number = fromFile };
        return groups.Where(g => g.Number != null && g.Items.Count > 0).Select(g =>
        {
            var text = string.Join(RowBreak, g.Text);
            var items = g.Items.Select(d => (d.Code, Description: string.Join(' ', d.Description).Trim(),
                    Unit: (d.RateioUnit ?? string.Join(' ', d.UnitParts)).Trim(), Quantity: d.Quantity ?? (d.RateioQuantity > 0 ? d.RateioQuantity : (decimal?)null), d))
                .Where(x => x.Quantity != null && x.Description.Length > 0)
                .GroupBy(x => (x.Code, x.Unit))
                .Select((x, i) => new SolicitationItem(i + 1, x.Key.Code, Cut(x.First().Description, 500), Cut(x.Key.Unit, 60), x.Sum(y => y.Quantity!.Value),
                    x.First().d.Abc, x.First().d.Supplier is { } s ? Cut(s.Trim(), 255) : null, x.First().d.Price, x.First().d.Date)).ToArray();
            var missing = g.Items.Count - items.Sum(_ => 1);
            var warning = skipped > 0 || missing > 0 ? $"{Math.Max(skipped, missing)} item(ns) sem quantidade ou descrição não foram lidos. Confira a solicitação no PDF." : null;
            return new SolicitationRead(Trim(g.Number!), Group(Quotation, text), Date(Group(Issued, text)), Group(MvSector, text), g.Pages.Count, items,
                warning, Group(MvReason, text), Group(MvStatus, text), Date(Group(MvDeadline, text)), Total(g.Rows));
        }).ToArray();
    }

    /// <summary>Valor logo acima do rótulo "Valor Total da Solicitação", na mesma coluna.</summary>
    private static decimal? Total(List<List<PdfWord>> rows)
    {
        for (var i = 1; i < rows.Count; i++)
        {
            var label = rows[i];
            var index = label.FindIndex(w => w.Plain == "VALOR");
            if (index < 0 || index + 3 >= label.Count || label[index + 1].Plain != "TOTAL" || !label[index + 3].Plain.StartsWith("SOLICITACAO", StringComparison.Ordinal))
                continue;
            var center = (label[index].Left + label[index + 3].Right) / 2;
            return rows[i - 1].Where(w => Decimal(w.Plain) != null).OrderBy(w => Math.Abs(w.Center - center)).Select(w => Decimal(w.Plain)).FirstOrDefault();
        }
        return null;
    }

    private static string Cut(string value, int max) => value.Length > max ? value[..max] : value;
}
