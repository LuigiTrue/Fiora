using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Fiora.Migrations
{
    /// <inheritdoc />
    public partial class SeparateMonthlyPrices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "financial_imports",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ReferenceMonth = table.Column<DateOnly>(type: "date", nullable: false),
                    SourceFileName = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    ImportedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_financial_imports", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "monthly_item_prices",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ProductCode = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    ReferenceMonth = table.Column<DateOnly>(type: "date", nullable: false),
                    UnitPurchasePrice = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_monthly_item_prices", x => x.Id);
                    table.CheckConstraint("CK_monthly_item_prices_month", "EXTRACT(DAY FROM \"ReferenceMonth\") = 1");
                    table.CheckConstraint("CK_monthly_item_prices_price", "\"UnitPurchasePrice\" IS NULL OR \"UnitPurchasePrice\" >= 0");
                });

            migrationBuilder.CreateIndex(
                name: "IX_financial_imports_ImportedAt",
                table: "financial_imports",
                column: "ImportedAt");

            migrationBuilder.CreateIndex(
                name: "IX_monthly_item_prices_ProductCode_ReferenceMonth",
                table: "monthly_item_prices",
                columns: new[] { "ProductCode", "ReferenceMonth" },
                unique: true);

            // Preserve every existing monthly price, including an explicitly unavailable value.
            migrationBuilder.Sql("""
                INSERT INTO monthly_item_prices ("ProductCode", "ReferenceMonth", "UnitPurchasePrice")
                SELECT i."Code", make_date(m."Year", m."Month", 1), m."UnitPurchasePrice"
                FROM monthly_consumptions m
                JOIN items i ON i."Id" = m."ItemId";
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "financial_imports");

            migrationBuilder.DropTable(
                name: "monthly_item_prices");
        }
    }
}
