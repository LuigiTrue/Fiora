using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Fiora.Migrations
{
    /// <inheritdoc />
    public partial class TrackInvoiceProcessing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<int>(
                name: "QuotationId",
                table: "danfes",
                type: "integer",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "integer");

            migrationBuilder.AddColumn<string>(
                name: "AccessKey",
                table: "danfes",
                type: "character varying(44)",
                maxLength: 44,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Attachments",
                table: "danfes",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "AttemptedAt",
                table: "danfes",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Contract",
                table: "danfes",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "FirstForward",
                table: "danfes",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FiscalState",
                table: "danfes",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "HasSlip",
                table: "danfes",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "Issued",
                table: "danfes",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "LastForward",
                table: "danfes",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LocalPdf",
                table: "danfes",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Operation",
                table: "danfes",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Origin",
                table: "danfes",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "Paid",
                table: "danfes",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PaymentMode",
                table: "danfes",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProtectedFacts",
                table: "danfes",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "QuoteState",
                table: "danfes",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Revision",
                table: "danfes",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "Series",
                table: "danfes",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SigningId",
                table: "danfes",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "SigningSandbox",
                table: "danfes",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SyncError",
                table: "danfes",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "SyncedAt",
                table: "danfes",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TrelloId",
                table: "danfes",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TrelloList",
                table: "danfes",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TrelloStage",
                table: "danfes",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TrelloUrl",
                table: "danfes",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "invoice_events",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    DanfeId = table.Column<int>(type: "integer", nullable: false),
                    Kind = table.Column<string>(type: "text", nullable: false),
                    Source = table.Column<string>(type: "text", nullable: false),
                    Author = table.Column<string>(type: "text", nullable: false),
                    Detail = table.Column<string>(type: "text", nullable: false),
                    Created = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Day = table.Column<DateOnly>(type: "date", nullable: false),
                    ExternalId = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_invoice_events", x => x.Id);
                    table.ForeignKey(
                        name: "FK_invoice_events_danfes_DanfeId",
                        column: x => x.DanfeId,
                        principalTable: "danfes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "invoice_issues",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    DanfeId = table.Column<int>(type: "integer", nullable: false),
                    Kind = table.Column<string>(type: "text", nullable: false),
                    Description = table.Column<string>(type: "text", nullable: false),
                    State = table.Column<string>(type: "text", nullable: false),
                    Evidence = table.Column<string>(type: "text", nullable: false),
                    Source = table.Column<string>(type: "text", nullable: false),
                    Identified = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Resolved = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Resolver = table.Column<string>(type: "text", nullable: true),
                    Notes = table.Column<string>(type: "text", nullable: true),
                    Reviewed = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_invoice_issues", x => x.Id);
                    table.ForeignKey(
                        name: "FK_invoice_issues_danfes_DanfeId",
                        column: x => x.DanfeId,
                        principalTable: "danfes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "invoice_parts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    DanfeId = table.Column<int>(type: "integer", nullable: false),
                    Due = table.Column<DateOnly>(type: "date", nullable: true),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    Paid = table.Column<DateOnly>(type: "date", nullable: true),
                    Source = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_invoice_parts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_invoice_parts_danfes_DanfeId",
                        column: x => x.DanfeId,
                        principalTable: "danfes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "invoice_settings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false),
                    Critical = table.Column<int>(type: "integer", nullable: false),
                    High = table.Column<int>(type: "integer", nullable: false),
                    Moderate = table.Column<int>(type: "integer", nullable: false),
                    ListStages = table.Column<string>(type: "text", nullable: false),
                    Success = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastTry = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Failure = table.Column<string>(type: "text", nullable: true),
                    Revision = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_invoice_settings", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_danfes_AccessKey",
                table: "danfes",
                column: "AccessKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_danfes_AttemptedAt",
                table: "danfes",
                column: "AttemptedAt");

            migrationBuilder.CreateIndex(
                name: "IX_danfes_Issued",
                table: "danfes",
                column: "Issued");

            migrationBuilder.CreateIndex(
                name: "IX_danfes_LastForward",
                table: "danfes",
                column: "LastForward");

            migrationBuilder.CreateIndex(
                name: "IX_danfes_SupplierId_DanfeNumber_Series",
                table: "danfes",
                columns: new[] { "SupplierId", "DanfeNumber", "Series" });

            migrationBuilder.CreateIndex(
                name: "IX_danfes_TrelloId",
                table: "danfes",
                column: "TrelloId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_invoice_events_DanfeId_ExternalId",
                table: "invoice_events",
                columns: new[] { "DanfeId", "ExternalId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_invoice_events_Kind_Day",
                table: "invoice_events",
                columns: new[] { "Kind", "Day" });

            migrationBuilder.CreateIndex(
                name: "IX_invoice_issues_DanfeId_Kind",
                table: "invoice_issues",
                columns: new[] { "DanfeId", "Kind" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_invoice_parts_DanfeId_Paid_Due",
                table: "invoice_parts",
                columns: new[] { "DanfeId", "Paid", "Due" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "invoice_events");

            migrationBuilder.DropTable(
                name: "invoice_issues");

            migrationBuilder.DropTable(
                name: "invoice_parts");

            migrationBuilder.DropTable(
                name: "invoice_settings");

            migrationBuilder.DropIndex(
                name: "IX_danfes_AccessKey",
                table: "danfes");

            migrationBuilder.DropIndex(
                name: "IX_danfes_AttemptedAt",
                table: "danfes");

            migrationBuilder.DropIndex(
                name: "IX_danfes_Issued",
                table: "danfes");

            migrationBuilder.DropIndex(
                name: "IX_danfes_LastForward",
                table: "danfes");

            migrationBuilder.DropIndex(
                name: "IX_danfes_SupplierId_DanfeNumber_Series",
                table: "danfes");

            migrationBuilder.DropIndex(
                name: "IX_danfes_TrelloId",
                table: "danfes");

            migrationBuilder.DropColumn(
                name: "AccessKey",
                table: "danfes");

            migrationBuilder.DropColumn(
                name: "Attachments",
                table: "danfes");

            migrationBuilder.DropColumn(
                name: "AttemptedAt",
                table: "danfes");

            migrationBuilder.DropColumn(
                name: "Contract",
                table: "danfes");

            migrationBuilder.DropColumn(
                name: "FirstForward",
                table: "danfes");

            migrationBuilder.DropColumn(
                name: "FiscalState",
                table: "danfes");

            migrationBuilder.DropColumn(
                name: "HasSlip",
                table: "danfes");

            migrationBuilder.DropColumn(
                name: "Issued",
                table: "danfes");

            migrationBuilder.DropColumn(
                name: "LastForward",
                table: "danfes");

            migrationBuilder.DropColumn(
                name: "LocalPdf",
                table: "danfes");

            migrationBuilder.DropColumn(
                name: "Operation",
                table: "danfes");

            migrationBuilder.DropColumn(
                name: "Origin",
                table: "danfes");

            migrationBuilder.DropColumn(
                name: "Paid",
                table: "danfes");

            migrationBuilder.DropColumn(
                name: "PaymentMode",
                table: "danfes");

            migrationBuilder.DropColumn(
                name: "ProtectedFacts",
                table: "danfes");

            migrationBuilder.DropColumn(
                name: "QuoteState",
                table: "danfes");

            migrationBuilder.DropColumn(
                name: "Revision",
                table: "danfes");

            migrationBuilder.DropColumn(
                name: "Series",
                table: "danfes");

            migrationBuilder.DropColumn(
                name: "SigningId",
                table: "danfes");

            migrationBuilder.DropColumn(
                name: "SigningSandbox",
                table: "danfes");

            migrationBuilder.DropColumn(
                name: "SyncError",
                table: "danfes");

            migrationBuilder.DropColumn(
                name: "SyncedAt",
                table: "danfes");

            migrationBuilder.DropColumn(
                name: "TrelloId",
                table: "danfes");

            migrationBuilder.DropColumn(
                name: "TrelloList",
                table: "danfes");

            migrationBuilder.DropColumn(
                name: "TrelloStage",
                table: "danfes");

            migrationBuilder.DropColumn(
                name: "TrelloUrl",
                table: "danfes");

            migrationBuilder.AlterColumn<int>(
                name: "QuotationId",
                table: "danfes",
                type: "integer",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "integer",
                oldNullable: true);
        }
    }
}
