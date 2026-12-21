using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Fiora.Migrations
{
    /// <inheritdoc />
    public partial class AddStockAlerts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "critical_dismissals",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ItemId = table.Column<int>(type: "integer", nullable: false),
                    Reason = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    DismissedBy = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    DismissedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ReturnsOn = table.Column<DateOnly>(type: "date", nullable: false),
                    RestoredBy = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    RestoredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_critical_dismissals", x => x.Id);
                    table.ForeignKey(
                        name: "FK_critical_dismissals_items_ItemId",
                        column: x => x.ItemId,
                        principalTable: "items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ipca_indexes",
                columns: table => new
                {
                    Month = table.Column<DateOnly>(type: "date", nullable: false),
                    Variation = table.Column<decimal>(type: "numeric(8,4)", precision: 8, scale: 4, nullable: false),
                    FetchedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ipca_indexes", x => x.Month);
                    table.CheckConstraint("CK_ipca_indexes_month", "EXTRACT(DAY FROM \"Month\") = 1");
                });

            migrationBuilder.CreateTable(
                name: "stock_alert_settings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false),
                    CoverageDays = table.Column<int>(type: "integer", nullable: false),
                    PriceIncrease = table.Column<decimal>(type: "numeric(6,1)", precision: 6, scale: 1, nullable: false),
                    UpdatedBy = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stock_alert_settings", x => x.Id);
                    table.CheckConstraint("CK_stock_alert_settings_limits", "\"CoverageDays\" > 0 AND \"PriceIncrease\" >= 0");
                    table.CheckConstraint("CK_stock_alert_settings_single", "\"Id\" = 1");
                });

            migrationBuilder.CreateIndex(
                name: "IX_critical_dismissals_ItemId_ReturnsOn",
                table: "critical_dismissals",
                columns: new[] { "ItemId", "ReturnsOn" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "critical_dismissals");

            migrationBuilder.DropTable(
                name: "ipca_indexes");

            migrationBuilder.DropTable(
                name: "stock_alert_settings");
        }
    }
}
