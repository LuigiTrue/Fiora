using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Fiora.Api;
using Fiora.Models;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Infrastructure.Identity;
using Xunit;

namespace Fiora.Consumption.Tests;

public sealed class ApiSessionTests
{
    private sealed class MockStore : IDbContextFactory<AppDbContext>
    {
        private readonly DbContextOptions<AppDbContext> _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        public AppDbContext CreateDbContext() => new(_options);
    }

    private sealed class TestApp : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseContentRoot(Path.GetFullPath("../../../../../backend", AppContext.BaseDirectory));
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IDbContextFactory<AppDbContext>>();
                services.RemoveAll<AppDbContext>();
                services.AddSingleton<IDbContextFactory<AppDbContext>, MockStore>();
                services.AddScoped(sp => sp.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContext());
            });
        }
    }

    private static async Task CsrfAsync(HttpClient client)
    {
        client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        var csrf = await client.GetFromJsonAsync<CsrfResponse>("/api/auth/csrf");
        client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", csrf!.Token);
    }

    [Fact]
    public async Task TrelloInvoiceOperationsRequireIdentityWriteRoleAndCsrf()
    {
        using var app = new TestApp();
        using var client = app.CreateClient(new() { BaseAddress = new("https://localhost"), AllowAutoRedirect = false });
        using var scope = app.Services.CreateScope();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser { UserName = "operator", Email = "operator@example.invalid" };
        Assert.True((await users.CreateAsync(user, "Synthetic123!")).Succeeded);
        foreach (var role in new[] { AuthRoles.Consulta, AuthRoles.Almoxarifado })
            Assert.True((await roles.CreateAsync(new(role))).Succeeded);
        Assert.True((await users.AddToRoleAsync(user, AuthRoles.Consulta)).Succeeded);
        const string path = "/api/trello/notas/";
        var lookup = new SigningLookup { Key = "invalida", Sandbox = true };
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync(path + "preparar", lookup)).StatusCode);
        await CsrfAsync(client);
        (await client.PostAsJsonAsync("/api/auth/login", new LoginRequest("operator", "Synthetic123!", false))).EnsureSuccessStatusCode();
        await CsrfAsync(client);
        foreach (var endpoint in new[] { "preparar", "cartao", "checklist" })
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(path + endpoint, lookup)).StatusCode);
        Assert.True((await users.AddToRoleAsync(user, AuthRoles.Almoxarifado)).Succeeded);
        client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(path + "preparar", lookup)).StatusCode);
        await CsrfAsync(client);
        var result = await client.PostAsJsonAsync(path + "preparar", lookup);
        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
        Assert.Contains("NF-e", await result.Content.ReadAsStringAsync());
        Assert.True(result.Headers.CacheControl?.NoStore);
    }

    [Fact]
    public async Task TrelloDiscoveryRequiresAdminAndExposesOnlyConfigurationFlags()
    {
        using var app = new TestApp().WithWebHostBuilder(b =>
        {
            b.UseSetting("Trello:ApiKey", "synthetic-key");
            b.UseSetting("Trello:ApiToken", "synthetic-token");
            b.UseSetting("Trello:BoardId", "FioraAb1");
        });
        using var client = app.CreateClient(new() { BaseAddress = new("https://localhost"), AllowAutoRedirect = false });
        using var scope = app.Services.CreateScope();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser { UserName = "operator", Email = "operator@example.invalid" };
        Assert.True((await users.CreateAsync(user, "Synthetic123!")).Succeeded);
        foreach (var role in new[] { AuthRoles.Admin, AuthRoles.Farmacia })
            Assert.True((await roles.CreateAsync(new(role))).Succeeded);
        Assert.True((await users.AddToRoleAsync(user, AuthRoles.Farmacia)).Succeeded);
        const string path = "/api/trello/status";
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(path)).StatusCode);
        await CsrfAsync(client);
        (await client.PostAsJsonAsync("/api/auth/login", new LoginRequest("operator", "Synthetic123!", false))).EnsureSuccessStatusCode();
        foreach (var endpoint in new[] { "status", "conta", "conexao", "quadro", "quadros", "cartoes", "cartoes/id/comentarios" })
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/trello/" + endpoint)).StatusCode);
        Assert.True((await users.AddToRoleAsync(user, AuthRoles.Admin)).Succeeded);
        var response = await client.GetAsync(path);
        response.EnsureSuccessStatusCode();
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.DoesNotContain("synthetic", await response.Content.ReadAsStringAsync());
        Assert.Equal(new TrelloStatus(true, true, null), await response.Content.ReadFromJsonAsync<TrelloStatus>());
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/trello/cartoes?before=invalid")).StatusCode);
    }

    [Fact]
    public async Task OnlyAdminCanChangeSigningDefaultsAndNoCredentialIsReturned()
    {
        var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        try
        {
            using var app = new TestApp().WithWebHostBuilder(b =>
            {
                b.UseSetting("Autentique:StoragePath", dir);
                b.UseSetting("Autentique:Enabled", "false");
            });
            using var client = app.CreateClient(new() { BaseAddress = new("https://localhost"), AllowAutoRedirect = false });
            using var scope = app.Services.CreateScope();
            var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser { UserName = "admin", Email = "admin@example.invalid" };
            Assert.True((await users.CreateAsync(user, "Synthetic123!")).Succeeded);
            foreach (var role in new[] { AuthRoles.Admin, AuthRoles.Farmacia })
                Assert.True((await roles.CreateAsync(new(role))).Succeeded);
            Assert.True((await users.AddToRoleAsync(user, AuthRoles.Farmacia)).Succeeded);
            const string path = "/api/autentique/configuracao";
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(path)).StatusCode);
            await CsrfAsync(client);
            (await client.PostAsJsonAsync("/api/auth/login", new LoginRequest("admin", "Synthetic123!", false))).EnsureSuccessStatusCode();
            await CsrfAsync(client);
            var config = new SigningDefaults { Signers = [
                new() { Field = "RECEBIMENTO", Name = "A", Email = "a@example.invalid", Role = "Recebimento" },
                new() { Field = "ATESTO_1", Name = "B", Email = "b@example.invalid", Role = "Gestora" },
                new() { Field = "ATESTO_2", Name = "C", Email = "c@example.invalid", Role = "Diretor" }] };
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(path, config)).StatusCode);
            Assert.True((await users.AddToRoleAsync(user, AuthRoles.Admin)).Succeeded);
            client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(path, config)).StatusCode);
            await CsrfAsync(client);
            Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync(path, config)).StatusCode);
            var response = await client.GetAsync(path);
            Assert.True(response.Headers.CacheControl?.NoStore);
            Assert.DoesNotContain("ApiToken", await response.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
            Assert.Equal(config.Signers, (await response.Content.ReadFromJsonAsync<SigningSettings>())!.Signers);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.PostAsJsonAsync("/api/autentique/conferir",
                new SigningLookup { Key = "invalid", Sandbox = true })).StatusCode);
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }

    [Fact]
    public async Task ExistingHashRoleChecksCsrfAndLogoutUseIdentityCookies()
    {
        using var app = new TestApp();
        using var client = app.CreateClient(new() { BaseAddress = new("https://localhost"), AllowAutoRedirect = false });
        using var scope = app.Services.CreateScope();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.Empty(await users.Users.ToArrayAsync());
        var user = new ApplicationUser { UserName = "fixture", Name = "Conta de teste", Email = "fixture@example.invalid" };
        const string password = "Synthetic123!";
        user.PasswordHash = users.PasswordHasher.HashPassword(user, password);
        var hash = user.PasswordHash;
        Assert.True((await users.CreateAsync(user)).Succeeded);
        Assert.True((await roles.CreateAsync(new(AuthRoles.Consulta))).Succeeded);
        Assert.True((await users.AddToRoleAsync(user, AuthRoles.Consulta)).Succeeded);

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
        const string capture = "/api/notas-fiscais/captura";
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync(capture, new { chave = "teste" })).StatusCode);
        var login = new LoginRequest(user.Email, password, true);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/auth/login", login)).StatusCode);
        await CsrfAsync(client);
        var response = await client.PostAsJsonAsync("/api/auth/login", login);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"), v => v.Contains(".AspNetCore.Identity.Application="));
        Assert.Contains("httponly", cookie.ToLowerInvariant());
        Assert.Contains("secure", cookie.ToLowerInvariant());
        Assert.Contains("expires=", cookie.ToLowerInvariant());
        var me = await client.GetFromJsonAsync<SessionResponse>("/api/auth/me");
        Assert.Equal(user.Name, me!.Name);
        Assert.Contains(AuthRoles.Consulta, me.Roles);
        Assert.True(me.CanReadModules);
        await CsrfAsync(client);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/importacoes/Financeiro/confirmacao", new PreviewTicket("invalid"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(capture, new { chave = "teste" })).StatusCode);
        // As notas são do acompanhamento: a Consulta exporta os críticos sem elas.
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/estoque/criticos/sem-entrada")).StatusCode);
        Assert.True((await users.RemoveFromRoleAsync(user, AuthRoles.Consulta)).Succeeded);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/estoque/itens")).StatusCode);
        client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync("/api/auth/logout", null)).StatusCode);
        await CsrfAsync(client);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/auth/logout", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(hash, (await users.FindByNameAsync("fixture"))!.PasswordHash);
        user.IsActive = false;
        Assert.True((await users.UpdateAsync(user)).Succeeded);
        await CsrfAsync(client);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/auth/login", login)).StatusCode);
    }

    [Fact]
    public async Task FinancialPreviewSurvivesRequestsAndOnlyItsOwnerCanDiscardOrConfirm()
    {
        using var app = new TestApp();
        using var scope = app.Services.CreateScope();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.True((await roles.CreateAsync(new(AuthRoles.Farmacia))).Succeeded);

        async Task<HttpClient> SignedIn(string name)
        {
            var user = new ApplicationUser { UserName = name, Email = name + "@example.invalid" };
            Assert.True((await users.CreateAsync(user, "Synthetic123!")).Succeeded);
            Assert.True((await users.AddToRoleAsync(user, AuthRoles.Farmacia)).Succeeded);
            var client = app.CreateClient(new() { BaseAddress = new("https://localhost"), AllowAutoRedirect = false });
            await CsrfAsync(client);
            Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(name, "Synthetic123!", false))).StatusCode);
            await CsrfAsync(client);
            return client;
        }

        using var owner = await SignedIn("owner");
        using var other = await SignedIn("other");
        const string capture = "/api/notas-fiscais/captura";
        var synthetic = new { chave = new string('0', 44) };
        owner.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        var noToken = await owner.PostAsJsonAsync(capture, synthetic);
        Assert.Contains("CSRF", await noToken.Content.ReadAsStringAsync());
        await CsrfAsync(owner);
        var invalid = await owner.PostAsJsonAsync(capture, synthetic);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.True(invalid.Headers.CacheControl?.NoStore);
        Assert.DoesNotContain(synthetic.chave, await invalid.Content.ReadAsStringAsync());
        using var form = new MultipartFormDataContent();
        var today = Fiora.Services.Import.ReportCalendar.Today(TimeProvider.System);
        form.Add(new StringContent(today.ToString("yyyy-MM-01")), "competencia");
        form.Add(new StreamContent(ConsumptionImportTests.Csv(MonthlyPriceImportTests.Sector(price: "2,125"))), "arquivo", "anonimo.csv");
        var response = await owner.PostAsync("/api/importacoes/Financeiro/previa", form);
        response.EnsureSuccessStatusCode();
        var preview = await response.Content.ReadFromJsonAsync<ReportPreview>();
        Assert.True(preview!.Report.CanConfirm);
        Assert.Equal(2.125m, Assert.Single(preview.Report.Products).UnitPurchasePrice);
        var ticket = new PreviewTicket(Assert.IsType<string>(preview.Ticket));
        Assert.Equal(HttpStatusCode.BadRequest, (await other.PostAsJsonAsync("/api/importacoes/Financeiro/confirmacao", ticket)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync("/api/importacoes/Entradas/confirmacao", ticket)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PostAsJsonAsync("/api/importacoes/Financeiro/descarte", ticket)).StatusCode);
        var discarded = await owner.PostAsJsonAsync("/api/importacoes/Financeiro/confirmacao", ticket);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, discarded.StatusCode);
        var result = await discarded.Content.ReadFromJsonAsync<Fiora.Models.Analytics.ConsumptionImportResultDto>();
        Assert.Equal("InvalidPreview", Assert.Single(result!.Issues).Code);
    }

    [Fact]
    public async Task ReplenishmentHubAcceptsOneToThirtyDaysAndReadersCannotPickOrCount()
    {
        using var app = new TestApp();
        using var client = app.CreateClient(new() { BaseAddress = new("https://localhost"), AllowAutoRedirect = false });
        const string hub = "/api/reposicao/fracionamento";
        foreach (var path in new[] { hub, "/api/reposicao/avisos", "/api/reposicao/997/contagens" })
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(path)).StatusCode);
        using (var scope = app.Services.CreateScope())
        {
            var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser { UserName = "leitura", Name = "Conta de leitura", Email = "leitura@example.invalid" };
            Assert.True((await users.CreateAsync(user, "Synthetic123!")).Succeeded);
            Assert.True((await roles.CreateAsync(new(AuthRoles.Consulta))).Succeeded);
            Assert.True((await users.AddToRoleAsync(user, AuthRoles.Consulta)).Succeeded);
        }
        await CsrfAsync(client);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/auth/login", new LoginRequest("leitura", "Synthetic123!", false))).StatusCode);

        foreach (var days in new[] { 0, 31 })
        {
            var refused = await client.GetAsync($"{hub}?dias={days}");
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
            Assert.Contains("de 1 a 30 dias", await refused.Content.ReadAsStringAsync());
        }
        var plan = await client.GetFromJsonAsync<System.Text.Json.JsonElement>(hub);
        Assert.Equal((7, false), (plan.GetProperty("coverageDays").GetInt32(), plan.GetProperty("editable").GetBoolean()));
        Assert.Equal(10, (await client.GetFromJsonAsync<System.Text.Json.JsonElement>($"{hub}?dias=10")).GetProperty("coverageDays").GetInt32());
        var indicators = await client.GetFromJsonAsync<System.Text.Json.JsonElement>("/api/reposicao/indicadores");
        Assert.Equal(14, indicators.GetProperty("historyDays").GetInt32());
        Assert.Equal(3, indicators.GetProperty("stocks").GetArrayLength());
        var alerts = await client.GetFromJsonAsync<System.Text.Json.JsonElement>("/api/reposicao/avisos");
        Assert.Equal((7, 0, 30, 28, 95, 0), (alerts.GetProperty("usageDays").GetInt32(), alerts.GetProperty("mirrorDays").GetInt32(),
            alerts.GetProperty("expiryDays").GetInt32(), alerts.GetProperty("accuracyDays").GetInt32(), alerts.GetProperty("accuracyTarget").GetInt32(),
            alerts.GetProperty("alerts").GetArrayLength()));
        var sheet = await client.GetFromJsonAsync<System.Text.Json.JsonElement>("/api/reposicao/1059/contagens");
        Assert.Equal(("1059", 0), (sheet.GetProperty("stock").GetString(), sheet.GetProperty("items").GetArrayLength()));
        var wrong = await client.GetAsync("/api/reposicao/999/contagens");
        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        Assert.Contains("997, 998 ou 1059", await wrong.Content.ReadAsStringAsync());
        // A consulta antiga por estoque saiu junto com a tela Operacional → Reposição.
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/reposicao/997")).StatusCode);
        await CsrfAsync(client);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/reposicao/separacoes", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/reposicao/997/contagens", new { })).StatusCode);
    }

    [Fact]
    public async Task FiveWrongPasswordsLockAccountAndApiMissesReturn404()
    {
        using var app = new TestApp();
        using var client = app.CreateClient(new() { BaseAddress = new("https://localhost"), AllowAutoRedirect = false });
        using (var scope = app.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            Assert.True((await users.CreateAsync(new() { UserName = "lock", Email = "lock@example.invalid" }, "Synthetic123!")).Succeeded);
        }
        await CsrfAsync(client);
        for (var i = 0; i < 5; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/auth/login", new LoginRequest("lock", "incorrect", false))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/auth/login", new LoginRequest("lock", "Synthetic123!", false))).StatusCode);
        using var check = app.Services.CreateScope();
        var manager = check.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.True(await manager.IsLockedOutAsync((await manager.FindByNameAsync("lock"))!));
        var missing = await client.GetAsync("/api/does-not-exist");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.NotEqual("text/html", missing.Content.Headers.ContentType?.MediaType);
    }
}
