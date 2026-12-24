using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Models.Analytics;
using Fiora.Services.Implementatios;
using Fiora.Services.Import;

namespace Fiora.Services.Replenishment;

/// <param name="Warehouse">Verdadeiro quando quem abastece é o Almoxarifado; falso, a CAF.</param>
/// <param name="System">Usado pelas sugestões do Fiora: só o nome pode mudar.</param>
/// <param name="Products">Produtos com este tipo em vigor, gravado ou sugerido.</param>
public sealed record CatalogTypeRow(int Id, string Name, bool Warehouse, bool Active, bool System, int Products);
/// <param name="System">Usada pelas sugestões do Fiora: não pode ser desativada nem excluída.</param>
/// <param name="Products">Produtos com esta espécie em vigor, gravada ou sugerida.</param>
public sealed record CatalogSpeciesRow(int Id, string Name, int? GroupId, bool InReplenishment, bool Active, bool System, int Products);
public sealed record CatalogGroupRow(int Id, string Name);
/// <summary>Quantos produtos há no catálogo, quantos têm sugestão a confirmar, quantos estão sem tipo e quantos têm alerta.</summary>
public sealed record CatalogCounts(int Products, int Review, int NoType, int Alerts);
/// <summary>Tipos, espécies e grupos em ordem de tela, com o uso de cada um.</summary>
/// <param name="Editable">Pode editar os produtos que vê.</param>
/// <param name="TermsEditable">Pode editar tipos, espécies e grupos, que valem para todos os setores.</param>
/// <param name="CriticalityEditable">Pode definir a criticidade.</param>
/// <param name="TypeRequired">Sem tipo gravado, só administradores veem o produto: quem não é não pode apagá-lo.</param>
public sealed record CatalogTerms(CatalogTypeRow[] Types, CatalogSpeciesRow[] Species, CatalogGroupRow[] Groups, CatalogCounts Counts,
    bool Editable, bool TermsEditable, bool CriticalityEditable, bool TypeRequired);

/// <summary>Trecho da lista filtrada.</summary>
/// <param name="Total">Quantos produtos atendem aos filtros.</param>
/// <param name="Codes">Códigos de todos eles, na ordem da lista: o painel usa para ir ao anterior e ao próximo.</param>
/// <param name="ItemIds">Os mesmos produtos, para agir de uma vez exatamente no que foi contado.</param>
public sealed record CatalogPage(CatalogProduct[] Products, int Total, string[] Codes, int[] ItemIds);

/// <summary>Produto aberto no painel.</summary>
/// <param name="Settings">Estoques, mínimo e unidade, com as versões que a gravação confere.</param>
/// <param name="Suggested">O que o Fiora sugere sem nada gravado.</param>
/// <param name="ClassifiedAt">Quando a classificação foi gravada; volta na gravação para não passar por cima de outra pessoa.</param>
/// <param name="MasterCode">Mestre da família, onde a criticidade é definida. Vazio para quem não está em família.</param>
public sealed record CatalogProductDetail(CatalogProduct Product, decimal Balance, decimal? StockValue, ExportSettings Settings,
    List<string> Issues, bool DirectTo997, CatalogSuggestion Suggested, DateTimeOffset? ClassifiedAt, string? ClassifiedBy,
    int CriticalityVersion, string? MasterCode, string? MasterName);
public sealed record CatalogSuggestion(int? TypeId, int[] Species, TypeBasis Basis);

/// <summary>Tudo o que o painel do produto grava, de uma vez: ou entra inteiro ou nada muda.</summary>
/// <param name="TypeId">Vazio apaga a classificação gravada e volta à sugestão.</param>
/// <param name="Criticality">Só vem quando a criticidade mudou.</param>
public sealed record CatalogProductInput(ExportSettings Settings, int? TypeId, int[]? Species, RestockMode Restock,
    DateTimeOffset? ClassifiedAt, UpdateItemCriticalityDto? Criticality = null);

public sealed record TypeInput(string? Name, bool Warehouse, bool Active = true);
public sealed record SpeciesInput(string? Name, int? GroupId, bool InReplenishment = true, bool Active = true);
public sealed record GroupInput(string? Name);
public sealed record GroupOrderInput(int[]? Ids);

public sealed record BulkInput(int[]? ItemIds, BulkAction Action, int? TypeId = null, int[]? Species = null, RestockMode? Restock = null);
/// <summary>Como o produto estava antes da mudança em lote. Tipo vazio: não havia classificação gravada.</summary>
public sealed record BulkBefore(int ItemId, int? TypeId, int[] Species, RestockMode? Restock);
/// <summary>O necessário para desfazer: quando foi gravado, a reposição que entrou e como cada produto estava.</summary>
public sealed record BulkUndo(DateTimeOffset At, RestockMode? Restock, BulkBefore[]? Products);
/// <summary>Efeito da mudança em lote, antes ou depois de gravar.</summary>
/// <param name="Changed">Produtos que mudam.</param>
/// <param name="Same">Produtos que já estão assim.</param>
/// <param name="NoType">Produtos que ficam de fora por não ter tipo, gravado nem sugerido.</param>
/// <param name="Confirmed">Dos que mudam, quantos ainda não tinham tipo gravado e passam a ter o sugerido.</param>
/// <param name="Undo">Vazio na prévia.</param>
public sealed record BulkResult(int Changed, int Same, int NoType, int Confirmed, BulkUndo? Undo = null);
/// <summary>Produtos que voltaram ao que eram e os que ficaram, porque alguém mexeu neles depois.</summary>
public sealed record BulkUndone(int Restored, int Kept);

/// <summary>Recusa com o código HTTP e o texto que a tela mostra.</summary>
public sealed class CatalogRefused(int status, string message) : Exception(message)
{
    public int Status { get; } = status;
}

/// <summary>Catálogo de Configurações: tipos, espécies, grupos e a classificação dos produtos. Ver docs/reposicao.md.</summary>
public sealed class ProductCatalogService(IDbContextFactory<AppDbContext> factory, StockProductSettings settings, TimeProvider clock)
{
    private const string Changed = "O produto foi alterado em outra sessão. Recarregue os dados.";
    /// <summary>Mais que o catálogo inteiro de hoje; acima disso, o pedido não veio da tela.</summary>
    public const int MaximumBulk = 20_000;

    public async Task<CatalogTerms> TermsAsync(bool editable, bool terms, bool criticality, CancellationToken token)
    {
        await using var db = await factory.CreateDbContextAsync(token);
        var products = await ProductsAsync(db, await settings.ConfiguredAsync(token), token);
        var types = await db.Set<CatalogType>().AsNoTracking().OrderBy(t => t.Id).ToListAsync(token);
        var species = await db.Set<CatalogSpecies>().AsNoTracking().OrderBy(s => s.Name).ThenBy(s => s.Id).ToListAsync(token);
        var groups = await db.Set<CatalogSpeciesGroup>().AsNoTracking().OrderBy(g => g.Order).ThenBy(g => g.Id)
            .Select(g => new CatalogGroupRow(g.Id, g.Name)).ToArrayAsync(token);
        var byType = products.Where(p => p.TypeId != null).GroupBy(p => p.TypeId!.Value).ToDictionary(g => g.Key, g => g.Count());
        var bySpecies = products.SelectMany(p => p.Species).GroupBy(id => id).ToDictionary(g => g.Key, g => g.Count());
        return new(
            types.Select(t => new CatalogTypeRow(t.Id, t.Name, t.Kind == ProductKind.Material, t.Active, CatalogType.IsSystem(t.Id),
                byType.GetValueOrDefault(t.Id))).ToArray(),
            species.Select(s => new CatalogSpeciesRow(s.Id, s.Name, s.GroupId, s.InReplenishment, s.Active, CatalogSpecies.IsSystem(s.Id),
                bySpecies.GetValueOrDefault(s.Id))).ToArray(),
            groups, new(products.Length, products.Count(p => p.Review), products.Count(p => p.Active && p.TypeId == null), products.Count(p => p.Alerts > 0)),
            editable, terms, criticality, !db.Access.All);
    }

    public async Task<CatalogPage> PageAsync(CatalogFilter filter, int limit, CancellationToken token)
    {
        await using var db = await factory.CreateDbContextAsync(token);
        var groups = await db.Set<CatalogSpecies>().AsNoTracking().ToDictionaryAsync(s => s.Id, s => s.GroupId, token);
        var rows = filter.Apply(await ProductsAsync(db, await settings.ConfiguredAsync(token), token), groups);
        return new(rows.Take(limit).ToArray(), rows.Length, rows.Select(p => p.Code).ToArray(), rows.Select(p => p.ItemId).ToArray());
    }

    /// <summary>Produto pelo código exato, com zeros à esquerda.</summary>
    public async Task<CatalogProductDetail?> ProductAsync(string code, CancellationToken token)
    {
        if ((await settings.ConfiguredAsync(token)).SingleOrDefault(p => p.Code == code) is not { } configured) return null;
        await using var db = await factory.CreateDbContextAsync(token);
        var product = (await ProductsAsync(db, [configured], token)).Single();
        var item = await db.Items.AsNoTracking().SingleAsync(i => i.Id == configured.Id, token);
        var families = await ProductTypeService.FamiliesAsync(db, [item.Id], token);
        var suggestion = ProductTypeRules.Resolve(null, item.Name, item.ItemType, families.GetValueOrDefault(item.Id), false, new HashSet<int>());
        var saved = await db.ItemClassifications.AsNoTracking().SingleOrDefaultAsync(c => c.ItemId == item.Id, token);
        var master = await (from l in db.ItemFamilyLinks
                            where l.ItemId == item.Id && l.Status == FamilyLinkStatus.Confirmed
                            join m in db.Items on l.MasterItemId equals m.Id
                            select new { m.Code, m.Name }).FirstOrDefaultAsync(token);
        var version = await db.ItemCriticalityChanges.Where(c => c.ItemId == item.Id).MaxAsync(c => (int?)c.Version, token) ?? 0;
        return new(product, configured.Balance, configured.StockValue, configured.Settings, configured.Issues,
            configured.Settings.DirectTo997 == true, new(suggestion.TypeId, suggestion.Species, suggestion.Basis),
            saved?.UpdatedAt, saved?.UpdatedBy, version, master?.Code, master?.Name);
    }

    /// <summary>Grava estoques, mínimo, unidade, tipo, espécies, reposição e criticidade numa transação só.</summary>
    /// <param name="userId">Autor da criticidade, que guarda histórico por pessoa.</param>
    public async Task SaveAsync(int itemId, CatalogProductInput input, string actor, string? userId, CancellationToken token)
    {
        if (input.Settings.Validate() is string error) throw new CatalogRefused(400, error);
        if (!Enum.IsDefined(input.Restock)) throw new CatalogRefused(400, "Forma de reposição inválida.");
        var species = (input.Species ?? []).Distinct().ToArray();
        if (input.TypeId == null && species.Length > 0) throw new CatalogRefused(400, "Escolha o tipo antes de marcar espécies.");
        await using var db = await factory.CreateDbContextAsync(token);
        await using var tx = await db.Database.BeginTransactionAsync(token);
        await LockAsync(db, token);
        switch (await StockProductSettings.ApplyAsync(db, itemId, input.Settings, token))
        {
            case 204: break;
            case 404: throw new CatalogRefused(404, "Este produto não está mais no catálogo.");
            case 409: throw new CatalogRefused(409, Changed);
            case 422: throw new CatalogRefused(422, "Este produto possui uma conversão de embalagem em mL. Use a unidade mL na correção.");
            default: throw new CatalogRefused(400, "Selecione um estoque ativo.");
        }

        var saved = await db.ItemClassifications.Include(c => c.SpeciesLinks).SingleOrDefaultAsync(c => c.ItemId == itemId, token);
        if (saved?.UpdatedAt != input.ClassifiedAt) throw new CatalogRefused(409, Changed);
        if (input.TypeId is not int typeId)
        {
            if (!db.Access.All)
                throw new CatalogRefused(400, "Escolha o tipo do produto. Sem tipo gravado, só administradores o veem.");
            if (saved != null) db.ItemClassifications.Remove(saved);
        }
        else if (saved == null || saved.TypeId != typeId || !saved.SpeciesLinks.Select(l => l.SpeciesId).ToHashSet().SetEquals(species))
        {
            var type = await TypeAsync(db, typeId, saved?.TypeId, token);
            await CheckSpeciesAsync(db, species, saved?.SpeciesLinks.Select(l => l.SpeciesId).ToArray() ?? [], token);
            saved ??= db.ItemClassifications.Add(new ItemClassification { ItemId = itemId }).Entity;
            Write(saved, type, species, actor, Now());
        }

        var catalog = await db.Set<ItemCatalogSettings>().SingleOrDefaultAsync(s => s.ItemId == itemId, token);
        SetRestock(db, catalog, itemId, input.Restock);
        await db.SaveChangesAsync(token);
        if (input.Criticality is { } change)
        {
            try { await XyzCriticalityService.ApplyAsync(db, itemId, change, userId, clock, token); }
            catch (UnauthorizedAccessException ex) { throw new CatalogRefused(403, ex.Message); }
            catch (ArgumentException ex) { throw new CatalogRefused(400, ex.Message); }
            catch (KeyNotFoundException ex) { throw new CatalogRefused(404, ex.Message); }
            catch (DbUpdateConcurrencyException) { throw new CatalogRefused(409, "A criticidade foi alterada por outro profissional. Recarregue os dados."); }
        }
        await tx.CommitAsync(token);
    }

    /// <summary>Calcula o efeito da mudança nos produtos informados e, com <paramref name="apply"/>, grava.</summary>
    public async Task<BulkResult> BulkAsync(BulkInput input, bool apply, string actor, CancellationToken token)
    {
        var ids = (input.ItemIds ?? []).Distinct().ToArray();
        if (ids.Length is 0 or > MaximumBulk) throw new CatalogRefused(400, "Escolha de 1 a 20.000 produtos.");
        var species = (input.Species ?? []).Distinct().ToArray();
        await using var db = await factory.CreateDbContextAsync(token);
        await using var tx = await db.Database.BeginTransactionAsync(token);
        if (apply) await LockAsync(db, token);
        var now = Now();
        if (input.Action == BulkAction.SetRestock)
        {
            if (input.Restock is not RestockMode mode || !Enum.IsDefined(mode)) throw new CatalogRefused(400, "Escolha a forma de reposição.");
            var known = await db.Items.Where(i => ids.Contains(i.Id)).Select(i => i.Id).ToListAsync(token);
            var catalogs = await db.Set<ItemCatalogSettings>().Where(s => ids.Contains(s.ItemId)).ToDictionaryAsync(s => s.ItemId, token);
            var before = new List<BulkBefore>();
            foreach (var id in known)
            {
                var catalog = catalogs.GetValueOrDefault(id);
                var current = catalog?.Restock ?? RestockMode.Automatic;
                if (current == mode) continue;
                before.Add(new(id, null, [], current));
                if (apply) SetRestock(db, catalog, id, mode);
            }
            if (apply) await SaveAndCommitAsync();
            return new(before.Count, known.Count - before.Count, 0, 0, apply ? new(now, mode, [.. before]) : null);
        }

        CatalogType? type = null;
        if (input.Action == BulkAction.SetType) type = await TypeAsync(db, input.TypeId ?? 0, null, token);
        if (input.Action is BulkAction.AddSpecies or BulkAction.RemoveSpecies)
        {
            if (species.Length == 0) throw new CatalogRefused(400, "Escolha ao menos uma espécie.");
            // Retirar uma espécie desativada é o caminho para excluí-la.
            await CheckSpeciesAsync(db, species, input.Action == BulkAction.RemoveSpecies ? species : [], token);
        }
        var types = await db.Set<CatalogType>().AsNoTracking().ToDictionaryAsync(t => t.Id, token);
        var saved = await db.ItemClassifications.Include(c => c.SpeciesLinks).Where(c => ids.Contains(c.ItemId)).ToDictionaryAsync(c => c.ItemId, token);
        var effective = await ProductTypeService.ResolveAsync(db, ids, token);
        var result = new BulkResult(0, 0, 0, 0);
        var undo = new List<BulkBefore>();
        foreach (var (id, resolved) in effective)
        {
            var row = saved.GetValueOrDefault(id);
            var (effect, typeId, next) = BulkRules.Apply(new(resolved.TypeId, resolved.Species, row != null), input.Action, type?.Id, species);
            if (effect == BulkEffect.Same) { result = result with { Same = result.Same + 1 }; continue; }
            if (effect == BulkEffect.NoType) { result = result with { NoType = result.NoType + 1 }; continue; }
            result = result with { Changed = result.Changed + 1, Confirmed = result.Confirmed + (row == null ? 1 : 0) };
            if (!apply) continue;
            undo.Add(new(id, row == null ? null : resolved.TypeId, row == null ? [] : resolved.Species, null));
            row ??= db.ItemClassifications.Add(new ItemClassification { ItemId = id }).Entity;
            Write(row, types[typeId], next, actor, now);
        }
        if (!apply) return result;
        await SaveAndCommitAsync();
        return result with { Undo = new(now, null, [.. undo]) };

        async Task SaveAndCommitAsync()
        {
            await db.SaveChangesAsync(token);
            await tx.CommitAsync(token);
        }
    }

    /// <summary>Volta os produtos ao que eram antes do lote. Quem foi alterado depois fica como está.</summary>
    public async Task<BulkUndone> UndoAsync(BulkUndo input, string actor, CancellationToken token)
    {
        var products = input.Products ?? [];
        if (products.Length is 0 or > MaximumBulk || products.Any(p => p.Species == null) || products.DistinctBy(p => p.ItemId).Count() != products.Length)
            throw new CatalogRefused(400, "Não há o que desfazer.");
        await using var db = await factory.CreateDbContextAsync(token);
        await using var tx = await db.Database.BeginTransactionAsync(token);
        await LockAsync(db, token);
        var ids = products.Select(p => p.ItemId).ToArray();
        var restored = 0;
        if (input.Restock is RestockMode applied)
        {
            var catalogs = await db.Set<ItemCatalogSettings>().Where(s => ids.Contains(s.ItemId)).ToDictionaryAsync(s => s.ItemId, token);
            foreach (var before in products)
            {
                if (before.Restock is not RestockMode mode || !Enum.IsDefined(mode)) throw new CatalogRefused(400, "Forma de reposição inválida.");
                if (!catalogs.TryGetValue(before.ItemId, out var catalog) || catalog.Restock != applied) continue;
                SetRestock(db, catalog, before.ItemId, mode);
                restored++;
            }
        }
        else
        {
            var types = await db.Set<CatalogType>().AsNoTracking().ToDictionaryAsync(t => t.Id, token);
            var known = (await db.Set<CatalogSpecies>().Select(s => s.Id).ToListAsync(token)).ToHashSet();
            var saved = await db.ItemClassifications.Include(c => c.SpeciesLinks).Where(c => ids.Contains(c.ItemId)).ToDictionaryAsync(c => c.ItemId, token);
            var now = Now();
            foreach (var before in products)
            {
                if (!saved.TryGetValue(before.ItemId, out var row) || row.UpdatedAt != input.At) continue;
                if (before.TypeId is not int typeId)
                {
                    if (!db.Access.All) continue;
                    db.ItemClassifications.Remove(row);
                }
                // Tipo ou espécie excluídos no meio do caminho: o produto fica como está.
                else if (types.TryGetValue(typeId, out var type) && before.Species.All(known.Contains)) Write(row, type, before.Species, actor, now);
                else continue;
                restored++;
            }
        }
        await db.SaveChangesAsync(token);
        await tx.CommitAsync(token);
        return new(restored, products.Length - restored);
    }

    /// <summary>Cria (<paramref name="id"/> vazio) ou altera um tipo. Trocar quem abastece vale também para os produtos que já o têm.</summary>
    public Task<int> SaveTypeAsync(int? id, TypeInput input, string actor, CancellationToken token) => TermAsync(async db =>
    {
        var name = await NameAsync(db.Set<CatalogType>().Where(t => t.Id != id).Select(t => new Named(t.Name, t.Key)), input.Name, token);
        var type = id == null ? db.Add(new CatalogType()).Entity : await FindAsync<CatalogType>(db, id.Value, token);
        if (id is int known && CatalogType.IsSystem(known) && (!input.Active || input.Warehouse != (type.Kind == ProductKind.Material)))
            throw new CatalogRefused(400, "As sugestões do Fiora usam este tipo: só o nome pode mudar.");
        // Soro continua soro: ele também vem da CAF, só que em grupo próprio na Reposição.
        var kind = input.Warehouse ? ProductKind.Material : type.Kind == ProductKind.Solution ? ProductKind.Solution : ProductKind.Medication;
        if (id != null && kind != type.Kind)
            foreach (var row in await db.ItemClassifications.Include(c => c.SpeciesLinks).Where(c => c.TypeId == id).ToListAsync(token))
                row.Classify(type.Id, kind, row.SpeciesLinks.Select(l => l.SpeciesId).ToArray());
        (type.Name, type.Key, type.Kind, type.Active, type.UpdatedBy, type.UpdatedAt) = (name, TermName.Key(name), kind, input.Active, actor, Now());
        await db.SaveChangesAsync(token);
        return type.Id;
    }, token);

    public Task<int> SaveSpeciesAsync(int? id, SpeciesInput input, string actor, CancellationToken token) => TermAsync(async db =>
    {
        var name = await NameAsync(db.Set<CatalogSpecies>().Where(s => s.Id != id).Select(s => new Named(s.Name, s.Key)), input.Name, token);
        if (id is int known && CatalogSpecies.IsSystem(known) && !input.Active)
            throw new CatalogRefused(400, "As sugestões do Fiora usam esta espécie: ela não pode ser desativada.");
        if (input.GroupId is int group && !await db.Set<CatalogSpeciesGroup>().AnyAsync(g => g.Id == group, token))
            throw new CatalogRefused(400, "Este grupo não existe mais. Escolha outro.");
        var species = id == null ? db.Add(new CatalogSpecies()).Entity : await FindAsync<CatalogSpecies>(db, id.Value, token);
        (species.Name, species.Key, species.GroupId, species.InReplenishment, species.Active, species.UpdatedBy, species.UpdatedAt) =
            (name, TermName.Key(name), input.GroupId, input.InReplenishment, input.Active, actor, Now());
        await db.SaveChangesAsync(token);
        return species.Id;
    }, token);

    public Task<int> SaveGroupAsync(int? id, GroupInput input, string actor, CancellationToken token) => TermAsync(async db =>
    {
        var name = await NameAsync(db.Set<CatalogSpeciesGroup>().Where(g => g.Id != id).Select(g => new Named(g.Name, g.Key)), input.Name, token);
        var group = id == null ? db.Add(new CatalogSpeciesGroup { Order = (await db.Set<CatalogSpeciesGroup>().MaxAsync(g => (int?)g.Order, token) ?? 0) + 1 }).Entity
            : await FindAsync<CatalogSpeciesGroup>(db, id.Value, token);
        (group.Name, group.Key, group.UpdatedBy, group.UpdatedAt) = (name, TermName.Key(name), actor, Now());
        await db.SaveChangesAsync(token);
        return group.Id;
    }, token);

    /// <summary>Exclui um tipo sem uso. Os do sistema ficam: as sugestões apontam para eles.</summary>
    public Task<int> RemoveTypeAsync(int id, CancellationToken token) => TermAsync(async db =>
    {
        var type = await FindAsync<CatalogType>(db, id, token);
        if (CatalogType.IsSystem(id)) throw new CatalogRefused(400, "As sugestões do Fiora usam este tipo: ele não pode ser excluído.");
        if (await db.ItemClassifications.AnyAsync(c => c.TypeId == id, token))
            throw new CatalogRefused(409, "Há produtos com este tipo. Troque o tipo deles ou desative este.");
        db.Remove(type);
        return await db.SaveChangesAsync(token);
    }, token);

    /// <summary>Exclui uma espécie sem uso.</summary>
    public Task<int> RemoveSpeciesAsync(int id, CancellationToken token) => TermAsync(async db =>
    {
        var species = await FindAsync<CatalogSpecies>(db, id, token);
        if (CatalogSpecies.IsSystem(id)) throw new CatalogRefused(400, "As sugestões do Fiora usam esta espécie: ela não pode ser excluída.");
        if (await db.Set<ItemSpecies>().AnyAsync(l => l.SpeciesId == id, token))
            throw new CatalogRefused(409, "Há produtos com esta espécie. Retire-a deles ou desative esta.");
        db.Remove(species);
        return await db.SaveChangesAsync(token);
    }, token);

    /// <summary>Exclui um grupo vazio.</summary>
    public Task<int> RemoveGroupAsync(int id, CancellationToken token) => TermAsync(async db =>
    {
        var group = await FindAsync<CatalogSpeciesGroup>(db, id, token);
        if (await db.Set<CatalogSpecies>().AnyAsync(s => s.GroupId == id, token))
            throw new CatalogRefused(409, "Há espécies neste grupo. Mova-as antes de excluir.");
        db.Remove(group);
        return await db.SaveChangesAsync(token);
    }, token);

    /// <summary>Grava a ordem dos grupos, que precisa trazer todos eles.</summary>
    public Task<int> OrderGroupsAsync(int[] ids, string actor, CancellationToken token) => TermAsync(async db =>
    {
        var groups = await db.Set<CatalogSpeciesGroup>().ToDictionaryAsync(g => g.Id, token);
        if (ids.Length != groups.Count || !groups.Keys.ToHashSet().SetEquals(ids))
            throw new CatalogRefused(409, "Os grupos mudaram em outra sessão. Recarregue os dados.");
        for (var i = 0; i < ids.Length; i++)
            if (groups[ids[i]] is var group && group.Order != i + 1)
                (group.Order, group.UpdatedBy, group.UpdatedAt) = (i + 1, actor, Now());
        return await db.SaveChangesAsync(token);
    }, token);

    private static async Task<CatalogProduct[]> ProductsAsync(AppDbContext db, ConfiguredProduct[] configured, CancellationToken token)
    {
        var ids = configured.Select(p => p.Id).ToArray();
        var types = await ProductTypeService.ResolveAsync(db, ids, token);
        var families = await ProductTypeService.FamiliesAsync(db, ids, token);
        var active = (await db.Items.Where(i => i.IsActive).Select(i => i.Id).ToListAsync(token)).ToHashSet();
        var restock = await db.Set<ItemCatalogSettings>().Where(s => s.Restock != RestockMode.Automatic)
            .ToDictionaryAsync(s => s.ItemId, s => s.Restock, token);
        var masters = await db.ItemFamilyLinks.Where(l => l.Status == FamilyLinkStatus.Confirmed).ToDictionaryAsync(l => l.ItemId, l => l.MasterItemId, token);
        var levels = await db.ItemCriticalityChanges.Where(c => !db.ItemCriticalityChanges.Any(n => n.ItemId == c.ItemId && n.Version > c.Version))
            .ToDictionaryAsync(c => c.ItemId, c => c.Criticality, token);
        return configured.Select(p =>
        {
            var type = types[p.Id];
            return new CatalogProduct(p.Id, p.Code, p.Name, p.Unit, active.Contains(p.Id), type.TypeId, type.Species, type.Basis,
                families.GetValueOrDefault(p.Id)?.Species is { Length: > 0 } family ? StockPositionCsvReader.NameOf(family.Trim()) : null,
                levels.GetValueOrDefault(masters.GetValueOrDefault(p.Id, p.Id)), restock.GetValueOrDefault(p.Id), p.Settings.DefaultStock,
                p.Settings.Stocks ?? [], type.Excluded, p.Issues.Count);
        }).ToArray();
    }

    /// <summary>Hora com milissegundos: é o que a tela devolve inteiro para desfazer e para acusar outra sessão.</summary>
    private DateTimeOffset Now()
    {
        var now = clock.GetUtcNow();
        return now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMillisecond));
    }

    /// <summary>A mesma trava das outras gravações do catálogo: uma de cada vez, até o fim da transação.</summary>
    private static Task LockAsync(AppDbContext db, CancellationToken token) =>
        db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(1380997444)", token);

    private static void Write(ItemClassification row, CatalogType type, IReadOnlyCollection<int> species, string actor, DateTimeOffset at)
    {
        row.Classify(type.Id, type.Kind, species);
        (row.UpdatedBy, row.UpdatedAt) = (actor, at);
    }

    private static void SetRestock(AppDbContext db, ItemCatalogSettings? catalog, int itemId, RestockMode mode)
    {
        if ((catalog?.Restock ?? RestockMode.Automatic) == mode) return;
        catalog ??= db.Add(new ItemCatalogSettings { ItemId = itemId, LocationOnly = true }).Entity;
        catalog.Restock = mode;
        catalog.Version++;
    }

    /// <summary>Tipo que pode ser gravado: ativo, ou o que o produto já tinha.</summary>
    private static async Task<CatalogType> TypeAsync(AppDbContext db, int id, int? current, CancellationToken token) =>
        await db.Set<CatalogType>().AsNoTracking().SingleOrDefaultAsync(t => t.Id == id && (t.Active || t.Id == current), token)
            ?? throw new CatalogRefused(400, "Escolha um tipo ativo.");

    private static async Task CheckSpeciesAsync(AppDbContext db, int[] species, int[] current, CancellationToken token)
    {
        if (await db.Set<CatalogSpecies>().CountAsync(s => species.Contains(s.Id) && (s.Active || current.Contains(s.Id)), token) != species.Length)
            throw new CatalogRefused(400, "Uma das espécies foi desativada ou excluída. Recarregue os dados.");
    }

    private sealed record Named(string Name, string Key);

    private static async Task<string> NameAsync(IQueryable<Named> others, string? input, CancellationToken token)
    {
        var name = TermName.Clean(input) ?? throw new CatalogRefused(400, $"Informe um nome de até {TermName.Maximum} caracteres.");
        var key = TermName.Key(name);
        // A chave sem acento pode crescer com caracteres raros; a coluna tem o mesmo limite do nome.
        if (key.Length > TermName.Maximum) throw new CatalogRefused(400, $"Informe um nome de até {TermName.Maximum} caracteres.");
        if ((await others.ToListAsync(token)).FirstOrDefault(t => t.Key == key) is { } same)
            throw new CatalogRefused(409, $"Já existe {same.Name}. Use o cadastro que já está lá.");
        return name;
    }

    private static async Task<T> FindAsync<T>(AppDbContext db, int id, CancellationToken token) where T : class =>
        await db.Set<T>().FindAsync([id], token) ?? throw new CatalogRefused(404, "Este cadastro não existe mais. Recarregue os dados.");

    private async Task<int> TermAsync(Func<AppDbContext, Task<int>> work, CancellationToken token)
    {
        await using var db = await factory.CreateDbContextAsync(token);
        await using var tx = await db.Database.BeginTransactionAsync(token);
        await LockAsync(db, token);
        var result = await work(db);
        await tx.CommitAsync(token);
        return result;
    }
}
