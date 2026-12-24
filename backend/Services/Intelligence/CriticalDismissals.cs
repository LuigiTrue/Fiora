using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Services.Import;
using Fiora.Services.Implementatios;

namespace Fiora.Services.Intelligence;

/// <summary>
/// Retirada da lista de críticos (docs/analise-estoque.md). Vale para todos, por 15 dias, e não esconde o produto na aba Atenção.
/// </summary>
public sealed class CriticalDismissals(IDbContextFactory<AppDbContext> factory, TimeProvider clock)
{
    public const int Days = 15;
    public const int ReasonLength = 200;

    /// <summary>Retiradas em vigor, a mais recente de cada produto.</summary>
    public static async Task<IReadOnlyDictionary<int, CriticalDismissal>> ActiveAsync(AppDbContext db, DateOnly today, CancellationToken token) =>
        (await db.Set<CriticalDismissal>().AsNoTracking().Where(d => d.RestoredAt == null && d.ReturnsOn > today).ToListAsync(token))
            .GroupBy(d => d.ItemId).ToDictionary(g => g.Key, g => g.MaxBy(d => d.Id)!);

    /// <summary>Retira o produto. Repetir enquanto ele já está fora não faz nada. Devolve falso quando o produto não existe.</summary>
    public async Task<bool> DismissAsync(int itemId, string? reason, string actor, CancellationToken token)
    {
        await using var db = await factory.CreateDbContextAsync(token);
        if (!await db.Items.AnyAsync(i => i.Id == itemId, token)) return false;
        var master = (await ProductFamilies.LoadAsync(db, token)).MasterOf(itemId);
        var today = ReportCalendar.Today(clock);
        if (await db.Set<CriticalDismissal>().AnyAsync(d => d.ItemId == master && d.RestoredAt == null && d.ReturnsOn > today, token)) return true;
        reason = reason?.Trim();
        db.Add(new CriticalDismissal
        {
            ItemId = master, Reason = string.IsNullOrEmpty(reason) ? null : reason, DismissedBy = actor,
            DismissedAt = clock.GetUtcNow(), ReturnsOn = today.AddDays(Days),
        });
        await db.SaveChangesAsync(token);
        return true;
    }

    /// <summary>Devolve o produto à lista. Repetir não faz nada. Devolve falso quando o produto não existe.</summary>
    public async Task<bool> RestoreAsync(int itemId, string actor, CancellationToken token)
    {
        await using var db = await factory.CreateDbContextAsync(token);
        if (!await db.Items.AnyAsync(i => i.Id == itemId, token)) return false;
        var today = ReportCalendar.Today(clock);
        var active = await db.Set<CriticalDismissal>().Where(d => d.ItemId == itemId && d.RestoredAt == null && d.ReturnsOn > today).ToListAsync(token);
        foreach (var row in active) (row.RestoredBy, row.RestoredAt) = (actor, clock.GetUtcNow());
        await db.SaveChangesAsync(token);
        return true;
    }
}
