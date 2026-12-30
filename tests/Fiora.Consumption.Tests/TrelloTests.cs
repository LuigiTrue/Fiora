using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.Options;
using Fiora.Models;
using Fiora.Services.Implementatios;
using Fiora.Services.Interfaces;
using Xunit;

namespace Fiora.Consumption.Tests;

public sealed class TrelloTests
{
    private const string BoardId = "000000000000000000000001";
    private const string CardId = "000000000000000000000002";
    private const string Short = "FioraAb1";
    private const string Key = "synthetic-test-key";
    private const string Token = "synthetic-test-token";
    private static readonly object Account = new { id = "member", username = "teste", fullName = "Conta de teste" };
    private static readonly object Board = new {
        id = BoardId, name = "Quadro", shortLink = Short, closed = false,
        lists = new[] { new { id = "list", name = "Conferir", closed = false } },
        labels = new[] { new { id = "label", name = "", color = "red" } },
        members = new[] { Account },
        customFields = new[] { new { id = "field", name = "Grupo", type = "list",
            options = new[] { new { id = "option", value = new { text = "Teste" } } } } }
    };

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = DateTimeOffset.UnixEpoch;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Fake(Func<Uri, HttpResponseMessage> reply) : HttpMessageHandler
    {
        public int Calls;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Interlocked.Increment(ref Calls);
            Assert.Equal(HttpMethod.Get, request.Method);
            var uri = request.RequestUri!;
            Assert.Equal("https://api.trello.com", uri.GetLeftPart(UriPartial.Authority));
            Assert.DoesNotContain(Key, uri.AbsoluteUri);
            Assert.DoesNotContain(Token, uri.AbsoluteUri);
            Assert.Equal($"OAuth oauth_consumer_key=\"{Key}\", oauth_token=\"{Token}\"", request.Headers.Authorization?.ToString());
            await Task.Yield();
            token.ThrowIfCancellationRequested();
            return reply(uri);
        }
    }

    private static HttpResponseMessage Json(object data) => new(HttpStatusCode.OK) { Content = JsonContent.Create(data) };

    private static TrelloService Make(Fake transport, string board = Short, string token = Token, Clock? time = null)
    {
        var clock = time ?? new Clock();
        var client = new HttpClient(transport) { BaseAddress = new("https://api.trello.com/1/") };
        return new(client, Options.Create(new TrelloOptions { ApiKey = Key, ApiToken = token, BoardId = board }),
            new TrelloState(clock), clock);
    }

    private sealed class FileFake(Func<HttpRequestMessage, HttpResponseMessage> reply) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) => Task.FromResult(reply(request));
    }
    private static TrelloService Files(Func<HttpRequestMessage, HttpResponseMessage> reply) => new(new HttpClient(new FileFake(reply)) { BaseAddress = new("https://api.trello.com/1/") },
        Options.Create(new TrelloOptions { ApiKey = Key, ApiToken = Token, BoardId = Short }), new TrelloState(new Clock()), new Clock());
    private static TrelloAttachment Attachment(long bytes = 4) => new("000000000000000000000009", "NF 1.pdf", "application/pdf", bytes, true);

    [Fact]
    public async Task AttachmentDownloadNeverForwardsTheTokenAndStaysOnTrelloStorage()
    {
        var target = "https://trello-attachments.s3.amazonaws.com/arquivo.pdf";
        var service = Files(request =>
        {
            if (request.RequestUri!.Host == "api.trello.com")
            {
                Assert.Equal("/1/cards/" + CardId + "/attachments/000000000000000000000009/download/NF%201.pdf", request.RequestUri.AbsolutePath);
                Assert.Equal("OAuth", request.Headers.Authorization?.Scheme);
                return new(HttpStatusCode.Found) { Headers = { Location = new(target) } };
            }
            Assert.Null(request.Headers.Authorization);
            return new(HttpStatusCode.OK) { Content = new ByteArrayContent([1, 2, 3, 4]) };
        });
        Assert.Equal([1, 2, 3, 4], await service.DownloadAsync(CardId, Attachment(), 4, default));
        // O tamanho informado pelo Trello pode faltar ou mentir: o limite vale para o que chega.
        Assert.Equal(413, (await Assert.ThrowsAsync<TrelloException>(() => service.DownloadAsync(CardId, Attachment(1), 3, default))).Status);
        Assert.Equal(413, (await Assert.ThrowsAsync<TrelloException>(() => service.DownloadAsync(CardId, Attachment(9), 4, default))).Status);
        target = "https://example.invalid/arquivo.pdf";
        Assert.Equal(502, (await Assert.ThrowsAsync<TrelloException>(() => service.DownloadAsync(CardId, Attachment(), 4, default))).Status);
        Assert.Equal(404, (await Assert.ThrowsAsync<TrelloException>(() => Files(_ => new(HttpStatusCode.NotFound)).DownloadAsync(CardId, Attachment(), 4, default))).Status);
    }

    [Fact]
    public async Task ChecklistItemIsWrittenAndTheAnswerIsChecked()
    {
        const string item = "000000000000000000000008";
        var state = "";
        var service = Files(request =>
        {
            Assert.Equal((HttpMethod.Put, "/1/cards/" + CardId + "/checkItem/" + item), (request.Method, request.RequestUri!.AbsolutePath));
            state = request.Content!.ReadFromJsonAsync<System.Text.Json.JsonElement>().Result.GetProperty("state").GetString()!;
            return Json(new { id = item, state });
        });
        await service.CheckItemAsync(CardId, item, true, default);
        Assert.Equal("complete", state);
        await service.CheckItemAsync(CardId, item, false, default);
        Assert.Equal("incomplete", state);
        Assert.Equal(400, (await Assert.ThrowsAsync<TrelloException>(() => service.CheckItemAsync(CardId, "../x", true, default))).Status);
        Assert.Equal(422, (await Assert.ThrowsAsync<TrelloException>(() => Files(_ => new(HttpStatusCode.Unauthorized)).CheckItemAsync(CardId, item, true, default))).Status);
        await Assert.ThrowsAsync<TrelloException>(() => Files(_ => Json(new { id = item, state = "incomplete" })).CheckItemAsync(CardId, item, true, default));
    }

    [Fact]
    public async Task ConnectionResolvesShortLinkCoalescesReadsAndExpires()
    {
        var clock = new Clock();
        var fake = new Fake(uri => uri.AbsolutePath switch {
            "/1/members/me" => Json(Account),
            "/1/members/me/boards" => Json(new[] { Board }),
            "/1/boards/" + Short when uri.Query.Contains("customFields=true") => Json(Board),
            _ => throw new Xunit.Sdk.XunitException("Consulta inesperada")
        });
        var service = Make(fake, time: clock);
        Assert.Null(service.Status().Connection);
        Assert.Equal(0, fake.Calls);
        var reports = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => service.TestAsync(default)));
        var report = reports[0];
        Assert.Same(report, service.Status().Connection);
        Assert.Equal(BoardId, report.Structure.Board.Id);
        Assert.Equal("list", Assert.Single(report.Structure.Lists).Id);
        Assert.Equal("red", Assert.Single(report.Structure.Labels).Color);
        Assert.Equal(report.Account, Assert.Single(report.Structure.Members));
        Assert.Equal("Teste", Assert.Single(Assert.Single(report.Structure.CustomFields).Options).Text);
        Assert.Equal(2, fake.Calls);
        Assert.Equal(BoardId, Assert.Single(await service.BoardsAsync(default)).Id);
        clock.Now = clock.Now.AddMinutes(2);
        await service.BoardAsync(default);
        Assert.Equal(3, fake.Calls);
        await service.TestAsync(default);
        Assert.Equal(5, fake.Calls);
        clock.Now = clock.Now.AddMinutes(5);
        Assert.Null(service.Status().Connection);
        await service.BoardAsync(default);
        Assert.Equal(6, fake.Calls);
    }

    private static string CardAt(int n) => n.ToString("x24");
    private static object Model(string id, string name, bool closed = false) => new { id, idBoard = BoardId, name, desc = "", closed, isTemplate = true, idLabels = Array.Empty<string>(),
        checklists = new[] { new { name = "Checklist", pos = 1, checkItems = new[] { new { id = CardAt(1), name = "BOLETO", state = "incomplete", pos = 1 } } } } };

    [Fact]
    public async Task HiddenTemplateIsFoundAmongArchivedCardsAndComesFirst()
    {
        const string opme = "PREPARAÇÃO PARA APROVAÇÃO DE PAGAMENTO OPME - NF - FORNECEDOR - VENCIMENTO /12/2026";
        string open = CardAt(900001), hidden = CardAt(500), last = CardAt(1001);
        var archived = new List<string>();
        var fake = new Fake(uri => uri.AbsolutePath switch {
            "/1/boards/" + BoardId + "/cards" when uri.Query.Contains("filter=open") => Json(new[] { Model(open, "PREPARAÇÃO PARA APROVAÇÃO DE PAGAMENTO - NF - FORNECEDOR") }),
            "/1/boards/" + BoardId + "/cards" when uri.Query.Contains("filter=closed") => Archived(uri.Query),
            var path when path == "/1/cards/" + open => Json(Model(open, "PREPARAÇÃO PARA APROVAÇÃO DE PAGAMENTO - NF - FORNECEDOR")),
            var path when path == "/1/cards/" + hidden => Json(Model(hidden, opme, closed: true)),
            _ => throw new Xunit.Sdk.XunitException("Consulta inesperada")
        });
        // Mais de mil cartões arquivados depois do modelo: ele só aparece na segunda página.
        HttpResponseMessage Archived(string query)
        {
            archived.Add(query);
            Assert.Contains("sort=-id", query);
            return query.Contains("before=" + last) ? Json(new[] { new { id = hidden, name = opme, isTemplate = true }, new { id = CardAt(499), name = "OPME ANTIGO", isTemplate = false } })
                : Json(Enumerable.Range(0, 1000).Select(i => new { id = CardAt(2000 - i), name = "NF OPME " + i, isTemplate = false }));
        }
        var service = Make(fake, BoardId);
        // A Captura não procura os ocultos.
        Assert.Equal(open, Assert.Single(await service.TemplatesAsync(BoardId, default)).Id);
        Assert.Empty(archived);
        var templates = await service.TemplatesAsync(BoardId, default, "OPME");
        Assert.Equal([hidden, open], templates.Select(t => t.Id));
        Assert.Equal(opme, templates[0].Name);
        Assert.Equal(2, archived.Count);
        // Nas próximas notas, o modelo já localizado não exige outra busca.
        await service.TemplatesAsync(BoardId, default, "OPME");
        Assert.Equal(2, archived.Count);
    }

    [Theory]
    [InlineData(HttpStatusCode.OK)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task WithoutTheHiddenTemplateTheVisibleOnesStayAvailable(HttpStatusCode archived)
    {
        var fake = new Fake(uri => uri.Query.Contains("filter=closed") ? archived == HttpStatusCode.OK ? Json(Array.Empty<object>()) : new(archived)
            : uri.Query.Contains("filter=open") ? Json(new[] { Model(CardId, "APROVAÇÃO DE PAGAMENTO - NF") }) : Json(Model(CardId, "APROVAÇÃO DE PAGAMENTO - NF")));
        Assert.Equal(CardId, Assert.Single(await Make(fake, BoardId).TemplatesAsync(BoardId, default, "OPME")).Id);
    }

    [Fact]
    public async Task VisibleTemplateWithTheWordDispensesTheArchivedSearch()
    {
        var fake = new Fake(uri => uri.AbsolutePath.EndsWith("/cards") ? uri.Query.Contains("filter=open")
                ? Json(new[] { Model(CardAt(7), "APROVAÇÃO DE PAGAMENTO - NF"), Model(CardAt(8), "Pagamento Opme") }) : throw new Xunit.Sdk.XunitException("Consulta inesperada")
            : Json(Model(uri.Segments[^1], uri.Segments[^1] == CardAt(8) ? "Pagamento Opme" : "APROVAÇÃO DE PAGAMENTO - NF")));
        Assert.Equal([CardAt(8), CardAt(7)], (await Make(fake, BoardId).TemplatesAsync(BoardId, default, "OPME")).Select(t => t.Id));
    }

    [Fact]
    public async Task ReadsArchivedCardsAttachmentMetadataAndCommentsOnlyInConfiguredBoard()
    {
        var fake = new Fake(uri => uri.AbsolutePath switch {
            "/1/boards/" + BoardId => Json(Board),
            "/1/boards/" + BoardId + "/cards" when uri.Query.Contains("filter=all") &&
                uri.Query.Contains("attachments=true") && uri.Query.Contains("before=" + CardId) =>
                Json(Enumerable.Repeat(new { id = CardId, idBoard = BoardId, name = "Nota", idList = "list", closed = true,
                    attachments = new[] { new { id = "a", name = "nota.pdf", isUpload = true, bytes = 123, url = "omitir" } } }, 100)),
            "/1/cards/" + CardId => Json(new { idBoard = BoardId }),
            "/1/cards/" + BoardId => Json(new { idBoard = "other" }),
            "/1/cards/" + CardId + "/actions" when uri.Query.Contains("filter=commentCard") =>
                Json(new[] { new { id = "action", type = "commentCard", date = DateTimeOffset.UnixEpoch,
                    idMemberCreator = "member", data = new { text = "Conferido", board = new { id = BoardId }, card = new { id = CardId } } } }),
            _ => throw new Xunit.Sdk.XunitException("Consulta inesperada")
        });
        var service = Make(fake, BoardId);
        var cards = await service.CardsAsync(CardId, default);
        Assert.Equal(CardId, cards.NextBefore);
        Assert.True(cards.Items[0].Archived);
        Assert.Equal("nota.pdf", Assert.Single(cards.Items[0].Attachments).Name);
        Assert.Equal("Conferido", Assert.Single((await service.CommentsAsync(CardId, null, default)).Items).Text);
        Assert.Equal(404, (await Assert.ThrowsAsync<TrelloException>(() => service.CommentsAsync(BoardId, null, default))).Status);
        Assert.Equal(5, fake.Calls);
    }

    [Fact]
    public async Task InvalidConfigurationPathsAndCancellationDoNotReachTrello()
    {
        var fake = new Fake(_ => Json(Board));
        var service = Make(fake, "../cards");
        Assert.False(service.Status().BoardConfigured);
        await Assert.ThrowsAsync<TrelloException>(() => service.BoardAsync(default));
        await Assert.ThrowsAsync<TrelloException>(() => service.CardsAsync("?before=x", default));
        await Assert.ThrowsAsync<TrelloException>(() => service.CommentsAsync("../cards", null, default));
        await Assert.ThrowsAsync<TrelloException>(() => Make(fake, token: "").AccountAsync(default));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.AccountAsync(new(true)));
        Assert.Equal(0, fake.Calls);
    }

    [Theory]
    [InlineData(401, 502)]
    [InlineData(403, 502)]
    [InlineData(404, 404)]
    [InlineData(500, 503)]
    [InlineData(504, 504)]
    [InlineData(200, 502)]
    public async Task ProviderMessagesDoNotLeak(int status, int expected)
    {
        var fake = new Fake(_ => new((HttpStatusCode)status) { Content = new StringContent(Key + Token) });
        var ex = await Assert.ThrowsAsync<TrelloException>(() => Make(fake).AccountAsync(default));
        Assert.Equal(expected, ex.Status);
        Assert.DoesNotContain(Token, ex.Message);
        Assert.DoesNotContain(Key, ex.Message);
        Assert.Equal(1, fake.Calls);
    }

    [Fact]
    public async Task DistinguishesInvalidKeyAndBlocksCredentialReflection()
    {
        var keyError = new Fake(_ => new(HttpStatusCode.Unauthorized) { Content = new StringContent("invalid key") });
        var error = await Assert.ThrowsAsync<TrelloException>(() => Make(keyError).AccountAsync(default));
        Assert.Contains("chave da API", error.Message);
        var reflected = new Fake(_ => Json(new { id = "member", username = "account", fullName = "text " + Token }));
        var blocked = await Assert.ThrowsAsync<TrelloException>(() => Make(reflected).AccountAsync(default));
        Assert.Equal(502, blocked.Status);
        Assert.DoesNotContain(Token, blocked.Message);
    }

    [Fact]
    public async Task ThrottlingHonorsBothWindowsAndRetryAfter()
    {
        var time = new Clock();
        var fake = new Fake(_ => new(HttpStatusCode.TooManyRequests) { Headers = { RetryAfter = new(TimeSpan.FromSeconds(45)) } });
        var service = Make(fake, time: time);
        for (var i = 0; i < 2; i++)
            Assert.Equal(45, (await Assert.ThrowsAsync<TrelloException>(() => service.AccountAsync(default))).RetryAfter);
        Assert.Equal(1, fake.Calls);
        var account = new Fake(_ => throw new TaskCanceledException());
        var limited = Make(account, time: time);
        for (var i = 0; i < 100; i++)
            Assert.Equal(504, (await Assert.ThrowsAsync<TrelloException>(() => limited.AccountAsync(default))).Status);
        Assert.Equal(10, (await Assert.ThrowsAsync<TrelloException>(() => limited.BoardAsync(default))).RetryAfter);
        time.Now = time.Now.AddSeconds(10);
        Assert.Equal(890, (await Assert.ThrowsAsync<TrelloException>(() => limited.AccountAsync(default))).RetryAfter);
        Assert.Equal(100, account.Calls);
        time.Now = time.Now.AddSeconds(890);
        Assert.Equal(504, (await Assert.ThrowsAsync<TrelloException>(() => limited.AccountAsync(default))).Status);
    }
}
