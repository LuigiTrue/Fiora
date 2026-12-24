using Microsoft.EntityFrameworkCore;
using Fiora.Domain.Entities;

namespace Fiora.Data;

/// <summary>Permissões por usuário e o registro das mudanças. Ver docs/acesso.md.</summary>
internal static class AccessMapping
{
    public static void Configure(ModelBuilder model)
    {
        model.Entity<ApplicationUser>().Property(u => u.MustChangePassword).HasDefaultValue(false);
        model.Entity<UserFeature>(e =>
        {
            e.ToTable("user_features");
            e.HasKey(f => new { f.UserId, f.Feature });
            e.Property(f => f.Feature).HasConversion<string>().HasMaxLength(40);
            e.HasOne<ApplicationUser>().WithMany().HasForeignKey(f => f.UserId).OnDelete(DeleteBehavior.Cascade);
        });
        model.Entity<UserLocation>(e =>
        {
            e.ToTable("user_locations");
            e.HasKey(l => new { l.UserId, l.LocationId });
            e.HasIndex(l => l.LocationId);
            e.HasOne<ApplicationUser>().WithMany().HasForeignKey(l => l.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Location>().WithMany().HasForeignKey(l => l.LocationId).OnDelete(DeleteBehavior.Cascade);
        });
        model.Entity<UserProductType>(e =>
        {
            e.ToTable("user_product_types");
            e.HasKey(t => new { t.UserId, t.TypeId });
            e.HasIndex(t => t.TypeId);
            e.HasOne<ApplicationUser>().WithMany().HasForeignKey(t => t.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<CatalogType>().WithMany().HasForeignKey(t => t.TypeId).OnDelete(DeleteBehavior.Cascade);
        });
        model.Entity<AccessAudit>(e =>
        {
            // Sem chave estrangeira: o registro guarda os nomes da época e não muda com o cadastro.
            e.ToTable("access_audits");
            e.Property(a => a.ActorId).HasMaxLength(450);
            e.Property(a => a.Actor).HasMaxLength(256).IsRequired();
            e.Property(a => a.TargetId).HasMaxLength(450).IsRequired();
            e.Property(a => a.Target).HasMaxLength(256).IsRequired();
            e.Property(a => a.Action).HasConversion<string>().HasMaxLength(30);
            e.Property(a => a.Before).HasColumnType("jsonb");
            e.Property(a => a.After).HasColumnType("jsonb");
            e.HasIndex(a => new { a.TargetId, a.Id });
        });
    }
}
