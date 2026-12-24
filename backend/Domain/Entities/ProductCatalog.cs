using System.Text.Json.Serialization;

namespace Fiora.Domain.Entities;

/// <summary>
/// Tipo de produto. Cada produto tem um só. Os ids 1 a 3 são do sistema (<see cref="IdOf"/>): dá para renomear, não para excluir.
/// </summary>
public sealed class CatalogType
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    /// <summary>Nome em maiúsculas e sem acento, para não haver "Cirúrgico" e "cirurgico".</summary>
    public string Key { get; set; } = string.Empty;
    /// <summary>Base do tipo na Reposição: medicamento e soro são pedidos à CAF; material, ao Almoxarifado.</summary>
    public ProductKind Kind { get; set; }
    /// <summary>Falso: não aparece em cadastro novo, mas continua nos produtos que já o usam.</summary>
    public bool Active { get; set; } = true;
    public DateTimeOffset UpdatedAt { get; set; }
    public string UpdatedBy { get; set; } = string.Empty;

    public static int IdOf(ProductKind kind) => (int)kind + 1;
    /// <summary>Do sistema: as sugestões do Fiora apontam para ele. Pode mudar de nome, não de abastecimento nem de situação.</summary>
    public static bool IsSystem(int id) => id is >= 1 and <= 3;
}

/// <summary>Grupo que organiza as espécies na lista e no filtro. Não cria hierarquia com o tipo.</summary>
public sealed class CatalogSpeciesGroup
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Key { get; set; } = string.Empty;
    public int Order { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public string UpdatedBy { get; set; } = string.Empty;
}

/// <summary>Espécie de produto. Um produto pode ter várias, de qualquer tipo. Os ids 1 a 5 são do sistema (<see cref="IdOf"/>).</summary>
public sealed class CatalogSpecies
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Key { get; set; } = string.Empty;
    /// <summary>Vazio: aparece em "Outras".</summary>
    public int? GroupId { get; set; }
    /// <summary>Falso tira da Reposição o produto que tem esta espécie, mesmo com outras.</summary>
    public bool InReplenishment { get; set; } = true;
    public bool Active { get; set; } = true;
    public DateTimeOffset UpdatedAt { get; set; }
    public string UpdatedBy { get; set; } = string.Empty;

    public static int IdOf(ProductSpecies species) => (int)species + 1;
    /// <summary>Do sistema: as sugestões do Fiora apontam para ela. Pode mudar de nome, de grupo e de reposição, não de situação.</summary>
    public static bool IsSystem(int id) => id is >= 1 and <= 5;
}

/// <summary>Espécie de um produto com tipo gravado. O autor e a data ficam na classificação.</summary>
public sealed class ItemSpecies
{
    public int ItemId { get; set; }
    public int SpeciesId { get; set; }
}

/// <summary>Como o produto é acompanhado em Críticos: pela regra do consumo, sempre, ou só quando alguém pede.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<RestockMode>))]
public enum RestockMode
{
    Automatic = 0,
    Always = 1,
    OnDemand = 2,
}
