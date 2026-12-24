using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;

namespace Fiora.Services.Access;

/// <summary>Lê do banco, a cada requisição, o que o usuário pode ver e fazer. Mudança de permissão vale na requisição seguinte.</summary>
public sealed class AccessScopeLoader(IDbContextFactory<AppDbContext> factory)
{
    public async Task<AccessScope> LoadAsync(string userId, CancellationToken token)
    {
        using var _ = AccessContext.Unfiltered();
        await using var db = await factory.CreateDbContextAsync(token);
        var features = (await db.UserFeatures.AsNoTracking().Where(f => f.UserId == userId).Select(f => f.Feature).ToListAsync(token)).ToHashSet();
        // Sem funcionalidade nenhuma rota abre: não há o que calcular.
        if (features.Count == 0) return AccessScope.Denied;
        var stocks = await db.Locations.AsNoTracking()
            .Select(l => new { l.Id, l.Code, Granted = db.UserLocations.Any(u => u.UserId == userId && u.LocationId == l.Id) }).ToListAsync(token);
        var types = await db.Set<CatalogType>().AsNoTracking()
            .Select(t => new { t.Id, Granted = db.UserProductTypes.Any(u => u.UserId == userId && u.TypeId == t.Id) }).ToListAsync(token);
        var locationIds = stocks.Where(s => s.Granted).Select(s => s.Id).ToArray();
        var typeIds = types.Where(t => t.Granted).Select(t => t.Id).ToArray();
        var complete = locationIds.Length > 0 && typeIds.Length > 0 && locationIds.Length == stocks.Count && typeIds.Length == types.Count;
        // O tipo é o gravado em Configurações: sugestão pelo nome ou pela espécie do Soul MV não libera produto. O estoque é o do
        // vínculo (item_stock_links ou o padrão): saldo sem vínculo não libera.
        var items = locationIds.Length == 0 || typeIds.Length == 0 ? [] : await (
            from i in db.Items.AsNoTracking()
            where db.ItemClassifications.Any(c => c.ItemId == i.Id && c.TypeId != null && typeIds.Contains(c.TypeId.Value))
            where db.ItemStockLinks.Any(l => l.ItemId == i.Id && locationIds.Contains(l.LocationId)) ||
                db.Set<ItemCatalogSettings>().Any(s => s.ItemId == i.Id && s.DefaultLocationId != null && locationIds.Contains(s.DefaultLocationId.Value))
            select new
            {
                i.Id, i.Code,
                Shared = !complete && (db.ItemStockLinks.Any(l => l.ItemId == i.Id && !locationIds.Contains(l.LocationId)) ||
                    db.Set<ItemCatalogSettings>().Any(s => s.ItemId == i.Id && s.DefaultLocationId != null && !locationIds.Contains(s.DefaultLocationId.Value)) ||
                    db.StockBalances.Any(b => b.ItemId == i.Id && b.Quantity != 0 && !locationIds.Contains(b.LocationId))),
            }).ToListAsync(token);
        return new()
        {
            Complete = complete,
            Features = features,
            Locations = locationIds,
            LocationCodes = stocks.Where(s => s.Granted).Select(s => s.Code).ToArray(),
            Types = typeIds,
            Items = items.Select(i => i.Id).ToArray(),
            ItemCodes = items.Select(i => i.Code).ToArray(),
            ItemKeys = items.Select(i => i.Code.Trim().TrimStart('0')).Where(k => k.Length > 0).Distinct().ToArray(),
            Shared = items.Where(i => i.Shared).Select(i => i.Id).ToHashSet(),
            SharedCodes = items.Where(i => i.Shared).Select(i => i.Code).ToHashSet(),
        };
    }
}
