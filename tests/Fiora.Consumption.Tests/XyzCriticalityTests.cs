using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Fiora.Domain.Entities;
using Fiora.Infrastructure.Identity;
using Fiora.Models.Analytics;
using Fiora.Services.Implementatios;
using Xunit;

namespace Fiora.Consumption.Tests;

public class XyzCriticalityTests(ConsumptionDatabase database) : IClassFixture<ConsumptionDatabase>
{
    private static IHttpContextAccessor Auth(string id) => new HttpContextAccessor
    {
        HttpContext = new DefaultHttpContext { User = new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, id)], "test")) }
    };

    [PostgresFact]
    public async Task PharmacistCanClassifyAnExistingItemAndAssignmentsAreAuditedWithoutDuplicatesOrStaleOverwrites()
    {
        await database.ClearAsync();
        await using var db = database.CreateDbContext();
        var pharmacist = new ApplicationUser { UserName = "pharm" };
        var role = new IdentityRole(AuthRoles.Farmacia);
        db.Users.Add(pharmacist);
        db.Roles.Add(role);
        db.UserRoles.Add(new() { UserId = pharmacist.Id, RoleId = role.Id });
        var a = new Item { Code = "001", Name = "Produto A", Unit = "UN", CreatedAt = DateTime.UtcNow };
        db.Items.AddRange(a, new() { Code = "002", Name = "Produto B", Unit = "UN", CreatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();
        var service = new XyzCriticalityService(database, Auth(pharmacist.Id), TimeProvider.System);
        var filter = new ItemFilterDto { IsActive = true };
        Assert.Equal(2, (await service.GetCriticalityDistributionAsync(filter)).UnclassifiedCount);
        Assert.Equal(2, (await service.GetUnclassifiedItemsAsync(filter, new())).TotalCount);

        var assign = new UpdateItemCriticalityDto { Criticality = XyzCriticality.Z, ExpectedVersion = 0, Reason = " Revisão " };
        Assert.Equal(1, (await service.UpdateItemCriticalityAsync(a.Id, assign)).Version);
        await service.UpdateItemCriticalityAsync(a.Id, assign);
        var page = await service.GetItemsByCriticalityAsync(XyzCriticality.Z, new() { SearchText = "001" }, new());
        Assert.Equal(a.Id, Assert.Single(page.Items).Item.ItemId);
        Assert.Equal(1, (await service.GetCriticalityDistributionAsync(filter)).ZCount);
        Assert.Single((await service.GetUnclassifiedItemsAsync(filter, new())).Items);
        Assert.Equal(2, (await service.GetItemsAsync(new() { SearchText = "PRODUTO" }, new() { PageSize = 1, PageNumber = 2 })).PageNumber);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() =>
            service.UpdateItemCriticalityAsync(a.Id, new() { Criticality = XyzCriticality.X, ExpectedVersion = 0 }));
        await service.UpdateItemCriticalityAsync(a.Id, new() { Criticality = XyzCriticality.X, ExpectedVersion = 1 });
        await service.UpdateItemCriticalityAsync(a.Id, new() { Criticality = null, ExpectedVersion = 2 });
        Assert.Null((await service.GetItemCriticalityAsync(a.Id))!.Criticality);
        var history = (await service.GetCriticalityHistoryAsync(a.Id, new())).Data!.Items;
        Assert.Equal(3, history.Count);
        Assert.All(history, h => Assert.Equal(pharmacist.Id, h.ChangedByUserId));
        Assert.Equal("Revisão", history[^1].Reason);
        Assert.Equal(XyzCriticality.X, history[0].PreviousCriticality);
        Assert.Equal(2, (await service.GetCriticalityDistributionAsync(filter)).UnclassifiedCount);
    }

    [PostgresFact]
    public async Task ReadOnlyUserCannotWriteEvenWithAValidProduct()
    {
        await database.ClearAsync();
        await using var db = database.CreateDbContext();
        var user = new ApplicationUser { UserName = "reader" };
        var role = new IdentityRole(AuthRoles.Consulta);
        db.Users.Add(user);
        db.Roles.Add(role);
        db.UserRoles.Add(new() { UserId = user.Id, RoleId = role.Id });
        var item = new Item { Code = "R", Name = "Produto", Unit = "UN", CreatedAt = DateTime.UtcNow };
        db.Items.Add(item);
        await db.SaveChangesAsync();
        var service = new XyzCriticalityService(database, Auth(user.Id), TimeProvider.System);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            service.UpdateItemCriticalityAsync(item.Id, new() { Criticality = XyzCriticality.Y }));
        Assert.Empty(await db.ItemCriticalityChanges.ToListAsync());
    }
}
