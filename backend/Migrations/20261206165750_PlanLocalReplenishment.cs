using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fiora.Migrations
{
    /// <inheritdoc />
    public partial class PlanLocalReplenishment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "DirectTo997",
                table: "stock_export_rules",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "LocationOnly",
                table: "item_catalog_settings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "location_stock_checks",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    StockCode = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                    ItemId = table.Column<int>(type: "integer", nullable: false),
                    Day = table.Column<DateOnly>(type: "date", nullable: false),
                    Book = table.Column<decimal>(type: "numeric(24,3)", precision: 24, scale: 3, nullable: false),
                    Counted = table.Column<decimal>(type: "numeric(24,3)", precision: 24, scale: 3, nullable: false),
                    Unit = table.Column<string>(type: "text", nullable: false),
                    Actor = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_location_stock_checks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_location_stock_checks_items_ItemId",
                        column: x => x.ItemId,
                        principalTable: "items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_location_stock_checks_ItemId",
                table: "location_stock_checks",
                column: "ItemId");

            migrationBuilder.CreateIndex(
                name: "IX_location_stock_checks_StockCode_Day_ItemId",
                table: "location_stock_checks",
                columns: new[] { "StockCode", "Day", "ItemId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "location_stock_checks");

            migrationBuilder.DropColumn(
                name: "DirectTo997",
                table: "stock_export_rules");

            migrationBuilder.DropColumn(
                name: "LocationOnly",
                table: "item_catalog_settings");
        }
    }
}
