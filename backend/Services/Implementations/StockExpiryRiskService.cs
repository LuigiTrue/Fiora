using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Models.Analytics;
using Fiora.Services.Intelligence;
using Fiora.Services.Interfaces;

namespace Fiora.Services.Implementatios;

public sealed class StockExpiryRiskService(IDbContextFactory<AppDbContext> factory, TimeProvider clock) : IStockExpiryRiskService
{
    public async Task<StockExpiryRisk> GetCurrentAsync(CancellationToken token = default)
    {
        await using var db = await factory.CreateDbContextAsync(token);
        return await ReadAsync(db, Today(), null, null, token);
    }

    private DateOnly Today()
    {
        var localTime = TimeZoneInfo.ConvertTimeBySystemTimeZoneId(clock.GetUtcNow(), "America/Sao_Paulo");
        return DateOnly.FromDateTime(localTime.DateTime);
    }

    public async Task<ExpiryHorizon> GetHorizonAsync(ItemType? category, CancellationToken token = default)
    {
        await using var db = await factory.CreateDbContextAsync(token);
        return await GetHorizonAsync(db, Today(), category, token);
    }

    internal static async Task<ExpiryHorizon> GetHorizonAsync(AppDbContext db, DateOnly today, ItemType? category, CancellationToken token)
    {
        var updated = await db.StockBalances.IgnoreQueryFilters().MaxAsync(b => (DateTime?)b.UpdatedAt, token);
        var risk = await ReadAsync(db, today, today.AddDays(90), category, token);
        var codes = risk.Lots.Select(l => l.Code).Distinct().ToArray();
        var costs = await InventoryCosts.ReadAsync(db, codes, today, token);
        var lots = risk.Lots.Select(lot => new ValuedRiskLot(lot, costs.UnitPrice(lot.Code, today))).ToArray();
        return new(today, updated, lots, risk.SharedLots);
    }

    private static async Task<StockExpiryRisk> ReadAsync(AppDbContext db, DateOnly today, DateOnly? through,
        ItemType? category, CancellationToken token)
    {
        var start = today.AddYears(-1).AddDays(1);
        // A validade é uma data de calendário armazenada à meia-noite UTC pelo importador.
        var firstValidity = today.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var stock = db.StockBalances.AsQueryable();
        if (category.HasValue) stock = stock.Where(b => b.Item.ItemType == category);
        if (through.HasValue)
        {
            var stop = through.Value.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            stock = stock.Where(b => b.Batch.Validity < stop);
        }
        var balances = from balance in stock
                       where balance.Batch.Validity >= firstValidity
                       group balance by new { balance.ItemId, balance.BatchId, balance.Batch.BatchNumber, balance.Batch.Validity } into lot
                       where lot.Sum(b => b.Quantity) > 0
                       select new { lot.Key.ItemId, lot.Key.BatchNumber, lot.Key.Validity, Stock = lot.Sum(b => b.Quantity) };

        var lots = await (from lot in balances
                          join item in db.Items on lot.ItemId equals item.Id
                          orderby lot.Validity, item.Code, lot.BatchNumber
                          select new { lot.ItemId, item.Code, item.Name, item.Unit, item.CatalogSettings!.MillilitersPerPackage, lot.BatchNumber, lot.Validity, lot.Stock })
            .ToListAsync(token);

        // O lote continua no código do filho, mas o consumo que o gasta é o da família: os lotes de todos os membros
        // são consumidos juntos, por validade (FEFO), com o consumo somado e os dias em que algum membro teve registro.
        var families = await ProductFamilies.LoadAsync(db, token);
        var members = families.Expand(lots.Select(l => families.MasterOf(l.ItemId)).Distinct());
        var history = await (from day in db.DailyConsumptions
                             where members.Contains(day.ItemId) && day.Date >= start && day.Date <= today
                             group day by day.ItemId into days
                             select new { ItemId = days.Key, Days = days.Count(), Net = days.Sum(d => d.Quantity) }).ToListAsync(token);
        var linked = members.Where(id => families.HasChildren(families.MasterOf(id))).ToArray();
        var dates = linked.Length == 0 ? [] : await db.DailyConsumptions
            .Where(d => linked.Contains(d.ItemId) && d.Date >= start && d.Date <= today)
            .Select(d => new { d.ItemId, d.Date }).Distinct().ToListAsync(token);
        var familyDays = dates.GroupBy(d => families.MasterOf(d.ItemId)).ToDictionary(g => g.Key, g => g.Select(d => d.Date).Distinct().Count());
        var basis = history.GroupBy(h => families.MasterOf(h.ItemId)).ToDictionary(g => g.Key,
            g => (Days: familyDays.TryGetValue(g.Key, out var days) ? days : g.Sum(h => h.Days), Net: g.Sum(h => h.Net)));

        var risk = new List<StockExpiryRiskLot>();
        var shared = 0;
        foreach (var family in lots.GroupBy(lot => families.MasterOf(lot.ItemId)))
        {
            var (recordedDays, net) = basis.TryGetValue(family.Key, out var found) ? (found.Days, (decimal?)found.Net) : (0, null);
            // Com saldo também fora do acesso, não há como saber quanto do consumo sai destes lotes.
            if (families.Partial(db.Access, family.Key)) { shared += family.Count(); continue; }
            decimal allocated = 0;
            foreach (var lot in family)
            {
                var expiry = DateOnly.FromDateTime(lot.Validity);
                decimal? projectedUse = null;
                if (net is decimal total)
                {
                    var remainingDays = expiry.DayNumber - today.DayNumber;
                    var demandThroughExpiry = Math.Max(0m, total) * remainingDays / recordedDays;
                    var use = Math.Clamp(demandThroughExpiry - allocated, 0m, lot.Stock);
                    allocated += use;
                    projectedUse = decimal.Round(use, 3, MidpointRounding.AwayFromZero);
                }
                var atRisk = lot.Stock - projectedUse.GetValueOrDefault();
                if (atRisk > 0)
                    risk.Add(new(lot.Code, lot.Name, lot.Unit, lot.BatchNumber, expiry, lot.Stock, recordedDays,
                        net, projectedUse, atRisk) { MillilitersPerPackage = lot.MillilitersPerPackage });
            }
        }
        return new(start, today, risk.OrderBy(lot => lot.Expiry).ThenBy(lot => lot.Code, StringComparer.Ordinal)
            .ThenBy(lot => lot.BatchNumber, StringComparer.Ordinal).ToArray(), shared);
    }
}
