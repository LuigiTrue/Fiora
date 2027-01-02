using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Services.Implementatios;
using Fiora.Services.Import;
using Fiora.Domain.Entities;
using Fiora.Models.Purchasing;
using Fiora.Services.Interfaces;
using Fiora.Services.Intelligence;
using Fiora.Services.Replenishment;

namespace Fiora.Services.Purchasing;

public sealed partial class PurchaseRequestService(IDbContextFactory<AppDbContext> factory, TimeProvider clock) : IPurchaseRequestService
{
    public async Task<List<RequestSummary>> ListAsync(bool? completed = null)
    {
        await using var db = await factory.CreateDbContextAsync();
        var requests = await db.Set<PurchaseRequest>().AsNoTracking().Where(r => completed == null || r.Complete == completed)
            .OrderByDescending(r => r.Created).Select(r => new { r.Id, r.Description, r.Created, r.Owner, r.Complete,
                Finished = r.Stages.Count(s => s.Complete), Stages = r.Stages.Count }).ToListAsync();
        var ids = requests.Select(r => r.Id).ToArray();
        var buying = (await db.Set<PurchaseLine>().AsNoTracking().Where(l => ids.Contains(l.RequestId) && l.Approved > 0)
            .Select(l => new { l.RequestId, l.Code, l.Price, l.Suggested, l.Approved, l.Reason }).ToListAsync()).ToLookup(l => l.RequestId);
        var keys = await ApprovedKeysAsync(db, null);
        var families = await ProductFamilies.LoadAsync(db, default);
        var now = clock.GetUtcNow();
        return requests.Select(r =>
        {
            var lines = buying[r.Id].ToList();
            var priced = lines.Where(l => l.Price.HasValue).ToList();
            var codes = keys[r.Id].ToHashSet();
            var approved = lines.Count(l => SuggestionApproval.Approved(l.Code, codes, families));
            return new RequestSummary(r.Id, r.Description, r.Created, r.Owner, r.Complete, r.Finished, priced.Count == 0 ? null
                    : priced.Sum(l => l.Price * (r.Complete ? l.Approved : SuggestionApproval.Quantity(l.Suggested, l.Approved, l.Reason))),
                priced.Count > 0 && lines.Count > priced.Count, r.Stages, SuggestionApproval.Status(approved, lines.Count - approved, r.Created, now),
                approved, lines.Count - approved);
        }).ToList();
    }

    public async Task<RequestView> OpenAsync(Guid id)
    {
        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead);
        var header = await db.Set<PurchaseRequest>().AsNoTracking().Include(r => r.Stages).SingleAsync(r => r.Id == id);
        var lines = await db.Set<PurchaseLine>().AsNoTracking().Where(l => l.RequestId == id).OrderBy(l => l.Name).ThenBy(l => l.Code).ToListAsync();
        if (!header.Complete) foreach (var line in lines) line.Approved = SuggestionApproval.Quantity(line.Suggested, line.Approved, line.Reason);
        var referenceMonth = new DateOnly(header.Reference.Year, header.Reference.Month, 1);
        DateOnly[] months = [referenceMonth.AddMonths(-3), referenceMonth.AddMonths(-2), referenceMonth.AddMonths(-1)];
        var visibleItems = lines.Where(l => header.Complete ? l.Approved > 0 : Reviewable(l)).Select(l => l.ItemId).ToArray();
        // Aggregate the saved observations without transferring each item's full calculation to the grid.
        var consumption = visibleItems.Length == 0 ? [] : await db.Database.SqlQuery<PurchaseMonthConsumption>($"""
            WITH recorded AS (
                SELECT m."ItemId", date_trunc('month', d."Date"::timestamp)::date AS "Month",
                       count(*)::int AS "Days", sum(d."Quantity") AS "Total"
                FROM purchase_memories AS m
                CROSS JOIN LATERAL jsonb_to_recordset(m."Snapshot" -> 'History') AS d("Date" date, "Quantity" numeric)
                WHERE m."RequestId" = {id} AND m."ItemId" = ANY({visibleItems})
                  AND d."Date" >= {months[0]} AND d."Date" < {referenceMonth}
                GROUP BY m."ItemId", date_trunc('month', d."Date"::timestamp)::date),
            covered AS (
                -- Dias do mês cobertos pelo diário importado: sem registro do item, esses dias valem zero.
                SELECT i."ReferenceMonth" AS "Month",
                       max(least(i."RecordedThrough", (i."ReferenceMonth" + interval '1 month' - interval '1 day')::date) - i."ReferenceMonth" + 1)::int AS "Days"
                FROM consumption_imports AS i
                WHERE i."ReferenceMonth" >= {months[0]} AND i."ReferenceMonth" < {referenceMonth}
                GROUP BY i."ReferenceMonth")
            SELECT v."ItemId", c."Month", greatest(coalesce(r."Days", 0), c."Days") AS "Days", coalesce(r."Total", 0) AS "Total"
            FROM covered AS c CROSS JOIN unnest({visibleItems}) AS v("ItemId")
            LEFT JOIN recorded AS r ON r."ItemId" = v."ItemId" AND r."Month" = c."Month"
            UNION ALL
            SELECT r."ItemId", r."Month", r."Days", r."Total" FROM recorded AS r
            WHERE NOT EXISTS (SELECT 1 FROM covered AS c WHERE c."Month" = r."Month")
            """).ToListAsync();
        // Hora da última importação do espelho: comparada com a conferência das transferências.
        var mirror = await db.StockBalances.MaxAsync(b => (DateTime?)b.UpdatedAt);
        var scope = await ScopeAsync(db);
        var types = await db.Set<CatalogType>().AsNoTracking().OrderBy(t => t.Id).ToListAsync();
        var changes = header.Complete ? [] : await ChangesAsync(db, lines);
        var sectorCodes = lines.Where(l => l.Sectors != null).SelectMany(l => l.Sectors!.Split(',')).Concat(changes.SelectMany(c => c.Stocks)).Distinct().ToArray();
        var stockNames = await db.Locations.AsNoTracking().Where(l => sectorCodes.Contains(l.Code)).ToDictionaryAsync(l => l.Code, l => l.Name);
        // Estoques do espelho com saldo e sem papel definido: ficam fora do saldo até a classificação.
        var pendingStocks = (await db.Locations.AsNoTracking().Where(l => l.StockBalances.Any(b => b.Quantity > 0))
                .Select(l => new { l.Code, l.Name, l.PurchaseRole }).ToListAsync())
            .Where(l => scope.Pending(l.Code)).OrderBy(l => l.Code, StringComparer.Ordinal).Select(l => new PendingStock(l.Code, l.Name)).ToList();
        var linked = await (from r in db.Set<PurchaseRequestSolicitation>().AsNoTracking()
                            join s in db.Set<PurchaseSolicitation>() on r.SolicitationId equals s.Id
                            where r.RequestId == id
                            orderby s.IssuedOn, s.Id
                            select new LinkedSolicitation(s.Id, s.Number, s.IssuedOn)).ToListAsync();
        var keys = (await ApprovedKeysAsync(db, id))[id].ToHashSet();
        var families = await ProductFamilies.LoadAsync(db, default);
        await tx.CommitAsync();
        var approved = lines.Where(l => SuggestionApproval.Approved(l.Code, keys, families)).Select(l => l.ItemId).ToHashSet();
        var buying = lines.Where(l => l.Approved > 0).ToList();
        var confirmed = buying.Count(l => approved.Contains(l.ItemId));
        return new(header, lines, months, consumption.ToDictionary(m => (m.ItemId, m.Month))) { PendingStocks = pendingStocks,
            Types = types.Where(t => t.Active).Select(t => new PurchaseType(t.Id, t.Name)).ToList(), TypeNames = types.ToDictionary(t => t.Id, t => t.Name),
            ConfigChanges = changes, StockNames = stockNames, Solicitations = linked, ApprovedItems = approved,
            Status = SuggestionApproval.Status(confirmed, buying.Count - confirmed, header.Created, clock.GetUtcNow()),
            MirrorImportedAt = mirror is DateTime at ? new DateTimeOffset(DateTime.SpecifyKind(at, DateTimeKind.Utc)) : null };
    }

    /// <summary>Cria o pedido com uma etapa por tipo de produto em uso, todas com a mesma cobertura inicial.</summary>
    public async Task CreateAsync(PurchaseRequest request, Coverage policy)
    {
        if (request.Id == Guid.Empty || string.IsNullOrWhiteSpace(request.Description) || string.IsNullOrWhiteSpace(request.Owner) ||
            request.Reference.Year is < 1900 or > 9900)
            throw new InvalidOperationException("Informe descrição, responsável e referência válida.");
        policy.Validate();
        if (request.TransfersCheckedAt > clock.GetUtcNow().AddMinutes(5))
            throw new InvalidOperationException("A conferência das transferências não pode estar no futuro.");
        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        // Same form token serializes retries, including simultaneous submissions.
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({request.Id.ToString()}, 0))");
        if (await db.Set<PurchaseRequest>().AnyAsync(r => r.Id == request.Id)) return;
        var entity = new PurchaseRequest { Id = request.Id, Description = request.Description.Trim(), Owner = request.Owner.Trim(),
            Reference = request.Reference, Notes = request.Notes.Trim(), Created = clock.GetUtcNow(),
            TransfersCheckedAt = request.TransfersCheckedAt, TransfersCheckedBy = request.TransfersCheckedBy?.Trim() };
        db.Add(entity);
        var products = await (from i in db.Items.AsNoTracking() where i.IsActive
                        join c in db.Set<PurchaseProduct>() on i.Id equals c.ItemId into configs
                        from c in configs.DefaultIfEmpty()
                        select new { i.Id, i.Code, i.Name, i.Unit, c.Pack, Minimum = (decimal?)c.Minimum }).ToListAsync();
        // Filhos de uma família não viram linha: o mestre já soma consumo e saldo deles (ProductFamilies).
        var families = await ProductFamilies.LoadAsync(db, default);
        // Todo produto entra no pedido, menos os marcados como "Pedido pelo setor" num estoque incluído (17/12/2026).
        var orders = await StockLinks.SectorOrdersAsync(db, default);
        var masters = products.Where(p => !families.IsChild(p.Id)).ToList();
        var types = await ProductTypeService.FamilyTypesAsync(db, families, masters.Select(i => i.Id).ToArray(), default);
        var sections = new HashSet<int>();
        foreach (var i in masters)
        {
            var (section, sectors) = Destination(i.Id, types[i.Id], families, orders);
            sections.Add(section);
            db.Add(new PurchaseLine { RequestId = entity.Id, ItemId = i.Id, Code = i.Code, Name = i.Name, Unit = i.Unit,
                Section = section, Sectors = sectors,
                Evidence = JsonSerializer.Serialize(new BuyerEvidence { Pack = i.Pack, Minimum = i.Minimum ?? 0 }) });
        }
        var names = await ProductTypeService.NamesAsync(db, default);
        entity.Stages = sections.Where(Sections.IsStage).Order()
            .Select(s => new PurchaseStage { Section = s, Name = names[s], Policy = JsonSerializer.Serialize(policy) }).ToList();
        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }

    private async Task Change(Guid id, int version, Func<AppDbContext, PurchaseRequest, Task> action)
    {
        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead);
        var request = await db.Set<PurchaseRequest>().Include(r => r.Stages).SingleAsync(r => r.Id == id);
        if (request.Complete || request.Version != version)
            throw new InvalidOperationException("O pedido foi atualizado. Volte à lista e abra a versão salva.");
        await action(db, request);
        request.Version++;
        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }

    /// <summary>
    /// Aplica ao pedido em revisão o tipo e a configuração de estoque atuais, de todos os produtos ou só de <paramref name="item"/>.
    /// Quem muda de tipo leva a quantidade ajustada, que volta para conferência; quem passa a ser pedido pelo setor sai do
    /// cálculo; quem deixa de ser volta e é calculado. Cada tipo sem etapa ganha a dele, e a etapa que esvazia sai do pedido.
    /// </summary>
    public Task ApplyConfigurationAsync(Guid id, int version, int? item = null) => Change(id, version, async (db, r) =>
    {
        var lines = await db.Set<PurchaseLine>().Where(l => l.RequestId == id).ToListAsync();
        var changes = (await ChangesAsync(db, lines)).Where(c => item == null || c.ItemId == item).ToList();
        if (changes.Count == 0) throw new InvalidOperationException(item == null ? "O pedido já segue o cadastro atual." : "O produto já está nesse tipo no pedido.");
        var byId = lines.ToDictionary(l => l.ItemId);
        var names = await ProductTypeService.NamesAsync(db, default);
        var generated = r.Stages.Any(s => s.Generated.HasValue);
        var moved = new List<PurchaseLine>();
        foreach (var target in changes.GroupBy(c => c.To))
        {
            var entering = target.Select(c => byId[c.ItemId]).ToList();
            if (Sections.IsStage(target.Key) && r.Stages.All(s => s.Section != target.Key))
            {
                // Os parâmetros vêm da etapa de onde sai a maior parte dos produtos.
                var origin = entering.GroupBy(l => l.Section).OrderByDescending(g => g.Count()).ThenBy(g => g.Key)
                    .Select(g => r.Stages.SingleOrDefault(s => s.Section == g.Key)).OfType<PurchaseStage>().FirstOrDefault();
                r.Stages.Add(new PurchaseStage { RequestId = id, Section = target.Key, Name = names[target.Key],
                    Policy = origin?.Policy ?? JsonSerializer.Serialize(new Coverage()) });
            }
            foreach (var change in target)
            {
                var line = byId[change.ItemId];
                if (r.Stages.SingleOrDefault(s => s.Section == line.Section) is { } previous) previous.Complete = false;
                if (!Sections.IsStage(change.To)) await DiscardAsync(db, line);
                line.Section = change.To;
                line.Sectors = change.To == Sections.ByStock ? string.Join(",", change.Stocks) : null;
                if (Sections.IsStage(change.To)) moved.Add(line);
            }
        }
        foreach (var empty in r.Stages.Where(s => lines.All(l => l.Section != s.Section)).ToArray())
        {
            r.Stages.Remove(empty);
            db.Remove(empty);
        }
        await db.SaveChangesAsync();
        foreach (var group in moved.GroupBy(l => l.Section))
        {
            var stage = r.Stages.Single(s => s.Section == group.Key);
            stage.Complete = false;
            // A etapa nova de um pedido já calculado nasce calculada.
            if (stage.Generated.HasValue || generated && group.Count() == lines.Count(l => l.Section == group.Key))
                await Generate(db, r, stage, Read<Coverage>(stage.Policy), group.Select(l => l.ItemId).ToArray());
            else foreach (var line in group) await DiscardAsync(db, line);
        }
    });

    /// <summary>Descarta o cálculo, a memória e o ajuste da linha.</summary>
    private static async Task DiscardAsync(AppDbContext db, PurchaseLine line)
    {
        await db.Set<PurchaseMemory>().Where(m => m.RequestId == line.RequestId && m.ItemId == line.ItemId).ExecuteDeleteAsync();
        ClearCalculation(line);
    }

    /// <summary>Destino do produto pelo cadastro: −5 com os estoques, quando algum estoque incluído o marca; senão, o tipo em vigor.</summary>
    private static (int Section, string? Sectors) Destination(int item, ResolvedType? type, ProductFamilies families,
        IReadOnlyDictionary<int, SectorStock[]> orders)
    {
        var stocks = families.MembersOf(item).SelectMany(m => orders.GetValueOrDefault(m) ?? []).Select(o => o.Code).Distinct()
            .OrderBy(c => c.Length).ThenBy(c => c, StringComparer.Ordinal).ToArray();
        return stocks.Length > 0 ? (Sections.ByStock, string.Join(",", stocks)) : (type?.TypeId ?? Sections.Unclassified, null);
    }

    /// <summary>Linhas que não estão onde o cadastro atual manda: tipo trocado, setor marcado ou desmarcado, ou outros estoques.</summary>
    private static async Task<List<ConfigChange>> ChangesAsync(AppDbContext db, IReadOnlyList<PurchaseLine> lines)
    {
        var ids = lines.Select(l => l.ItemId).ToArray();
        var families = await ProductFamilies.LoadAsync(db, default);
        var orders = await StockLinks.SectorOrdersAsync(db, default, families.Expand(ids));
        var types = await ProductTypeService.FamilyTypesAsync(db, families, ids, default);
        var changes = new List<ConfigChange>();
        foreach (var line in lines)
        {
            var (to, sectors) = Destination(line.ItemId, types[line.ItemId], families, orders);
            if (line.Section != to || line.Sectors != sectors)
                changes.Add(new(line.ItemId, line.Code, line.Name, line.Section, to, sectors?.Split(',') ?? []));
        }
        return changes;
    }

    /// <summary>Papéis dos estoques no pedido, com os padrões para os que não foram configurados.</summary>
    internal static async Task<PurchaseScope> ScopeAsync(AppDbContext db) =>
        new(await db.Locations.AsNoTracking().ToDictionaryAsync(l => l.Code, l => l.PurchaseRole));

    private static PurchaseStage StageOf(PurchaseRequest request, PurchaseLine line) =>
        request.Stages.SingleOrDefault(s => s.Section == line.Section)
        ?? throw new InvalidOperationException("O produto não está no cálculo deste pedido.");

    private static void ClearCalculation(PurchaseLine line)
    {
        line.Demand = line.Stock = line.Incoming = line.Suggested = line.Approved = line.Price = line.BeforeAdjustment = null;
        line.Shortage = null;
        line.Reason = null;
        line.Critical = line.Limited = line.Recheck = false;
    }

    private static async Task<PurchaseProduct> Product(AppDbContext db, int item)
    {
        var config = await db.Set<PurchaseProduct>().FindAsync(item);
        if (config != null) return config;
        config = new PurchaseProduct { ItemId = item };
        db.Add(config);
        return config;
    }

    public Task GenerateAsync(Guid id, int version, int section, Coverage policy) => Change(id, version,
        (db, r) => Generate(db, r, r.Stages.Single(s => s.Section == section), policy, null));

    public async Task<PurchaseCalculation> DetailAsync(Guid id, int item, int expectedVersion)
    {
        await using var db = await factory.CreateDbContextAsync();
        var snapshot = await (from m in db.Set<PurchaseMemory>()
                              join r in db.Set<PurchaseRequest>() on m.RequestId equals r.Id
                              where r.Id == id && r.Version == expectedVersion && m.ItemId == item
                              select m.Snapshot).SingleOrDefaultAsync();
        if (snapshot == null) throw new InvalidOperationException("A geração mudou. Volte à lista e reabra o pedido.");
        var calculation = Read<PurchaseCalculation>(snapshot);
        var family = (await StockPositionService.FamiliesAsync(db, [item])).GetValueOrDefault(item);
        var reference = await StockPositionService.ReferenceAsync(db, item);
        calculation.Position = family == null && reference == null ? null : new(family, reference);
        var codes = calculation.Lots.Select(l => l.Location).Concat(calculation.Kits?.Lots.Select(l => l.Location) ?? []).Distinct().ToArray();
        calculation.StockNames = await db.Locations.AsNoTracking().Where(l => codes.Contains(l.Code)).ToDictionaryAsync(l => l.Code, l => l.Name);
        return calculation;
    }

    public Task VerifyAsync(Guid id, int version, int item, BuyerEvidence evidence, string actor) => Change(id, version, async (db, r) =>
    {
        evidence.Validate(r.Reference);
        if (string.IsNullOrWhiteSpace(actor)) throw new InvalidOperationException("Responsável pela conferência indisponível.");
        evidence.By = actor;
        evidence.At = clock.GetUtcNow();
        evidence.BookQuantityAtCount = null;
        if (evidence.StockChecked && evidence.ReplaceStock)
        {
            var day = LocalDate(evidence.At.Value).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            evidence.BookQuantityAtCount = await db.StockBalances
                .Where(b => b.ItemId == item && b.Batch.Validity >= day && b.Quantity > 0)
                .SumAsync(b => b.Quantity);
        }
        var line = await db.Set<PurchaseLine>().SingleAsync(l => l.RequestId == id && l.ItemId == item);
        var config = await Product(db, item);
        var previous = Read<BuyerEvidence>(line.Evidence);
        if (evidence.Pack != previous.Pack) config.Pack = evidence.Pack;
        if (evidence.Minimum != previous.Minimum) config.Minimum = evidence.Minimum;
        line.Evidence = JsonSerializer.Serialize(evidence);
        var stage = StageOf(r, line);
        await Generate(db, r, stage, Read<Coverage>(stage.Policy), [item]);
    });

    public Task AdjustAsync(Guid id, int version, int item, decimal approved, string reason) => Change(id, version, async (db, r) =>
    {
        if (approved < 0 || string.IsNullOrWhiteSpace(reason)) throw new InvalidOperationException("Informe quantidade não negativa e justificativa.");
        var line = await db.Set<PurchaseLine>().SingleAsync(l => l.RequestId == id && l.ItemId == item);
        var stage = StageOf(r, line);
        if (!stage.Generated.HasValue) throw new InvalidOperationException("Calcule este tipo antes de revisar.");
        if (approved > 0 && !(line.Suggested > 0))
            throw new InvalidOperationException("O produto precisa ter uma necessidade de compra calculada.");
        var memory = await db.Set<PurchaseMemory>().SingleAsync(m => m.RequestId == id && m.ItemId == item);
        UpdateQuantity(line, memory, approved, reason.Trim());
        stage.Complete = false;
    });

    private static void UpdateQuantity(PurchaseLine line, PurchaseMemory memory, decimal approved, string reason)
    {
        if (line.Reason == null) line.BeforeAdjustment = line.Suggested;
        line.Reason = reason;
        var calculation = Read<PurchaseCalculation>(memory.Snapshot);
        PurchaseCalculator.ApplyDecisionProjection(calculation, approved);
        memory.Snapshot = JsonSerializer.Serialize(calculation);
        line.Approved = approved;
        line.Recheck = false;
    }

    public Task SaveReviewAsync(Guid id, int version, IReadOnlyDictionary<int, decimal> quantities, bool approve) =>
        Change(id, version, async (db, request) =>
        {
            if (request.Stages.Any(s => !s.Generated.HasValue || !Read<Coverage>(s.Policy).ThirtyDayProjection))
                throw new InvalidOperationException("Recalcule o pedido para aplicar a projeção de 30 dias em todos os tipos.");

            var edits = quantities.Keys.ToArray();
            if (edits.Length > 0)
            {
                var changed = await (from line in db.Set<PurchaseLine>()
                    join memory in db.Set<PurchaseMemory>() on new { line.RequestId, line.ItemId } equals new { memory.RequestId, memory.ItemId }
                    where line.RequestId == id && edits.Contains(line.ItemId) && line.Suggested > 0
                    select new { Line = line, Memory = memory }).ToListAsync();
                if (changed.Count != edits.Length || quantities.Values.Any(q => q < 0))
                    throw new InvalidOperationException("Informe quantidades válidas para os produtos com compra sugerida.");
                foreach (var row in changed)
                {
                    UpdateQuantity(row.Line, row.Memory, quantities[row.Line.ItemId], "Quantidade alterada na grade.");
                    request.Stages.Single(s => s.Section == row.Line.Section).Complete = false;
                }
                await db.SaveChangesAsync();
            }

            if (approve)
            {
                if (!await db.Set<PurchaseLine>().AnyAsync(l => l.RequestId == id && l.Suggested > 0 && l.Approved > 0))
                    throw new InvalidOperationException("Inclua ao menos um produto com quantidade aprovada positiva.");
                await db.Set<PurchaseLine>().Where(l => l.RequestId == id && l.Recheck)
                    .ExecuteUpdateAsync(set => set.SetProperty(l => l.Recheck, false));
                foreach (var stage in request.Stages) stage.Complete = true;
                await CloseAsync(db, request);
            }
        });

    public Task FinishAsync(Guid id, int version, int section) => Change(id, version, async (db, r) =>
    {
        var stage = r.Stages.Single(s => s.Section == section);
        if (!stage.Generated.HasValue) throw new InvalidOperationException("Calcule este tipo antes de concluir.");
        var lines = await db.Set<PurchaseLine>().Where(l => l.RequestId == id && l.Section == section).ToListAsync();
        if (lines.Any(l => l.Recheck || (l.Reason == null && (l.Limited || l.Shortage.HasValue || l.Suggested == null))))
            throw new InvalidOperationException("Confira as pendências e registre uma decisão ou exclusão justificada.");
        stage.Complete = true;
        if (r.Stages.All(s => s.Complete))
        {
            if (await db.Set<PurchaseLine>().AnyAsync(l => l.RequestId == id && l.Section == Sections.Unclassified))
                throw new InvalidOperationException("Defina o tipo dos produtos pendentes antes de finalizar o pedido.");
            await CloseAsync(db, r);
        }
    });

    /// <summary>Conclui a revisão com as quantidades que a tela mostra.</summary>
    private static async Task CloseAsync(AppDbContext db, PurchaseRequest request)
    {
        foreach (var line in await db.Set<PurchaseLine>().Where(l => l.RequestId == request.Id && l.Reason == null && l.Approved > 0).ToListAsync())
            line.Approved = SuggestionApproval.Quantity(line.Suggested, line.Approved, line.Reason);
        request.Complete = true;
    }

    /// <summary>Linhas que pedem revisão: necessidade positiva, pendência de cálculo, risco de ruptura ou decisão registrada.</summary>
    public static bool Reviewable(PurchaseLine line) =>
        Sections.IsStage(line.Section) && (line.Suggested != 0 || line.Shortage.HasValue || line.Reason != null || line.Approved > 0);

    private static T Read<T>(string json) => JsonSerializer.Deserialize<T>(json)!;
}
