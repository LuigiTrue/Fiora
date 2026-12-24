using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Fiora.Data;
using Fiora.Domain.Entities;
using Xunit;

namespace Fiora.Consumption.Tests;

/// <summary>Quem já usava o Fiora continua com o que o papel permitia; contas, senhas e papéis não mudam.</summary>
public sealed class AccessMigrationTests(ConsumptionDatabase database) : IClassFixture<ConsumptionDatabase>
{
    [PostgresFact]
    public async Task ExistingUsersKeepWhatTheirRoleAllowed()
    {
        // Banco temporário desta classe, com nome sorteado; nunca o da aplicação.
        await using var db = database.CreateDbContext();
        await db.Database.EnsureDeletedAsync();
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("20261224005412_ResyncProductClassification");
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO "AspNetRoles"("Id","Name","NormalizedName") VALUES ('ra','Admin','ADMIN'),('rf','Farmacia','FARMACIA'),('rl','Almoxarifado','ALMOXARIFADO'),('rc','Consulta','CONSULTA');
            INSERT INTO "AspNetUsers"("Id","UserName","Name","Email","PasswordHash","IsActive","EmailConfirmed","PhoneNumberConfirmed","TwoFactorEnabled","LockoutEnabled",
                "AccessFailedCount","AvatarDataUrl","PasswordChangeRequested")
            SELECT x, x, 'Sintético', x || '@example.invalid', 'hash-' || x, x <> 'inativo', true, false, false, true, 0, '', false
            FROM unnest(ARRAY['admin','farm','almox','leitor','inativo','duplo','sempapel']) x;
            INSERT INTO "AspNetUserRoles"("UserId","RoleId") VALUES ('admin','ra'),('admin','rc'),('farm','rf'),('almox','rl'),('leitor','rc'),('inativo','rl'),('duplo','rc'),('duplo','rf');
            INSERT INTO locations("Code","Name","IsActive") VALUES ('997','Farmácia',true),('1137','1137',true),('1055','CME',false);
            """);
        async Task<string> People() => (await db.Database.SqlQueryRaw<string>("""
            SELECT string_agg((to_jsonb(u) - 'MustChangePassword')::text, ',' ORDER BY u."Id") || (SELECT string_agg(r::text, ',' ORDER BY r."UserId", r."RoleId") FROM "AspNetUserRoles" r) AS "Value"
            FROM "AspNetUsers" u
            """).ToListAsync()).Single();
        var before = await People();

        await migrator.MigrateAsync();
        Assert.False(db.Database.HasPendingModelChanges());
        Assert.Equal(before, await People());
        Assert.False(await db.Users.AnyAsync(u => u.MustChangePassword));

        var features = (await db.UserFeatures.ToListAsync()).ToLookup(f => f.UserId, f => f.Feature);
        var all = Enum.GetValues<Feature>();
        Assert.Equal(all, features["farm"].Order());
        Assert.Equal(all, features["duplo"].Order());
        Assert.Equal(all.Except([Feature.CriticalityEdit]), features["almox"].Order());
        Assert.Equal(all.Except([Feature.CriticalityEdit]), features["inativo"].Order());
        Assert.Equal(all.Where(f => f.ToString().EndsWith("View") && f != Feature.InvoicesView), features["leitor"].Order());
        // Administrador já vê tudo; quem não tinha papel continua sem acesso.
        Assert.Empty(features["admin"].Concat(features["sempapel"]));
        Assert.All(new[] { "farm", "almox", "leitor", "inativo", "duplo" }, id => Assert.Equal((3, 3),
            (db.UserLocations.Count(l => l.UserId == id), db.UserProductTypes.Count(t => t.UserId == id))));
        Assert.All(features, f => Assert.Null(FeatureCatalog.Broken(f.ToHashSet())));

        // O registro da migração tem o mesmo formato do feito pela tela.
        var audits = await db.AccessAudits.ToListAsync();
        Assert.Equal(["almox", "duplo", "farm", "inativo", "leitor"], audits.Select(a => a.Target).Order());
        Assert.All(audits, a => Assert.Equal((null, "Migração do Fiora", AccessAction.AccessChanged), (a.ActorId, a.Actor, a.Action)));
        var labels = FeatureCatalog.All.Where(f => features["leitor"].Contains(f.Feature)).Select(f => $"{f.Area}: {f.Label}");
        var values = System.Text.Json.JsonSerializer.Deserialize<Fiora.Services.Access.AuditValues>(audits.Single(a => a.Target == "leitor").After!,
            new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!;
        Assert.Equal(labels, values.Features);
        Assert.Equal(["1055 · CME", "1137", "997 · Farmácia"], values.Stocks);

        // A volta remove só o que esta entrega criou.
        await migrator.MigrateAsync("20261224005412_ResyncProductClassification");
        Assert.Equal(before, await People());
    }
}
