using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Fiora.Migrations
{
    /// <inheritdoc />
    public partial class AddDeliveryTracking : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "RequesterCode",
                table: "purchase_solicitations",
                type: "character varying(6)",
                maxLength: 6,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "quotation_reports",
                columns: table => new
                {
                    Quotation = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    SolicitationNumber = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    FileId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    FileName = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    FileModified = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Error = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    ReadAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_quotation_reports", x => x.Quotation);
                });

            migrationBuilder.CreateTable(
                name: "solicitation_item_updates",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SolicitationId = table.Column<int>(type: "integer", nullable: false),
                    Code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Unit = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    Expected = table.Column<DateOnly>(type: "date", nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: true),
                    Supplier = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    Note = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    CreatedBy = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_solicitation_item_updates", x => x.Id);
                    table.CheckConstraint("CK_solicitation_item_updates_status", "\"Status\" IS NULL OR \"Status\" IN (0, 1, 3, 4)");
                    table.ForeignKey(
                        name: "FK_solicitation_item_updates_purchase_solicitations_Solicitati~",
                        column: x => x.SolicitationId,
                        principalTable: "purchase_solicitations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "quotation_offers",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Quotation = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    Code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Supplier = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    SupplierCnpj = table.Column<string>(type: "character varying(14)", maxLength: 14, nullable: true),
                    Quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: true),
                    UnitPrice = table.Column<decimal>(type: "numeric(18,5)", precision: 18, scale: 5, nullable: true),
                    ConfirmedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    TermDays = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_quotation_offers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_quotation_offers_quotation_reports_Quotation",
                        column: x => x.Quotation,
                        principalTable: "quotation_reports",
                        principalColumn: "Quotation",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_quotation_offers_Quotation",
                table: "quotation_offers",
                column: "Quotation");

            migrationBuilder.CreateIndex(
                name: "IX_quotation_reports_SolicitationNumber",
                table: "quotation_reports",
                column: "SolicitationNumber");

            migrationBuilder.CreateIndex(
                name: "IX_solicitation_item_updates_SolicitationId_Code_Unit_Version",
                table: "solicitation_item_updates",
                columns: new[] { "SolicitationId", "Code", "Unit", "Version" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "quotation_offers");

            migrationBuilder.DropTable(
                name: "solicitation_item_updates");

            migrationBuilder.DropTable(
                name: "quotation_reports");

            migrationBuilder.DropColumn(
                name: "RequesterCode",
                table: "purchase_solicitations");
        }
    }
}
