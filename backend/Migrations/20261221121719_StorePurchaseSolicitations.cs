using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Fiora.Migrations
{
    /// <inheritdoc />
    public partial class StorePurchaseSolicitations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "purchase_solicitations",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Quotation = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: true),
                    IssuedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    Requester = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    Reason = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    MvStatus = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    Deadline = table.Column<DateOnly>(type: "date", nullable: true),
                    Total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    Source = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    FileId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    FileName = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    FileModified = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    FolderId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    FolderName = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    Pages = table.Column<int>(type: "integer", nullable: false),
                    Warning = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ReadBy = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    ReadAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ClosedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ClosedBy = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_purchase_solicitations", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "solicitation_folder_scans",
                columns: table => new
                {
                    FolderId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Quotation = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    ScannedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Found = table.Column<int>(type: "integer", nullable: false),
                    Error = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_solicitation_folder_scans", x => x.FolderId);
                });

            migrationBuilder.CreateTable(
                name: "purchase_solicitation_lines",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SolicitationId = table.Column<int>(type: "integer", nullable: false),
                    Position = table.Column<int>(type: "integer", nullable: false),
                    Code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Unit = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    Abc = table.Column<string>(type: "character varying(1)", maxLength: 1, nullable: true),
                    LastSupplier = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    LastPrice = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    LastPurchaseOn = table.Column<DateOnly>(type: "date", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_purchase_solicitation_lines", x => x.Id);
                    table.CheckConstraint("CK_purchase_solicitation_lines_quantity", "\"Quantity\" >= 0");
                    table.ForeignKey(
                        name: "FK_purchase_solicitation_lines_purchase_solicitations_Solicita~",
                        column: x => x.SolicitationId,
                        principalTable: "purchase_solicitations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "solicitation_receipts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SolicitationId = table.Column<int>(type: "integer", nullable: false),
                    LineId = table.Column<int>(type: "integer", nullable: true),
                    InvoiceKey = table.Column<string>(type: "character varying(44)", maxLength: 44, nullable: false),
                    InvoiceNumber = table.Column<string>(type: "character varying(9)", maxLength: 9, nullable: false),
                    Supplier = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    ProductCode = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Unit = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    Counted = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    SameUnit = table.Column<bool>(type: "boolean", nullable: false),
                    CheckedBy = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    CheckedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_solicitation_receipts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_solicitation_receipts_purchase_solicitation_lines_LineId",
                        column: x => x.LineId,
                        principalTable: "purchase_solicitation_lines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_solicitation_receipts_purchase_solicitations_SolicitationId",
                        column: x => x.SolicitationId,
                        principalTable: "purchase_solicitations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_purchase_solicitation_lines_SolicitationId_Position",
                table: "purchase_solicitation_lines",
                columns: new[] { "SolicitationId", "Position" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_purchase_solicitations_FolderId",
                table: "purchase_solicitations",
                column: "FolderId");

            migrationBuilder.CreateIndex(
                name: "IX_purchase_solicitations_Number",
                table: "purchase_solicitations",
                column: "Number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_purchase_solicitations_Quotation",
                table: "purchase_solicitations",
                column: "Quotation");

            migrationBuilder.CreateIndex(
                name: "IX_solicitation_folder_scans_ScannedAt",
                table: "solicitation_folder_scans",
                column: "ScannedAt");

            migrationBuilder.CreateIndex(
                name: "IX_solicitation_receipts_InvoiceKey",
                table: "solicitation_receipts",
                column: "InvoiceKey");

            migrationBuilder.CreateIndex(
                name: "IX_solicitation_receipts_LineId",
                table: "solicitation_receipts",
                column: "LineId");

            migrationBuilder.CreateIndex(
                name: "IX_solicitation_receipts_SolicitationId",
                table: "solicitation_receipts",
                column: "SolicitationId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "solicitation_folder_scans");

            migrationBuilder.DropTable(
                name: "solicitation_receipts");

            migrationBuilder.DropTable(
                name: "purchase_solicitation_lines");

            migrationBuilder.DropTable(
                name: "purchase_solicitations");
        }
    }
}
