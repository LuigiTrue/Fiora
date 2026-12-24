using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Models.Analytics;
using Fiora.Services.Import;
using Xunit;

namespace Fiora.Consumption.Tests;

/// <summary>
/// A nutrição usa a API inteira, com todas as funcionalidades e só a copa e o tipo Nutrição liberados, e não encontra nada dos
/// outros setores. Cada consulta também é feita pelo administrador, que precisa encontrar: assim o teste não passa no vazio.
/// </summary>
public sealed class AccessDataTests(ConsumptionDatabase database) : IClassFixture<ConsumptionDatabase>
{
    private const string Solicitations = "/api/compras/solicitacoes", Settings = "/api/estoque/configuracoes";

    /// <summary>Esvazia o banco temporário desta classe: estes testes também criam estoques, tipos e usuários.</summary>
    private async Task EmptyAsync()
    {
        await using var db = database.CreateDbContext();
        var tables = db.Model.GetEntityTypes().Select(e => e.GetTableName()).Where(t => t != null).Distinct().Select(t => $"\"{t}\"");
        await db.Database.ExecuteSqlRawAsync($"TRUNCATE {string.Join(", ", tables)} RESTART IDENTITY CASCADE");
    }

    private static async Task<(ApiTestApp App, AccessHospital Hospital, HttpClient Nutrition, HttpClient Admin)> StartAsync(IDbContextFactory<AppDbContext>? store = null)
    {
        store ??= new ApiTestApp.MockStore();
        var app = new ApiTestApp(store);
        var hospital = await AccessHospital.CreateAsync(store);
        var user = await ApiTestApp.UserAsync(app, "nutricao");
        await ApiTestApp.FeaturesAsync(app, user.Id, Enum.GetValues<Feature>());
        await ApiTestApp.ScopeAsync(app, user.Id, [hospital.Kitchen], [hospital.Nutrition]);
        await ApiTestApp.UserAsync(app, "administracao", admin: true);
        return (app, hospital, await ApiTestApp.SignInAsync(app, "nutricao"), await ApiTestApp.SignInAsync(app, "administracao"));
    }

    /// <param name="Database">Usa SQL do PostgreSQL: só roda com o banco de teste.</param>
    /// <param name="Transfers">Transferência pode citar o estoque de fora, só pelo nome.</param>
    private sealed record Query(string Path, bool Database = false, bool Transfers = false, bool Secret = true);

    /// <summary>Listagens, busca, painéis, totais, relatórios, histórico e alertas.</summary>
    private static Query[] Queries(AccessHospital h) =>
    [
        new("/api/estoque/produtos?busca=SEGREDO"), new("/api/estoque/itens", true), new("/api/estoque/itens?texto=SEGREDO", true, Secret: false), new("/api/estoque/familias"),
        new("/api/estoque/classificacao", Secret: false),
        new("/api/inicio/painel", true, true), new("/api/inicio/areas", Secret: false),
        new("/api/estoque/atencao", true), new("/api/estoque/indicadores?inicio=2020-01-01&fim=2020-01-01", true, Secret: false),
        new("/api/estoque/criticos/sem-entrada"),
        new("/api/inteligencia/abc-xyz", true), new("/api/inteligencia/acuracia", true, Secret: false), new("/api/inteligencia/saude-dados", true),
        new(Settings + "/produtos"), new(Settings + "/produtos?texto=SEGREDO"), new(Settings + "/classificacao", Secret: false), new(Settings + "/estoques", Secret: false),
        new($"{Settings}/estoques/{h.Kitchen}/produtos"), new(Settings + "/carrinhos"),
        new("/api/reposicao/diaria", Secret: false), new("/api/reposicao/fracionamento", Secret: false), new("/api/reposicao/indicadores", Secret: false), new("/api/reposicao/avisos"),
        new(Solicitations), new(Solicitations + "/produtos?q=SEGREDO"), new("/api/compras/entregas"),
        new($"/api/compras/entregas/historico?solicitacao={h.MixedRequest}&codigo=77001&unidade=UN", Secret: false),
        new($"/api/acompanhamento/{h.Invoice}/produtos"), new("/api/importacoes/historico", Secret: false), new("/api/importacoes/posicao"),
        new("/api/estoque/produtos/077001", true, Secret: false), new("/api/estoque/produtos/077002", true, Secret: false),
        new($"/api/inteligencia/criticidade/{h.Diet}/historico", Secret: false),
    ];

    private static async Task CheckAsync(IDbContextFactory<AppDbContext>? store)
    {
        var (app, hospital, nutrition, admin) = await StartAsync(store);
        using var _ = app; using var __ = nutrition; using var ___ = admin;
        var problems = new List<string>();
        foreach (var query in Queries(hospital).Where(q => store != null || !q.Database))
        {
            var all = await admin.GetAsync(query.Path);
            var mine = await nutrition.GetAsync(query.Path);
            var (full, own) = (await Text(all), await Text(mine));
            if (!all.IsSuccessStatusCode || !mine.IsSuccessStatusCode) problems.Add($"{query.Path}: {(int)all.StatusCode} e {(int)mine.StatusCode} {own[..Math.Min(own.Length, 300)]}");
            if (query.Secret && !full.Contains(AccessHospital.Secret)) problems.Add($"{query.Path}: o administrador também não encontrou, a consulta não prova nada");
            foreach (var mark in new[] { AccessHospital.Secret, "88001", "88002", "88003", "88004", "88005", "98765", "12345", "12356" })
                if (own.Contains(mark)) problems.Add($"{query.Path}: {mark} … {Around(own, mark)}");
            if (!query.Transfers && own.Contains(AccessHospital.HiddenStock)) problems.Add($"{query.Path}: estoque … {Around(own, AccessHospital.HiddenStock)}");
        }
        Assert.True(problems.Count == 0, string.Join("\n", problems));
        static async Task<string> Text(HttpResponseMessage response) => System.Text.RegularExpressions.Regex.Unescape(await response.Content.ReadAsStringAsync());
        static string Around(string text, string mark) => text[Math.Max(0, text.IndexOf(mark, StringComparison.Ordinal) - 160)..][..Math.Min(260, text.Length - Math.Max(0, text.IndexOf(mark, StringComparison.Ordinal) - 160))];
    }

    [Fact]
    public Task NutritionNeverSeesOtherSectors() => CheckAsync(null);

    [PostgresFact]
    public async Task NutritionNeverSeesOtherSectorsInAnyScreen()
    {
        await EmptyAsync();
        await CheckAsync(database);
    }

    /// <summary>O filtro geral só oferece tipos e produtos do acesso; quem administra também recebe o produto sem estoque liberado.</summary>
    [Fact]
    public async Task ClassificationForTheFilterFollowsTheAccess()
    {
        var (app, h, nutrition, admin) = await StartAsync();
        using var _ = app; using var __ = nutrition; using var ___ = admin;
        const string path = "/api/estoque/classificacao";
        static string[] Read(JsonElement data, string list, string field) => data.GetProperty(list).EnumerateArray().Select(x => x.GetProperty(field).ToString()).ToArray();
        var mine = await JsonAsync(nutrition, path);
        Assert.Equal(["077001", "077002"], Read(mine, "products", "code"));
        Assert.Equal(["Nutrição"], Read(mine, "types", "name"));
        var all = await JsonAsync(admin, path);
        Assert.Contains("088001", Read(all, "products", "code"));
        Assert.Contains("Remédio de teste", Read(all, "types", "name"));
        Assert.Equal(h.Drug.ToString(), all.GetProperty("products").EnumerateArray().Single(p => p.GetProperty("code").GetString() == "088001").GetProperty("typeId").ToString());
    }

    [PostgresFact]
    public async Task TotalsCountOnlyAllowedProductsAndStocks()
    {
        await EmptyAsync();
        var (app, h, nutrition, admin) = await StartAsync(database);
        using var _ = app; using var __ = nutrition; using var ___ = admin;
        // Itens em estoque: os dois produtos da nutrição, com o saldo só da copa.
        var stock = await JsonAsync(nutrition, "/api/estoque/itens");
        Assert.Equal(2, stock.GetProperty("summary").GetProperty("products").GetInt32());
        Assert.Equal([(7m, "077001"), (11m, "077002")], stock.GetProperty("rows").EnumerateArray()
            .Select(r => (r.GetProperty("stock").GetDecimal(), r.GetProperty("code").GetString()!)).OrderBy(r => r.Item2));
        Assert.True((await JsonAsync(admin, "/api/estoque/itens")).GetProperty("summary").GetProperty("products").GetInt32() > 2);
        // Lotes que venceram com saldo: dois da copa contra os do hospital inteiro.
        async Task<int> Lost(HttpClient client) => (await JsonAsync(client, "/api/inteligencia/acuracia")).GetProperty("losses").EnumerateArray().Sum(l => l.GetProperty("lots").GetInt32());
        Assert.Equal(2, await Lost(nutrition));
        Assert.True(await Lost(admin) >= 9);
        // Ficha do produto dividido com a farmácia: saldo e lotes da copa, sem cobertura nem previsão de ruptura.
        var sheet = await JsonAsync(nutrition, "/api/estoque/produtos/077002");
        var kpis = sheet.GetProperty("kpis");
        Assert.Equal((11m, true), (kpis.GetProperty("total").GetDecimal(), kpis.GetProperty("shared").GetBoolean()));
        Assert.Equal(JsonValueKind.Null, kpis.GetProperty("coverage").ValueKind);
        var whole = (await JsonAsync(admin, "/api/estoque/produtos/077002")).GetProperty("kpis");
        Assert.Equal((11m + AccessHospital.HiddenShare, false), (whole.GetProperty("total").GetDecimal(), whole.GetProperty("shared").GetBoolean()));
        Assert.NotEqual(JsonValueKind.Null, whole.GetProperty("coverage").ValueKind);
        // O produto só da copa tem a cobertura calculada: 7 unidades a 3 por dia.
        Assert.False((await JsonAsync(nutrition, "/api/estoque/produtos/077001")).GetProperty("kpis").GetProperty("shared").GetBoolean());
    }

    private static async Task<JsonElement> JsonAsync(HttpClient client, string path)
    {
        var response = await client.GetAsync(path);
        Assert.True(response.IsSuccessStatusCode, $"{path}: {(int)response.StatusCode}");
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    [Fact]
    public Task DirectAccessByIdAndWritesOutsideTheScopeAnswer404() => CheckDirectAsync(null);

    [PostgresFact]
    public async Task DirectAccessByIdAndWritesOutsideTheScopeAnswer404InTheDatabase()
    {
        await EmptyAsync();
        await CheckDirectAsync(database);
    }

    private static async Task CheckDirectAsync(IDbContextFactory<AppDbContext>? store)
    {
        var memory = store == null;
        store ??= new ApiTestApp.MockStore();
        var (app, h, nutrition, admin) = await StartAsync(store);
        using var _ = app; using var __ = nutrition; using var ___ = admin;
        var before = await SnapshotAsync(store);
        var wrong = new List<string>();
        async Task Expect(HttpStatusCode expected, string path, object? body = null)
        {
            var response = body == null ? await nutrition.GetAsync(path) : await nutrition.PostAsJsonAsync(path, body);
            var text = await response.Content.ReadAsStringAsync();
            if (response.StatusCode != expected || text.Contains(AccessHospital.Secret)) wrong.Add($"{path} {JsonSerializer.Serialize(body)}: {(int)response.StatusCode} {text[..Math.Min(200, text.Length)]}");
        }
        // Gravações com trava do PostgreSQL: só com o banco de teste.
        Task Locked(string path, object body) => memory ? Task.CompletedTask : Expect(HttpStatusCode.NotFound, path, body);
        object Product(int? stock = null) => new { settings = new { version = 0, factor = 1, priceFactor = 1, defaultStock = stock }, typeId = h.Nutrition, species = Array.Empty<int>(), restock = "Automatic", classifiedAt = (string?)null };
        foreach (var (id, code) in h.Hidden.Zip(["088001", "088002", "088003", "088004", "088005"]))
        {
            await Expect(HttpStatusCode.NotFound, $"/api/estoque/produtos/{code}");
            await Expect(HttpStatusCode.NotFound, $"{Settings}/produtos/{code}");
            await Expect(HttpStatusCode.NotFound, $"/api/inteligencia/criticidade/{id}/historico");
            await Expect(HttpStatusCode.NotFound, $"/api/acompanhamento/solicitacoes/{id}");
            await Expect(HttpStatusCode.NotFound, $"/api/compras/entregas/historico?solicitacao={h.MixedRequest}&codigo={code.TrimStart('0')}&unidade=UN");
            await Locked($"{Settings}/produtos/{id}", Product());
            await Expect(HttpStatusCode.NotFound, $"/api/inteligencia/criticidade/{id}", new { criticality = XyzCriticality.X, expectedVersion = 1 });
            await Expect(HttpStatusCode.NotFound, $"/api/estoque/criticos/{id}/retirada", new { reason = "x" });
            await Expect(HttpStatusCode.NotFound, $"/api/estoque/criticos/{id}/retorno", new { });
            await Expect(HttpStatusCode.NotFound, "/api/estoque/familias/vinculos", new { itemId = h.Diet, masterItemId = id });
            await Expect(HttpStatusCode.NotFound, "/api/estoque/familias/vinculos", new { itemId = id, masterItemId = h.Diet });
            await Expect(HttpStatusCode.NotFound, "/api/estoque/familias/recusas", new { itemId = id, masterItemId = h.Diet });
            await Locked($"{Settings}/estoques/{h.Kitchen}/produtos/{id}", new { linked = true });
            await Expect(HttpStatusCode.NotFound, $"/api/acompanhamento/{h.Invoice}/produtos", new { itemId = id, quantity = 1, receivedOn = AccessHospital.Today });
            await Expect(HttpStatusCode.NotFound, "/api/compras/entregas", new { solicitationId = h.MixedRequest, code = code.TrimStart('0'), unit = "UN", version = 1, note = "x" });
        }
        // Estoque fora do acesso, com produto permitido.
        await Expect(HttpStatusCode.NotFound, $"{Settings}/estoques/{h.Pharmacy}/produtos");
        await Locked($"{Settings}/estoques/{h.Pharmacy}/pedido", new { role = (string?)null });
        await Locked($"{Settings}/estoques/{h.Pharmacy}/nome", new { name = "X" });
        await Locked($"{Settings}/estoques/{h.Pharmacy}/produtos/{h.Diet}", new { linked = true });
        await Locked($"{Settings}/estoques/{h.Pharmacy}/produtos/vinculos", new { itemIds = new[] { h.Diet } });
        await Expect(HttpStatusCode.NotFound, "/api/reposicao/997/contagens");
        await Expect(HttpStatusCode.NotFound, "/api/reposicao/997/contagens", new { id = Guid.NewGuid(), itemId = h.Divided, expected = AccessHospital.HiddenShare, counted = 1, unit = "UN" });
        await Locked($"/api/reposicao/separacoes/{h.HiddenPick}/exclusao", new { });
        await Locked($"/api/reposicao/separacoes/{h.DietPick}/exclusao", new { });
        await Expect(HttpStatusCode.NotFound, "/api/reposicao/separacoes", new { id = Guid.NewGuid(), destination = "997", source = "1059", itemId = h.Divided, unit = "UN",
            lots = new[] { new { batch = "L", quantity = 1 } } });
        // SC só de outro setor não existe para a nutrição; na SC dividida ela vê os próprios itens e não encerra os dos outros.
        await Expect(HttpStatusCode.NotFound, $"{Solicitations}/{h.HiddenRequest}/encerramento", new { });
        await Expect(HttpStatusCode.Conflict, $"{Solicitations}/{h.MixedRequest}/encerramento", new { });
        // Pedido de compras e cadastros de todos os setores pedem acesso completo; usuários, administrador.
        foreach (var path in new[] { "/api/compras/pedidos", $"/api/compras/pedidos/{Guid.NewGuid()}", "/api/usuarios", "/api/usuarios/auditoria", "/api/trello/status" })
            await Expect(HttpStatusCode.Forbidden, path);
        foreach (var path in new[] { "/api/compras/pedidos", Settings + "/carrinhos", Settings + "/tipos", $"{Settings}/tipos/{h.Nutrition}", Settings + "/especies", Settings + "/grupos",
            "/api/estoque/atencao/limites", "/api/usuarios" })
            await Expect(HttpStatusCode.Forbidden, path, new { });
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
        Assert.Equal(before, await SnapshotAsync(store));

        // O mesmo tipo de gravação funciona no que é da nutrição.
        async Task Works(string path, object body)
        {
            var response = await nutrition.PostAsJsonAsync(path, body);
            Assert.True(response.IsSuccessStatusCode, $"{path}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
        }
        await Works($"/api/estoque/criticos/{h.Diet}/retirada", new { reason = "x" });
        await Works($"/api/inteligencia/criticidade/{h.Diet}", new { criticality = XyzCriticality.X, expectedVersion = 1 });
        await Works($"/api/acompanhamento/{h.Invoice}/produtos", new { itemId = h.Diet, quantity = 1, receivedOn = AccessHospital.Today });
        await Works("/api/compras/entregas", new { solicitationId = h.MixedRequest, code = "77001", unit = "UN", version = 1, note = "x" });
        if (!memory) await Works($"{Settings}/estoques/{h.Kitchen}/produtos/vinculos", new { itemIds = new[] { h.Diet } });
    }

    [Fact]
    public void ImportShowsOnlyAllowedProductsAndKeepsTheErrorWithoutTheHiddenCode()
    {
        var viewer = new AccessScope { ItemCodes = ["077001"] };
        var preview = new MonthlyImportPreviewDto
        {
            Products = [new("077001", "DIETA"), new("088001", AccessHospital.Secret)], CanConfirm = true,
            Issues = [new() { ItemCode = "088001", Message = "Unidade do produto 088001 mudou.", Code = "Unit" }, new() { ItemCode = "077001", Message = "Sem preço." }],
        };
        var mine = preview.For(viewer);
        Assert.Equal((1, "077001", true), (mine.HiddenProducts, Assert.Single(mine.Products).ProductCode, mine.CanConfirm));
        Assert.Equal(["Unidade do produto fora do seu acesso mudou.", "Sem preço."], mine.Issues.Select(i => i.Message));
        Assert.DoesNotContain("088001", JsonSerializer.Serialize(mine));
        Assert.Same(preview, preview.For(AccessScope.System));
        StockMirrorDifference[] differences = [new("088001", AccessHospital.Secret, 1, 2), new("077001", "DIETA", 1, 2)];
        Assert.Equal("077001", Assert.Single(differences.For(viewer)).Code);
    }

    [Fact]
    public async Task PurchasingOpensOnlyWithEveryStockAndType()
    {
        var (app, h, nutrition, admin) = await StartAsync();
        using var _ = app; using var __ = nutrition; using var ___ = admin;
        const string orders = "/api/compras/pedidos";
        Assert.Equal(HttpStatusCode.Forbidden, (await nutrition.GetAsync(orders)).StatusCode);
        Assert.DoesNotContain("Purchasing", await nutrition.GetStringAsync("/api/auth/me"));
        await using var db = ApiTestApp.Db(app);
        var user = (await db.Users.SingleAsync(u => u.UserName == "nutricao")).Id;
        var (stocks, types) = (await db.Locations.Select(l => l.Id).ToArrayAsync(), await db.Set<CatalogType>().Select(t => t.Id).ToArrayAsync());
        await ApiTestApp.ScopeAsync(app, user, stocks, [h.Nutrition]);
        Assert.Equal(HttpStatusCode.Forbidden, (await nutrition.GetAsync(orders)).StatusCode);
        await ApiTestApp.ScopeAsync(app, user, [h.Kitchen], types);
        Assert.Equal(HttpStatusCode.Forbidden, (await nutrition.GetAsync(orders)).StatusCode);
        await ApiTestApp.ScopeAsync(app, user, stocks, types);
        (await nutrition.GetAsync(orders)).EnsureSuccessStatusCode();
        Assert.Contains("PurchasingView", await nutrition.GetStringAsync("/api/auth/me"));
        // Acesso completo sem a funcionalidade também não abre.
        await ApiTestApp.FeaturesAsync(app, user, Feature.StockView);
        Assert.Equal(HttpStatusCode.Forbidden, (await nutrition.GetAsync(orders)).StatusCode);
        // Nem o acesso completo mostra produto sem tipo gravado ou sem estoque: esses ficam com o administrador até serem classificados.
        var found = await nutrition.GetStringAsync("/api/estoque/produtos?busca=SEGREDO");
        Assert.Contains("088005", found);
        Assert.DoesNotContain("088003", found);
        Assert.DoesNotContain("088004", found);
    }

    [PostgresFact]
    public async Task HiddenStockShowsOnlyItsNameInTransfers()
    {
        await EmptyAsync();
        var (app, h, nutrition, admin) = await StartAsync(database);
        using var _ = app; using var __ = nutrition; using var ___ = admin;
        await using var db = database.CreateDbContext();
        var user = (await db.Users.SingleAsync(u => u.UserName == "nutricao")).Id;
        // Farmácia (997) com medicamentos: o fracionamento (1059), de onde vem a reposição, continua fora do acesso.
        await ApiTestApp.ScopeAsync(app, user, [h.Pharmacy], [h.Drug]);
        foreach (var path in new[] { "/api/reposicao/diaria", "/api/reposicao/fracionamento", "/api/reposicao/indicadores", "/api/reposicao/avisos", "/api/inicio/painel", "/api/estoque/produtos/088005" })
        {
            var mine = System.Text.RegularExpressions.Regex.Unescape(await nutrition.GetStringAsync(path));
            Assert.DoesNotContain("98765", mine);
            Assert.DoesNotContain("98768", mine);
        }
        var daily = await JsonAsync(nutrition, "/api/reposicao/diaria");
        Assert.Equal("997", Assert.Single(daily.GetProperty("sites").EnumerateArray()).GetProperty("code").GetString());
        var whole = await JsonAsync(admin, "/api/reposicao/diaria");
        Assert.Equal(2, whole.GetProperty("sites").GetArrayLength());
        Assert.Contains("98765", whole.GetRawText());
        // Contagem só no estoque liberado.
        (await nutrition.GetAsync("/api/reposicao/997/contagens")).EnsureSuccessStatusCode();
        foreach (var stock in new[] { "998", "1059" }) Assert.Equal(HttpStatusCode.NotFound, (await nutrition.GetAsync($"/api/reposicao/{stock}/contagens")).StatusCode);
    }

    /// <summary>Padrão, abastecimento direto e mínimo gravados em estoque de fora: quem não o vê salva o resto do produto sem tocar neles.</summary>
    [PostgresFact]
    public async Task ProductSettingsKeepWhatBelongsToAHiddenStock()
    {
        await EmptyAsync();
        var (app, h, nutrition, admin) = await StartAsync(database);
        using var _ = app; using var __ = nutrition; using var ___ = admin;
        await using (var db = database.CreateDbContext())
        {
            db.Add(new StockExportRule { ItemId = h.Divided, DirectTo997 = true, Minimum = 4321, MinimumLocationId = h.Pharmacy, Version = 1 });
            db.Add(new ItemCatalogSettings { ItemId = h.Divided, DefaultLocationId = h.Pharmacy, LocationOnly = true, Version = 1 });
            await db.SaveChangesAsync();
        }
        var read = await nutrition.GetAsync(Settings + "/produtos/077002");
        var text = await read.Content.ReadAsStringAsync();
        Assert.True(read.IsSuccessStatusCode, text);
        Assert.DoesNotContain("4321", text);
        Assert.DoesNotContain("\"997\"", text);
        var product = JsonSerializer.Deserialize<JsonElement>(text);
        var web = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var settings = product.GetProperty("settings").Deserialize<Services.Implementatios.ExportSettings>(web)!;
        Assert.Equal((true, true, null, null, null), (settings.DefaultElsewhere, settings.MinimumElsewhere, settings.DefaultStock, settings.Minimum, settings.MinimumLocationId));
        Assert.Equal(["2001"], settings.Stocks!);
        var classified = product.GetProperty("classifiedAt").GetString();
        async Task<HttpStatusCode> Save(Services.Implementatios.ExportSettings input) => (await nutrition.PostAsJsonAsync($"{Settings}/produtos/{h.Divided}",
            new { settings = input, typeId = h.Nutrition, species = Array.Empty<int>(), restock = "Automatic", classifiedAt = classified })).StatusCode;
        async Task<string> Saved()
        {
            await using var db = database.CreateDbContext();
            var rule = await db.Set<StockExportRule>().SingleAsync(r => r.ItemId == h.Divided);
            var links = await db.ItemStockLinks.Where(l => l.ItemId == h.Divided).OrderBy(l => l.LocationId).Select(l => l.LocationId).ToListAsync();
            return $"{rule.DirectTo997} {rule.Minimum:0} {rule.MinimumLocationId} fator {rule.Factor:0} {(await db.Set<ItemCatalogSettings>().SingleAsync(c => c.ItemId == h.Divided)).DefaultLocationId} {string.Join(",", links)}";
        }
        var before = await Saved();
        foreach (var change in new[]
        {
            settings with { DirectTo997 = false }, settings with { DefaultStock = "2001", DefaultElsewhere = false }, settings with { DefaultStock = "2001" },
            settings with { Minimum = 5, MinimumLocationId = h.Kitchen }, settings with { MinimumElsewhere = false },
        })
            Assert.InRange((int)await Save(change), 400, 409);
        Assert.Equal(before, await Saved());
        Assert.Equal(HttpStatusCode.NoContent, await Save(settings with { SourceUnit = "CX", TargetUnit = "UN", Factor = 12, PriceFactor = 12 }));
        Assert.Equal(before.Replace("fator 1 ", "fator 12 "), await Saved());
    }

    /// <summary>Contagem de tudo o que as gravações recusadas poderiam ter mudado.</summary>
    private static async Task<string> SnapshotAsync(IDbContextFactory<AppDbContext> store)
    {
        await using var db = await store.CreateDbContextAsync();
        return JsonSerializer.Serialize(new
        {
            Criticality = await db.ItemCriticalityChanges.CountAsync(), Dismissals = await db.Set<CriticalDismissal>().OrderBy(d => d.Id).Select(d => d.RestoredAt).ToListAsync(),
            Families = await db.ItemFamilyLinks.CountAsync(), Links = await db.ItemStockLinks.CountAsync(), Settings = await db.Set<ItemCatalogSettings>().CountAsync(),
            Types = await db.ItemClassifications.OrderBy(c => c.ItemId).Select(c => new { c.ItemId, c.TypeId }).ToListAsync(),
            Invoice = await db.Set<InvoiceProduct>().CountAsync(), Updates = await db.Set<SolicitationItemUpdate>().CountAsync(), Picks = await db.ReplenishmentPicks.CountAsync(),
            Checks = await db.Set<LocationStockCheck>().CountAsync(), Closed = await db.Set<PurchaseSolicitation>().CountAsync(s => s.ClosedAt != null),
            Stocks = await db.Locations.OrderBy(l => l.Id).Select(l => new { l.Name, l.PurchaseRole }).ToListAsync(), Kits = await db.Set<KitComponent>().CountAsync(),
        });
    }
}
