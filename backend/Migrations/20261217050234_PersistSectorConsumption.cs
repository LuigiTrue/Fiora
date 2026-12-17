using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fiora.Migrations
{
    /// <inheritdoc />
    public partial class PersistSectorConsumption : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "sector_consumptions",
                columns: table => new
                {
                    ReferenceMonth = table.Column<DateOnly>(type: "date", nullable: false),
                    ProductCode = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    SectorCode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    SectorName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    Value = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sector_consumptions", x => new { x.ReferenceMonth, x.ProductCode, x.SectorCode });
                    table.CheckConstraint("CK_sector_consumptions_month", "EXTRACT(DAY FROM \"ReferenceMonth\") = 1");
                });

            migrationBuilder.CreateIndex(
                name: "IX_sector_consumptions_ProductCode",
                table: "sector_consumptions",
                column: "ProductCode");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "sector_consumptions");
        }
    }
}
