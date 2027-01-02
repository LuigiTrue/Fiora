using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Models.Purchasing;

namespace Fiora.Services.Purchasing;

public sealed partial class PurchaseRequestService
{
    private static readonly TimeZoneInfo Brasilia = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
    private static DateOnly LocalDate(DateTimeOffset value) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(value, Brasilia).DateTime);
    private static string Fingerprint<T>(T value) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));

    private async Task Generate(AppDbContext db, PurchaseRequest request, PurchaseStage stage, Coverage policy, IReadOnlyCollection<int>? onlyItems)
    {
        var scope = await ScopeAsync(db);
        policy = policy with { Days = Coverage.PurchaseDays, Manual = true, ThirtyDayProjection = true };
        policy.Validate();
        var reference = request.Reference;
        var first = reference.AddDays(-policy.Lag - 364);
        var month = new DateOnly(reference.Year, reference.Month, 1);
        var previousMonth = month.AddMonths(-1);
        var lines = await db.Set<PurchaseLine>().Where(l => l.RequestId == request.Id && l.Section == stage.Section &&
            (onlyItems == null || onlyItems.Contains(l.ItemId))).ToListAsync();
        var ids = lines.Select(l => l.ItemId).ToArray();
        // A linha é do mestre: consumo, lotes, SCs e carrinhos dos filhos somam nele (ponto único em ProductFamilies).
        var families = await Fiora.Services.Intelligence.ProductFamilies.LoadAsync(db, default);
        var members = families.Expand(ids);
        var codes = families.Expand(lines.Select(l => l.Code));
        var days = (await db.DailyConsumptions.AsNoTracking().Where(d => members.Contains(d.ItemId) && d.Date >= first && d.Date <= reference)
            .Select(d => new { d.ItemId, d.Date, d.Quantity }).ToListAsync())
            .GroupBy(d => (Item: families.MasterOf(d.ItemId), d.Date)).Select(g => new { g.Key.Item, g.Key.Date, Quantity = g.Sum(d => d.Quantity) })
            .OrderBy(d => d.Date).ToLookup(d => d.Item);
        var imports = (await db.ConsumptionImports.Where(i => i.RecordedThrough >= first && i.ReferenceMonth <= month)
            .OrderBy(i => i.ImportedAt).Select(i => new DiarySource(i.Id, i.SourceFileName, i.ReferenceMonth, i.RecordedThrough, i.ImportedAt)).ToListAsync())
            .ToLookup(i => i.Month);
        var availability = new Dictionary<DateOnly,(DateOnly Date, DiarySource? Source)>();
        for (var day = first; day <= reference; day = day.AddDays(1))
        {
            var import = imports[new(day.Year, day.Month, 1)].FirstOrDefault(i => i.Through >= day);
            var assumed = day.AddDays(policy.Lag);
            availability[day] = (import != null && LocalDate(import.Imported) > assumed ? LocalDate(import.Imported) : assumed, import);
        }
        // Só os estoques do pedido contam no saldo (decisão de 14/12/2026). Os lotes dos demais ficam na memória,
        // marcados como não elegíveis, para a conferência.
        var stockKnown = await db.StockBalances.AnyAsync();
        var stock = (await db.StockBalances.Where(s => members.Contains(s.ItemId)).OrderBy(s => s.Id)
            .Select(s => new { s.ItemId, s.Location.Code, s.Batch.BatchNumber, s.Batch.Validity, s.Quantity, s.UpdatedAt })
            .ToListAsync()).ToLookup(s => families.MasterOf(s.ItemId));
        var prices = (await db.MonthlyItemPrices.AsNoTracking()
            .Where(p => codes.Contains(p.ProductCode) && p.UnitPurchasePrice > 0 &&
                (p.ReferenceMonth == month || p.ReferenceMonth == previousMonth))
            .OrderByDescending(p => p.ReferenceMonth)
            .Select(p => new { p.ProductCode, p.UnitPurchasePrice, p.ReferenceMonth }).ToListAsync())
            .ToLookup(p => p.ProductCode);
        // Mestre sem preço no mês usa o preço mais recente de um filho: a unidade da família é a mesma.
        var familyPrice = (string code) => prices[code].Concat(families.ChildrenOf(code).SelectMany(c => prices[c]))
            .OrderByDescending(p => p.ReferenceMonth).ThenBy(p => p.ProductCode == code ? 0 : 1).FirstOrDefault();
        var abc = (await db.AbcClassificationResults.Where(a => ids.Contains(a.ItemId) && a.EndDate <= reference)
            .OrderByDescending(a => a.EndDate).ThenByDescending(a => a.Id)
            .Select(a => new { a.ItemId, a.Classification, a.AnalysisId, a.StartDate, a.EndDate }).ToListAsync()).ToLookup(a => a.ItemId);
        var endExclusive = TimeZoneInfo.ConvertTimeToUtc(reference.AddDays(1).ToDateTime(TimeOnly.MinValue), Brasilia);
        var xyz = (await db.ItemCriticalityChanges.Where(c => ids.Contains(c.ItemId) && c.ChangedAt < endExclusive)
            .OrderByDescending(c => c.Version).Select(c => new { c.ItemId, c.Criticality, c.Version }).ToListAsync()).ToLookup(c => c.ItemId);
        var computedAbc = await Fiora.Services.Intelligence.AbcXyzService.ClassesAsync(db, reference, default);
        // Composição confirmada dos tipos de carrinho, maleta ou kit com algum estoque ainda nesse papel (P3b).
        var kitStocks = (await db.Locations.AsNoTracking().Where(l => l.IsActive && l.KitTypeId != null)
            .Select(l => new { l.Code, Type = l.KitTypeId!.Value }).ToListAsync())
            .Where(l => scope.Role(l.Code) == PurchaseStockRole.Kit).Select(l => l.Type).ToHashSet();
        var kitParts = (await db.Set<KitComponent>().AsNoTracking().Where(c => members.Contains(c.ItemId))
            .Join(db.Set<KitType>(), c => c.KitTypeId, k => k.Id, (c, k) => new { c.ItemId, c.KitTypeId, c.Quantity, k.Name }).ToListAsync())
            .Where(c => kitStocks.Contains(c.KitTypeId)).ToLookup(c => families.MasterOf(c.ItemId));
        // SCs abertas dos últimos 3 meses entram como trânsito; o desvio do prazo do fornecedor entra na proteção.
        var (solicitations, states) = await OpenSolicitations.LoadAsync(db, default);
        var codeOf = (await db.Items.AsNoTracking().Where(i => members.Contains(i.Id)).Select(i => new { i.Id, i.Code }).ToListAsync())
            .Select(i => (i.Id, i.Code)).ToList();
        var openOrders = OpenSolicitations.ByItem(OpenSolicitations.Select(solicitations, states, reference), codeOf);
        var leadDeviation = SolicitationDelivery.LeadDeviation(states.Values);
        // Fornecedor da SC mais recente do produto que já tem um: da cotação ou digitado pelo comprador.
        var lastSupplier = solicitations.OrderByDescending(s => s.IssuedOn).ThenByDescending(s => s.Id)
            .SelectMany(s => s.Lines.Select(l => (Code: SolicitationProgress.CodeKey(l.Code), states[l.Id].Terms.Supplier)))
            .Where(l => l.Supplier != null).DistinctBy(l => l.Code).ToDictionary(l => l.Code, l => l.Supplier!);
        var keyOf = codeOf.ToDictionary(i => i.Id, i => SolicitationProgress.CodeKey(i.Code));
        var saved = (await db.Set<PurchaseMemory>().Where(m => m.RequestId == request.Id && ids.Contains(m.ItemId))
            .Select(m => m.ItemId).ToListAsync()).ToHashSet();
        var catalog = await db.Items.Where(i => ids.Contains(i.Id)).Select(i => new { i.Id, i.Unit, i.Name }).ToDictionaryAsync(i => i.Id);
        foreach (var line in lines)
        {
            var item = line.ItemId;
            line.Unit = catalog[item].Unit;
            line.Name = catalog[item].Name;
            var recorded = days[item].Select(d => new Observation(d.Date, d.Quantity, availability[d.Date].Date, availability[d.Date].Source?.Id)).ToList();
            // Dia coberto por uma importação sem registro do item é consumo zero, não lacuna: o relatório omite
            // os produtos sem movimento. Dias sem importação continuam como lacuna.
            var recordedDays = recorded.Select(d => d.Date).ToHashSet();
            var observations = recorded.Concat(availability
                    .Where(a => a.Value.Source != null && !recordedDays.Contains(a.Key))
                    .Select(a => new Observation(a.Key, 0, a.Value.Date, a.Value.Source!.Id)))
                .OrderBy(d => d.Date).ToList();
            var lots = stock[item].Select(s => new Lot(s.Code, s.BatchNumber, DateOnly.FromDateTime(s.Validity), s.Quantity,
                LocalDate(s.UpdatedAt), Eligible: scope.Counts(s.Code))).ToList();
            var evidence = Read<BuyerEvidence>(line.Evidence);
            var consumptionSignature = Fingerprint(new { line.Unit, Days = recorded.Where(d => d.Available <= reference).Select(d => new { d.Date, d.Quantity }) });
            var stockSignature = Fingerprint(new { line.Unit, Lots = lots });
            if (evidence.DailySignature != null && evidence.DailySignature != consumptionSignature) evidence.FinalUse = false;
            if (!evidence.ReplaceStock && evidence.StockSignature != null && evidence.StockSignature != stockSignature) evidence.StockChecked = false;
            evidence.StockSignature = stockSignature;
            evidence.DailySignature = consumptionSignature;
            line.Evidence = JsonSerializer.Serialize(evidence);
            var price = familyPrice(line.Code);
            var persisted = abc[item].FirstOrDefault();
            var abcClass = persisted?.Classification.ToString()
                ?? (computedAbc is { } curve && curve.Classes.TryGetValue(line.Code, out var computed) ? computed : null);
            var exchange = lots.Where(l => scope.Role(l.Location) == PurchaseStockRole.Kit && l.Batch != Batch.Untracked &&
                l.Quantity > 0 && l.Expiry <= reference.AddDays(policy.Horizon)).ToList();
            var kits = new KitNeed(exchange.Sum(l => l.Quantity), kitParts[item].Sum(c => c.Quantity),
                kitParts[item].Select(c => c.Name).OrderBy(n => n).ToList(), exchange);
            var used = evidence;
            var open = families.MembersOf(item).SelectMany(m => openOrders[m]).ToList();
            if (open.Count > 0)
            {
                // Cópia só para o cálculo: a conferência digitada continua como estava.
                used = Read<BuyerEvidence>(JsonSerializer.Serialize(evidence));
                used.OrdersChecked = true;
                used.Receipts = evidence.Receipts.Where(r => !open.Any(o => o.Number == r.Number.Trim()))
                    .Concat(open.GroupBy(o => (o.Number, o.Expected)).Select(o => new ConfirmedReceipt
                    { Number = o.Key.Number, Ordered = o.Sum(l => l.Requested), Received = o.Sum(l => l.Requested - l.Missing), Due = o.Key.Expected }))
                    .ToList();
            }
            var calc = PurchaseCalculator.Calculate(reference, policy, used, observations, lots, price?.UnitPurchasePrice,
                price?.ReferenceMonth, abcClass, xyz[item].FirstOrDefault()?.Criticality?.ToString(), stockKnown, kits,
                families.MembersOf(item).Where(keyOf.ContainsKey).Select(m => lastSupplier.GetValueOrDefault(keyOf[m])).OfType<string>().FirstOrDefault() is { } supplier
                    ? leadDeviation(supplier) : null);
            var transit = open.Where(o => o.Expected > reference && o.Expected <= reference.AddDays(policy.Horizon)).Select(o => o.Number).Distinct().ToList();
            if (transit.Count > 0) calc.Alerts.Add($"Em trânsito pelas SCs abertas: {string.Join(", ", transit)}.");
            calc.Generated = clock.GetUtcNow();
            calc.Sources = calc.History.Select(d => availability[d.Date].Source).OfType<DiarySource>().DistinctBy(s => s.Id).ToList();
            // A memória guarda só os dias registrados; os zeros implícitos são reconstruídos pela cobertura das fontes.
            calc.History = calc.History.Where(d => recordedDays.Contains(d.Date)).ToList();
            calc.AbcAnalysis = persisted != null ? $"{persisted.AnalysisId} ({persisted.StartDate:dd/MM/yyyy} – {persisted.EndDate:dd/MM/yyyy})"
                : abcClass != null ? computedAbc!.Value.Label : null;
            calc.XyzVersion = xyz[item].FirstOrDefault()?.Version;
            line.Demand = calc.Demand;
            line.Stock = calc.Stock;
            line.Incoming = calc.Incoming;
            line.Suggested = calc.Suggested;
            line.Price = calc.Price;
            line.Shortage = calc.Shortage;
            line.Critical = calc.Xyz == "Z";
            line.Limited = calc.IncompleteData;
            if (calc.Suggested is null or 0)
            {
                line.Reason = null;
                line.BeforeAdjustment = null;
                line.Recheck = false;
            }
            if (line.Reason == null) line.Approved = SuggestionApproval.Shown(calc.Suggested);
            else
            {
                line.Recheck = true;
                PurchaseCalculator.ApplyDecisionProjection(calc, line.Approved);
            }

            var memory = new PurchaseMemory { RequestId = request.Id, ItemId = item };
            if (saved.Contains(item)) db.Attach(memory);
            else db.Add(memory);
            memory.Snapshot = JsonSerializer.Serialize(calc);
        }
        if (onlyItems == null || !stage.Generated.HasValue) stage.Policy = JsonSerializer.Serialize(policy);
        if (stage.Section < Sections.FormerStage && await db.Set<CatalogType>().Where(t => t.Id == stage.Section).Select(t => t.Name).SingleOrDefaultAsync() is { } name)
            stage.Name = name;
        stage.Generated = clock.GetUtcNow();
        stage.Complete = false;
    }
}
