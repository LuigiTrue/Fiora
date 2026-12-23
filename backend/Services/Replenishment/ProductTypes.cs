using System.Globalization;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain;
using Fiora.Domain.Entities;
using Fiora.Models.Purchasing;
using Fiora.Services.Implementatios;
using Fiora.Services.Import;
using Fiora.Services.Intelligence;

namespace Fiora.Services.Replenishment;

/// <summary>
/// De onde veio o tipo: <c>Saved</c>, gravado em Configurações; <c>Species</c>, espécie do produto na posição de estoque do
/// MV; <c>Catalog</c>, categoria do catálogo; <c>Name</c>, regra pelo nome; <c>None</c>, sem sugestão.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<TypeBasis>))]
public enum TypeBasis { Saved, Species, Catalog, Name, None }

/// <summary>Tipo e espécie sugeridos pelo Fiora quando ninguém gravou um.</summary>
public sealed record ProductTypeSuggestion(ProductKind? Kind, ProductSpecies? Species, TypeBasis Basis)
{
    /// <summary>Sugestão pelo nome, ou nenhuma: precisa de alguém que confirme.</summary>
    public bool Review => Basis is TypeBasis.Name or TypeBasis.None;
}

/// <summary>Tipo em vigor: o gravado ou, sem ele, a sugestão. Controlados e abastecimento direto no 997 ficam fora da reposição.</summary>
public sealed record ResolvedType(ProductKind? Kind, ProductSpecies? Species, TypeBasis Basis, bool DirectTo997)
{
    public bool Excluded => Species == ProductSpecies.Controlled || DirectTo997;
}

/// <summary>
/// Regras que sugerem o tipo do produto. A espécie do MV decide primeiro; depois a categoria do catálogo; por fim o nome.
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

    // Portaria 344: entorpecentes, psicotrópicos e outros de controle especial comuns no hospital. O catálogo marca morfina
    // e fentanil como alta vigilância antes de controlado; aqui a lista os traz de volta para fora da reposição.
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

    public static ProductTypeSuggestion Suggest(string name, ItemType type, ItemFamily? family = null)
    {
        var text = Text(name);
        var (kind, basis) = KindOf(text, type, family);
        var species = kind == ProductKind.Material ? null : SpeciesOf(name, text, type, family);
        return new(kind, species, basis);
    }

    public static ResolvedType Resolve(ItemClassification? saved, string name, ItemType type, ItemFamily? family, bool directTo997)
    {
        if (saved != null) return new(saved.Kind, saved.Species, TypeBasis.Saved, directTo997);
        var suggestion = Suggest(name, type, family);
        return new(suggestion.Kind, suggestion.Species, suggestion.Basis, directTo997);
    }

    /// <summary>Nome de soro ou solução de grande volume, com 100 mL ou mais.</summary>
    public static bool IsSolution(string name) => IsSolutionText(Text(name));

    /// <summary>Maior volume escrito no nome, em mL ("500ML", "1.000 ML", "1L").</summary>
    public static decimal? Volume(string name) => VolumeOf(Text(name));

    public static bool LooksControlled(string name) => StartsAny(Text(name), ControlledTerms);

    private static (ProductKind?, TypeBasis) KindOf(string text, ItemType type, ItemFamily? family)
    {
        var solution = IsSolutionText(text);
        if (family != null)
        {
            var species = Text(StockPositionCsvReader.NameOf(family.Species));
            var groups = Text(family.Class + " " + family.Subclass);
            // Bens permanentes não são consumo.
            if (species.Contains(" PERMANENTE")) return (null, TypeBasis.None);
            if (SolutionGroup(species) || SolutionGroup(groups)) return (ProductKind.Solution, TypeBasis.Species);
            if (species.Contains(" MEDICAMENTO"))
                return solution ? (ProductKind.Solution, TypeBasis.Name) : (ProductKind.Medication, TypeBasis.Species);
            if (StartsAny(species, MaterialSpecies)) return (ProductKind.Material, TypeBasis.Species);
        }
        if (solution) return (ProductKind.Solution, TypeBasis.Name);
        return type switch
        {
            ItemType.MedicationsAndPharmaceuticalSolutions => (ProductKind.Medication, TypeBasis.Catalog),
            >= ItemType.MedicalSupplies and <= ItemType.HospitalLinenAndClothing => (ProductKind.Material, TypeBasis.Catalog),
            >= ItemType.AntisepsisAndPersonalHygiene and <= ItemType.HemodialysisDevicesAndSupplies => (ProductKind.Material, TypeBasis.Catalog),
            ItemType.Material => (ProductKind.Material, TypeBasis.Name),
            ItemType.CommonMedication or ItemType.Antibiotic or ItemType.HighAlertMedication or ItemType.Controlled =>
                (ProductKind.Medication, TypeBasis.Name),
            _ => (null, TypeBasis.None),
        };
    }

    private static ProductSpecies? SpeciesOf(string name, string text, ItemType type, ItemFamily? family)
    {
        var groups = family == null ? " " : Text(family.Class + " " + family.Subclass);
        var byName = ItemTypeClassifier.Classify(name);
        if (type == ItemType.Controlled || byName == ItemType.Controlled || StartsAny(text, ControlledTerms) ||
            StartsAny(groups, ["PSICOTROP", "CONTROLAD", "ENTORPEC", "PORTARIA 344"]))
            return ProductSpecies.Controlled;
        if (type == ItemType.Antibiotic || byName == ItemType.Antibiotic || groups.Contains(" ANTIBIOT")) return ProductSpecies.Antibiotic;
        if (StartsAny(groups, ["ANTIFUNG", "ANTIMICOT"]) || StartsAny(text, AntifungalTerms)) return ProductSpecies.Antifungal;
        if (groups.Contains(" ANTIVIR") || StartsAny(text, AntiviralTerms)) return ProductSpecies.Antiviral;
        if (type == ItemType.HighAlertMedication || byName == ItemType.HighAlertMedication) return ProductSpecies.HighAlert;
        return null;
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

/// <summary>Produto na tela Tipos de produto.</summary>
/// <param name="Stocks">Estoques vinculados, padrão primeiro.</param>
/// <param name="Family">Espécie do produto na posição de estoque mais recente do MV, sem o código.</param>
/// <param name="Suggestion">O que o Fiora sugere sem nada gravado; com tipo gravado, serve de referência.</param>
public sealed record ProductTypeRow(int ItemId, string Code, string Name, string Unit, ProductKind? Kind, ProductSpecies? Species,
    TypeBasis Basis, bool Review, ProductTypeSuggestion Suggestion, string[] Stocks, bool DirectTo997, string? Family,
    string? UpdatedBy, DateTimeOffset? UpdatedAt);
/// <summary>Listas da tela Tipos de produto: a confirmar, com tipo gravado, fora da reposição e todos.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ProductTypeView>))]
public enum ProductTypeView { Review, Saved, Excluded, All }
/// <summary>Quantos produtos de cada tipo entram na reposição, quantos ficam fora e quantos faltam confirmar.</summary>
public sealed record ProductTypeCounts(int Medications, int Solutions, int Materials, int Excluded, int Review);
/// <summary>Trecho da lista pedida, com as contagens completas.</summary>
/// <param name="View">Lista mostrada, útil quando a tela não pediu nenhuma.</param>
/// <param name="Total">Quantos produtos a lista tem com a busca.</param>
/// <param name="Scope">Quantos produtos há nos estoques da reposição ou, com o catálogo, ao todo.</param>
/// <param name="Confirmable">Na lista a confirmar, todos os que têm sugestão de tipo, para gravar de uma vez exatamente o que foi contado.</param>
public sealed record ProductTypePage(ProductTypeView View, ProductTypeRow[] Products, int Total, int Scope, int[] Confirmable,
    ProductTypeCounts Counts, bool Editable);
public sealed record ProductTypeCatalog(ProductTypeRow[] Products, bool Editable)
{
    private static bool InSupply(ProductTypeRow p) => p.Stocks.Any(SupplyLocations.Includes);
    /// <summary>Controlados e itens de abastecimento direto no 997 não passam pelo Fracionamento.</summary>
    private static bool Excluded(ProductTypeRow p) => p.Species == ProductSpecies.Controlled || p.DirectTo997;

    public ProductTypePage Page(ProductTypeView? asked, bool catalog, string? search, int limit)
    {
        var scope = catalog ? Products : Products.Where(InSupply).ToArray();
        var view = asked ?? (scope.Any(p => p.Review) ? ProductTypeView.Review : ProductTypeView.All);
        var rank = ProductSheetService.Ranker(search ?? "");
        var rows = scope.Where(p => view switch
        {
            ProductTypeView.Review => p.Review,
            ProductTypeView.Saved => p.Basis == TypeBasis.Saved,
            ProductTypeView.Excluded => Excluded(p),
            _ => true,
        } && (string.IsNullOrWhiteSpace(search) || rank(p.Code, p.Name) != null)).ToArray();
        int Count(ProductKind kind) => scope.Count(p => p.Kind == kind && !Excluded(p));
        return new(view, rows.Take(limit).ToArray(), rows.Length, scope.Length,
            view == ProductTypeView.Review ? rows.Where(p => p.Kind != null).Select(p => p.ItemId).ToArray() : [],
            new(Count(ProductKind.Medication), Count(ProductKind.Solution), Count(ProductKind.Material), scope.Count(Excluded), scope.Count(p => p.Review)),
            Editable);
    }
}
/// <summary>Tipo e espécie a gravar. Tipo vazio apaga o que foi gravado e volta à sugestão.</summary>
public sealed record ProductTypeInput(ProductKind? Kind, ProductSpecies? Species);
/// <summary>Produtos cuja sugestão vira tipo gravado, como "Confirmar sugestões" na tela.</summary>
public sealed record ProductTypeConfirmation(int[]? ItemIds);

public sealed class ProductTypeService(IDbContextFactory<AppDbContext> factory, TimeProvider clock)
{
    public async Task<ProductTypeCatalog> ReadAsync(bool editable, CancellationToken token)
    {
        await using var db = await factory.CreateDbContextAsync(token);
        var items = await db.Items.AsNoTracking().Where(i => i.IsActive || db.ItemClassifications.Any(c => c.ItemId == i.Id))
            .OrderBy(i => i.Name).ThenBy(i => i.Code).Select(i => new { i.Id, i.Code, i.Name, i.Unit, i.ItemType }).ToListAsync(token);
        var saved = await db.ItemClassifications.AsNoTracking().ToDictionaryAsync(c => c.ItemId, token);
        var direct = await DirectAsync(db, null, token);
        var links = (await StockLinks.ReadAsync(db, token)).ToLookup(l => l.ItemId);
        var families = await FamiliesAsync(db, null, token);
        var rows = items.Select(i =>
        {
            var family = families.GetValueOrDefault(i.Id);
            var suggestion = ProductTypeRules.Suggest(i.Name, i.ItemType, family);
            var row = saved.GetValueOrDefault(i.Id);
            return new ProductTypeRow(i.Id, i.Code, i.Name, i.Unit, row?.Kind ?? suggestion.Kind, row == null ? suggestion.Species : row.Species,
                row == null ? suggestion.Basis : TypeBasis.Saved, row == null && suggestion.Review, suggestion, StockLinks.Order(links[i.Id]),
                direct.Contains(i.Id), family?.Species is { Length: > 0 } species ? StockPositionCsvReader.NameOf(species.Trim()) : null,
                row?.UpdatedBy, row?.UpdatedAt);
        }).ToArray();
        return new(rows, editable);
    }

    /// <summary>Grava o tipo e a espécie, ou apaga o gravado quando o tipo vem vazio. Falso quando o produto não existe.</summary>
    public async Task<bool> SaveAsync(int itemId, ProductTypeInput input, string actor, CancellationToken token)
    {
        await using var db = await factory.CreateDbContextAsync(token);
        await using var tx = await db.Database.BeginTransactionAsync(token);
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(1380997444)", token);
        if (!await db.Items.AnyAsync(i => i.Id == itemId, token)) return false;
        var row = await db.ItemClassifications.Include(c => c.SpeciesLinks).SingleOrDefaultAsync(c => c.ItemId == itemId, token);
        if (input.Kind is not ProductKind kind)
        {
            if (row != null) db.ItemClassifications.Remove(row);
        }
        else
        {
            row ??= db.ItemClassifications.Add(new ItemClassification { ItemId = itemId }).Entity;
            row.Classify(kind, input.Species);
            row.UpdatedAt = clock.GetUtcNow();
            row.UpdatedBy = actor;
        }
        await db.SaveChangesAsync(token);
        await tx.CommitAsync(token);
        return true;
    }

    /// <summary>Grava a sugestão dos produtos ainda sem tipo gravado. Os sem sugestão de tipo ficam de fora. Devolve quantos gravou.</summary>
    public async Task<int> ConfirmAsync(IReadOnlyCollection<int> itemIds, string actor, CancellationToken token)
    {
        await using var db = await factory.CreateDbContextAsync(token);
        await using var tx = await db.Database.BeginTransactionAsync(token);
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(1380997444)", token);
        var ids = itemIds.Distinct().ToArray();
        var saved = await db.ItemClassifications.Where(c => ids.Contains(c.ItemId)).Select(c => c.ItemId).ToListAsync(token);
        var pending = ids.Except(saved).ToArray();
        var items = await db.Items.AsNoTracking().Where(i => pending.Contains(i.Id)).Select(i => new { i.Id, i.Name, i.ItemType }).ToListAsync(token);
        var families = await FamiliesAsync(db, pending, token);
        var now = clock.GetUtcNow();
        var count = 0;
        foreach (var item in items)
        {
            var suggestion = ProductTypeRules.Suggest(item.Name, item.ItemType, families.GetValueOrDefault(item.Id));
            if (suggestion.Kind is not ProductKind kind) continue;
            var row = new ItemClassification { ItemId = item.Id, UpdatedAt = now, UpdatedBy = actor };
            row.Classify(kind, suggestion.Species);
            db.ItemClassifications.Add(row);
            count++;
        }
        await db.SaveChangesAsync(token);
        await tx.CommitAsync(token);
        return count;
    }

    /// <summary>Tipo em vigor de cada produto: o gravado ou a sugestão.</summary>
    public static async Task<Dictionary<int, ResolvedType>> ResolveAsync(AppDbContext db, IReadOnlyCollection<int> items, CancellationToken token)
    {
        if (items.Count == 0) return [];
        var ids = items.ToArray();
        var rows = await db.Items.AsNoTracking().Where(i => ids.Contains(i.Id)).Select(i => new { i.Id, i.Name, i.ItemType }).ToListAsync(token);
        var saved = await db.ItemClassifications.AsNoTracking().Where(c => ids.Contains(c.ItemId)).ToDictionaryAsync(c => c.ItemId, token);
        var direct = await DirectAsync(db, ids, token);
        var families = await FamiliesAsync(db, ids, token);
        return rows.ToDictionary(i => i.Id, i => ProductTypeRules.Resolve(saved.GetValueOrDefault(i.Id), i.Name, i.ItemType,
            families.GetValueOrDefault(i.Id), direct.Contains(i.Id)));
    }

    /// <summary>
    /// Tipo de cada família, pelo mestre. Vale o do produto com a melhor fonte (gravado, espécie do MV, catálogo, nome) e, no
    /// empate, o do mestre: ele pode não estar na posição de estoque do MV, e o filho está.
    /// </summary>
    public static async Task<Dictionary<int, ProductKind?>> FamilyKindsAsync(AppDbContext db, ProductFamilies families, IReadOnlyCollection<int> masters, CancellationToken token)
    {
        var types = await ResolveAsync(db, [.. masters.SelectMany(families.MembersOf).Distinct()], token);
        return masters.Distinct().ToDictionary(m => m, m => families.MembersOf(m).Where(id => types.GetValueOrDefault(id)?.Kind != null)
            .OrderBy(id => types[id].Basis).ThenBy(id => id != m).Select(id => types[id].Kind).FirstOrDefault());
    }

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
            return new ItemFamily(r.PositionDate, r.Species, r.Class, r.Subclass, StockFamily.Section(r.Species, r.Subclass));
        });
    }
}
