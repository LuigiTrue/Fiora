using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Models.Analytics;
using Fiora.Services.Interfaces;
using Fiora.Services.Intelligence;

namespace Fiora.Services.Implementatios;

public sealed class AbcConsumptionDashboard(IDbContextFactory<AppDbContext> factory) : IAbcConsumptionDashboard
{
    public async Task<ItemType[]> GetCategoriesAsync(CancellationToken token)
    {
        await using var db = await factory.CreateDbContextAsync(token);
        return await db.MonthlyConsumptions.Select(m => m.Item.ItemType).Distinct().ToArrayAsync(token);
    }

    public async Task<AbcMonthOption[]> GetMonthsAsync(CancellationToken token)
    {
        await using var db = await factory.CreateDbContextAsync(token);
        var months = await db.MonthlyConsumptions.IgnoreQueryFilters().GroupBy(m => new { m.Year, m.Month })
            .Select(g => new { g.Key.Year, g.Key.Month, Complete = g.All(m => m.IsComplete) })
            .OrderByDescending(m => m.Year).ThenByDescending(m => m.Month).ToListAsync(token);
        var financialMonths = from m in db.MonthlyConsumptions
                              join p in db.MonthlyItemPrices on new { m.Item.Code, m.Year, m.Month }
                                  equals new { Code = p.ProductCode, p.ReferenceMonth.Year, p.ReferenceMonth.Month }
                              where p.ReportMonth == p.ReferenceMonth && p.UnitPurchasePrice > 0
                              select new { m.Year, m.Month };
        var receiptMonths = from m in db.MonthlyConsumptions
                            join e in EligibleReceipts(db) on new { m.ItemId, m.Year, m.Month }
                                equals new { e.ItemId, e.EntryDate.Year, e.EntryDate.Month }
                            select new { m.Year, m.Month };
        var available = (await financialMonths.Union(receiptMonths).ToListAsync(token)).ToHashSet();
        return months.Select(m => new AbcMonthOption(new(m.Year, m.Month, 1), m.Complete,
            available.Contains(new { m.Year, m.Month }))).ToArray();
    }

    public async Task<AbcDashboardResult> AnalyzeAsync(DateOnly from, DateOnly to, ItemType? category, CancellationToken token)
    {
        if (from.Day != 1 || to.Day != 1 || from > to) throw new ArgumentException("Intervalo de competências inválido.");
        await using var db = await factory.CreateDbContextAsync(token);
        return await AnalyzeAsync(db, from, to, category, token);
    }

    internal static async Task<AbcDashboardResult> AnalyzeAsync(AppDbContext db, DateOnly from, DateOnly to,
        ItemType? category, CancellationToken token)
    {
        var families = await ProductFamilies.LoadAsync(db, token);
        var consumption = db.MonthlyConsumptions.AsNoTracking().Where(m =>
            (m.Year > from.Year || m.Year == from.Year && m.Month >= from.Month) &&
            (m.Year < to.Year || m.Year == to.Year && m.Month <= to.Month));
        // Com famílias, a categoria que vale é a do mestre: o filtro acontece depois da troca pelo mestre.
        if (category.HasValue && families.IsEmpty) consumption = consumption.Where(m => m.Item.ItemType == category);
        var receipts = EligibleReceipts(db).Where(e => e.EntryDate >= from && e.EntryDate < to.AddMonths(1));
        var query = from m in consumption
                    join p in db.MonthlyItemPrices on new { m.Item.Code, m.Year, m.Month }
                        equals new { Code = p.ProductCode, p.ReferenceMonth.Year, p.ReferenceMonth.Month } into prices
                    from p in prices.DefaultIfEmpty()
                    select new AbcMonthSource(m.Item.Code, m.Item.Name, m.Item.ItemType, new DateOnly(m.Year, m.Month, 1),
                        m.TotalQuantity, m.IsComplete, m.Item.Unit, p.UnitPurchasePrice, p.ReportMonth)
                    {
                        Criticality = m.Item.CriticalityChanges.OrderByDescending(h => h.Version).Select(h => h.Criticality).FirstOrDefault(),
                        MillilitersPerPackage = m.Item.CatalogSettings!.MillilitersPerPackage,
                        PriceUnit = p.ReportUnit,
                        ItemName = m.Item.Name,
                        Receipts = receipts.Where(e => e.ItemId == m.ItemId && e.EntryDate.Year == m.Year && e.EntryDate.Month == m.Month
                                && (p.UnitPurchasePrice == null || p.UnitPurchasePrice <= 0 || p.ReportMonth == null || p.ReportMonth != p.ReferenceMonth))
                            .OrderBy(e => e.EntryDate).ThenBy(e => e.Id)
                            .Select(e => new AbcPriceReceipt(e.EntryDate, e.InvoiceNumber!, e.Supplier, e.Unit, e.Quantity, e.UnitPrice)).ToList()
                    };
        var rows = await query.ToArrayAsync(token);
        if (!families.IsEmpty)
        {
            rows = await ToMastersAsync(db, rows, families, token);
            if (category.HasValue) rows = rows.Where(r => r.Category == category).ToArray();
        }
        // Mês importado sem consumo dos produtos visíveis é consumo zero, não mês ausente.
        var imported = db.Access.All ? null : (await db.MonthlyConsumptions.IgnoreQueryFilters().AsNoTracking()
            .Select(m => new { m.Year, m.Month }).Distinct().ToListAsync(token)).Select(m => new DateOnly(m.Year, m.Month, 1)).ToHashSet();
        return Calculate(rows, from, to, imported);
    }

    /// <summary>
    /// Troca cada filho pelo mestre da família (código, nome, categoria e criticidade do mestre). O preço e a conversão
    /// por embalagem continuam os do filho: o valor de cada filho é calculado antes da soma do mês.
    /// </summary>
    private static async Task<AbcMonthSource[]> ToMastersAsync(AppDbContext db, AbcMonthSource[] rows, ProductFamilies families,
        CancellationToken token)
    {
        var codes = rows.Select(r => families.MasterOf(r.Code)).Distinct().ToArray();
        var masters = await db.Items.AsNoTracking().Where(i => codes.Contains(i.Code)).Select(i => new
        {
            i.Code, i.Name, i.ItemType,
            Criticality = i.CriticalityChanges.OrderByDescending(h => h.Version).Select(h => h.Criticality).FirstOrDefault()
        }).ToDictionaryAsync(i => i.Code, token);
        return rows.Select(r => families.MasterOf(r.Code) is var code && code != r.Code && masters.TryGetValue(code, out var m)
            ? r with { Code = m.Code, Name = m.Name, Category = m.ItemType, Criticality = m.Criticality } : r).ToArray();
    }

    public static AbcDashboardResult Calculate(IReadOnlyList<AbcMonthSource> source, DateOnly from, DateOnly to,
        IReadOnlySet<DateOnly>? imported = null)
    {
        var months = new List<DateOnly>();
        for (var m = from; m <= to; m = m.AddMonths(1)) months.Add(m);
        var observed = imported ?? source.Select(r => r.Month).ToHashSet();
        // Uma família tem várias linhas no mesmo mês (uma por filho): cada uma é valorizada e depois somada.
        var products = source.GroupBy(r => r.Code).Select(group =>
        {
            var byMonth = group.GroupBy(r => r.Month).ToDictionary(g => g.Key, g => Merge(g.Select(Detail).ToList()));
            return new AbcProduct(group.Key, group.First().Name, months.Select(m => byMonth.TryGetValue(m, out var detail)
                ? detail : new AbcMonthDetail(m, null, null, null, null, null, "Sem registro de consumo")).ToArray()) { Criticality = group.First().Criticality };
        }).OrderByDescending(p => p.Value).ThenBy(p => p.Code, StringComparer.Ordinal).ToArray();
        // Devoluções reduzem o valor do produto ao longo do período. Saldos líquidos credores
        // permanecem auditáveis, fora do denominador da curva de consumo positivo.
        var eligible = products.Where(p => p.Value >= 0).ToArray();
        var total = eligible.Sum(p => p.Value!.Value);
        decimal running = 0;
        if (total > 0)
        {
            for (var i = 0; i < eligible.Length; i++)
            {
                var product = eligible[i];
                product.Rank = i + 1;
                product.Class = running < total * 0.80m ? "A" : running < total * 0.95m ? "B" : "C";
                running += product.Value!.Value;
                product.Share = product.Value / total * 100m;
                product.Cumulative = running / total * 100m;
            }
        }
        var classes = new[] { "A", "B", "C" }.Select(c =>
        {
            var members = eligible.Where(p => p.Class == c).ToArray();
            var value = members.Sum(p => p.Value!.Value);
            return new AbcClassSummary(c, members.Length, value, total > 0 ? value / total * 100m : null);
        }).ToArray();
        var missing = months.Where(m => !observed.Contains(m)).ToArray();
        return new(products, classes, missing, total, missing.Length > 0 || products.Any(p => p.HasIssues));
    }

    /// <summary>Soma os meses dos filhos de uma família. Valor parcial quando algum filho ficou sem preço.</summary>
    private static AbcMonthDetail Merge(IReadOnlyList<AbcMonthDetail> details)
    {
        if (details.Count == 1) return details[0];
        var quantity = details.Sum(d => d.Quantity ?? 0);
        var priced = details.Where(d => d.Value.HasValue).ToList();
        decimal? value = priced.Count > 0 ? priced.Sum(d => d.Value!.Value) : null;
        var issues = details.Select(d => d.Issue).OfType<string>().Distinct().ToList();
        if (priced.Count > 0 && priced.Count < details.Count) issues.Insert(0, "Preço indisponível em parte da família");
        var main = details.OrderByDescending(d => Math.Abs(d.Value ?? 0)).First();
        return new(main.Month, quantity, main.Unit, value.HasValue && quantity != 0 ? value / quantity : null,
            priced.Count > 0 ? main.Month : null, value, issues.Count > 0 ? string.Join(" · ", issues) : null, main.PriceSource)
        {
            Receipts = details.SelectMany(d => d.Receipts).OrderBy(r => r.Date).ToList()
        };
    }

    private static IQueryable<StockEntry> EligibleReceipts(AppDbContext db) =>
        db.StockEntries.Where(e => e.DocumentTypeCode == "1" && e.InvoiceNumber != null && e.InvoiceNumber.Trim() != ""
            && e.Quantity > 0 && e.UnitPrice > 0);

    private static AbcMonthDetail Detail(AbcMonthSource row)
    {
        var source = AbcPriceSource.Unavailable;
        decimal? price = null;
        decimal? unitPrice = null;
        string? issue = null;
        // Cada preço vai para a unidade do cadastro antes do valor: nota em "FR 500ML" vira preço por mL.
        decimal? Factor(string? unit) => PackagePricing.Factor(unit, row.ItemUnit, row.ItemName, row.MillilitersPerPackage);
        var converted = row.Receipts.Select(e => (Receipt: e, Factor: Factor(e.Unit))).Where(x => x.Factor is > 0).ToList();
        if (row.Price > 0 && row.PriceMonth == row.Month && Factor(row.PriceUnit) is decimal financial)
        {
            source = AbcPriceSource.Financial;
            price = row.Price;
            unitPrice = price / financial;
        }
        else if (converted.Count > 0)
        {
            source = AbcPriceSource.StockEntries;
            price = converted.Sum(x => x.Receipt.Quantity * x.Receipt.UnitPrice) / converted.Sum(x => x.Receipt.Quantity);
            unitPrice = converted.Sum(x => x.Receipt.Quantity * x.Receipt.UnitPrice) / converted.Sum(x => x.Receipt.Quantity * x.Factor!.Value);
            if (converted.Count < row.Receipts.Count) issue = "Nota em embalagem sem volume conhecido fora da média";
        }
        else if (row.Receipts.Count > 0)
            issue = "Nota em embalagem sem volume conhecido · cadastre o volume por embalagem";
        else
        {
            issue = row.Price is null or <= 0 ? "Preço indisponível"
                : row.PriceMonth == null ? "Competência do preço financeiro não comprovada"
                : $"Preço financeiro de {row.PriceMonth:MM/yyyy}";
            issue += " · sem entrada elegível no mês";
        }
        if (!row.Complete) issue = issue == null ? "Consumo com cobertura parcial" : issue + " · cobertura parcial";
        return new(row.Month, row.Quantity, row.ItemUnit, unitPrice, unitPrice.HasValue ? row.Month : null, row.Quantity * unitPrice, issue, source)
        {
            SourcePrice = price,
            MillilitersPerPackage = row.MillilitersPerPackage,
            Receipts = source == AbcPriceSource.StockEntries ? converted.Select(x => x.Receipt).ToList() : []
        };
    }
}
