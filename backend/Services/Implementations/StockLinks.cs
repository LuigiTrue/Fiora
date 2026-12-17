using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;

namespace Fiora.Services.Implementatios;

/// <summary>
/// Estoques vinculados a cada produto: as linhas de <c>item_stock_links</c> mais o estoque padrão, que é sempre
/// vinculado. Produto anterior ao vínculo múltiplo tem só o padrão. O consumo diário pertence apenas ao padrão.
/// </summary>
public static class StockLinks
{
    public sealed record Link(int ItemId, int LocationId, string Code, bool IsDefault);

    public static async Task<List<Link>> ReadAsync(AppDbContext db, CancellationToken token, IReadOnlyCollection<int>? items = null)
    {
        var linked = from l in db.ItemStockLinks
                     join site in db.Locations on l.LocationId equals site.Id
                     select new { l.ItemId, l.LocationId, site.Code };
        var defaults = from s in db.Set<ItemCatalogSettings>()
                       join site in db.Locations on s.DefaultLocationId equals (int?)site.Id
                       select new { s.ItemId, LocationId = site.Id, site.Code };
        if (items != null)
        {
            linked = linked.Where(l => items.Contains(l.ItemId));
            defaults = defaults.Where(d => items.Contains(d.ItemId));
        }
        var main = (await defaults.AsNoTracking().ToListAsync(token)).ToDictionary(d => d.ItemId);
        var rows = await linked.AsNoTracking().ToListAsync(token);
        return rows.Concat(main.Values).DistinctBy(r => (r.ItemId, r.LocationId))
            .Select(r => new Link(r.ItemId, r.LocationId, r.Code, main.TryGetValue(r.ItemId, out var d) && d.LocationId == r.LocationId))
            .ToList();
    }

    /// <summary>Padrão primeiro; depois os códigos em ordem numérica (997, 998, 1059, 1102).</summary>
    public static string[] Order(IEnumerable<Link> links) => links.OrderByDescending(l => l.IsDefault)
        .ThenBy(l => l.Code.Length).ThenBy(l => l.Code, StringComparer.Ordinal).Select(l => l.Code).ToArray();
}
