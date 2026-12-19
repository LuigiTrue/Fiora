using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Fiora.Models.Analytics;

/// <summary>Produto candidato a uma família: só o que o cadastro do Soul MV traz.</summary>
public sealed record FamilyCandidate(int Id, string Code, string Name, string Unit);

/// <summary>Par filho → mestre sugerido pelo vinculador, com a evidência que a pessoa confere antes de confirmar.</summary>
public sealed record FamilyMatch(int ItemId, int MasterItemId, bool High, string Evidence);

/// <summary>
/// Vinculador sugerido de famílias Mestre/Filho. Nenhum relatório traz o código do mestre, só a descrição, que termina
/// com "(M)" no cadastro mestre. A descrição é normalizada (sem "(M)", acentos, pontuação e espaços duplos) e o filho é
/// sugerido quando traz o princípio ativo, a concentração e a forma do mestre, na mesma unidade. Unidade incompatível
/// nunca vincula. É o único lugar do código que interpreta o sufixo "(M)".
/// </summary>
public static partial class FamilyMatching
{
    [GeneratedRegex(@"\(\s*M\s*\)\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MasterSuffix();

    [GeneratedRegex(@"(\d+(?:[.,]\d+)?)\s*(MCG|MG|G|ML|L|UI|U|MEQ|MMOL|%)(?:\s*/\s*(\d+(?:[.,]\d+)?)?\s*(MCG|MG|G|ML|L|UI|U|MEQ|MMOL|%|H))?(?![A-Z])",
        RegexOptions.CultureInvariant)]
    private static partial Regex Dose();

    [GeneratedRegex(@"[^A-Z0-9/%.,]+", RegexOptions.CultureInvariant)]
    private static partial Regex Separators();

    /// <summary>Formas farmacêuticas e apresentações com os sinônimos usados no cadastro.</summary>
    private static readonly Dictionary<string, string> Forms = new(StringComparer.Ordinal)
    {
        ["AMP"] = "AMP", ["AMPOLA"] = "AMP", ["AMPOLAS"] = "AMP",
        ["FA"] = "FA", ["F/A"] = "FA",
        ["FR"] = "FR", ["FRS"] = "FR", ["FRASCO"] = "FR", ["FRASCOS"] = "FR",
        ["CP"] = "CP", ["CPR"] = "CP", ["COMP"] = "CP", ["COMPRIMIDO"] = "CP", ["COMPRIMIDOS"] = "CP",
        ["CAP"] = "CAPS", ["CAPS"] = "CAPS", ["CAPSULA"] = "CAPS", ["CAPSULAS"] = "CAPS",
        ["INJ"] = "INJ", ["INJETAVEL"] = "INJ",
        ["SOL"] = "SOL", ["SOLUCAO"] = "SOL",
        ["SUSP"] = "SUSP", ["SUSPENSAO"] = "SUSP",
        ["XPE"] = "XPE", ["XAROPE"] = "XPE",
        ["POM"] = "POM", ["POMADA"] = "POM",
        ["CREME"] = "CREME", ["CR"] = "CREME",
        ["GTS"] = "GTS", ["GOTAS"] = "GTS",
        ["BOLSA"] = "BOLSA", ["BOLS"] = "BOLSA",
        ["ENV"] = "ENV", ["ENVELOPE"] = "ENV", ["SACHE"] = "ENV",
        ["SPRAY"] = "SPRAY", ["AEROSSOL"] = "SPRAY",
        ["SUPOS"] = "SUPOS", ["SUPOSITORIO"] = "SUPOS",
        ["ADES"] = "ADES", ["ADESIVO"] = "ADES",
        ["PO"] = "PO", ["LIOF"] = "PO", ["LIOFILIZADO"] = "PO",
    };

    /// <summary>Tamanhos de vestuário e materiais: "(M)" também é o tamanho médio, então nunca decide sozinho.</summary>
    private static readonly HashSet<string> Sizes = new(StringComparer.Ordinal) { "PP", "P", "M", "G", "GG", "XG", "EG", "XGG", "EXG", "RN" };

    /// <summary>Unidades de estoque equivalentes no cadastro do Soul MV.</summary>
    private static readonly Dictionary<string, string> Units = new(StringComparer.Ordinal)
    {
        ["UN"] = "UN", ["UND"] = "UN", ["UNID"] = "UN", ["UNIDADE"] = "UN", ["UNIDADES"] = "UN", ["UNI"] = "UN", ["PC"] = "UN", ["PECA"] = "UN",
        ["AMP"] = "AMP", ["AMPOLA"] = "AMP",
        ["FR"] = "FR", ["FRS"] = "FR", ["FRASCO"] = "FR",
        ["FA"] = "FA", ["F/A"] = "FA", ["FRASCOAMPOLA"] = "FA",
        ["CP"] = "CP", ["CPR"] = "CP", ["COMP"] = "CP", ["COMPRIMIDO"] = "CP",
        ["CAP"] = "CAPS", ["CAPS"] = "CAPS", ["CAPSULA"] = "CAPS",
        ["CX"] = "CX", ["CAIXA"] = "CX",
        ["PCT"] = "PCT", ["PACOTE"] = "PCT",
        ["BOLSA"] = "BOLSA", ["BOL"] = "BOLSA",
        ["ENV"] = "ENV", ["ENVELOPE"] = "ENV",
        ["TB"] = "TB", ["TUBO"] = "TB", ["BISNAGA"] = "TB",
        ["ML"] = "ML", ["MILILITRO"] = "ML", ["MILILITROS"] = "ML", ["L"] = "L", ["LT"] = "L", ["LITRO"] = "L", ["LITROS"] = "L",
        ["G"] = "G", ["GR"] = "G", ["KG"] = "KG",
        ["RL"] = "RL", ["ROLO"] = "RL",
        ["PAR"] = "PAR", ["GL"] = "GL", ["GALAO"] = "GL",
    };

    public static bool IsMaster(string name) => MasterSuffix().IsMatch(name);

    /// <summary>Descrição sem "(M)", sem acentos e pontuação, em maiúsculas e com espaços simples.</summary>
    public static string Normalize(string name)
    {
        var text = MasterSuffix().Replace(name, " ");
        var decomposed = text.Normalize(NormalizationForm.FormD);
        var plain = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) plain.Append(c);
        var upper = plain.ToString().Normalize(NormalizationForm.FormC).ToUpperInvariant();
        return string.Join(' ', Separators().Replace(upper, " ").Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(t => t.Trim('.', ',')).Where(t => t.Length > 0));
    }

    /// <summary>Unidade canônica, ou a própria unidade normalizada quando não há sinônimo conhecido.</summary>
    public static string UnitKey(string unit)
    {
        var key = Normalize(unit).Replace(" ", "");
        return Units.GetValueOrDefault(key, key);
    }

    public static bool SameUnit(string a, string b) => UnitKey(a) is { Length: > 0 } x && x == UnitKey(b);

    /// <summary>
    /// Dose em três dimensões: quantidade absoluta (mg, UI…), volume (mL) e concentração (mg/mL, %). "10MG/2ML" vale
    /// 10 mg, 2 mL e 5 mg/mL; "5MG/ML 2ML" chega ao mesmo trio. Massa vai para mg e volume para mL antes de comparar.
    /// </summary>
    public sealed record Strength(IReadOnlySet<string> Amounts, IReadOnlySet<string> Volumes, IReadOnlySet<string> Ratios)
    {
        public bool IsEmpty => Amounts.Count == 0 && Volumes.Count == 0 && Ratios.Count == 0;
        public IEnumerable<string> All => Amounts.Concat(Ratios).Concat(Volumes);
    }

    /// <summary>Princípio, dose, forma e tamanho lidos da descrição normalizada.</summary>
    public sealed record Key(IReadOnlyList<string> Principle, IReadOnlySet<string> Tokens, Strength Strength,
        IReadOnlySet<string> Forms, IReadOnlySet<string> Sizes);

    /// <summary>Embalagens primárias. Conflito de forma só vale dentro da mesma classe: AMP não contradiz INJ.</summary>
    private static readonly HashSet<string> Containers = new(StringComparer.Ordinal) { "AMP", "FA", "FR", "BOLSA", "ENV" };

    public static Key Parse(string name)
    {
        var text = Normalize(name);
        var tokens = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var principle = tokens.TakeWhile(t => !t.Any(char.IsDigit) && !Forms.ContainsKey(t)).Where(t => t.Length > 1).ToList();
        return new(principle, tokens.ToHashSet(StringComparer.Ordinal), ReadStrength(text),
            tokens.Where(Forms.ContainsKey).Select(t => Forms[t]).ToHashSet(StringComparer.Ordinal),
            tokens.Where(Sizes.Contains).ToHashSet(StringComparer.Ordinal));
    }

    private static (decimal Value, string Unit) Canonical(decimal value, string unit) => unit switch
    {
        "G" => (value * 1000, "MG"), "MCG" => (value / 1000, "MG"), "L" => (value * 1000, "ML"), _ => (value, unit)
    };

    private static Strength ReadStrength(string text)
    {
        var amounts = new List<(decimal Value, string Unit)>();
        var volumes = new List<(decimal Value, string Unit)>();
        var ratios = new List<(decimal Value, string Unit, string Per)>();
        foreach (Match m in Dose().Matches(text))
        {
            var (amount, unit) = Canonical(Number(m.Groups[1].Value), m.Groups[2].Value);
            if (m.Groups[4].Success)
            {
                var (per, perUnit) = Canonical(m.Groups[3].Success ? Number(m.Groups[3].Value) : 1m, m.Groups[4].Value);
                if (m.Groups[3].Success)
                {
                    amounts.Add((amount, unit));
                    volumes.Add((per, perUnit));
                }
                if (per > 0) ratios.Add((amount / per, unit, perUnit));
            }
            else if (unit == "ML") volumes.Add((amount, unit));
            else if (unit == "%") ratios.Add((amount, unit, ""));
            else amounts.Add((amount, unit));
        }
        // Completa o trio quando a descrição traz só duas partes: "10MG 2ML" ou "5MG/ML 2ML".
        if (amounts.Count == 1 && volumes.Count == 1 && ratios.Count == 0 && volumes[0].Value > 0)
            ratios.Add((amounts[0].Value / volumes[0].Value, amounts[0].Unit, volumes[0].Unit));
        if (amounts.Count == 0 && volumes.Count == 1 && ratios.Count == 1 && ratios[0].Per == volumes[0].Unit)
            amounts.Add((ratios[0].Value * volumes[0].Value, ratios[0].Unit));
        return new(amounts.Select(a => Format(a.Value) + a.Unit).ToHashSet(StringComparer.Ordinal),
            volumes.Select(v => Format(v.Value) + v.Unit).ToHashSet(StringComparer.Ordinal),
            ratios.Select(r => Format(r.Value) + r.Unit + (r.Per.Length > 0 ? "/" + r.Per : "")).ToHashSet(StringComparer.Ordinal));
    }

    /// <summary>Compara uma dimensão da dose: conflito quando os dois informam e o filho não contém o mestre.</summary>
    private static (bool Conflict, bool Shared, bool Extra, bool Missing) Compare(IReadOnlySet<string> master, IReadOnlySet<string> child) =>
        master.Count > 0 && child.Count > 0
            ? (!master.IsSubsetOf(child), master.IsSubsetOf(child), child.Count > master.Count, false)
            : (false, false, child.Count > 0, master.Count > 0);

    private static bool FormConflict(IReadOnlySet<string> master, IReadOnlySet<string> child, bool containers)
    {
        var a = master.Where(f => Containers.Contains(f) == containers).ToHashSet(StringComparer.Ordinal);
        var b = child.Where(f => Containers.Contains(f) == containers).ToHashSet(StringComparer.Ordinal);
        return a.Count > 0 && b.Count > 0 && !a.Overlaps(b);
    }

    /// <summary>
    /// Avalia o filho para o mestre. Nulo quando não serve: unidade diferente, princípio ausente, dose do mestre ausente
    /// no filho, forma conflitante ou tamanho que o mestre não traz. "Alta" quando princípio, doses e forma coincidem.
    /// </summary>
    public static FamilyMatch? Score(FamilyCandidate master, FamilyCandidate child)
    {
        if (master.Id == child.Id || IsMaster(child.Name) || !IsMaster(master.Name) || !SameUnit(master.Unit, child.Unit)) return null;
        var m = Parse(master.Name);
        var c = Parse(child.Name);
        if (m.Principle.Count == 0 || c.Principle.Count == 0 || m.Principle[0] != c.Principle[0]) return null;
        if (!m.Principle.All(c.Tokens.Contains)) return null;
        var dimensions = new[]
        {
            Compare(m.Strength.Amounts, c.Strength.Amounts), Compare(m.Strength.Volumes, c.Strength.Volumes),
            Compare(m.Strength.Ratios, c.Strength.Ratios)
        };
        // Dose diferente nunca vincula (15 mg/3 mL não é 10 mg/2 mL); mestre com dose exige ao menos uma dimensão em comum.
        if (dimensions.Any(d => d.Conflict) || (!m.Strength.IsEmpty && !dimensions.Any(d => d.Shared))) return null;
        if (FormConflict(m.Forms, c.Forms, containers: true) || FormConflict(m.Forms, c.Forms, containers: false)) return null;
        if (c.Sizes.Except(m.Sizes).Any()) return null;
        var extra = dimensions.Any(d => d.Extra);
        var missing = dimensions.Any(d => d.Missing);
        var formMatch = m.Forms.Count == 0 || m.Forms.IsSubsetOf(c.Forms);
        var high = formMatch && !extra && !missing && !m.Strength.IsEmpty;
        var evidence = new List<string> { "princípio " + string.Join(' ', m.Principle) };
        if (!m.Strength.IsEmpty) evidence.Add("dose " + string.Join(" + ", m.Strength.All));
        if (m.Forms.Count > 0) evidence.Add(formMatch ? "forma " + string.Join(' ', m.Forms) : "forma a conferir");
        evidence.Add("unidade " + UnitKey(master.Unit));
        if (extra || missing) evidence.Add("apresentação do filho a conferir");
        return new(child.Id, master.Id, high, string.Join(" · ", evidence));
    }

    /// <summary>
    /// Sugere um mestre para cada produto sem família. Pares já decididos (confirmados ou recusados) ficam de fora, assim
    /// como filhos já vinculados, que não podem ser mestres. Quando dois mestres empatam, os dois aparecem para a pessoa
    /// escolher.
    /// </summary>
    public static List<FamilyMatch> Suggest(IReadOnlyList<FamilyCandidate> items, ISet<(int Item, int Master)> decided,
        ISet<int> children)
    {
        var masters = items.Where(i => IsMaster(i.Name)).ToList();
        if (masters.Count == 0) return [];
        var byPrinciple = masters.Select(m => (Master: m, Key: Parse(m.Name))).Where(m => m.Key.Principle.Count > 0)
            .ToLookup(m => m.Key.Principle[0]);
        var result = new List<FamilyMatch>();
        foreach (var child in items)
        {
            if (children.Contains(child.Id) || IsMaster(child.Name)) continue;
            var principle = Parse(child.Name).Principle;
            if (principle.Count == 0) continue;
            var options = byPrinciple[principle[0]]
                .Where(m => !decided.Contains((child.Id, m.Master.Id)) && !children.Contains(m.Master.Id))
                .Select(m => Score(m.Master, child)).OfType<FamilyMatch>()
                .OrderByDescending(x => x.High).ToList();
            if (options.Count == 0) continue;
            var best = options[0].High;
            result.AddRange(options.Where(o => o.High == best));
        }
        return result;
    }

    /// <summary>Número pt-BR: vírgula decimal; ponto como milhar só no formato 1.000.</summary>
    private static decimal Number(string value)
    {
        var text = value.Contains(',') ? value.Replace(".", "").Replace(',', '.')
            : Regex.IsMatch(value, @"^\d{1,3}(\.\d{3})+$") ? value.Replace(".", "") : value;
        return decimal.Parse(text, NumberStyles.Number, CultureInfo.InvariantCulture);
    }

    private static string Format(decimal value) => decimal.Round(value, 4).ToString("0.####", CultureInfo.InvariantCulture);
}
