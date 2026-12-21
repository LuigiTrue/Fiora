using System.Globalization;
using System.Text.RegularExpressions;

namespace Fiora.Models.Analytics;

/// <summary>
/// Converte o preço de uma nota ou do relatório financeiro para a unidade do cadastro. Hoje só os produtos em mL têm
/// conversão: a nota costuma vir por embalagem ("FR 500ML", "BOLSA 1000 ML") e o estoque e o consumo, em mL.
/// Sem conversão segura o preço fica de fora, para o valor aparecer como indisponível e nunca como o preço do frasco
/// aplicado a cada mL (decisão de 19/12/2026).
/// </summary>
public static partial class PackagePricing
{
    // Volume com número próprio: "500ML", "1000 ML", "1,5L". "/ML" e "/5ML" são concentração, não embalagem.
    [GeneratedRegex(@"(?<![\d/.,])(\d+(?:[.,]\d+)?)\s*(ML|L|LT|LITRO|LITROS)(?![A-Z])", RegexOptions.CultureInvariant)]
    private static partial Regex Volume();

    /// <summary>Unidade do cadastro em mililitros ("mL", "ML", "MILILITROS").</summary>
    public static bool IsMilliliter(string? unit) => unit is not null && FamilyMatching.UnitKey(unit) == "ML";

    /// <summary>
    /// Quantas unidades do cadastro cabem em uma unidade de origem: o preço da origem dividido por este número dá o preço
    /// por unidade do cadastro. Origem igual à do cadastro vale 1; sem unidade, o volume cadastrado (ou 1). Para produto em mL: litro vale 1.000;
    /// embalagem vale o volume escrito na própria unidade, senão o volume cadastrado, senão o único volume da descrição.
    /// Nula quando não há conversão segura. Fora do mL, mantém o preço como veio (comportamento anterior).
    /// </summary>
    public static decimal? Factor(string? sourceUnit, string itemUnit, string? itemName, decimal? millilitersPerPackage)
    {
        // Sem unidade declarada, vale a regra antiga: com volume cadastrado o preço é da embalagem.
        if (string.IsNullOrWhiteSpace(sourceUnit)) return millilitersPerPackage is > 0 ? millilitersPerPackage : 1m;
        if (FamilyMatching.SameUnit(sourceUnit, itemUnit)) return 1m;
        if (!IsMilliliter(itemUnit)) return 1m;
        if (FamilyMatching.UnitKey(sourceUnit) == "L") return 1000m;
        var written = Volumes(sourceUnit);
        if (written.Count > 0) return written[0];
        if (millilitersPerPackage is > 0) return millilitersPerPackage;
        var named = itemName is null ? [] : Volumes(itemName).Distinct().ToList();
        return named.Count == 1 ? named[0] : null;
    }

    /// <summary>
    /// Fator para comparar preços de notas: a mesma unidade do cadastro ou, em produto de mL, a embalagem com volume conhecido.
    /// Fora do mL, nota em outra unidade fica de fora: caixa não vira ampola.
    /// </summary>
    public static decimal? EntryFactor(string entryUnit, string itemUnit, string? itemName, decimal? millilitersPerPackage) =>
        FamilyMatching.SameUnit(entryUnit, itemUnit) ? 1m
            : IsMilliliter(itemUnit) ? Factor(entryUnit, itemUnit, itemName, millilitersPerPackage) : null;

    /// <summary>Volumes em mL escritos no texto, na ordem em que aparecem.</summary>
    public static List<decimal> Volumes(string text) => Volume().Matches(FamilyMatching.Normalize(text))
        .Select(m => Number(m.Groups[1].Value) * (m.Groups[2].Value == "ML" ? 1m : 1000m)).Where(v => v > 0).ToList();

    private static decimal Number(string value) =>
        decimal.Parse(value.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
}
