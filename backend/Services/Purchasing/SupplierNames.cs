using Fiora.Services.Documents;
using Fiora.Services.Tracking;

namespace Fiora.Services.Purchasing;

/// <summary>
/// Compara o fornecedor da entrada com o da SC pelo nome, porque a entrada do Soul MV não traz CNPJ. Acento, pontuação, tipo de
/// sociedade e termos comuns do ramo (distribuidora, hospitalar, produtos) não contam; o que sobra é o nome próprio.
/// </summary>
public static class SupplierNames
{
    /// <summary>Parte dos termos próprios do nome mais curto que precisa aparecer no outro.</summary>
    private const double Match = .6;

    public static bool Same(string a, string b)
    {
        var (x, y) = (Tokens(a), Tokens(b));
        var (own, other) = (Own(x), Own(y));
        // Nome feito só de termos comuns não identifica ninguém: precisa ser igual.
        if (own.Length == 0 || other.Length == 0) return x.Length > 0 && x.ToHashSet().SetEquals(y);
        var (few, many) = own.Length <= other.Length ? (own, other) : (other, own);
        return few.Count(t => many.Any(m => Equal(t, m))) / (double)few.Length >= Match;
    }

    private static string[] Own(string[] tokens) => tokens.Where(t => !SupportingPdf.IsGeneric(t)).ToArray();

    /// <summary>O Soul MV corta nomes longos no meio da palavra: quatro letras iguais no começo bastam.</summary>
    private static bool Equal(string a, string b) => a == b || (a.Length >= 4 && b.StartsWith(a, StringComparison.Ordinal)) ||
        (b.Length >= 4 && a.StartsWith(b, StringComparison.Ordinal));

    /// <summary>Termos sem repetição. Letras soltas seguidas viram um termo só: "F &amp; F" e "FF" são o mesmo nome.</summary>
    private static string[] Tokens(string name)
    {
        var plain = InvoiceRules.Normalize(name).Replace("&", "");
        var words = new string(plain.Select(c => char.IsLetterOrDigit(c) ? c : ' ').ToArray()).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var tokens = new List<string>();
        var letters = "";
        foreach (var word in words.Append(""))
        {
            if (word.Length == 1) { letters += word; continue; }
            if (letters.Length > 0) { tokens.Add(letters); letters = ""; }
            if (word.Length > 0) tokens.Add(word);
        }
        return tokens.Distinct().ToArray();
    }
}
