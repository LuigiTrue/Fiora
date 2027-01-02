using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Fiora.Migrations
{
    /// <inheritdoc />
    public partial class RecordInvoiceEntries : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "invoice_entries",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    AccessKey = table.Column<string>(type: "character varying(44)", maxLength: 44, nullable: false),
                    InvoiceNumber = table.Column<string>(type: "character varying(9)", maxLength: 9, nullable: false),
                    EntryCode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    SolicitationNumber = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    RegisteredBy = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_invoice_entries", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "purchase_request_solicitations",
                columns: table => new
                {
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    SolicitationId = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_purchase_request_solicitations", x => new { x.RequestId, x.SolicitationId });
                    table.ForeignKey(
                        name: "FK_purchase_request_solicitations_purchase_requests_RequestId",
                        column: x => x.RequestId,
                        principalTable: "purchase_requests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_purchase_request_solicitations_purchase_solicitations_Solic~",
                        column: x => x.SolicitationId,
                        principalTable: "purchase_solicitations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_invoice_entries_AccessKey_SolicitationNumber",
                table: "invoice_entries",
                columns: new[] { "AccessKey", "SolicitationNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_invoice_entries_SolicitationNumber",
                table: "invoice_entries",
                column: "SolicitationNumber");

            migrationBuilder.CreateIndex(
                name: "IX_purchase_request_solicitations_SolicitationId",
                table: "purchase_request_solicitations",
                column: "SolicitationId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "invoice_entries");

            migrationBuilder.DropTable(
                name: "purchase_request_solicitations");
        }
    }
}
