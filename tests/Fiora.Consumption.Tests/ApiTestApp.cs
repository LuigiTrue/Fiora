using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Fiora.Api;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Infrastructure.Identity;
using Xunit;

namespace Fiora.Consumption.Tests;

/// <summary>A aplicação inteira com banco em memória e contas sintéticas, para testar a API como o navegador a usa.</summary>
internal sealed class ApiTestApp(IDbContextFactory<AppDbContext>? database = null) : WebApplicationFactory<Program>
{
    public const string Password = "Synthetic123!";

    internal sealed class MockStore : IDbContextFactory<AppDbContext>
    {
        private readonly DbContextOptions<AppDbContext> options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning)).Options;
        public AppDbContext CreateDbContext() => new(options);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseContentRoot(Path.GetFullPath("../../../../../backend", AppContext.BaseDirectory));
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IDbContextFactory<AppDbContext>>();
            services.RemoveAll<AppDbContext>();
            services.AddSingleton(database ?? new MockStore());
            services.AddScoped(sp => sp.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContext());
        });
    }

    public static HttpClient Browser(WebApplicationFactory<Program> app) =>
        app.CreateClient(new() { BaseAddress = new("https://localhost"), AllowAutoRedirect = false });

    public static async Task CsrfAsync(HttpClient client)
    {
        client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        var csrf = await client.GetFromJsonAsync<CsrfResponse>("/api/auth/csrf");
        client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", csrf!.Token);
    }

    /// <summary>Contexto do sistema, sem o filtro de acesso.</summary>
    public static AppDbContext Db(WebApplicationFactory<Program> app) => app.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContext();

    public static async Task<ApplicationUser> UserAsync(WebApplicationFactory<Program> app, string name, bool admin = false)
    {
        using var scope = app.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser { UserName = name, Name = "Conta de teste", Email = name + "@example.invalid" };
        Assert.True((await users.CreateAsync(user, Password)).Succeeded);
        if (admin) await PromoteAsync(app, name);
        return user;
    }

    public static async Task PromoteAsync(WebApplicationFactory<Program> app, string name)
    {
        using var scope = app.Services.CreateScope();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        if (!await roles.RoleExistsAsync(AuthRoles.Admin)) Assert.True((await roles.CreateAsync(new(AuthRoles.Admin))).Succeeded);
        Assert.True((await users.AddToRoleAsync((await users.FindByNameAsync(name))!, AuthRoles.Admin)).Succeeded);
    }

    /// <summary>Troca as funcionalidades do usuário pelas informadas, direto no banco.</summary>
    public static async Task FeaturesAsync(WebApplicationFactory<Program> app, string userId, params Feature[] features)
    {
        await using var db = Db(app);
        db.RemoveRange(await db.UserFeatures.Where(f => f.UserId == userId).ToListAsync());
        db.AddRange(features.Select(f => new UserFeature { UserId = userId, Feature = f }));
        await db.SaveChangesAsync();
    }

    /// <summary>Troca os estoques e tipos do usuário pelos informados, direto no banco.</summary>
    public static async Task ScopeAsync(WebApplicationFactory<Program> app, string userId, int[] stocks, int[] types)
    {
        await using var db = Db(app);
        db.RemoveRange(await db.UserLocations.Where(l => l.UserId == userId).ToListAsync());
        db.RemoveRange(await db.UserProductTypes.Where(t => t.UserId == userId).ToListAsync());
        db.AddRange(stocks.Select(l => new UserLocation { UserId = userId, LocationId = l }));
        db.AddRange(types.Select(t => new UserProductType { UserId = userId, TypeId = t }));
        await db.SaveChangesAsync();
    }

    public static async Task<HttpClient> SignInAsync(WebApplicationFactory<Program> app, string name, string password = Password)
    {
        var client = Browser(app);
        await CsrfAsync(client);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(name, password, false))).StatusCode);
        await CsrfAsync(client);
        return client;
    }
}
