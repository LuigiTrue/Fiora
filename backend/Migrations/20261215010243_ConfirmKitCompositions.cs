using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Fiora.Migrations
{
    /// <inheritdoc />
    public partial class ConfirmKitCompositions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "KitTypeId",
                table: "locations",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "kit_types",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    ConfirmedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ConfirmedBy = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_kit_types", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "kit_components",
                columns: table => new
                {
                    KitTypeId = table.Column<int>(type: "integer", nullable: false),
                    ItemId = table.Column<int>(type: "integer", nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_kit_components", x => new { x.KitTypeId, x.ItemId });
                    table.CheckConstraint("CK_kit_components_quantity", "\"Quantity\" > 0");
                    table.ForeignKey(
                        name: "FK_kit_components_items_ItemId",
                        column: x => x.ItemId,
                        principalTable: "items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_kit_components_kit_types_KitTypeId",
                        column: x => x.KitTypeId,
                        principalTable: "kit_types",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_locations_KitTypeId",
                table: "locations",
                column: "KitTypeId");

            migrationBuilder.CreateIndex(
                name: "IX_kit_components_ItemId",
                table: "kit_components",
                column: "ItemId");

            migrationBuilder.CreateIndex(
                name: "IX_kit_types_Name",
                table: "kit_types",
                column: "Name",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_locations_kit_types_KitTypeId",
                table: "locations",
                column: "KitTypeId",
                principalTable: "kit_types",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_locations_kit_types_KitTypeId",
                table: "locations");

            migrationBuilder.DropTable(
                name: "kit_components");

            migrationBuilder.DropTable(
                name: "kit_types");

            migrationBuilder.DropIndex(
                name: "IX_locations_KitTypeId",
                table: "locations");

            migrationBuilder.DropColumn(
                name: "KitTypeId",
                table: "locations");
        }
    }
}
