using Microsoft.EntityFrameworkCore;
using Fiora.Domain.Entities;

namespace Fiora.Data;

internal static class InvoiceMapping
{
    public static void Configure(ModelBuilder model)
    {
        var nf = model.Entity<Danfe>();
        nf.Property(n => n.Revision).IsConcurrencyToken();
        nf.Property(n => n.AccessKey).HasMaxLength(44);
        nf.HasIndex(n => n.AccessKey).IsUnique();
        nf.HasIndex(n => n.TrelloId).IsUnique();
        nf.HasIndex(n => new { n.SupplierId, n.DanfeNumber, n.Series });
        nf.HasIndex(n => n.Issued);
        nf.HasIndex(n => n.AttemptedAt);
        nf.HasIndex(n => n.LastForward);
        nf.HasMany(n => n.Parts).WithOne().HasForeignKey(x => x.DanfeId);
        nf.HasMany(n => n.Issues).WithOne().HasForeignKey(x => x.DanfeId);
        nf.HasMany(n => n.Events).WithOne().HasForeignKey(x => x.DanfeId);
        var part = model.Entity<InvoicePart>().ToTable("invoice_parts");
        part.Property(x => x.Amount).HasPrecision(18, 2);
        part.HasIndex(x => new { x.DanfeId, x.Paid, x.Due });
        model.Entity<InvoiceIssue>().ToTable("invoice_issues").HasIndex(x => new { x.DanfeId, x.Kind }).IsUnique();
        var events = model.Entity<InvoiceEvent>().ToTable("invoice_events");
        events.HasIndex(x => new { x.DanfeId, x.ExternalId }).IsUnique();
        events.HasIndex(x => new { x.Kind, x.Day });
        var products = model.Entity<InvoiceProduct>();
        products.ToTable("invoice_products", t => t.HasCheckConstraint("CK_invoice_products_quantity", "\"Quantity\" > 0"));
        products.Property(x => x.Quantity).HasPrecision(18, 3);
        products.Property(x => x.OrderNumber).HasMaxLength(50);
        products.Property(x => x.CreatedBy).HasMaxLength(256).IsRequired();
        products.HasIndex(x => x.DanfeId);
        products.HasIndex(x => new { x.ItemId, x.ReceivedOn });
        products.HasOne<Danfe>().WithMany().HasForeignKey(x => x.DanfeId).OnDelete(DeleteBehavior.Cascade);
        products.HasOne<Item>().WithMany().HasForeignKey(x => x.ItemId).OnDelete(DeleteBehavior.Restrict);
        var options = model.Entity<InvoiceSettings>().ToTable("invoice_settings");
        options.Property(x => x.Id).ValueGeneratedNever();
        options.Property(x => x.Revision).IsConcurrencyToken();
    }
}
