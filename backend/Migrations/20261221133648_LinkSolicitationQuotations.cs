using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Fiora.Migrations
{
    /// <inheritdoc />
    public partial class LinkSolicitationQuotations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "purchase_solicitation_quotations",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SolicitationId = table.Column<int>(type: "integer", nullable: false),
                    Quotation = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    FolderId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    FolderName = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    FileId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    FileName = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    LinkedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_purchase_solicitation_quotations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_purchase_solicitation_quotations_purchase_solicitations_Sol~",
                        column: x => x.SolicitationId,
                        principalTable: "purchase_solicitations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "solicitation_file_scans",
                columns: table => new
                {
                    FileId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Modified = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    FolderId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Numbers = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Error = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    ScannedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_solicitation_file_scans", x => x.FileId);
                });

            migrationBuilder.CreateIndex(
                name: "IX_purchase_solicitation_quotations_Quotation",
                table: "purchase_solicitation_quotations",
                column: "Quotation");

            migrationBuilder.CreateIndex(
                name: "IX_purchase_solicitation_quotations_SolicitationId_Quotation",
                table: "purchase_solicitation_quotations",
                columns: new[] { "SolicitationId", "Quotation" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_solicitation_file_scans_FolderId",
                table: "solicitation_file_scans",
                column: "FolderId");

            // Solicitações já guardadas: a cotação que elas tinham vira a primeira ligação.
            migrationBuilder.Sql("""
                INSERT INTO purchase_solicitation_quotations ("SolicitationId", "Quotation", "FolderId", "FolderName", "FileId", "FileName", "LinkedAt")
                SELECT "Id", "Quotation", "FolderId", "FolderName", "FileId", "FileName", "ReadAt"
                FROM purchase_solicitations WHERE "Quotation" IS NOT NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "purchase_solicitation_quotations");

            migrationBuilder.DropTable(
                name: "solicitation_file_scans");
        }
    }
}
