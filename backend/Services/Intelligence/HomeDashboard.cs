using System.Data;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Models;
using Fiora.Models.Analytics;
using Fiora.Models.Purchasing;
using Fiora.Services.Implementatios;
using Fiora.Services.Import;
using Fiora.Services.Purchasing;

namespace Fiora.Services.Intelligence;

// Contrato do painel de BI do Início (docs/dashboard-bi.md). Tudo por mestre de família, calculado no servidor.

/// <summary>Atualidade das fontes que alimentam o painel.</summary>
public sealed record DashboardFreshness(DateTime? MirrorAt, DateOnly? ConsumptionThrough, int CoveredDays, bool MonthlyBasis,
    DateOnly? SectorFrom, DateOnly? SectorTo, int UnitMismatch);

/// <summary>Limiares em uso, para a tela explicar cada bloco sem repetir regra.</summary>
public sealed record DashboardRules(int CriticalDays, int UrgentDays, int WindowDays, int HorizonDays, int SlowCoverageDays,
    int SlowWindowDays, decimal Concentration, int ExpiryDays);

public sealed record DashboardKpis(int Critical, int Urgent, int Rupture, decimal? IdleValue, int IdleItems, int IdleUnpriced,
    int Transfers, int TransferProducts);

/// <summary>Produto com cobertura abaixo do limite crítico.</summary>
public sealed record CriticalProduct(int ItemId, string Code, string Name, string Unit, string Category, decimal Stock,
    decimal DailyAverage, decimal Coverage, DateOnly? RuptureOn, decimal Incoming, DateOnly? NextDelivery, decimal LateQuantity,
    string? Abc, XyzCriticality? Xyz, bool MonthlyBasis);

/// <summary>Produto que zera em até 180 dias mesmo contando as OCs no prazo, fora da lista de críticos.</summary>
public sealed record RuptureProduct(int ItemId, string Code, string Name, string Unit, string Category, decimal Stock,
    decimal DailyRate, DateOnly RuptureOn, int Days, int Month, decimal Incoming, decimal LateQuantity, string? Abc, XyzCriticality? Xyz);

/// <summary>Janela de 30 dias da projeção (Mês 1 a Mês 6) e quantos produtos zeram nela.</summary>
public sealed record RuptureWindow(int Month, DateOnly From, DateOnly To, int Products);

/// <summary>Produto de baixo giro com estoque: cobertura acima de 180 dias ou sem consumo em 6 meses.</summary>
public sealed record SlowProduct(int ItemId, string Code, string Name, string Unit, string Category, decimal Stock, decimal? Value,
    bool PartialValue, decimal DailyAverage, decimal? Coverage, DateOnly? LastConsumption, decimal ExpiringQuantity,
    decimal? ExpiringValue, DateOnly? NextExpiry, string? Abc);

/// <summary>Saldo que deveria estar em outro estoque, com a regra que levou à sugestão.</summary>
public sealed record TransferSuggestion(int ItemId, string Code, string Name, string Unit, string FromCode, string FromName,
    decimal Quantity, string ToCode, string ToName, string Rule, string Reason);

public sealed record HomePanel(DateOnly Today, DashboardFreshness Freshness, DashboardRules Rules, DashboardKpis Kpis,
    IReadOnlyList<CriticalProduct> Critical, IReadOnlyList<RuptureProduct> Rupture, IReadOnlyList<RuptureWindow> RuptureWindows,
    IReadOnlyList<SlowProduct> Slow, IReadOnlyList<TransferSuggestion> Transfers);

// Entradas do cálculo, já lidas do banco. Permitem testar as regras com dados sintéticos sem PostgreSQL.
public sealed record DashboardItem(int Id, string Code, string Name, string Unit, ItemType Type, bool Active, decimal? Milliliters,
    XyzCriticality? Criticality, bool DirectTo997);
public sealed record DashboardLocation(string Code, string Name, PurchaseStockRole? Role);
public sealed record DashboardBalance(int ItemId, string Location, decimal Quantity, DateOnly Expiry);
public sealed record DashboardUsage(int ItemId, decimal Sum90, decimal Sum30, decimal Sum180, DateOnly? LastPositive);
public sealed record DashboardMonth(int ItemId, DateOnly Month, decimal Quantity, int Days, string? ReportUnit);
public sealed record DashboardOrder(int ItemId, string Number, decimal Remaining, DateOnly PromisedOn);
public sealed record DashboardSector(string ProductCode, string SectorCode, string SectorName, decimal Quantity);
public sealed record DashboardExpiry(string Code, decimal Quantity, decimal? Value, DateOnly Expiry);

public sealed record HomeData(DateOnly Today, DateTime? MirrorAt, DateOnly? Through, int Covered90, int Covered30,
    IReadOnlyList<DashboardItem> Items, ProductFamilies Families, IReadOnlyList<DashboardLocation> Locations,
    IReadOnlyList<DashboardBalance> Balances, IReadOnlyList<DashboardUsage> Usage, IReadOnlyList<DashboardMonth> Months,
    IReadOnlyList<DashboardOrder> Orders, IReadOnlyList<DashboardSector> Sectors, DateOnly? SectorFrom, DateOnly? SectorTo,
    IReadOnlyList<DashboardExpiry> Expiry, IReadOnlyDictionary<string, string> Abc, Func<string, decimal?> Price);

public sealed partial class HomeDashboardService(IDbContextFactory<AppDbContext> factory, TimeProvider clock)
{
    public async Task<HomePanel> ReadAsync(CancellationToken token)
    {
        var today = ReportCalendar.Today(clock);
        await using var db = await factory.CreateDbContextAsync(token);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        var data = await LoadAsync(db, today, token);
        await tx.CommitAsync(token);
        return Build(data);
    }

    internal static async Task<HomeData> LoadAsync(AppDbContext db, DateOnly today, CancellationToken token)
    {
        var families = await ProductFamilies.LoadAsync(db, token);
        var items = await db.Items.AsNoTracking().Select(i => new DashboardItem(i.Id, i.Code, i.Name, i.Unit, i.ItemType, i.IsActive,
            i.CatalogSettings != null ? i.CatalogSettings.MillilitersPerPackage : null,
            i.CriticalityChanges.OrderByDescending(h => h.Version).Select(h => h.Criticality).FirstOrDefault(),
            db.Set<StockExportRule>().Any(r => r.ItemId == i.Id && r.DirectTo997 == true))).ToListAsync(token);
        var locations = await db.Locations.AsNoTracking().Select(l => new DashboardLocation(l.Code, l.Name, l.PurchaseRole)).ToListAsync(token);
        var balances = (await db.StockBalances.AsNoTracking().Where(b => b.Quantity > 0)
                .Select(b => new { b.ItemId, Location = b.Location.Code, b.Quantity, b.Batch.Validity }).ToListAsync(token))
            .Select(b => new DashboardBalance(b.ItemId, b.Location, b.Quantity, DateOnly.FromDateTime(b.Validity))).ToList();
        var mirrorAt = await db.StockBalances.MaxAsync(b => (DateTime?)b.UpdatedAt, token);

        var through = await db.DailyConsumptions.Where(d => d.Date <= today).MaxAsync(d => (DateOnly?)d.Date, token);
        List<DashboardUsage> usage = [];
        int covered90 = 0, covered30 = 0;
        if (through is DateOnly last)
        {
            var s180 = last.AddDays(-(StockRules.SlowWindowDays - 1));
            var s90 = last.AddDays(-(StockRules.AverageWindowDays - 1));
            var s30 = last.AddDays(-29);
            usage = await db.DailyConsumptions.AsNoTracking().Where(d => d.Date >= s180 && d.Date <= last).GroupBy(d => d.ItemId)
                .Select(g => new DashboardUsage(g.Key, g.Sum(d => d.Date >= s90 ? d.Quantity : 0m), g.Sum(d => d.Date >= s30 ? d.Quantity : 0m),
                    g.Sum(d => d.Quantity), g.Max(d => d.Quantity > 0 ? (DateOnly?)d.Date : null))).ToListAsync(token);
            covered90 = await db.DailyConsumptions.Where(d => d.Date >= s90 && d.Date <= last).Select(d => d.Date).Distinct().CountAsync(token);
            covered30 = await db.DailyConsumptions.Where(d => d.Date >= s30 && d.Date <= last).Select(d => d.Date).Distinct().CountAsync(token);
        }

        var current = new DateOnly(today.Year, today.Month, 1);
        var firstKey = Key(current.AddMonths(-StockRules.FallbackMonths));
        var currentKey = Key(current);
        var months = await db.MonthlyConsumptions.AsNoTracking()
            .Where(m => m.IsComplete && m.Year * 12 + m.Month >= firstKey && m.Year * 12 + m.Month < currentKey)
            .Select(m => new { m.ItemId, m.Year, m.Month, m.TotalQuantity, m.RecordedDays, m.ReportUnit }).ToListAsync(token);

        var ids = items.Select(i => i.Id).ToArray();
        var (open, _) = await PurchaseOrderService.TransitAsync(db, ids, today);
        var orders = open.SelectMany(g => g.Select(o => new DashboardOrder(g.Key, o.Number, Math.Max(0, o.Quantity - o.Received), o.PromisedOn)))
            .Where(o => o.Remaining > 0).ToList();

        // Seis competências de consumo por setor terminando na mais recente importada.
        var sectorTo = await db.SectorConsumptions.MaxAsync(c => (DateOnly?)c.ReferenceMonth, token);
        DateOnly? sectorFrom = sectorTo?.AddMonths(-(StockRules.TransferWindowMonths - 1));
        var sectors = sectorTo is null ? [] : await db.SectorConsumptions.AsNoTracking()
            .Where(c => c.ReferenceMonth >= sectorFrom && c.ReferenceMonth <= sectorTo)
            .Select(c => new DashboardSector(c.ProductCode, c.SectorCode, c.SectorName, c.Quantity)).ToListAsync(token);

        var horizon = await StockExpiryRiskService.GetHorizonAsync(db, today, null, token);
        var expiry = horizon.Lots.Select(l => new DashboardExpiry(l.Lot.Code, l.Lot.QuantityAtRisk, l.Value, l.Lot.Expiry)).ToList();
        var abc = (await AbcXyzService.ClassesAsync(db, today, token))?.Classes ?? new Dictionary<string, string>();

        var stocked = balances.Select(b => b.ItemId).ToHashSet();
        var codes = items.Where(i => stocked.Contains(i.Id)).Select(i => i.Code).Distinct().ToArray();
        var costs = await InventoryCosts.ReadAsync(db, codes, today, token);
        var milliliters = items.GroupBy(i => i.Code).ToDictionary(g => g.Key, g => g.First().Milliliters);
        return new(today, mirrorAt, through, covered90, covered30, items, families, locations, balances, usage,
            months.Select(m => new DashboardMonth(m.ItemId, new DateOnly(m.Year, m.Month, 1), m.TotalQuantity, m.RecordedDays, m.ReportUnit)).ToList(),
            orders, sectors, sectorFrom, sectorTo, expiry, abc, code => costs.UnitPrice(code, current, milliliters.GetValueOrDefault(code)));
    }

    private static int Key(DateOnly month) => month.Year * 12 + month.Month;

    [GeneratedRegex(@"(^|\W)(dietas?|f[oó]rmulas?|nutri[cç][aã]o)($|\W)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Nutrition();

    [GeneratedRegex(@"(^|\W)entera(l|is)($|\W)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Enteral();

    private sealed class Lot(DateOnly expiry, decimal quantity)
    {
        public DateOnly Expiry { get; } = expiry;
        public decimal Quantity { get; set; } = quantity;
    }

    /// <summary>
    /// Projeção diária do saldo: entram as OCs no prazo na data prometida, sai o consumo diário pelos lotes que vencem
    /// primeiro (FEFO) e o que vence antes de ser usado se perde. Retorna o primeiro dia em que o saldo não cobre o consumo.
    /// </summary>
    public static DateOnly? Project(IEnumerable<(decimal Quantity, DateOnly Expiry)> lots, IEnumerable<(decimal Quantity, DateOnly Arrival)> incoming,
        decimal rate, DateOnly today, int horizon)
    {
        if (rate <= 0) return null;
        var stock = lots.Where(l => l.Quantity > 0).OrderBy(l => l.Expiry).Select(l => new Lot(l.Expiry, l.Quantity)).ToList();
        var arrivals = incoming.Where(i => i.Quantity > 0).GroupBy(i => i.Arrival).ToDictionary(g => g.Key, g => g.Sum(i => i.Quantity));
        for (var day = 0; day < horizon; day++)
        {
            var date = today.AddDays(day);
            if (arrivals.TryGetValue(date, out var arriving)) stock.Add(new Lot(DateOnly.MaxValue, arriving));
            stock.RemoveAll(l => l.Expiry < date);
            var need = rate;
            foreach (var lot in stock)
            {
                var take = Math.Min(lot.Quantity, need);
                lot.Quantity -= take;
                need -= take;
                if (need == 0) break;
            }
            stock.RemoveAll(l => l.Quantity == 0);
            if (need > 0) return date;
        }
        return null;
    }

    private sealed record Rates(decimal Average90, decimal Average30, decimal Sum180, bool Monthly, DateOnly? LastPositive);

    public static HomePanel Build(HomeData d)
    {
        var scope = new PurchaseScope(d.Locations.GroupBy(l => l.Code).ToDictionary(g => g.Key, g => g.First().Role));
        var byId = d.Items.ToDictionary(i => i.Id);
        var byCode = d.Items.GroupBy(i => i.Code).ToDictionary(g => g.Key, g => g.First());
        var families = d.Families;
        var usage = d.Usage.ToDictionary(u => u.ItemId);
        var months = d.Months.ToLookup(m => m.ItemId);
        var balances = d.Balances.ToLookup(b => b.ItemId);
        var orders = d.Orders.ToLookup(o => o.ItemId);
        var daily = d.Through.HasValue && d.Covered90 >= StockRules.MinimumCoveredDays;
        var expiry = d.Expiry.GroupBy(e => families.MasterOf(e.Code)).ToDictionary(g => g.Key, g => g.ToList());
        var concentration = Concentration(d, families);
        var names = d.Locations.GroupBy(l => l.Code).ToDictionary(g => g.Key, g => g.First().Name);
        var masters = d.Items.Where(i => i.Active).Select(i => families.MasterOf(i.Id)).Distinct().Where(byId.ContainsKey).ToList();

        var critical = new List<CriticalProduct>();
        var rupture = new List<RuptureProduct>();
        var slow = new List<SlowProduct>();
        var transfers = new List<TransferSuggestion>();
        var unitMismatch = 0;
        foreach (var id in masters)
        {
            var info = byId[id];
            var members = families.MembersOf(id);
            var category = ItemTypeLabels.GetLabel(info.Type);
            var abc = d.Abc.GetValueOrDefault(info.Code);
            var rates = Rate(members, usage, months, daily, d.Covered90, d.Covered30);
            var reports = members.SelectMany(m => months[m]).Select(m => m.ReportUnit).Where(u => !string.IsNullOrWhiteSpace(u)).ToList();
            var compatible = reports.All(u => FamilyMatching.SameUnit(u!, info.Unit));
            var valid = members.SelectMany(m => balances[m]).Where(b => b.Expiry >= d.Today).ToList();
            var usable = valid.Where(b => scope.Counts(b.Location)).ToList();
            var stock = usable.Sum(b => b.Quantity);
            var open = members.SelectMany(m => orders[m]).ToList();
            var incoming = open.Where(o => o.PromisedOn > d.Today).ToList();
            var late = open.Where(o => o.PromisedOn <= d.Today).Sum(o => o.Remaining);
            var rate = Math.Max(rates.Average30, rates.Average90);

            if (rates.Average90 > 0 && !compatible) unitMismatch++;
            else if (rates.Average90 > 0)
            {
                var coverage = stock / rates.Average90;
                var ruptureOn = Project(usable.Select(b => (b.Quantity, b.Expiry)), incoming.Select(o => (o.Remaining, o.PromisedOn)),
                    rate, d.Today, StockRules.RuptureHorizonDays);
                if (coverage < StockRules.CriticalCoverageDays)
                    critical.Add(new(id, info.Code, info.Name, info.Unit, category, stock, Round(rates.Average90), Round(coverage), ruptureOn,
                        incoming.Sum(o => o.Remaining), incoming.Select(o => (DateOnly?)o.PromisedOn).Min(), late, abc, info.Criticality, rates.Monthly));
                else if (ruptureOn is DateOnly on)
                {
                    var days = on.DayNumber - d.Today.DayNumber;
                    rupture.Add(new(id, info.Code, info.Name, info.Unit, category, stock, Round(rate), on, days,
                        Math.Min(StockRules.RuptureWindows, days / StockRules.RuptureWindowDays + 1), incoming.Sum(o => o.Remaining), late, abc, info.Criticality));
                }
            }

            // Baixo giro: estoque válido em todos os locais, valorizado pelo preço de cada filho.
            var total = valid.Sum(b => b.Quantity);
            var idle = rates.Sum180 <= 0 || (rates.Average90 > 0 && total / rates.Average90 > StockRules.SlowCoverageDays);
            if (total > 0 && idle)
            {
                decimal value = 0;
                var partial = false;
                foreach (var member in valid.GroupBy(b => b.ItemId))
                {
                    var price = d.Price(byId[member.Key].Code);
                    if (price is null) partial = true;
                    else value += member.Sum(b => b.Quantity) * price.Value;
                }
                var risk = expiry.GetValueOrDefault(info.Code) ?? [];
                slow.Add(new(id, info.Code, info.Name, info.Unit, category, total, partial && value == 0 ? null : Round(value, 2), partial,
                    Round(rates.Average90), rates.Average90 > 0 ? Round(total / rates.Average90) : null, rates.LastPositive,
                    risk.Sum(r => r.Quantity), risk.Any(r => r.Value.HasValue) ? Round(risk.Sum(r => r.Value ?? 0), 2) : null,
                    risk.Count > 0 ? risk.Min(r => r.Expiry) : null, abc));
            }

            // Transferência: uma regra por produto, aplicada a cada estoque do pedido que guarda o saldo em outro lugar.
            if (Target(info, members.Select(m => byId[m]), concentration.GetValueOrDefault(info.Code), d.Locations) is { } target)
                foreach (var source in usable.Where(b => b.Location != target.To).GroupBy(b => b.Location).OrderBy(g => g.Key, StringComparer.Ordinal))
                    transfers.Add(new(id, info.Code, info.Name, info.Unit, source.Key, names.GetValueOrDefault(source.Key, source.Key),
                        source.Sum(b => b.Quantity), target.To, names.GetValueOrDefault(target.To, target.To), target.Rule, target.Reason));
        }

        var windows = Enumerable.Range(1, StockRules.RuptureWindows).Select(m => new RuptureWindow(m,
            d.Today.AddDays((m - 1) * StockRules.RuptureWindowDays), d.Today.AddDays(m * StockRules.RuptureWindowDays - 1),
            rupture.Count(r => r.Month == m))).ToList();
        var rulesOrder = new[] { "Controlado", "Abastecimento direto no 997", "Consumo concentrado", "Tipo do produto" };
        return new(d.Today,
            new(d.MirrorAt, d.Through, d.Covered90, !daily, d.SectorFrom, d.SectorTo, unitMismatch),
            new(StockRules.CriticalCoverageDays, StockRules.UrgentCoverageDays, StockRules.AverageWindowDays, StockRules.RuptureHorizonDays,
                StockRules.SlowCoverageDays, StockRules.SlowWindowDays, StockRules.TransferConcentration, StockRules.ExpiryAlertDays),
            new(critical.Count, critical.Count(c => c.Coverage < StockRules.UrgentCoverageDays), rupture.Count,
                slow.Any(s => s.Value.HasValue) ? slow.Sum(s => s.Value ?? 0) : null, slow.Count, slow.Count(s => s.PartialValue),
                transfers.Count, transfers.Select(t => t.ItemId).Distinct().Count()),
            critical.OrderBy(c => c.Coverage).ThenBy(c => c.Name, StringComparer.Ordinal).ToList(),
            rupture.OrderBy(r => r.RuptureOn).ThenBy(r => r.Name, StringComparer.Ordinal).ToList(), windows,
            slow.OrderByDescending(s => s.Value ?? -1).ThenByDescending(s => s.Stock).ThenBy(s => s.Name, StringComparer.Ordinal).ToList(),
            transfers.OrderBy(t => Array.IndexOf(rulesOrder, t.Rule)).ThenBy(t => t.Name, StringComparer.Ordinal).ThenBy(t => t.FromCode, StringComparer.Ordinal).ToList());
    }

    private static decimal Round(decimal value, int digits = 3) => decimal.Round(value, digits, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Média diária da família. Com pelo menos 30 dias cobertos pelo diário nos últimos 90, divide a soma pelos dias
    /// cobertos (dia sem registro conta como zero). Sem isso, usa as competências completas dos últimos 6 meses.
    /// </summary>
    private static Rates Rate(IReadOnlyList<int> members, IReadOnlyDictionary<int, DashboardUsage> usage, ILookup<int, DashboardMonth> months,
        bool daily, int covered90, int covered30)
    {
        var rows = members.Select(m => usage.GetValueOrDefault(m)).OfType<DashboardUsage>().ToList();
        var last = rows.Max(r => r.LastPositive);
        var history = members.SelectMany(m => months[m]).GroupBy(m => m.Month)
            .Select(g => (Quantity: g.Sum(m => m.Quantity), Days: g.Max(m => m.Days > 0 ? m.Days : g.Key.AddMonths(1).AddDays(-1).Day))).ToList();
        var monthlyDays = history.Sum(h => h.Days);
        var monthly = monthlyDays > 0 ? Math.Max(0, history.Sum(h => h.Quantity) / monthlyDays) : 0;
        if (!daily) return new(monthly, monthly, history.Sum(h => h.Quantity), true, last);
        var average90 = Math.Max(0, rows.Sum(r => r.Sum90) / covered90);
        var average30 = covered30 >= 15 ? Math.Max(0, rows.Sum(r => r.Sum30) / covered30) : average90;
        return new(average90, average30, rows.Sum(r => r.Sum180), false, last);
    }

    private sealed record Dominant(string SectorName, decimal Share, string Location);

    /// <summary>
    /// Setor que concentra ao menos 90% do consumo de 6 meses da família, quando existe um estoque desse setor:
    /// pelo papel no pedido (Nutrição, CME, Hemodiálise) ou por nome igual ao do setor.
    /// </summary>
    private static Dictionary<string, Dominant> Concentration(HomeData d, ProductFamilies families)
    {
        var result = new Dictionary<string, Dominant>(StringComparer.Ordinal);
        foreach (var product in d.Sectors.GroupBy(s => families.MasterOf(s.ProductCode)))
        {
            var bySector = product.GroupBy(s => s.SectorCode).Select(g => (Name: g.First().SectorName, Quantity: g.Sum(s => s.Quantity)))
                .Where(s => s.Quantity > 0).ToList();
            var total = bySector.Sum(s => s.Quantity);
            if (total <= 0) continue;
            var top = bySector.MaxBy(s => s.Quantity);
            var share = top.Quantity / total;
            if (share < StockRules.TransferConcentration) continue;
            var location = SectorStock(top.Name, d.Locations);
            if (location != null) result[product.Key] = new(top.Name, share, location);
        }
        return result;
    }

    private static string? SectorStock(string sector, IReadOnlyList<DashboardLocation> locations)
    {
        var name = FamilyMatching.Normalize(sector);
        PurchaseStockRole? role = name.Contains("HEMODI") ? PurchaseStockRole.Hemodialysis
            : name.Contains("CME") || name.Contains("ESTERILIZ") || name.Contains("CENTRAL DE MATERIA") ? PurchaseStockRole.Sterilization
            : name.Contains("NUTRI") || name.Contains("LACTARIO") || name.Contains("DIETETIC") ? PurchaseStockRole.Nutrition : null;
        if (role != null) return RoleStock(role.Value, locations);
        return locations.Where(l => l.Role is not (PurchaseStockRole.Kit or PurchaseStockRole.Purchase) && FamilyMatching.Normalize(l.Name) == name)
            .Select(l => l.Code).Order(StringComparer.Ordinal).FirstOrDefault();
    }

    private static string? RoleStock(PurchaseStockRole role, IReadOnlyList<DashboardLocation> locations)
    {
        var scope = new PurchaseScope(locations.GroupBy(l => l.Code).ToDictionary(g => g.Key, g => g.First().Role));
        return locations.Where(l => scope.Role(l.Code) == role).Select(l => l.Code).Order(StringComparer.Ordinal).FirstOrDefault();
    }

    /// <summary>Destino sugerido: controlado ou "direto no 997" vai ao 997; depois consumo concentrado; por fim o tipo.</summary>
    private static (string To, string Rule, string Reason)? Target(DashboardItem master, IEnumerable<DashboardItem> members, Dominant? dominant,
        IReadOnlyList<DashboardLocation> locations)
    {
        var pharmacy = locations.Any(l => l.Code == StockRules.PharmacyStockCode) ? StockRules.PharmacyStockCode : null;
        if (pharmacy != null && master.Type == ItemType.Controlled)
            return (pharmacy, "Controlado", "Medicamento controlado: a guarda fica no 997.");
        if (pharmacy != null && members.Any(m => m.DirectTo997))
            return (pharmacy, "Abastecimento direto no 997", "O cadastro marca abastecimento direto no 997.");
        if (dominant != null)
            return (dominant.Location, "Consumo concentrado",
                $"{decimal.Round(dominant.Share * 100, 0, MidpointRounding.AwayFromZero)}% do consumo de 6 meses é do setor {dominant.SectorName}.");
        (PurchaseStockRole Role, string Reason)? byType = master.Type switch
        {
            ItemType.HemodialysisDevicesAndSupplies or ItemType.HemodialysisBaseConcentrate or ItemType.HemodialysisAcidSolution =>
                (PurchaseStockRole.Hemodialysis, "Insumo de hemodiálise: fica no estoque da Hemodiálise."),
            ItemType.SterilizationAndProcessControl => (PurchaseStockRole.Sterilization, "Controle de esterilização: fica no estoque da CME."),
            ItemType.ClinicalNutritionAndFormulas when Nutrition().IsMatch(master.Name) && Enteral().IsMatch(master.Name) =>
                (PurchaseStockRole.Nutrition, "Dieta enteral: fica no estoque da Nutrição."),
            _ => null
        };
        if (byType is { } type && RoleStock(type.Role, locations) is string stock) return (stock, "Tipo do produto", type.Reason);
        return null;
    }
}
