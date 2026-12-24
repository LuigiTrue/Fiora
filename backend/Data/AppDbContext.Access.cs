using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Fiora.Domain.Entities;

namespace Fiora.Data;

/// <summary>
/// Ponto único do controle de acesso aos dados: todo contexto lê só os produtos, estoques e tipos liberados para quem fez a
/// requisição, e recusa gravação fora deles. SQL direto não passa por aqui: use <see cref="VisibleItems"/> e
/// <see cref="VisibleLocations"/> nele. Entidade nova com produto, estoque ou tipo precisa entrar neste arquivo
/// (<c>AccessFilterTests</c> confere).
/// </summary>
public partial class AppDbContext
{
    // O contexto fica com o escopo de quando foi criado: uma operação inteira usa as mesmas permissões.
    private readonly AccessScope access = AccessContext.Current;

    /// <summary>Escopo deste contexto.</summary>
    public AccessScope Access => access;

    // O EF lê estas propriedades a cada consulta e as envia como parâmetros.
    private bool AccessAll => access.All;
    private int[] AccessItems => access.Items;
    private int[] AccessLocations => access.Locations;
    private int[] AccessTypes => access.Types;
    private string[] AccessLocationCodes => access.LocationCodes;
    private string[] AccessCodes => access.ItemCodes;
    private string[] AccessKeys => access.ItemKeys;

    private void FilterByAccess(ModelBuilder model)
    {
        model.Entity<Item>().HasQueryFilter(e => AccessAll || AccessItems.Contains(e.Id));
        model.Entity<Location>().HasQueryFilter(e => AccessAll || AccessLocations.Contains(e.Id));
        model.Entity<CatalogType>().HasQueryFilter(e => AccessAll || AccessTypes.Contains(e.Id));

        // Produto e estoque.
        model.Entity<StockBalance>().HasQueryFilter(e => AccessAll || AccessItems.Contains(e.ItemId) && AccessLocations.Contains(e.LocationId));
        model.Entity<StockSnapshot>().HasQueryFilter(e => AccessAll || AccessItems.Contains(e.ItemId) && AccessLocations.Contains(e.LocationId));
        model.Entity<InventoryPosition>().HasQueryFilter(e => AccessAll || AccessItems.Contains(e.ItemId) && AccessLocations.Contains(e.LocationId));
        model.Entity<ItemStockLink>().HasQueryFilter(e => AccessAll || AccessItems.Contains(e.ItemId) && AccessLocations.Contains(e.LocationId));
        model.Entity<LocationStockCheck>().HasQueryFilter(e => AccessAll || AccessItems.Contains(e.ItemId) && AccessLocationCodes.Contains(e.StockCode));
        model.Entity<StockPositionLine>().HasQueryFilter(e => AccessAll ||
            e.ItemId != null && AccessItems.Contains(e.ItemId.Value) && AccessLocationCodes.Contains(e.StockCode));

        // Produto, sem estoque no registro.
        model.Entity<Batch>().HasQueryFilter(e => AccessAll || AccessItems.Contains(e.ItemId));
        model.Entity<DailyConsumption>().HasQueryFilter(e => AccessAll || AccessItems.Contains(e.ItemId));
        model.Entity<MonthlyConsumption>().HasQueryFilter(e => AccessAll || AccessItems.Contains(e.ItemId));
        model.Entity<AbcClassificationResult>().HasQueryFilter(e => AccessAll || AccessItems.Contains(e.ItemId));
        model.Entity<StockEntry>().HasQueryFilter(e => AccessAll || AccessItems.Contains(e.ItemId));
        model.Entity<ItemFamilyLink>().HasQueryFilter(e => AccessAll || AccessItems.Contains(e.ItemId) && AccessItems.Contains(e.MasterItemId));
        model.Entity<ItemClassification>().HasQueryFilter(e => AccessAll || AccessItems.Contains(e.ItemId));
        model.Entity<ItemSpecies>().HasQueryFilter(e => AccessAll || AccessItems.Contains(e.ItemId));
        model.Entity<ItemCatalogSettings>().HasQueryFilter(e => AccessAll || AccessItems.Contains(e.ItemId));
        model.Entity<ItemCriticalityChange>().HasQueryFilter(e => AccessAll || AccessItems.Contains(e.ItemId));
        model.Entity<StockExportRule>().HasQueryFilter(e => AccessAll || AccessItems.Contains(e.ItemId));
        model.Entity<ReplenishmentPick>().HasQueryFilter(e => AccessAll || AccessItems.Contains(e.ItemId));
        model.Entity<KitComponent>().HasQueryFilter(e => AccessAll || AccessItems.Contains(e.ItemId));
        model.Entity<CriticalDismissal>().HasQueryFilter(e => AccessAll || AccessItems.Contains(e.ItemId));
        model.Entity<InvoiceProduct>().HasQueryFilter(e => AccessAll || AccessItems.Contains(e.ItemId));
        model.Entity<PurchaseLine>().HasQueryFilter(e => AccessAll || AccessItems.Contains(e.ItemId));
        model.Entity<PurchaseMemory>().HasQueryFilter(e => AccessAll || AccessItems.Contains(e.ItemId));
        model.Entity<PurchaseOrder>().HasQueryFilter(e => AccessAll || AccessItems.Contains(e.ItemId));
        model.Entity<PurchaseProduct>().HasQueryFilter(e => AccessAll || AccessItems.Contains(e.ItemId));

        // Produto pelo código do cadastro.
        model.Entity<SectorConsumption>().HasQueryFilter(e => AccessAll || AccessCodes.Contains(e.ProductCode));
        model.Entity<MonthlyItemPrice>().HasQueryFilter(e => AccessAll || AccessCodes.Contains(e.ProductCode));
        // Produto pelo código do Soul MV, que nem sempre traz os zeros à esquerda (SolicitationProgress.CodeKey).
        model.Entity<PurchaseSolicitationLine>().HasQueryFilter(e => AccessAll || AccessKeys.Contains(e.Code.Trim().TrimStart('0')));
        model.Entity<SolicitationItemUpdate>().HasQueryFilter(e => AccessAll || AccessKeys.Contains(e.Code.Trim().TrimStart('0')));
        model.Entity<QuotationOffer>().HasQueryFilter(e => AccessAll || AccessKeys.Contains(e.Code.Trim().TrimStart('0')));
        // Na conferência da nota o código é o do fornecedor: vale o item da SC a que a linha foi ligada.
        model.Entity<SolicitationReceipt>().HasQueryFilter(e => AccessAll || e.LineId != null && Set<PurchaseSolicitationLine>().Any(l => l.Id == e.LineId));
        model.Entity<ReplenishmentPickLot>().HasQueryFilter(e => AccessAll || Set<ReplenishmentPick>().Any(p => p.Id == e.PickId));
    }

    /// <summary>Produtos permitidos, para SQL direto: nulo quando não há restrição.</summary>
    public int[]? VisibleItems => access.All ? null : access.Items;
    /// <summary>Estoques permitidos, para SQL direto: nulo quando não há restrição.</summary>
    public int[]? VisibleLocations => access.All ? null : access.Locations;

    /// <summary>
    /// Nome de qualquer estoque pelo código, liberado ou não: numa transferência, o estoque fora do acesso aparece só pelo nome.
    /// </summary>
    public Task<Dictionary<string, string>> LocationNamesAsync(CancellationToken token) =>
        Locations.IgnoreQueryFilters().AsNoTracking().ToDictionaryAsync(l => l.Code, l => l.Name, token);

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        CheckWrites();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        CheckWrites();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    /// <summary>Segunda barreira das gravações: a primeira é não encontrar o registro na leitura.</summary>
    private void CheckWrites()
    {
        if (access.All) return;
        foreach (var entry in ChangeTracker.Entries())
            if (entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted && !CanWrite(entry))
                throw new OutOfScopeException();
    }

    private bool CanWrite(EntityEntry entry) => entry.Entity switch
    {
        // Produto, estoque e tipo novos nascem na importação ou pelo administrador, sem restrição.
        Item item => entry.State != EntityState.Added && access.AllowsItem(item.Id),
        Location location => entry.State != EntityState.Added && access.AllowsLocation(location.Id),
        CatalogType type => entry.State != EntityState.Added && access.AllowsType(type.Id),
        _ => entry.Properties.All(property => CanWrite(entry.State, property)),
    };

    private static readonly Dictionary<string, Func<AccessScope, object, bool>> Guards = new()
    {
        ["ItemId"] = (scope, value) => scope.AllowsItem((int)value),
        ["MasterItemId"] = (scope, value) => scope.AllowsItem((int)value),
        ["LocationId"] = (scope, value) => scope.AllowsLocation((int)value),
        ["DefaultLocationId"] = (scope, value) => scope.AllowsLocation((int)value),
        ["MinimumLocationId"] = (scope, value) => scope.AllowsLocation((int)value),
        ["TypeId"] = (scope, value) => scope.AllowsType((int)value),
        ["StockCode"] = (scope, value) => scope.LocationCodes.Contains((string)value),
        ["ProductCode"] = (scope, value) => scope.ItemCodes.Contains((string)value),
    };

    /// <summary>Confere o valor que fica e, em alteração ou exclusão, também o que havia antes.</summary>
    private bool CanWrite(EntityState state, PropertyEntry property)
    {
        if (!Guards.TryGetValue(property.Metadata.Name, out var guard)) return true;
        // Campo intocado de registro visível: um mínimo ou padrão em estoque fora do acesso continua como está.
        if (state == EntityState.Modified && !property.IsModified && !property.Metadata.IsPrimaryKey()) return true;
        // A linha de conferência da nota guarda o código do fornecedor, não o do cadastro.
        if (property.EntityEntry.Entity is SolicitationReceipt) return true;
        return Fits(property.CurrentValue) && (state == EntityState.Added || Fits(property.OriginalValue));
        bool Fits(object? value) => value is null || guard(access, value);
    }
}
