using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fiora.Migrations
{
    /// <inheritdoc />
    public partial class ConfigureStockExport : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "stock_export_rules",
                columns: table => new
                {
                    ItemId = table.Column<int>(type: "integer", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    SourceUnit = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    TargetUnit = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Factor = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    MinimumLocationId = table.Column<int>(type: "integer", nullable: true),
                    Minimum = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stock_export_rules", x => x.ItemId);
                    table.ForeignKey(
                        name: "FK_stock_export_rules_items_ItemId",
                        column: x => x.ItemId,
                        principalTable: "items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_stock_export_rules_locations_MinimumLocationId",
                        column: x => x.MinimumLocationId,
                        principalTable: "locations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_stock_export_rules_MinimumLocationId",
                table: "stock_export_rules",
                column: "MinimumLocationId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "stock_export_rules");
        }
    }
}
