using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;
using Fiora.Infrastructure.Json;
using Fiora.Models;
using Fiora.Services.Implementatios;
using Fiora.Services.Interfaces;
using Xunit;

namespace Fiora.Consumption.Tests;

public sealed class TrelloCardTests : IDisposable
{
    private const string Board = "000000000000000000000001";
    private const string Model = "000000000000000000000002";
    private const string Card = "000000000000000000000003";
    private const string List = "000000000000000000000004";
    private const string Name = "PREPARAÇAO PARA APROVAÇÃO DE PAGAMENTO - NF - FORNECEDOR - COTAÇÃO - VENCIMENTO 01/2027";
    private static readonly string[] Items = ["NF assinada", "Boleto", "Cotação"];
    private static string Item(int i, bool copy = false) => (i + (copy ? 20 : 10)).ToString("D24");
    private readonly string folder = Directory.CreateTempSubdirectory().FullName;
    private readonly SigningLookup lookup;
    private readonly InvoiceCardRequest input;
    private readonly Fake fake = new();
    private readonly InvoiceCardService service;
    private readonly SigningStore store;

    private static string PortalKey(int number)
    {
        var prefix = "3526111234567800019555001" + number.ToString("D9") + "112345678";
        var sum = prefix.Reverse().Select((ch,i) => (ch - '0') * (i % 8 + 2)).Sum();
        return prefix + ((11 - sum % 11) % 11 % 10);
    }

    public TrelloCardTests()
    {
        var key = PortalKey(2849);
        lookup = new() { Key = key, Sandbox = true };
        input = new() { Key = key, Sandbox = true, TemplateId = Model, ListId = List, TaskIds = [Item(0), Item(1), Item(2)],
            CheckedIds = [Item(1), Item(2)], Due = new(2027, 1, 5), Title = "NF 2849", Description = "Teste" };
        var config = new ConfigurationBuilder().AddInMemoryCollection().Build();
        config["Autentique:StoragePath"] = folder;
        store = new SigningStore(config, new EphemeralDataProtectionProvider(), new TestEnvironment());
        store.Write(SigningStore.Id(key, true), new SigningEntry(key, "digest", "user", [],
            new("NF 2849", true, "sent", DateTimeOffset.UtcNow, "doc", null, [])));
        var client = new HttpClient(fake) { BaseAddress = new("https://api.trello.com/1/") };
        var options = Options.Create(new TrelloOptions { BoardId = Board, ApiKey = "test-key", ApiToken = "test-token" });
        service = new(new TrelloService(client, options, new TrelloState(TimeProvider.System), TimeProvider.System), store, config);
    }

    private sealed class TestEnvironment : IWebHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Testing";
        public string WebRootPath { get; set; } = "";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public string ApplicationName { get; set; } = "Test";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed class Fake : HttpMessageHandler
    {
        public int Creates;
        public bool Timeout;
        public bool FailLast;
        public bool WrongBoard;
        public bool Denied;
        public bool Archived;
        public readonly List<string> Updates = [];
        private string description = "";
        private static HttpResponseMessage Json(object data) => new(HttpStatusCode.OK) { Content = JsonContent.Create(data) };
        private object Link => new { id = Card, idBoard = Board, desc = description, shortUrl = "https://trello.com/c/abcd1234", closed = Archived };
        private object Details(bool copy) => new {
            id = copy ? Card : Model, idBoard = WrongBoard ? "other" : Board, isTemplate = !copy, closed = Archived,
            name = Name, desc = copy ? description : "", idLabels = Array.Empty<string>(), idList = List,
            shortUrl = "https://trello.com/c/abcd1234", attachments = Array.Empty<object>(),
            checklists = new[] { new { name = "Checklist", pos = 1, checkItems = Items.Select((name,i) =>
                new { name, pos = i, id = Item(i,copy), state = copy && Updates.Contains(Item(i,true)) ? "complete" : "incomplete" }) } }
        };

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var uri = request.RequestUri!;
            Assert.Equal("OAuth", request.Headers.Authorization?.Scheme);
            Assert.DoesNotContain("test-token", uri.AbsoluteUri);
            if (request.Method == HttpMethod.Get) return uri.AbsolutePath switch {
                "/1/boards/" + Board => Json(new { id = Board, shortLink = "abcd1234", name = "Quadro", closed = false,
                    lists = new[] { new { id = List, name = "Caixa", closed = false } },
                    labels = Array.Empty<object>(), members = Array.Empty<object>(), customFields = Array.Empty<object>() }),
                "/1/boards/" + Board + "/cards" when uri.Query.Contains("isTemplate") =>
                    Json(new[] { new { id = Model, name = Name, isTemplate = true, closed = false } }),
                "/1/boards/" + Board + "/cards" => Json(new[] { Link }),
                "/1/cards/" + Model => Json(Details(false)),
                "/1/cards/" + Card => Json(Details(true)),
                _ => throw new Xunit.Sdk.XunitException("Consulta inesperada")
            };
            var data = await request.Content!.ReadFromJsonAsync<JsonElement>(token);
            if (request.Method == HttpMethod.Post)
            {
                Assert.Equal("/1/cards", uri.AbsolutePath);
                Assert.Equal(Model, data.GetProperty("idCardSource").GetString());
                Assert.Equal("checklists", data.GetProperty("keepFromSource").GetString());
                Assert.Equal("2027-01-05T23:59:00-03:00", data.GetProperty("due").GetString());
                Assert.Equal(List, data.GetProperty("idList").GetString());
                Assert.False(data.TryGetProperty("key", out _));
                description = data.GetProperty("desc").GetString()!;
                Assert.StartsWith("Teste\n\nFiora · ", description);
                Creates++;
                if (Denied) return new(HttpStatusCode.Forbidden);
                if (Timeout) throw new TaskCanceledException();
                return Json(Link);
            }
            Assert.Equal(HttpMethod.Put, request.Method);
            if (uri.AbsolutePath == "/1/cards/" + Card)
            {
                Assert.False(data.GetProperty("closed").GetBoolean());
                Archived = false;
                return Json(Link);
            }
            Assert.StartsWith("/1/cards/" + Card + "/checkItem/", uri.AbsolutePath);
            var id = uri.Segments.Last();
            Assert.Contains(id, new[] { Item(1,true), Item(2,true) });
            Assert.Equal("complete", data.GetProperty("state").GetString());
            if (FailLast && id == Item(2,true)) return new(HttpStatusCode.ServiceUnavailable);
            Updates.Add(id);
            return Json(new { id, state = "complete" });
        }
    }

    [Fact]
    public async Task PreviewDoesNotWriteAndConfirmationOnlyUpdatesTheCopyOnce()
    {
        var plan = await service.PrepareAsync(lookup, default);
        Assert.Equal(Items, plan.Template!.Tasks.Select(t => t.Name));
        Assert.Equal(Model, Assert.Single(plan.Templates!).Id);
        Assert.Equal(0, fake.Creates);
        Assert.Equal("created", (await service.CreateAsync(input, default)).Status);
        var repeated = await service.CreateAsync(input, default);
        Assert.Equal(("existing", Card), (repeated.Status, repeated.Card!.Id));
        Assert.Equal(1, fake.Creates);
        // A chave fica com o cartão, para a nota que não tem ficha no banco também receber os anexos.
        Assert.Equal(lookup.Key, Fiora.Services.Tracking.CapturedCards.Keys(store, true)[Card]);
        Assert.Equal(new[] { Item(1,true), Item(2,true) }, fake.Updates);
    }

    [Fact]
    public async Task ExistingCardWarnsAndOnlyAConfirmationCreatesAnother()
    {
        await service.CreateAsync(input, default);
        var plan = await service.PrepareAsync(lookup, default);
        Assert.Equal(("existing", Card), (plan.Status, plan.Card!.Id));
        Assert.Contains("Já existe um cartão", plan.Notice);
        // O modelo e as listas já vêm: a pessoa pode seguir direto para outro cartão.
        Assert.NotNull(plan.Template);
        Assert.Single(plan.Lists);
        Assert.Equal(Card, (await service.UseAsync(new() { Key = input.Key, Sandbox = true, CardId = Card }, default)).Card!.Id);
        Assert.Equal(409, (await Assert.ThrowsAsync<TrelloException>(() => service.UseAsync(new() { Key = input.Key, Sandbox = true, CardId = Model }, default))).Status);
        Assert.Equal(1, fake.Creates);
        Assert.Equal("created", (await service.CreateAsync(input with { Confirmed = true }, default)).Status);
        Assert.Equal(2, fake.Creates);
    }

    [Fact]
    public async Task ArchivedCardIsMentionedButDoesNotStopTheNextOne()
    {
        await service.CreateAsync(input, default);
        fake.Archived = true;
        var plan = await service.PrepareAsync(lookup, default);
        Assert.Equal("registered", plan.Status);
        Assert.Null(plan.Card);
        Assert.Contains("arquivado", plan.Notice);
        Assert.Equal("registered", (await service.CreateAsync(input, default)).Status);
        Assert.Equal(1, fake.Creates);
    }

    [Fact]
    public async Task CardDoesNotDependOnTheSignatureRequest()
    {
        var other = PortalKey(2850);
        var plan = await service.PrepareAsync(new() { Key = other, Sandbox = true }, default);
        Assert.Equal("ready", plan.Status);
        Assert.Equal("created", (await service.CreateAsync(input with { Key = other, Title = "NF 2850" }, default)).Status);
        Assert.Equal(1, fake.Creates);
    }

    [Fact]
    public async Task CopyOfAnArchivedTemplateGoesBackToTheList()
    {
        fake.Archived = true;
        Assert.Equal("created", (await service.CreateAsync(input, default)).Status);
        Assert.False(fake.Archived);
        Assert.Equal(1, fake.Creates);
        Assert.Equal(new[] { Item(1,true), Item(2,true) }, fake.Updates);
    }

    [Fact]
    public async Task PartialChecklistCanResumeWithoutRepeatingEarlierWrites()
    {
        fake.FailLast = true;
        Assert.Equal("partial", (await service.CreateAsync(input, default)).Status);
        fake.FailLast = false;
        Assert.Equal("partial", (await service.PrepareAsync(lookup, default)).Status);
        Assert.Equal("created", (await service.CompleteAsync(lookup, default)).Status);
        Assert.Equal(1, fake.Creates);
        Assert.Equal(new[] { Item(1,true), Item(2,true) }, fake.Updates);
    }

    [Fact]
    public async Task TimeoutRequiresReconciliationBeforeFinishingTheChecklist()
    {
        fake.Timeout = true;
        Assert.Equal("unknown", (await service.CreateAsync(input, default)).Status);
        Assert.Equal("unknown", (await service.CreateAsync(input, default)).Status);
        Assert.Equal(Card, (await service.PrepareAsync(lookup, default)).Card!.Id);
        Assert.Equal("created", (await service.CompleteAsync(lookup, default)).Status);
        Assert.Equal(1, fake.Creates);
    }

    [Fact]
    public async Task RequiresKeyBoardListAndTemplateAndRejectsSecretInDescription()
    {
        await Assert.ThrowsAsync<TrelloException>(() => service.PrepareAsync(lookup with { Key = new string('1', 44) }, default));
        await Assert.ThrowsAsync<TrelloException>(() => service.CreateAsync(input with { Sandbox = false }, default));
        await Assert.ThrowsAsync<TrelloException>(() => service.CreateAsync(input with { ListId = Card }, default));
        await Assert.ThrowsAsync<TrelloException>(() => service.CreateAsync(input with { TemplateId = Card }, default));
        await Assert.ThrowsAsync<TrelloException>(() => service.CreateAsync(input with { Description = input.Key }, default));
        fake.WrongBoard = true;
        await Assert.ThrowsAsync<TrelloException>(() => service.CreateAsync(input, default));
        Assert.Equal(0, fake.Creates);
    }

    [Fact]
    public async Task ExplicitDenialAllowsManualRetry()
    {
        fake.Denied = true;
        var error = await Assert.ThrowsAsync<TrelloException>(() => service.CreateAsync(input, default));
        Assert.Equal(422, error.Status);
        fake.Denied = false;
        Assert.Equal("created", (await service.CreateAsync(input, default)).Status);
    }

    public void Dispose() => Directory.Delete(folder, true);
}
