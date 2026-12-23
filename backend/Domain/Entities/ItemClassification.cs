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

/// <summary>Tipo e espécie definidos por alguém em Configurações → Tipos de produto. Sem linha, vale a sugestão.</summary>
public sealed class ItemClassification
{
    public int ItemId { get; set; }
    public ProductKind Kind { get; set; }
    public ProductSpecies? Species { get; set; }
    /// <summary>
    /// Tipo em <c>product_types</c>. Até a tela de classificação nova, a leitura usa <see cref="Kind"/> e <see cref="Species"/>;
    /// este campo e <see cref="SpeciesLinks"/> são gravados junto. Vazio só na linha gravada por versão anterior às tabelas.
    /// </summary>
    public int? TypeId { get; set; }
    public List<ItemSpecies> SpeciesLinks { get; set; } = [];
    public DateTimeOffset UpdatedAt { get; set; }
    public string UpdatedBy { get; set; } = string.Empty;

    /// <summary>Grava tipo e espécie nas colunas antigas e nas tabelas novas. Numa linha existente, carregue <see cref="SpeciesLinks"/> antes.</summary>
    public void Classify(ProductKind kind, ProductSpecies? species)
    {
        Kind = kind;
        Species = species;
        TypeId = CatalogType.IdOf(kind);
        int? id = species is ProductSpecies s ? CatalogSpecies.IdOf(s) : null;
        SpeciesLinks.RemoveAll(l => l.SpeciesId != id);
        if (id is int added && SpeciesLinks.Count == 0) SpeciesLinks.Add(new() { ItemId = ItemId, SpeciesId = added });
    }
}
