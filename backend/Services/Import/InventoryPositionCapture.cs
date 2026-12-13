using Microsoft.EntityFrameworkCore;
using Fiora.Data;

namespace Fiora.Services.Import;

public static class InventoryPositionCapture
{
    // Called inside the stock import transaction, after saving all balances and taking the catalog lock.
    public static async Task RecordAsync(AppDbContext db, DateTime utc, bool fromPdf = false)
    {
        var local = TimeZoneInfo.ConvertTimeFromUtc(utc, TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo"));
        var month = new DateOnly(local.Year, local.Month, 1);
        await db.Set<Domain.Entities.InventoryPosition>().Where(p => p.Month == month).ExecuteDeleteAsync();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO inventory_positions ("Month", "ItemId", "LocationId", "CapturedAt", "Quantity", "CapturedUnit", "PriceFactor")
            SELECT {month}, b."ItemId", b."LocationId", {utc}, SUM(b."Quantity"), i."Unit",
                   CASE WHEN {fromPdf} THEN COALESCE(r."PriceFactor", 1) ELSE 1 END
            FROM stock_balances b JOIN items i ON i."Id" = b."ItemId"
            LEFT JOIN stock_export_rules r ON r."ItemId" = b."ItemId"
            GROUP BY b."ItemId", b."LocationId", i."Unit", r."PriceFactor"
            """);
        await RecordDayAsync(db, DateOnly.FromDateTime(local), utc);
    }

    // Daily lot-level history. The mirror replaces balances, so this is the only record of past positions.
    // Validity follows DateOnly.FromDateTime over the stored UTC value, as the other stock queries do.
    private static async Task RecordDayAsync(AppDbContext db, DateOnly day, DateTime utc)
    {
        await db.StockSnapshots.Where(s => s.Day == day).ExecuteDeleteAsync();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO stock_snapshots ("Day", "LocationId", "ItemId", "BatchNumber", "Validity", "Quantity", "Unit", "CapturedAt")
            SELECT {day}, b."LocationId", b."ItemId", t."BatchNumber", (t."Validity" AT TIME ZONE 'UTC')::date,
                   SUM(b."Quantity"), i."Unit", {utc}
            FROM stock_balances b
            JOIN batches t ON t."Id" = b."BatchId"
            JOIN items i ON i."Id" = b."ItemId"
            GROUP BY b."LocationId", b."ItemId", t."BatchNumber", t."Validity", i."Unit"
            """);
    }
}
