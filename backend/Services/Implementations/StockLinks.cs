using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Models.Purchasing;

namespace Fiora.Services.Implementatios;

/// <summary>
/// Estoques vinculados a cada produto: as linhas de <c>item_stock_links</c> mais o estoque padrão, que é sempre
/// vinculado. Produto anterior ao vínculo múltiplo tem só o padrão. O consumo diário pertence apenas ao padrão.
/// </summary>
public static class StockLinks
{
    public sealed record Link(int ItemId, int LocationId, string Code, bool IsDefault, bool? SectorOrder = null);

    /// <summary>
    /// Em quantos estoques cada produto visível está vinculado, contando os fora do acesso: a regra de transferência depende do
    /// total. Só devolve a contagem.
    /// </summary>
    public static async Task<Dictionary<int, int>> CountAsync(AppDbContext db, CancellationToken token, IReadOnlyCollection<int>? items = null)
    {
        var links = db.ItemStockLinks.IgnoreQueryFilters().Select(l => new { l.ItemId, l.LocationId })
            .Union(db.Set<ItemCatalogSettings>().IgnoreQueryFilters().Where(s => s.DefaultLocationId != null).Select(s => new { s.ItemId, LocationId = s.DefaultLocationId!.Value }));
        var wanted = items ?? db.VisibleItems;
        if (wanted != null) links = links.Where(l => wanted.Contains(l.ItemId));
        return (await links.GroupBy(l => l.ItemId).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(token)).ToDictionary(g => g.Key, g => g.Count);
    }

    /// <param name="everywhere">
    /// Inclui os vínculos com estoques fora do acesso, para regras que dependem de todos eles. O que for para a tela precisa passar
    /// por <see cref="AccessScope.AllowsLocation"/>. Os produtos seguem o acesso.
    /// </param>
    public static async Task<List<Link>> ReadAsync(AppDbContext db, CancellationToken token, IReadOnlyCollection<int>? items = null,
        bool everywhere = false)
    {
        var linked = from l in db.ItemStockLinks
                     join site in db.Locations on l.LocationId equals site.Id
                     select new { l.ItemId, l.LocationId, site.Code, l.SectorOrder };
        var defaults = from s in db.Set<ItemCatalogSettings>()
                       join site in db.Locations on s.DefaultLocationId equals (int?)site.Id
                       select new { s.ItemId, LocationId = site.Id, site.Code, SectorOrder = (bool?)null };
        if (everywhere && db.VisibleItems is int[] visible)
        {
            linked = linked.IgnoreQueryFilters().Where(l => visible.Contains(l.ItemId));
            defaults = defaults.IgnoreQueryFilters().Where(d => visible.Contains(d.ItemId));
        }
        if (items != null)
        {
            linked = linked.Where(l => items.Contains(l.ItemId));
            defaults = defaults.Where(d => items.Contains(d.ItemId));
        }
        var main = (await defaults.AsNoTracking().ToListAsync(token)).ToDictionary(d => d.ItemId);
        var rows = await linked.AsNoTracking().ToListAsync(token);
        return rows.Concat(main.Values).DistinctBy(r => (r.ItemId, r.LocationId))
            .Select(r => new Link(r.ItemId, r.LocationId, r.Code, main.TryGetValue(r.ItemId, out var d) && d.LocationId == r.LocationId,
                r.SectorOrder))
            .ToList();
    }

    /// <summary>
    /// Estoques em que o produto é pedido pelo setor: vinculados, incluídos no pedido de compras e marcados. Sem marcação
    /// gravada, vale a escolha antiga da aba "Quem pede" quando o estoque é o daquele setor no padrão antigo.
    /// </summary>
    public static async Task<Dictionary<int, SectorStock[]>> SectorOrdersAsync(AppDbContext db, CancellationToken token,
        IReadOnlyCollection<int>? items = null)
    {
        var included = await db.Locations.AsNoTracking().Where(l => l.PurchaseRole == PurchaseStockRole.Purchase)
            .ToDictionaryAsync(l => l.Id, l => new SectorStock(l.Code, l.Name), token);
        if (included.Count == 0) return [];
        var legacy = (await db.Set<PurchaseProduct>().AsNoTracking().Where(p => p.Section != null && (p.Section <= -2 || p.Section == 4))
                .Where(p => items == null || items.Contains(p.ItemId)).Select(p => new { p.ItemId, p.Section }).ToListAsync(token))
            .Where(p => PurchaseScope.LegacySectorCodes.ContainsKey(p.Section!.Value))
            .ToDictionary(p => p.ItemId, p => PurchaseScope.LegacySectorCodes[p.Section!.Value]);
        return (await ReadAsync(db, token, items))
            .Where(l => included.ContainsKey(l.LocationId) &&
                (l.SectorOrder ?? (legacy.TryGetValue(l.ItemId, out var code) && code == l.Code)))
            .GroupBy(l => l.ItemId)
            .ToDictionary(g => g.Key, g => g.OrderBy(l => l.Code.Length).ThenBy(l => l.Code, StringComparer.Ordinal)
                .Select(l => included[l.LocationId]).ToArray());
    }

    /// <summary>Padrão primeiro; depois os códigos em ordem numérica (997, 998, 1059, 1102).</summary>
    public static string[] Order(IEnumerable<Link> links) => links.OrderByDescending(l => l.IsDefault)
        .ThenBy(l => l.Code.Length).ThenBy(l => l.Code, StringComparer.Ordinal).Select(l => l.Code).ToArray();

    /// <summary>A marcação antiga (aba "Quem pede") que vale para este estoque, quando nenhuma foi gravada.</summary>
    public static bool Inherited(int? legacySection, string stockCode) =>
        legacySection is int section && PurchaseScope.LegacySectorCodes.TryGetValue(section, out var code) && code == stockCode;
}

/// <summary>Estoque cujo setor pede o produto por conta própria.</summary>
public sealed record SectorStock(string Code, string Name);
