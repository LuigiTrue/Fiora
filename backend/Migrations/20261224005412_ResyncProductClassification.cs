using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fiora.Migrations
{
    /// <summary>
    /// Só dados. Em 23/12/2026, entre a cópia da AddProductCatalog e a troca de versão, a versão anterior continuou gravando
    /// tipo e espécie apenas nas colunas antigas. Aqui elas valem mais uma vez, a última: a partir desta versão a fonte são
    /// "TypeId" e item_species.
    /// </summary>
    public partial class ResyncProductClassification : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Até aqui cada produto tinha uma espécie só, a da coluna antiga: comparar com ela não apaga escolha de ninguém.
            migrationBuilder.Sql("""
                UPDATE item_classifications SET "TypeId" = "Kind" + 1 WHERE "TypeId" IS DISTINCT FROM "Kind" + 1;
                DELETE FROM item_species s USING item_classifications c
                WHERE c."ItemId" = s."ItemId" AND s."SpeciesId" IS DISTINCT FROM c."Species" + 1;
                INSERT INTO item_species ("ItemId", "SpeciesId")
                SELECT "ItemId", "Species" + 1 FROM item_classifications WHERE "Species" IS NOT NULL
                ON CONFLICT DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Nada a desfazer: as colunas antigas não mudaram.
        }
    }
}
