using Microsoft.EntityFrameworkCore;
using Fiora.Domain.Entities;

namespace Fiora.Data;

internal static class ProductCatalogMapping
{
    private static readonly DateTimeOffset Created = new(2026, 12, 23, 0, 0, 0, TimeSpan.Zero);
    private const string System = "sistema";

    public static void Configure(ModelBuilder model)
    {
        // Os nomes abaixo são só o ponto de partida: quem administra pode mudá-los. Não edite estas linhas para renomear,
        // porque a migration gerada passaria por cima do que foi escrito na tela.
        var type = model.Entity<CatalogType>();
        type.ToTable("product_types", t => t.HasCheckConstraint("CK_product_types_kind", "\"Kind\" BETWEEN 0 AND 2"));
        type.Property(x => x.Name).HasMaxLength(60);
        type.Property(x => x.Key).HasMaxLength(60);
        type.Property(x => x.UpdatedBy).HasMaxLength(256);
        type.HasIndex(x => x.Key).IsUnique();
        type.HasData(Type(ProductKind.Medication, "Medicamento", "MEDICAMENTO"), Type(ProductKind.Solution, "Soro", "SORO"),
            Type(ProductKind.Material, "Material", "MATERIAL"));

        var group = model.Entity<CatalogSpeciesGroup>();
        group.ToTable("species_groups");
        group.Property(x => x.Name).HasMaxLength(60);
        group.Property(x => x.Key).HasMaxLength(60);
        group.Property(x => x.UpdatedBy).HasMaxLength(256);
        group.HasIndex(x => x.Key).IsUnique();
        group.HasData(Group(1, "Controle", "CONTROLE"), Group(2, "Segurança", "SEGURANCA"),
            Group(3, "Classe terapêutica", "CLASSE TERAPEUTICA"), Group(4, "Mecanismo de ação", "MECANISMO DE ACAO"));

        var species = model.Entity<CatalogSpecies>();
        species.ToTable("product_species");
        species.Property(x => x.Name).HasMaxLength(60);
        species.Property(x => x.Key).HasMaxLength(60);
        species.Property(x => x.UpdatedBy).HasMaxLength(256);
        species.HasIndex(x => x.Key).IsUnique();
        species.HasOne<CatalogSpeciesGroup>().WithMany().HasForeignKey(x => x.GroupId).OnDelete(DeleteBehavior.Restrict);
        species.HasData(Species(ProductSpecies.Controlled, "Controlado", "CONTROLADO", 1, replenished: false),
            Species(ProductSpecies.Antibiotic, "Antibiótico", "ANTIBIOTICO", 3), Species(ProductSpecies.Antifungal, "Antifúngico", "ANTIFUNGICO", 3),
            Species(ProductSpecies.Antiviral, "Antiviral", "ANTIVIRAL", 3), Species(ProductSpecies.HighAlert, "Alta vigilância", "ALTA VIGILANCIA", 2));

        var classification = model.Entity<ItemClassification>();
        // Tipo (medicamento, soro, material) e espécie definidos em Configurações → Tipos de produto.
        classification.ToTable("item_classifications");
        classification.HasKey(c => c.ItemId);
        classification.Property(c => c.UpdatedBy).HasMaxLength(256);
        classification.HasOne<Item>().WithOne().HasForeignKey<ItemClassification>(c => c.ItemId).OnDelete(DeleteBehavior.Cascade);
        classification.HasOne<CatalogType>().WithMany().HasForeignKey(c => c.TypeId).OnDelete(DeleteBehavior.Restrict);
        classification.HasMany(c => c.SpeciesLinks).WithOne().HasForeignKey(l => l.ItemId).OnDelete(DeleteBehavior.Cascade);

        var link = model.Entity<ItemSpecies>();
        link.ToTable("item_species");
        link.HasKey(l => new { l.ItemId, l.SpeciesId });
        link.HasIndex(l => l.SpeciesId);
        link.HasOne<CatalogSpecies>().WithMany().HasForeignKey(l => l.SpeciesId).OnDelete(DeleteBehavior.Restrict);
    }

    private static CatalogType Type(ProductKind kind, string name, string key) =>
        new() { Id = CatalogType.IdOf(kind), Name = name, Key = key, Kind = kind, UpdatedAt = Created, UpdatedBy = System };
    private static CatalogSpeciesGroup Group(int id, string name, string key) =>
        new() { Id = id, Name = name, Key = key, Order = id, UpdatedAt = Created, UpdatedBy = System };
    private static CatalogSpecies Species(ProductSpecies species, string name, string key, int group, bool replenished = true) =>
        new() { Id = CatalogSpecies.IdOf(species), Name = name, Key = key, GroupId = group, InReplenishment = replenished, UpdatedAt = Created, UpdatedBy = System };
}
