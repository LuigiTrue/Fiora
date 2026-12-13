using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fiora.Migrations
{
    /// <inheritdoc />
    public partial class CaptureDailyStockSnapshots : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "stock_snapshots",
                columns: table => new
                {
                    Day = table.Column<DateOnly>(type: "date", nullable: false),
                    LocationId = table.Column<int>(type: "integer", nullable: false),
                    ItemId = table.Column<int>(type: "integer", nullable: false),
                    BatchNumber = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Validity = table.Column<DateOnly>(type: "date", nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    Unit = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    CapturedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stock_snapshots", x => new { x.Day, x.LocationId, x.ItemId, x.BatchNumber });
                    table.ForeignKey(
                        name: "FK_stock_snapshots_items_ItemId",
                        column: x => x.ItemId,
                        principalTable: "items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_snapshots_locations_LocationId",
                        column: x => x.LocationId,
                        principalTable: "locations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_stock_snapshots_ItemId_Day",
                table: "stock_snapshots",
                columns: new[] { "ItemId", "Day" });

            migrationBuilder.CreateIndex(
                name: "IX_stock_snapshots_LocationId",
                table: "stock_snapshots",
                column: "LocationId");

            // Preserva a posição vigente como primeiro dia do histórico, na data de Brasília da última atualização.
            migrationBuilder.Sql("""
                INSERT INTO stock_snapshots ("Day", "LocationId", "ItemId", "BatchNumber", "Validity", "Quantity", "Unit", "CapturedAt")
                SELECT (m.at AT TIME ZONE 'America/Sao_Paulo')::date, b."LocationId", b."ItemId", t."BatchNumber",
                       (t."Validity" AT TIME ZONE 'UTC')::date, SUM(b."Quantity"), i."Unit", m.at
                FROM stock_balances b
                JOIN batches t ON t."Id" = b."BatchId"
                JOIN items i ON i."Id" = b."ItemId"
                CROSS JOIN (SELECT MAX("UpdatedAt") AS at FROM stock_balances) m
                WHERE m.at IS NOT NULL
                GROUP BY m.at, b."LocationId", b."ItemId", t."BatchNumber", t."Validity", i."Unit";
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "stock_snapshots");
        }
    }
}
