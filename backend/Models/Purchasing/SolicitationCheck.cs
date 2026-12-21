using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text.RegularExpressions;
using Fiora.Services.Tracking;

namespace Fiora.Models.Purchasing;

/// <summary>Linha da solicitação com o que outras NFs já entregaram contra ela.</summary>
public sealed record SolicitationLineRef(int Id, string Solicitation, string Code, string Description, string Unit, decimal Quantity, decimal Delivered);

/// <summary>Itens da NF somados por código e unidade: o mesmo produto em vários lotes vira uma só entrega.</summary>
public sealed record InvoiceLineRef(string Code, string Description, string Unit, decimal Quantity);

public sealed record CheckMatch(InvoiceLineRef Invoice, SolicitationLineRef? Line, decimal Counted, bool SameUnit, decimal? Factor, double Score);

public sealed record CheckFinding(
    [property: Required] string Kind,
    [property: Required] string Text,
    string? Code,
    [property: Required] string Description,
    decimal? Requested,
    decimal? Delivered,
    decimal? Missing,
    string? Unit);

/// <summary>
/// Conferência da NF com as solicitações de compra da cotação. A NF traz o código e a descrição do fornecedor, e a
/// solicitação traz o código do Soul MV: o par sai da descrição (termos em comum) e da unidade. Quando a NF vem em
/// caixa e a solicitação em unidade, a quantidade só é convertida se a descrição da NF disser quantas unidades há na caixa.
/// </summary>
public static class SolicitationCheck
{
    public const string Over = "Entregue a mais", Short = "Entregue a menos", Outside = "Fora da solicitação", Unit = "Unidade diferente",
        Waiting = "Sem entrega nesta NF";
    public const double MinScore = .5;
    private static Regex Rx(string pattern) => new(pattern, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200));
    private static readonly Regex Split = Rx(@"(?<=\d)(?=[A-Z])|(?<=[A-Z])(?=\d)|[^A-Z0-9,]+");
    private static readonly Regex Pack = Rx(@"(?:C/|COM|CONTENDO|CX|CAIXA|PCT|PACOTE|EMB|EMBALAGEM|FD|FARDO)\s*(?:C/|COM)?\s*(\d{1,5})\s*(?:UN|UND|UNID|UNIDADES|PCS|PECAS|AMP|AMPOLAS|FR|FRASCOS|FA|CP|COMP|COMPRIMIDOS|ENV|ENVELOPES)\b");
    private static readonly HashSet<string> Noise = new(StringComparer.Ordinal)
    {
        "DE", "DA", "DO", "DAS", "DOS", "E", "COM", "C", "PARA", "P", "EM", "A", "O", "S", "UN", "UND", "UNID", "CX", "CAIXA", "PCT",
        "REF", "MARCA", "LOTE", "TIPO", "TAM", "TAMANHO", "MOD", "MODELO", "REG", "MS", "ANVISA", "FAB", "FABRICANTE", "SEM", "CONTENDO"
    };
    private static readonly Dictionary<string, string> Units = new(StringComparer.Ordinal)
    {
        ["UN"] = "UN", ["UND"] = "UN", ["UNID"] = "UN", ["UNIDADE"] = "UN", ["UNI"] = "UN", ["U"] = "UN", ["UNIT"] = "UN",
        ["CX"] = "CX", ["CAIXA"] = "CX", ["CXA"] = "CX", ["FR"] = "FR", ["FRASCO"] = "FR", ["FRS"] = "FR", ["FRC"] = "FR",
        ["AMP"] = "AMP", ["AMPOLA"] = "AMP", ["AM"] = "AMP", ["FA"] = "FA", ["FRAMP"] = "FA", ["CP"] = "CP", ["COMP"] = "CP",
        ["CPR"] = "CP", ["COMPRIMIDO"] = "CP", ["PCT"] = "PCT", ["PACOTE"] = "PCT", ["PC"] = "PC", ["PECA"] = "PC", ["PCA"] = "PC",
        ["RL"] = "RL", ["ROLO"] = "RL", ["GL"] = "GL", ["GALAO"] = "GL", ["L"] = "L", ["LT"] = "L", ["LITRO"] = "L", ["KG"] = "KG",
        ["PAR"] = "PAR", ["PR"] = "PAR", ["TB"] = "TB", ["TUBO"] = "TB", ["ENV"] = "ENV", ["ENVELOPE"] = "ENV", ["BOLSA"] = "BOLSA",
        ["BS"] = "BOLSA", ["BL"] = "BL", ["BLISTER"] = "BL", ["FD"] = "FD", ["FARDO"] = "FD", ["SACHE"] = "SACHE", ["SC"] = "SACHE",
        ["KIT"] = "KIT", ["KT"] = "KIT", ["ML"] = "ML", ["G"] = "G", ["GR"] = "G", ["M"] = "M", ["MT"] = "M", ["METRO"] = "M"
    };
    private static readonly HashSet<string> Packs = ["CX", "PCT", "FD", "BL", "KIT"];

    public static string UnitKey(string unit)
    {
        var u = InvoiceRules.Normalize(unit).Trim().TrimEnd('.');
        u = Regex.Replace(u, "[^A-Z]", "");
        return Units.GetValueOrDefault(u, u);
    }

    public static string[] Terms(string text) => Split.Split(InvoiceRules.Normalize(text))
        .Select(t => t.Trim(',')).Where(t => t.Length > 0 && !Noise.Contains(t) && (t.Length >= 2 || char.IsDigit(t[0])))
        .Distinct().ToArray();

    private static bool Same(string a, string b) => a == b ||
        (a.Length >= 4 && b.Length >= 4 && !char.IsDigit(a[0]) && !char.IsDigit(b[0]) && (a.StartsWith(b, StringComparison.Ordinal) || b.StartsWith(a, StringComparison.Ordinal)));

    /// <summary>Fração dos termos da solicitação (a descrição padronizada do Soul MV) presentes na descrição da NF.</summary>
    public static double Score(string solicitation, string invoice)
    {
        var wanted = Terms(solicitation);
        var found = Terms(invoice);
        if (wanted.Length == 0 || found.Length == 0) return 0;
        var hits = wanted.Count(w => found.Any(f => Same(w, f)));
        if (hits < Math.Min(2, wanted.Length)) return 0;
        // Medidas (10ML, 25X7, 500MG) que divergem pesam contra: são produtos diferentes da mesma família.
        var numbers = wanted.Where(w => char.IsDigit(w[0])).ToArray();
        var conflict = numbers.Length > 0 && numbers.All(w => !found.Contains(w)) && found.Any(f => char.IsDigit(f[0]));
        return hits / (double)wanted.Length * (conflict ? .5 : 1);
    }

    /// <summary>Unidades por embalagem escritas na descrição da NF ("CX C/ 100 UN"). Nulo quando não há.</summary>
    public static decimal? PackSize(string description) =>
        Pack.Match(InvoiceRules.Normalize(description)) is { Success: true } m && int.TryParse(m.Groups[1].Value, out var n) && n > 1 ? n : null;

    public static InvoiceLineRef[] Group(IEnumerable<InvoiceXmlItem> items) => items
        .GroupBy(i => (Code: i.Code.Trim(), Unit: UnitKey(i.Unit), Description: i.Code.Trim().Length == 0 ? InvoiceRules.Normalize(i.Description) : ""))
        .Select(g => new InvoiceLineRef(g.Key.Code, g.First().Description.Trim(), g.First().Unit.Trim(), g.Sum(i => i.Quantity))).ToArray();

    /// <summary>Pares NF × solicitação, do mais parecido ao menos, um para um.</summary>
    public static List<CheckMatch> Match(IReadOnlyList<SolicitationLineRef> lines, IReadOnlyList<InvoiceLineRef> invoice)
    {
        var pairs = (from i in invoice
                     from l in lines
                     let score = Score(l.Description, i.Description) + (UnitKey(l.Unit) == UnitKey(i.Unit) ? .05 : 0)
                     where score >= MinScore
                     orderby score descending, l.Quantity - l.Delivered descending
                     select (Invoice: i, Line: l, Score: score)).ToList();
        var usedInvoice = new HashSet<InvoiceLineRef>();
        var usedLine = new HashSet<int>();
        var result = new List<CheckMatch>();
        foreach (var (i, l, score) in pairs)
        {
            if (usedInvoice.Contains(i) || usedLine.Contains(l.Id)) continue;
            usedInvoice.Add(i);
            usedLine.Add(l.Id);
            var (counted, same, factor) = Convert(i, l);
            result.Add(new(i, l, counted, same, factor, Math.Round(score, 3)));
        }
        result.AddRange(invoice.Where(i => !usedInvoice.Contains(i)).Select(i => new CheckMatch(i, null, 0, false, null, 0)));
        return result;
    }

    private static (decimal Counted, bool Same, decimal? Factor) Convert(InvoiceLineRef invoice, SolicitationLineRef line)
    {
        var (nf, sc) = (UnitKey(invoice.Unit), UnitKey(line.Unit));
        if (nf == sc) return (invoice.Quantity, true, null);
        if (Packs.Contains(nf) && !Packs.Contains(sc) && PackSize(invoice.Description) is decimal size)
            return (invoice.Quantity * size, false, size);
        return (0, false, null);
    }

    public static string Format(decimal value) => value.ToString(value == decimal.Truncate(value) ? "#,0" : "#,0.###", Brazil);
    private static readonly CultureInfo Brazil = CultureInfo.GetCultureInfo("pt-BR");

    private static string Brief(string text, int max = 60)
    {
        var t = Regex.Replace(text.Trim(), @"\s+", " ");
        return t.Length > max ? t[..(max - 1)].TrimEnd() + "…" : t;
    }

    /// <summary>Divergências da NF. Itens da solicitação sem entrega vão à parte: podem ser de outro fornecedor da cotação.</summary>
    public static (CheckFinding[] Findings, CheckFinding[] Waiting) Findings(IReadOnlyList<SolicitationLineRef> lines, IReadOnlyList<CheckMatch> matches)
    {
        var findings = new List<CheckFinding>();
        foreach (var m in matches)
        {
            var i = m.Invoice;
            if (m.Line is not { } l)
            {
                findings.Add(new(Outside, $"{Brief(i.Description)}: fora da solicitação ({Format(i.Quantity)} {i.Unit}).", null, i.Description,
                    null, i.Quantity, null, i.Unit));
                continue;
            }
            var balance = Math.Max(0, l.Quantity - l.Delivered);
            var name = $"{Brief(l.Description)} (cód. {l.Code})";
            if (!m.SameUnit && m.Factor == null)
            {
                findings.Add(new(Unit, $"{name}: solicitado em {l.Unit}, NF em {i.Unit} ({Format(i.Quantity)} {i.Unit}). Confira a conversão.",
                    l.Code, l.Description, balance, i.Quantity, null, l.Unit));
                continue;
            }
            var converted = m.Factor is decimal f ? $" ({Format(i.Quantity)} {i.Unit} × {Format(f)})" : "";
            var already = l.Delivered > 0 ? $" Outras NFs já entregaram {Format(l.Delivered)}." : "";
            if (m.Counted > balance)
                findings.Add(new(Over, $"{name}: solicitado {Format(balance)} {l.Unit}, NF {Format(m.Counted)} {l.Unit}{converted}. " +
                    $"{Format(m.Counted - balance)} a mais.{already}", l.Code, l.Description, balance, m.Counted, balance - m.Counted, l.Unit));
            else if (m.Counted < balance)
                findings.Add(new(Short, $"{name}: solicitado {Format(balance)} {l.Unit}, NF {Format(m.Counted)} {l.Unit}{converted}. " +
                    $"Faltam {Format(balance - m.Counted)}.{already}", l.Code, l.Description, balance, m.Counted, balance - m.Counted, l.Unit));
        }
        var matched = matches.Where(m => m.Line != null).Select(m => m.Line!.Id).ToHashSet();
        var waiting = lines.Where(l => !matched.Contains(l.Id) && l.Quantity > l.Delivered).Select(l => new CheckFinding(Waiting,
            $"{Brief(l.Description)} (cód. {l.Code}): {Format(l.Quantity - l.Delivered)} {l.Unit}.", l.Code, l.Description,
            l.Quantity - l.Delivered, 0, l.Quantity - l.Delivered, l.Unit)).ToArray();
        return (findings.ToArray(), waiting);
    }

    public const string Start = "--- Conferência com a solicitação de compra ---", End = "--- Fim da conferência ---";
    public const int MaxBlock = 1400;

    /// <summary>Texto do cartão, entre os marcadores. Cabe no limite da descrição e aponta para o Fiora quando a lista é longa.</summary>
    public static string Block(IReadOnlyList<string> solicitations, string quotation, CheckFinding[] findings, CheckFinding[] waiting, int matched)
    {
        var head = new List<string>
        {
            $"{(solicitations.Count == 1 ? "Solicitação" : "Solicitações")} {string.Join(", ", solicitations)} · cotação {quotation}",
            findings.Length == 0 ? $"Sem divergências: {matched} {(matched == 1 ? "item confere" : "itens conferem")} com a solicitação."
                : $"{findings.Length} {(findings.Length == 1 ? "divergência" : "divergências")} em {matched + findings.Count(f => f.Kind == Outside)} item(ns) da NF:"
        };
        var body = findings.Select(f => "• " + f.Text).ToList();
        if (waiting.Length > 0)
            body.Add($"Sem entrega nesta NF: {waiting.Length} item(ns) da solicitação, talvez de outro fornecedor da cotação.");
        var text = string.Join("\n", head);
        var shown = 0;
        foreach (var line in body)
        {
            var rest = body.Count - shown - 1;
            var tail = rest > 0 ? $"\n… e mais {rest}. Veja Compras → OC no Fiora." : "";
            if (text.Length + 1 + line.Length + tail.Length > MaxBlock)
            {
                text += $"\n… e mais {body.Count - shown}. Veja Compras → OC no Fiora.";
                break;
            }
            text += "\n" + line;
            shown++;
        }
        return text;
    }
}
