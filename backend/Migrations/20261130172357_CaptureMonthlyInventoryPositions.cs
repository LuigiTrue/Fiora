using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fiora.Migrations
{
    /// <inheritdoc />
    public partial class CaptureMonthlyInventoryPositions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "MaximumStock",
                table: "item_catalog_settings",
                type: "numeric",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "inventory_positions",
                columns: table => new
                {
                    Month = table.Column<DateOnly>(type: "date", nullable: false),
                    ItemId = table.Column<int>(type: "integer", nullable: false),
                    LocationId = table.Column<int>(type: "integer", nullable: false),
                    CapturedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_inventory_positions", x => new { x.Month, x.LocationId, x.ItemId });
                    table.ForeignKey(
                        name: "FK_inventory_positions_items_ItemId",
                        column: x => x.ItemId,
                        principalTable: "items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_inventory_positions_locations_LocationId",
                        column: x => x.LocationId,
                        principalTable: "locations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_inventory_positions_ItemId",
                table: "inventory_positions",
                column: "ItemId");

            migrationBuilder.CreateIndex(
                name: "IX_inventory_positions_LocationId",
                table: "inventory_positions",
                column: "LocationId");

            // Preserve the single position available before history was introduced, dated by the mirror.
            migrationBuilder.Sql("""
                INSERT INTO inventory_positions ("Month", "ItemId", "LocationId", "CapturedAt", "Quantity")
                SELECT date_trunc('month', stamp AT TIME ZONE 'America/Sao_Paulo')::date,
                       "ItemId", "LocationId", stamp, sum("Quantity")
                FROM stock_balances CROSS JOIN (SELECT max("UpdatedAt") AS stamp FROM stock_balances) AS latest
                GROUP BY stamp, "ItemId", "LocationId"
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "inventory_positions");

            migrationBuilder.DropColumn(
                name: "MaximumStock",
                table: "item_catalog_settings");
        }
    }
}
