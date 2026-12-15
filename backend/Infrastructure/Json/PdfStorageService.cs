using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain;
using Fiora.Domain.Entities;

namespace Fiora.Infrastructure.Json;

public class PdfStorageService(
    IDbContextFactory<AppDbContext> dbContextFactory)
{
    private static readonly Dictionary<string, string> LocationNames = new()
    {
        { Location.WarehouseCode, "Almoxarifado" },
        { "997", "Farmacia Central" },
        { "998", "Farmacia Centro Cirurgico" },
        { Location.CafCode, "CAF" },
        { "1059", "Fracionamento" }
    };

    private readonly IDbContextFactory<AppDbContext> _dbContextFactory = dbContextFactory;

    public async Task SaveAsync(List<ProductStock> produtos, Action<int, int>? progress = null)
    {
        await using var context = await _dbContextFactory.CreateDbContextAsync();
        await using var transaction = await context.Database.BeginTransactionAsync();

        var now = DateTime.UtcNow;
        var importedItemCodes = new HashSet<string>();
        var importedBalanceKeys = new HashSet<StockBalanceKey>();
        // O mesmo lote pode vir em mais de uma linha (validades diferentes no Soul MV): soma as quantidades.
        var importedBalances = new Dictionary<StockBalanceKey, StockBalance>();
        var importedBatches = new HashSet<Batch>();

        await context.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(1380997444)");
        var itemsByCode = await context.Items.Include(i => i.CatalogSettings).ToDictionaryAsync(item => item.Code);
        var rules = await context.Set<StockExportRule>().AsNoTracking().ToDictionaryAsync(r => r.ItemId);
        var locationsByCode = await context.Locations.ToDictionaryAsync(location => location.Code);

        var processed = 0;
        progress?.Invoke(processed, produtos.Count);
        foreach (var produto in produtos)
        {
            var code = produto.Code.Trim();
            if (string.IsNullOrWhiteSpace(code))
            {
                progress?.Invoke(++processed, produtos.Count);
                continue;
            }

            importedItemCodes.Add(code);

            if (!itemsByCode.TryGetValue(code, out var item))
            {
                item = new Item
                {
                    Code = code,
                    Name = produto.Name.Trim(),
                    Unit = produto.Unit.Trim(),
                    ItemType = ItemTypeClassifier.Classify(produto.Name),
                    IsActive = true,
                    CreatedAt = now
                };

                await context.Items.AddAsync(item);
                await context.SaveChangesAsync();
                itemsByCode[item.Code] = item;
            }
            else
            {
                if (item.CatalogSettings == null || item.CatalogSettings.LocationOnly)
                {
                    item.Name = produto.Name.Trim();
                    item.Unit = produto.Unit.Trim();
                    item.ItemType = ItemTypeClassifier.ClassifyForStockUpdate(produto.Name, item.ItemType);
                }
                item.IsActive = true;
                item.UpdatedAt = now;
            }

            rules.TryGetValue(item.Id, out var rule);
            rule?.CheckSourceUnit(produto.Unit, code);
            if (rule?.TargetUnit is string targetUnit)
                item.Unit = targetUnit;

            foreach (var lote in produto.Batches)
            {
                var batchNumber = lote.Batch.Trim();
                DateTime validity;
                if (batchNumber.Length == 0)
                {
                    // Produto sem controle de lote: o saldo entra num lote próprio, sem validade.
                    batchNumber = Batch.Untracked;
                    validity = Batch.NoExpiry;
                }
                else if (lote.Validity is null)
                    continue;
                else
                    validity = ToUtc(lote.Validity.Value);
                var batch = await context.Batches
                    .FirstOrDefaultAsync(existingBatch =>
                        existingBatch.ItemId == item.Id &&
                        existingBatch.BatchNumber == batchNumber);

                if (batch is null)
                {
                    batch = new Batch
                    {
                        Item = item,
                        BatchNumber = batchNumber,
                        Validity = validity,
                        CreatedAt = now
                    };

                    await context.Batches.AddAsync(batch);
                    await context.SaveChangesAsync();
                }
                else
                {
                    // Com duas validades para o mesmo lote, vale a mais próxima.
                    batch.Validity = importedBatches.Contains(batch) && batch.Validity < validity ? batch.Validity : validity;
                    batch.UpdatedAt = now;
                }
                importedBatches.Add(batch);

                foreach (var local in lote.Locations)
                {
                    var locationCode = local.LocationId.Trim();
                    if (string.IsNullOrWhiteSpace(locationCode))
                        continue;

                    if (!locationsByCode.TryGetValue(locationCode, out var location))
                    {
                        location = new Location
                        {
                            Code = locationCode,
                            Name = GetLocationName(locationCode),
                            IsActive = true
                        };

                        await context.Locations.AddAsync(location);
                        await context.SaveChangesAsync();
                        locationsByCode[location.Code] = location;
                    }
                    else
                    {
                        location.Name = GetLocationName(locationCode);
                        location.IsActive = true;
                    }

                    var key = new StockBalanceKey(item.Id, batch.Id, location.Id);
                    importedBalanceKeys.Add(key);
                    var quantity = rule?.ConvertQuantity(local.Quantity, code) ?? local.Quantity;
                    if (importedBalances.TryGetValue(key, out var repeated))
                    {
                        repeated.Quantity += quantity;
                        continue;
                    }

                    var stockBalance = await context.StockBalances
                        .FirstOrDefaultAsync(balance =>
                            balance.ItemId == item.Id &&
                            balance.BatchId == batch.Id &&
                            balance.LocationId == location.Id);

                    if (stockBalance is null)
                    {
                        stockBalance = new StockBalance
                        {
                            Item = item,
                            Batch = batch,
                            Location = location,
                            Quantity = quantity,
                            UpdatedAt = now
                        };

                        await context.StockBalances.AddAsync(stockBalance);
                    }
                    else
                    {
                        stockBalance.Quantity = quantity;
                        stockBalance.UpdatedAt = now;
                    }
                    importedBalances[key] = stockBalance;
                }
            }
            progress?.Invoke(++processed, produtos.Count);
        }

        var staleBalances = await context.StockBalances.ToListAsync();
        context.StockBalances.RemoveRange(staleBalances
            .Where(balance => !importedBalanceKeys.Contains(
                new StockBalanceKey(balance.ItemId, balance.BatchId, balance.LocationId))));

        foreach (var item in itemsByCode.Values.Where(item => !importedItemCodes.Contains(item.Code)))
        {
            item.IsActive = false;
            item.UpdatedAt = now;
        }

        await context.SaveChangesAsync();

        var orphanBatches = await context.Batches
            .Where(batch => !context.StockBalances.Any(balance => balance.BatchId == batch.Id))
            .ToListAsync();

        context.Batches.RemoveRange(orphanBatches);
        await context.SaveChangesAsync();
        await Fiora.Services.Import.InventoryPositionCapture.RecordAsync(context, now, fromPdf: true);
        await transaction.CommitAsync();

    }

    private static string GetLocationName(string code)
    {
        return LocationNames.TryGetValue(code, out var name) ? name : code;
    }

    private static DateTime ToUtc(DateTime date)
    {
        if (date.Kind == DateTimeKind.Utc)
            return date;

        if (date.Kind == DateTimeKind.Local)
            return date.ToUniversalTime();

        return DateTime.SpecifyKind(date, DateTimeKind.Utc);
    }

    private readonly record struct StockBalanceKey(int ItemId, int BatchId, int LocationId);
}
