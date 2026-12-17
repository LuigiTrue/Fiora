using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Services.Implementatios;
using Fiora.Services.Import;
using Fiora.Domain.Entities;
using Fiora.Models.Purchasing;
using Fiora.Services.Interfaces;

namespace Fiora.Services.Purchasing;

public sealed partial class PurchaseRequestService(IDbContextFactory<AppDbContext> factory, TimeProvider clock) : IPurchaseRequestService
{
    public async Task<List<RequestSummary>> ListAsync(bool completed)
    {
        await using var db = await factory.CreateDbContextAsync();
        var totals = from l in db.Set<PurchaseLine>()
                     where l.Approved > 0
                     group l by l.RequestId into g
                     select new { Id = g.Key, Priced = g.Count(l => l.Price.HasValue), Count = g.Count(), Cost = g.Sum(l => l.Price * l.Approved) };
        return await (from r in db.Set<PurchaseRequest>() where r.Complete == completed
                      join t in totals on r.Id equals t.Id into costs
                      from t in costs.DefaultIfEmpty()
                      orderby r.Created descending
                      select new RequestSummary(r.Id, r.Description, r.Created, r.Owner, r.Complete,
                          r.Stages.Count(s => s.Complete), ((int?)t.Priced ?? 0) > 0 ? t.Cost : null, ((int?)t.Priced ?? 0) > 0 && t.Count > t.Priced,
                          r.Stages.Count)).ToListAsync();
    }

    public async Task<RequestView> OpenAsync(Guid id)
    {
        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead);
        var header = await db.Set<PurchaseRequest>().AsNoTracking().Include(r => r.Stages).SingleAsync(r => r.Id == id);
        var lines = await db.Set<PurchaseLine>().AsNoTracking().Where(l => l.RequestId == id).OrderBy(l => l.Name).ThenBy(l => l.Code).ToListAsync();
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
        var pending = lines.Where(l => l.Section == Sections.Unclassified).Select(l => l.ItemId).ToArray();
        var scope = await ScopeAsync(db);
        // A espécie da posição mensal (R_POS_EST) sugere a etapa; espécies de setor não sugerem nada.
        var families = (await StockPositionService.FamiliesAsync(db, pending))
            .Where(f => f.Value.Section is int s && Sections.Current.Contains(s)).ToDictionary(f => f.Key, f => f.Value);
        var changes = header.Complete ? [] : await ChangesAsync(db, lines);
        var sectorCodes = lines.Where(l => l.Sectors != null).SelectMany(l => l.Sectors!.Split(',')).Concat(changes.SelectMany(c => c.Stocks)).Distinct().ToArray();
        var stockNames = await db.Locations.AsNoTracking().Where(l => sectorCodes.Contains(l.Code)).ToDictionaryAsync(l => l.Code, l => l.Name);
        // Estoques do espelho com saldo e sem papel definido: ficam fora do saldo até a classificação.
        var pendingStocks = (await db.Locations.AsNoTracking().Where(l => l.StockBalances.Any(b => b.Quantity > 0))
                .Select(l => new { l.Code, l.Name, l.PurchaseRole }).ToListAsync())
            .Where(l => scope.Pending(l.Code)).OrderBy(l => l.Code, StringComparer.Ordinal).Select(l => new PendingStock(l.Code, l.Name)).ToList();
        await tx.CommitAsync();
        return new(header, lines, months, consumption.ToDictionary(m => (m.ItemId, m.Month))) { Families = families, PendingStocks = pendingStocks,
            ConfigChanges = changes, StockNames = stockNames,
            MirrorImportedAt = mirror is DateTime at ? new DateTimeOffset(DateTime.SpecifyKind(at, DateTimeKind.Utc)) : null };
    }

    public async Task CreateAsync(PurchaseRequest request, Coverage[] policies)
    {
        if (request.Id == Guid.Empty || string.IsNullOrWhiteSpace(request.Description) || string.IsNullOrWhiteSpace(request.Owner) ||
            request.Reference.Year is < 1900 or > 9900 || policies.Length != Sections.Current.Length)
            throw new InvalidOperationException("Informe descrição, responsável, referência válida e cobertura das quatro etapas.");
        foreach (var p in policies) p.Validate();
        if (request.TransfersCheckedAt > clock.GetUtcNow().AddMinutes(5))
            throw new InvalidOperationException("A conferência das transferências não pode estar no futuro.");
        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        // Same form token serializes retries, including simultaneous submissions.
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({request.Id.ToString()}, 0))");
        if (await db.Set<PurchaseRequest>().AnyAsync(r => r.Id == request.Id)) return;
        var entity = new PurchaseRequest { Id = request.Id, Description = request.Description.Trim(), Owner = request.Owner.Trim(),
            Reference = request.Reference, Notes = request.Notes.Trim(), Created = clock.GetUtcNow(),
            TransfersCheckedAt = request.TransfersCheckedAt, TransfersCheckedBy = request.TransfersCheckedBy?.Trim(),
            Stages = policies.Select((p,i) => new PurchaseStage { Section = Sections.Current[i], Policy = JsonSerializer.Serialize(p) }).ToList() };
        db.Add(entity);
        var products = await (from i in db.Items.AsNoTracking() where i.IsActive
                        join c in db.Set<PurchaseProduct>() on i.Id equals c.ItemId into configs
                        from c in configs.DefaultIfEmpty()
                        select new { i.Id, i.Code, i.Name, i.Unit, i.ItemType, c.Section, c.Pack, Minimum = (decimal?)c.Minimum }).ToListAsync();
        // Filhos de uma família não viram linha: o mestre já soma consumo e saldo deles (ProductFamilies).
        var families = await Fiora.Services.Intelligence.ProductFamilies.LoadAsync(db, default);
        // Todo produto entra no pedido, menos os marcados como "Pedido pelo setor" num estoque incluído (17/12/2026).
        var orders = await StockLinks.SectorOrdersAsync(db, default);
        foreach (var i in products.Where(p => !families.IsChild(p.Id)))
        {
            var (section, sectors) = Destination(i.Id, i.Section, i.ItemType, families, orders);
            db.Add(new PurchaseLine { RequestId = entity.Id, ItemId = i.Id, Code = i.Code, Name = i.Name, Unit = i.Unit,
                Section = section, Sectors = sectors,
                Evidence = JsonSerializer.Serialize(new BuyerEvidence { Pack = i.Pack, Minimum = i.Minimum ?? 0 }) });
        }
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
    /// Leva o produto a uma etapa deste pedido, vindo de outra etapa ou de "Sem etapa". A escolha fica gravada no produto
    /// e vale para os próximos pedidos. Quem pede pelo setor se decide só em Configurações → Estoques (17/12/2026).
    /// </summary>
    public Task ClassifyAsync(Guid id, int version, int item, int section) => Change(id, version, async (db, r) =>
    {
        var line = await db.Set<PurchaseLine>().SingleAsync(l => l.RequestId == id && l.ItemId == item);
        if (Sections.IsSectorOrder(line.Section))
            throw new InvalidOperationException("O setor pede este produto. Para trazê-lo ao pedido, desmarque Pedido pelo setor em Configurações → Estoques.");
        var stage = r.Stages.SingleOrDefault(s => s.Section == section)
            ?? throw new InvalidOperationException("Etapa inexistente neste pedido.");
        if (line.Section == section) throw new InvalidOperationException("O produto já está nessa etapa.");
        await Leave(db, r, line);
        var config = await Product(db, item);
        config.Section = line.Section = section;
        await Enter(db, r, [line]);
    });

    /// <summary>
    /// Aplica ao pedido em revisão a configuração atual dos estoques: produtos marcados saem da etapa (cálculo e conferência
    /// descartados) e vão para Pedidos dos setores; os desmarcados voltam à etapa e são calculados, se a etapa já foi gerada.
    /// </summary>
    public Task ApplyConfigurationAsync(Guid id, int version) => Change(id, version, async (db, r) =>
    {
        var lines = await db.Set<PurchaseLine>().Where(l => l.RequestId == id).ToListAsync();
        var changes = await ChangesAsync(db, lines);
        if (changes.Count == 0) throw new InvalidOperationException("O pedido já segue a configuração dos estoques.");
        var byId = lines.ToDictionary(l => l.ItemId);
        var back = new List<PurchaseLine>();
        foreach (var change in changes)
        {
            var line = byId[change.ItemId];
            await Leave(db, r, line);
            line.Section = change.To;
            line.Sectors = change.To == Sections.ByStock ? string.Join(",", change.Stocks) : null;
            if (change.To >= 0) back.Add(line);
        }
        await Enter(db, r, back);
    });

    /// <summary>Tira a linha da etapa atual: a etapa volta a ficar aberta e o cálculo e a memória da linha são descartados.</summary>
    private static async Task Leave(AppDbContext db, PurchaseRequest r, PurchaseLine line)
    {
        if (r.Stages.SingleOrDefault(s => s.Section == line.Section) is not { } previous) return;
        previous.Complete = false;
        await db.Set<PurchaseMemory>().Where(m => m.RequestId == line.RequestId && m.ItemId == line.ItemId).ExecuteDeleteAsync();
        ClearCalculation(line);
    }

    /// <summary>Coloca as linhas nas etapas: cada etapa volta a ficar aberta e, se já foi gerada, calcula só essas linhas.</summary>
    private async Task Enter(AppDbContext db, PurchaseRequest r, IReadOnlyCollection<PurchaseLine> lines)
    {
        await db.SaveChangesAsync();
        foreach (var group in lines.GroupBy(l => l.Section))
        {
            if (r.Stages.SingleOrDefault(s => s.Section == group.Key) is not { } stage) continue;
            stage.Complete = false;
            if (stage.Generated.HasValue) await Generate(db, r, stage, Read<Coverage>(stage.Policy), group.Select(l => l.ItemId).ToArray());
        }
    }

    /// <summary>Destino do produto pela configuração: −5 com os estoques, quando algum estoque incluído o marca; senão, a etapa.</summary>
    private static (int Section, string? Sectors) Destination(int item, int? saved, ItemType type,
        Fiora.Services.Intelligence.ProductFamilies families, IReadOnlyDictionary<int, SectorStock[]> orders)
    {
        var stocks = families.MembersOf(item).SelectMany(m => orders.GetValueOrDefault(m) ?? []).Select(o => o.Code).Distinct()
            .OrderBy(c => c.Length).ThenBy(c => c, StringComparer.Ordinal).ToArray();
        return stocks.Length > 0 ? (Sections.ByStock, string.Join(",", stocks)) : (Sections.Resolve(saved, type), null);
    }

    /// <summary>
    /// Diferenças entre as linhas e a configuração atual. Produto em etapa ou sem etapa que passou a ser do setor; linha de
    /// setor (antiga ou pela configuração) que deixou de ser, ou cujos estoques mudaram. A troca de etapa continua manual.
    /// </summary>
    private static async Task<List<ConfigChange>> ChangesAsync(AppDbContext db, IReadOnlyList<PurchaseLine> lines)
    {
        var ids = lines.Select(l => l.ItemId).ToArray();
        var families = await Fiora.Services.Intelligence.ProductFamilies.LoadAsync(db, default);
        var orders = await StockLinks.SectorOrdersAsync(db, default, families.Expand(ids));
        var products = await (from i in db.Items.AsNoTracking() where ids.Contains(i.Id)
                              join c in db.Set<PurchaseProduct>() on i.Id equals c.ItemId into configs
                              from c in configs.DefaultIfEmpty()
                              select new { i.Id, i.ItemType, c.Section }).ToDictionaryAsync(p => p.Id);
        var changes = new List<ConfigChange>();
        foreach (var line in lines)
        {
            if (!products.TryGetValue(line.ItemId, out var product)) continue;
            var (to, sectors) = Destination(line.ItemId, product.Section, product.ItemType, families, orders);
            var sector = Sections.IsSectorOrder(line.Section);
            if (to == Sections.ByStock ? line.Section != to || line.Sectors != sectors : sector)
                changes.Add(new(line.ItemId, line.Code, line.Name, line.Section, to, sectors?.Split(',') ?? []));
        }
        return changes;
    }

    /// <summary>Papéis dos estoques no pedido, com os padrões para os que não foram configurados.</summary>
    internal static async Task<PurchaseScope> ScopeAsync(AppDbContext db) =>
        new(await db.Locations.AsNoTracking().ToDictionaryAsync(l => l.Code, l => l.PurchaseRole));

    private static PurchaseStage StageOf(PurchaseRequest request, PurchaseLine line) =>
        request.Stages.SingleOrDefault(s => s.Section == line.Section)
        ?? throw new InvalidOperationException("O produto não está em uma etapa deste pedido.");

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
        if (!stage.Generated.HasValue) throw new InvalidOperationException("Gere a etapa antes de revisar.");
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
                throw new InvalidOperationException("Recalcule o pedido para aplicar a projeção de 30 dias em todas as categorias.");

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
                request.Complete = true;
            }
        });

    public Task FinishAsync(Guid id, int version, int section) => Change(id, version, async (db, r) =>
    {
        var stage = r.Stages.Single(s => s.Section == section);
        if (!stage.Generated.HasValue) throw new InvalidOperationException("Gere a etapa antes de concluir.");
        var lines = await db.Set<PurchaseLine>().Where(l => l.RequestId == id && l.Section == section).ToListAsync();
        if (lines.Any(l => l.Recheck || (l.Reason == null && (l.Limited || l.Shortage.HasValue || l.Suggested == null))))
            throw new InvalidOperationException("Confira as pendências e registre uma decisão ou exclusão justificada.");
        stage.Complete = true;
        if (r.Stages.All(s => s.Complete))
        {
            if (await db.Set<PurchaseLine>().AnyAsync(l => l.RequestId == id && l.Section == Sections.Unclassified))
                throw new InvalidOperationException("Classifique os produtos pendentes antes de finalizar o pedido.");
            r.Complete = true;
        }
    });

    /// <summary>Linhas que pedem revisão: necessidade positiva, pendência de cálculo, risco de ruptura ou decisão registrada.</summary>
    public static bool Reviewable(PurchaseLine line) =>
        line.Section >= 0 && (line.Suggested != 0 || line.Shortage.HasValue || line.Reason != null || line.Approved > 0);

    private static T Read<T>(string json) => JsonSerializer.Deserialize<T>(json)!;
}
