using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Models.Analytics;

namespace Fiora.Services.Intelligence;

/// <summary>
/// Ponto único de resolução de família: mapeia cada produto ao seu mestre pelos vínculos confirmados. Produto sem
/// vínculo é mestre de si mesmo. Os serviços de consumo, cobertura, ABC/XYZ, ruptura, giro, transferência e compras
/// carregam este mapa e agregam estoque e consumo pelo mestre antes de calcular médias, classes e sugestões.
/// Lote, validade, local, conferência, espelho e entrada continuam no filho.
/// </summary>
public sealed class ProductFamilies
{
    public static readonly ProductFamilies None = new([]);

    private sealed record Link(int Child, int Master, string ChildCode, string MasterCode);
    private readonly Dictionary<int, int> masterById;
    private readonly Dictionary<string, string> masterByCode;
    private readonly ILookup<int, int> childrenById;
    private readonly ILookup<string, string> childrenByCode;

    private ProductFamilies(IReadOnlyCollection<Link> links)
    {
        masterById = links.ToDictionary(l => l.Child, l => l.Master);
        masterByCode = links.ToDictionary(l => l.ChildCode, l => l.MasterCode, StringComparer.Ordinal);
        childrenById = links.OrderBy(l => l.ChildCode, StringComparer.Ordinal).ToLookup(l => l.Master, l => l.Child);
        childrenByCode = links.OrderBy(l => l.ChildCode, StringComparer.Ordinal).ToLookup(l => l.MasterCode, l => l.ChildCode, StringComparer.Ordinal);
    }

    /// <summary>Monta o mapa a partir de pares (filho, mestre) já confirmados; usado pelos testes e pelos cálculos em memória.</summary>
    public static ProductFamilies From(IEnumerable<(int Child, int Master, string ChildCode, string MasterCode)> links) =>
        new(links.Select(l => new Link(l.Child, l.Master, l.ChildCode, l.MasterCode)).ToList());

    public static async Task<ProductFamilies> LoadAsync(AppDbContext db, CancellationToken token)
    {
        var links = await (from l in db.ItemFamilyLinks.AsNoTracking()
                           where l.Status == FamilyLinkStatus.Confirmed
                           join child in db.Items on l.ItemId equals child.Id
                           join master in db.Items on l.MasterItemId equals master.Id
                           select new Link(l.ItemId, l.MasterItemId, child.Code, master.Code)).ToListAsync(token);
        return links.Count == 0 ? None : new(links);
    }

    /// <summary>Todos os filhos de família, inclusive de mestre fora do acesso: eles não recebem outra sugestão.</summary>
    public static async Task<HashSet<int>> ChildrenAsync(AppDbContext db, CancellationToken token) =>
        (await db.ItemFamilyLinks.IgnoreQueryFilters().Where(l => l.Status == FamilyLinkStatus.Confirmed).Select(l => l.ItemId).ToListAsync(token)).ToHashSet();

    public bool IsEmpty => masterById.Count == 0;
    public int MasterOf(int itemId) => masterById.TryGetValue(itemId, out var master) ? master : itemId;
    public string MasterOf(string code) => masterByCode.TryGetValue(code, out var master) ? master : code;
    public bool IsChild(int itemId) => masterById.ContainsKey(itemId);
    public bool IsChild(string code) => masterByCode.ContainsKey(code);
    public bool HasChildren(int itemId) => childrenById.Contains(itemId);
    public IEnumerable<int> ChildrenOf(int masterId) => childrenById[masterId];
    public IEnumerable<string> ChildrenOf(string masterCode) => childrenByCode[masterCode];
    /// <summary>O mestre e seus filhos; para um produto sem família, só ele.</summary>
    public IReadOnlyList<int> MembersOf(int itemId)
    {
        var master = MasterOf(itemId);
        return [master, .. childrenById[master]];
    }
    public IReadOnlyList<string> MembersOf(string code)
    {
        var master = MasterOf(code);
        return [master, .. childrenByCode[master]];
    }
    /// <summary>
    /// Parte do saldo da família está em estoque fora do acesso. O consumo é do hospital inteiro, então cobertura, ruptura e
    /// sugestões ficam indisponíveis.
    /// </summary>
    public bool Partial(AccessScope scope, int itemId) => scope.Shared.Count > 0 && MembersOf(itemId).Any(scope.Shared.Contains);
    /// <summary>Todos os membros das famílias dos produtos informados, para consultar o banco de uma vez.</summary>
    public int[] Expand(IEnumerable<int> itemIds) => itemIds.SelectMany(MembersOf).Distinct().ToArray();
    public string[] Expand(IEnumerable<string> codes) => codes.SelectMany(MembersOf).Distinct().ToArray();
}

public sealed record FamilyMember(int ItemId, string Code, string Name, string Unit, bool Active);
public sealed record FamilySuggestion(FamilyMember Item, FamilyMember Master, bool High, string Evidence);
public sealed record ProductFamily(FamilyMember Master, IReadOnlyList<FamilyMember> Children, DateTimeOffset LastDecision, string LastDecidedBy);
public sealed record FamilyOverview(int Masters, int Linked, IReadOnlyList<FamilySuggestion> Suggestions, IReadOnlyList<ProductFamily> Families);
public sealed record FamilyLinkInput(int ItemId, int MasterItemId);

/// <summary>Lista sugestões e famílias, confirma, recusa, desfaz e vincula manualmente (Fase 1 da tarefa noturna).</summary>
public sealed class ProductFamilyService(IDbContextFactory<AppDbContext> factory, TimeProvider clock)
{
    public async Task<FamilyOverview> ReadAsync(CancellationToken token)
    {
        await using var db = await factory.CreateDbContextAsync(token);
        var items = await db.Items.AsNoTracking().Select(i => new FamilyMember(i.Id, i.Code, i.Name, i.Unit, i.IsActive)).ToListAsync(token);
        var decisions = await db.ItemFamilyLinks.AsNoTracking().ToListAsync(token);
        var byId = items.ToDictionary(i => i.ItemId);
        var confirmed = decisions.Where(d => d.Status == FamilyLinkStatus.Confirmed).ToList();
        var children = await ProductFamilies.ChildrenAsync(db, token);
        var decided = decisions.Select(d => (d.ItemId, d.MasterItemId)).ToHashSet();
        // Só produtos ativos recebem sugestão: os inativos saíram do espelho e não pesam nos cálculos atuais.
        var candidates = items.Where(i => i.Active).Select(i => new FamilyCandidate(i.ItemId, i.Code, i.Name, i.Unit)).ToList();
        var suggestions = FamilyMatching.Suggest(candidates, decided, children)
            .Select(m => new FamilySuggestion(byId[m.ItemId], byId[m.MasterItemId], m.High, m.Evidence))
            .OrderByDescending(s => s.High).ThenBy(s => s.Master.Name, StringComparer.Ordinal).ThenBy(s => s.Item.Name, StringComparer.Ordinal)
            .ToList();
        var families = confirmed.GroupBy(d => d.MasterItemId).Select(g => new ProductFamily(byId[g.Key],
                g.Select(d => byId[d.ItemId]).OrderBy(c => c.Name, StringComparer.Ordinal).ToList(),
                g.Max(d => d.DecidedAt), g.OrderByDescending(d => d.DecidedAt).First().DecidedBy))
            .OrderBy(f => f.Master.Name, StringComparer.Ordinal).ToList();
        return new(items.Count(i => i.Active && FamilyMatching.IsMaster(i.Name)), confirmed.Count, suggestions, families);
    }

    /// <summary>
    /// Confirma o par (sugerido ou manual). Recusa unidade incompatível, cadeia (mestre que é filho ou filho que é mestre)
    /// e filho já vinculado a outro mestre. Retorna a mensagem do problema ou nulo.
    /// </summary>
    public async Task<string?> ConfirmAsync(FamilyLinkInput input, string by, CancellationToken token)
    {
        if (input.ItemId == input.MasterItemId) return "Um produto não pode ser mestre de si mesmo.";
        await using var db = await factory.CreateDbContextAsync(token);
        await using var tx = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(token) : null;
        if (db.Database.IsRelational())
            await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(1380997445)", token);
        var pair = await db.Items.AsNoTracking().Where(i => i.Id == input.ItemId || i.Id == input.MasterItemId)
            .Select(i => new { i.Id, i.Name, i.Unit }).ToListAsync(token);
        var child = pair.SingleOrDefault(i => i.Id == input.ItemId);
        var master = pair.SingleOrDefault(i => i.Id == input.MasterItemId);
        if (child is null || master is null) return "Produto não encontrado.";
        if (!FamilyMatching.SameUnit(child.Unit, master.Unit))
            return $"Unidades diferentes ({child.Unit} e {master.Unit}): somar estoque e consumo misturaria quantidades.";
        // Sem o filtro: um vínculo com produto fora do acesso também impede este.
        var links = await db.ItemFamilyLinks.IgnoreQueryFilters().Where(l => l.ItemId == input.ItemId || l.ItemId == input.MasterItemId
            || l.MasterItemId == input.ItemId || l.MasterItemId == input.MasterItemId).ToListAsync(token);
        bool Confirmed(ItemFamilyLink l) => l.Status == FamilyLinkStatus.Confirmed;
        if (links.Any(l => Confirmed(l) && l.ItemId == input.MasterItemId)) return "O mestre escolhido já é filho de outra família.";
        if (links.Any(l => Confirmed(l) && l.MasterItemId == input.ItemId)) return "O produto já é mestre de uma família e não pode virar filho.";
        if (links.Any(l => Confirmed(l) && l.ItemId == input.ItemId && l.MasterItemId != input.MasterItemId))
            return "O produto já está em outra família. Desfaça o vínculo atual antes.";
        var link = links.SingleOrDefault(l => l.ItemId == input.ItemId && l.MasterItemId == input.MasterItemId);
        var suggested = FamilyMatching.Score(new(master.Id, "", master.Name, master.Unit), new(child.Id, "", child.Name, child.Unit)) != null;
        if (link is null) db.ItemFamilyLinks.Add(link = new() { ItemId = input.ItemId, MasterItemId = input.MasterItemId });
        link.Status = FamilyLinkStatus.Confirmed;
        link.Suggested = suggested;
        link.DecidedBy = by;
        link.DecidedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(token);
        if (tx != null) await tx.CommitAsync(token);
        return null;
    }

    /// <summary>Recusa a sugestão ou desfaz o vínculo confirmado. O par não volta a ser sugerido.</summary>
    public async Task<bool> RejectAsync(FamilyLinkInput input, string by, CancellationToken token)
    {
        if (input.ItemId == input.MasterItemId) return false;
        await using var db = await factory.CreateDbContextAsync(token);
        if (!await db.Items.AnyAsync(i => i.Id == input.ItemId, token) || !await db.Items.AnyAsync(i => i.Id == input.MasterItemId, token))
            return false;
        var link = await db.ItemFamilyLinks.SingleOrDefaultAsync(l => l.ItemId == input.ItemId && l.MasterItemId == input.MasterItemId, token);
        if (link is null) db.ItemFamilyLinks.Add(link = new() { ItemId = input.ItemId, MasterItemId = input.MasterItemId, Suggested = true });
        link.Status = FamilyLinkStatus.Rejected;
        link.DecidedBy = by;
        link.DecidedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(token);
        return true;
    }
}
