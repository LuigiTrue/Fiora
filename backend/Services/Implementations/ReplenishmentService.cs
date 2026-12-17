using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Services.Import;

namespace Fiora.Services.Implementatios;

public sealed record SupplyLot(string Batch, DateOnly Expiry, decimal Quantity);
public sealed record SupplyWarning(string Kind, string Stock, string Message);
public sealed record SupplyItem(int Id, string Code, string Name, string Unit, string DefaultStock, decimal Balance, decimal Usable,
    decimal? Daily, int RecordedDays, DateOnly? Through, decimal? Need, decimal? Suggested, string Status,
    SupplyLot? DispenseFirst, List<SupplyLot> TransferLots, List<SupplyWarning> Warnings, decimal? Accuracy, int Checks)
{
    /// <summary>Estoques de reposição (997, 998, 1059) vinculados ao produto, o padrão primeiro.</summary>
    public string[] Stocks { get; init; } = [];
}
public sealed record SupplyPlan(string Stock, DateOnly Today, DateOnly From, DateTime? StockUpdated,
    List<SupplyItem> Items);
public sealed record PhysicalCheck(Guid Id, int ItemId, decimal Expected, decimal Counted, string Unit);

public sealed class ReplenishmentService(IDbContextFactory<AppDbContext> factory, TimeProvider clock)
{
    private const string Hub = SupplyLocations.Hub;
    private static readonly string[] Sites = ["997", "998", Hub];
    private const int HistoryDays = 28;
    private const decimal AccuracyTarget = 95;
    private sealed record Product(int Id, string Code, string Name, string Unit, ItemType Type, bool? Direct,
        string? MinimumSite, decimal? Minimum, string? MinimumUnit, string DefaultSite, string[] Linked);
    private sealed record Balance(int ItemId, string Site, SupplyLot Lot, DateTime At);
    private sealed record Diary(int ItemId, string Site, int Days, decimal Net, bool Positive, bool Compatible, DateOnly Through);
    private sealed record Check(int ItemId, string Site, int Total, int Matches);

    public async Task<SupplyPlan> ReadAsync(string stock, CancellationToken token)
    {
        if (!SupplyLocations.Includes(stock)) throw new ArgumentOutOfRangeException(nameof(stock));
        var today = ReportCalendar.Today(clock);
        var start = today.AddDays(1 - HistoryDays);
        await using var db = await factory.CreateDbContextAsync(token);
        // The diary, lot balances and catalog assignments must describe the same database snapshot.
        await using var tx = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, token) : null;
        var balances = await db.StockBalances.AsNoTracking().Where(b => Sites.Contains(b.Location.Code))
            .Select(b => new Balance(b.ItemId, b.Location.Code, new SupplyLot(b.Batch.BatchNumber,
                DateOnly.FromDateTime(b.Batch.Validity), b.Quantity), b.UpdatedAt)).ToListAsync(token);
        // O produto entra no estoque em que está vinculado (o 1059 planeja todos os vinculados à reposição). Só o
        // estoque padrão recebe o consumo diário, porque o relatório de consumo não informa o estoque.
        var assigned = (await StockLinks.ReadAsync(db, token)).GroupBy(l => l.ItemId)
            .Select(g => (ItemId: g.Key, Default: g.FirstOrDefault(l => l.IsDefault)?.Code,
                Linked: StockLinks.Order(g.Where(l => Sites.Contains(l.Code)))))
            .Where(a => a.Default != null && (stock == Hub ? a.Linked.Length > 0 : a.Linked.Contains(stock)))
            .ToDictionary(a => a.ItemId);
        var ids = assigned.Keys.ToArray();
        var consuming = assigned.Values.Where(a => Sites.Contains(a.Default)).Select(a => a.ItemId).ToArray();
        var history = (await (from d in db.DailyConsumptions
            join i in db.Items on d.ItemId equals i.Id
            join m in db.MonthlyConsumptions on new { d.ItemId, d.Date.Year, d.Date.Month } equals new { m.ItemId, m.Year, m.Month } into months
            from m in months.DefaultIfEmpty()
            where consuming.Contains(d.ItemId) && d.Date >= start && d.Date <= today
            group new { d, i.Unit, Report = m.ReportUnit } by d.ItemId into g
            select new { ItemId = g.Key, Days = g.Count(), Net = g.Sum(x => x.d.Quantity), Positive = g.Any(x => x.d.Quantity > 0),
                Compatible = g.All(x => x.Report != null && x.Report.Trim().ToUpper() == x.Unit.Trim().ToUpper()),
                Through = g.Max(x => x.d.Date) }).ToListAsync(token))
            .Select(h => new Diary(h.ItemId, assigned[h.ItemId].Default!, h.Days, h.Net, h.Positive, h.Compatible, h.Through)).ToList();
        var checks = await db.Set<LocationStockCheck>().Where(c => Sites.Contains(c.StockCode) && c.Day >= start && c.Day <= today)
            .GroupBy(c => new { c.ItemId, c.StockCode }).Select(g => new Check(g.Key.ItemId, g.Key.StockCode,
                g.Count(), g.Count(c => c.Book == c.Counted))).ToListAsync(token);
        var products = (await (from i in db.Items.AsNoTracking()
            where ids.Contains(i.Id)
            join r in db.Set<StockExportRule>() on i.Id equals r.ItemId into rules
            from rule in rules.DefaultIfEmpty()
            join l in db.Locations on rule.MinimumLocationId equals (int?)l.Id into mins
            from min in mins.DefaultIfEmpty()
            orderby i.Name, i.Code
            select new { i.Id, i.Code, i.Name, i.Unit, i.ItemType, rule.DirectTo997, MinimumSite = min.Code, rule.Minimum, rule.TargetUnit })
            .ToListAsync(token))
            .Select(x => new Product(x.Id, x.Code, x.Name, x.Unit, x.ItemType, x.DirectTo997, x.MinimumSite, x.Minimum, x.TargetUnit,
                assigned[x.Id].Default!, assigned[x.Id].Linked)).ToList();
        if (tx != null) await tx.CommitAsync(token);
        var lots = balances.ToLookup(b => b.ItemId);
        var days = history.ToLookup(d => d.ItemId);
        var counts = checks.ToLookup(c => c.ItemId);
        var updated = balances.Max(b => (DateTime?)b.At);
        var rows = new List<SupplyItem>();
        foreach (var product in products)
        {
            token.ThrowIfCancellationRequested();
            var sites = Sites.Select(site => new SiteState(site, product, today, lots[product.Id], days[product.Id],
                counts[product.Id])).ToArray();
            var local = sites.Single(s => s.Site == stock);
            rows.Add(Plan(product, sites, local, today, updated != null));
        }
        // Preserve the catalog order within each priority.
        return new(stock, today, start, updated, rows.OrderByDescending(r => r.Need > 0)
            .ThenByDescending(r => r.Warnings.Count > 0).ToList());
    }

    public async Task<int> CountAsync(string site, PhysicalCheck input, string actor, CancellationToken token)
    {
        if (!SupplyLocations.Includes(site)) throw new ArgumentOutOfRangeException(nameof(site));
        await using var db = await factory.CreateDbContextAsync(token);
        await using var tx = await db.Database.BeginTransactionAsync(token);
        // Same lock as the mirror and catalog updates. Retries preserve the original count.
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(1380997444)", token);
        var previous = await db.Set<LocationStockCheck>().FindAsync([input.Id], token);
        if (previous != null)
            return previous.Actor == actor && previous.ItemId == input.ItemId && previous.StockCode == site &&
                previous.Book == input.Expected && previous.Unit == input.Unit && previous.Counted == input.Counted ? 204 : 409;
        // Conta-se o produto nos estoques de reposição a que ele está vinculado (no 1059, em qualquer um deles).
        var links = await StockLinks.ReadAsync(db, token, [input.ItemId]);
        var linked = links.Where(l => Sites.Contains(l.Code)).Select(l => l.Code).ToArray();
        if (!links.Any(l => l.IsDefault) || (site == Hub ? linked.Length == 0 : !linked.Contains(site))) return 404;
        var unit = await db.Items.Where(i => i.Id == input.ItemId).Select(i => i.Unit).SingleOrDefaultAsync(token);
        if (unit == null) return 404;
        var book = await db.StockBalances.Where(b => b.ItemId == input.ItemId && b.Location.Code == site)
            .SumAsync(b => b.Quantity, token);
        if (book != input.Expected || unit != input.Unit) return 409;
        db.Add(new LocationStockCheck { Id = input.Id, ItemId = input.ItemId, StockCode = site, Book = book,
            Counted = input.Counted, Unit = unit, Day = ReportCalendar.Today(clock), Actor = actor });
        await db.SaveChangesAsync(token);
        await tx.CommitAsync(token);
        return 204;
    }

    private sealed class SiteState
    {
        public string Site { get; }
        /// <summary>Estoque vinculado ao produto (o padrão ou outro).</summary>
        public bool Linked { get; }
        public List<SupplyLot> Lots { get; }
        public decimal Balance { get; }
        public decimal Usable => Lots.Sum(l => l.Quantity);
        public Diary? History { get; }
        public decimal? Rate => History is { Compatible: true } d ? Math.Max(0, d.Net / d.Days) : null;
        public decimal? Minimum { get; }
        public Check? Counts { get; }
        public decimal? Accuracy => Counts is { } c ? 100m * c.Matches / c.Total : null;
        public List<SupplyWarning> Warnings { get; } = [];
        public List<SupplyLot> Allocated { get; } = [];
        public SiteState(string site, Product product, DateOnly today, IEnumerable<Balance> balances,
            IEnumerable<Diary> history, IEnumerable<Check> checks)
        {
            Site = site;
            Linked = product.Linked.Contains(site);
            History = history.SingleOrDefault(d => d.Site == site);
            Counts = checks.SingleOrDefault(c => c.Site == site);
            var raw = balances.Where(b => b.Site == site).Select(b => b.Lot).ToList();
            Balance = raw.Sum(l => l.Quantity);
            Lots = raw.Where(l => l.Expiry >= today && l.Quantity > 0).OrderBy(l => l.Expiry)
                .ThenBy(l => l.Batch, StringComparer.Ordinal).ToList();
            Minimum = product.MinimumSite == site && (product.MinimumUnit == null ||
                string.Equals(product.MinimumUnit, product.Unit, StringComparison.OrdinalIgnoreCase)) ? product.Minimum : null;
            foreach (var lot in raw.Where(l => l.Expiry < today && l.Quantity > 0))
                Warn("VALIDADE", $"Lote {lot.Batch} vencido em {lot.Expiry:dd/MM/yyyy}.");
            foreach (var lot in raw.Where(l => l.Quantity < 0))
                Warn("SALDO", $"Lote {lot.Batch} com saldo negativo. Confira a posição.");
            if (Accuracy < AccuracyTarget) Warn("ACURÁCIA BAIXA", $"Contagens corretas: {Counts!.Matches} de {Counts.Total}. Meta de {AccuracyTarget}%.");
            if (History is { Compatible: false }) Warn("UNIDADE", "A unidade do consumo difere da posição. Confira o relatório.");
        }
        public void Warn(string kind, string message) => Warnings.Add(new(kind, Site, message));
        public decimal DayNeed => Math.Max(0, Math.Max(Rate ?? 0, Minimum ?? 0) - Usable);
    }

    private static SupplyItem Plan(Product p, SiteState[] sites, SiteState local, DateOnly today, bool hasMirror)
    {
        var hub = sites.Single(s => s.Site == Hub);
        var wards = sites.Where(s => s.Site != Hub).ToArray();
        foreach (var ward in wards.Where(w => w.Linked && p.Direct != true))
        {
            var earlier = hub.Lots.FirstOrDefault();
            if (earlier == null) continue;
            foreach (var late in ward.Lots.Where(l => l.Expiry > earlier.Expiry))
                ward.Warn("FEFO", $"Lote {late.Batch} vence em {late.Expiry:dd/MM/yyyy}. O lote {earlier.Batch} no 1059 vence antes, em {earlier.Expiry:dd/MM/yyyy}.");
        }
        decimal? need = null, suggested = null;
        var restricted = p.Direct == true;
        var review = p.Direct == null && p.Type is ItemType.Controlled or ItemType.UnconfirmedUse
            or ItemType.MedicationsAndPharmaceuticalSolutions;
        string status;
        if (restricted)
        {
            status = "Abastecimento direto no 997";
            foreach (var site in sites.Where(s => s.Site != "997" && s.Balance > 0))
                site.Warn("LOCAL", "Produto de abastecimento direto no 997 armazenado neste estoque.");
        }
        else if (review) status = "Conferir regra do produto";
        else if (!hasMirror) status = "Sem posição de estoque";
        else if (local.Site == Hub)
        {
            var consumers = sites.Where(s => s.History is { Positive: true, Compatible: true }).ToList();
            if (consumers.Count == 0) status = "Sem dispensação confirmada";
            else
            {
                need = WeeklyShortfall(today, hub, wards);
                suggested = need;
                status = need > 0 ? "Abastecer na semana" : "Semana coberta";
            }
        }
        // Estoque vinculado que não é o padrão: sem consumo próprio, a reposição segue só o mínimo deste estoque.
        else if (local.Site != p.DefaultSite && local.Minimum == null) status = "Consumo no estoque padrão";
        else if (local.Site == p.DefaultSite && local.Rate == null) status = "Sem consumo local utilizável";
        else if (local.Site == p.DefaultSite && local.History?.Positive != true) status = "Sem dispensação no período";
        else
        {
            var source = hub.Lots.ToList();
            need = Ceiling(local.DayNeed);
            Take(source, need.Value, local.Allocated);
            suggested = local.Allocated.Sum(l => l.Quantity);
            status = need == 0 ? "Abastecido" : suggested == 0 ? "Sem saldo no 1059" :
                suggested < need ? "Reposição parcial" : "Transferir do 1059";
        }
        var linkedWards = p.Linked.Where(c => c != Hub).ToArray();
        var place = linkedWards is [var only] && only == p.DefaultSite ? $"do estoque padrão {only}"
            : linkedWards.Length == 0 ? "dos estoques vinculados" : $"dos estoques vinculados ({string.Join(", ", linkedWards)})";
        foreach (var ward in wards.Where(s => !s.Linked && s.Balance > 0 && !restricted))
            ward.Warn("LOCAL", $"Saldo fora {place} e do abastecedor 1059.");
        var warnings = sites.SelectMany(s => s.Warnings).ToList();
        // O consumo é o do estoque padrão; padrão fora da reposição (um setor, por exemplo) não traz consumo aqui.
        var consumption = sites.SingleOrDefault(s => s.Site == p.DefaultSite);
        var dispense = restricted && local.Site != "997" ? null : local.Lots.FirstOrDefault();
        return new(p.Id, p.Code, p.Name, p.Unit, p.DefaultSite, local.Balance, local.Usable, consumption?.Rate, consumption?.History?.Days ?? 0,
            consumption?.History?.Through, need, suggested, status, dispense, local.Allocated, warnings,
            local.Accuracy, local.Counts?.Total ?? 0) { Stocks = p.Linked };
    }

    private static decimal Ceiling(decimal value) => decimal.Ceiling(value * 1000) / 1000;
    private static decimal WeeklyShortfall(DateOnly today, SiteState hub, SiteState[] wards)
    {
        var central = hub.Lots.ToList();
        var local = wards.ToDictionary(s => s.Site, s => s.Lots.ToList());
        decimal shortage = 0;
        for (var day = 0; day < 7; day++)
        {
            var date = today.AddDays(day);
            central.RemoveAll(l => l.Expiry < date);
            var demand = hub.Rate ?? 0;
            // Estoque vinculado sem consumo próprio entra só com o mínimo, no fim da semana.
            foreach (var ward in wards.Where(s => s.History is { Compatible: true, Positive: true } || s.Linked && s.History == null && s.Minimum != null))
            {
                var stock = local[ward.Site];
                stock.RemoveAll(l => l.Expiry < date);
                demand += Take(stock, ward.Rate ?? 0);
                if (day == 6) demand += Math.Max(0, (ward.Minimum ?? 0) - stock.Sum(l => l.Quantity));
            }
            shortage += Take(central, demand);
        }
        return Ceiling(shortage + Math.Max(0, (hub.Minimum ?? 0) - central.Sum(l => l.Quantity)));
    }

    // Returns unmet quantity; the input is a private FEFO-ordered copy.
    private static decimal Take(List<SupplyLot> lots, decimal quantity, List<SupplyLot>? allocations = null)
    {
        for (var i = 0; i < lots.Count && quantity > 0; i++)
        {
            var lot = lots[i];
            var amount = Math.Min(quantity, lot.Quantity);
            if (amount <= 0) continue;
            allocations?.Add(lot with { Quantity = amount });
            lots[i] = lot with { Quantity = lot.Quantity - amount };
            quantity -= amount;
        }
        return quantity;
    }
}
