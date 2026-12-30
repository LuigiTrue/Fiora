using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Infrastructure.Json;
using Fiora.Models;
using Fiora.Services.Interfaces;
using Fiora.Services.Opme;
using Fiora.Services.Tracking;
using Xunit;

namespace Fiora.Consumption.Tests;

// Trello e Autentique simulados em memória. Pacientes, notas e fornecedores são inventados.
public sealed class OpmeServiceTests : IDisposable
{
    private const string Board = "100000000000000000000001", List = "100000000000000000000002", Model = "100000000000000000000003", Hand = "100000000000000000000009";
    private static readonly string[] Items = ["NF CONFERIDA E ATESTADA, NUMERO DA COTAÇÃO, CONTRATO DE GESTÃO", "BOLETO",
        "MV - DOCUMENTO DE ENTRADA DE PRODUTOS ASSINADO", "MV - DOCUMENTO DE SAIDA DE PRODUTOS", "CHECK-LIST UTILIZAÇÃO DE OPME", "CONFERIR COM O SETOR"];
    private static readonly byte[] Bytes = "%PDF-1.4 teste %%EOF"u8.ToArray();
    private readonly string key = OpmePdfTests.Key(900123);
    private readonly string folder = Directory.CreateTempSubdirectory().FullName;
    private readonly Factory factory = new();
    private readonly TrelloFake trello = new();
    private readonly SignFake sign = new();
    private readonly SigningStore vault;
    private readonly OpmeStore store;
    private readonly OpmeService service;
    private readonly InvoiceDocuments documents;

    public OpmeServiceTests()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection().Build();
        config["Autentique:StoragePath"] = folder;
        config["Tracking:SourceListId"] = List;
        vault = new(config, new EphemeralDataProtectionProvider(), new Env());
        store = new(vault, config);
        documents = new(factory, trello, vault, config);
        service = new(store, trello, sign, documents, factory, TimeProvider.System);
    }

    private sealed class Factory : IDbContextFactory<AppDbContext>
    {
        private readonly DbContextOptions<AppDbContext> options = new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        public AppDbContext CreateDbContext() => new(options);
    }

    private sealed class Env : IWebHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Testing";
        public string WebRootPath { get; set; } = "";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public string ApplicationName { get; set; } = "Test";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed class TrelloFake : ITrelloService
    {
        public readonly Dictionary<string, TrackingCard> Cards = [];
        public readonly Dictionary<string, string> Markers = [];
        public int Creates, Uploads, Reads;
        public bool Timeout, Denied, AttachFails;
        public CardTask[]? Applied;
        public string? Reopened;
        private int next = 10;
        private string Id() => "1000000000000000000000" + next++;
        private static readonly TrelloStructure Structure = new(new(Board, "Quadro", "abcd1234", false),
            [new(List, "Pendentes", false), new("100000000000000000000008", "Antiga", true)], [], [], []);

        public Task<TrelloStructure> BoardAsync(CancellationToken token) => Task.FromResult(Structure);
        public Task<TrelloStructure> CurrentBoardAsync(CancellationToken token) => Task.FromResult(Structure);
        public Task<PaymentTemplate> TemplateAsync(string boardId, string templateId, CancellationToken token) =>
            Task.FromResult(new PaymentTemplate(Model, "PREPARAÇÃO PARA APROVAÇÃO DE PAGAMENTO OPME - NF - FORNECEDOR - VENCIMENTO /12/2026", "", [],
                Items.Select((n, i) => new CardTask("t" + i, "Checklist", n, false)).ToArray()));
        public async Task<PaymentTemplate[]> TemplatesAsync(string boardId, CancellationToken token, string? word = null)
        {
            var payment = new PaymentTemplate("100000000000000000000007", "APROVAÇÃO DE PAGAMENTO - NF", "", [], []);
            return word == "OPME" ? [await TemplateAsync(boardId, Model, token), payment] : [payment];
        }
        public Task<TrelloCardLink> CreateCardAsync(string boardId, InvoiceCardRequest input, string marker, CancellationToken token)
        {
            Creates++;
            if (Denied) throw new TrelloException(422, "Recusado", rejected: true);
            var id = Id();
            Cards[id] = new(id, input.Title, input.Description + "\n\n" + marker, input.ListId, "https://trello.com/c/" + id, false, []);
            Markers[marker] = id;
            return Timeout ? throw new TrelloException(504, "Sem resposta") : Task.FromResult(new TrelloCardLink(id, Cards[id].Url));
        }
        public Task<TrelloCardLink?> FindCardAsync(string boardId, string marker, CancellationToken token) =>
            Task.FromResult(Markers.TryGetValue(marker, out var id) ? new TrelloCardLink(id, Cards[id].Url) : null);
        public Task<TrackingCard?> TrackedCardAsync(string boardId, string cardId, CancellationToken token) { Reads++; return Task.FromResult(Cards.GetValueOrDefault(cardId)); }
        public Task<TrackingCard[]> TrackingCardsAsync(string boardId, string listId, CancellationToken token) =>
            Task.FromResult(Cards.Values.Where(c => c.ListId == listId).ToArray());
        public Task<TrelloAttachment> AttachAsync(string cardId, string name, byte[] bytes, string mime, CancellationToken token)
        {
            if (AttachFails) throw new TrelloException(503, "Trello indisponível");
            Uploads++;
            var file = new TrelloAttachment(Id(), name, mime, bytes.Length, true);
            Cards[cardId] = Cards[cardId] with { Attachments = [.. Cards[cardId].Attachments, file] };
            return Task.FromResult(file);
        }
        public Task DeleteAttachmentAsync(string cardId, string attachmentId, CancellationToken token)
        {
            Cards[cardId] = Cards[cardId] with { Attachments = Cards[cardId].Attachments.Where(a => a.Id != attachmentId).ToArray() };
            return Task.CompletedTask;
        }
        public Task UpdateDescriptionAsync(string cardId, string description, CancellationToken token)
        { Cards[cardId] = Cards[cardId] with { Description = description }; return Task.CompletedTask; }
        public Task ApplyChecklistAsync(string boardId, string cardId, string marker, CardTask[] tasks, CancellationToken token, string? reopen = null)
        {
            Assert.EndsWith(marker, Cards[cardId].Description);
            if (Denied) throw new TrelloException(503, "Trello indisponível");
            (Applied, Reopened) = (tasks, reopen);
            return Task.CompletedTask;
        }

        public TrelloStatus Status() => throw new NotSupportedException();
        public Task<ListMove[]> MovesAsync(string boardId, string cardId, CancellationToken token) => throw new NotSupportedException();
        public Task<TrelloMember> AccountAsync(CancellationToken token) => throw new NotSupportedException();
        public Task<TrelloBoard[]> BoardsAsync(CancellationToken token) => throw new NotSupportedException();
        public Task<TrelloConnection> TestAsync(CancellationToken token) => throw new NotSupportedException();
        public Task<TrelloPage<TrelloCard>> CardsAsync(string? before, CancellationToken token) => throw new NotSupportedException();
        public Task<TrelloPage<TrelloComment>> CommentsAsync(string cardId, string? before, CancellationToken token) => throw new NotSupportedException();
    }

    private sealed class SignFake : IAutentiqueService
    {
        public readonly Dictionary<string, (int Signed, int Signers)> Documents = [];
        public int Downloads;
        public Action<string, string, string?>? Discarding;
        public void Discard(string owner, string key, string? documentId) => Discarding!(owner, key, documentId);
        public Task<SignedVersion?> VersionAsync(string owner, string? kind, string key, int known, CancellationToken token)
        {
            if (!Documents.TryGetValue(kind ?? "nota", out var state)) return Task.FromResult<SignedVersion?>(null);
            if (state.Signed <= known) return Task.FromResult<SignedVersion?>(new(state.Signed, state.Signers, null));
            Downloads++;
            return Task.FromResult<SignedVersion?>(new(state.Signed, state.Signers, System.Text.Encoding.ASCII.GetBytes($"%PDF-{kind}{state.Signed}%%EOF")));
        }
        public SigningSettings Settings() => throw new NotSupportedException();
        public Task<byte[]?> LatestAsync(string owner, string key, CancellationToken token) => throw new NotSupportedException();
        public void Configure(SigningDefaults defaults) => throw new NotSupportedException();
        public SigningReceipt? Registered(string owner, string key) => throw new NotSupportedException();
        public Task<SigningReceipt> SendAsync(string owner, SigningRequest input, byte[] pdf, CancellationToken token) => throw new NotSupportedException();
        public Task<SigningReceipt> CheckAsync(string owner, SigningLookup lookup, CancellationToken token) => throw new NotSupportedException();
        public Task<SigningReceipt> SendSupportingAsync(string owner, SupportingSigningRequest input, byte[] pdf, StampRegion region, CancellationToken token) => throw new NotSupportedException();
        public SigningReceipt? RegisteredSupporting(string owner, string kind, string key) => throw new NotSupportedException();
        public Task<SigningReceipt> CheckSupportingAsync(string owner, string kind, SigningLookup lookup, CancellationToken token) => throw new NotSupportedException();
        public Task<byte[]?> LatestSupportingAsync(string owner, string kind, string key, CancellationToken token) => throw new NotSupportedException();
    }

    private OpmeSave Note(params (string Kind, string Name)[] files) => new()
    {
        Key = key, Year = 2026, Month = 12, Folder = "05 PACIENTE TESTE", Patient = "PACIENTE TESTE", Surgery = new(2026, 12, 5), Supplier = "FORNECEDOR",
        Issued = new(2026, 12, 15), Total = 39, Due = new(2027, 1, 14), Files = files.Select(f => new OpmeFileInput(f.Kind, f.Name)).ToArray(),
    };
    private static readonly (string Kind, string Name)[] Everything = [("nota", "FORNECEDOR 900123.pdf"), ("entrada", "FORNECEDOR 900123 - ENTRADA.pdf"),
        ("saida", "FORNECEDOR 900123 - SAIDA.pdf"), ("checklist", "PACIENTE TESTE.pdf"), ("boleto", "FORNECEDOR 900123 - BOLETO.pdf")];
    private OpmeCardInput NewCard(bool confirmed = false) => new()
    {
        Key = key, ListId = List, TemplateId = Model, TaskIds = Items.Select((_, i) => "t" + i).ToArray(), LabelIds = [], Due = new(2027, 1, 14),
        Title = "PREPARAÇÃO PARA APROVAÇÃO DE PAGAMENTO OPME - NF 900123 - FORNECEDOR - VENCIMENTO 14/01/2027",
        Description = "Fornecedor: FORNECEDOR\nNF-e 900123 · Série 1", Confirmed = confirmed,
    };
    private void Receipt(string? kind, DateTimeOffset at, int signers = 1) => vault.Write((kind == null ? "" : kind + "-") + SigningStore.Id(key, true),
        new SigningEntry(key, "digest", "user", [], new("NF", true, "sent", at, "doc", null, Enumerable.Range(0, signers).Select(i => new SignatureReceipt(new() { Field = "P" + i, Name = "Teste", Email = "p@example.invalid", Role = "Teste" }, null, null, "pending")).ToArray())));

    private async Task<string> CardWithEverything()
    {
        await service.SaveAsync("user", Note(Everything), default);
        var plan = await service.CreateAsync(NewCard(), default);
        Assert.Equal("criado", plan.Status);
        foreach (var (kind, name) in Everything) await service.AttachAsync(key, kind, name, Bytes, default);
        return plan.Card!.Id;
    }

    [Fact]
    public async Task ProcessGoesFromInProgressToSignaturesToFinished()
    {
        var saved = await service.SaveAsync("user", Note(Everything[0]), default);
        Assert.Equal(("andamento", "900123"), (saved.Status, saved.Number));
        var card = await CardWithEverything();
        Assert.Equal("andamento", Assert.Single(service.List(2026)).Status);
        Assert.Empty(service.List(2025));
        Receipt(null, DateTimeOffset.UtcNow, 3);
        Receipt("entrada", DateTimeOffset.UtcNow);
        Assert.Equal("aguardando", Assert.Single(service.List(2026)).Status);

        sign.Documents["nota"] = (0, 3);
        sign.Documents["entrada"] = (0, 1);
        var idle = await service.SyncAsync("user", key, default);
        Assert.Equal((0, 0), (idle.Attached, idle.Files.Length));
        Assert.Equal(5, trello.Uploads);

        sign.Documents["nota"] = (1, 3);
        sign.Documents["entrada"] = (1, 1);
        var partial = await service.SyncAsync("user", key, default);
        Assert.Equal((2, "aguardando"), (partial.Attached, partial.Process.Status));
        Assert.Equal(["nota", "entrada"], partial.Files.Select(f => f.Kind));
        Assert.Equal("FORNECEDOR 900123", partial.Files[0].Base);
        // A versão assinada entra no lugar da anterior; os outros anexos ficam.
        Assert.Equal(5, trello.Cards[card].Attachments.Length);
        Assert.Equal(2, trello.Cards[card].Attachments.Count(a => a.Name.Contains(" - ASSINADA ")));
        Assert.Equal([false, true, true, true, true, false], trello.Applied!.Select(t => t.Complete));

        sign.Documents["nota"] = (3, 3);
        var done = await service.SyncAsync("user", key, default);
        Assert.Equal((1, "finalizado"), (done.Attached, done.Process.Status));
        Assert.Equal(5, trello.Cards[card].Attachments.Length);
        Assert.True(trello.Applied![0].Complete);
        var (uploads, downloads, reads) = (trello.Uploads, sign.Downloads, trello.Reads);
        await service.SyncAsync("user", key, default);
        Assert.Equal((uploads, downloads, reads), (trello.Uploads, sign.Downloads, trello.Reads));
    }

    [Fact]
    public async Task ResendingTheInvoiceReplacesTheSignedVersionAndReopensTheChecklist()
    {
        var card = await CardWithEverything();
        Receipt(null, DateTimeOffset.UtcNow, 3);
        Receipt("entrada", DateTimeOffset.UtcNow);
        sign.Documents["nota"] = (3, 3);
        sign.Documents["entrada"] = (1, 1);
        Assert.Equal("finalizado", (await service.SyncAsync("user", key, default)).Process.Status);
        (string, string, string?)? asked = null;
        sign.Discarding = (owner, number, document) => { asked = (owner, number, document); vault.Delete(SigningStore.Id(key, true)); };

        var again = await service.ResendAsync("user", new(key, "doc"), default);
        Assert.Equal(("user", key, "doc"), asked);
        Assert.Null(again.Warning);
        Assert.Equal("andamento", again.Process!.Status);
        Assert.Equal(["nota"], again.Process.Missing);
        var note = again.Process.Documents.Single(d => d.Kind == "nota");
        Assert.Equal(("FORNECEDOR 900123.pdf", false, false, 0), (note.Name, note.Sent, note.Attached, note.Signed));
        // A entrada continua assinada, e só o item da nota é desmarcado.
        Assert.Equal(1, again.Process.Documents.Single(d => d.Kind == "entrada").Signed);
        Assert.Equal(("t0", false, true), (trello.Reopened, trello.Applied![0].Complete, trello.Applied[2].Complete));

        // A versão nova entra no cartão e tira a assinada anterior.
        await service.AttachAsync(key, "nota", note.Name, Bytes, default);
        Assert.Equal("FORNECEDOR 900123.pdf", Assert.Single(trello.Cards[card].Attachments, a => a.Name.StartsWith("FORNECEDOR 900123.") || a.Name.StartsWith("FORNECEDOR 900123 - ASSINADA")).Name);
        Receipt(null, DateTimeOffset.UtcNow, 3);
        sign.Documents["nota"] = (1, 3);
        var partial = await service.SyncAsync("user", key, default);
        Assert.Equal(("aguardando", 1), (partial.Process.Status, partial.Attached));
        sign.Documents["nota"] = (3, 3);
        Assert.Equal("finalizado", (await service.SyncAsync("user", key, default)).Process.Status);
        Assert.True(trello.Applied[0].Complete);
    }

    [Fact]
    public async Task ResendWarnsWhenTheChecklistCannotBeReopenedAndStopsWhenTheSendingChanged()
    {
        await CardWithEverything();
        Receipt(null, DateTimeOffset.UtcNow, 3);
        sign.Documents["nota"] = (3, 3);
        await service.SyncAsync("user", key, default);
        sign.Discarding = (_, _, _) => throw new SigningException(409, "O envio desta nota mudou.");
        await Assert.ThrowsAsync<SigningException>(() => service.ResendAsync("user", new(key, "outro"), default));
        Assert.Equal(3, Assert.Single(service.List(2026)).Documents.Single(d => d.Kind == "nota").Signed);

        sign.Discarding = (_, _, _) => vault.Delete(SigningStore.Id(key, true));
        trello.Denied = true;
        var again = await service.ResendAsync("user", new(key, "doc"), default);
        Assert.Contains("Desmarque no Trello", again.Warning);
        Assert.Equal(0, again.Process!.Documents.Single(d => d.Kind == "nota").Signed);
        // Envio feito pela Captura, sem processo do OPME: libera o reenvio e não cria processo.
        Assert.Equal(new OpmeResend(null, null), await service.ResendAsync("user", new(OpmePdfTests.Key(900124), null), default));
    }

    [Fact]
    public async Task FailedAttachmentIsRetriedInTheNextSync()
    {
        await CardWithEverything();
        sign.Documents["entrada"] = (1, 1);
        trello.AttachFails = true;
        var failed = await service.SyncAsync("user", key, default);
        Assert.Equal(["Trello indisponível"], failed.Problems);
        Assert.Contains("entrada", failed.Process.Missing);
        Assert.Equal("entrada", Assert.Single(failed.Files).Kind);
        trello.AttachFails = false;
        var retried = await service.SyncAsync("user", key, default);
        Assert.Equal(1, retried.Attached);
        Assert.Empty(retried.Problems);
        Assert.DoesNotContain("entrada", retried.Process.Missing);
    }

    [Fact]
    public async Task PaymentDetailsReplaceTheMissingSlip()
    {
        await service.SaveAsync("user", Note(Everything[..4]) with { Payment = "Banco: Teste\nConta: 1" }, default);
        var id = (await service.CreateAsync(NewCard(), default)).Card!.Id;
        Assert.Contains(PaymentDetails.Start + "\nBanco: Teste\nConta: 1", trello.Cards[id].Description);
        foreach (var (kind, name) in Everything[..4]) await service.AttachAsync(key, kind, name, Bytes, default);
        Assert.Empty(Assert.Single(service.List(null)).Missing);
        // O boleto chegou depois: os dados saem da descrição e o marcador do Fiora continua no fim.
        var changed = await service.SaveAsync("user", Note(Everything[4]) with { Payment = "" }, default);
        Assert.Equal(["boleto"], changed.Missing);
        Assert.DoesNotContain("Banco: Teste", trello.Cards[id].Description);
        Assert.Matches("Fiora · [0-9a-f]{32}$", trello.Cards[id].Description);
        await Assert.ThrowsAsync<TrackingException>(() => service.SaveAsync("user", Note() with { Payment = new string('x', 601) }, default));
    }

    [Fact]
    public async Task ExistingRecordWithoutCardWarnsAndContinuesOnlyWhenConfirmed()
    {
        Receipt(null, DateTimeOffset.UtcNow.AddDays(-2), 3);
        Assert.Contains("já foi enviada para assinatura", Assert.Single(service.Trace(key).Notices));
        await service.SaveAsync("user", Note(Everything), default);
        var plan = await service.PrepareAsync(key, default);
        Assert.Equal("registro", plan.Status);
        Assert.Contains("já foi enviada", plan.Notice);
        Assert.Equal((List, Model), (plan.ListId, plan.Templates[0].Id));
        Assert.Single(plan.Lists);
        Assert.Equal("registro", (await service.CreateAsync(NewCard(), default)).Status);
        Assert.Equal(0, trello.Creates);
        Assert.Equal("criado", (await service.CreateAsync(NewCard(true), default)).Status);
        Assert.Equal("criado", (await service.CreateAsync(NewCard(true), default)).Status);
        Assert.Equal(1, trello.Creates);
    }

    [Fact]
    public async Task ManualCardIsFoundAndCanBeUsedInsteadOfCreatingAnother()
    {
        trello.Cards[Hand] = new(Hand, "NF 900123 - FORNECEDOR - VENCIMENTO 14/01/2027", "Fornecedor: FORNECEDOR", List, "https://trello.com/c/x", false, []);
        await service.SaveAsync("user", Note(Everything), default);
        var plan = await service.PrepareAsync(key, default);
        Assert.Equal(("encontrado", Hand), (plan.Status, plan.Card!.Id));
        Assert.Equal("encontrado", (await service.CreateAsync(NewCard(), default)).Status);
        await Assert.ThrowsAsync<TrelloException>(() => service.CreateAsync(NewCard() with { UseCard = List }, default));
        Assert.Equal(Hand, (await service.CreateAsync(NewCard() with { UseCard = Hand }, default)).Card!.Id);
        Assert.Equal(0, trello.Creates);
        await service.AttachAsync(key, "nota", Everything[0].Name, Bytes, default);
        Assert.Single(trello.Cards[Hand].Attachments);
    }

    [Fact]
    public async Task UnansweredCreationIsRecoveredByMarkerAndRefusalCanBeRepeated()
    {
        await service.SaveAsync("user", Note(Everything), default);
        trello.Denied = true;
        await Assert.ThrowsAsync<TrelloException>(() => service.CreateAsync(NewCard(), default));
        trello.Denied = false;
        Assert.Equal("pronto", (await service.PrepareAsync(key, default)).Status);
        trello.Timeout = true;
        Assert.Equal("registro", (await service.CreateAsync(NewCard(), default)).Status);
        trello.Timeout = false;
        Assert.Equal("criado", (await service.PrepareAsync(key, default)).Status);
        Assert.Equal(2, trello.Creates);
        // Cartão arquivado: avisa e só cria outro com a confirmação, sem herdar os anexos do antigo.
        await service.AttachAsync(key, "nota", Everything[0].Name, Bytes, default);
        var id = Assert.Single(trello.Cards).Key;
        trello.Cards[id] = trello.Cards[id] with { Closed = true };
        await Assert.ThrowsAsync<TrelloException>(() => service.AttachAsync(key, "saida", Everything[2].Name, Bytes, default));
        Assert.Contains("arquivado ou excluído", (await service.PrepareAsync(key, default)).Notice);
        var again = await service.CreateAsync(NewCard(true), default);
        Assert.NotEqual(id, again.Card!.Id);
        Assert.Equal(5, again.Process!.Missing.Length);
    }

    [Fact]
    public async Task RedoneDocumentReplacesTheOldAttachmentOnlyAfterTheNewOneArrives()
    {
        var card = await CardWithEverything();
        var changed = await service.SaveAsync("user", Note(("saida", "FORNECEDOR 900123 - SAIDA (2).pdf")), default);
        Assert.Equal(["saida"], changed.Missing);
        Assert.Equal(5, trello.Cards[card].Attachments.Length);
        await Assert.ThrowsAsync<TrelloException>(() => service.AttachAsync(key, "saida", Everything[2].Name, Bytes, default));
        await service.AttachAsync(key, "saida", "FORNECEDOR 900123 - SAIDA (2).pdf", Bytes, default);
        Assert.Equal(5, trello.Cards[card].Attachments.Length);
        Assert.DoesNotContain(trello.Cards[card].Attachments, a => a.Name == Everything[2].Name);
    }

    [Fact]
    public async Task InvalidInputIsRefusedAndTheKeyNeverReachesTheCard()
    {
        await Assert.ThrowsAsync<TrelloException>(() => service.PrepareAsync(key, default));
        await Assert.ThrowsAsync<TrelloException>(() => service.SaveAsync("user", Note(("outro", "a.pdf")), default));
        await Assert.ThrowsAsync<TrelloException>(() => service.SaveAsync("user", Note(("nota", "../a.pdf")), default));
        await Assert.ThrowsAsync<TrelloException>(() => service.SaveAsync("user", Note() with { Key = new string('1', 44) }, default));
        await service.SaveAsync("user", Note(Everything), default);
        await Assert.ThrowsAsync<TrelloException>(() => service.CreateAsync(NewCard() with { Description = key }, default));
        await Assert.ThrowsAsync<TrelloException>(() => service.CreateAsync(NewCard() with { ListId = "100000000000000000000008" }, default));
        await Assert.ThrowsAsync<TrelloException>(() => service.AttachAsync(key, "nota", Everything[0].Name, Bytes, default));
        Assert.Equal(0, trello.Creates);
    }

    [Fact]
    public async Task AnotherInvoiceInTheSameFolderReplacesTheDraft()
    {
        await service.SaveAsync("user", Note(Everything[0]), default);
        await service.SaveAsync("user", Note() with { Key = OpmePdfTests.Key(900124) }, default);
        Assert.Equal("900124", Assert.Single(service.List(2026)).Number);
    }

    [Fact]
    public async Task CaptureSyncLeavesOpmeCardsAlone()
    {
        Assert.Empty(await documents.Folders("user", null, null, default));
        await CardWithEverything();
        Assert.Empty(await documents.Folders("user", null, null, default));
        Assert.Single(store.CardIds());
    }

    [Fact]
    public void SupplierKeepsPaymentDetailsForTheNextInvoices()
    {
        service.SaveSupplier(new OpmeSupplierInput(OpmePdfTests.Cnpj, " Fornecedor  Teste ", "Banco: Teste"));
        service.SaveSupplier(new OpmeSupplierInput(OpmePdfTests.Cnpj, "Fornecedor Teste", "Banco: Outro"));
        Assert.Equal(new OpmeSupplier(OpmePdfTests.Cnpj, "Fornecedor Teste", "Banco: Outro"), Assert.Single(service.Suppliers()));
        Assert.Throws<TrelloException>(() => service.SaveSupplier(new OpmeSupplierInput("123", "Teste", null)));
    }

    [Theory]
    [InlineData("NF CONFERIDA E ATESTADA, NUMERO DA COTAÇÃO, CONTRATO DE GESTÃO", "nota"), InlineData("BOLETO", "boleto")]
    [InlineData("MV - DOCUMENTO DE ENTRADA DE PRODUTOS ASSINADO", "entrada"), InlineData("MV - DOCUMENTO DE SAIDA DE PRODUTOS", "saida")]
    [InlineData("CHECK-LIST UTILIZAÇÃO DE OPME", "checklist"), InlineData("CONFERIR COM O SETOR", null)]
    public void TemplateItemsMapToDocuments(string item, string? kind) => Assert.Equal(kind, OpmeKinds.OfTask(item));

    public void Dispose() => Directory.Delete(folder, true);
}
