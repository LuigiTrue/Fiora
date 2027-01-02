using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Fiora.Domain.Entities;

namespace Fiora.Data;

public partial class AppDbContext(DbContextOptions<AppDbContext> options) : IdentityDbContext<ApplicationUser, IdentityRole, string>(options)
{
    public DbSet<Item> Items => Set<Item>();
    public DbSet<ItemCriticalityChange> ItemCriticalityChanges => Set<ItemCriticalityChange>();
    public DbSet<Batch> Batches => Set<Batch>();
    public DbSet<Location> Locations => Set<Location>();
    public DbSet<StockBalance> StockBalances => Set<StockBalance>();
    public DbSet<Supplier> Suppliers => Set<Supplier>();
    public DbSet<Quotation> Quotations => Set<Quotation>();
    public DbSet<Danfe> Danfes => Set<Danfe>();
    public DbSet<DailyConsumption> DailyConsumptions => Set<DailyConsumption>();
    public DbSet<MonthlyConsumption> MonthlyConsumptions => Set<MonthlyConsumption>();
    public DbSet<ConsumptionImportRecord> ConsumptionImports => Set<ConsumptionImportRecord>();
    public DbSet<AbcClassificationResult> AbcClassificationResults => Set<AbcClassificationResult>();

    public DbSet<MonthlyItemPrice> MonthlyItemPrices => Set<MonthlyItemPrice>();
    public DbSet<FinancialImportRecord> FinancialImports => Set<FinancialImportRecord>();

    public DbSet<StockEntry> StockEntries => Set<StockEntry>();
    public DbSet<StockEntryImport> StockEntryImports => Set<StockEntryImport>();
    public DbSet<StockSnapshot> StockSnapshots => Set<StockSnapshot>();
    public DbSet<ItemFamilyLink> ItemFamilyLinks => Set<ItemFamilyLink>();
    public DbSet<ItemStockLink> ItemStockLinks => Set<ItemStockLink>();
    public DbSet<SectorConsumption> SectorConsumptions => Set<SectorConsumption>();
    public DbSet<ItemClassification> ItemClassifications => Set<ItemClassification>();
    public DbSet<ReplenishmentPick> ReplenishmentPicks => Set<ReplenishmentPick>();
    public DbSet<UserFeature> UserFeatures => Set<UserFeature>();
    public DbSet<UserLocation> UserLocations => Set<UserLocation>();
    public DbSet<UserProductType> UserProductTypes => Set<UserProductType>();
    public DbSet<AccessAudit> AccessAudits => Set<AccessAudit>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        InvoiceMapping.Configure(modelBuilder);
        StockAlertMapping.Configure(modelBuilder);
        DeliveryMapping.Configure(modelBuilder);
        ProductCatalogMapping.Configure(modelBuilder);
        AccessMapping.Configure(modelBuilder);
        FilterByAccess(modelBuilder);
        modelBuilder.Entity<PurchaseRequest>(e =>
        {
            e.ToTable("purchase_requests");
            e.Property(r => r.Version).IsConcurrencyToken();
            e.Property(r => r.TransfersCheckedBy).HasMaxLength(256);
            e.HasMany(r => r.Stages).WithOne().HasForeignKey(s => s.RequestId);
        });
        modelBuilder.Entity<PurchaseRequestSolicitation>(e =>
        {
            e.ToTable("purchase_request_solicitations");
            e.HasKey(s => new { s.RequestId, s.SolicitationId });
            e.HasOne<PurchaseRequest>().WithMany().HasForeignKey(s => s.RequestId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<PurchaseSolicitation>().WithMany().HasForeignKey(s => s.SolicitationId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<PurchaseStage>(e =>
        {
            e.ToTable("purchase_stages");
            e.HasKey(s => new { s.RequestId, s.Section });
            e.Property(s => s.Policy).HasColumnType("jsonb");
            e.Property(s => s.Name).HasMaxLength(60);
        });
        modelBuilder.Entity<PurchaseLine>(e =>
        {
            e.ToTable("purchase_lines");
            e.HasKey(l => new { l.RequestId, l.ItemId });
            e.HasIndex(l => new { l.RequestId, l.Section });
            e.HasOne<PurchaseRequest>().WithMany().HasForeignKey(l => l.RequestId);
            e.HasOne<Item>().WithMany().HasForeignKey(l => l.ItemId).OnDelete(DeleteBehavior.Restrict);
            e.Property(l => l.Evidence).HasColumnType("jsonb");
            e.Property(l => l.Sectors).HasMaxLength(500);
        });
        modelBuilder.Entity<PurchaseMemory>(e =>
        {
            e.ToTable("purchase_memories");
            e.HasKey(m => new { m.RequestId, m.ItemId });
            e.HasOne<PurchaseLine>().WithOne().HasForeignKey<PurchaseMemory>(m => new { m.RequestId, m.ItemId });
            e.Property(m => m.Snapshot).HasColumnType("jsonb");
        });
        modelBuilder.Entity<PurchaseOrder>(e =>
        {
            e.ToTable("purchase_orders", t =>
            {
                t.HasCheckConstraint("CK_purchase_orders_quantity", "\"Quantity\" > 0");
                t.HasCheckConstraint("CK_purchase_orders_promise", "\"PromisedOn\" >= \"IssuedOn\"");
                t.HasCheckConstraint("CK_purchase_orders_emergency", "NOT \"Emergency\" OR \"EmergencyReason\" IS NOT NULL");
            });
            e.Property(o => o.Number).HasMaxLength(50).IsRequired();
            e.Property(o => o.Supplier).HasMaxLength(255).IsRequired();
            e.Property(o => o.Quantity).HasPrecision(18, 3);
            e.Property(o => o.EmergencyReason).HasMaxLength(60);
            e.Property(o => o.Note).HasMaxLength(500);
            e.Property(o => o.CreatedBy).HasMaxLength(256).IsRequired();
            e.HasIndex(o => new { o.Number, o.ItemId }).IsUnique();
            e.HasIndex(o => o.ItemId);
            e.HasOne<Item>().WithMany().HasForeignKey(o => o.ItemId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<PurchaseRequest>().WithMany().HasForeignKey(o => o.RequestId).OnDelete(DeleteBehavior.SetNull);
        });
        modelBuilder.Entity<StockPositionImport>(e =>
        {
            e.ToTable("stock_position_imports");
            e.Property(i => i.SourceFileName).HasMaxLength(255).IsRequired();
            e.Property(i => i.ImportedBy).HasMaxLength(256).IsRequired();
            e.Property(i => i.Total).HasPrecision(18, 2);
            e.HasIndex(i => i.PositionDate).IsUnique();
            e.HasMany(i => i.Lines).WithOne().HasForeignKey(l => l.ImportId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<StockPositionLine>(e =>
        {
            e.ToTable("stock_position_lines");
            e.Property(l => l.Code).HasMaxLength(50).IsRequired();
            e.Property(l => l.Name).HasMaxLength(500).IsRequired();
            e.Property(l => l.StockCode).HasMaxLength(50).IsRequired();
            e.Property(l => l.Unit).HasMaxLength(100);
            e.Property(l => l.Species).HasMaxLength(200);
            e.Property(l => l.Class).HasMaxLength(200);
            e.Property(l => l.Subclass).HasMaxLength(200);
            foreach (var p in new[] { nameof(StockPositionLine.Minimum), nameof(StockPositionLine.Maximum), nameof(StockPositionLine.ReorderPoint),
                nameof(StockPositionLine.Quantity), nameof(StockPositionLine.AverageCost), nameof(StockPositionLine.Value) })
                e.Property(p).HasPrecision(18, 4);
            e.HasIndex(l => new { l.ImportId, l.Code, l.StockCode }).IsUnique();
            e.HasIndex(l => l.ItemId);
            e.HasOne<Item>().WithMany().HasForeignKey(l => l.ItemId).OnDelete(DeleteBehavior.SetNull);
        });
        modelBuilder.Entity<KitType>(e =>
        {
            e.ToTable("kit_types");
            e.Property(k => k.Name).HasMaxLength(120).IsRequired();
            e.Property(k => k.ConfirmedBy).HasMaxLength(256).IsRequired();
            e.HasIndex(k => k.Name).IsUnique();
            e.HasMany(k => k.Components).WithOne().HasForeignKey(c => c.KitTypeId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(k => k.Locations).WithOne().HasForeignKey(l => l.KitTypeId).OnDelete(DeleteBehavior.SetNull);
        });
        modelBuilder.Entity<KitComponent>(e =>
        {
            e.ToTable("kit_components", t => t.HasCheckConstraint("CK_kit_components_quantity", "\"Quantity\" > 0"));
            e.HasKey(c => new { c.KitTypeId, c.ItemId });
            e.Property(c => c.Quantity).HasPrecision(18, 3);
            e.HasOne<Item>().WithMany().HasForeignKey(c => c.ItemId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<ItemStockLink>(e =>
        {
            // Estoques vinculados ao produto; o padrão continua em item_catalog_settings.
            e.ToTable("item_stock_links");
            e.HasKey(l => new { l.ItemId, l.LocationId });
            e.HasIndex(l => l.LocationId);
            e.HasOne<Item>().WithMany().HasForeignKey(l => l.ItemId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Location>().WithMany().HasForeignKey(l => l.LocationId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<ReplenishmentPick>(e =>
        {
            // Separações da reposição: valem até a próxima importação do espelho (ver docs/reposicao.md).
            e.ToTable("replenishment_picks");
            e.HasKey(p => p.Id);
            e.HasIndex(p => p.At);
            e.HasIndex(p => new { p.ItemId, p.Destination, p.Source });
            e.Property(p => p.Destination).HasMaxLength(4);
            e.Property(p => p.Source).HasMaxLength(4);
            e.Property(p => p.Unit).HasMaxLength(100);
            e.Property(p => p.Quantity).HasPrecision(18, 3);
            e.Property(p => p.Actor).HasMaxLength(256);
            e.HasOne<Item>().WithMany().HasForeignKey(p => p.ItemId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(p => p.Lots).WithOne().HasForeignKey(l => l.PickId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<ReplenishmentPickLot>(e =>
        {
            e.ToTable("replenishment_pick_lots");
            e.HasKey(l => new { l.PickId, l.BatchNumber });
            e.Property(l => l.BatchNumber).HasMaxLength(100);
            e.Property(l => l.Quantity).HasPrecision(18, 3);
        });
        modelBuilder.Entity<ItemFamilyLink>(e =>
        {
            // Um par por filho e mestre guarda a decisão; no máximo um mestre confirmado por filho.
            e.ToTable("item_family_links", t => t.HasCheckConstraint("CK_item_family_links_distinct", "\"ItemId\" <> \"MasterItemId\""));
            e.HasKey(l => new { l.ItemId, l.MasterItemId });
            e.HasIndex(l => l.ItemId).IsUnique().HasFilter("\"Status\" = 1").HasDatabaseName("IX_item_family_links_confirmed_child");
            e.HasIndex(l => l.MasterItemId);
            e.Property(l => l.Status).HasConversion<int>();
            e.Property(l => l.DecidedBy).HasMaxLength(256).IsRequired();
            e.HasOne<Item>().WithMany().HasForeignKey(l => l.ItemId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Item>().WithMany().HasForeignKey(l => l.MasterItemId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<PurchaseProduct>(e =>
        {
            e.ToTable("purchase_products");
            e.HasKey(p => p.ItemId);
            e.HasOne<Item>().WithOne().HasForeignKey<PurchaseProduct>(p => p.ItemId);
        });

        modelBuilder.Entity<ItemCriticalityChange>(entity =>
        {
            entity.ToTable("item_criticality_changes", table =>
                table.HasCheckConstraint("CK_item_criticality_changes_class", "\"Criticality\" IN ('X', 'Y', 'Z')"));
            entity.HasKey(c => new { c.ItemId, c.Version });
            entity.Property(c => c.Criticality).HasConversion<string>().HasMaxLength(1);
            entity.Property(c => c.PreviousCriticality).HasConversion<string>().HasMaxLength(1);
            entity.Property(c => c.Reason).HasMaxLength(500);
            entity.HasOne<Item>().WithMany(i => i.CriticalityChanges).HasForeignKey(c => c.ItemId);
        });

        modelBuilder.Entity<SectorConsumption>(e =>
        {
            e.ToTable("sector_consumptions", t => t.HasCheckConstraint("CK_sector_consumptions_month", "EXTRACT(DAY FROM \"ReferenceMonth\") = 1"));
            e.HasKey(c => new { c.ReferenceMonth, c.ProductCode, c.SectorCode });
            e.HasIndex(c => c.ProductCode);
            e.Property(c => c.ProductCode).HasMaxLength(50);
            e.Property(c => c.SectorCode).HasMaxLength(20);
            e.Property(c => c.SectorName).HasMaxLength(200).IsRequired();
            e.Property(c => c.Quantity).HasPrecision(18, 6);
            e.Property(c => c.Value).HasPrecision(18, 6);
        });
        modelBuilder.Entity<MonthlyItemPrice>(entity =>
        {
            entity.ToTable("monthly_item_prices", table =>
            {
                table.HasCheckConstraint("CK_monthly_item_prices_price", "\"UnitPurchasePrice\" IS NULL OR \"UnitPurchasePrice\" >= 0");
                table.HasCheckConstraint("CK_monthly_item_prices_month", "EXTRACT(DAY FROM \"ReferenceMonth\") = 1");
            });
            entity.HasKey(p => p.Id);
            entity.Property(p => p.ProductCode).HasMaxLength(50).IsRequired();
            entity.Property(p => p.ReferenceMonth).HasColumnType("date");
            entity.Property(p => p.UnitPurchasePrice).HasPrecision(18, 6);
            entity.HasIndex(p => new { p.ProductCode, p.ReferenceMonth }).IsUnique();
        });
        modelBuilder.Entity<FinancialImportRecord>(entity =>
        {
            entity.ToTable("financial_imports");
            entity.HasKey(p => p.Id);
            entity.Property(p => p.SourceFileName).HasMaxLength(255).IsRequired();
            entity.Property(p => p.ReferenceMonth).HasColumnType("date");
            entity.HasIndex(p => p.ImportedAt);
        });

        modelBuilder.Entity<Supplier>(entity =>
        {
            entity.ToTable("suppliers");
            entity.HasKey(supplier => supplier.Id);
            entity.Property(supplier => supplier.Id).ValueGeneratedOnAdd();

            entity.Property(supplier => supplier.Name)
                .HasMaxLength(255)
                .IsRequired();
            entity.Property(supplier => supplier.Cnpj)
                .HasMaxLength(14)
                .IsRequired(false);
            entity.Property(supplier => supplier.Observations)
                .HasMaxLength(255);

            entity.HasIndex(supplier => supplier.Cnpj)
                .IsUnique()
                .HasFilter("\"Cnpj\" IS NOT NULL");

            entity.HasMany(supplier => supplier.Danfes)
                .WithOne(danfe => danfe.Supplier)
                .HasForeignKey(danfe => danfe.SupplierId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Quotation>(entity =>
        {
            entity.ToTable("quotations");
            entity.HasKey(quotation => quotation.Id);
            entity.Property(quotation => quotation.Id).ValueGeneratedOnAdd();

            entity.Property(quotation => quotation.QuotationNumber)
                .HasMaxLength(50)
                .IsRequired();

            entity.HasIndex(quotation => quotation.QuotationNumber)
                .IsUnique();

            entity.HasMany(quotation => quotation.Danfes)
                .WithOne(danfe => danfe.Quotation)
                .HasForeignKey(danfe => danfe.QuotationId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Danfe>(entity =>
        {
            entity.ToTable("danfes");
            entity.HasKey(danfe => danfe.Id);
            entity.Property(danfe => danfe.Id).ValueGeneratedOnAdd();

            entity.Property(danfe => danfe.DanfeNumber)
                .HasMaxLength(255)
                .IsRequired();
            entity.Property(danfe => danfe.Value)
                .HasPrecision(18, 2);
            entity.Property(danfe => danfe.UserReceiver)
                .HasMaxLength(255);
            entity.Property(danfe => danfe.ReceivedAt)
                .HasColumnType("date");
            entity.Property(danfe => danfe.PaymentDueAt)
                .HasColumnType("date");

            entity.HasIndex(danfe => danfe.SupplierId);
            entity.HasIndex(danfe => danfe.QuotationId);
        });

        modelBuilder.Entity<ApplicationUser>(entity =>
        {
            entity.Property(user => user.Name)
                .HasMaxLength(255)
                .IsRequired();
            entity.Property(user => user.AvatarDataUrl)
                .HasColumnType("text");
        });

        modelBuilder.Entity<StockEntryImport>(entity =>
        {
            entity.ToTable("stock_entry_imports");
            entity.Property(r => r.SourceFileName).HasMaxLength(255);
            entity.HasIndex(r => r.ReferenceMonth);
        });

        modelBuilder.Entity<StockEntry>(entity =>
        {
            entity.ToTable("stock_entries");
            entity.HasIndex(e => e.EntryDate);
            entity.HasOne(e => e.Item).WithMany().HasForeignKey(e => e.ItemId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<StockEntryImport>().WithMany().HasForeignKey(e => e.ImportId);
        });

        modelBuilder.Entity<Item>(entity =>
        {
            entity.ToTable("items");
            entity.HasKey(item => item.Id);

            entity.Property(item => item.Code)
                .HasMaxLength(50)
                .IsRequired();
            entity.Property(item => item.Name)
                .HasMaxLength(255)
                .IsRequired();
            entity.Property(item => item.Unit)
                .HasMaxLength(100)
                .IsRequired();

            entity.HasIndex(item => item.Code)
                .IsUnique();

            entity.HasMany(item => item.Batches)
                .WithOne(batch => batch.Item)
                .HasForeignKey(batch => batch.ItemId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasMany(item => item.StockBalances)
                .WithOne(balance => balance.Item)
                .HasForeignKey(balance => balance.ItemId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<LocationStockCheck>(e =>
        {
            e.ToTable("location_stock_checks");
            e.HasIndex(c => new { c.StockCode, c.Day, c.ItemId });
            e.Property(c => c.StockCode).HasMaxLength(4);
            e.Property(c => c.Book).HasPrecision(24, 3);
            e.Property(c => c.Counted).HasPrecision(24, 3);
            e.HasOne<Item>().WithMany().HasForeignKey(c => c.ItemId);
        });
        modelBuilder.Entity<StockSnapshot>(entity =>
        {
            entity.ToTable("stock_snapshots");
            // O número do lote é único por item (batches), portanto identifica o lote dentro do dia e do estoque.
            entity.HasKey(s => new { s.Day, s.LocationId, s.ItemId, s.BatchNumber });
            entity.HasIndex(s => new { s.ItemId, s.Day });
            entity.Property(s => s.BatchNumber).HasMaxLength(100);
            entity.Property(s => s.Unit).HasMaxLength(100);
            entity.Property(s => s.Quantity).HasPrecision(18, 3);
            entity.HasOne<Item>().WithMany().HasForeignKey(s => s.ItemId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Location>().WithMany().HasForeignKey(s => s.LocationId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<InventoryPosition>(entity =>
        {
            entity.ToTable("inventory_positions");
            entity.Property(p => p.PriceFactor).HasPrecision(18, 6).HasDefaultValue(1m);
            entity.Property(p => p.CapturedUnit).HasMaxLength(100);
            entity.HasKey(p => new { p.Month, p.LocationId, p.ItemId });
            entity.HasOne(p => p.Item).WithMany().HasForeignKey(p => p.ItemId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Location>().WithMany().HasForeignKey(p => p.LocationId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<StockExportRule>(entity =>
        {
            entity.ToTable("stock_export_rules");
            entity.HasKey(r => r.ItemId);
            entity.HasOne<Item>().WithOne().HasForeignKey<StockExportRule>(r => r.ItemId);
            entity.HasOne<Location>().WithMany().HasForeignKey(r => r.MinimumLocationId).OnDelete(DeleteBehavior.Restrict);
            entity.Property(r => r.SourceUnit).HasMaxLength(100);
            entity.Property(r => r.TargetUnit).HasMaxLength(100);
            entity.Property(r => r.PriceFactor).HasPrecision(18, 6).HasDefaultValue(1m);
            entity.Property(r => r.Factor).HasPrecision(18, 6);
            entity.Property(r => r.Minimum).HasPrecision(18, 3);
        });
        modelBuilder.Entity<ItemCatalogSettings>(entity =>
        {
            entity.ToTable("item_catalog_settings", table =>
            {
                table.HasCheckConstraint("CK_item_catalog_settings_volume", "\"MillilitersPerPackage\" > 0");
                table.HasCheckConstraint("CK_item_catalog_settings_restock", "\"Restock\" BETWEEN 0 AND 2");
            });
            entity.Property(s => s.Restock).HasDefaultValue(RestockMode.Automatic);
            entity.HasKey(s => s.ItemId);
            entity.HasOne<Item>().WithOne(i => i.CatalogSettings).HasForeignKey<ItemCatalogSettings>(s => s.ItemId);
            entity.HasOne<Location>().WithMany().HasForeignKey(s => s.DefaultLocationId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Batch>(entity =>
        {
            entity.ToTable("batches");
            entity.HasKey(batch => batch.Id);

            entity.Property(batch => batch.BatchNumber)
                .HasMaxLength(100)
                .IsRequired();

            entity.HasIndex(batch => new { batch.ItemId, batch.BatchNumber })
                .IsUnique();

            entity.HasMany(batch => batch.StockBalances)
                .WithOne(balance => balance.Batch)
                .HasForeignKey(balance => balance.BatchId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Location>(entity =>
        {
            entity.ToTable("locations");
            entity.HasKey(location => location.Id);

            entity.Property(location => location.Code)
                .HasMaxLength(50)
                .IsRequired();
            entity.Property(location => location.Name)
                .HasMaxLength(255)
                .IsRequired();

            entity.HasIndex(location => location.Code)
                .IsUnique();

            entity.HasMany(location => location.StockBalances)
                .WithOne(balance => balance.Location)
                .HasForeignKey(balance => balance.LocationId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<StockBalance>(entity =>
        {
            entity.ToTable("stock_balances");
            entity.HasKey(balance => balance.Id);

            entity.Property(balance => balance.Quantity)
                .HasPrecision(18, 3);

            entity.HasIndex(balance => new { balance.ItemId, balance.BatchId, balance.LocationId })
                .IsUnique();
        });

        modelBuilder.Entity<DailyConsumption>(entity =>
        {
            entity.ToTable("daily_consumptions");
            entity.HasKey(consumption => consumption.Id);
            entity.Property(consumption => consumption.Id).ValueGeneratedOnAdd();
            entity.Property(consumption => consumption.Date).HasColumnType("date");
            entity.Property(consumption => consumption.Quantity).HasPrecision(18, 3);

            entity.HasIndex(consumption => new { consumption.ItemId, consumption.Date })
                .IsUnique();

            entity.HasOne(consumption => consumption.Item)
                .WithMany(item => item.DailyConsumptions)
                .HasForeignKey(consumption => consumption.ItemId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<MonthlyConsumption>(entity =>
        {
            entity.ToTable("monthly_consumptions", table =>
            {
                table.HasCheckConstraint(
                    "CK_monthly_consumptions_year",
                    "\"Year\" BETWEEN 1 AND 9999");
                table.HasCheckConstraint(
                    "CK_monthly_consumptions_month",
                    "\"Month\" BETWEEN 1 AND 12");
                table.HasCheckConstraint(
                    "CK_monthly_consumptions_recorded_days",
                    "\"RecordedDays\" BETWEEN 0 AND 31");
                table.HasCheckConstraint(
                    "CK_monthly_consumptions_unit_purchase_price",
                    "\"UnitPurchasePrice\" IS NULL OR \"UnitPurchasePrice\" >= 0");
            });
            entity.HasKey(consumption => consumption.Id);
            entity.Property(consumption => consumption.Id).ValueGeneratedOnAdd();
            entity.Property(consumption => consumption.TotalQuantity).HasPrecision(18, 3);
            entity.Property(consumption => consumption.AverageDailyConsumption).HasPrecision(18, 6);
            entity.Property(consumption => consumption.UnitPurchasePrice).HasPrecision(18, 6);

            entity.HasIndex(consumption => new { consumption.ItemId, consumption.Year, consumption.Month })
                .IsUnique();

            entity.HasOne(consumption => consumption.Item)
                .WithMany(item => item.MonthlyConsumptions)
                .HasForeignKey(consumption => consumption.ItemId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ConsumptionImportRecord>(entity =>
        {
            entity.ToTable("consumption_imports");
            entity.HasKey(import => import.Id);
            entity.Property(import => import.ReferenceMonth).HasColumnType("date");
            entity.Property(import => import.RecordedThrough).HasColumnType("date");
            entity.Property(import => import.SourceFileName).HasMaxLength(255).IsRequired();
            entity.HasIndex(import => new { import.ReferenceMonth, import.ImportedAt });
        });

        modelBuilder.Entity<AbcClassificationResult>(entity =>
        {
            entity.ToTable("abc_classification_results", table =>
            {
                table.HasCheckConstraint(
                    "CK_abc_classification_results_analysis_id",
                    "\"AnalysisId\" <> '00000000-0000-0000-0000-000000000000'::uuid");
                table.HasCheckConstraint(
                    "CK_abc_classification_results_period",
                    "\"EndDate\" >= \"StartDate\"");
                table.HasCheckConstraint(
                    "CK_abc_classification_results_consumption_value",
                    "\"ConsumptionValue\" >= 0");
                table.HasCheckConstraint(
                    "CK_abc_classification_results_accumulated_percentage",
                    "\"AccumulatedPercentage\" BETWEEN 0 AND 100");
                table.HasCheckConstraint(
                    "CK_abc_classification_results_classification",
                    "\"Classification\" IN (0, 1, 2)");
            });
            entity.HasKey(result => result.Id);
            entity.Property(result => result.Id).ValueGeneratedOnAdd();
            entity.Property(result => result.AnalysisId).HasColumnType("uuid");
            entity.Property(result => result.StartDate).HasColumnType("date");
            entity.Property(result => result.EndDate).HasColumnType("date");
            entity.Property(result => result.ConsumptionValue).HasPrecision(18, 4);
            entity.Property(result => result.AccumulatedPercentage).HasPrecision(7, 4);
            entity.Property(result => result.Classification).HasConversion<int>();

            entity.HasIndex(result => new { result.AnalysisId, result.ItemId })
                .IsUnique();
            entity.HasIndex(result => new { result.StartDate, result.EndDate });

            entity.HasOne(result => result.Item)
                .WithMany(item => item.AbcClassificationResults)
                .HasForeignKey(result => result.ItemId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}
