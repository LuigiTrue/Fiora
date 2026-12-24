using System.Data;
using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Services.Implementatios;
using Fiora.Services.Import;

namespace Fiora.Services.Replenishment;

/// <summary>Lote informado na separação.</summary>
public sealed record PickLotInput(string? Batch, decimal Quantity);

/// <summary>
/// Separação de um produto para um estoque da reposição. O Id vem do navegador: reenviar a mesma separação não a duplica.
/// <c>Unit</c> confirma a unidade que a tela mostrou.
/// </summary>
public sealed record PickInput(Guid Id, string? Destination, string? Source, int ItemId, string? Unit, PickLotInput[]? Lots);

/// <summary>Resultado de gravar ou desfazer uma separação; <c>Message</c> explica a recusa.</summary>
public sealed record PickOutcome(int Status, string? Message = null)
{
    public static readonly PickOutcome Saved = new(204);
    public static readonly PickOutcome Missing = new(404);
    public static PickOutcome Conflict(string message) => new(409, message);
    public static PickOutcome Invalid(string message) => new(400, message);
}

/// <summary>Sugestão diária do 997 e do 998 e separações. Ver docs/reposicao.md.</summary>
public sealed class ReplenishmentPlanService(IDbContextFactory<AppDbContext> factory, TimeProvider clock)
{
    public const int MaxLots = 20;

    public async Task<DailyPlan> DailyAsync(bool editable, CancellationToken token)
    {
        var today = ReportCalendar.Today(clock);
        await using var db = await factory.CreateDbContextAsync(token);
        // Espelho, consumo, vínculos e separações precisam descrever o mesmo momento do banco.
        await using var tx = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token) : null;
        var input = await LoadAsync(db, today, false, token);
        if (tx != null) await tx.CommitAsync(token);
        return new(today, input.MirrorAt, DailyPlanner.CoverageDays, input.Window, Daily(input, today, token), input.Controlled,
            input.Direct, editable);
    }

    /// <summary>Pedido do 1059 à CAF e ao Almoxarifado para cobrir o 997 e o 998 por <paramref name="days"/> dias.</summary>
    public async Task<HubPlan> HubAsync(int days, bool editable, CancellationToken token)
    {
        var today = ReportCalendar.Today(clock);
        await using var db = await factory.CreateDbContextAsync(token);
        await using var tx = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token) : null;
        var input = await LoadAsync(db, today, true, token);
        if (tx != null) await tx.CommitAsync(token);
        return new(today, input.MirrorAt, days, input.Window, DailyPlanner.Order(Hub(input, today, days, token)).ToArray(),
            input.Controlled, input.Direct, editable);
    }

    /// <summary>Só a cobertura do 997 e do 998, com as mesmas faixas dos indicadores. Usada na Visão geral.</summary>
    public async Task<StockCoverage[]> LevelsAsync(CancellationToken token)
    {
        var today = ReportCalendar.Today(clock);
        await using var db = await factory.CreateDbContextAsync(token);
        await using var tx = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token) : null;
        var input = await LoadAsync(db, today, false, token);
        if (tx != null) await tx.CommitAsync(token);
        return Daily(input, today, token).Select(s => ReplenishmentIndicatorRules.Coverage(s.Code, s.Products)).ToArray();
    }

    /// <summary>Cobertura por tipo nos três estoques, os últimos dias dos destinos e as prioridades de hoje.</summary>
    public async Task<ReplenishmentIndicators> IndicatorsAsync(CancellationToken token)
    {
        var today = ReportCalendar.Today(clock);
        var since = today.AddDays(1 - ReplenishmentIndicatorRules.HistoryDays);
        await using var db = await factory.CreateDbContextAsync(token);
        await using var tx = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token) : null;
        var input = await LoadAsync(db, today, true, token);
        var ids = input.Products.Select(p => p.ItemId).ToArray();
        var locations = await db.Locations.AsNoTracking().Where(l => ReplenishmentSites.Destinations.Contains(l.Code))
            .ToDictionaryAsync(l => l.Id, l => l.Code, token);
        var locationIds = locations.Keys.ToArray();
        var mirrorDays = (await db.StockSnapshots.IgnoreQueryFilters().AsNoTracking().Where(s => s.Day >= since && s.Day <= today)
            .Select(s => s.Day).Distinct().ToListAsync(token)).ToHashSet();
        var stock = (await db.StockSnapshots.AsNoTracking()
                .Where(s => s.Day >= since && s.Day <= today && locationIds.Contains(s.LocationId) && ids.Contains(s.ItemId) &&
                    s.Validity >= s.Day && s.Quantity > 0)
                .GroupBy(s => new { s.Day, s.LocationId, s.ItemId })
                .Select(g => new { g.Key.Day, g.Key.LocationId, g.Key.ItemId, Quantity = g.Sum(s => s.Quantity) }).ToListAsync(token))
            .Select(s => new ReplenishmentIndicatorRules.DayStock(s.Day, locations[s.LocationId], s.ItemId, s.Quantity));
        // Um dia a mais na consulta cobre o fuso: a separação conta no dia de Brasília.
        var cutoff = new DateTimeOffset(since.AddDays(-1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var picks = (await db.ReplenishmentPicks.AsNoTracking()
                .Where(p => p.At >= cutoff && ReplenishmentSites.Destinations.Contains(p.Destination))
                .Select(p => new { p.At, p.Destination, p.Source, p.ItemId }).ToListAsync(token))
            .Select(p => new ReplenishmentIndicatorRules.DayPick(
                DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(p.At, ReportCalendar.Brasilia).DateTime), p.Destination, p.Source, p.ItemId))
            .Where(p => p.Day >= since && p.Day <= today);
        if (tx != null) await tx.CommitAsync(token);
        var sites = Daily(input, today, token);
        var hub = Hub(input, today, HubPlanner.DefaultDays, token);
        return new(today, input.MirrorAt, ReplenishmentIndicatorRules.HistoryDays,
            [.. sites.Select(s => ReplenishmentIndicatorRules.Coverage(s.Code, s.Products)),
                .. input.Hidden.Contains(ReplenishmentSites.Hub) ? Array.Empty<StockCoverage>()
                    : [ReplenishmentIndicatorRules.Coverage(ReplenishmentSites.Hub, hub)]],
            ReplenishmentIndicatorRules.History(today, mirrorDays, sites, stock, picks), ReplenishmentIndicatorRules.Priorities(sites));
    }

    /// <summary>
    /// Avisos do 997, do 998 e do 1059: lotes vencidos, saídas fora de FEFO, lotes que vencem antes de acabar, saldo
    /// negativo, contagens com erro, saldo no lugar errado e consumo em outra unidade.
    /// </summary>
    public async Task<ReplenishmentAlerts> AlertsAsync(CancellationToken token)
    {
        var today = ReportCalendar.Today(clock);
        var since = today.AddDays(-ReplenishmentAlertRules.UsageDays);
        var counted = today.AddDays(1 - ReplenishmentAlertRules.AccuracyDays);
        string[] sites = ReplenishmentAlertRules.Sites;
        await using var db = await factory.CreateDbContextAsync(token);
        await using var tx = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token) : null;
        var input = await LoadAsync(db, today, true, token);
        var items = input.Products.ToDictionary(p => p.ItemId, p => new ReplenishmentAlertRules.Item(p.ItemId, p.Code, p.Name, p.Unit));
        var ids = items.Keys.ToArray();
        var codes = await db.Locations.AsNoTracking().Where(l => sites.Contains(l.Code)).ToDictionaryAsync(l => l.Id, l => l.Code, token);
        var siteIds = codes.Keys.ToArray();
        var days = await db.StockSnapshots.IgnoreQueryFilters().AsNoTracking().Where(s => s.Day >= since && s.Day <= today)
            .Select(s => s.Day).Distinct().OrderBy(d => d).ToListAsync(token);
        var snapshots = (await db.StockSnapshots.AsNoTracking()
                .Where(s => s.Day >= since && s.Day <= today && siteIds.Contains(s.LocationId) && ids.Contains(s.ItemId))
                .Select(s => new { s.Day, s.LocationId, s.ItemId, s.BatchNumber, s.Validity, s.Quantity }).ToListAsync(token))
            .Select(s => new ReplenishmentAlertRules.SnapshotLot(s.Day, codes[s.LocationId], s.ItemId, s.BatchNumber, s.Validity, s.Quantity));
        var counts = await db.Set<LocationStockCheck>().AsNoTracking()
            .Where(c => sites.Contains(c.StockCode) && c.Day >= counted && c.Day <= today && ids.Contains(c.ItemId))
            .GroupBy(c => new { c.StockCode, c.ItemId })
            .Select(g => new ReplenishmentAlertRules.CountTally(g.Key.StockCode, g.Key.ItemId, g.Count(), g.Count(c => c.Book == c.Counted)))
            .ToListAsync(token);
        // Saldo positivo de qualquer produto nos três estoques: inclusive dos que ficaram fora da reposição.
        var stocked = await db.StockBalances.AsNoTracking().Where(b => b.Quantity > 0 && sites.Contains(b.Location.Code))
            .Select(b => new { b.ItemId, b.Item.Code, b.Item.Name, b.Item.Unit, Site = b.Location.Code, b.Batch.BatchNumber,
                b.Batch.Validity, b.Quantity })
            .ToListAsync(token);
        var present = stocked.Select(b => b.ItemId).Distinct().ToArray();
        var links = (await StockLinks.ReadAsync(db, token, present, everywhere: true)).ToLookup(l => l.ItemId, l => l.Code);
        var types = await ProductTypeService.ResolveAsync(db, present, token);
        if (tx != null) await tx.CommitAsync(token);

        var placements = stocked.GroupBy(b => (b.ItemId, b.Site)).Select(g =>
        {
            var row = g.First();
            var type = types.GetValueOrDefault(g.Key.ItemId);
            var lots = g.Select(b => (b.BatchNumber, Expiry: DateOnly.FromDateTime(b.Validity), b.Quantity))
                .OrderBy(l => l.Expiry).ThenBy(l => l.BatchNumber, StringComparer.Ordinal)
                .Select(l => new ReplenishmentAlertLot(l.BatchNumber, ReplenishmentAlertRules.Dated(l.BatchNumber, l.Expiry) ? l.Expiry : null,
                    l.Quantity))
                .ToArray();
            return new ReplenishmentAlertRules.Placement(new(row.ItemId, row.Code, row.Name, row.Unit), g.Key.Site, g.Sum(b => b.Quantity),
                lots, type?.OutBySpecies == true, type?.DirectTo997 == true, links[g.Key.ItemId].ToArray());
        });
        var alerts = new List<ReplenishmentAlert>();
        foreach (var product in input.Products)
        {
            token.ThrowIfCancellationRequested();
            alerts.AddRange(ReplenishmentAlertRules.Lots(product, input.Balances[product.ItemId], today));
            alerts.AddRange(ReplenishmentAlertRules.Units(product));
        }
        alerts.AddRange(ReplenishmentAlertRules.FefoOrder(snapshots, days, items));
        alerts.AddRange(ReplenishmentAlertRules.Accuracy(counts, items));
        alerts.AddRange(ReplenishmentAlertRules.Placements(placements));
        return new(today, input.MirrorAt, ReplenishmentAlertRules.UsageDays, days.Count, ReplenishmentAlertRules.ExpiryDays,
            ReplenishmentAlertRules.AccuracyDays, ReplenishmentAlertRules.AccuracyTarget, input.Products.Count(p => p.Review),
            ReplenishmentAlertRules.Order(alerts));
    }

    /// <summary>Sugestão de cada destino, já ordenada. Sem espelho, nada é calculado.</summary>
    private static DailySite[] Daily(PlanInput input, DateOnly today, CancellationToken token)
    {
        var sites = ReplenishmentSites.Destinations.ToDictionary(site => site, _ => new List<DailyProduct>());
        if (input.MirrorAt != null)
            foreach (var product in input.Products)
            {
                token.ThrowIfCancellationRequested();
                foreach (var (site, row) in DailyPlanner.Plan(product, input.Balances[product.ItemId], input.Picks[product.ItemId], today))
                    sites[site].Add(row);
            }
        return ReplenishmentSites.Destinations.Where(site => !input.Hidden.Contains(site)).Select(site => new DailySite(site, DailyPlanner.Order(sites[site]).ToArray())).ToArray();
    }

    private static List<DailyProduct> Hub(PlanInput input, DateOnly today, int days, CancellationToken token)
    {
        var rows = new List<DailyProduct>();
        if (input.MirrorAt == null || input.Hidden.Contains(ReplenishmentSites.Hub)) return rows;
        foreach (var product in input.Products)
        {
            token.ThrowIfCancellationRequested();
            rows.Add(HubPlanner.Plan(product, input.Balances[product.ItemId], input.Picks[product.ItemId], today, days));
        }
        return rows;
    }

    public async Task<PickOutcome> PickAsync(PickInput input, string actor, CancellationToken token)
    {
        await using var db = await factory.CreateDbContextAsync(token);
        // Quem não vê o saldo da origem ou do destino não registra movimento entre eles.
        if (!db.Access.AllowsStock(input.Destination!) || !db.Access.AllowsStock(input.Source!)) return PickOutcome.Missing;
        await using var tx = await db.Database.BeginTransactionAsync(token);
        // A mesma trava do espelho: a separação fica toda antes ou toda depois de uma importação.
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(1380997444)", token);
        var lots = input.Lots!.Select(l => (Batch: l.Batch!.Trim(), l.Quantity)).ToList();
        var previous = await db.ReplenishmentPicks.IgnoreQueryFilters().Include(p => p.Lots).SingleOrDefaultAsync(p => p.Id == input.Id, token);
        if (previous != null)
            return previous.Actor == actor && previous.Destination == input.Destination && previous.Source == input.Source &&
                previous.ItemId == input.ItemId && previous.Unit == input.Unit && previous.Lots.Count == lots.Count &&
                lots.All(l => previous.Lots.Any(p => p.BatchNumber == l.Batch && p.Quantity == l.Quantity))
                ? PickOutcome.Saved : PickOutcome.Conflict("Essa separação já foi registrada com outros dados. Atualize a lista.");
        var item = await db.Items.AsNoTracking().Where(i => i.Id == input.ItemId).Select(i => new { i.Id, i.Unit }).SingleOrDefaultAsync(token);
        if (item == null) return PickOutcome.Missing;
        if (item.Unit != input.Unit) return PickOutcome.Conflict("A unidade do produto mudou. Atualize a lista e separe de novo.");
        var linked = (await StockLinks.ReadAsync(db, token, [input.ItemId], everywhere: true)).Select(l => l.Code).ToHashSet();
        var receives = input.Destination == ReplenishmentSites.Hub
            ? linked.Overlaps([ReplenishmentSites.Pharmacy, ReplenishmentSites.Surgical, ReplenishmentSites.Hub])
            : linked.Contains(input.Destination!);
        if (!receives) return PickOutcome.Conflict($"O produto não está vinculado ao {input.Destination}. Atualize a lista.");
        var type = (await ProductTypeService.ResolveAsync(db, [input.ItemId], token))[input.ItemId];
        if (type.Excluded) return PickOutcome.Invalid("Este produto está fora da reposição, pela espécie ou pelo abastecimento direto no 997.");
        var others = Active(db.ReplenishmentPicks.AsNoTracking(), await MirrorAtAsync(db, token));
        var other = await others.Where(p => p.ItemId == input.ItemId && p.Destination == input.Destination && p.Source == input.Source)
            .Select(p => p.Actor).FirstOrDefaultAsync(token);
        if (other != null) return PickOutcome.Conflict($"{other} já separou esse produto para o {input.Destination}. Atualize a lista.");
        var batches = lots.Select(l => l.Batch).ToArray();
        var validity = (await db.Batches.AsNoTracking().Where(b => b.ItemId == input.ItemId && batches.Contains(b.BatchNumber))
            .Select(b => new { b.BatchNumber, b.Validity }).ToListAsync(token))
            .ToDictionary(b => b.BatchNumber, b => DateOnly.FromDateTime(b.Validity));
        var pick = new ReplenishmentPick
        {
            Id = input.Id, Destination = input.Destination!, Source = input.Source!, ItemId = input.ItemId, Unit = item.Unit,
            Quantity = lots.Sum(l => l.Quantity), At = clock.GetUtcNow(), Actor = actor,
            Lots = lots.Select(l => new ReplenishmentPickLot { PickId = input.Id, BatchNumber = l.Batch, Quantity = l.Quantity,
                Validity = validity.TryGetValue(l.Batch, out var v) ? v : null }).ToList(),
        };
        db.ReplenishmentPicks.Add(pick);
        await db.SaveChangesAsync(token);
        await tx.CommitAsync(token);
        return PickOutcome.Saved;
    }

    /// <summary>
    /// Desfaz uma separação que ainda não entrou no espelho. Sem a separação, não há o que desfazer (204); fora do acesso, 404.
    /// </summary>
    public async Task<PickOutcome> UndoAsync(Guid id, CancellationToken token)
    {
        await using var db = await factory.CreateDbContextAsync(token);
        await using var tx = await db.Database.BeginTransactionAsync(token);
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(1380997444)", token);
        var pick = await db.ReplenishmentPicks.IgnoreQueryFilters().SingleOrDefaultAsync(p => p.Id == id, token);
        if (pick == null) return PickOutcome.Saved;
        if (!db.Access.AllowsItem(pick.ItemId) || !db.Access.AllowsStock(pick.Destination) || !db.Access.AllowsStock(pick.Source))
            return PickOutcome.Missing;
        if (await MirrorAtAsync(db, token) is DateTime mirrorAt && pick.At <= Utc(mirrorAt))
            return PickOutcome.Conflict("O espelho foi importado depois dessa separação; ela já não pode ser desfeita.");
        db.ReplenishmentPicks.Remove(pick);
        await db.SaveChangesAsync(token);
        await tx.CommitAsync(token);
        return PickOutcome.Saved;
    }

    private static Task<DateTime?> MirrorAtAsync(AppDbContext db, CancellationToken token) =>
        db.StockBalances.IgnoreQueryFilters().MaxAsync(b => (DateTime?)b.UpdatedAt, token);

    /// <summary>Separações valem depois da última importação do espelho; sem espelho, todas valem.</summary>
    private static IQueryable<ReplenishmentPick> Active(IQueryable<ReplenishmentPick> picks, DateTime? mirrorAt)
    {
        if (mirrorAt is not DateTime at) return picks;
        var since = Utc(at);
        return picks.Where(p => p.At > since);
    }

    private static DateTimeOffset Utc(DateTime at) => new(DateTime.SpecifyKind(at, DateTimeKind.Utc));

    /// <summary>Confere o formato da separação; devolve o motivo da recusa ou nulo.</summary>
    public static string? Validate(PickInput input)
    {
        string[] destinations = [ReplenishmentSites.Pharmacy, ReplenishmentSites.Surgical, ReplenishmentSites.Hub];
        string[] sources = input.Destination == ReplenishmentSites.Hub
            ? [ReplenishmentSites.Caf, ReplenishmentSites.Warehouse]
            : [ReplenishmentSites.Hub, ReplenishmentSites.Caf, ReplenishmentSites.Warehouse];
        if (input.Id == Guid.Empty || input.ItemId <= 0 || string.IsNullOrWhiteSpace(input.Unit))
            return "Informe a separação, o produto e a unidade.";
        if (!destinations.Contains(input.Destination) || !sources.Contains(input.Source))
            return "Informe o estoque que recebe (997, 998 ou 1059) e uma origem válida para ele.";
        if (input.Lots is not { Length: > 0 and <= MaxLots } lots)
            return $"Informe de 1 a {MaxLots} lotes.";
        if (lots.Any(l => string.IsNullOrWhiteSpace(l.Batch) || l.Batch.Trim().Length > 100))
            return "Informe o número de cada lote, com até 100 caracteres.";
        if (lots.Any(l => l.Quantity is <= 0 or >= 1_000_000_000_000_000m || decimal.Round(l.Quantity, 3) != l.Quantity))
            return "Informe quantidades maiores que zero, com até três casas decimais.";
        if (lots.Select(l => l.Batch!.Trim()).Distinct(StringComparer.Ordinal).Count() != lots.Length)
            return "Cada lote entra uma vez só. Some as quantidades do mesmo lote.";
        return null;
    }

    internal sealed record PlanInput(DateTime? MirrorAt, ConsumptionWindow Window, List<DailyPlanner.Product> Products,
        ILookup<int, DailyPlanner.Balance> Balances, ILookup<int, DailyPlanner.Pick> Picks, int Controlled, int Direct,
        IReadOnlySet<string> Hidden);

    /// <summary>
    /// Produtos vinculados ao 997 ou ao 998 (e, com <paramref name="hub"/>, ao 1059) com consumo atribuído, lotes dos cinco
    /// estoques e separações em vigor. Os vínculos vêm com todos os estoques, porque decidem de qual deles sai o consumo de cada
    /// setor; saldo, mínimo e destino só dos liberados.
    /// </summary>
    internal static async Task<PlanInput> LoadAsync(AppDbContext db, DateOnly today, bool hub, CancellationToken token)
    {
        var mirrorAt = await MirrorAtAsync(db, token);
        var hidden = ReplenishmentSites.All.Where(code => !db.Access.AllowsStock(code)).ToHashSet();
        var names = await db.Locations.IgnoreQueryFilters().AsNoTracking().ToDictionaryAsync(l => l.Id, l => l.Name, token);
        var links = (await StockLinks.ReadAsync(db, token, everywhere: true)).ToLookup(l => l.ItemId);
        string[] scope = hub ? [.. ReplenishmentSites.Destinations, ReplenishmentSites.Hub] : ReplenishmentSites.Destinations;
        var linked = links.Where(g => g.Any(l => scope.Contains(l.Code) && !hidden.Contains(l.Code))).Select(g => g.Key).ToArray();
        var types = await ProductTypeService.ResolveAsync(db, linked, token);
        var excluded = types.Values.Where(t => t.Excluded).ToList();
        var ids = linked.Where(id => types.TryGetValue(id, out var t) && !t.Excluded).ToArray();
        var items = await (from i in db.Items.AsNoTracking()
                           where ids.Contains(i.Id)
                           join s in db.Set<ItemCatalogSettings>() on i.Id equals s.ItemId into settings
                           from s in settings.DefaultIfEmpty()
                           join r in db.Set<StockExportRule>() on i.Id equals r.ItemId into rules
                           from r in rules.DefaultIfEmpty()
                           join l in db.Locations on r.MinimumLocationId equals (int?)l.Id into minimums
                           from m in minimums.DefaultIfEmpty()
                           select new
                           {
                               i.Id, i.Code, i.Name, i.Unit, Package = (decimal?)s.MillilitersPerPackage, MinimumSite = (string?)m.Code,
                               Minimum = (decimal?)r.Minimum, TargetUnit = (string?)r.TargetUnit, SourceUnit = (string?)r.SourceUnit,
                               Factor = (decimal?)r.Factor,
                           }).ToListAsync(token);
        var balances = (await db.StockBalances.AsNoTracking()
                .Where(b => ids.Contains(b.ItemId) && ReplenishmentSites.All.Contains(b.Location.Code))
                .Select(b => new { b.ItemId, b.Location.Code, b.Batch.BatchNumber, b.Batch.Validity, b.Quantity }).ToListAsync(token))
            .ToLookup(b => b.ItemId, b => new DailyPlanner.Balance(b.Code, b.BatchNumber, DateOnly.FromDateTime(b.Validity), b.Quantity));

        var current = new DateOnly(today.Year, today.Month, 1);
        var from = current.AddMonths(-ConsumptionRates.AnnualMonths);
        var imported = await db.SectorConsumptions.IgnoreQueryFilters().AsNoTracking().Where(c => c.ReferenceMonth >= from && c.ReferenceMonth < current)
            .Select(c => c.ReferenceMonth).Distinct().ToListAsync(token);
        var importedOn = (await db.FinancialImports.AsNoTracking().Where(f => f.ReferenceMonth >= from && f.ReferenceMonth < current)
                .GroupBy(f => f.ReferenceMonth).Select(g => new { Month = g.Key, At = g.Max(f => f.ImportedAt) }).ToListAsync(token))
            .ToDictionary(x => x.Month, x => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(x.At, ReportCalendar.Brasilia).DateTime));
        var months = ConsumptionRates.Cover(today, imported, importedOn);
        var codes = items.Select(i => i.Code).ToArray();
        var uses = (await db.SectorConsumptions.AsNoTracking()
                .Where(c => codes.Contains(c.ProductCode) && c.ReferenceMonth >= from && c.ReferenceMonth < current)
                .Select(c => new SectorUse(c.ProductCode, c.ReferenceMonth, c.SectorName, c.Quantity)).ToListAsync(token))
            .ToLookup(u => u.ProductCode);
        var units = (await db.MonthlyItemPrices.AsNoTracking()
                .Where(p => codes.Contains(p.ProductCode) && p.ReferenceMonth >= from && p.ReferenceMonth < current)
                .Select(p => new { p.ProductCode, p.ReferenceMonth, p.ReportUnit }).ToListAsync(token))
            .ToLookup(p => p.ProductCode);
        var groups = new Dictionary<string, SectorGroup>();

        var products = new List<DailyPlanner.Product>();
        foreach (var item in items.OrderBy(i => i.Id))
        {
            var mine = links[item.Id].ToList();
            var destinations = ReplenishmentSites.Destinations.Where(site => mine.Any(l => l.Code == site)).ToArray();
            // Setor com estoque próprio vinculado ao produto se abastece dele (ConsumptionSectors.SelfSupplied).
            var own = mine.Where(l => !ReplenishmentSites.All.Contains(l.Code)).Select(l => names.GetValueOrDefault(l.LocationId) ?? l.Code)
                .Distinct().ToArray();
            var pharmacy = destinations.Contains(ReplenishmentSites.Pharmacy);
            var surgical = destinations.Contains(ReplenishmentSites.Surgical);
            string? Destination(string sector)
            {
                if (!groups.TryGetValue(sector, out var group)) groups[sector] = group = ConsumptionSectors.GroupOf(sector);
                return ConsumptionSectors.Destination(group, sector, pharmacy, surgical, own);
            }
            var rule = item.SourceUnit == null ? null : new UnitRule(item.SourceUnit, item.Factor ?? 1m);
            var reportUnits = units[item.Code].ToDictionary(u => u.ReferenceMonth, u => u.ReportUnit);
            var rates = ConsumptionRates.Rates(today, months, uses[item.Code], Destination, reportUnits, item.Unit, rule, destinations);
            var visible = destinations.Where(site => !hidden.Contains(site)).ToArray();
            // O mínimo manual vale no estoque escolhido e na unidade do cadastro.
            var minimums = new Dictionary<string, decimal>();
            string[] stocks = hub && mine.Any(l => l.Code == ReplenishmentSites.Hub) ? [.. visible, ReplenishmentSites.Hub] : visible;
            if (item is { MinimumSite: { } site, Minimum: decimal minimum } && stocks.Contains(site) &&
                (item.TargetUnit == null || string.Equals(item.TargetUnit, item.Unit, StringComparison.OrdinalIgnoreCase)))
                minimums[site] = minimum;
            var type = types[item.Id];
            products.Add(new(item.Id, item.Code, item.Name, item.Unit, type.Kind, type.Basis is TypeBasis.Name or TypeBasis.None,
                DailyPlanner.Step(item.Unit, item.Name, item.Package), rates, minimums, visible)
                { Hidden = hidden, Elsewhere = visible.Length < destinations.Length });
        }

        var picks = (await Active(db.ReplenishmentPicks.AsNoTracking().Include(p => p.Lots), mirrorAt)
                .Where(p => ids.Contains(p.ItemId)).ToListAsync(token))
            .ToLookup(p => p.ItemId, p => new DailyPlanner.Pick(p.Id, p.Destination, p.Source, p.Quantity,
                p.Lots.OrderBy(l => l.Validity ?? DateOnly.MaxValue).ThenBy(l => l.BatchNumber, StringComparer.Ordinal)
                    .Select(l => new ReplenishmentLot(l.BatchNumber, l.Validity, l.Quantity)).ToArray(), p.At, p.Actor));
        return new(mirrorAt, ConsumptionRates.Window(today, months), products, balances, picks,
            excluded.Count(t => t.OutBySpecies), excluded.Count(t => !t.OutBySpecies), hidden);
    }
}
