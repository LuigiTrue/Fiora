using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Models.Purchasing;
using Fiora.Services.Intelligence;

namespace Fiora.Services.Implementatios;

public sealed record ExportSettings(int Version, string? SourceUnit, string? TargetUnit, decimal Factor,
    decimal? Minimum, int? MinimumLocationId, decimal PriceFactor = 1m, bool? DirectTo997 = null, string? DefaultStock = null, int? CatalogVersion = null,
    string[]? Stocks = null, bool DefaultElsewhere = false, bool MinimumElsewhere = false)
{
    /// <summary>
    /// <c>Stocks</c> lista os códigos de todos os estoques vinculados, padrão incluído. Omitido, os vínculos não mudam.
    /// O padrão recebe o consumo diário, que o relatório não separa por estoque. <c>DefaultElsewhere</c>: o padrão é um estoque
    /// fora do acesso de quem lê, então <c>DefaultStock</c> vem vazio, e nem o padrão nem o abastecimento direto mudam.
    /// <c>MinimumElsewhere</c>: o mesmo para o mínimo gravado em estoque fora do acesso, que vem vazio e fica como está.
    /// </summary>
    public string? Validate()
    {
        if (DirectTo997 == true && DefaultStock != "997" && !DefaultElsewhere)
            return "Selecione o estoque padrão 997 para o abastecimento direto.";
        if (Stocks != null)
        {
            if (Stocks.Length > 200 || Stocks.Any(s => string.IsNullOrWhiteSpace(s) || s.Length > 50) ||
                Stocks.Distinct(StringComparer.Ordinal).Count() != Stocks.Length)
                return "Confira os estoques vinculados.";
            if (DefaultStock != null && !Stocks.Contains(DefaultStock, StringComparer.Ordinal))
                return "O estoque padrão precisa estar entre os estoques vinculados.";
            if (DefaultStock == null && Stocks.Length > 0 && !DefaultElsewhere)
                return "Escolha o estoque padrão entre os vinculados: é ele que recebe o consumo diário.";
        }
        if (Version < 0 || (SourceUnit == null) != (TargetUnit == null) ||
            SourceUnit != null && (string.IsNullOrWhiteSpace(SourceUnit) || string.IsNullOrWhiteSpace(TargetUnit) ||
            SourceUnit.Length > 100 || TargetUnit!.Length > 100))
            return "Informe a unidade do espelho e a unidade correta.";
        if (Factor is <= 0 or > 1000000 || decimal.Round(Factor, 6) != Factor || SourceUnit == null && Factor != 1)
            return "Informe um fator positivo de até 1.000.000 com até seis casas decimais.";
        if (PriceFactor is <= 0 or > 1000000 || decimal.Round(PriceFactor, 6) != PriceFactor || SourceUnit == null && PriceFactor != 1)
            return "Confira o fator do preço por unidade.";
        if (Minimum is <= 0 or >= 1000000000000000m || Minimum is decimal m && decimal.Round(m, 3) != m ||
            Minimum == null && MinimumLocationId != null)
            return "Confira o mínimo e o estoque selecionado.";
        return null;
    }
}
public sealed record ConfiguredProduct(int Id, string Code, string Name, string Unit, decimal Balance, decimal? StockValue,
    ExportSettings Settings, List<string> Issues);
/// <summary>
/// Estoque ativo. <c>PurchaseRole</c> é o papel no pedido de compras, sempre configurado à mão; vazio quando pendente.
/// <c>Products</c> conta os produtos com saldo positivo no estoque; <c>Linked</c>, os vinculados (padrão incluído);
/// <c>SectorOrders</c>, os vinculados que o setor do estoque pede por conta própria.
/// </summary>
/// <param name="SuggestedRole">Para estoque pendente: incluir no pedido, quando estava na lista fixa usada até 17/12/2026, ou carrinho, maleta ou kit, quando ele guarda quase os mesmos produtos que outros estoques fora do saldo (P3b).</param>
/// <param name="Similar">Códigos dos estoques parecidos que sustentam a sugestão de carrinho, maleta ou kit.</param>
/// <param name="SuggestionReason">Motivo da sugestão, em texto para a tela.</param>
public sealed record StockSite(int Id, string Name, string Code, PurchaseStockRole? PurchaseRole = null, bool RoleSaved = false, int Products = 0,
    PurchaseStockRole? SuggestedRole = null, string[]? Similar = null, int Linked = 0, int SectorOrders = 0, string? SuggestionReason = null);
/// <summary>Produto na tela do estoque: vinculado, ou com saldo aqui ou escolha antiga para o setor, ainda sem vínculo.</summary>
/// <param name="SectorOrder">Pedido pelo setor do estoque, fora do cálculo do pedido de compras.</param>
/// <param name="Inherited">A marcação vem da escolha antiga da aba "Quem pede"; ninguém gravou outra aqui.</param>
/// <param name="Hint">Para produto sem vínculo: por que ele aparece na lista.</param>
public sealed record StockProduct(int ItemId, string Code, string Name, string Unit, bool Linked, bool IsDefault, bool SectorOrder,
    bool Inherited, decimal Balance, string? Hint);
/// <summary>Painel de um estoque: as contagens completas e só as linhas pedidas de cada lista.</summary>
/// <param name="Linked">Quantos produtos estão vinculados.</param>
/// <param name="SectorOrders">Quantos vinculados o setor pede.</param>
/// <param name="Found">Quantos vinculados atendem à busca.</param>
/// <param name="Products">Primeiros vinculados que atendem à busca.</param>
/// <param name="Loose">Primeiros produtos sem vínculo, mas ligados ao estoque.</param>
/// <param name="LooseIds">Todos os sem vínculo, para vincular de uma vez exatamente o que foi contado.</param>
public sealed record StockProducts(int Id, string Code, string Name, PurchaseStockRole? Role, int Linked, int SectorOrders, int Found,
    StockProduct[] Products, StockProduct[] Loose, int[] LooseIds);
public sealed record StockProductInput(bool Linked, bool? SectorOrder);
public enum StockProductResult { Saved, NotFound, Inactive, NotIncluded, IsDefault }
/// <summary>Produtos a vincular de uma vez ao estoque, como "Vincular todos" na tela do estoque.</summary>
public sealed record StockLinksInput(int[]? ItemIds);
/// <summary>Resultado do vínculo em lote: <c>Linked</c> conta os produtos que ganharam vínculo agora.</summary>
public sealed record StockLinksResult(StockProductResult Result, int Linked = 0);
public sealed record StockSites(StockSite[] Sites, bool Editable);

public sealed class StockProductSettings(IDbContextFactory<AppDbContext> factory, TimeProvider clock)
{
    private static readonly CultureInfo Pt = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>Estoques ativos com papel, contagens e sugestão.</summary>
    public async Task<StockSites> SitesAsync(bool editable, CancellationToken token)
    {
        await using var db = await factory.CreateDbContextAsync(token);
        var sites = await db.Locations.Where(l => l.IsActive).OrderBy(l => l.Name)
            .Select(l => new StockSite(l.Id, l.Name, l.Code, l.PurchaseRole, l.PurchaseRole != null,
                l.StockBalances.Where(b => b.Quantity > 0).Select(b => b.ItemId).Distinct().Count(), null, null, 0, 0, null)).ToArrayAsync(token);
        var scope = new PurchaseScope(sites.ToDictionary(s => s.Code, s => s.PurchaseRole));
        sites = sites.Select(s => s with { PurchaseRole = scope.Role(s.Code) }).ToArray();
        // Um estoque pendente que guarda quase o mesmo conjunto de produtos que outros pendentes ou kits é sugerido
        // como carrinho, maleta ou kit. Estoques do pedido e de setor ficam fora da comparação.
        // Estoques da antiga lista fixa (do pedido ou dos setores) ficam fora da comparação de carrinhos.
        var former = PurchaseScope.FormerPurchaseCodes.Concat(PurchaseScope.LegacySectorCodes.Values).ToHashSet();
        var pool = sites.Where(s => s.PurchaseRole is null or PurchaseStockRole.Kit && !former.Contains(s.Code)).Select(s => s.Id).ToArray();
        var sets = (await db.StockBalances.AsNoTracking().Where(b => pool.Contains(b.LocationId) && b.Quantity > 0)
                .Select(b => new { b.LocationId, b.ItemId }).Distinct().ToListAsync(token))
            .GroupBy(b => b.LocationId).ToDictionary(g => sites.Single(s => s.Id == g.Key).Code, g => (IReadOnlySet<int>)g.Select(b => b.ItemId).ToHashSet());
        sites = sites.Select(s => s.PurchaseRole == null && sets.ContainsKey(s.Code) && KitGrouping.Similar(s.Code, sets) is { Count: > 0 } similar
            ? s with { SuggestedRole = PurchaseStockRole.Kit, Similar = similar.ToArray(),
                SuggestionReason = "guarda quase os mesmos produtos que " + string.Join(", ", similar) }
            : s.PurchaseRole == null && PurchaseScope.FormerPurchaseCodes.Contains(s.Code)
                ? s with { SuggestedRole = PurchaseStockRole.Purchase, Similar = [],
                    SuggestionReason = "estava na lista fixa de estoques do pedido usada até 17/12/2026" }
                : s with { Similar = [] }).ToArray();
        var linked = (await StockLinks.ReadAsync(db, token)).GroupBy(l => l.LocationId).ToDictionary(g => g.Key, g => g.Count());
        var ordered = (await StockLinks.SectorOrdersAsync(db, token)).Values.SelectMany(v => v).GroupBy(v => v.Code)
            .ToDictionary(g => g.Key, g => g.Count());
        return new(sites.Select(s => s with { Linked = linked.GetValueOrDefault(s.Id), SectorOrders = ordered.GetValueOrDefault(s.Code) }).ToArray(),
            editable);
    }

    /// <summary>
    /// Todos os produtos, em ordem de nome, com regras, saldo e alertas. Lê o catálogo inteiro porque os alertas comparam
    /// cada produto com o valor total do estoque.
    /// </summary>
    public async Task<ConfiguredProduct[]> ConfiguredAsync(CancellationToken token)
    {
        await using var db = await factory.CreateDbContextAsync(token);
        var sites = await db.Locations.Where(l => l.IsActive).ToDictionaryAsync(l => l.Id, l => l.Name, token);
        var items = await db.Items.AsNoTracking().OrderBy(i => i.Name).ThenBy(i => i.Code)
            .Select(i => new { i.Id, i.Code, i.Name, i.Unit, Max = i.CatalogSettings!.MaximumStock,
                LegacyMinimum = db.Set<PurchaseProduct>().Where(p => p.ItemId == i.Id && p.Minimum > 0).Select(p => (decimal?)p.Minimum).SingleOrDefault(),
                CatalogVersion = i.CatalogSettings == null ? 0 : i.CatalogSettings.Version,
                i.CatalogSettings!.DefaultLocationId,
                DefaultStock = db.Locations.Where(l => (int?)l.Id == i.CatalogSettings!.DefaultLocationId).Select(l => l.Code).SingleOrDefault(),
                Volume = i.CatalogSettings!.MillilitersPerPackage }).ToListAsync(token);
        var rules = await db.Set<StockExportRule>().AsNoTracking().ToDictionaryAsync(r => r.ItemId, token);
        var links = (await StockLinks.ReadAsync(db, token)).ToLookup(l => l.ItemId);
        var balances = (await db.StockBalances.GroupBy(b => new { b.ItemId, b.LocationId })
            .Select(g => new { g.Key.ItemId, g.Key.LocationId, Quantity = g.Sum(b => b.Quantity) }).ToArrayAsync(token)).ToLookup(b => b.ItemId);
        var today = Fiora.Services.Import.ReportCalendar.Today(clock);
        var costs = await InventoryCosts.ReadAsync(db, items.Select(i => i.Code).ToArray(), today, token);
        // Compare the same imported month and compatible reported units only.
        var month = await db.StockEntryImports.Where(e => db.MonthlyConsumptions.Any(m =>
            m.Year == e.ReferenceMonth.Year && m.Month == e.ReferenceMonth.Month && m.IsComplete))
            .MaxAsync(e => (DateOnly?)e.ReferenceMonth, token);
        var consumption = await db.MonthlyConsumptions.Where(m => month.HasValue && m.Year == month.GetValueOrDefault().Year &&
            m.Month == month.GetValueOrDefault().Month && m.IsComplete)
            .Select(m => new { m.ItemId, m.TotalQuantity, m.ReportUnit }).ToDictionaryAsync(m => m.ItemId, token);
        var end = month?.AddMonths(1);
        var entries = (await db.StockEntries.Where(e => e.EntryDate >= month && e.EntryDate < end &&
            e.DocumentTypeCode == "1" && e.InvoiceNumber != null && e.InvoiceNumber.Trim() != "")
            .GroupBy(e => new { e.ItemId, e.Unit }).Select(g => new { g.Key.ItemId, g.Key.Unit, Quantity = g.Sum(e => e.Quantity) })
            .ToListAsync(token)).ToLookup(e => e.ItemId);
        var valued = items.Select(i => (i.Id, Value: costs.UnitPrice(i.Code, today) *
            balances[i.Id].Sum(b => b.Quantity))).Where(i => i.Value > 0).ToDictionary(i => i.Id, i => i.Value!.Value);
        var totalValue = valued.Values.Sum();
        return items.Select(i =>
        {
            rules.TryGetValue(i.Id, out var r);
            var minimumElsewhere = r?.MinimumLocationId is int kept && !db.Access.AllowsLocation(kept);
            var settings = new ExportSettings(r?.Version ?? 0, r?.SourceUnit, r?.TargetUnit, r?.Factor ?? 1,
                r == null ? i.LegacyMinimum : minimumElsewhere ? null : r.Minimum, minimumElsewhere ? null : r?.MinimumLocationId,
                r?.PriceFactor ?? 1, r?.DirectTo997, i.DefaultStock, i.CatalogVersion,
                StockLinks.Order(links[i.Id]), i.DefaultLocationId != null && i.DefaultStock == null, minimumElsewhere);
            // Parte do saldo está em estoque fora do acesso: o que falta aqui pode estar lá.
            var partial = db.Access.Shared.Contains(i.Id);
            var stock = balances[i.Id].Sum(b => b.Quantity);
            var issues = new List<string>();
            if (i.DefaultLocationId == null) issues.Add("Selecione o estoque padrão para incluir o produto na reposição.");
            if (r?.SourceUnit == null && Regex.IsMatch(i.Unit.Trim(), @"^(l|lt|litros?|ml)$", RegexOptions.IgnoreCase) &&
                Regex.IsMatch(i.Name, @"\d\s*(l|lt|litros?|ml)\b", RegexOptions.IgnoreCase))
                issues.Add("Conferir unidade do espelho e volume da embalagem.");
            if (db.Access.Complete && valued.Count >= 5 && valued.TryGetValue(i.Id, out var itemValue) && itemValue > totalValue * .25m)
                issues.Add($"Valor concentrado: {itemValue.ToString("C", Pt)} ({(itemValue / totalValue).ToString("P0", Pt)} do saldo com preço conhecido).");
            if (i.Max is decimal max && stock > max)
            {
                var price = costs.UnitPrice(i.Code, today);
                var value = price.HasValue ? $" Valor em estoque {(stock * price.Value).ToString("C", Pt)}." : "";
                issues.Add($"Saldo {stock.ToString("G29", Pt)} {i.Unit} acima do máximo de {max.ToString("G29", Pt)}.{value}");
            }
            if (settings.Minimum is decimal minimum && (settings.TargetUnit == null || settings.TargetUnit == i.Unit))
            {
                var local = settings.MinimumLocationId;
                var quantity = balances[i.Id].Where(b => local == null || b.LocationId == local).Sum(b => b.Quantity);
                if ((local != null || !partial) && quantity < minimum)
                {
                    var scope = local == null ? "todos os estoques" : sites.GetValueOrDefault(local.Value) ?? $"estoque {local}";
                    issues.Add($"Abaixo do mínimo em {scope}: {quantity.ToString("G29", Pt)} de {minimum.ToString("G29", Pt)} {i.Unit}.");
                }
            }
            if (consumption.TryGetValue(i.Id, out var m) && entries[i.Id].Any() &&
                entries[i.Id].All(e => string.Equals(e.Unit.Trim(), m.ReportUnit?.Trim(), StringComparison.OrdinalIgnoreCase)))
            {
                var received = entries[i.Id].Sum(e => e.Quantity);
                if (m.TotalQuantity > received * 3 || received > m.TotalQuantity * 3)
                    issues.Add($"Conferir {month:MM/yyyy}: consumo de {m.TotalQuantity.ToString("G29", Pt)} e entradas de {received.ToString("G29", Pt)} {m.ReportUnit}.");
            }
            return new ConfiguredProduct(i.Id, i.Code, i.Name, i.Unit, stock, stock * costs.UnitPrice(i.Code, today), settings, issues);
        }).ToArray();
    }

    /// <summary>Grava o papel do estoque no pedido de compras. Vazio deixa o estoque pendente, fora do saldo.</summary>
    public async Task<bool> SavePurchaseRoleAsync(int id, PurchaseStockRole? role, CancellationToken token)
    {
        await using var db = await factory.CreateDbContextAsync(token);
        return await db.Locations.Where(l => l.Id == id)
            .ExecuteUpdateAsync(set => set.SetProperty(l => l.PurchaseRole, role), token) == 1;
    }

    /// <summary>Nome do estoque mostrado nas telas. O código continua vindo do espelho.</summary>
    public async Task<bool> SaveNameAsync(int id, string name, CancellationToken token)
    {
        await using var db = await factory.CreateDbContextAsync(token);
        return await db.Locations.Where(l => l.Id == id)
            .ExecuteUpdateAsync(set => set.SetProperty(l => l.Name, name.Trim()), token) == 1;
    }

    /// <summary>
    /// Produtos do estoque: os vinculados (o padrão conta como vínculo) e, sem vínculo, os que têm saldo aqui ou que a aba
    /// "Quem pede" mandava para o setor deste estoque. <paramref name="search"/> filtra os vinculados;
    /// <paramref name="limit"/> e <paramref name="loose"/> dizem quantas linhas de cada lista voltam.
    /// </summary>
    public async Task<StockProducts?> StockProductsAsync(int id, CancellationToken token, string? search = null, int limit = 40, int loose = 40)
    {
        await using var db = await factory.CreateDbContextAsync(token);
        var site = await db.Locations.AsNoTracking().SingleOrDefaultAsync(l => l.Id == id, token);
        if (site == null) return null;
        var links = (await StockLinks.ReadAsync(db, token)).Where(l => l.LocationId == id).ToDictionary(l => l.ItemId);
        var balances = await db.StockBalances.Where(b => b.LocationId == id && b.Quantity > 0).GroupBy(b => b.ItemId)
            .Select(g => new { ItemId = g.Key, Quantity = g.Sum(b => b.Quantity) }).ToDictionaryAsync(b => b.ItemId, b => b.Quantity, token);
        var sectors = PurchaseScope.LegacySectorCodes.Where(p => p.Value == site.Code).Select(p => (int?)p.Key).ToArray();
        var legacy = await db.Set<PurchaseProduct>().AsNoTracking().Where(p => p.Section != null)
            .Select(p => new { p.ItemId, p.Section }).ToDictionaryAsync(p => p.ItemId, p => p.Section, token);
        var chosen = legacy.Where(p => sectors.Contains(p.Value)).Select(p => p.Key).ToHashSet();
        var ids = links.Keys.Concat(balances.Keys).Concat(chosen).Distinct().ToArray();
        var items = await db.Items.AsNoTracking().Where(i => ids.Contains(i.Id))
            .Select(i => new { i.Id, i.Code, i.Name, i.Unit }).ToListAsync(token);
        var included = site.PurchaseRole == PurchaseStockRole.Purchase;
        var products = items.Select(i =>
        {
            var linked = links.TryGetValue(i.Id, out var link);
            var inherited = linked && link!.SectorOrder == null && StockLinks.Inherited(legacy.GetValueOrDefault(i.Id), site.Code);
            var hint = linked ? null : chosen.Contains(i.Id) ? "A aba Quem pede mandava este produto para o setor deste estoque."
                : "Tem saldo neste estoque.";
            return new StockProduct(i.Id, i.Code, i.Name, i.Unit, linked, linked && link!.IsDefault,
                included && linked && (link!.SectorOrder ?? inherited), included && inherited, balances.GetValueOrDefault(i.Id), hint);
        }).OrderByDescending(p => p.Linked).ThenBy(p => p.Name, StringComparer.Create(Pt, true)).ThenBy(p => p.Code, StringComparer.Ordinal).ToArray();
        var bound = products.Where(p => p.Linked).ToArray();
        var free = products.Where(p => !p.Linked).ToArray();
        var rank = ProductSheetService.Ranker(search ?? "");
        var found = string.IsNullOrWhiteSpace(search) ? bound : bound.Where(p => rank(p.Code, p.Name) != null).ToArray();
        return new(site.Id, site.Code, site.Name, site.PurchaseRole, bound.Length, bound.Count(p => p.SectorOrder), found.Length,
            found.Take(limit).ToArray(), free.Take(loose).ToArray(), free.Select(p => p.ItemId).ToArray());
    }

    /// <summary>
    /// Vincula ou desvincula o produto do estoque e marca se o setor do estoque o pede. O padrão do produto não sai daqui:
    /// é trocado na tela do produto. A marcação só vale em estoque incluído no pedido de compras.
    /// </summary>
    public async Task<StockProductResult> SaveStockProductAsync(int id, int itemId, StockProductInput input, CancellationToken token)
    {
        await using var db = await factory.CreateDbContextAsync(token);
        await using var tx = await db.Database.BeginTransactionAsync(token);
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(1380997444)", token);
        var site = await db.Locations.SingleOrDefaultAsync(l => l.Id == id, token);
        var item = await db.Items.Include(i => i.CatalogSettings).SingleOrDefaultAsync(i => i.Id == itemId, token);
        if (site == null || item == null) return StockProductResult.NotFound;
        var row = await db.ItemStockLinks.SingleOrDefaultAsync(l => l.ItemId == itemId && l.LocationId == id, token);
        var isDefault = item.CatalogSettings?.DefaultLocationId == id;
        var changed = false;
        if (!input.Linked)
        {
            if (isDefault) return StockProductResult.IsDefault;
            if (row != null) { db.ItemStockLinks.Remove(row); changed = true; }
        }
        else
        {
            if (!site.IsActive && row == null && !isDefault) return StockProductResult.Inactive;
            if (input.SectorOrder != null && site.PurchaseRole != PurchaseStockRole.Purchase) return StockProductResult.NotIncluded;
            if (row == null) { row = new ItemStockLink { ItemId = itemId, LocationId = id }; db.ItemStockLinks.Add(row); changed = !isDefault; }
            if (input.SectorOrder is bool mark && row.SectorOrder != mark) { row.SectorOrder = mark; changed = true; }
        }
        if (changed)
        {
            item.CatalogSettings ??= new ItemCatalogSettings { LocationOnly = true };
            item.CatalogSettings.Version++;
        }
        await db.SaveChangesAsync(token);
        await tx.CommitAsync(token);
        return StockProductResult.Saved;
    }

    /// <summary>
    /// Vincula vários produtos ao estoque numa só transação, sem mexer na marcação de setor. Produto já vinculado ou
    /// inexistente é ignorado; estoque desativado recusa tudo. Cada produto que ganha vínculo muda a versão do seu catálogo.
    /// </summary>
    public async Task<StockLinksResult> LinkStockProductsAsync(int id, IReadOnlyCollection<int> itemIds, CancellationToken token)
    {
        await using var db = await factory.CreateDbContextAsync(token);
        await using var tx = await db.Database.BeginTransactionAsync(token);
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(1380997444)", token);
        var site = await db.Locations.SingleOrDefaultAsync(l => l.Id == id, token);
        if (site == null) return new(StockProductResult.NotFound);
        var ids = itemIds.Distinct().ToArray();
        var existing = await db.ItemStockLinks.Where(l => l.LocationId == id && ids.Contains(l.ItemId)).Select(l => l.ItemId).ToListAsync(token);
        var items = await db.Items.Include(i => i.CatalogSettings).Where(i => ids.Contains(i.Id) && !existing.Contains(i.Id)).ToListAsync(token);
        if (items.Count == 0) return new(StockProductResult.Saved);
        if (!site.IsActive && items.Any(i => i.CatalogSettings?.DefaultLocationId != id)) return new(StockProductResult.Inactive);
        var linked = 0;
        foreach (var item in items)
        {
            db.ItemStockLinks.Add(new ItemStockLink { ItemId = item.Id, LocationId = id });
            if (item.CatalogSettings?.DefaultLocationId == id) continue;
            item.CatalogSettings ??= new ItemCatalogSettings { LocationOnly = true };
            item.CatalogSettings.Version++;
            linked++;
        }
        await db.SaveChangesAsync(token);
        await tx.CommitAsync(token);
        return new(StockProductResult.Saved, linked);
    }

    /// <summary>
    /// Confere e aplica as regras do produto na transação de quem chama, que já segura a trava do catálogo e confirma tudo junto
    /// com a classificação. Devolve 204, 400, 404, 409 (outra sessão alterou) ou 422 (conversão em mL).
    /// </summary>
    public static async Task<int> ApplyAsync(AppDbContext db, int id, ExportSettings input, CancellationToken token)
    {
        var item = await db.Items.Include(i => i.CatalogSettings).Where(i => i.Id == id)
            .SingleOrDefaultAsync(token);
        if (item == null) return 404;
        if (item.CatalogSettings?.MillilitersPerPackage != null && input.TargetUnit != null &&
            !string.Equals(input.TargetUnit.Trim(), item.Unit, StringComparison.OrdinalIgnoreCase)) return 422;
        var rule = await db.Set<StockExportRule>().FindAsync([id], token);
        if (input.MinimumLocationId is int location && !await db.Locations.AnyAsync(l => l.Id == location && l.IsActive, token)) return 400;
        if ((rule?.Version ?? 0) != input.Version) return 409;
        // O mínimo gravado em estoque fora do acesso não aparece para quem edita e fica como está.
        var minimumElsewhere = rule?.MinimumLocationId is int kept && !db.Access.AllowsLocation(kept);
        if (minimumElsewhere != input.MinimumElsewhere) return 409;
        if (minimumElsewhere && input.Minimum != null) return 400;
        if (rule == null) { rule = new() { ItemId = id }; db.Add(rule); }
        rule.SourceUnit = input.SourceUnit?.Trim();
        rule.TargetUnit = input.TargetUnit?.Trim();
        rule.Factor = input.Factor;
        rule.PriceFactor = input.PriceFactor;
        if (!minimumElsewhere)
        {
            rule.Minimum = input.Minimum;
            rule.MinimumLocationId = input.MinimumLocationId;
        }
        if (input.CatalogVersion is int version)
        {
            var catalog = item.CatalogSettings;
            if ((catalog?.Version ?? 0) != version) return 409;
            var currentId = catalog?.DefaultLocationId;
            // Quem não vê o estoque padrão não pode trocá-lo. Os vínculos fora do acesso também não aparecem aqui e ficam como estão.
            var elsewhere = currentId is int current && !db.Access.AllowsLocation(current);
            if (elsewhere != input.DefaultElsewhere) return 409;
            if (elsewhere ? input.DefaultStock != null || (input.DirectTo997 == true) != (rule.DirectTo997 == true)
                : input.DirectTo997 == true && input.DefaultStock != "997") return 400;
            var linked = await db.ItemStockLinks.Where(l => l.ItemId == id).ToListAsync(token);
            var linkedIds = linked.Select(l => l.LocationId).ToHashSet();
            // Qualquer estoque ativo pode ser vinculado; 997, 998 e 1059 são criados se ainda não existirem.
            // Estoque desativado só permanece se já estava vinculado.
            async Task<Location?> Resolve(string code)
            {
                var site = await db.Locations.SingleOrDefaultAsync(l => l.Code == code, token);
                if (site == null)
                {
                    // Estoque novo é liberado pelo administrador; o que já existe fora do acesso se comporta como inexistente.
                    if (!db.Access.All || !SupplyLocations.Includes(code)) return null;
                    site = new Location { Code = code, Name = $"Estoque {code}" };
                    db.Locations.Add(site);
                    await db.SaveChangesAsync(token);
                }
                return site.IsActive || site.Id == currentId || linkedIds.Contains(site.Id) ? site : null;
            }
            var locationId = elsewhere ? currentId : null;
            if (input.DefaultStock != null)
            {
                if (await Resolve(input.DefaultStock) is not { } site) return 400;
                locationId = site.Id;
            }
            var changed = false;
            if (locationId != currentId)
            {
                item.CatalogSettings ??= new ItemCatalogSettings { LocationOnly = true };
                item.CatalogSettings.DefaultLocationId = locationId;
                changed = true;
            }
            if (input.Stocks != null)
            {
                var ids = new HashSet<int>();
                foreach (var code in input.Stocks)
                {
                    if (await Resolve(code) is not { } site) return 400;
                    ids.Add(site.Id);
                }
                if (locationId is int main && !elsewhere) ids.Add(main);
                if (!ids.SetEquals(linkedIds))
                {
                    db.ItemStockLinks.RemoveRange(linked.Where(l => !ids.Contains(l.LocationId)));
                    db.ItemStockLinks.AddRange(ids.Where(x => !linkedIds.Contains(x)).Select(x => new ItemStockLink { ItemId = id, LocationId = x }));
                    changed = true;
                }
            }
            if (changed)
            {
                item.CatalogSettings ??= new ItemCatalogSettings { LocationOnly = true };
                item.CatalogSettings.Version++;
            }
            rule.DirectTo997 = input.DirectTo997;
        }
        rule.Version++;
        await db.SaveChangesAsync(token);
        return 204;
    }
}
