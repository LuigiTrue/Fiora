using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Models.Analytics;

namespace Fiora.Services.Implementatios;

/// <summary>
/// Valor unitário de um produto em uma competência. <c>Origin</c> é a competência em que o valor foi definido;
/// quando é anterior a <c>Month</c>, o valor foi herdado. Preço por embalagem, na mesma base do relatório financeiro.
/// </summary>
/// <param name="Opening">Estoque de abertura usado na ponderação das entradas, convertido para embalagens; nulo quando desconhecido.</param>
/// <param name="Received">Quantidade recebida com nota na competência de origem (somente para entradas).</param>
/// <param name="PreviousPrice">Valor do mês anterior que entrou na ponderação, quando houve.</param>
public sealed record ResolvedUnitPrice(DateOnly Month, decimal Price, UnitPriceSource Source, DateOnly Origin,
    decimal? Opening = null, decimal? Received = null, decimal? PreviousPrice = null)
{
    public bool Inherited => Origin < Month;
}

/// <summary>
/// Hierarquia única de valor unitário por produto e competência:
/// 1. valor informado nas configurações do produto;
/// 2. relatório financeiro (R_SAI_SETOR_ESP_CONSO) da competência, quando positivo e não atribuído a outro mês;
/// 3. entradas com nota da competência (R_RESUMO_ENTRADA), ponderadas com o estoque de abertura ao valor do mês anterior;
/// 4. o valor do mês anterior, resolvido pela mesma hierarquia, até encontrar um valor.
/// </summary>
public sealed class UnitPriceBook
{
    private sealed record Received(decimal Quantity, decimal Value);

    private readonly Dictionary<string, int> _codes;
    private readonly Dictionary<int, decimal?> _volumes;
    private readonly Dictionary<(int Item, DateOnly Month), decimal> _manual;
    private readonly Dictionary<(int Item, DateOnly Month), decimal> _financial;
    private readonly Dictionary<(int Item, DateOnly Month), Received> _entries;
    private readonly Dictionary<DateOnly, DateOnly?> _openingDays;
    private readonly Dictionary<(int Item, DateOnly Day), decimal> _openingStock;
    private readonly Dictionary<int, DateOnly> _first;
    private readonly Dictionary<int, List<ResolvedUnitPrice?>> _timeline = new();

    private UnitPriceBook(Dictionary<string, int> codes, Dictionary<int, decimal?> volumes,
        Dictionary<(int, DateOnly), decimal> manual, Dictionary<(int, DateOnly), decimal> financial,
        Dictionary<(int, DateOnly), Received> entries, Dictionary<DateOnly, DateOnly?> openingDays,
        Dictionary<(int, DateOnly), decimal> openingStock)
    {
        _codes = codes;
        _volumes = volumes;
        _manual = manual;
        _financial = financial;
        _entries = entries;
        _openingDays = openingDays;
        _openingStock = openingStock;
        _first = manual.Keys.Concat(financial.Keys).Concat(entries.Keys)
            .GroupBy(k => k.Item1).ToDictionary(g => g.Key, g => g.Min(k => k.Item2));
    }

    private static DateOnly MonthOf(DateOnly day) => new(day.Year, day.Month, 1);

    /// <summary>Carrega as fontes dos produtos informados (todos quando nulo) até a competência de <paramref name="through"/>.</summary>
    public static async Task<UnitPriceBook> ReadAsync(AppDbContext db, IReadOnlyCollection<int>? itemIds, DateOnly through,
        CancellationToken token)
    {
        var end = MonthOf(through);
        var after = end.AddMonths(1);
        var items = db.Items.AsNoTracking();
        if (itemIds != null) items = items.Where(i => itemIds.Contains(i.Id));
        var catalog = await items.Select(i => new { i.Id, i.Code, Volume = i.CatalogSettings!.MillilitersPerPackage }).ToListAsync(token);
        var ids = catalog.Select(i => i.Id).ToArray();
        var codes = catalog.Select(i => i.Code).ToArray();
        var byCode = catalog.ToDictionary(i => i.Code, i => i.Id, StringComparer.Ordinal);

        var manual = await db.ManualItemPrices.AsNoTracking().Where(p => ids.Contains(p.ItemId) && p.Month <= end)
            .ToDictionaryAsync(p => (p.ItemId, p.Month), p => p.UnitPrice, token);
        // Um preço cuja data no relatório contradiz a competência importada não vale para ela.
        var financial = (await db.MonthlyItemPrices.AsNoTracking().Where(p => codes.Contains(p.ProductCode) &&
                p.ReferenceMonth <= end && p.UnitPurchasePrice > 0 && (p.ReportMonth == null || p.ReportMonth == p.ReferenceMonth))
            .Select(p => new { p.ProductCode, p.ReferenceMonth, Price = p.UnitPurchasePrice!.Value }).ToListAsync(token))
            .ToDictionary(p => (byCode[p.ProductCode], p.ReferenceMonth), p => p.Price);
        var entries = (await db.StockEntries.AsNoTracking().Where(e => ids.Contains(e.ItemId) && e.EntryDate < after &&
                e.DocumentTypeCode == "1" && e.InvoiceNumber != null && e.InvoiceNumber.Trim() != "" && e.Quantity > 0 && e.UnitPrice > 0)
            .GroupBy(e => new { e.ItemId, e.EntryDate.Year, e.EntryDate.Month })
            .Select(g => new { g.Key.ItemId, g.Key.Year, g.Key.Month, Quantity = g.Sum(e => e.Quantity), Value = g.Sum(e => e.Quantity * e.UnitPrice) })
            .ToListAsync(token))
            .ToDictionary(e => (e.ItemId, new DateOnly(e.Year, e.Month, 1)), e => new Received(e.Quantity, e.Value));

        // Estoque de abertura: a última fotografia do espelho tirada no mês anterior ao das entradas.
        var entryMonths = entries.Keys.Select(k => k.Item2).Distinct().ToArray();
        var openingDays = new Dictionary<DateOnly, DateOnly?>();
        var openingStock = new Dictionary<(int, DateOnly), decimal>();
        if (entryMonths.Length > 0)
        {
            var first = entryMonths.Min().AddMonths(-1);
            var days = await db.StockSnapshots.AsNoTracking().Where(s => s.Day >= first && s.Day < end)
                .Select(s => s.Day).Distinct().ToListAsync(token);
            foreach (var month in entryMonths)
                openingDays[month] = days.Where(d => d < month && d >= month.AddMonths(-1)).Select(d => (DateOnly?)d).Max();
            var needed = openingDays.Values.OfType<DateOnly>().Distinct().ToArray();
            if (needed.Length > 0)
                openingStock = (await db.StockSnapshots.AsNoTracking().Where(s => needed.Contains(s.Day) && ids.Contains(s.ItemId))
                    .GroupBy(s => new { s.ItemId, s.Day }).Select(g => new { g.Key.ItemId, g.Key.Day, Quantity = g.Sum(s => s.Quantity) })
                    .ToListAsync(token)).ToDictionary(s => (s.ItemId, s.Day), s => s.Quantity);
        }
        return new(byCode, catalog.ToDictionary(i => i.Id, i => i.Volume), manual, financial, entries, openingDays, openingStock);
    }

    public int? ItemId(string code) => _codes.TryGetValue(code, out var id) ? id : null;

    public ResolvedUnitPrice? Resolve(string code, DateOnly month) => ItemId(code) is int id ? Resolve(id, month) : null;

    /// <summary>Valor por embalagem do produto na competência, ou nulo quando nenhuma fonte até ela traz valor.</summary>
    public ResolvedUnitPrice? Resolve(int itemId, DateOnly month)
    {
        month = MonthOf(month);
        if (!_first.TryGetValue(itemId, out var first) || month < first) return null;
        if (!_timeline.TryGetValue(itemId, out var timeline)) _timeline[itemId] = timeline = [];
        // A linha do tempo cresce do primeiro mês com fonte até a competência pedida.
        for (var current = first.AddMonths(timeline.Count); current <= month; current = current.AddMonths(1))
            timeline.Add(Compute(itemId, current, timeline.Count > 0 ? timeline[^1] : null));
        var index = (month.Year - first.Year) * 12 + month.Month - first.Month;
        return timeline[index];
    }

    /// <summary>Valor por unidade de consumo: divide pelo volume da embalagem quando o produto é medido em mL.</summary>
    public decimal? UnitPrice(int itemId, DateOnly month) =>
        Resolve(itemId, month)?.Price / (_volumes.GetValueOrDefault(itemId) ?? 1m);

    private ResolvedUnitPrice? Compute(int item, DateOnly month, ResolvedUnitPrice? previous)
    {
        if (_manual.TryGetValue((item, month), out var manual)) return new(month, manual, UnitPriceSource.Manual, month);
        if (_financial.TryGetValue((item, month), out var financial)) return new(month, financial, UnitPriceSource.Financial, month);
        if (_entries.TryGetValue((item, month), out var received))
        {
            decimal? opening = null;
            if (_openingDays.GetValueOrDefault(month) is DateOnly day)
                opening = Math.Max(0m, _openingStock.GetValueOrDefault((item, day))) / (_volumes.GetValueOrDefault(item) ?? 1m);
            // O saldo que já estava em estoque mantém o valor anterior; só as unidades recebidas trazem o preço das notas.
            var carried = previous != null && opening > 0 ? opening.Value : 0m;
            var price = (carried * (previous?.Price ?? 0m) + received.Value) / (carried + received.Quantity);
            return new(month, decimal.Round(price, 6, MidpointRounding.AwayFromZero), UnitPriceSource.StockEntries, month,
                opening, received.Quantity, carried > 0 ? previous!.Price : null);
        }
        return previous == null ? null : previous with { Month = month };
    }
}
