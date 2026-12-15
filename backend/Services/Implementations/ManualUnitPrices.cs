using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Models.Analytics;
using Fiora.Services.Import;

namespace Fiora.Services.Implementatios;

/// <summary>Valor de uma competência na ficha do produto: o vigente pela hierarquia e o informado manualmente, se houver.</summary>
public sealed record ProductPriceMonth(DateOnly Month, decimal? Price, UnitPriceSource? Source, DateOnly? Origin,
    decimal? Opening, decimal? Received, decimal? PreviousPrice, decimal? Manual, string? ManualBy, DateTime? ManualAt);

/// <summary>Os 12 meses até a competência pedida, em ordem decrescente. Valores por embalagem, na base do relatório financeiro.</summary>
public sealed record ProductPrices(int ItemId, string Code, string Unit, decimal? MillilitersPerPackage, DateOnly Today,
    IReadOnlyList<ProductPriceMonth> Months);

public sealed record ManualPriceInput(DateOnly Month, decimal? UnitPrice);

public sealed class ManualUnitPrices(IDbContextFactory<AppDbContext> factory, TimeProvider clock)
{
    public const int Months = 12;

    public async Task<ProductPrices?> ReadAsync(int itemId, DateOnly? through, CancellationToken token)
    {
        await using var db = await factory.CreateDbContextAsync(token);
        var item = await db.Items.AsNoTracking().Where(i => i.Id == itemId)
            .Select(i => new { i.Id, i.Code, i.Unit, Volume = i.CatalogSettings!.MillilitersPerPackage }).SingleOrDefaultAsync(token);
        if (item == null) return null;
        var today = ReportCalendar.Today(clock);
        var current = new DateOnly(today.Year, today.Month, 1);
        var end = through is DateOnly t && new DateOnly(t.Year, t.Month, 1) < current ? new DateOnly(t.Year, t.Month, 1) : current;
        var book = await UnitPriceBook.ReadAsync(db, [itemId], end, token);
        var start = end.AddMonths(1 - Months);
        var manual = await db.ManualItemPrices.AsNoTracking().Where(p => p.ItemId == itemId && p.Month >= start && p.Month <= end)
            .ToDictionaryAsync(p => p.Month, token);
        var months = Enumerable.Range(0, Months).Select(i => end.AddMonths(-i)).Select(m =>
        {
            var price = book.Resolve(itemId, m);
            var typed = manual.GetValueOrDefault(m);
            return new ProductPriceMonth(m, price?.Price, price?.Source, price?.Origin, price?.Opening, price?.Received,
                price?.PreviousPrice, typed?.UnitPrice, typed?.UpdatedBy, typed?.UpdatedAt);
        }).ToArray();
        return new(item.Id, item.Code, item.Unit, item.Volume, today, months);
    }

    public string? Validate(ManualPriceInput input)
    {
        var today = ReportCalendar.Today(clock);
        if (input.Month.Day != 1) return "Informe a competência pelo primeiro dia do mês.";
        if (input.Month > new DateOnly(today.Year, today.Month, 1)) return "Não é possível informar valor para uma competência futura.";
        if (input.UnitPrice is decimal p && (p <= 0 || p >= 1_000_000_000_000m || decimal.Round(p, 6) != p))
            return "Informe um valor positivo com até seis casas decimais.";
        return null;
    }

    /// <summary>Grava ou remove (valor nulo) o valor manual da competência. Retorna falso quando o produto não existe.</summary>
    public async Task<bool> SaveAsync(int itemId, ManualPriceInput input, string by, CancellationToken token)
    {
        await using var db = await factory.CreateDbContextAsync(token);
        if (!await db.Items.AnyAsync(i => i.Id == itemId, token)) return false;
        var row = await db.ManualItemPrices.FindAsync([itemId, input.Month], token);
        if (input.UnitPrice is not decimal price)
        {
            if (row != null) db.ManualItemPrices.Remove(row);
        }
        else
        {
            if (row == null) db.ManualItemPrices.Add(row = new() { ItemId = itemId, Month = input.Month });
            row.UnitPrice = price;
            row.UpdatedBy = by.Length > 256 ? by[..256] : by;
            row.UpdatedAt = clock.GetUtcNow().UtcDateTime;
        }
        await db.SaveChangesAsync(token);
        return true;
    }
}
