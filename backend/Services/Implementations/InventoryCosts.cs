using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Models.Analytics;

namespace Fiora.Services.Implementatios;

/// <summary>
/// Último preço de cada produto até um mês, já na unidade do cadastro: o financeiro do mês vence as notas do mesmo mês,
/// e o mês mais recente vence. Notas e financeiro em outra unidade passam por <see cref="PackagePricing"/>; nota sem
/// conversão segura fica de fora, para o valor não usar o preço do frasco em cada mL.
/// </summary>
internal sealed class InventoryCosts
{
    private sealed record Cost(string Code, DateOnly Month, decimal Price, bool Financial);
    private readonly ILookup<string, Cost> _costs;
    private sealed record Factor(string Code, DateOnly Month, decimal Value);
    private readonly ILookup<string, Factor> _factors;
    private InventoryCosts(ILookup<string, Cost> costs, ILookup<string, Factor> factors)
    {
        _costs = costs;
        _factors = factors;
    }

    public decimal? UnitPrice(string code, DateOnly month) =>
        _costs[code].FirstOrDefault(c => c.Month <= month)?.Price
        * (_factors[code].FirstOrDefault(f => f.Month <= month)?.Value ?? 1m);

    public static async Task<InventoryCosts> ReadAsync(AppDbContext db, string[] codes, DateOnly through, CancellationToken token)
    {
        var end = new DateOnly(through.Year, through.Month, 1);
        var items = (await db.Items.AsNoTracking().Where(i => codes.Contains(i.Code))
                .Select(i => new { i.Code, i.Name, i.Unit, Volume = i.CatalogSettings != null ? i.CatalogSettings.MillilitersPerPackage : null })
                .ToListAsync(token))
            .GroupBy(i => i.Code).ToDictionary(g => g.Key, g => g.First());
        decimal? Convert(string code, string? unit) =>
            items.TryGetValue(code, out var item) ? PackagePricing.Factor(unit, item.Unit, item.Name, item.Volume) : 1m;

        var receipts = db.StockEntries.Where(e => e.DocumentTypeCode == "1" && e.InvoiceNumber != null &&
            e.InvoiceNumber.Trim() != "" && e.EntryDate <= through);
        var financial = (await db.MonthlyItemPrices.Where(p => codes.Contains(p.ProductCode) && p.ReferenceMonth <= end &&
                    p.ReferenceMonth == p.ReportMonth && p.UnitPurchasePrice > 0)
                .Select(p => new { p.ProductCode, p.ReferenceMonth, p.ReportUnit, Price = p.UnitPurchasePrice!.Value }).ToListAsync(token))
            .Select(p => (p, Factor: Convert(p.ProductCode, p.ReportUnit))).Where(x => x.Factor is > 0)
            .Select(x => new Cost(x.p.ProductCode, x.p.ReferenceMonth, x.p.Price / x.Factor!.Value, true)).ToList();
        // Cada unidade de nota vira a unidade do cadastro antes da média do mês: 2 FR 500ML a R$ 58 contam como 1.000 mL a R$ 0,116.
        var entries = (await receipts.Where(e => codes.Contains(e.Item.Code) && e.UnitPrice > 0 && e.Quantity > 0)
                .GroupBy(e => new { e.Item.Code, e.EntryDate.Year, e.EntryDate.Month, e.Unit })
                .Select(g => new { g.Key.Code, g.Key.Year, g.Key.Month, g.Key.Unit, Quantity = g.Sum(e => e.Quantity), Total = g.Sum(e => e.Quantity * e.UnitPrice) })
                .ToListAsync(token))
            .Select(g => (g, Factor: Convert(g.Code, g.Unit))).Where(x => x.Factor is > 0)
            .GroupBy(x => (x.g.Code, Month: new DateOnly(x.g.Year, x.g.Month, 1)))
            .Select(m => new Cost(m.Key.Code, m.Key.Month, m.Sum(x => x.g.Total) / m.Sum(x => x.g.Quantity * x.Factor!.Value), false)).ToList();
        var factors = await db.Set<Fiora.Domain.Entities.InventoryPosition>()
            .Where(p => codes.Contains(p.Item.Code) && p.Month <= end)
            .Select(p => new Factor(p.Item.Code, p.Month, p.PriceFactor)).Distinct().ToListAsync(token);
        return new InventoryCosts(financial.Concat(entries).OrderByDescending(c => c.Month).ThenByDescending(c => c.Financial).ToLookup(c => c.Code),
            factors.OrderByDescending(f => f.Month).ToLookup(f => f.Code));
    }
}
