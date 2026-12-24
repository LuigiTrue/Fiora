using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fiora.Migrations
{
    /// <summary>
    /// Só dados, e só inclusões: quem já usava o Fiora continua com o que o papel permitia, com todos os estoques e tipos de hoje
    /// liberados, até um administrador restringir. Vale também para usuários inativos, para a reativação não devolver um acesso
    /// vazio. Administradores não precisam de liberação, e quem não tem papel continua sem acesso. A importação do espelho de
    /// estoque, que o papel Consulta tinha, não é mantida: passou a exigir a funcionalidade de importar.
    /// </summary>
    public partial class GrantExistingUsers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE TEMPORARY TABLE granted_features ON COMMIT DROP AS
                WITH features("Position", "Feature", "Label", consulta, almoxarifado, farmacia) AS (VALUES
                    (1, 'OverviewView', 'Visão geral: Consultar', true, true, true),
                    (2, 'StockView', 'Itens em estoque: Consultar', true, true, true),
                    (3, 'StockEdit', 'Itens em estoque: Vincular famílias', false, true, true),
                    (4, 'AnalysisView', 'Análise de estoque: Consultar', true, true, true),
                    (5, 'AnalysisEdit', 'Análise de estoque: Retirar críticos', false, true, true),
                    (6, 'CriticalityView', 'Criticidade XYZ: Consultar', true, true, true),
                    (7, 'CriticalityEdit', 'Criticidade XYZ: Definir', false, false, true),
                    (8, 'ReplenishmentView', 'Reposição: Consultar', true, true, true),
                    (9, 'ReplenishmentEdit', 'Reposição: Registrar separações', false, true, true),
                    (10, 'CountsView', 'Contagens: Consultar', true, true, true),
                    (11, 'CountsEdit', 'Contagens: Registrar', false, true, true),
                    (12, 'PurchasingView', 'Pedidos de compras: Consultar', true, true, true),
                    (13, 'PurchasingEdit', 'Pedidos de compras: Criar e ajustar', false, true, true),
                    (14, 'PurchasingApprove', 'Pedidos de compras: Aprovar', false, true, true),
                    (15, 'SolicitationsView', 'Solicitações e entregas: Consultar', true, true, true),
                    (16, 'SolicitationsEdit', 'Solicitações e entregas: Alterar', false, true, true),
                    (17, 'InvoicesView', 'Notas fiscais: Consultar', false, true, true),
                    (18, 'InvoicesEdit', 'Notas fiscais: Alterar', false, true, true),
                    (19, 'ImportsView', 'Atualização de dados: Consultar', true, true, true),
                    (20, 'ImportsEdit', 'Atualização de dados: Importar', false, true, true),
                    (21, 'CatalogView', 'Cadastros: Consultar', true, true, true),
                    (22, 'CatalogEdit', 'Cadastros: Alterar', false, true, true)),
                people AS (
                    SELECT m."UserId", bool_or(r."Name" = 'Consulta') AS consulta, bool_or(r."Name" = 'Almoxarifado') AS almoxarifado,
                        bool_or(r."Name" = 'Farmacia') AS farmacia
                    FROM "AspNetUserRoles" m JOIN "AspNetRoles" r ON r."Id" = m."RoleId"
                    GROUP BY m."UserId"
                    HAVING NOT bool_or(r."Name" = 'Admin'))
                SELECT p."UserId", f."Position", f."Feature", f."Label" FROM people p JOIN features f
                    ON p.consulta AND f.consulta OR p.almoxarifado AND f.almoxarifado OR p.farmacia AND f.farmacia;

                INSERT INTO user_features ("UserId", "Feature") SELECT "UserId", "Feature" FROM granted_features;
                INSERT INTO user_locations ("UserId", "LocationId")
                SELECT u."UserId", l."Id" FROM (SELECT DISTINCT "UserId" FROM granted_features) u CROSS JOIN locations l;
                INSERT INTO user_product_types ("UserId", "TypeId")
                SELECT u."UserId", t."Id" FROM (SELECT DISTINCT "UserId" FROM granted_features) u CROSS JOIN product_types t;

                INSERT INTO access_audits ("At", "Actor", "TargetId", "Target", "Action", "After")
                SELECT now(), 'Migração do Fiora', u."Id", COALESCE(u."UserName", ''), 'AccessChanged', jsonb_build_object(
                    'features', (SELECT jsonb_agg(g."Label" ORDER BY g."Position") FROM granted_features g WHERE g."UserId" = u."Id"),
                    'stocks', (SELECT COALESCE(jsonb_agg(CASE WHEN l."Name" = l."Code" THEN l."Code" ELSE l."Code" || ' · ' || l."Name" END ORDER BY l."Code"), '[]'::jsonb) FROM locations l),
                    'types', (SELECT COALESCE(jsonb_agg(t."Name" ORDER BY t."Name"), '[]'::jsonb) FROM product_types t))
                FROM "AspNetUsers" u WHERE u."Id" IN (SELECT "UserId" FROM granted_features);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Nada a desfazer aqui: a volta da AddUserAccess remove as tabelas.
        }
    }
}
