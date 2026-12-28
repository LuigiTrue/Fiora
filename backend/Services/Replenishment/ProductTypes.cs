using System.Globalization;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Services.Implementatios;
using Fiora.Services.Import;
using Fiora.Services.Intelligence;

namespace Fiora.Services.Replenishment;

/// <summary>
/// De onde veio o tipo: <c>Saved</c>, gravado em Configurações; <c>Species</c>, espécie do produto na posição de estoque do
/// MV; <c>Name</c>, regra pelo nome; <c>None</c>, sem sugestão.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<TypeBasis>))]
public enum TypeBasis { Saved, Species, Name, None }

/// <summary>Tipo e espécie sugeridos pelo Fiora quando ninguém gravou um.</summary>
public sealed record ProductTypeSuggestion(ProductKind? Kind, ProductSpecies? Species, TypeBasis Basis)
{
    /// <summary>Sugestão pelo nome, ou nenhuma: precisa de alguém que confirme.</summary>
    public bool Review => Basis is TypeBasis.Name or TypeBasis.None;
}

/// <summary>
/// Classificação em vigor: a gravada ou, sem ela, a sugestão. Produto com espécie marcada como fora da Reposição e o de
/// abastecimento direto no 997 ficam fora dela.
/// </summary>
/// <param name="OutBySpecies">Alguma das espécies está marcada como fora da Reposição, mesmo que as outras entrem.</param>
public sealed record ResolvedType(ProductKind? Kind, int? TypeId, int[] Species, TypeBasis Basis, bool OutBySpecies, bool DirectTo997)
{
    public bool Excluded => OutBySpecies || DirectTo997;
}

/// <summary>
/// Regras que sugerem o tipo do produto. A espécie do MV decide primeiro; sem ela, o nome. Produto com espécie do MV que não
/// diz o tipo (dieta, produto químico…) só recebe sugestão quando o nome traz um termo conhecido; sem espécie, o que não tem termo
/// nenhum fica como medicamento, a confirmar.
/// Soro é o medicamento cujo nome traz soro, cloreto de sódio, glicose, ringer, água destilada e afins com volume de
/// 100 mL ou mais: o frasco de 10 mL continua medicamento. Espécie só vale para medicamentos e soros.
/// </summary>
public static partial class ProductTypeRules
{
    /// <summary>Volume a partir do qual a solução vai para o grupo dos soros.</summary>
    public const decimal SolutionVolume = 100m;

    private static readonly string[] SolutionWords =
    [
        "SORO", "CLORETO DE SODIO", "NACL", "SF", "SG", "SGF", "FISIOLOGIC", "GLICOFISIOLOGIC", "GLICOSE", "GLICOSAD", "DEXTROSE",
        "RINGER", "AGUA DESTILADA", "AGUA BIDESTILADA", "AGUA PARA INJ", "AGUA P INJ", "AGUA ESTERIL", "MANITOL",
        "BICARBONATO DE SODIO", "PLASMA LYTE", "PLASMALYTE", "ISOFUNDIN", "POLIELETROLITIC",
    ];

    private static readonly string[] MaterialSpecies =
    [
        "MATERIA", "EQUIP", "CIRURGIA", "HIGIENE", "LIMPEZA", "EXPEDIENTE", "IMPRESSO", "LABORAT", "ORTOPED", "OPME", "ROUPARIA",
        "DESCARTAV",
    ];

    // Nome de material, pela palavra inicial de cada termo: " LUVA" acha "LUVAS", não "FLUVASTATINA".
    private static readonly string[] MaterialTerms =
    [
        "ABAIXADOR", "AGULHA", "ALGODAO", "APARELHO P TRICOTOMIA", "ATADURA", "AVENTAL", "BOLSA", "CAMPO", "CANULA", "CATETER",
        "COLETOR", "COMPRESSA", "CONECTOR", "CURATIVO", "DISPOSITIVO", "DRENO", "ELETRODO", "EQUIPO", "ESPARADRAPO", "EXTENSOR",
        "FIO ", "FIXADOR", "FRALDA", "GAZE", "LANCETA", "LAMINA", "LUVA", "MANTA", "MASCARA", "PAPEL", "SACO", "SCALP", "SERINGA",
        "SONDA", "TESTE RAPIDO", "TIRA TESTE", "TORNEIRA", "TRANSDUTOR", "TUBO",
    ];

    private static readonly string[] HighAlertTerms =
    [
        "ADRENALINA", "AMIODARONA", "DOBUTAMINA", "DOPAMINA", "ENOXAPARINA", "EPINEFRINA", "FENTANIL", "GLUCONATO DE CALCIO",
        "HEPARINA", "INSULINA", "KCL", "MORFINA", "NITROGLICERINA", "NITROPRUSSIATO", "NOREPINEFRINA", "POTASSIO",
        "SULFATO DE MAGNESIO",
    ];

    private static readonly string[] AntibioticTerms =
    [
        "AMICACINA", "AMOXICILINA", "AMPICILINA", "AZITROMICINA", "BENZILPENICILINA", "CEFA", "CEFEP", "CEFT", "CIPROFLOXACINO",
        "CLARITROMICINA", "CLINDAMICINA", "COLISTINA", "ERTAPENEM", "GENTAMICINA", "IMIPENEM", "LEVOFLOXACINO", "LINEZOLIDA",
        "MEROPENEM", "METRONIDAZOL", "MOXIFLOXACINO", "OXACILINA", "PIPERACILINA", "POLIMIXINA", "TAZOBACTAM", "TIGECICLINA",
        "VANCOMICINA",
    ];

    // Portaria 344: entorpecentes, psicotrópicos e outros de controle especial comuns no hospital. Vêm antes da alta
    // vigilância: morfina e fentanil estão nas duas listas e são controlados.
    private static readonly string[] ControlledTerms =
    [
        "MORFINA", "FENTANIL", "REMIFENTANIL", "SUFENTANIL", "ALFENTANIL", "METADONA", "TRAMADOL", "CODEINA", "PETIDINA",
        "MEPERIDINA", "OXICODONA", "BUPRENORFINA", "NALBUFINA", "HIDROMORFONA", "TAPENTADOL", "MIDAZOLAM", "DIAZEPAM",
        "CLONAZEPAM", "LORAZEPAM", "ALPRAZOLAM", "BROMAZEPAM", "CLOBAZAM", "NITRAZEPAM", "FLUNITRAZEPAM", "ZOLPIDEM",
        "FENOBARBITAL", "TIOPENTAL", "CETAMINA", "ESCETAMINA", "KETAMINA", "PROPOFOL", "ETOMIDATO", "DEXMEDETOMIDINA",
        "SEVOFLURANO", "ISOFLURANO", "DESFLURANO", "HALOPERIDOL", "DROPERIDOL", "CLORPROMAZINA", "LEVOMEPROMAZINA",
        "RISPERIDONA", "OLANZAPINA", "QUETIAPINA", "BIPERIDENO", "CARBAMAZEPINA", "OXCARBAZEPINA", "FENITOINA", "VALPRO",
        "DIVALPRO", "GABAPENTINA", "PREGABALINA", "TOPIRAMATO", "LAMOTRIGINA", "LEVETIRACETAM", "AMITRIPTILINA",
        "NORTRIPTILINA", "IMIPRAMINA", "CLOMIPRAMINA", "FLUOXETINA", "SERTRALINA", "PAROXETINA", "CITALOPRAM",
        "ESCITALOPRAM", "TRAZODONA", "VENLAFAXINA", "DULOXETINA", "BUPROPIONA", "MIRTAZAPINA", "LITIO", "METILFENIDATO",
        "MISOPROSTOL",
    ];

    private static readonly string[] AntifungalTerms =
    [
        "FLUCONAZOL", "ANFOTERICINA", "MICAFUNGINA", "CASPOFUNGINA", "ANIDULAFUNGINA", "VORICONAZOL", "ITRACONAZOL",
        "CETOCONAZOL", "MICONAZOL", "NISTATINA",
    ];

    private static readonly string[] AntiviralTerms =
        ["ACICLOVIR", "VALACICLOVIR", "GANCICLOVIR", "OSELTAMIVIR", "ZIDOVUDINA", "LAMIVUDINA", "TENOFOVIR", "REMDESIVIR"];

    [GeneratedRegex(@"[^A-Z0-9,.]+", RegexOptions.CultureInvariant)]
    private static partial Regex Separators();

    [GeneratedRegex(@"(?<![0-9.,])(\d+(?:[.,]\d+)*)\s*(ML|L|LT|LITRO|LITROS)(?![A-Z0-9])", RegexOptions.CultureInvariant)]
    private static partial Regex VolumePattern();

    [GeneratedRegex(@"\.(?=\d{3}(?!\d))", RegexOptions.CultureInvariant)]
    private static partial Regex ThousandDot();

    public static ProductTypeSuggestion Suggest(string name, ItemFamily? family = null)
    {
        var text = Text(name);
        var (kind, basis) = KindOf(text, family);
        var species = kind == ProductKind.Material ? null : SpeciesOf(text, family);
        return new(kind, species, basis);
    }

    /// <param name="outside">Espécies marcadas como fora da Reposição.</param>
    public static ResolvedType Resolve(ItemClassification? saved, string name, ItemFamily? family, bool directTo997,
        IReadOnlySet<int> outside)
    {
        if (saved != null)
        {
            var links = saved.SpeciesLinks.Select(l => l.SpeciesId).Order().ToArray();
            return new(saved.Kind, saved.TypeId ?? CatalogType.IdOf(saved.Kind), links, TypeBasis.Saved, links.Any(outside.Contains), directTo997);
        }
        var suggestion = Suggest(name, family);
        int[] species = suggestion.Species is ProductSpecies s ? [CatalogSpecies.IdOf(s)] : [];
        return new(suggestion.Kind, suggestion.Kind is ProductKind kind ? CatalogType.IdOf(kind) : null, species, suggestion.Basis,
            species.Any(outside.Contains), directTo997);
    }

    /// <summary>Nome de soro ou solução de grande volume, com 100 mL ou mais.</summary>
    public static bool IsSolution(string name) => IsSolutionText(Text(name));

    /// <summary>Maior volume escrito no nome, em mL ("500ML", "1.000 ML", "1L").</summary>
    public static decimal? Volume(string name) => VolumeOf(Text(name));

    public static bool LooksControlled(string name) => StartsAny(Text(name), ControlledTerms);

    private static (ProductKind?, TypeBasis) KindOf(string text, ItemFamily? family)
    {
        var solution = IsSolutionText(text);
        if (family != null)
        {
            var species = Text(StockPositionCsvReader.NameOf(family.Species));
            // Bens permanentes não são consumo.
            if (species.Contains(" PERMANENTE")) return (null, TypeBasis.None);
            if (OfMv(species, Text(family.Class + " " + family.Subclass)) is ProductKind kind)
                return kind == ProductKind.Medication && solution ? (ProductKind.Solution, TypeBasis.Name) : (kind, TypeBasis.Species);
        }
        if (solution) return (ProductKind.Solution, TypeBasis.Name);
        // "SERINGA P/ INSULINA" traz os dois: vale o remédio, como sempre valeu na sugestão.
        if (SpeciesOf(text, null) != null) return (ProductKind.Medication, TypeBasis.Name);
        if (StartsAny(text, MaterialTerms)) return (ProductKind.Material, TypeBasis.Name);
        // Dieta e fórmula não são de nenhum dos três tipos: alguém precisa escolher.
        return family == null && !StartsAny(text, ["DIETA", "FORMULA", "NUTRICAO"]) ? (ProductKind.Medication, TypeBasis.Name) : (null, TypeBasis.None);
    }

    /// <summary>A espécie do MV diz o tipo do produto (medicamento, soro ou material).</summary>
    public static bool Recognizes(string species, string classe, string subclass) =>
        Text(StockPositionCsvReader.NameOf(species)) is var text && !text.Contains(" PERMANENTE") && OfMv(text, Text(classe + " " + subclass)) != null;

    /// <summary>Setor que a espécie do MV indica: subclasse de hemodiálise ou espécie de nutrição. Vazio nas demais.</summary>
    public static PurchaseStockRole? SectorOf(string species, string subclass)
    {
        var name = Text(StockPositionCsvReader.NameOf(species));
        return name.Contains(" PERMANENTE") ? null
            : Text(subclass).Contains(" HEMODIALISE") ? PurchaseStockRole.Hemodialysis
            : StartsAny(name, ["NUTRICAO", "DIETA"]) ? PurchaseStockRole.Nutrition : null;
    }

    private static ProductKind? OfMv(string species, string groups) =>
        SolutionGroup(species) || SolutionGroup(groups) ? ProductKind.Solution
        : species.Contains(" MEDICAMENTO") ? ProductKind.Medication
        : StartsAny(species, MaterialSpecies) ? ProductKind.Material : null;

    private static ProductSpecies? SpeciesOf(string text, ItemFamily? family)
    {
        var groups = family == null ? " " : Text(family.Class + " " + family.Subclass);
        if (StartsAny(text, ControlledTerms) || StartsAny(groups, ["PSICOTROP", "CONTROLAD", "ENTORPEC", "PORTARIA 344"]))
            return ProductSpecies.Controlled;
        // Os termos valem também no meio da palavra: "DICLOXACILINA", "NORADRENALINA".
        var highAlert = HighAlertTerms.Any(text.Contains);
        if (!highAlert && AntibioticTerms.Any(text.Contains) || groups.Contains(" ANTIBIOT")) return ProductSpecies.Antibiotic;
        if (StartsAny(groups, ["ANTIFUNG", "ANTIMICOT"]) || StartsAny(text, AntifungalTerms)) return ProductSpecies.Antifungal;
        if (groups.Contains(" ANTIVIR") || StartsAny(text, AntiviralTerms)) return ProductSpecies.Antiviral;
        return highAlert ? ProductSpecies.HighAlert : null;
    }

    private static bool SolutionGroup(string text) =>
        text.Contains(" SORO") || text.Contains(" GRANDE VOLUME") || text.Contains(" SOLUC") && text.Contains(" PARENTER");

    private static bool IsSolutionText(string text) => StartsAny(text, SolutionWords) && VolumeOf(text) >= SolutionVolume;

    private static decimal? VolumeOf(string text)
    {
        decimal? largest = null;
        foreach (Match match in VolumePattern().Matches(text))
        {
            var liters = match.Groups[2].Value != "ML";
            var number = liters ? match.Groups[1].Value : ThousandDot().Replace(match.Groups[1].Value, "");
            if (!decimal.TryParse(number.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value))
                continue;
            var milliliters = liters ? value * 1000 : value;
            if (largest == null || milliliters > largest) largest = milliliters;
        }
        return largest;
    }

    /// <summary>Algum termo começa uma palavra do texto (" FENTANIL" acha "FENTANILA", não "REMIFENTANIL").</summary>
    private static bool StartsAny(string text, IEnumerable<string> terms) => terms.Any(t => text.Contains(" " + t, StringComparison.Ordinal));

    /// <summary>Maiúsculas sem acento, só letras, dígitos, vírgula e ponto, com um espaço nas pontas para casar palavras.</summary>
    internal static string Text(string value) => " " + Separators().Replace(CsvReportFormat.Label(value), " ").Trim() + " ";
}

/// <summary>Leitura da classificação em vigor. A gravação fica em <see cref="ProductCatalogService"/>.</summary>
public static class ProductTypeService
{
    /// <summary>Tipo em vigor de cada produto: o gravado ou a sugestão.</summary>
    public static async Task<Dictionary<int, ResolvedType>> ResolveAsync(AppDbContext db, IReadOnlyCollection<int> items, CancellationToken token)
    {
        if (items.Count == 0) return [];
        var ids = items.ToArray();
        var rows = await db.Items.AsNoTracking().Where(i => ids.Contains(i.Id)).Select(i => new { i.Id, i.Name }).ToListAsync(token);
        var saved = await db.ItemClassifications.AsNoTracking().Include(c => c.SpeciesLinks).Where(c => ids.Contains(c.ItemId)).ToDictionaryAsync(c => c.ItemId, token);
        var outside = await OutsideAsync(db, token);
        var direct = await DirectAsync(db, ids, token);
        var families = await FamiliesAsync(db, ids, token);
        return rows.ToDictionary(i => i.Id, i => ProductTypeRules.Resolve(saved.GetValueOrDefault(i.Id), i.Name,
            families.GetValueOrDefault(i.Id), direct.Contains(i.Id), outside));
    }

    /// <summary>
    /// Classificação de cada família, pelo mestre. Vale a do produto com a melhor fonte (gravado, espécie do MV, nome) e, no
    /// empate, a do mestre: ele pode não estar na posição de estoque do MV, e o filho está. Vazia quando ninguém tem tipo.
    /// </summary>
    public static async Task<Dictionary<int, ResolvedType?>> FamilyTypesAsync(AppDbContext db, ProductFamilies families, IReadOnlyCollection<int> masters, CancellationToken token)
    {
        var types = await ResolveAsync(db, [.. masters.SelectMany(families.MembersOf).Distinct()], token);
        return masters.Distinct().ToDictionary(m => m, m => OfFamily(types, families, m));
    }

    /// <summary>Base do tipo de cada família, pela regra de <see cref="FamilyTypesAsync"/>.</summary>
    public static async Task<Dictionary<int, ProductKind?>> FamilyKindsAsync(AppDbContext db, ProductFamilies families, IReadOnlyCollection<int> masters, CancellationToken token)
        => (await FamilyTypesAsync(db, families, masters, token)).ToDictionary(t => t.Key, t => t.Value?.Kind);

    /// <summary>Nome de cada tipo cadastrado, ativo ou não, que o usuário pode ver.</summary>
    public static Task<Dictionary<int, string>> NamesAsync(AppDbContext db, CancellationToken token) =>
        db.Set<CatalogType>().AsNoTracking().ToDictionaryAsync(t => t.Id, t => t.Name, token);

    /// <summary>Classificação que vale para o mestre, pela regra de <see cref="FamilyTypesAsync"/>. Vazia quando ninguém da família tem tipo.</summary>
    public static ResolvedType? OfFamily(IReadOnlyDictionary<int, ResolvedType> types, ProductFamilies families, int master) =>
        families.MembersOf(master).Where(id => types.GetValueOrDefault(id)?.Kind != null)
            .OrderBy(id => types[id].Basis).ThenBy(id => id != master).Select(id => types[id]).FirstOrDefault();

    /// <summary>Espécies marcadas como fora da Reposição.</summary>
    private static async Task<HashSet<int>> OutsideAsync(AppDbContext db, CancellationToken token) =>
        (await db.Set<CatalogSpecies>().Where(s => !s.InReplenishment).Select(s => s.Id).ToListAsync(token)).ToHashSet();

    private static async Task<HashSet<int>> DirectAsync(AppDbContext db, int[]? ids, CancellationToken token)
    {
        var rules = db.Set<StockExportRule>().Where(r => r.DirectTo997 == true);
        if (ids != null) rules = rules.Where(r => ids.Contains(r.ItemId));
        return (await rules.Select(r => r.ItemId).ToListAsync(token)).ToHashSet();
    }

    /// <summary>Espécie, classe e subclasse de cada produto na posição de estoque mais recente em que ele aparece.</summary>
    internal static async Task<Dictionary<int, ItemFamily>> FamiliesAsync(AppDbContext db, int[]? ids, CancellationToken token)
    {
        var lines = from l in db.Set<StockPositionLine>()
                    join i in db.Set<StockPositionImport>() on l.ImportId equals i.Id
                    where l.ItemId != null
                    select new { ItemId = l.ItemId!.Value, i.PositionDate, l.Species, l.Class, l.Subclass };
        if (ids != null) lines = lines.Where(l => ids.Contains(l.ItemId));
        var latest = lines.GroupBy(l => l.ItemId).Select(g => new { ItemId = g.Key, PositionDate = g.Max(l => l.PositionDate) });
        var rows = await (from l in lines
                          join m in latest on new { l.ItemId, l.PositionDate } equals new { m.ItemId, m.PositionDate }
                          select l).AsNoTracking().ToListAsync(token);
        return rows.GroupBy(r => r.ItemId).ToDictionary(g => g.Key, g =>
        {
            var r = g.OrderBy(x => x.Species, StringComparer.Ordinal).First();
            return new ItemFamily(r.PositionDate, r.Species, r.Class, r.Subclass);
        });
    }
}
