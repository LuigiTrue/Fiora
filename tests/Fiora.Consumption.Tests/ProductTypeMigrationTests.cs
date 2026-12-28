using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Fiora.Domain.Entities;
using Fiora.Models.Purchasing;
using Xunit;

namespace Fiora.Consumption.Tests;

/// <summary>Fim da categoria antiga: os pedidos que já existem continuam como estavam e nenhum tipo é gravado sozinho.</summary>
public sealed class ProductTypeMigrationTests(ConsumptionDatabase database) : IClassFixture<ConsumptionDatabase>
{
    private const string Previous = "20261224122941_GrantExistingUsers";

    [PostgresFact]
    public async Task ExistingRequestsKeepTheirStagesAndNoTypeIsSaved()
    {
        // Banco temporário desta classe, com nome sorteado; nunca o da aplicação.
        await using var db = database.CreateDbContext();
        await db.Database.EnsureDeletedAsync();
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(Previous);
        var request = Guid.NewGuid();
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO items("Id","Code","Name","Unit","IsActive","CreatedAt","ItemType")
            SELECT x, '000' || x, 'Produto ' || x, 'UN', true, now(), (ARRAY[6,7,11,12,20,17])[x] FROM generate_series(1, 6) x;
            INSERT INTO item_classifications("ItemId","Kind","TypeId","UpdatedAt","UpdatedBy") VALUES (1, 0, 1, now(), 'Compras');
            INSERT INTO purchase_products("ItemId","Section","Minimum") VALUES (1,0,0),(2,1,5),(3,2,0),(4,3,0),(5,4,0),(6,-2,0);
            """);
        await db.Database.ExecuteSqlAsync($$"""
            INSERT INTO purchase_requests("Id","Description","Owner","Notes","Reference","Created","Complete","Version") VALUES ({{request}},'Antigo','Compras','','2026-12-01',now(),false,3);
            INSERT INTO purchase_stages("RequestId","Section","Policy","Generated","Complete")
            SELECT {{request}}, x, '{"Safety": 2}', now(), x = 0 FROM generate_series(0, 4) x;
            INSERT INTO purchase_lines("RequestId","ItemId","Section","Code","Name","Unit","Evidence","Critical","Limited","Recheck","Approved")
            SELECT {{request}}, x, (ARRAY[0,1,2,3,-1,-2])[x], '000' || x, 'Produto ' || x, 'UN', '{}', false, false, false, 10 * x FROM generate_series(1, 6) x;
            """);

        await migrator.MigrateAsync();
        Assert.False(db.Database.HasPendingModelChanges());
        Assert.Equal(["Medicamentos", "Materiais", "Higienização", "Escritório", "CME"],
            await db.Set<PurchaseStage>().OrderBy(s => s.Section).Select(s => s.Name).ToListAsync());
        Assert.Equal(Enumerable.Range(Sections.FormerStage, 5), await db.Set<PurchaseStage>().OrderBy(s => s.Section).Select(s => s.Section).ToListAsync());
        Assert.Equal([(Sections.FormerStage, 10m), (Sections.FormerStage + 1, 20m), (Sections.FormerStage + 2, 30m), (Sections.FormerStage + 3, 40m), (-1, 50m), (-2, 60m)],
            (await db.Set<PurchaseLine>().OrderBy(l => l.ItemId).ToListAsync()).Select(l => (l.Section, l.Approved!.Value)));
        // A escolha manual de etapa sai; a do setor (CME e Nutrição) e os outros campos do produto continuam.
        Assert.Equal([null, null, null, null, 4, -2], await db.Set<PurchaseProduct>().OrderBy(p => p.ItemId).Select(p => p.Section).ToListAsync());
        Assert.Equal(5, (await db.Set<PurchaseProduct>().SingleAsync(p => p.ItemId == 2)).Minimum);
        // Tipo gravado libera o produto para quem não é administrador: a migração não grava nenhum.
        Assert.Equal((1, "Compras"), (Assert.Single(await db.ItemClassifications.ToListAsync()).ItemId, (await db.ItemClassifications.SingleAsync()).UpdatedBy));

        // A volta devolve os números antigos e junta por natureza os pedidos já separados por tipo.
        db.ChangeTracker.Clear();
        var typed = Guid.NewGuid();
        await db.Database.ExecuteSqlAsync($$"""
            INSERT INTO purchase_requests("Id","Description","Owner","Notes","Reference","Created","Complete","Version") VALUES ({{typed}},'Por tipo','Compras','','2026-12-28',now(),false,1);
            INSERT INTO purchase_stages("RequestId","Section","Name","Policy","Generated","Complete") VALUES
                ({{typed}},1,'Medicamento','{"Safety": 1}',now(),true),({{typed}},2,'Soro','{"Safety": 9}',null,false),({{typed}},3,'Material','{}',now(),true);
            INSERT INTO purchase_lines("RequestId","ItemId","Section","Code","Name","Unit","Evidence","Critical","Limited","Recheck")
            SELECT {{typed}}, x, (ARRAY[1,2,3])[x], '000' || x, 'Produto ' || x, 'UN', '{}', false, false, false FROM generate_series(1, 3) x;
            """);
        await migrator.MigrateAsync(Previous);
        async Task<string> Text(Guid id) => (await db.Database.SqlQuery<string>($"""
            SELECT (SELECT string_agg("Section" || ':' || ("Policy"->>'Safety') || ':' || ("Generated" IS NOT NULL) || ':' || "Complete", ' ' ORDER BY "Section") FROM purchase_stages WHERE "RequestId" = {id} AND "Policy" ? 'Safety')
                || ' | ' || (SELECT string_agg("Section"::text, ' ' ORDER BY "ItemId") FROM purchase_lines WHERE "RequestId" = {id}) AS "Value"
            """).ToListAsync()).Single();
        Assert.Equal("0:2:true:true 1:2:true:false 2:2:true:false 3:2:true:false 4:2:true:false | 0 1 2 3 -1 -2", await Text(request));
        Assert.Equal("0:1:false:false | 0 0 1", await Text(typed));
        Assert.Equal([24], await db.Database.SqlQuery<int>($"""SELECT DISTINCT "ItemType" AS "Value" FROM items""").ToListAsync());
    }
}
