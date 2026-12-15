namespace Fiora.Models.Purchasing;

/// <summary>
/// Agrupa carrinhos, maletas e kits pelo conjunto de produtos que guardam (P3b). Dois estoques ficam no mesmo
/// grupo quando o índice de Jaccard entre os conjuntos é de pelo menos 0,6, direta ou indiretamente. A composição
/// sugerida é o núcleo do grupo: os produtos presentes em todos os estoques, com a quantidade mais frequente.
/// </summary>
public static class KitGrouping
{
    public const decimal Threshold = 0.6m;

    public static decimal Jaccard(IReadOnlySet<int> a, IReadOnlySet<int> b)
    {
        if (a.Count == 0 && b.Count == 0) return 0;
        var shared = a.Count(b.Contains);
        return (decimal)shared / (a.Count + b.Count - shared);
    }

    /// <summary>Grupos em ordem de código; cada grupo também em ordem de código.</summary>
    public static List<List<string>> Groups(IReadOnlyDictionary<string, IReadOnlySet<int>> stocks)
    {
        var codes = stocks.Keys.OrderBy(c => c, StringComparer.Ordinal).ToList();
        var parent = codes.ToDictionary(c => c, c => c);
        string Root(string c) { while (parent[c] != c) c = parent[c] = parent[parent[c]]; return c; }
        for (var i = 0; i < codes.Count; i++)
            for (var j = i + 1; j < codes.Count; j++)
                if (Jaccard(stocks[codes[i]], stocks[codes[j]]) >= Threshold)
                {
                    var (a, b) = (Root(codes[i]), Root(codes[j]));
                    if (a != b) parent[string.CompareOrdinal(a, b) < 0 ? b : a] = string.CompareOrdinal(a, b) < 0 ? a : b;
                }
        return codes.GroupBy(Root).Select(g => g.ToList()).OrderBy(g => g[0], StringComparer.Ordinal).ToList();
    }

    /// <summary>Estoques parecidos com o estoque informado, em ordem de código.</summary>
    public static List<string> Similar(string code, IReadOnlyDictionary<string, IReadOnlySet<int>> stocks) =>
        stocks.Where(s => s.Key != code && Jaccard(stocks[code], s.Value) >= Threshold)
            .Select(s => s.Key).OrderBy(c => c, StringComparer.Ordinal).ToList();

    /// <summary>
    /// Núcleo do grupo: produto presente em todos os estoques, com a quantidade mais frequente entre eles. No empate,
    /// fica a maior, para a recomposição não faltar.
    /// </summary>
    public static Dictionary<int, decimal> Core(IReadOnlyList<IReadOnlyDictionary<int, decimal>> stocks)
    {
        if (stocks.Count == 0) return [];
        return stocks[0].Keys.Where(item => stocks.All(s => s.ContainsKey(item)))
            .ToDictionary(item => item, item => stocks.Select(s => s[item]).GroupBy(q => q)
                .OrderByDescending(g => g.Count()).ThenByDescending(g => g.Key).First().Key);
    }
}
