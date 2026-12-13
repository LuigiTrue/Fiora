using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fiora.Migrations
{
    /// <inheritdoc />
    public partial class CaptureStockValuation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "PriceFactor",
                table: "stock_export_rules",
                type: "numeric(18,6)",
                precision: 18,
                scale: 6,
                nullable: false,
                defaultValue: 1m);

            migrationBuilder.AddColumn<string>(
                name: "CapturedUnit",
                table: "inventory_positions",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PriceFactor",
                table: "inventory_positions",
                type: "numeric(18,6)",
                precision: 18,
                scale: 6,
                nullable: false,
                defaultValue: 1m);
            migrationBuilder.Sql("""
                UPDATE inventory_positions p SET "CapturedUnit" = i."Unit"
                FROM items i WHERE i."Id" = p."ItemId"
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PriceFactor",
                table: "stock_export_rules");

            migrationBuilder.DropColumn(
                name: "CapturedUnit",
                table: "inventory_positions");

            migrationBuilder.DropColumn(
                name: "PriceFactor",
                table: "inventory_positions");
        }
    }
}
