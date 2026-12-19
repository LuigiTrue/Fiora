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
    public DateTimeOffset UpdatedAt { get; set; }
    public string UpdatedBy { get; set; } = string.Empty;
}
