using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fiora.Migrations
{
    /// <inheritdoc />
    public partial class AddItemCriticalityHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "item_criticality_changes",
                columns: table => new
                {
                    ItemId = table.Column<int>(type: "integer", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    PreviousCriticality = table.Column<string>(type: "character varying(1)", maxLength: 1, nullable: true),
                    Criticality = table.Column<string>(type: "character varying(1)", maxLength: 1, nullable: true),
                    ChangedByUserId = table.Column<string>(type: "text", nullable: false),
                    ChangedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_item_criticality_changes", x => new { x.ItemId, x.Version });
                    table.CheckConstraint("CK_item_criticality_changes_class", "\"Criticality\" IN ('X', 'Y', 'Z')");
                    table.ForeignKey(
                        name: "FK_item_criticality_changes_items_ItemId",
                        column: x => x.ItemId,
                        principalTable: "items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "item_criticality_changes");
        }
    }
}
