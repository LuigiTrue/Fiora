using Microsoft.EntityFrameworkCore;
using Fiora.Domain.Entities;

namespace Fiora.Data;

internal static class StockAlertMapping
{
    public static void Configure(ModelBuilder model)
    {
        var dismissal = model.Entity<CriticalDismissal>().ToTable("critical_dismissals");
        dismissal.Property(x => x.Reason).HasMaxLength(200);
        dismissal.Property(x => x.DismissedBy).HasMaxLength(256).IsRequired();
        dismissal.Property(x => x.RestoredBy).HasMaxLength(256);
        dismissal.HasIndex(x => new { x.ItemId, x.ReturnsOn });
        dismissal.HasOne<Item>().WithMany().HasForeignKey(x => x.ItemId).OnDelete(DeleteBehavior.Cascade);
        var index = model.Entity<IpcaIndex>();
        index.ToTable("ipca_indexes", t => t.HasCheckConstraint("CK_ipca_indexes_month", "EXTRACT(DAY FROM \"Month\") = 1"));
        index.HasKey(x => x.Month);
        index.Property(x => x.Variation).HasPrecision(8, 4);
        var settings = model.Entity<StockAlertSettings>();
        settings.ToTable("stock_alert_settings", t =>
        {
            t.HasCheckConstraint("CK_stock_alert_settings_single", "\"Id\" = 1");
            t.HasCheckConstraint("CK_stock_alert_settings_limits", "\"CoverageDays\" > 0 AND \"PriceIncrease\" >= 0");
        });
        settings.Property(x => x.Id).ValueGeneratedNever();
        settings.Property(x => x.PriceIncrease).HasPrecision(6, 1);
        settings.Property(x => x.UpdatedBy).HasMaxLength(256);
    }
}
