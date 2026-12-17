using Microsoft.EntityFrameworkCore;
using Fiora.Domain.Entities;
using Fiora.Models.Purchasing;
using Fiora.Services.Purchasing;
using Xunit;

namespace Fiora.Consumption.Tests;

public class PurchaseStockScopeTests(ConsumptionDatabase database) : IClassFixture<ConsumptionDatabase>
{
    [PostgresFact]
    public async Task OrderRecordsTheTransferCheckAndWarnsWhenTheMirrorIsOlder()
    {
        var imported = new DateTime(2026, 12, 10, 13, 0, 0, DateTimeKind.Utc);
        await using var db = database.CreateDbContext();
        var item = new Item { Code = "TRF", Name = "Produto", Unit = "UN", ItemType = ItemType.Material, CreatedAt = imported };
        db.Add(new StockBalance { Item = item, Quantity = 1, UpdatedAt = imported,
            Location = await db.Locations.SingleOrDefaultAsync(l => l.Code == "998") ?? new Location { Code = "998", Name = "Farmácia", PurchaseRole = PurchaseStockRole.Purchase },
            Batch = new Batch { Item = item, BatchNumber = "T", Validity = imported.AddYears(1), CreatedAt = imported } });
        await db.SaveChangesAsync();
        var latest = await db.StockBalances.MaxAsync(b => b.UpdatedAt);
        var service = new PurchaseRequestService(database, TimeProvider.System);
        var policies = Sections.Current.Select(_ => new Coverage()).ToArray();
        PurchaseRequest Draft(DateTimeOffset? checkedAt) => new() { Id = Guid.NewGuid(), Owner = "Compras", Description = "Transferências",
            Reference = new DateOnly(2026, 12, 10), TransfersCheckedAt = checkedAt, TransfersCheckedBy = " Compras " };

        // Conferiu as transferências e depois gerou o espelho: sem aviso.
        var before = Draft(new DateTimeOffset(latest, TimeSpan.Zero).AddMinutes(-30));
        await service.CreateAsync(before, policies);
        var ok = await service.OpenAsync(before.Id);
        Assert.Equal("Compras", ok.Header.TransfersCheckedBy);
        Assert.Equal(before.TransfersCheckedAt, ok.Header.TransfersCheckedAt);
        Assert.Equal(new DateTimeOffset(latest, TimeSpan.Zero), ok.MirrorImportedAt);
        Assert.False(ok.MirrorBeforeTransfers);

        // Espelho importado antes da conferência: o saldo pode não ter as transferências recebidas.
        var after = Draft(new DateTimeOffset(latest, TimeSpan.Zero).AddMinutes(30));
        await service.CreateAsync(after, policies);
        Assert.True((await service.OpenAsync(after.Id)).MirrorBeforeTransfers);

        // Pedidos antigos, sem conferência, não mostram aviso; conferência no futuro é recusada.
        var legacy = Draft(null);
        await service.CreateAsync(legacy, policies);
        Assert.False((await service.OpenAsync(legacy.Id)).MirrorBeforeTransfers);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.CreateAsync(Draft(DateTimeOffset.UtcNow.AddHours(1)), policies));
    }

    [PostgresFact]
    public async Task GenerationAndRecalculationCountOnlyIncludedStocksRegardlessOfUpdateDate()
    {
        var reference = new DateOnly(2026, 10, 20);
        var before = new DateTime(2026, 10, 1, 12, 0, 0, DateTimeKind.Utc);
        var after = before.AddMonths(1);
        await using var db = database.CreateDbContext();
        var item = new Item { Code = "EST", Name = "Produto", Unit = "UN", ItemType = ItemType.Material, CreatedAt = before };
        var valid = new Batch { Item = item, BatchNumber = "A", Validity = after.AddMonths(1), CreatedAt = before };
        var expired = new Batch { Item = item, BatchNumber = "B", Validity = before, CreatedAt = before };
        // Desde 17/12/2026 nenhum estoque entra no pedido sem configuração: os quatro do pedido estão marcados como "Sim".
        const PurchaseStockRole included = PurchaseStockRole.Purchase;
        var pharmacy = new Location { Code = "997", Name = "Farmácia Central", PurchaseRole = included };
        var balances = new[]
        {
            Balance(new() { Code = "996", Name = "Almoxarifado", PurchaseRole = included }, valid, 8, after),
            Balance(pharmacy, valid, 20, before),
            Balance(new() { Code = "1059", Name = "Fracionamento", PurchaseRole = included }, valid, 19, after),
            Balance(new() { Code = "999", Name = "CAF", PurchaseRole = included }, valid, 4, before),
            Balance(new() { Code = "1234", Name = "Outro estoque" }, valid, 1, after),
            Balance(pharmacy, expired, 50, before)
        };
        db.AddRange(balances);
        db.Add(new DailyConsumption { Item = item, Date = reference.AddDays(-1), Quantity = 2 });
        await db.SaveChangesAsync();

        var service = new PurchaseRequestService(database, TimeProvider.System);
        var header = new PurchaseRequest { Id = Guid.NewGuid(), Owner = "Compras", Description = "Estoques", Reference = reference };
        var policies = Sections.Current.Select(_ => new Coverage()).ToArray();
        await service.CreateAsync(header, policies);
        var section = Sections.FromType(item.ItemType);
        await service.GenerateAsync(header.Id, 0, section, policies[section]);
        var view = await service.OpenAsync(header.Id);
        var line = Assert.Single(view.Lines);
        Assert.Equal(51, line.Stock);
        Assert.Equal(60, line.Demand);
        Assert.Equal(9, line.Suggested);
        var snapshot = await service.DetailAsync(header.Id, item.Id, view.Header.Version);
        Assert.Equal(("Outro estoque", "Fracionamento"), (snapshot.StockNames!["1234"], snapshot.StockNames["1059"]));
        Assert.All(snapshot.Lots.Where(lot => lot.Location != "1234"), lot => Assert.True(lot.Eligible));
        // Um estoque pendente aparece no detalhe, mas não entra no saldo.
        Assert.False(Assert.Single(snapshot.Lots, lot => lot.Location == "1234").Eligible);
        Assert.Contains(snapshot.Lots, lot => lot.Location == "1059" && lot.Updated > reference);

        // Mudar a configuração muda o saldo: 1234 passa a contar e 997 sai.
        var reloaded = await service.OpenAsync(header.Id);
        Assert.Equal(["1234"], reloaded.PendingStocks.Select(p => p.Code));
        var settings = new Fiora.Services.Implementatios.StockProductSettings(database, TimeProvider.System);
        var other = balances.Single(b => b.Location.Code == "1234").Location;
        Assert.True(await settings.SavePurchaseRoleAsync(other.Id, PurchaseStockRole.Purchase, CancellationToken.None));
        Assert.True(await settings.SavePurchaseRoleAsync(pharmacy.Id, PurchaseStockRole.Other, CancellationToken.None));
        Assert.False(await settings.SavePurchaseRoleAsync(-1, PurchaseStockRole.Other, CancellationToken.None));
        await service.GenerateAsync(header.Id, reloaded.Header.Version, section, policies[section]);
        var configured = await service.OpenAsync(header.Id);
        Assert.Empty(configured.PendingStocks);
        Assert.Equal(8 + 19 + 4 + 1, Assert.Single(configured.Lines).Stock);
        var sites = (await settings.ReadAsync(true, CancellationToken.None)).Locations;
        Assert.Contains(sites, s => s.Code == "1234" && s.PurchaseRole == PurchaseStockRole.Purchase && s.RoleSaved);
        Assert.Contains(sites, s => s.Code == "996" && s.PurchaseRole == PurchaseStockRole.Purchase && s.RoleSaved && s.Products == 1);
        // Sem papel, o estoque volta a ficar pendente e fora do saldo.
        Assert.True(await settings.SavePurchaseRoleAsync(other.Id, null, CancellationToken.None));
        Assert.True(await settings.SavePurchaseRoleAsync(pharmacy.Id, included, CancellationToken.None));
        Assert.Contains((await settings.ReadAsync(true, CancellationToken.None)).Locations,
            s => s.Code == "1234" && s.PurchaseRole == null && !s.RoleSaved);
        view = await service.OpenAsync(header.Id);

        var fractionation = balances.Single(b => b.Location.Code == "1059");
        fractionation.Quantity += 9;
        await db.SaveChangesAsync();
        await service.GenerateAsync(header.Id, view.Header.Version, section, policies[section]);
        var recalculated = Assert.Single((await service.OpenAsync(header.Id)).Lines);
        Assert.Equal(60, recalculated.Stock);
        Assert.Equal(0, recalculated.Suggested);
        Assert.Equal(0, recalculated.Approved);

        StockBalance Balance(Location location, Batch batch, decimal quantity, DateTime updated) =>
            new() { Item = item, Batch = batch, Location = location, Quantity = quantity, UpdatedAt = updated };
    }
}
