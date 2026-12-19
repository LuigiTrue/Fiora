using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;

namespace Fiora.Services.Tracking;

public sealed record PaymentDetailsView([property: Required] string[] Lines, [property: Required] string Block);

/// <summary>
/// Dados bancários escritos pelo fornecedor nas informações complementares da NF. Não há padrão:
/// o resultado é uma sugestão que a pessoa confere e edita antes de ir para a descrição do cartão.
/// </summary>
public static class PaymentDetails
{
    public const string Start = "--- Dados para pagamento ---", End = "--- Fim dos dados para pagamento ---";
    public const int MaxBlock = 600;
    private static Regex Rx(string pattern) => new(pattern, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200));

    private static readonly (Regex Pattern, string Name)[] Banks =
    [
        (Rx(@"\bBANCO DO BRASIL\b|\bBCO DO BRASIL\b"), "Banco do Brasil (001)"),
        (Rx(@"\bCAIXA ECONOMICA\b|\bCEF\b|\bCAIXA\b"), "Caixa Econômica Federal (104)"),
        (Rx(@"\bBRADESCO\b"), "Bradesco (237)"),
        (Rx(@"\bITAU\b"), "Itaú (341)"),
        (Rx(@"\bSANTANDER\b"), "Santander (033)"),
        (Rx(@"\bSICOOB\b"), "Sicoob (756)"),
        (Rx(@"\bSICREDI\b"), "Sicredi (748)"),
        (Rx(@"\bBANRISUL\b"), "Banrisul (041)"),
        (Rx(@"\bBANCO INTER\b"), "Banco Inter (077)"),
        (Rx(@"\bNUBANK\b|\bNU PAGAMENTOS\b"), "Nubank (260)"),
        (Rx(@"\bSAFRA\b"), "Safra (422)"),
        (Rx(@"\bBRB\b|\bBANCO DE BRASILIA\b"), "BRB (070)"),
        (Rx(@"\bBTG\b"), "BTG Pactual (208)"),
        (Rx(@"\bMERCANTIL\b"), "Mercantil do Brasil (389)"),
        (Rx(@"\bC6 BANK\b"), "C6 Bank (336)"),
    ];
    private static readonly Dictionary<string, string> Codes = new()
    {
        ["001"] = "Banco do Brasil (001)", ["104"] = "Caixa Econômica Federal (104)", ["237"] = "Bradesco (237)",
        ["341"] = "Itaú (341)", ["033"] = "Santander (033)", ["756"] = "Sicoob (756)", ["748"] = "Sicredi (748)",
        ["041"] = "Banrisul (041)", ["077"] = "Banco Inter (077)", ["260"] = "Nubank (260)", ["422"] = "Safra (422)",
        ["070"] = "BRB (070)", ["208"] = "BTG Pactual (208)", ["389"] = "Mercantil do Brasil (389)", ["336"] = "C6 Bank (336)",
    };
    private static readonly Regex BankCode = Rx(@"\b(?:BANCO|BCO)\.?\s*(?:N[º°.]?\s*)?[:=-]?\s*(\d{3})(?!\d)");
    private static readonly Regex BankName = Rx(@"\b(?:BANCO|BCO)\.?\s*[:=-]\s*([A-Z][A-Z0-9 ]{1,40}?)(?=\s*(?:[,;/.|]|\bAG|\bAGENCIA|\bC/C|\bCONTA|\bCC\b|$))");
    private static readonly Regex Branch = Rx(@"\bAG(?:ENCIA|\.)?\s*(?:N[º°.]?\s*)?[:=-]?\s*(\d{3,5}(?:\s*-\s*[\dX])?)(?![\d-])");
    private static readonly Regex Account = Rx(@"\b(?:C/C|C\.C\.?|CC|CTA|CONTA(?:\s+CORRENTE|\s+POUPANCA)?)\.?\s*(?:N[º°.]?\s*)?[:=-]?\s*(\d[\d.]{1,15}(?:\s*-\s*[\dX])?)(?![\d-])");
    private static readonly Regex Savings = Rx(@"\bPOUPANCA\b|\bC/P\b");
    private static readonly Regex Operation = Rx(@"\bOP(?:ERACAO|\.)?\s*[:=-]?\s*(\d{3})(?!\d)");
    private static readonly Regex Holder = Rx(@"\b(?:FAVORECIDO|TITULAR|BENEFICIARIO)\s*[:=-]?\s*([A-Z0-9][A-Z0-9 .&/-]{2,80}?)(?=\s*(?:[,;|]|\bCNPJ|\bCPF|\bBANCO|\bBCO|\bAG|\bC/C|\bCONTA|\bPIX|$))");
    private static readonly Regex Pix = Rx(@"\b(?:CHAVE\s+)?PIX(?:\s*\((?:CPF|CNPJ|EMAIL|E-MAIL|TELEFONE|CELULAR)\)|\s+(?:CPF|CNPJ|EMAIL|E-MAIL|TELEFONE|CELULAR))?[\s:=\-]*(\S+@\S+\.\w+|[0-9A-F]{8}-(?:[0-9A-F]{4}-){3}[0-9A-F]{12}|[+\d(][\d.() /-]{8,22}\d)");

    private static string Clean(string value) => Regex.Replace(value.Trim(), @"\s+", " ");

    public static PaymentDetailsView Parse(string? text)
    {
        var value = InvoiceRules.Normalize(text ?? "").Replace('\n', ' ').Replace('\r', ' ');
        if (value.Length > 6000) value = value[..6000];
        var lines = new List<string>();
        string? Read(Regex regex) => regex.Match(value) is { Success: true } m ? Clean(m.Groups[1].Value) : null;
        var branch = Read(Branch);
        var account = Read(Account);
        var bank = Read(BankCode) is { } code ? Codes.GetValueOrDefault(code, "Banco " + code)
            : Banks.FirstOrDefault(b => b.Pattern.IsMatch(value)).Name
              ?? (branch != null || account != null ? Read(BankName) : null);
        if (bank != null) lines.Add("Banco: " + bank);
        if (branch != null) lines.Add("Agência: " + branch);
        if (account != null) lines.Add("Conta: " + account + (Savings.IsMatch(value) ? " (poupança)" : ""));
        if (account != null && Read(Operation) is { } operation) lines.Add("Operação: " + operation);
        if (Read(Holder) is { } holder) lines.Add("Favorecido: " + holder);
        if (Read(Pix) is { } pix) lines.Add("Pix: " + (pix.Contains('@') ? pix.ToLowerInvariant() : pix));
        return new(lines.ToArray(), string.Join("\n", lines));
    }

    /// <summary>Troca o bloco de dados para pagamento da descrição, preservando o restante e o marcador do Fiora no fim.</summary>
    public static string Apply(string description, string? block)
    {
        var text = description.Replace("\r", "");
        var start = text.IndexOf(Start, StringComparison.Ordinal);
        var end = start < 0 ? -1 : text.IndexOf(End, start, StringComparison.Ordinal);
        if (start >= 0 && end > start)
            text = (text[..start].TrimEnd() + "\n\n" + text[(end + End.Length)..].TrimStart()).Trim();
        var content = (block ?? "").Replace("\r", "").Trim();
        if (content.Length == 0) return text;
        var section = Start + "\n" + content + "\n" + End;
        var marker = Regex.Match(text, @"(?m)^Fiora · [0-9a-f]{32}\s*$");
        return marker.Success
            ? (text[..marker.Index].TrimEnd() + "\n\n" + section + "\n\n" + text[marker.Index..]).Trim()
            : (text.TrimEnd() + "\n\n" + section).Trim();
    }

    public static string Validate(string? block)
    {
        var content = (block ?? "").Replace("\r", "").Trim();
        if (content.Length > MaxBlock || content.Any(c => char.IsControl(c) && c != '\n') ||
            content.Contains(Start, StringComparison.Ordinal) || content.Contains(End, StringComparison.Ordinal) ||
            content.Contains("Fiora · ", StringComparison.Ordinal))
            throw new TrackingException("Revise os dados para pagamento (até 600 caracteres, sem os marcadores do Fiora).");
        return content;
    }
}
