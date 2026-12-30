using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Fiora.Data;
using Fiora.Infrastructure.Json;
using Fiora.Models;
using Fiora.Services.Documents;
using Fiora.Services.Interfaces;
using Fiora.Services.Opme;
using Fiora.Services.Tracking;
using Xunit;

namespace Fiora.Consumption.Tests;

/// <summary>Acompanhamento pelos cartões da lista. Trello e Autentique simulados em memória; notas, pessoas e fornecedores inventados.</summary>
public sealed class CardTrackingTests : IDisposable
{
    private const string Board = "100000000000000000000001", List = "100000000000000000000002";
    private static string CardId(int n) => "2" + n.ToString("D23");
    private static readonly Responsible Ana = Person("RECEBIMENTO", "Ana Recebe"), Bia = Person("ATESTO_1", "Beatriz Atesta"), Caio = Person("ATESTO_2", "Caio Atesta");
    private static Responsible Person(string field, string name) => new() { Field = field, Name = name, Email = name.Split(' ')[0].ToLowerInvariant() + "@example.invalid", Role = field };

    private readonly string folder = Directory.CreateTempSubdirectory().FullName;
    private readonly IConfiguration config = new ConfigurationBuilder().AddInMemoryCollection().Build();
    private readonly Factory db = new();
    private readonly TrelloFake trello = new();
    private readonly SignFake sign;
    private readonly SigningStore vault;
    private readonly OpmeStore opme;
    private readonly InvoiceRegister register;
    private readonly CardBoard board;
    private readonly CardTracking service;
    private readonly Clock time = new();

    public CardTrackingTests()
    {
        config["Autentique:StoragePath"] = folder;
        config["Tracking:SourceListId"] = List;
        var protection = new EphemeralDataProtectionProvider();
        vault = new(config, protection, new Env());
        opme = new(vault, config);
        sign = new(vault);
        var clock = new TrackingClock(time, config);
        register = new(db, protection, vault, config, clock, new InvoiceRules(clock));
        board = new(time);
        service = new(trello, sign, new InvoiceDocuments(db, trello, vault, config), vault, opme, new OpmePdf(new SupportingPdf()), register, db, board, clock);
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = new(2026, 12, 30, 15, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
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
        public readonly Dictionary<string, byte[]> Contents = [];
        public readonly List<string> Downloads = [], Deleted = [];
        public int ListReads;
        public bool Down;
        private int next = 1;

        public void Attach(string card, string name, byte[] content)
        {
            var file = new TrelloAttachment("3" + (next++).ToString("D23"), name, name.EndsWith(".xml") ? "text/xml" : "application/pdf", content.Length, true);
            Contents[file.Id] = content;
            Cards[card] = Cards[card] with { Attachments = [.. Cards[card].Attachments, file] };
        }
        public string[] Names(string card) => Cards[card].Attachments.Select(a => a.Name).ToArray();
        public Task<TrelloStructure> BoardAsync(CancellationToken token) => Down ? throw new TrelloException(503, "Trello indisponível")
            : Task.FromResult(new TrelloStructure(new(Board, "Quadro", "abcd1234", false), [new(List, "Pendentes", false)], [], [], []));
        public Task<TrackingCard[]> TrackingCardsAsync(string boardId, string listId, CancellationToken token)
        { ListReads++; return Task.FromResult(Cards.Values.Where(c => c.ListId == listId).ToArray()); }
        public Task<TrackingCard?> TrackedCardAsync(string boardId, string cardId, CancellationToken token) => Task.FromResult(Cards.GetValueOrDefault(cardId));
        public Task<byte[]> DownloadAsync(string cardId, TrelloAttachment file, int maxBytes, CancellationToken token)
        { Downloads.Add(file.Name); return Task.FromResult(Contents[file.Id]); }
        public Task<TrelloAttachment> AttachAsync(string cardId, string name, byte[] bytes, string mime, CancellationToken token)
        { Attach(cardId, name, bytes); return Task.FromResult(Cards[cardId].Attachments[^1]); }
        public Task DeleteAttachmentAsync(string cardId, string attachmentId, CancellationToken token)
        {
            Deleted.Add(Cards[cardId].Attachments.Single(a => a.Id == attachmentId).Name);
            Cards[cardId] = Cards[cardId] with { Attachments = Cards[cardId].Attachments.Where(a => a.Id != attachmentId).ToArray() };
            return Task.CompletedTask;
        }
        public Task CheckItemAsync(string cardId, string itemId, bool complete, CancellationToken token)
        {
            Cards[cardId] = Cards[cardId] with { Tasks = Cards[cardId].Tasks!.Select(t => t.Id == itemId ? t with { Complete = complete } : t).ToArray() };
            return Task.CompletedTask;
        }

        public TrelloStatus Status() => throw new NotSupportedException();
        public Task<TrelloStructure> CurrentBoardAsync(CancellationToken token) => throw new NotSupportedException();
        public Task<PaymentTemplate> TemplateAsync(string boardId, string templateId, CancellationToken token) => throw new NotSupportedException();
        public Task<PaymentTemplate[]> TemplatesAsync(string boardId, CancellationToken token, string? word = null) => throw new NotSupportedException();
        public Task<TrelloCardLink> CreateCardAsync(string boardId, InvoiceCardRequest input, string marker, CancellationToken token) => throw new NotSupportedException();
        public Task<TrelloCardLink?> FindCardAsync(string boardId, string marker, CancellationToken token) => throw new NotSupportedException();
        public Task UpdateDescriptionAsync(string cardId, string description, CancellationToken token) => throw new NotSupportedException();
        public Task ApplyChecklistAsync(string boardId, string cardId, string marker, CardTask[] tasks, CancellationToken token) => throw new NotSupportedException();
        public Task<ListMove[]> MovesAsync(string boardId, string cardId, CancellationToken token) => throw new NotSupportedException();
        public Task<TrelloMember> AccountAsync(CancellationToken token) => throw new NotSupportedException();
        public Task<TrelloBoard[]> BoardsAsync(CancellationToken token) => throw new NotSupportedException();
        public Task<TrelloConnection> TestAsync(CancellationToken token) => throw new NotSupportedException();
        public Task<TrelloPage<TrelloCard>> CardsAsync(string? before, CancellationToken token) => throw new NotSupportedException();
        public Task<TrelloPage<TrelloComment>> CommentsAsync(string cardId, string? before, CancellationToken token) => throw new NotSupportedException();
    }

    // Só o que foi assinado "lá fora" muda, e só quando alguém pede a verificação.
    private sealed class SignFake(SigningStore vault) : IAutentiqueService
    {
        public readonly HashSet<(string Id, string Field)> Signed = [];
        public readonly HashSet<string> Failing = [];
        public int Refreshes;
        public Task<string[]> RefreshAsync(string[] ids, CancellationToken token)
        {
            Refreshes++;
            foreach (var id in ids.Except(Failing))
                if (vault.Read<SigningEntry>(id) is { } entry)
                    vault.Write(id, entry with { Receipt = entry.Receipt with { Signers = entry.Receipt.Signers.Select(s =>
                        Signed.Contains((id, s.Person.Field)) ? s with { Status = "signed" } : s).ToArray() } });
            return Task.FromResult(ids.Where(Failing.Contains).ToArray());
        }
        public Task<SignedVersion?> SignedAsync(string id, CancellationToken token)
        {
            var signers = vault.Read<SigningEntry>(id)!.Receipt.Signers;
            return Task.FromResult<SignedVersion?>(new(signers.Count(s => s.Status == "signed"), signers.Length, Encoding.ASCII.GetBytes($"%PDF-assinado {id}%%EOF")));
        }
        public Task<SignedVersion?> VersionAsync(string owner, string? kind, string key, int known, CancellationToken token) => throw new NotSupportedException();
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

    private static byte[] NotePdf(int number) => OpmePdfTests.Pdf((30, 700, string.Join(' ', OpmePdfTests.Key(number).Chunk(4).Select(c => new string(c)))));

    private string Card(int n, string? title = null, string[]? tasks = null, string[]? labels = null, DateOnly? due = null)
    {
        var id = CardId(n);
        trello.Cards[id] = new(id, title ?? $"PREPARAÇAO PARA APROVAÇÃO DE PAGAMENTO - NF {900000 + n} - FORNECEDOR - 1234567 - VENCIMENTO 10/01/2027",
            title == null ? "Fornecedor: FORNECEDOR\nTotal: R$ 1.464,84" : "", List, "https://trello.com/c/" + n, false, [],
            (tasks ?? ["NF assinada", "Boleto", "Cotação"]).Select((t, i) => new CardTask("4" + (n * 10 + i).ToString("D23"), "Checklist", t, false)).ToArray(),
            due is { } day ? new DateTimeOffset(day, new(23, 59), TimeSpan.FromHours(-3)) : null, labels);
        return id;
    }

    private string Send(int number, string? kind, params Responsible[] people)
    {
        var key = OpmePdfTests.Key(number);
        var id = (kind == null ? "" : kind + "-") + SigningStore.Id(key, true);
        vault.Write(id, new SigningEntry(key, "digest", "outra-conta", [], new((kind ?? "NF") + " " + number, true, "sent", time.Now, "doc-" + id, null,
            people.Select(p => new SignatureReceipt(p, p.Field, $"https://assina.ae/{kind ?? "nf"}-{number}-{p.Field}", "pending")).ToArray())));
        return id;
    }

    private Task<CardCheck> Verify(string? card = null, DateTimeOffset? run = null) => service.VerifyAsync(new(card, run), "operador", default);

    [Fact]
    public async Task GridHasOnlyInvoiceCardsOfTheList()
    {
        var note = Card(1);
        Card(2, "PREPARAÇÃO PARA APROVAÇÃO DE PAGAMENTO OPME - NF 900002 - FORNECEDOR - VENCIMENTO 10/01/2027");
        Card(3, "NF 900003 - FORNECEDOR", ["NF assinada", "MV - DOCUMENTO DE SAIDA DE PRODUTOS"]);
        Card(4, "NF 900004 - FORNECEDOR", labels: ["Opme"]);
        Card(5, "Reunião com o fornecedor", []);
        var model = Card(6, "PREPARAÇAO PARA APROVAÇÃO DE PAGAMENTO - sem número ainda");
        trello.Cards[CardId(7)] = trello.Cards[note] with { Id = CardId(7), Closed = true };

        var panel = await service.PanelAsync(default);
        Assert.Equal([note, model], panel.Cards.Select(c => c.Id));
        Assert.Equal((3, 1), (panel.Opme, panel.Others));
        Assert.Equal(("900001", "FORNECEDOR", "1234567", 1464.84m), (panel.Cards[0].Number, panel.Cards[0].Supplier, panel.Cards[0].Quote, panel.Cards[0].Total));
        Assert.Equal((0, 3), (panel.Cards[0].TasksDone, panel.Cards[0].Tasks));
    }

    [Fact]
    public async Task OpeningTheScreenNeitherVerifiesNorRepeatsTheListRead()
    {
        var card = Card(1);
        trello.Attach(card, "nota.pdf", NotePdf(900001));
        Send(900001, null, Ana);
        var first = await service.PanelAsync(default);
        await service.PanelAsync(default);
        Assert.Equal((1, 0, 0), (trello.ListReads, trello.Downloads.Count, sign.Refreshes));
        Assert.Equal("verificar", Assert.Single(first.Cards).Status);
        Assert.Null(first.VerifiedAt);

        // Com o Trello fora do ar, a última lista continua na tela, com o aviso.
        time.Now = time.Now.AddMinutes(5);
        trello.Down = true;
        var stale = await service.PanelAsync(default);
        Assert.Single(stale.Cards);
        Assert.Equal("Trello indisponível", stale.Failure);
    }

    [Fact]
    public async Task VerificationReadsTheCardAndCountsAsSignedOnlyWithEverySignature()
    {
        var card = Card(1);
        trello.Attach(card, "BOLETO 900001.pdf", NotePdf(900001));
        trello.Attach(card, "FORNECEDOR 900001.pdf", NotePdf(900001));
        var note = Send(900001, null, Ana, Bia, Caio);
        var entry = Send(900001, "entrada", Ana);
        var quote = Send(900001, "cotacao", Ana);
        sign.Signed.UnionWith([(note, Ana.Field), (note, Bia.Field), (entry, Ana.Field)]);

        var check = await Verify();
        Assert.Equal((1, 0, 1), (check.Total, check.Remaining, check.Attached));
        Assert.Empty(check.Problems);
        Assert.Equal(["FORNECEDOR 900001.pdf"], trello.Downloads);
        var row = Assert.Single((await service.PanelAsync(default)).Cards);
        Assert.Equal("aguardando", row.Status);
        Assert.Equal(["aguardando", "assinado", "aguardando"], row.Documents.Select(d => d.Status));
        Assert.Equal([(true, false), (true, false), (false, true)], row.Documents[0].Signers.Select(s => (s.Signed, s.Turn)));
        // A NF com duas de três assinaturas não vai para o cartão; a entrada completa vai.
        Assert.Contains(trello.Names(card), n => n.StartsWith("FORNECEDOR 900001 - ENTRADA - ASSINADA "));
        Assert.Contains("FORNECEDOR 900001.pdf", trello.Names(card));

        sign.Signed.UnionWith([(note, Caio.Field), (quote, Ana.Field)]);
        time.Now = time.Now.AddHours(1);
        Assert.Equal(2, (await Verify()).Attached);
        row = Assert.Single((await service.PanelAsync(default)).Cards);
        Assert.Equal("assinado", row.Status);
        // A versão assinada por todos substitui o original. O boleto não é tocado.
        Assert.Equal(["FORNECEDOR 900001.pdf"], trello.Deleted);
        Assert.Contains("BOLETO 900001.pdf", trello.Names(card));
        Assert.Equal((1, 0), (service.Summary().Listed, service.Summary().Pending));

        // Repetir não baixa, não anexa e não remove de novo.
        var uploads = trello.Names(card).Length;
        time.Now = time.Now.AddHours(1);
        Assert.Equal(0, (await Verify()).Attached);
        Assert.Equal((1, uploads), (trello.Downloads.Count, trello.Names(card).Length));
        Assert.Equal((time.Now, "operador"), ((await service.PanelAsync(default)).VerifiedAt!.Value, (await service.PanelAsync(default)).VerifiedBy));
    }

    [Fact]
    public async Task FilesNamedByHandStayOnTheCard()
    {
        var card = Card(1);
        trello.Attach(card, "Contrato 900001.pdf", OpmePdfTests.Pdf((30, 700, "Contrato")));
        trello.Attach(card, "danfe.pdf", NotePdf(900001));
        sign.Signed.Add((Send(900001, null, Ana), Ana.Field));
        Assert.Equal(1, (await Verify()).Attached);
        Assert.Empty(trello.Deleted);
        Assert.Contains(trello.Names(card), n => n.StartsWith("FORNECEDOR 900001 - ASSINADA "));
    }

    [Fact]
    public async Task DocumentOfAnotherInvoiceIsReportedInsteadOfUsed()
    {
        var card = Card(1);
        trello.Attach(card, "nota.pdf", NotePdf(900777));
        Send(900777, null, Ana);
        var empty = Card(2);
        var check = await Verify();
        Assert.Contains(check.Problems, p => p.Contains("NF 900001") && p.Contains("900777"));
        Assert.Contains(check.Problems, p => p.StartsWith("NF 900002") && p.Contains("não tem o XML nem o PDF"));
        var rows = (await service.PanelAsync(default)).Cards;
        Assert.All(rows, r => Assert.Equal("verificar", r.Status));
        // O mesmo anexo não é baixado a cada verificação da lista; a do próprio cartão tenta de novo.
        time.Now = time.Now.AddHours(1);
        await Verify();
        Assert.Single(trello.Downloads);
        await Verify(card);
        Assert.Equal(2, trello.Downloads.Count);
        Assert.NotNull(rows.Single(r => r.Id == empty).CheckedAt);
    }

    [Fact]
    public async Task RegisteredKeyServesWhenTheCardHasNoReadableDocument()
    {
        var card = Card(1);
        var key = OpmePdfTests.Key(900001);
        await register.Import(new(key, "900001", "1", "FORNECEDOR", key[6..20], new(2026, 12, 1), 10, null, null, []), "operador", "PDF da nota", default);
        await using (var context = db.CreateDbContext())
        {
            (await context.Danfes.SingleAsync()).TrelloId = card;
            await context.SaveChangesAsync();
        }
        Send(900001, null, Ana);
        Assert.Equal("aguardando", Assert.Single((await service.PanelAsync(default)).Cards).Status);
        await Verify();
        var page = await service.CardAsync(card, default);
        Assert.Equal("registro", page.Source);
        Assert.NotNull(page.InvoiceId);
    }

    [Fact]
    public async Task ScannedInvoiceWithoutRecordStillGetsFilesAndSignatures()
    {
        // Nota digitalizada, aberta na Captura com a chave digitada: sem emissão e valor, ela não ganha ficha no banco.
        var (card, other, key) = (Card(1), Card(2), OpmePdfTests.Key(900001));
        vault.Write("card-" + SigningStore.Id(key, true), new { Card = new TrelloCardLink(card, "https://trello.com/c/1"), Key = key });
        // A chave guardada não serve a um cartão com o número de outra nota.
        vault.Write("card-" + SigningStore.Id(OpmePdfTests.Key(900009), true), new { Card = new TrelloCardLink(other, "https://trello.com/c/2"), Key = OpmePdfTests.Key(900009) });
        Send(900001, null, Ana);
        var documents = new InvoiceDocuments(db, trello, vault, config);
        var folder = Assert.Single(await documents.Folders("operador", card, null, default));
        Assert.Equal((key, "FORNECEDOR", "900001", false), (folder.Key, folder.Supplier, folder.Number, folder.CanReadSigned));
        Assert.True(Assert.Single(await documents.Folders("outra-conta", card, null, default)).CanReadSigned);
        Assert.Empty(await documents.Folders("operador", other, null, default));
        Assert.True(await documents.Upload("operador", card, key, "FORNECEDOR 900001.pdf", "%PDF-digitalizada %%EOF"u8.ToArray(), default));
        await Assert.ThrowsAsync<TrelloException>(() => documents.Upload("operador", card, OpmePdfTests.Key(900009), "outra.pdf", "%PDF-outra %%EOF"u8.ToArray(), default));

        await Verify();
        var page = await service.CardAsync(card, default);
        Assert.Equal(("registro", "aguardando", (int?)null), (page.Source, page.Card.Status, page.InvoiceId));
        Assert.Equal("verificar", (await service.CardAsync(other, default)).Card.Status);

        // A ficha criada só com os dados do cartão, sem chave, não tira os anexos da nota.
        await using (var context = db.CreateDbContext())
        {
            context.Danfes.Add(new() { DanfeNumber = "900001", Origin = CardAdoption.Origin, TrelloId = card, Supplier = new() { Name = "FORNECEDOR" } });
            await context.SaveChangesAsync();
        }
        Assert.Equal(key, Assert.Single(await documents.Folders("operador", card, null, default)).Key);
    }

    [Fact]
    public async Task LongListIsVerifiedInBatchesOfTheSameRun()
    {
        for (var i = 1; i <= 23; i++) trello.Attach(Card(i), "nota.pdf", NotePdf(900000 + i));
        var first = await Verify();
        Assert.Equal((23, 13), (first.Total, first.Remaining));
        Assert.Null((await service.PanelAsync(default)).VerifiedAt);
        time.Now = time.Now.AddSeconds(5);
        var second = await Verify(run: first.Run);
        Assert.Equal(3, second.Remaining);
        Assert.Equal(0, (await Verify(run: first.Run)).Remaining);
        Assert.NotNull((await service.PanelAsync(default)).VerifiedAt);
        Assert.Equal(23, trello.Downloads.Count);
    }

    [Fact]
    public async Task UnansweredDocumentKeepsWhatWasKnownAndIsReported()
    {
        trello.Attach(Card(1), "nota.pdf", NotePdf(900001));
        var note = Send(900001, null, Ana);
        sign.Failing.Add(note);
        sign.Signed.Add((note, Ana.Field));
        Assert.Contains(("NF 900001: O Autentique não confirmou a situação da NF."), (await Verify()).Problems);
        Assert.Equal("aguardando", Assert.Single((await service.PanelAsync(default)).Cards).Documents[0].Status);
    }

    [Fact]
    public async Task LinksGoOnlyToWhoseTurnItIsAndFollowTheFilter()
    {
        foreach (var n in new[] { 1, 2 }) trello.Attach(Card(n), "nota.pdf", NotePdf(900000 + n));
        var first = Send(900001, null, Ana, Bia, Caio);
        Send(900001, "entrada", Ana);
        Send(900002, null, Ana, Bia, Caio);
        sign.Signed.Add((first, Ana.Field));
        await Verify();
        var all = await service.LinksAsync(new([CardId(1), CardId(2)], null), default);
        Assert.Equal(["Ana Recebe", "Beatriz Atesta"], all.Signers.Select(s => s.Name));
        Assert.Equal(["entrada 900001", "NF 900002"], all.Signers[0].Documents.Select(d => d.Title));
        // A Beatriz recebe só a nota que a Ana já assinou. O Caio ainda não recebe nada.
        Assert.Equal(new PendingLink("NF 900001", "https://assina.ae/nf-900001-ATESTO_1"), Assert.Single(all.Signers[1].Documents));

        var caio = (await service.PanelAsync(default)).Cards[0].Documents[0].Signers[2];
        Assert.False(caio.Turn);
        var none = await service.LinksAsync(new([CardId(1), CardId(2)], caio.Id), default);
        Assert.Empty(none.Signers);
        Assert.Equal(2, none.Waiting);
        // Fora do recorte da tela, o cartão não entra.
        Assert.Equal("entrada 900001", Assert.Single(Assert.Single((await service.LinksAsync(new([CardId(1)], all.Signers[0].Id), default)).Signers).Documents).Title);
    }

    [Fact]
    public async Task ChecklistIsWrittenOnTheCardAndReadBackFromIt()
    {
        var card = Card(1);
        var item = trello.Cards[card].Tasks![1].Id;
        var page = await service.CheckTaskAsync(card, item, true, default);
        Assert.Equal([false, true, false], page.Tasks.Select(t => t.Complete));
        Assert.True(trello.Cards[card].Tasks![1].Complete);
        Assert.Equal(1, Assert.Single((await service.PanelAsync(default)).Cards).TasksDone);
        // Marcado direto no Trello: a ficha mostra na próxima abertura.
        await trello.CheckItemAsync(card, trello.Cards[card].Tasks![0].Id, true, default);
        Assert.Equal([true, true, false], (await service.CardAsync(card, default)).Tasks.Select(t => t.Complete));
        Assert.Equal(409, (await Assert.ThrowsAsync<TrelloException>(() => service.CheckTaskAsync(card, CardId(99), true, default))).Status);
        trello.Cards[card] = trello.Cards[card] with { ListId = Board };
        Assert.Equal(404, (await Assert.ThrowsAsync<TrelloException>(() => service.CheckTaskAsync(card, item, false, default))).Status);
    }

    [Fact]
    public async Task SecondVerificationWaitsForTheFirst()
    {
        Card(1);
        using (vault.Lock("acompanhamento-test"))
            Assert.Equal(409, (await Assert.ThrowsAsync<TrelloException>(() => Verify())).Status);
        Assert.Equal(0, (await Verify()).Remaining);
    }

    public void Dispose() => Directory.Delete(folder, true);
}
