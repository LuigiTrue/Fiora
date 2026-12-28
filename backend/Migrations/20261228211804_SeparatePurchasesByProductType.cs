using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fiora.Migrations
{
    /// <summary>
    /// Fim da categoria antiga do produto (items."ItemType"), que ninguém mantinha: o tipo do cadastro passa a separar o pedido de
    /// compras. As etapas dos pedidos que já existem ganham o nome da época e um número longe dos ids de tipo, para nenhum pedido
    /// mudar de conteúdo. A escolha manual de etapa (0 a 3) deixa de valer; a dos setores e da CME continua. Nenhum tipo é gravado
    /// aqui: tipo gravado define quem vê o produto, e isso é decisão da equipe.
    /// </summary>
    public partial class SeparatePurchasesByProductType : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Name",
                table: "purchase_stages",
                type: "character varying(60)",
                maxLength: 60,
                nullable: false,
                defaultValue: "");

            migrationBuilder.Sql("""
                UPDATE purchase_stages SET "Section" = "Section" + 1000000, "Name" =
                    (ARRAY['Medicamentos', 'Materiais', 'Higienização', 'Escritório', 'CME'])["Section" + 1]
                WHERE "Section" BETWEEN 0 AND 4;
                UPDATE purchase_lines SET "Section" = "Section" + 1000000 WHERE "Section" BETWEEN 0 AND 4;
                UPDATE purchase_products SET "Section" = NULL WHERE "Section" BETWEEN 0 AND 3;
                """);

            migrationBuilder.DropColumn(
                name: "ItemType",
                table: "items");
        }

        /// <summary>
        /// Volta à versão anterior sem as categorias, que não existem mais: todo produto fica com "uso não confirmado" (24). Nos
        /// pedidos separados por tipo, medicamento e soro voltam a Medicamentos e os demais, a Materiais.
        /// </summary>
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ItemType",
                table: "items",
                type: "integer",
                nullable: false,
                defaultValue: 24);

            migrationBuilder.Sql("""
                ALTER TABLE items ALTER COLUMN "ItemType" DROP DEFAULT;
                UPDATE purchase_lines l SET "Section" = CASE WHEN t."Kind" = 2 THEN 1000001 ELSE 1000000 END
                FROM product_types t WHERE t."Id" = l."Section" AND l."Section" < 1000000;
                INSERT INTO purchase_stages ("RequestId", "Section", "Name", "Policy", "Generated", "Complete")
                SELECT s."RequestId", CASE WHEN t."Kind" = 2 THEN 1000001 ELSE 1000000 END, '', (array_agg(s."Policy" ORDER BY s."Section"))[1],
                    CASE WHEN bool_and(s."Generated" IS NOT NULL) THEN min(s."Generated") END, bool_and(s."Complete")
                FROM purchase_stages s JOIN product_types t ON t."Id" = s."Section" WHERE s."Section" < 1000000 GROUP BY 1, 2
                ON CONFLICT DO NOTHING;
                DELETE FROM purchase_stages WHERE "Section" BETWEEN 0 AND 999999;
                UPDATE purchase_stages SET "Section" = "Section" - 1000000 WHERE "Section" >= 1000000;
                UPDATE purchase_lines SET "Section" = "Section" - 1000000 WHERE "Section" >= 1000000;
                """);

            migrationBuilder.DropColumn(
                name: "Name",
                table: "purchase_stages");
        }
    }
}
