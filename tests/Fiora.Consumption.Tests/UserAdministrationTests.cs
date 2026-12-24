using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Fiora.Api;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Infrastructure.Identity;
using Fiora.Services.Access;
using Xunit;

namespace Fiora.Consumption.Tests;

/// <summary>Usuários, permissões, senha e auditoria pela API, com contas sintéticas.</summary>
public sealed class UserAdministrationTests(ConsumptionDatabase database) : IClassFixture<ConsumptionDatabase>
{
    private const string Users = "/api/usuarios";

    private static async Task<UserDirectory> DirectoryAsync(HttpClient admin) => (await admin.GetFromJsonAsync<UserDirectory>(Users))!;
    private static async Task<UserRow> RowAsync(HttpClient admin, string username) => (await DirectoryAsync(admin)).Users.Single(u => u.Username == username);

    private static async Task<TemporaryPassword> CreateAsync(HttpClient admin, string username, bool asAdmin = false, Feature[]? features = null, int[]? stocks = null, int[]? types = null)
    {
        var response = await admin.PostAsJsonAsync(Users, new NewUserInput(username, "Pessoa " + username, username + "@example.invalid", asAdmin, features, stocks, types));
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        Assert.True(response.Headers.CacheControl?.NoStore);
        return (await response.Content.ReadFromJsonAsync<TemporaryPassword>())!;
    }

    /// <summary>Grava o usuário com o que a mudança pedir e o resto como está.</summary>
    private static async Task<HttpResponseMessage> SaveAsync(HttpClient admin, string username, Func<UserInput, UserInput> change)
    {
        var row = await RowAsync(admin, username);
        return await admin.PostAsJsonAsync($"{Users}/{row.Id}", change(new(row.Name, row.Email, row.Admin, row.Features, row.Stocks, row.Types, row.Version)));
    }

    private static async Task<HttpClient> AdminAsync(ApiTestApp app)
    {
        await ApiTestApp.UserAsync(app, "chefia", admin: true);
        return await ApiTestApp.SignInAsync(app, "chefia");
    }

    private static async Task<int[]> CatalogAsync(ApiTestApp app)
    {
        await using var db = ApiTestApp.Db(app);
        var (stock, type) = (new Location { Code = "2001", Name = "COPA" }, new CatalogType { Name = "Nutrição", Key = "NUTRICAO" });
        db.AddRange(stock, type);
        await db.SaveChangesAsync();
        return [stock.Id, type.Id];
    }

    private static async Task ChangePasswordAsync(HttpClient client, string current, string password, HttpStatusCode expected = HttpStatusCode.NoContent)
    {
        await ApiTestApp.CsrfAsync(client);
        var response = await client.PostAsJsonAsync("/api/auth/senha", new PasswordInput(current, password));
        Assert.True(response.StatusCode == expected, await response.Content.ReadAsStringAsync());
        await ApiTestApp.CsrfAsync(client);
    }

    [Fact]
    public async Task NewUserStartsWithoutAccessAndMustChangeTheTemporaryPassword()
    {
        using var app = new ApiTestApp();
        using var admin = await AdminAsync(app);
        var ids = await CatalogAsync(app);
        var created = await CreateAsync(admin, "copa", features: [Feature.StockView, Feature.CatalogView], stocks: [ids[0]], types: [ids[1]]);
        using var client = await ApiTestApp.SignInAsync(app, "copa", created.Password);

        // Com a senha provisória só dá para saber quem é, trocar a senha e sair.
        var session = await client.GetFromJsonAsync<SessionResponse>("/api/auth/me");
        Assert.True(session!.MustChangePassword);
        Assert.Empty(session.Features);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/estoque/configuracoes/estoques")).StatusCode);
        await ChangePasswordAsync(client, "errada", "Definitiva123!", HttpStatusCode.BadRequest);
        await ChangePasswordAsync(client, created.Password, created.Password, HttpStatusCode.BadRequest);
        await ChangePasswordAsync(client, created.Password, "curta", HttpStatusCode.BadRequest);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/estoque/configuracoes/estoques")).StatusCode);
        await ChangePasswordAsync(client, created.Password, "Definitiva123!");
        session = await client.GetFromJsonAsync<SessionResponse>("/api/auth/me");
        Assert.Equal((false, true), (session!.MustChangePassword, session.Complete));
        Assert.Equal([Feature.StockView, Feature.CatalogView], session.Features);
        // A tela usa estes dois para mostrar só as abas da Reposição liberadas e avisar quando nenhum produto aparece.
        Assert.True(session.SeesProducts);
        Assert.Single(session.Stocks!);
        (await client.GetAsync("/api/estoque/configuracoes/estoques")).EnsureSuccessStatusCode();

        // Sem nada marcado, a pessoa entra e nada abre.
        var empty = await CreateAsync(admin, "vazio");
        using var nobody = await ApiTestApp.SignInAsync(app, "vazio", empty.Password);
        await ChangePasswordAsync(nobody, empty.Password, "Definitiva123!");
        session = await nobody.GetFromJsonAsync<SessionResponse>("/api/auth/me");
        Assert.Empty(session!.Features);
        Assert.False(session.SeesProducts);
        Assert.Empty(session.Stocks!);
        Assert.Null((await admin.GetFromJsonAsync<SessionResponse>("/api/auth/me"))!.Stocks);
        Assert.Equal(HttpStatusCode.Forbidden, (await nobody.GetAsync("/api/inicio/areas")).StatusCode);
    }

    [Fact]
    public async Task ChangesAreValidOnTheNextRequest()
    {
        using var app = new ApiTestApp();
        using var admin = await AdminAsync(app);
        var ids = await CatalogAsync(app);
        var user = await ApiTestApp.UserAsync(app, "copa");
        const string stocks = "/api/estoque/configuracoes/estoques";
        using var client = await ApiTestApp.SignInAsync(app, "copa");
        async Task<int> Visible() => (await client.GetFromJsonAsync<JsonElement>(stocks)).GetProperty("sites").GetArrayLength();
        async Task Save(Feature[] features, int[] places) =>
            Assert.Equal(HttpStatusCode.NoContent, (await SaveAsync(admin, "copa", i => i with { Features = features, Stocks = places, Types = [ids[1]] })).StatusCode);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(stocks)).StatusCode);
        await Save([Feature.CatalogView], [ids[0]]);
        Assert.Equal(1, await Visible());
        await Save([Feature.CatalogView], []);
        Assert.Equal(0, await Visible());
        await Save([], [ids[0]]);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(stocks)).StatusCode);

        // Estoque novo não é liberado sozinho, e tira o acesso completo até o administrador liberar.
        await Save([Feature.CatalogView], [ids[0]]);
        Assert.True((await client.GetFromJsonAsync<SessionResponse>("/api/auth/me"))!.Complete);
        await using (var db = ApiTestApp.Db(app)) { db.Add(new Location { Code = "2002", Name = "NOVO" }); await db.SaveChangesAsync(); }
        Assert.Equal(1, await Visible());
        Assert.False((await client.GetFromJsonAsync<SessionResponse>("/api/auth/me"))!.Complete);

        // Desativado, o usuário perde a sessão aberta e não entra; reativado, volta a entrar.
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsync($"{Users}/{user.Id}/desativacao", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(stocks)).StatusCode);
        using var visitor = ApiTestApp.Browser(app);
        await ApiTestApp.CsrfAsync(visitor);
        Assert.Equal(HttpStatusCode.Unauthorized, (await visitor.PostAsJsonAsync("/api/auth/login", new LoginRequest("copa", ApiTestApp.Password, false))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsync($"{Users}/{user.Id}/reativacao", null)).StatusCode);
        using var back = await ApiTestApp.SignInAsync(app, "copa");
        (await back.GetAsync(stocks)).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task CommonUserCannotOpenUsersNorChangeTheirOwnPermissions()
    {
        using var app = new ApiTestApp();
        using var admin = await AdminAsync(app);
        var ids = await CatalogAsync(app);
        var user = await ApiTestApp.UserAsync(app, "copa");
        await ApiTestApp.FeaturesAsync(app, user.Id, Enum.GetValues<Feature>());
        await ApiTestApp.ScopeAsync(app, user.Id, [ids[0]], [ids[1]]);
        using var client = await ApiTestApp.SignInAsync(app, "copa");
        var row = await RowAsync(admin, "copa");
        foreach (var path in new[] { Users, Users + "/auditoria" }) Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(path)).StatusCode);
        var input = new UserInput(row.Name, row.Email, true, Enum.GetValues<Feature>(), row.Stocks, row.Types, row.Version);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync($"{Users}/{user.Id}", input)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(Users, new NewUserInput("x", "x", "x@example.invalid", true, null, null, null))).StatusCode);
        foreach (var action in new[] { "senha", "desativacao", "reativacao" })
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync($"{Users}/{user.Id}/{action}", null)).StatusCode);
        Assert.False((await RowAsync(admin, "copa")).Admin);
    }

    [Fact]
    public async Task LastActiveAdministratorCannotBeRemoved()
    {
        using var app = new ApiTestApp();
        await LastAdministratorAsync(app);
    }

    [PostgresFact]
    public async Task LastActiveAdministratorCannotBeRemovedEvenByTwoPeopleAtOnce()
    {
        await database.ClearAsync();
        await using (var db = database.CreateDbContext()) await db.Users.ExecuteDeleteAsync();
        using var app = new ApiTestApp(database);
        await LastAdministratorAsync(app);
        // Duas pessoas rebaixam uma à outra ao mesmo tempo: só uma consegue.
        using var first = await ApiTestApp.SignInAsync(app, "chefia");
        Assert.Equal(HttpStatusCode.NoContent, (await SaveAsync(first, "vice", i => i with { Admin = true })).StatusCode);
        using var second = await ApiTestApp.SignInAsync(app, "vice");
        var results = await Task.WhenAll(SaveAsync(first, "vice", i => i with { Admin = false }), SaveAsync(second, "chefia", i => i with { Admin = false }));
        Assert.Single(results, r => r.StatusCode == HttpStatusCode.NoContent);
        await using var check = database.CreateDbContext();
        Assert.Equal(1, await check.UserRoles.CountAsync());
    }

    private static async Task LastAdministratorAsync(ApiTestApp app)
    {
        using var admin = await AdminAsync(app);
        var me = await RowAsync(admin, "chefia");
        async Task Refused()
        {
            foreach (var response in new[] { await admin.PostAsync($"{Users}/{me.Id}/desativacao", null), await SaveAsync(admin, "chefia", i => i with { Admin = false }) })
            {
                Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
                Assert.Contains("único administrador ativo", await response.Content.ReadAsStringAsync());
            }
            var row = await RowAsync(admin, "chefia");
            Assert.True(row.Admin && row.Active);
        }
        await Refused();
        // Outro administrador desativado não conta.
        var vice = await ApiTestApp.UserAsync(app, "vice", admin: true);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsync($"{Users}/{vice.Id}/desativacao", null)).StatusCode);
        await Refused();
        // Com dois ativos, um pode sair, e perde o acesso na requisição seguinte.
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsync($"{Users}/{vice.Id}/reativacao", null)).StatusCode);
        using var other = await ApiTestApp.SignInAsync(app, "vice");
        (await other.GetAsync(Users)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NoContent, (await SaveAsync(admin, "vice", i => i with { Admin = false })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.GetAsync(Users)).StatusCode);
        await Refused();
    }

    [Fact]
    public async Task AuditKeepsWhoChangedWhatWithoutPasswords()
    {
        using var app = new ApiTestApp();
        using var admin = await AdminAsync(app);
        var ids = await CatalogAsync(app);
        var created = await CreateAsync(admin, "copa", features: [Feature.StockView], stocks: [ids[0]]);
        await SaveAsync(admin, "copa", i => i with { Features = [Feature.StockView, Feature.StockEdit], Stocks = [], Types = [ids[1]] });
        await SaveAsync(admin, "copa", i => i with { Name = "Nome novo" });
        await SaveAsync(admin, "copa", i => i);
        await admin.PostAsync($"{Users}/{created.Id}/desativacao", null);
        await admin.PostAsync($"{Users}/{created.Id}/reativacao", null);
        var reset = (await (await admin.PostAsync($"{Users}/{created.Id}/senha", null)).Content.ReadFromJsonAsync<TemporaryPassword>())!;
        using var client = await ApiTestApp.SignInAsync(app, "copa", reset.Password);
        await ChangePasswordAsync(client, reset.Password, "Definitiva123!");

        var page = (await admin.GetFromJsonAsync<AuditPage>($"{Users}/auditoria?usuario={created.Id}"))!;
        Assert.Equal([AccessAction.PasswordChanged, AccessAction.PasswordReset, AccessAction.Reactivated, AccessAction.Deactivated, AccessAction.Edited,
            AccessAction.AccessChanged, AccessAction.Created], page.Rows.Select(r => r.Action));
        Assert.All(page.Rows, r => Assert.Equal("copa", r.Target));
        Assert.Equal(["copa", "chefia"], page.Rows.Select(r => r.Actor).Distinct());
        var access = page.Rows.Single(r => r.Action == AccessAction.AccessChanged);
        Assert.Equal(["Itens em estoque: Consultar"], access.Before!.Features);
        Assert.Equal(["Itens em estoque: Consultar", "Itens em estoque: Vincular famílias"], access.After!.Features);
        Assert.Equal(["2001 · COPA"], access.Before.Stocks);
        Assert.Empty(access.After.Stocks!);
        Assert.Empty(access.Before.Types!);
        Assert.Equal(["Nutrição"], access.After.Types);
        Assert.Null(access.Before.Name);
        var edited = page.Rows.Single(r => r.Action == AccessAction.Edited);
        Assert.Equal(("Pessoa copa", "Nome novo"), (edited.Before!.Name, edited.After!.Name));
        Assert.Null(edited.After.Features);

        await using var db = ApiTestApp.Db(app);
        var raw = JsonSerializer.Serialize(await db.AccessAudits.ToListAsync());
        foreach (var secret in new[] { created.Password, reset.Password, "Definitiva123!", "$2a$", "$2b$" }) Assert.DoesNotContain(secret, raw);
        Assert.DoesNotContain("senha", raw, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task InvalidOrOutdatedChangesAreRefused()
    {
        using var app = new ApiTestApp();
        using var admin = await AdminAsync(app);
        await ApiTestApp.UserAsync(app, "copa");
        async Task<string> Text(HttpStatusCode expected, HttpResponseMessage response)
        {
            Assert.Equal(expected, response.StatusCode);
            return await response.Content.ReadAsStringAsync();
        }
        Assert.Contains("libere também", await Text(HttpStatusCode.BadRequest, await SaveAsync(admin, "copa", i => i with { Features = [Feature.StockEdit] })));
        await Text(HttpStatusCode.BadRequest, await SaveAsync(admin, "copa", i => i with { Stocks = [987] }));
        await Text(HttpStatusCode.BadRequest, await SaveAsync(admin, "copa", i => i with { Types = [987] }));
        await Text(HttpStatusCode.Conflict, await SaveAsync(admin, "copa", i => i with { Version = "antiga" }));
        await Text(HttpStatusCode.NotFound, await admin.PostAsync($"{Users}/ninguem/desativacao", null));
        await Text(HttpStatusCode.BadRequest, await admin.PostAsJsonAsync(Users, new NewUserInput("copa", "Outra", "outra@example.invalid", false, null, null, null)));
        await Text(HttpStatusCode.BadRequest, await admin.PostAsJsonAsync(Users, new NewUserInput("outra", "Outra", "copa@example.invalid", false, null, null, null)));
        Assert.Equal(2, (await DirectoryAsync(admin)).Users.Length);
    }

    [Fact]
    public async Task ResetDropsOpenSessionsAndUnlocks()
    {
        using var app = new ApiTestApp();
        using var admin = await AdminAsync(app);
        var user = await ApiTestApp.UserAsync(app, "copa");
        using var open = await ApiTestApp.SignInAsync(app, "copa");
        using var visitor = ApiTestApp.Browser(app);
        await ApiTestApp.CsrfAsync(visitor);
        for (var i = 0; i < 5; i++) await visitor.PostAsJsonAsync("/api/auth/login", new LoginRequest("copa", "errada", false));
        var reset = (await (await admin.PostAsync($"{Users}/{user.Id}/senha", null)).Content.ReadFromJsonAsync<TemporaryPassword>())!;
        Assert.Matches("^[A-Za-z2-9]{4}-[A-Za-z2-9]{4}-[A-Za-z2-9]{4}$", reset.Password);
        Assert.Equal(HttpStatusCode.Unauthorized, (await open.GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await visitor.PostAsJsonAsync("/api/auth/login", new LoginRequest("copa", ApiTestApp.Password, false))).StatusCode);
        using var client = await ApiTestApp.SignInAsync(app, "copa", reset.Password);
        Assert.True((await client.GetFromJsonAsync<SessionResponse>("/api/auth/me"))!.MustChangePassword);
        // Trocar a própria senha derruba as outras sessões e mantém a que trocou.
        using var second = await ApiTestApp.SignInAsync(app, "copa", reset.Password);
        await ChangePasswordAsync(client, reset.Password, "Definitiva123!");
        (await client.GetAsync("/api/auth/me")).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await second.GetAsync("/api/auth/me")).StatusCode);
    }

    [Fact]
    public async Task PasswordsUseBcryptAndOldHashesAreConvertedAtLogin()
    {
        using var app = new ApiTestApp();
        var user = await ApiTestApp.UserAsync(app, "copa");
        async Task<string> Hash() { await using var db = ApiTestApp.Db(app); return (await db.Users.SingleAsync(u => u.Id == user.Id)).PasswordHash!; }
        Assert.StartsWith("$2", await Hash());
        var old = new PasswordHasher<ApplicationUser>().HashPassword(user, "Antiga123!");
        await using (var db = ApiTestApp.Db(app)) { (await db.Users.SingleAsync(u => u.Id == user.Id)).PasswordHash = old; await db.SaveChangesAsync(); }
        using var visitor = ApiTestApp.Browser(app);
        await ApiTestApp.CsrfAsync(visitor);
        Assert.Equal(HttpStatusCode.Unauthorized, (await visitor.PostAsJsonAsync("/api/auth/login", new LoginRequest("copa", "errada", false))).StatusCode);
        Assert.Equal(old, await Hash());
        using var client = await ApiTestApp.SignInAsync(app, "copa", "Antiga123!");
        Assert.StartsWith("$2", await Hash());
        (await client.GetAsync("/api/auth/me")).EnsureSuccessStatusCode();
        using var again = await ApiTestApp.SignInAsync(app, "copa", "Antiga123!");

        var hasher = new BcryptPasswordHasher();
        // O bcrypt puro ignoraria o que passa de 72 bytes.
        var longer = new string('a', 80);
        Assert.Equal(PasswordVerificationResult.Failed, hasher.VerifyHashedPassword(user, hasher.HashPassword(user, longer + "1"), longer + "2"));
        Assert.Equal(PasswordVerificationResult.Failed, hasher.VerifyHashedPassword(user, "$2b$quebrado", "x"));
    }

    [Fact]
    public async Task ManyLoginAttemptsFromTheSameAddressAreRefused()
    {
        using var app = new ApiTestApp();
        using var client = ApiTestApp.Browser(app);
        await ApiTestApp.CsrfAsync(client);
        // Um usuário diferente a cada vez: o bloqueio por usuário não pegaria.
        HttpResponseMessage? last = null;
        for (var i = 0; i < 31; i++) last = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest("pessoa" + i, "x", false));
        Assert.Equal(HttpStatusCode.TooManyRequests, last!.StatusCode);
        Assert.Equal("60", last.Headers.RetryAfter?.ToString());
        Assert.Contains("Aguarde um minuto", await last.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
    }

    [Fact]
    public async Task FirstAdministratorNeedsAPasswordFromTheConfiguration()
    {
        using var app = new ApiTestApp();
        async Task<SeedOutcome> Seed(params (string Key, string Value)[] settings)
        {
            using var scope = app.Services.CreateScope();
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings.ToDictionary(s => "IdentitySeed:" + s.Key, s => (string?)s.Value)).Build();
            return await IdentitySeedData.SeedAsync(scope.ServiceProvider, configuration);
        }
        await Assert.ThrowsAsync<InvalidOperationException>(() => Seed());
        await using (var db = ApiTestApp.Db(app)) Assert.Empty(await db.Users.ToListAsync());
        Assert.Equal(SeedOutcome.Created, await Seed(("AdminPassword", "Primeira123!")));
        using var admin = await ApiTestApp.SignInAsync(app, "admin", "Primeira123!");
        Assert.True((await admin.GetFromJsonAsync<SessionResponse>("/api/auth/me"))!.MustChangePassword);
        await ChangePasswordAsync(admin, "Primeira123!", "Definitiva123!");
        Assert.True((await admin.GetFromJsonAsync<SessionResponse>("/api/auth/me"))!.Admin);
        // Publicar de novo não mexe na senha de quem já existe.
        Assert.Equal(SeedOutcome.Kept, await Seed(("AdminPassword", "Outra1234!")));
        (await admin.GetAsync(Users)).EnsureSuccessStatusCode();
        Assert.Equal(SeedOutcome.Recovered, await Seed(("AdminPassword", "Recupera123!"), ("ResetPassword", "true")));
        Assert.Equal(HttpStatusCode.Unauthorized, (await admin.GetAsync(Users)).StatusCode);
        using var recovered = await ApiTestApp.SignInAsync(app, "admin", "Recupera123!");
        Assert.True((await recovered.GetFromJsonAsync<SessionResponse>("/api/auth/me"))!.MustChangePassword);
    }
}
