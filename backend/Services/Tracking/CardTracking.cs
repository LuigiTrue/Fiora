using System.ComponentModel.DataAnnotations;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Infrastructure.Json;
using Fiora.Models;
using Fiora.Services.Documents;
using Fiora.Services.Implementatios;
using Fiora.Services.Interfaces;
using Fiora.Services.Opme;

namespace Fiora.Services.Tracking;

/// <summary>Signatário de um documento. <c>Id</c> é um resumo do e-mail, que não sai do servidor. <c>Turn</c>: é a vez dele assinar.</summary>
public sealed record CardSigner([property: Required] string Id, [property: Required] string Name, [property: Required] string Role,
    [property: Required] bool Signed, [property: Required] bool Turn);

/// <param name="Kind">nota, entrada ou cotacao.</param>
/// <param name="Status">assinado (todos assinaram), aguardando, conferir (envio sem confirmação) ou semenvio.</param>
public sealed record CardDocument([property: Required] string Kind, [property: Required] string Status, string? Title, DateTimeOffset? SentAt,
    [property: Required] CardSigner[] Signers);

/// <param name="Status">assinado (NF, entrada e cotação assinadas por todos), aguardando, enviar ou verificar (NF ainda não identificada).</param>
public sealed record InvoiceCard([property: Required] string Id, [property: Required] string Title, string? Number, string? Supplier, string? Quote,
    decimal? Total, DateOnly? Due, [property: Required] string Url, [property: Required] string Status,
    [property: Required] CardDocument[] Documents, [property: Required] int TasksDone, [property: Required] int Tasks,
    DateTimeOffset? CheckedAt, [property: Required] string[] Problems);

/// <param name="Opme">Cartões do OPME na lista, fora do grid.</param>
/// <param name="Others">Cartões sem NF identificável, fora do grid.</param>
/// <param name="VerifiedAt">Última verificação de assinaturas da lista inteira.</param>
/// <param name="Failure">O Trello não respondeu e a lista é a da última leitura.</param>
public sealed record CardPanel([property: Required] InvoiceCard[] Cards, [property: Required] int Opme, [property: Required] int Others,
    [property: Required] DateOnly Today, [property: Required] DateTimeOffset ReadAt, DateTimeOffset? VerifiedAt, string? VerifiedBy, string? Failure);

/// <param name="Source">De onde veio a chave da NF: xml, pdf ou registro. Nulo enquanto não identificada.</param>
public sealed record InvoiceCardPage([property: Required] InvoiceCard Card, [property: Required] CardTask[] Tasks, [property: Required] string[] Labels,
    int? InvoiceId, string? Series, DateOnly? Issued, string? Source, [property: Required] DateOnly Today);

public sealed record CardCheckInput([StringLength(24)] string? CardId, DateTimeOffset? Run);
/// <param name="Run">Início da verificação. Repita o pedido com ele enquanto <c>Remaining</c> for maior que zero.</param>
public sealed record CardCheck([property: Required] DateTimeOffset Run, [property: Required] int Total, [property: Required] int Remaining,
    [property: Required] int Attached, [property: Required] string[] Problems, DateTimeOffset? VerifiedAt);

public sealed record CardTaskInput([Required, StringLength(24)] string ItemId, bool Complete);
public sealed record CardLinksInput([Required, MaxLength(1000)] string[] Cards, [StringLength(16)] string? Signer);
public sealed record PendingLink([property: Required] string Title, [property: Required] string Link);
public sealed record SignerLinks([property: Required] string Id, [property: Required] string Name, [property: Required] PendingLink[] Documents);
/// <param name="Waiting">Documentos que ainda dependem de uma assinatura anterior à do signatário escolhido.</param>
/// <param name="Missing">Documentos pendentes sem link disponível no Autentique.</param>
public sealed record PendingLinks([property: Required] SignerLinks[] Signers, [property: Required] int Waiting, [property: Required] int Missing);

/// <summary>Última leitura da lista do Trello. Abrir a tela não repete a consulta a cada visita, e uma falha não apaga a lista.</summary>
public sealed class CardBoard(TimeProvider clock)
{
    private sealed record Reading(string Source, TrackingCard[] Cards, DateTimeOffset At);
    private readonly SemaphoreSlim gate = new(1);
    private Reading? last;
    private bool stale;

    public void Invalidate() => stale = true;

    public async Task<(TrackingCard[] Cards, DateTimeOffset At, string? Failure)> ReadAsync(string source, Func<Task<TrackingCard[]>> load, bool fresh,
        CancellationToken token)
    {
        await gate.WaitAsync(token);
        try
        {
            var known = last?.Source == source ? last : null;
            if (!fresh && !stale && known != null && clock.GetUtcNow() - known.At < TimeSpan.FromMinutes(1)) return (known.Cards, known.At, null);
            try
            {
                stale = false;
                last = new(source, await load(), clock.GetUtcNow());
                return (last.Cards, last.At, null);
            }
            catch (TrelloException e) when (!fresh && known != null) { stale = true; return (known.Cards, known.At, e.Message); }
        }
        finally { gate.Release(); }
    }
}

/// <summary>
/// Acompanhamento pelos cartões da lista do Trello. A lista é o único parâmetro: entram os cartões de nota fiscal, e os do OPME ficam
/// de fora. Abrir a tela só lê a lista e os recibos guardados. A situação das assinaturas muda quando alguém pede a verificação, que
/// identifica a NF pelo XML ou pelo PDF anexado ao cartão e consulta o Autentique.
/// </summary>
public sealed class CardTracking(ITrelloService trello, IAutentiqueService autentique, InvoiceDocuments documents, SigningStore store, OpmeStore opme,
    OpmePdf reader, InvoiceRegister register, IDbContextFactory<AppDbContext> factory, CardBoard board, TrackingClock clock)
{
    /// <summary>Documentos do cartão que passam pelo Autentique, na ordem em que a tela mostra.</summary>
    public static readonly string[] Kinds = ["nota", "entrada", "cotacao"];
    private const int Batch = 10, MaxPdf = 20 * 1024 * 1024, MaxXml = 8 * 1024 * 1024;
    private static readonly TimeSpan Budget = TimeSpan.FromSeconds(40);

    // Guardado no cofre com os recibos: traz a chave da NF. Sem link, e-mail ou conteúdo de documento.
    private sealed record Known(string? Key, string? Source, string? FileId, string[] Tried, string? Reason, DateTimeOffset? CheckedAt, string[] Problems,
        Dictionary<string, string> Attached);
    private sealed record State(DateTimeOffset? At, string? By, int Listed, int Pending, Dictionary<string, Known> Cards);
    // Captured: chave do cartão feito na Captura, para a nota que não tem ficha com chave no banco.
    private sealed record Linked(int? Id, string? Key, string? Origin, string? Series, DateOnly? Issued, string? Captured = null);

    private string Id => "acompanhamento" + (opme.Sandbox ? "-test" : "-live");
    private State Read() => store.Read<State>(Id) ?? new(null, null, 0, 0, []);

    private static bool Cites(string? text) => Regex.IsMatch(InvoiceRules.Normalize(text ?? ""), @"\bOPMES?\b");

    /// <summary>
    /// O Trello não guarda de qual modelo o cartão nasceu. É do OPME o cartão registrado pelo Fiora ou que traz OPME no título, nas
    /// etiquetas ou no checklist, ou o item da saída de produtos, que só existe naquele modelo.
    /// </summary>
    public static bool IsOpme(TrackingCard card, IReadOnlySet<string> registered) => registered.Contains(card.Id) || Cites(card.Title) ||
        card.Labels?.Any(Cites) == true || card.Tasks?.Any(t => Cites(t.Checklist) || Cites(t.Name) || OpmeKinds.OfTask(t.Name) == OpmeKinds.Exit) == true;

    /// <summary>Cartão com o número de uma NF ou com o item do checklist que pede a nota assinada.</summary>
    public static bool IsInvoice(TrackingCard card) => NumberOf(card) != null || card.Tasks?.Any(t => OpmeKinds.OfTask(t.Name) == OpmeKinds.Invoice) == true;

    private static string? NumberOf(TrackingCard card)
    {
        if (CardAdoption.Read(card) is { } data) return data.Number;
        var numbers = Regex.Matches(InvoiceRules.Normalize(card.Title), @"\bNF(?:-?E)?[\s#.:º°Nº-]*0*(\d{1,9})(?!\d)").Select(m => m.Groups[1].Value).Distinct().ToArray();
        return numbers.Length == 1 ? numbers[0] : null;
    }

    private static string NumberOf(string key) => int.Parse(key[25..34]).ToString();
    private static string SignerId(string email) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(email.Trim().ToLowerInvariant())))[..12].ToLowerInvariant();
    private string ReceiptId(string kind, string key) => (kind == "nota" ? "" : kind + "-") + SigningStore.Id(key, opme.Sandbox);

    private async Task<string> Source(CancellationToken token)
    {
        try { return await documents.Source(token); }
        catch (TrelloException e) when (e.Status == 409)
        { throw new TrelloException(409, "Nenhuma lista do Trello foi escolhida. Um administrador precisa configurar o acompanhamento."); }
    }

    private async Task<(TrackingCard[] Cards, int Opme, int Others, DateTimeOffset At, string? Failure)> List(bool fresh, CancellationToken token)
    {
        var source = await Source(token);
        var (all, at, failure) = await board.ReadAsync(source, async () =>
        {
            var structure = await trello.BoardAsync(token);
            if (structure.Board.Closed || !structure.Lists.Any(l => l.Id == source && !l.Closed))
                throw new TrelloException(409, "A lista acompanhada não está ativa no quadro do Trello.");
            return await trello.TrackingCardsAsync(structure.Board.Id, source, token);
        }, fresh, token);
        var registered = opme.CardIds();
        var open = all.Where(c => !c.Closed).ToArray();
        var rest = open.Where(c => !IsOpme(c, registered)).ToArray();
        var cards = rest.Where(IsInvoice).ToArray();
        return (cards, open.Length - rest.Length, rest.Length - cards.Length, at, failure);
    }

    private async Task<Dictionary<string, Linked>> Links(string[] ids, CancellationToken token)
    {
        await using var db = await factory.CreateDbContextAsync(token);
        var links = (await db.Danfes.AsNoTracking().Where(n => n.TrelloId != null && ids.Contains(n.TrelloId))
            .Select(n => new { n.TrelloId, Link = new Linked(n.Id, n.AccessKey, n.Origin, n.Series, n.Issued, null) }).ToListAsync(token))
            .ToDictionary(n => n.TrelloId!, n => n.Link);
        if (ids.Any(id => links.GetValueOrDefault(id)?.Key == null))
            foreach (var (card, key) in CapturedCards.Keys(store, opme.Sandbox).Where(c => ids.Contains(c.Key) && links.GetValueOrDefault(c.Key)?.Key == null))
                links[card] = (links.GetValueOrDefault(card) ?? new(null, null, null, null, null)) with { Captured = key };
        return links;
    }

    /// <summary>A chave registrada só vale para o cartão que traz o mesmo número de NF.</summary>
    private static string? Registered(TrackingCard card, Linked? link) =>
        (link?.Key ?? link?.Captured) is { Length: 44 } key && NumberOf(card) is var number && (number == null || number == NumberOf(key)) ? key : null;

    private CardDocument Document(string kind, string? key)
    {
        SigningEntry? entry = null;
        try { entry = key == null ? null : store.Read<SigningEntry>(ReceiptId(kind, key)); }
        // Um recibo ilegível não pode passar por documento que nunca foi enviado.
        catch (Exception e) when (e is IOException or CryptographicException or JsonException) { return new(kind, "conferir", null, null, []); }
        if (entry == null || entry.Receipt.Status == "rejected" || entry.Key != key) return new(kind, "semenvio", null, null, []);
        var receipt = entry.Receipt;
        if (receipt.Status != "sent") return new(kind, "conferir", receipt.Title, receipt.SentAt, []);
        // Os signatários ficam na ordem do processo: cada um só assina depois do anterior.
        var turn = Array.FindIndex(receipt.Signers, s => s.Status != "signed");
        return new(kind, receipt.Signers.Length > 0 && turn < 0 ? "assinado" : "aguardando", receipt.Title, receipt.SentAt,
            receipt.Signers.Select((s, i) => new CardSigner(SignerId(s.Person.Email), s.Person.Name, s.Person.Role, s.Status == "signed", i == turn)).ToArray());
    }

    private InvoiceCard Row(TrackingCard card, Known? known, Linked? link)
    {
        var data = CardAdoption.Read(card);
        var key = known?.Key ?? Registered(card, link);
        var papers = Kinds.Select(kind => Document(kind, key)).ToArray();
        var status = key == null ? "verificar" : papers.Any(d => d.Status is "aguardando" or "conferir") ? "aguardando"
            : papers.Any(d => d.Status == "semenvio") ? "enviar" : "assinado";
        var tasks = card.Tasks ?? [];
        return new(card.Id, card.Title, data?.Number ?? NumberOf(card) ?? (key == null ? null : NumberOf(key)), data?.Supplier, data?.Quote, data?.Total,
            card.Due is { } due ? clock.Day(due) : null, card.Url, status, papers, tasks.Count(t => t.Complete), tasks.Length, known?.CheckedAt,
            known is { Reason: { } reason } ? [reason, .. known.Problems] : known?.Problems ?? []);
    }

    public async Task<CardPanel> PanelAsync(CancellationToken token)
    {
        var (cards, orthopedic, others, at, failure) = await List(false, token);
        var state = Read();
        var links = await Links(cards.Select(c => c.Id).ToArray(), token);
        return new(cards.Select(c => Row(c, state.Cards.GetValueOrDefault(c.Id), links.GetValueOrDefault(c.Id))).ToArray(), orthopedic, others,
            clock.Today, at, state.At, state.By, failure);
    }

    /// <summary>Contagem da última verificação, para a Visão geral. Não consulta o Trello.</summary>
    public (int Listed, int Pending, DateTimeOffset? At) Summary()
    {
        try { return Read() is var state ? (state.Listed, state.Pending, state.At) : default; }
        catch (Exception e) when (e is SigningException or IOException or UnauthorizedAccessException or CryptographicException or JsonException) { return default; }
    }

    private async Task<TrackingCard> Require(string cardId, CancellationToken token)
    {
        if (!Regex.IsMatch(cardId, "^[a-f0-9]{24}$")) throw new TrelloException(400, "Cartão inválido.");
        var source = await Source(token);
        var card = await trello.TrackedCardAsync((await trello.BoardAsync(token)).Board.Id, cardId, token);
        return card is { Closed: false } && card.ListId == source && !IsOpme(card, opme.CardIds()) && IsInvoice(card) ? card
            : throw new TrelloException(404, "Este cartão não está mais na lista acompanhada. Ele pode ter sido movido, arquivado ou excluído no Trello.");
    }

    private async Task<InvoiceCardPage> Page(TrackingCard card, CancellationToken token)
    {
        var known = Read().Cards.GetValueOrDefault(card.Id);
        var link = (await Links([card.Id], token)).GetValueOrDefault(card.Id);
        var data = CardAdoption.Read(card);
        return new(Row(card, known, link), card.Tasks ?? [], card.Labels ?? [], link?.Id, link?.Series ?? data?.Series, link?.Issued ?? data?.Issued,
            known?.Key != null ? known.Source : Registered(card, link) != null ? "registro" : null, clock.Today);
    }

    public async Task<InvoiceCardPage> CardAsync(string cardId, CancellationToken token) => await Page(await Require(cardId, token), token);

    /// <summary>Marca ou desmarca no Trello um item do checklist do cartão e devolve a ficha como ficou.</summary>
    public async Task<InvoiceCardPage> CheckTaskAsync(string cardId, string itemId, bool complete, CancellationToken token)
    {
        var card = await Require(cardId, token);
        var task = card.Tasks?.FirstOrDefault(t => t.Id == itemId) ?? throw new TrelloException(409, "O checklist mudou no Trello. Atualize a tela.");
        if (task.Complete != complete)
        {
            await trello.CheckItemAsync(cardId, itemId, complete, token);
            board.Invalidate();
        }
        return await Page(card with { Tasks = card.Tasks!.Select(t => t.Id == itemId ? t with { Complete = complete } : t).ToArray() }, token);
    }

    /// <summary>
    /// Links de assinatura pendentes, agrupados por signatário. Cada documento aparece só para quem está na vez de assinar: enquanto o
    /// segundo signatário não assina, o terceiro não recebe o link.
    /// </summary>
    public async Task<PendingLinks> LinksAsync(CardLinksInput input, CancellationToken token)
    {
        var wanted = input.Cards.ToHashSet();
        var (cards, _, _, _, _) = await List(false, token);
        var state = Read();
        var links = await Links(cards.Select(c => c.Id).ToArray(), token);
        // A ordem recebida é a da tela.
        var order = input.Cards.Select((id, i) => (id, i)).DistinctBy(x => x.id).ToDictionary(x => x.id, x => x.i);
        var found = new List<(string Id, string Name, int Rank, PendingLink Link)>();
        var (waiting, missing) = (0, 0);
        foreach (var card in cards.Where(c => wanted.Contains(c.Id)).OrderBy(c => order[c.Id]))
        {
            if ((state.Cards.GetValueOrDefault(card.Id)?.Key ?? Registered(card, links.GetValueOrDefault(card.Id))) is not { } key) continue;
            foreach (var kind in Kinds)
            {
                if (store.Read<SigningEntry>(ReceiptId(kind, key)) is not { Receipt: { Status: "sent" } receipt } entry || entry.Key != key) continue;
                var turn = Array.FindIndex(receipt.Signers, s => s.Status != "signed");
                if (turn < 0) continue;
                var person = receipt.Signers[turn];
                var id = SignerId(person.Person.Email);
                if (input.Signer is { Length: > 0 } signer && signer != id)
                {
                    if (receipt.Signers.Skip(turn + 1).Any(s => s.Status != "signed" && SignerId(s.Person.Email) == signer)) waiting++;
                    continue;
                }
                if (person.Link == null) missing++;
                else found.Add((id, person.Person.Name, turn, new(receipt.Title, person.Link)));
            }
        }
        return new(found.GroupBy(f => f.Id).OrderBy(g => g.Min(f => f.Rank)).ThenBy(g => g.First().Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(g => new SignerLinks(g.Key, g.Last().Name, g.Select(f => f.Link).ToArray())).ToArray(), waiting, missing);
    }

    /// <summary>
    /// Verifica as assinaturas de um cartão ou da lista inteira, em lotes. Uma falha em um cartão vira aviso e não impede os outros.
    /// </summary>
    public async Task<CardCheck> VerifyAsync(CardCheckInput input, string actor, CancellationToken token)
    {
        IDisposable guard;
        try { guard = store.Lock(Id); }
        catch (SigningException e) when (e.Status == 409) { throw new TrelloException(409, "Já há uma verificação de assinaturas em andamento. Aguarde e tente de novo."); }
        using (guard)
        {
            var now = clock.Now;
            var run = input.Run is { } start && start <= now ? start : now;
            var single = input.CardId != null;
            var (cards, _, _, _, _) = await List(single || input.Run == null, token);
            var state = Read();
            bool Done(TrackingCard c) => state.Cards.GetValueOrDefault(c.Id)?.CheckedAt >= run;
            var batch = (single ? cards.Where(c => c.Id == input.CardId) : cards.Where(c => !Done(c))).Take(Batch).ToArray();
            if (single && batch.Length == 0)
                throw new TrelloException(404, "Este cartão não está mais na lista acompanhada. Ele pode ter sido movido, arquivado ou excluído no Trello.");

            var links = await Links(batch.Select(c => c.Id).ToArray(), token);
            var notes = batch.ToDictionary(c => c.Id, _ => new List<string>());
            var watch = Stopwatch.StartNew();
            var read = 0;
            try
            {
                foreach (var card in batch)
                {
                    state.Cards[card.Id] = await Identify(card, state.Cards.GetValueOrDefault(card.Id), links.GetValueOrDefault(card.Id), single, actor, notes[card.Id], token);
                    read++;
                    // O restante segue no próximo pedido. Quem hospeda o Fiora encerra pedidos longos.
                    if (watch.Elapsed > Budget) break;
                }
            }
            // As chaves já lidas ficam guardadas mesmo se o Trello parar no meio.
            finally { store.Write(Id, state); }

            batch = batch[..read];
            var receipts = batch.SelectMany(c => state.Cards[c.Id].Key is { } key ? Kinds.Select(kind => ReceiptId(kind, key)) : []).Distinct().ToArray();
            var failed = receipts.Length == 0 ? [] : (await autentique.RefreshAsync(receipts, token)).ToHashSet();
            var attached = 0;
            foreach (var card in batch)
            {
                var known = state.Cards[card.Id];
                var problems = notes[card.Id];
                if (known.Key is { } key)
                    foreach (var kind in Kinds)
                    {
                        if (failed.Contains(ReceiptId(kind, key))) { problems.Add($"O Autentique não confirmou a situação {Of(kind)}."); continue; }
                        try
                        {
                            (known, var added) = await Attach(card, known, kind, token);
                            if (added) attached++;
                        }
                        catch (Exception e) when (e is TrelloException { Status: not 429 } or SigningException) { problems.Add($"Versão assinada {Of(kind)}: {e.Message}"); }
                        catch (Exception e) when (e is HttpRequestException || e is OperationCanceledException && !token.IsCancellationRequested)
                        { problems.Add($"O Autentique não entregou a versão assinada {Of(kind)}. Verifique de novo em alguns minutos."); }
                    }
                state.Cards[card.Id] = known with { CheckedAt = clock.Now, Problems = problems.Distinct().ToArray() };
                store.Write(Id, state);
                if (watch.Elapsed > Budget) break;
            }
            if (attached > 0) board.Invalidate();

            var remaining = single ? 0 : cards.Count(c => !Done(c));
            if (remaining == 0)
            {
                var present = cards.Select(c => c.Id).ToHashSet();
                var all = await Links([.. present], token);
                var pending = cards.Count(c => Row(c, state.Cards.GetValueOrDefault(c.Id), all.GetValueOrDefault(c.Id)).Status == "aguardando");
                state = state with { Listed = cards.Length, Pending = pending, At = single ? state.At : clock.Now, By = single ? state.By : actor,
                    Cards = state.Cards.Where(c => present.Contains(c.Key)).ToDictionary() };
                store.Write(Id, state);
            }
            var messages = batch.Where(c => state.Cards.GetValueOrDefault(c.Id) is { CheckedAt: { } at } && at >= run).SelectMany(c =>
            {
                var item = state.Cards[c.Id];
                var name = NumberOf(c) is { } number ? "NF " + number : c.Title;
                return (item.Reason is { } reason ? item.Problems.Prepend(reason) : item.Problems).Select(p => name + ": " + p);
            }).ToArray();
            return new(run, single ? 1 : cards.Length, remaining, attached, messages, state.At);
        }
    }

    /// <summary>Final do nome do arquivo, sem acento.</summary>
    private static string Suffix(string kind) => kind switch { "nota" => "", "entrada" => " - ENTRADA", _ => " - COTACAO" };

    private static string Of(string kind) => kind switch { "nota" => "da NF", "entrada" => "da entrada", _ => "da cotação" };

    private static async Task<T> Patient<T>(Func<Task<T>> read, CancellationToken token)
    {
        try { return await read(); }
        // O limite do Trello é por 10 segundos: esperar aqui evita refazer o lote.
        catch (TrelloException e) when (e is { Status: 429, RetryAfter: > 0 and <= 10 })
        {
            await Task.Delay(TimeSpan.FromSeconds(e.RetryAfter!.Value), token);
            return await read();
        }
    }

    private static bool Xml(TrelloAttachment a) => a.Name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase);
    private static bool Pdf(TrelloAttachment a) => a.MimeType == "application/pdf" || a.Name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase);

    /// <summary>Documento que o nome do anexo indica. Sem indício, um PDF pode ser a própria nota.</summary>
    private static string? KindOf(string name)
    {
        var text = InvoiceRules.Normalize(name);
        return Regex.IsMatch(text, @"BOLETO|COMPROVANTE|\bCARTA\b|\bSAIDA\b|\bPEDIDO\b|\bORDEM\b") ? null : text.Contains("COTACAO") ? "cotacao" : text.Contains("ENTRADA") ? "entrada" : "nota";
    }

    private static bool Names(string name, string number) => Regex.IsMatch(name, @"(?<!\d)0*" + Regex.Escape(number) + @"(?!\d)");

    /// <summary>Descobre a chave da NF pelo XML ou pelo PDF do cartão. O registro do Fiora só vale quando nenhum dos dois serve.</summary>
    private async Task<Known> Identify(TrackingCard card, Known? old, Linked? link, bool again, string actor, List<string> problems, CancellationToken token)
    {
        old ??= new(null, null, null, [], null, null, [], []);
        var uploads = card.Attachments.Where(a => a.IsUpload).ToArray();
        if (old is { Key: not null, FileId: { } file } && uploads.Any(a => a.Id == file)) return old with { Reason = null };
        var number = NumberOf(card);
        var tried = again ? [] : old.Tried.Where(id => uploads.Any(a => a.Id == id)).ToHashSet();
        var candidates = uploads.Where(Xml).Take(3).Concat(uploads.Where(a => !Xml(a) && Pdf(a) && KindOf(a.Name) == "nota")
            .OrderByDescending(a => number != null && Names(a.Name, number)).Take(3)).ToArray();
        string? reason = null;
        foreach (var item in candidates.Where(a => !tried.Contains(a.Id)))
        {
            string? key = null;
            var xml = Xml(item);
            try
            {
                var bytes = await Patient(() => trello.DownloadAsync(card.Id, item, xml ? MaxXml : MaxPdf, token), token);
                var invoice = xml ? InvoiceXml.Read(bytes) : null;
                key = invoice != null ? invoice.Key : reader.ReadInvoice(item.Name, bytes).Key;
                if (key != null && number != null && NumberOf(key) != number) { reason = $"O documento anexado é da NF {NumberOf(key)}, não da NF do cartão."; key = null; }
                // O XML do cartão completa a ficha criada só com os dados do cartão.
                if (key != null && invoice != null && link is { Key: null, Origin: CardAdoption.Origin })
                    try { await register.Import(invoice, actor, "XML do cartão", token, card.Id); }
                    catch (TrackingException e) { problems.Add(e.Message); }
            }
            catch (TrelloException e) when (e.Status is 404 or 413) { }
            catch (Exception e) when (e is TrackingException or XmlException or SupportingPdfException or RegexMatchTimeoutException or FormatException) { }
            tried.Add(item.Id);
            if (key != null) return old with { Key = key, Source = xml ? "xml" : "pdf", FileId = item.Id, Tried = [.. tried], Reason = null };
        }
        // Com o anexo trocado por um que não se lê, a chave já conferida continua valendo para o mesmo número.
        if (old.Key != null && number == NumberOf(old.Key)) return old with { FileId = null, Tried = [.. tried], Reason = null };
        if (Registered(card, link) is { } registered)
            return old with { Key = registered, Source = "registro", FileId = null, Tried = [.. tried], Reason = null };
        reason ??= old.Reason != null && tried.Count > 0 ? old.Reason : candidates.Length == 0 ? "O cartão não tem o XML nem o PDF da nota."
            : "A chave da NF não foi encontrada nos documentos do cartão.";
        return old with { Key = null, Source = null, FileId = null, Tried = [.. tried], Reason = reason };
    }

    /// <summary>
    /// Põe no cartão o documento assinado por todos e retira a versão que ele substitui. Uma versão com parte das assinaturas não vai para
    /// o cartão: ela se chamaria “ASSINADA” sem estar.
    /// </summary>
    private async Task<(Known Known, bool Added)> Attach(TrackingCard card, Known known, string kind, CancellationToken token)
    {
        var id = ReceiptId(kind, known.Key!);
        if (Document(kind, known.Key).Status != "assinado" ||
            known.Attached.GetValueOrDefault(kind) is { } current && card.Attachments.Any(a => a.Id == current)) return (known, false);
        if (await autentique.SignedAsync(id, token) is not { Pdf: { } pdf } version || version.Signed < version.Signers) return (known, false);
        var home = (await trello.BoardAsync(token)).Board.Id;
        var live = await Patient(() => trello.TrackedCardAsync(home, card.Id, token), token);
        if (live is not { Closed: false } || live.ListId != card.ListId) throw new TrelloException(409, "o cartão saiu da lista acompanhada.");
        var number = NumberOf(known.Key!);
        var who = Regex.Replace(CardAdoption.Read(live)?.Supplier ?? "NF", @"[<>:""/\\|?*\p{Cc}\s]+", " ").Trim(' ', '.', '~');
        // Só o nome que o Fiora dá aos arquivos diz qual anexo é a versão anterior. Um PDF com outro nome continua no cartão.
        bool Fiora(string name) => Regex.Match(InvoiceRules.Normalize(SignedAttachment.Stem(name)), @"^(.+) 0*" + number + Suffix(kind) + "$") is { Success: true } m &&
            InvoiceRules.Normalize(who) is var supplier && (m.Groups[1].Value.StartsWith(supplier, StringComparison.Ordinal) || supplier.StartsWith(m.Groups[1].Value, StringComparison.Ordinal));
        var stem = live.Attachments.Where(a => a.IsUpload && Pdf(a) && Fiora(a.Name)).Select(a => SignedAttachment.Stem(a.Name)).FirstOrDefault()
            ?? who + " " + number + (kind == "cotacao" ? " - COTAÇÃO" : Suffix(kind));
        var (file, added) = await SignedAttachment.ReplaceAsync(trello, live, stem, SignedAttachment.NameOf(stem, pdf), pdf, known.Attached.GetValueOrDefault(kind), token);
        // A chave continua valendo quando o PDF lido foi trocado pela versão assinada da mesma nota.
        return (known with { Attached = new(known.Attached) { [kind] = file.Id }, FileId = kind == "nota" && known.Source == "pdf" ? file.Id : known.FileId }, added);
    }
}
