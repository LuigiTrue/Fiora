using System.Data;
using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Services.Implementatios;
using Fiora.Services.Import;

namespace Fiora.Services.Replenishment;

/// <summary>
/// Contagem física de um produto num estoque da reposição. <c>Expected</c>: o saldo no sistema que a tela mostrou. O Id vem do
/// navegador: reenviar a mesma contagem não a duplica.
/// </summary>
public sealed record PhysicalCheck(Guid Id, int ItemId, decimal Expected, decimal Counted, string Unit);

/// <summary>Produto que pode ser contado: saldo no sistema (todos os lotes) e contagens da janela, com as que bateram.</summary>
public sealed record StockCheckRow(int ItemId, string Code, string Name, string Unit, decimal Balance, int Checks, int Matches);

/// <summary>Produtos que podem ser contados num estoque da reposição e as contagens de <c>From</c> a <c>Today</c>.</summary>
public sealed record StockCheckSheet(string Stock, DateOnly From, DateOnly Today, StockCheckRow[] Items);

/// <summary>Contagens físicas do 997, do 998 e do 1059: registro de erros de estoque e acurácia nos avisos da reposição.</summary>
public sealed class StockCheckService(IDbContextFactory<AppDbContext> factory, TimeProvider clock)
{
    /// <summary>Janela da acurácia, a mesma dos avisos.</summary>
    public const int Days = ReplenishmentAlertRules.AccuracyDays;

    /// <summary>Nulo quando o estoque está fora do acesso.</summary>
    public async Task<StockCheckSheet?> SheetAsync(string site, CancellationToken token)
    {
        if (!SupplyLocations.Includes(site)) throw new ArgumentOutOfRangeException(nameof(site));
        var today = ReportCalendar.Today(clock);
        var from = today.AddDays(1 - Days);
        await using var db = await factory.CreateDbContextAsync(token);
        if (!db.Access.AllowsStock(site)) return null;
        // Vínculos, saldos e contagens precisam descrever o mesmo momento do banco.
        await using var tx = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token) : null;
        var ids = (await StockLinks.ReadAsync(db, token, everywhere: true)).GroupBy(l => l.ItemId).Where(g => Countable(site, g))
            .Select(g => g.Key).ToArray();
        var items = await db.Items.AsNoTracking().Where(i => ids.Contains(i.Id)).OrderBy(i => i.Name).ThenBy(i => i.Code)
            .Select(i => new { i.Id, i.Code, i.Name, i.Unit }).ToListAsync(token);
        var balances = await db.StockBalances.AsNoTracking().Where(b => b.Location.Code == site && ids.Contains(b.ItemId))
            .GroupBy(b => b.ItemId).Select(g => new { ItemId = g.Key, Quantity = g.Sum(b => b.Quantity) })
            .ToDictionaryAsync(b => b.ItemId, b => b.Quantity, token);
        var checks = await db.Set<LocationStockCheck>().AsNoTracking()
            .Where(c => c.StockCode == site && c.Day >= from && c.Day <= today && ids.Contains(c.ItemId))
            .GroupBy(c => c.ItemId).Select(g => new { ItemId = g.Key, Checks = g.Count(), Matches = g.Count(c => c.Book == c.Counted) })
            .ToDictionaryAsync(c => c.ItemId, token);
        if (tx != null) await tx.CommitAsync(token);
        return new(site, from, today, items.Select(i => new StockCheckRow(i.Id, i.Code, i.Name, i.Unit, balances.GetValueOrDefault(i.Id),
            checks.GetValueOrDefault(i.Id)?.Checks ?? 0, checks.GetValueOrDefault(i.Id)?.Matches ?? 0)).ToArray());
    }

    /// <summary>
    /// Grava a contagem: 204 gravada (ou repetida), 404 produto que não pode ser contado ali, 409 saldo ou unidade diferentes
    /// dos que a tela mostrou, ou Id já usado em outra contagem.
    /// </summary>
    public async Task<int> CountAsync(string site, PhysicalCheck input, string actor, CancellationToken token)
    {
        if (!SupplyLocations.Includes(site)) throw new ArgumentOutOfRangeException(nameof(site));
        await using var db = await factory.CreateDbContextAsync(token);
        if (!db.Access.AllowsStock(site) || !db.Access.AllowsItem(input.ItemId)) return 404;
        await using var tx = await db.Database.BeginTransactionAsync(token);
        // A mesma trava do espelho e do cadastro. Reenviar preserva a contagem original.
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(1380997444)", token);
        var previous = await db.Set<LocationStockCheck>().IgnoreQueryFilters().SingleOrDefaultAsync(c => c.Id == input.Id, token);
        if (previous != null)
            return previous.Actor == actor && previous.ItemId == input.ItemId && previous.StockCode == site &&
                previous.Book == input.Expected && previous.Unit == input.Unit && previous.Counted == input.Counted ? 204 : 409;
        if (!Countable(site, await StockLinks.ReadAsync(db, token, [input.ItemId], everywhere: true))) return 404;
        var unit = await db.Items.Where(i => i.Id == input.ItemId).Select(i => i.Unit).SingleOrDefaultAsync(token);
        if (unit == null) return 404;
        var book = await db.StockBalances.Where(b => b.ItemId == input.ItemId && b.Location.Code == site)
            .SumAsync(b => b.Quantity, token);
        if (book != input.Expected || unit != input.Unit) return 409;
        db.Add(new LocationStockCheck
        {
            Id = input.Id, ItemId = input.ItemId, StockCode = site, Book = book, Counted = input.Counted, Unit = unit,
            Day = ReportCalendar.Today(clock), Actor = actor,
        });
        await db.SaveChangesAsync(token);
        await tx.CommitAsync(token);
        return 204;
    }

    /// <summary>
    /// Conta-se o produto com estoque padrão nos estoques da reposição a que ele está vinculado; no 1059, em qualquer um deles,
    /// porque o 1059 abastece os vinculados ao 997 e ao 998.
    /// </summary>
    private static bool Countable(string site, IEnumerable<StockLinks.Link> links)
    {
        var list = links.ToList();
        if (!list.Any(l => l.IsDefault)) return false;
        return site == ReplenishmentSites.Hub
            ? list.Any(l => ReplenishmentAlertRules.Sites.Contains(l.Code))
            : list.Any(l => l.Code == site);
    }
}
