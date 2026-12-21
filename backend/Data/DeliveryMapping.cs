using Microsoft.EntityFrameworkCore;
using Fiora.Domain.Entities;

namespace Fiora.Data;

internal static class DeliveryMapping
{
    public static void Configure(ModelBuilder model)
    {
        var update = model.Entity<SolicitationItemUpdate>();
        update.ToTable("solicitation_item_updates", t =>
            t.HasCheckConstraint("CK_solicitation_item_updates_status", "\"Status\" IS NULL OR \"Status\" IN (0, 1, 3, 4)"));
        update.Property(x => x.Code).HasMaxLength(20).IsRequired();
        update.Property(x => x.Unit).HasMaxLength(60).IsRequired();
        update.Property(x => x.Status).HasConversion<int>();
        update.Property(x => x.Supplier).HasMaxLength(255);
        update.Property(x => x.Note).HasMaxLength(300);
        update.Property(x => x.CreatedBy).HasMaxLength(256).IsRequired();
        // Duas pessoas salvando o mesmo item ao mesmo tempo: a segunda recebe conflito em vez de apagar a primeira.
        update.HasIndex(x => new { x.SolicitationId, x.Code, x.Unit, x.Version }).IsUnique();
        update.HasOne<PurchaseSolicitation>().WithMany().HasForeignKey(x => x.SolicitationId).OnDelete(DeleteBehavior.Cascade);

        var report = model.Entity<QuotationReport>().ToTable("quotation_reports");
        report.HasKey(x => x.Quotation);
        report.Property(x => x.Quotation).HasMaxLength(7);
        report.Property(x => x.SolicitationNumber).HasMaxLength(20);
        report.Property(x => x.FileId).HasMaxLength(128);
        report.Property(x => x.FileName).HasMaxLength(255);
        report.Property(x => x.Error).HasMaxLength(300);
        report.HasIndex(x => x.SolicitationNumber);
        report.HasMany(x => x.Offers).WithOne().HasForeignKey(x => x.Quotation).OnDelete(DeleteBehavior.Cascade);
        var offer = model.Entity<QuotationOffer>().ToTable("quotation_offers");
        offer.Property(x => x.Quotation).HasMaxLength(7).IsRequired();
        offer.Property(x => x.Code).HasMaxLength(20).IsRequired();
        offer.Property(x => x.Supplier).HasMaxLength(255);
        offer.Property(x => x.SupplierCnpj).HasMaxLength(14);
        offer.Property(x => x.Quantity).HasPrecision(18, 3);
        offer.Property(x => x.UnitPrice).HasPrecision(18, 5);
        offer.HasIndex(x => x.Quotation);

        model.Entity<PurchaseSolicitation>().Property(x => x.RequesterCode).HasMaxLength(6);
    }
}
