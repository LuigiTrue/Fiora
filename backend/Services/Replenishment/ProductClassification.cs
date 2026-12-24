using System.Text.Json.Serialization;
using Fiora.Domain.Entities;
using Fiora.Models.Analytics;
using Fiora.Services.Import;
using Fiora.Services.Intelligence;
using Fiora.Services.Purchasing;

namespace Fiora.Services.Replenishment;

/// <summary>
/// Recorte da lista de produtos em Configurações: <c>Review</c>, tipo sugerido só pelo nome, a confirmar; <c>NoType</c>, sem
/// tipo; <c>Alert</c>, com algo a conferir; <c>Excluded</c>, fora da Reposição; <c>Saved</c>, com tipo gravado.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<ProductSituation>))]
public enum ProductSituation { Review, NoType, Alert, Excluded, Saved }

/// <summary>Linha do catálogo em Configurações.</summary>
/// <param name="TypeId">Tipo em vigor: o gravado ou o sugerido. Vazio quando não há nenhum dos dois.</param>
/// <param name="Family">Espécie do produto na posição de estoque mais recente do MV, sem o código.</param>
/// <param name="Criticality">Criticidade em vigor. Quem está em família segue a do mestre.</param>
/// <param name="Excluded">Fora da Reposição, por uma das espécies ou pelo abastecimento direto no 997.</param>
/// <param name="Alerts">Quantos pontos do cadastro pedem conferência.</param>
public sealed record CatalogProduct(int ItemId, string Code, string Name, string Unit, bool Active, int? TypeId, int[] Species,
    TypeBasis Basis, string? Family, XyzCriticality? Criticality, RestockMode Restock, string? DefaultStock, string[] Stocks,
    bool Excluded, int Alerts)
{
    /// <summary>Sugestão feita só pelo nome: alguém precisa confirmar.</summary>
    public bool Review => Active && TypeId != null && Basis == TypeBasis.Name;
}

/// <summary>Filtros da lista. Todos se combinam; <c>Species</c> vale qualquer uma do mesmo grupo e exige um de cada grupo.</summary>
public sealed record CatalogFilter(string? Search = null, int? TypeId = null, int[]? Species = null, bool NoSpecies = false,
    XyzCriticality? Criticality = null, bool NoCriticality = false, RestockMode? Restock = null, string? Stock = null,
    ProductSituation? Situation = null)
{
    /// <summary>Valor de <see cref="Stock"/> que reúne os estoques da Reposição (997, 998 e 1059).</summary>
    public const string Supply = "reposicao";

    /// <param name="groups">Grupo de cada espécie; sem grupo, a espécie fica em "Outras".</param>
    public CatalogProduct[] Apply(IEnumerable<CatalogProduct> products, IReadOnlyDictionary<int, int?> groups)
    {
        var rank = string.IsNullOrWhiteSpace(Search) ? null : ProductSheetService.Ranker(Search);
        // Espécie que não existe mais não filtra: um endereço antigo mostra a lista, não um vazio sem explicação.
        var species = (Species ?? []).Where(groups.ContainsKey).GroupBy(id => groups[id] ?? 0).Select(g => g.ToArray()).ToArray();
        return products.Where(p =>
            (TypeId == null || p.TypeId == TypeId) &&
            (!NoSpecies || p.Species.Length == 0) &&
            species.All(group => group.Any(p.Species.Contains)) &&
            (Criticality == null || p.Criticality == Criticality) &&
            (!NoCriticality || p.Criticality == null) &&
            (Restock == null || p.Restock == Restock) &&
            (Stock == null || (Stock == Supply ? p.Stocks.Any(SupplyLocations.Includes) : p.Stocks.Contains(Stock, StringComparer.Ordinal))) &&
            Situation switch
            {
                ProductSituation.Review => p.Review,
                ProductSituation.NoType => p.Active && p.TypeId == null,
                ProductSituation.Alert => p.Alerts > 0,
                ProductSituation.Excluded => p.Excluded,
                ProductSituation.Saved => p.Basis == TypeBasis.Saved,
                _ => true,
            } &&
            (rank == null || rank(p.Code, p.Name) != null)).ToArray();
    }
}

/// <summary>Mudança feita de uma vez em vários produtos.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<BulkAction>))]
public enum BulkAction { SetType, AddSpecies, RemoveSpecies, SetRestock, Confirm }

/// <summary>Classificação de um produto num momento. <c>Saved</c> falso: é só a sugestão, ninguém gravou.</summary>
public sealed record Classified(int? TypeId, int[] Species, bool Saved);

/// <summary>O que a mudança em lote faz com um produto.</summary>
public enum BulkEffect { Changed, Same, NoType }

public static class BulkRules
{
    /// <summary>
    /// Classificação depois da mudança. Quem ainda não tem tipo gravado passa a ter o sugerido, com as espécies sugeridas: sem
    /// isso, dar uma espécie a um controlado sugerido o devolveria à Reposição. Sem tipo nenhum, a espécie não tem onde ficar.
    /// </summary>
    public static (BulkEffect Effect, int TypeId, int[] Species) Apply(Classified now, BulkAction action, int? typeId, IReadOnlyCollection<int> species)
    {
        if (action == BulkAction.SetType)
        {
            var type = typeId ?? throw new ArgumentNullException(nameof(typeId));
            return (now.Saved && now.TypeId == type ? BulkEffect.Same : BulkEffect.Changed, type, now.Species);
        }
        if (now.TypeId is not int current) return (BulkEffect.NoType, 0, []);
        return action switch
        {
            BulkAction.Confirm => (now.Saved ? BulkEffect.Same : BulkEffect.Changed, current, now.Species),
            BulkAction.AddSpecies => species.All(now.Species.Contains) ? (BulkEffect.Same, current, now.Species)
                : (BulkEffect.Changed, current, [.. now.Species.Union(species)]),
            BulkAction.RemoveSpecies => species.Any(now.Species.Contains) ? (BulkEffect.Changed, current, [.. now.Species.Except(species)])
                : (BulkEffect.Same, current, now.Species),
            _ => throw new ArgumentOutOfRangeException(nameof(action)),
        };
    }
}

/// <summary>Nome de tipo, espécie ou grupo: até 60 caracteres, sem espaço sobrando, comparado sem acento nem maiúscula.</summary>
public static class TermName
{
    public const int Maximum = 60;

    /// <summary>Nome pronto para gravar, ou nulo quando não serve.</summary>
    public static string? Clean(string? name)
    {
        var text = string.Join(' ', (name ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return text.Length is 0 or > Maximum || text.Any(char.IsControl) ? null : text;
    }

    public static string Key(string name) => CsvReportFormat.Label(name);
}
