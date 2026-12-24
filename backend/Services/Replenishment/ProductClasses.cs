using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Services.Intelligence;

namespace Fiora.Services.Replenishment;

public sealed record ClassTerm([property: Required] int Id, [property: Required] string Name);
/// <param name="GroupId">Vazio: aparece em "Outras".</param>
public sealed record ClassSpecies([property: Required] int Id, [property: Required] string Name, int? GroupId);
/// <summary>Tipo e espécies em vigor de um produto.</summary>
/// <param name="TypeId">Vazio: sem tipo, gravado ou sugerido.</param>
public sealed record ProductClass([property: Required] string Code, int? TypeId, [property: Required] int[] Species);

/// <summary>
/// Classificação que o filtro geral por tipo e espécie usa em todas as tabelas de produtos: a gravada em Configurações ou, sem
/// ela, a sugestão. O mestre de uma família segue a mesma regra do PDF de críticos (<see cref="ProductTypeService.OfFamily"/>).
/// </summary>
/// <param name="Types">Só os tipos usados pelos produtos que o usuário vê.</param>
/// <param name="Species">Só as espécies usadas por eles.</param>
/// <param name="Groups">Grupos dessas espécies, na ordem de Configurações.</param>
public sealed record ProductClasses([property: Required] ClassTerm[] Types, [property: Required] ClassSpecies[] Species,
    [property: Required] ClassTerm[] Groups, [property: Required] ProductClass[] Products)
{
    public static async Task<ProductClasses> LoadAsync(AppDbContext db, CancellationToken token)
    {
        var items = await db.Items.AsNoTracking().OrderBy(i => i.Code).Select(i => new { i.Id, i.Code }).ToListAsync(token);
        var families = await ProductFamilies.LoadAsync(db, token);
        var resolved = await ProductTypeService.ResolveAsync(db, items.Select(i => i.Id).ToArray(), token);
        var products = items.Select(i =>
        {
            var type = families.HasChildren(i.Id) ? ProductTypeService.OfFamily(resolved, families, i.Id) : resolved.GetValueOrDefault(i.Id);
            return new ProductClass(i.Code, type?.TypeId, type?.Species ?? []);
        }).ToArray();
        var types = products.Select(p => p.TypeId).OfType<int>().ToHashSet();
        var used = products.SelectMany(p => p.Species).ToHashSet();
        var species = (await db.Set<CatalogSpecies>().AsNoTracking().OrderBy(s => s.Name).ThenBy(s => s.Id).ToListAsync(token)).Where(s => used.Contains(s.Id)).ToArray();
        var groups = species.Select(s => s.GroupId).ToHashSet();
        return new(
            (await db.Set<CatalogType>().AsNoTracking().OrderBy(t => t.Id).ToListAsync(token)).Where(t => types.Contains(t.Id)).Select(t => new ClassTerm(t.Id, t.Name)).ToArray(),
            species.Select(s => new ClassSpecies(s.Id, s.Name, s.GroupId)).ToArray(),
            (await db.Set<CatalogSpeciesGroup>().AsNoTracking().OrderBy(g => g.Order).ThenBy(g => g.Id).ToListAsync(token))
                .Where(g => groups.Contains(g.Id)).Select(g => new ClassTerm(g.Id, g.Name)).ToArray(),
            products);
    }
}

/// <summary>Espécies marcadas num filtro: vale qualquer uma do mesmo grupo e é preciso ter uma de cada grupo marcado.</summary>
public sealed class SpeciesChoice
{
    private readonly int[][] groups;

    /// <param name="groupOf">Grupo de cada espécie. Espécie que não está aqui não filtra: um endereço antigo mostra a lista, não um vazio sem explicação.</param>
    public SpeciesChoice(IEnumerable<int> species, IReadOnlyDictionary<int, int?> groupOf) =>
        groups = species.Where(groupOf.ContainsKey).GroupBy(id => groupOf[id] ?? 0).Select(g => g.ToArray()).ToArray();

    public bool Matches(int[] species) => groups.All(group => group.Any(species.Contains));
}
