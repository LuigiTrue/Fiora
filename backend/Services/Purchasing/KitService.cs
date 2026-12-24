using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Models.Purchasing;

namespace Fiora.Services.Purchasing;

public sealed record KitStock(int Id, string Code, string Name, int Products);
public sealed record KitPart(int ItemId, string Code, string Name, string Unit, decimal Quantity);
public sealed record KitTypeView(int Id, string Name, DateTimeOffset ConfirmedAt, string ConfirmedBy, KitStock[] Stocks, KitPart[] Components);
/// <summary>Grupo de carrinhos, maletas ou kits ainda sem tipo, com a composição sugerida pelo núcleo.</summary>
public sealed record KitSuggestion(KitStock[] Stocks, KitPart[] Components);
public sealed record ExpiringLot(string StockCode, string StockName, int ItemId, string Code, string Name, string Unit,
    string Batch, DateOnly Expiry, decimal Quantity, int Days);
public sealed record KitOverview(DateOnly Today, int Window, KitTypeView[] Types, KitSuggestion[] Suggestions, ExpiringLot[] Expiring, bool Editable);
public sealed record KitPartInput(int ItemId, decimal Quantity);
public sealed record KitTypeInput(string? Name, int[]? Stocks, KitPartInput[]? Components);

/// <summary>
/// Carrinhos, maletas e kits (P3b): composição padrão confirmada por tipo e troca programada dos lotes que vencem.
/// Esses estoques não contam no saldo do pedido; a composição entra no pedido como uma recomposição.
/// </summary>
public sealed class KitService(IDbContextFactory<AppDbContext> factory, TimeProvider clock)
{
    /// <summary>Janela da troca programada, em dias.</summary>
    public const int Window = 90;
    private static readonly TimeZoneInfo Brasilia = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    public async Task<KitOverview> ReadAsync(bool editable, CancellationToken token)
    {
        await using var db = await factory.CreateDbContextAsync(token);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), Brasilia).DateTime);
        var scope = await PurchaseRequestService.ScopeAsync(db);
        var locations = (await db.Locations.AsNoTracking().Where(l => l.IsActive).Select(l => new { l.Id, l.Code, l.Name, l.KitTypeId }).ToListAsync(token))
            .Where(l => scope.Role(l.Code) == PurchaseStockRole.Kit).ToList();
        var ids = locations.Select(l => l.Id).ToArray();
        var balances = await db.StockBalances.AsNoTracking().Where(b => ids.Contains(b.LocationId) && b.Quantity > 0)
            .Select(b => new { b.LocationId, b.ItemId, b.Quantity, b.Batch.BatchNumber, b.Batch.Validity,
                b.Item.Code, b.Item.Name, b.Item.Unit }).ToListAsync(token);
        var contents = balances.GroupBy(b => b.LocationId).ToDictionary(g => g.Key,
            g => (IReadOnlyDictionary<int, decimal>)g.GroupBy(b => b.ItemId).ToDictionary(i => i.Key, i => i.Sum(b => b.Quantity)));
        IReadOnlyDictionary<int, decimal> Contents(int id) => contents.GetValueOrDefault(id) ?? new Dictionary<int, decimal>();
        KitStock Stock(int id) { var l = locations.Single(x => x.Id == id); return new(l.Id, l.Code, l.Name, Contents(id).Count); }

        var types = await db.Set<KitType>().AsNoTracking().Include(k => k.Components).OrderBy(k => k.Name).ToListAsync(token);
        var itemIds = types.SelectMany(t => t.Components).Select(c => c.ItemId).Concat(balances.Select(b => b.ItemId)).Distinct().ToArray();
        var items = await db.Items.AsNoTracking().Where(i => itemIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id, i => new { i.Code, i.Name, i.Unit }, token);
        KitPart[] Parts(IEnumerable<(int Item, decimal Quantity)> parts) => parts
            .Select(p => new KitPart(p.Item, items[p.Item].Code, items[p.Item].Name, items[p.Item].Unit, p.Quantity))
            .OrderBy(p => p.Name).ThenBy(p => p.Code, StringComparer.Ordinal).ToArray();

        var typed = types.Select(t => new KitTypeView(t.Id, t.Name, t.ConfirmedAt, t.ConfirmedBy,
            locations.Where(l => l.KitTypeId == t.Id).OrderBy(l => l.Code, StringComparer.Ordinal).Select(l => Stock(l.Id)).ToArray(),
            Parts(t.Components.Select(c => (c.ItemId, c.Quantity)))))
            // Tipo só com estoques e produtos fora do acesso não aparece.
            .Where(t => db.Access.All || t.Stocks.Length > 0 || t.Components.Length > 0).ToArray();
        var loose = locations.Where(l => l.KitTypeId == null && Contents(l.Id).Count > 0).ToDictionary(l => l.Code, l => l.Id);
        var suggestions = KitGrouping.Groups(loose.ToDictionary(l => l.Key, l => (IReadOnlySet<int>)Contents(l.Value).Keys.ToHashSet()))
            .Select(group => new KitSuggestion(group.Select(c => Stock(loose[c])).ToArray(),
                Parts(KitGrouping.Core(group.Select(c => Contents(loose[c])).ToList()).Select(p => (p.Key, p.Value))))).ToArray();
        var limit = today.AddDays(Window);
        var expiring = balances.Where(b => b.BatchNumber != Batch.Untracked && DateOnly.FromDateTime(b.Validity) <= limit)
            .Select(b => { var l = locations.Single(x => x.Id == b.LocationId); var expiry = DateOnly.FromDateTime(b.Validity);
                return new ExpiringLot(l.Code, l.Name, b.ItemId, b.Code, b.Name, b.Unit, b.BatchNumber, expiry, b.Quantity, expiry.DayNumber - today.DayNumber); })
            .OrderBy(l => l.Expiry).ThenBy(l => l.StockCode, StringComparer.Ordinal).ThenBy(l => l.Name).ToArray();
        return new(today, Window, typed, suggestions, expiring, editable);
    }

    /// <summary>Cria ou atualiza um tipo. Os estoques informados passam para este tipo, mesmo que estivessem em outro.</summary>
    public async Task<int?> SaveAsync(int? id, KitTypeInput input, string by, CancellationToken token)
    {
        var name = input.Name?.Trim() ?? "";
        var stocks = input.Stocks?.Distinct().ToArray() ?? [];
        var parts = input.Components ?? [];
        if (name.Length is 0 or > 120) throw new InvalidOperationException("Informe o nome do tipo, com até 120 caracteres.");
        if (stocks.Length == 0) throw new InvalidOperationException("Escolha pelo menos um carrinho, maleta ou kit.");
        if (parts.Length == 0 || parts.Any(p => p.Quantity <= 0 || decimal.Round(p.Quantity, 3) != p.Quantity) ||
            parts.Select(p => p.ItemId).Distinct().Count() != parts.Length)
            throw new InvalidOperationException("Informe uma quantidade positiva, com até 3 casas decimais, para cada produto da composição.");
        await using var db = await factory.CreateDbContextAsync(token);
        await using var tx = await db.Database.BeginTransactionAsync(token);
        var scope = await PurchaseRequestService.ScopeAsync(db);
        var locations = await db.Locations.Where(l => stocks.Contains(l.Id)).ToListAsync(token);
        if (locations.Count != stocks.Length || locations.Any(l => !l.IsActive || scope.Role(l.Code) != PurchaseStockRole.Kit))
            throw new InvalidOperationException("Só estoques ativos classificados como carrinho, maleta ou kit entram num tipo.");
        var itemIds = parts.Select(p => p.ItemId).ToArray();
        if (await db.Items.CountAsync(i => itemIds.Contains(i.Id), token) != itemIds.Length)
            throw new InvalidOperationException("Algum produto da composição não existe mais. Recarregue a página.");
        if (await db.Set<KitType>().AnyAsync(k => k.Name == name && k.Id != id, token))
            throw new InvalidOperationException("Já existe um tipo com esse nome.");
        KitType? type;
        if (id is int existing)
        {
            type = await db.Set<KitType>().Include(k => k.Components).Include(k => k.Locations).SingleOrDefaultAsync(k => k.Id == existing, token);
            if (type == null) return null;
            foreach (var l in type.Locations.Where(l => !stocks.Contains(l.Id))) l.KitTypeId = null;
            type.Components.Clear();
        }
        else db.Add(type = new KitType());
        type.Name = name;
        type.ConfirmedAt = clock.GetUtcNow();
        type.ConfirmedBy = by;
        type.Components.AddRange(parts.Select(p => new KitComponent { ItemId = p.ItemId, Quantity = p.Quantity }));
        await db.SaveChangesAsync(token);
        foreach (var l in locations) l.KitTypeId = type.Id;
        await db.SaveChangesAsync(token);
        await tx.CommitAsync(token);
        return type.Id;
    }

    public async Task<bool> RemoveAsync(int id, CancellationToken token)
    {
        await using var db = await factory.CreateDbContextAsync(token);
        await using var tx = await db.Database.BeginTransactionAsync(token);
        await db.Locations.Where(l => l.KitTypeId == id).ExecuteUpdateAsync(s => s.SetProperty(l => l.KitTypeId, (int?)null), token);
        var removed = await db.Set<KitType>().Where(k => k.Id == id).ExecuteDeleteAsync(token) == 1;
        await tx.CommitAsync(token);
        return removed;
    }
}
