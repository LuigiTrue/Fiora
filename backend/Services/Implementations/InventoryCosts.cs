using Microsoft.EntityFrameworkCore;
using Fiora.Data;

namespace Fiora.Services.Implementatios;

/// <summary>Valor unitário do saldo: hierarquia de <see cref="UnitPriceBook"/> com o fator de preço da posição mensal.</summary>
internal sealed class InventoryCosts
{
    private sealed record Factor(string Code, DateOnly Month, decimal Value);
    private readonly UnitPriceBook _book;
    private readonly ILookup<string, Factor> _factors;
    private InventoryCosts(UnitPriceBook book, ILookup<string, Factor> factors)
    {
        _book = book;
        _factors = factors;
    }

    public decimal? UnitPrice(string code, DateOnly month, decimal? millilitersPerPackage) =>
        _book.Resolve(code, month)?.Price / (millilitersPerPackage ?? 1m)
        * (_factors[code].FirstOrDefault(f => f.Month <= month)?.Value ?? 1m);

    public static async Task<InventoryCosts> ReadAsync(AppDbContext db, string[] codes, DateOnly through, CancellationToken token)
    {
        var end = new DateOnly(through.Year, through.Month, 1);
        var ids = await db.Items.Where(i => codes.Contains(i.Code)).Select(i => i.Id).ToArrayAsync(token);
        var book = await UnitPriceBook.ReadAsync(db, ids, through, token);
        var factors = await db.Set<Fiora.Domain.Entities.InventoryPosition>()
            .Where(p => codes.Contains(p.Item.Code) && p.Month <= end)
            .Select(p => new Factor(p.Item.Code, p.Month, p.PriceFactor)).Distinct().ToListAsync(token);
        return new InventoryCosts(book, factors.OrderByDescending(f => f.Month).ToLookup(f => f.Code));
    }
}
