using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fiora.Migrations
{
    /// <inheritdoc />
    public partial class AddPurchaseRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "purchase_products",
                columns: table => new
                {
                    ItemId = table.Column<int>(type: "integer", nullable: false),
                    Section = table.Column<int>(type: "integer", nullable: true),
                    Pack = table.Column<decimal>(type: "numeric", nullable: true),
                    Minimum = table.Column<decimal>(type: "numeric", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_purchase_products", x => x.ItemId);
                    table.ForeignKey(
                        name: "FK_purchase_products_items_ItemId",
                        column: x => x.ItemId,
                        principalTable: "items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "purchase_requests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Description = table.Column<string>(type: "text", nullable: false),
                    Owner = table.Column<string>(type: "text", nullable: false),
                    Notes = table.Column<string>(type: "text", nullable: false),
                    Reference = table.Column<DateOnly>(type: "date", nullable: false),
                    Created = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Complete = table.Column<bool>(type: "boolean", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_purchase_requests", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "purchase_lines",
                columns: table => new
                {
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    ItemId = table.Column<int>(type: "integer", nullable: false),
                    Section = table.Column<int>(type: "integer", nullable: false),
                    Code = table.Column<string>(type: "text", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    Unit = table.Column<string>(type: "text", nullable: false),
                    Demand = table.Column<decimal>(type: "numeric", nullable: true),
                    Stock = table.Column<decimal>(type: "numeric", nullable: true),
                    Incoming = table.Column<decimal>(type: "numeric", nullable: true),
                    Suggested = table.Column<decimal>(type: "numeric", nullable: true),
                    Approved = table.Column<decimal>(type: "numeric", nullable: true),
                    Price = table.Column<decimal>(type: "numeric", nullable: true),
                    Shortage = table.Column<DateOnly>(type: "date", nullable: true),
                    Critical = table.Column<bool>(type: "boolean", nullable: false),
                    Limited = table.Column<bool>(type: "boolean", nullable: false),
                    Recheck = table.Column<bool>(type: "boolean", nullable: false),
                    Reason = table.Column<string>(type: "text", nullable: true),
                    BeforeAdjustment = table.Column<decimal>(type: "numeric", nullable: true),
                    Evidence = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_purchase_lines", x => new { x.RequestId, x.ItemId });
                    table.ForeignKey(
                        name: "FK_purchase_lines_items_ItemId",
                        column: x => x.ItemId,
                        principalTable: "items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_purchase_lines_purchase_requests_RequestId",
                        column: x => x.RequestId,
                        principalTable: "purchase_requests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "purchase_stages",
                columns: table => new
                {
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    Section = table.Column<int>(type: "integer", nullable: false),
                    Policy = table.Column<string>(type: "jsonb", nullable: false),
                    Generated = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Complete = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_purchase_stages", x => new { x.RequestId, x.Section });
                    table.ForeignKey(
                        name: "FK_purchase_stages_purchase_requests_RequestId",
                        column: x => x.RequestId,
                        principalTable: "purchase_requests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "purchase_memories",
                columns: table => new
                {
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    ItemId = table.Column<int>(type: "integer", nullable: false),
                    Snapshot = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_purchase_memories", x => new { x.RequestId, x.ItemId });
                    table.ForeignKey(
                        name: "FK_purchase_memories_purchase_lines_RequestId_ItemId",
                        columns: x => new { x.RequestId, x.ItemId },
                        principalTable: "purchase_lines",
                        principalColumns: new[] { "RequestId", "ItemId" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_purchase_lines_ItemId",
                table: "purchase_lines",
                column: "ItemId");

            migrationBuilder.CreateIndex(
                name: "IX_purchase_lines_RequestId_Section",
                table: "purchase_lines",
                columns: new[] { "RequestId", "Section" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "purchase_memories");

            migrationBuilder.DropTable(
                name: "purchase_products");

            migrationBuilder.DropTable(
                name: "purchase_stages");

            migrationBuilder.DropTable(
                name: "purchase_lines");

            migrationBuilder.DropTable(
                name: "purchase_requests");
        }
    }
}
