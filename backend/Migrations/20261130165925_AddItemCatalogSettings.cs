using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fiora.Migrations
{
    /// <inheritdoc />
    public partial class AddItemCatalogSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "item_catalog_settings",
                columns: table => new
                {
                    ItemId = table.Column<int>(type: "integer", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    DefaultLocationId = table.Column<int>(type: "integer", nullable: true),
                    MillilitersPerPackage = table.Column<decimal>(type: "numeric", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_item_catalog_settings", x => x.ItemId);
                    table.CheckConstraint("CK_item_catalog_settings_volume", "\"MillilitersPerPackage\" > 0");
                    table.ForeignKey(
                        name: "FK_item_catalog_settings_items_ItemId",
                        column: x => x.ItemId,
                        principalTable: "items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_item_catalog_settings_locations_DefaultLocationId",
                        column: x => x.DefaultLocationId,
                        principalTable: "locations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_item_catalog_settings_DefaultLocationId",
                table: "item_catalog_settings",
                column: "DefaultLocationId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "item_catalog_settings");
        }
    }
}
