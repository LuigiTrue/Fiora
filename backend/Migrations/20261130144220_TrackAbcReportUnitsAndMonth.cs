using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fiora.Migrations
{
    /// <inheritdoc />
    public partial class TrackAbcReportUnitsAndMonth : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "ReportMonth",
                table: "monthly_item_prices",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReportUnit",
                table: "monthly_item_prices",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReportUnit",
                table: "monthly_consumptions",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ReportMonth",
                table: "monthly_item_prices");

            migrationBuilder.DropColumn(
                name: "ReportUnit",
                table: "monthly_item_prices");

            migrationBuilder.DropColumn(
                name: "ReportUnit",
                table: "monthly_consumptions");
        }
    }
}
