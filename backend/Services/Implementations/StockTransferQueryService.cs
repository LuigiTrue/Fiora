using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Models.Analytics;
using Fiora.Services.Interfaces;

namespace Fiora.Services.Implementatios;

public sealed class StockTransferQueryService(IDbContextFactory<AppDbContext> factory) : IStockTransferQueryService
{
    public async Task<IReadOnlyList<StockTransferRow>> GetCurrentAsync(CancellationToken token = default)
    {
        await using var db = await factory.CreateDbContextAsync(token);
        var balances = from balance in db.StockBalances.AsNoTracking()
                       let item = balance.Item
                       let type = item.ItemType
                       let source = balance.Location.Code
                       where balance.Quantity > 0 && (source == Location.WarehouseCode || source == Location.CafCode)
                       where type == ItemType.CleaningDisinfectionAndWaste
                          || type == ItemType.SterilizationAndProcessControl
                          || (type == ItemType.ClinicalNutritionAndFormulas
                              && Regex.IsMatch(item.Name, @"(^|\W)(dietas?|f[oóÓ]rmulas?|nutri[cçÇ][aãÃ]o)($|\W)", RegexOptions.IgnoreCase)
                              && Regex.IsMatch(item.Name, @"(^|\W)entera(l|is)($|\W)", RegexOptions.IgnoreCase))
                       let destination = type == ItemType.CleaningDisinfectionAndWaste ? "Limpeza"
                           : type == ItemType.SterilizationAndProcessControl ? "CME" : "Nutrição"
                       orderby destination, item.Name, item.Code, source, balance.Batch.Validity, balance.Batch.BatchNumber, balance.Id
                       select new StockTransferRow(balance.Id, item.Code, item.Name, item.Unit, balance.Batch.BatchNumber,
                           DateOnly.FromDateTime(balance.Batch.Validity), source == Location.WarehouseCode ? "Almoxarifado" : "CAF",
                           destination, balance.Quantity);
        return await balances.ToListAsync(token);
    }
}
