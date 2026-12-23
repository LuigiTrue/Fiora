using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Fiora.Migrations
{
    /// <inheritdoc />
    public partial class AddProductCatalog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "TypeId",
                table: "item_classifications",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Restock",
                table: "item_catalog_settings",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "product_types",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Key = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    Active = table.Column<bool>(type: "boolean", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedBy = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_product_types", x => x.Id);
                    table.CheckConstraint("CK_product_types_kind", "\"Kind\" BETWEEN 0 AND 2");
                });

            migrationBuilder.CreateTable(
                name: "species_groups",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Key = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Order = table.Column<int>(type: "integer", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedBy = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_species_groups", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "product_species",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Key = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    GroupId = table.Column<int>(type: "integer", nullable: true),
                    InReplenishment = table.Column<bool>(type: "boolean", nullable: false),
                    Active = table.Column<bool>(type: "boolean", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedBy = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_product_species", x => x.Id);
                    table.ForeignKey(
                        name: "FK_product_species_species_groups_GroupId",
                        column: x => x.GroupId,
                        principalTable: "species_groups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "item_species",
                columns: table => new
                {
                    ItemId = table.Column<int>(type: "integer", nullable: false),
                    SpeciesId = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_item_species", x => new { x.ItemId, x.SpeciesId });
                    table.ForeignKey(
                        name: "FK_item_species_item_classifications_ItemId",
                        column: x => x.ItemId,
                        principalTable: "item_classifications",
                        principalColumn: "ItemId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_item_species_product_species_SpeciesId",
                        column: x => x.SpeciesId,
                        principalTable: "product_species",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "product_types",
                columns: new[] { "Id", "Active", "Key", "Kind", "Name", "UpdatedAt", "UpdatedBy" },
                values: new object[,]
                {
                    { 1, true, "MEDICAMENTO", 0, "Medicamento", new DateTimeOffset(new DateTime(2026, 12, 23, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "sistema" },
                    { 2, true, "SORO", 1, "Soro", new DateTimeOffset(new DateTime(2026, 12, 23, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "sistema" },
                    { 3, true, "MATERIAL", 2, "Material", new DateTimeOffset(new DateTime(2026, 12, 23, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "sistema" }
                });

            migrationBuilder.InsertData(
                table: "species_groups",
                columns: new[] { "Id", "Key", "Name", "Order", "UpdatedAt", "UpdatedBy" },
                values: new object[,]
                {
                    { 1, "CONTROLE", "Controle", 1, new DateTimeOffset(new DateTime(2026, 12, 23, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "sistema" },
                    { 2, "SEGURANCA", "Segurança", 2, new DateTimeOffset(new DateTime(2026, 12, 23, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "sistema" },
                    { 3, "CLASSE TERAPEUTICA", "Classe terapêutica", 3, new DateTimeOffset(new DateTime(2026, 12, 23, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "sistema" },
                    { 4, "MECANISMO DE ACAO", "Mecanismo de ação", 4, new DateTimeOffset(new DateTime(2026, 12, 23, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "sistema" }
                });

            migrationBuilder.InsertData(
                table: "product_species",
                columns: new[] { "Id", "Active", "GroupId", "InReplenishment", "Key", "Name", "UpdatedAt", "UpdatedBy" },
                values: new object[,]
                {
                    { 1, true, 1, false, "CONTROLADO", "Controlado", new DateTimeOffset(new DateTime(2026, 12, 23, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "sistema" },
                    { 2, true, 3, true, "ANTIBIOTICO", "Antibiótico", new DateTimeOffset(new DateTime(2026, 12, 23, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "sistema" },
                    { 3, true, 3, true, "ANTIFUNGICO", "Antifúngico", new DateTimeOffset(new DateTime(2026, 12, 23, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "sistema" },
                    { 4, true, 3, true, "ANTIVIRAL", "Antiviral", new DateTimeOffset(new DateTime(2026, 12, 23, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "sistema" },
                    { 5, true, 2, true, "ALTA VIGILANCIA", "Alta vigilância", new DateTimeOffset(new DateTime(2026, 12, 23, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "sistema" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_item_classifications_TypeId",
                table: "item_classifications",
                column: "TypeId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_item_catalog_settings_restock",
                table: "item_catalog_settings",
                sql: "\"Restock\" BETWEEN 0 AND 2");

            migrationBuilder.CreateIndex(
                name: "IX_item_species_SpeciesId",
                table: "item_species",
                column: "SpeciesId");

            migrationBuilder.CreateIndex(
                name: "IX_product_species_GroupId",
                table: "product_species",
                column: "GroupId");

            migrationBuilder.CreateIndex(
                name: "IX_product_species_Key",
                table: "product_species",
                column: "Key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_product_types_Key",
                table: "product_types",
                column: "Key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_species_groups_Key",
                table: "species_groups",
                column: "Key",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_item_classifications_product_types_TypeId",
                table: "item_classifications",
                column: "TypeId",
                principalTable: "product_types",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            // Copia o que já foi gravado: os ids do sistema são o valor antigo mais 1. As colunas Kind e Species ficam como estão.
            migrationBuilder.Sql("""
                UPDATE item_classifications SET "TypeId" = "Kind" + 1;
                INSERT INTO item_species ("ItemId", "SpeciesId")
                SELECT "ItemId", "Species" + 1 FROM item_classifications WHERE "Species" IS NOT NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_item_classifications_product_types_TypeId",
                table: "item_classifications");

            migrationBuilder.DropTable(
                name: "item_species");

            migrationBuilder.DropTable(
                name: "product_types");

            migrationBuilder.DropTable(
                name: "product_species");

            migrationBuilder.DropTable(
                name: "species_groups");

            migrationBuilder.DropIndex(
                name: "IX_item_classifications_TypeId",
                table: "item_classifications");

            migrationBuilder.DropCheckConstraint(
                name: "CK_item_catalog_settings_restock",
                table: "item_catalog_settings");

            migrationBuilder.DropColumn(
                name: "TypeId",
                table: "item_classifications");

            migrationBuilder.DropColumn(
                name: "Restock",
                table: "item_catalog_settings");
        }
    }
}
