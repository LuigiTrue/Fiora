using System.Text.Json.Serialization;

namespace Fiora.Domain.Entities;

/// <summary>
/// Tipo do produto na reposição. Separa a sugestão em grupos e decide a quem pedir quando o Fracionamento não tem:
/// medicamentos e soros vão para a CAF; materiais, para o Almoxarifado.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<ProductKind>))]
public enum ProductKind
{
    Medication = 0,
    /// <summary>Soros e soluções de grande volume (cloreto de sódio 100 mL, água destilada 500 mL…).</summary>
    Solution = 1,
    /// <summary>Material médico-hospitalar.</summary>
    Material = 2,
}

/// <summary>
/// Espécie do medicamento. É opcional e serve a outras telas; na reposição só <see cref="Controlled"/> pesa: o produto
/// controlado não fica no Fracionamento e sai da lista.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<ProductSpecies>))]
public enum ProductSpecies
{
    /// <summary>Psicotrópico ou outro controlado da Portaria 344.</summary>
    Controlled = 0,
    Antibiotic = 1,
    Antifungal = 2,
    Antiviral = 3,
    HighAlert = 4,
}

/// <summary>
/// Tipo e espécies gravados por alguém em Configurações. Sem linha, vale a sugestão. A fonte são <see cref="TypeId"/> e
/// <see cref="SpeciesLinks"/>; <see cref="Kind"/> repete a base do tipo e <see cref="Species"/> só existe para a versão anterior.
/// </summary>
public sealed class ItemClassification
{
    public int ItemId { get; set; }
    /// <summary>Base do tipo (<see cref="CatalogType.Kind"/>), repetida aqui: muda junto quando muda quem abastece o tipo.</summary>
    public ProductKind Kind { get; set; }
    /// <summary>Coluna antiga, de uma espécie só. Ninguém mais lê; continua gravada para a versão anterior funcionar no mesmo banco.</summary>
    public ProductSpecies? Species { get; set; }
    /// <summary>Tipo em <c>product_types</c>. Vazio só em linha gravada por versão anterior às tabelas.</summary>
    public int? TypeId { get; set; }
    public List<ItemSpecies> SpeciesLinks { get; set; } = [];
    public DateTimeOffset UpdatedAt { get; set; }
    public string UpdatedBy { get; set; } = string.Empty;

    /// <summary>Grava o tipo e todas as espécies. Numa linha existente, carregue <see cref="SpeciesLinks"/> antes.</summary>
    public void Classify(int typeId, ProductKind kind, IReadOnlyCollection<int> species)
    {
        Kind = kind;
        TypeId = typeId;
        SpeciesLinks.RemoveAll(l => !species.Contains(l.SpeciesId));
        SpeciesLinks.AddRange(species.Distinct().Where(id => SpeciesLinks.All(l => l.SpeciesId != id)).ToArray()
            .Select(id => new ItemSpecies { ItemId = ItemId, SpeciesId = id }));
        // A coluna antiga guarda uma espécie: o controlado tem prioridade, porque é ele que tira o produto da reposição.
        Species = kind == ProductKind.Material ? null : Enum.GetValues<ProductSpecies>().Where(s => species.Contains(CatalogSpecies.IdOf(s)))
            .Select(s => (ProductSpecies?)s).FirstOrDefault();
    }
}
