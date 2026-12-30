using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Models;
using Fiora.Services.Documents;
using Fiora.Services.Implementatios;
using Fiora.Services.Interfaces;
using Fiora.Services.Tracking;

namespace Fiora.Services.Opme;

public static class OpmeKinds
{
    public const string Invoice = "nota", Entry = "entrada", Exit = "saida", Checklist = "checklist", Slip = "boleto";
    /// <summary>Anexos obrigatórios do cartão, na ordem do processo.</summary>
    public static readonly string[] All = [Invoice, Entry, Exit, Checklist, Slip];
    /// <summary>Documentos que passam pelo Autentique antes da versão final.</summary>
    public static readonly string[] Signed = [Invoice, Entry];

    /// <summary>Documento que um item do checklist do modelo comprova. Itens que não citam um documento ficam para a pessoa marcar.</summary>
    public static string? OfTask(string name)
    {
        var text = InvoiceRules.Normalize(name);
        return text.Contains("ENTRADA") ? Entry : Regex.IsMatch(text, @"\bSAIDA\b") ? Exit : Regex.IsMatch(text, @"CHECK-? ?LIST") ? Checklist :
            Regex.IsMatch(text, @"\bBOLETO\b") ? Slip : Regex.IsMatch(text, @"\bNF\b|\bNOTA FISCAL\b") && Regex.IsMatch(text, "ATEST|ASSINAD") ? Invoice : null;
    }
}

public sealed record OpmeDocument([property: Required] string Kind, [property: Required] string Name, [property: Required] bool Attached,
    [property: Required] bool Sent, [property: Required] int Signed, [property: Required] int Signers);

public sealed record OpmeProcess(
    [property: Required] string Key, [property: Required] string Number, [property: Required] string Series,
    [property: Required] string Supplier, [property: Required] string Cnpj, DateOnly? Issued, decimal? Total, DateOnly? Due,
    [property: Required] int Year, [property: Required] int Month, [property: Required] string Folder,
    [property: Required] string Patient, DateOnly? Surgery, string? Payment, SupportingBox? EntryBox,
    [property: Required] OpmeDocument[] Documents, TrelloCardLink? Card, [property: Required] string Status,
    [property: Required] string[] Missing, [property: Required] DateTimeOffset Updated);

/// <summary>O que já existe desta NF no Fiora, para avisar antes de continuar.</summary>
public sealed record OpmeTrace(OpmeProcess? Process, [property: Required] string[] Notices);

/// <param name="DocumentId">Envio mostrado no aviso, para não desconsiderar outro feito enquanto isso. Nulo quando ainda não confirmado.</param>
public sealed record OpmeResendInput([Required, StringLength(44, MinimumLength = 44)] string Key, [StringLength(100)] string? DocumentId);
public sealed record OpmeResend(OpmeProcess? Process, string? Warning);

/// <summary>Local da assinatura da entrada, nas mesmas medidas de <see cref="SupportingBox"/>.</summary>
public sealed record OpmeBox(int Page, double PageWidth, double PageHeight, double X, double Y, double Width, double Height);
public sealed record OpmeFileInput([Required, StringLength(20)] string Kind, [Required, StringLength(240)] string Name);
public sealed record OpmeSupplierInput([Required, StringLength(14)] string Cnpj, [Required, StringLength(120)] string Name, string? Payment);
public sealed record OpmeKeyInput([Required, StringLength(44, MinimumLength = 44)] string Key);

/// <summary>Campos nulos mantêm o que já estava gravado. <c>Payment</c> vazio apaga os dados para pagamento.</summary>
public sealed record OpmeSave
{
    [Required, StringLength(44, MinimumLength = 44)] public required string Key { get; init; }
    [Range(2000, 2100)] public required int Year { get; init; }
    [Range(1, 12)] public required int Month { get; init; }
    [Required, StringLength(200)] public required string Folder { get; init; }
    [StringLength(120)] public string? Patient { get; init; }
    public DateOnly? Surgery { get; init; }
    [StringLength(120)] public string? Supplier { get; init; }
    public DateOnly? Issued { get; init; }
    public decimal? Total { get; init; }
    public DateOnly? Due { get; init; }
    public string? Payment { get; init; }
    public OpmeBox? EntryBox { get; init; }
    public OpmeFileInput[]? Files { get; init; }
}

public sealed record OpmeCardInput
{
    [Required, StringLength(44, MinimumLength = 44)] public required string Key { get; init; }
    [StringLength(24)] public string? ListId { get; init; }
    [StringLength(24)] public string? TemplateId { get; init; }
    public string[]? TaskIds { get; init; }
    public string[]? LabelIds { get; init; }
    [StringLength(512)] public string? Title { get; init; }
    [StringLength(3000)] public string? Description { get; init; }
    public DateOnly? Due { get; init; }
    /// <summary>A pessoa leu o aviso de registro existente e quer continuar.</summary>
    public bool Confirmed { get; init; }
    /// <summary>Usa o cartão encontrado pelo Fiora em vez de criar outro.</summary>
    [StringLength(24)] public string? UseCard { get; init; }
}

/// <param name="Status">pronto, registro (há registro sem cartão), encontrado (cartão existente) ou criado.</param>
public sealed record OpmeCardPlan([property: Required] string Status, [property: Required] string BoardName,
    [property: Required] TrelloList[] Lists, string? ListId, [property: Required] TrelloLabel[] Labels,
    [property: Required] PaymentTemplate[] Templates, TrelloCardLink? Card = null, string? Notice = null, OpmeProcess? Process = null);

public sealed record OpmeSignedFile([property: Required] string Kind, [property: Required] string Name, [property: Required] string Base,
    [property: Required] int Signed, [property: Required] int Signers);
public sealed record OpmeSync([property: Required] OpmeProcess Process, [property: Required] OpmeSignedFile[] Files,
    [property: Required] int Attached, [property: Required] string[] Problems);

/// <summary>
/// Processo de uma NF de OPME: registro do andamento, cartão no Trello antes da assinatura, anexos e troca pelas versões
/// assinadas. Diferente da Captura, o cartão não depende do recibo do Autentique e um registro anterior avisa, sem bloquear.
/// </summary>
public sealed class OpmeService(OpmeStore store, ITrelloService trello, IAutentiqueService autentique, InvoiceDocuments documents,
    IDbContextFactory<AppDbContext> factory, TimeProvider clock)
{
    private sealed record CaptureReservation(string DocumentId, string BoardId, TrelloCardLink? Card = null, bool Rejected = false);
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    private static void Validate(string key)
    {
        try { PortalDanfeService.ValidateKey(key); }
        catch (CaptureException e) { throw new TrelloException(400, e.Message); }
    }

    private static string Number(string key) => int.Parse(key[25..34]).ToString();
    private static string Series(string key) => int.Parse(key[22..25]).ToString();

    private OpmeRecord Require(string key)
    {
        Validate(key);
        return store.Read(key) ?? throw new TrelloException(409, "Comece pela preparação da nota fiscal deste processo.");
    }

    private OpmeProcess View(OpmeRecord r)
    {
        var files = OpmeKinds.All.Select(kind =>
        {
            var file = r.Files.FirstOrDefault(f => f.Kind == kind);
            var receipt = OpmeKinds.Signed.Contains(kind) ? store.Receipt(r.Key, kind == OpmeKinds.Invoice ? null : kind) : null;
            var sent = receipt?.Receipt.Status == "sent";
            return (File: file, Document: file == null && !sent ? null : new OpmeDocument(kind, file?.Latest ?? "", file?.OnCard == true, sent,
                file?.Signed ?? 0, file is { Signers: > 0 } ? file.Signers : receipt?.Receipt.Signers.Length ?? 0));
        }).ToArray();
        // Sem boleto, os dados para pagamento na descrição do cartão cumprem o papel dele.
        var missing = OpmeKinds.All.Where(kind => r.Files.All(f => f.Kind != kind || !f.OnCard) && !(kind == OpmeKinds.Slip && r.Payment != null)).ToArray();
        var card = r.Card?.Link;
        var sentAll = OpmeKinds.Signed.All(kind => files.Any(f => f.Document?.Kind == kind && f.Document.Sent));
        var signed = OpmeKinds.Signed.All(kind => r.Files.Any(f => f.Kind == kind && f.Complete));
        var status = card == null || missing.Length > 0 || !sentAll && !signed ? "andamento" : signed ? "finalizado" : "aguardando";
        return new(r.Key, Number(r.Key), Series(r.Key), r.Supplier, r.Key[6..20], r.Issued, r.Total, r.Due, r.Year, r.Month, r.Folder,
            r.Patient, r.Surgery, r.Payment, r.EntryBox, files.Select(f => f.Document).OfType<OpmeDocument>().ToArray(), card, status, missing, r.Updated);
    }

    public OpmeProcess[] List(int? year) => store.All().Where(r => year == null || r.Year == year)
        .OrderBy(r => r.Year).ThenBy(r => r.Month).ThenBy(r => r.Folder, StringComparer.OrdinalIgnoreCase).Select(View).ToArray();

    private string When(DateTimeOffset at) => TimeZoneInfo.ConvertTime(at, Zone).ToString("dd/MM/yyyy 'às' HH:mm");

    // Envio e cartão feitos fora deste processo. O que o próprio processo enviou não é novidade para quem está nele.
    private IEnumerable<string> Registered(string key, DateTimeOffset? started)
    {
        foreach (var (kind, label) in new[] { ((string?)null, "Esta nota fiscal"), (OpmeKinds.Entry, "A entrada desta nota") })
            if (store.Receipt(key, kind)?.Receipt is { } receipt && (started == null || receipt.SentAt < started.Value.AddMinutes(-1)))
                yield return receipt.Status == "sent" ? $"{label} já foi enviada para assinatura em {When(receipt.SentAt)}."
                    : $"{label} tem um envio para assinatura sem confirmação, de {When(receipt.SentAt)}.";
        if (store.Reservation<CaptureReservation>(key) is { Rejected: false } card)
            yield return card.Card == null ? "A Captura de Notas Fiscais começou um cartão para esta nota, sem confirmação do Trello."
                : "A Captura de Notas Fiscais já criou um cartão para esta nota.";
    }

    public OpmeTrace Trace(string key)
    {
        Validate(key);
        var record = store.Read(key);
        return new(record == null ? null : View(record), Registered(key, record?.Created).ToArray());
    }

    /// <summary>
    /// Desconsidera o envio da nota para assinatura, depois que a pessoa confirmou o aviso. A nota volta a "pronta para assinatura",
    /// e a versão assinada que estava no cartão sai quando a nova entrar.
    /// </summary>
    public async Task<OpmeResend> ResendAsync(string owner, OpmeResendInput input, CancellationToken token)
    {
        Validate(input.Key);
        using var guard = store.Lock(input.Key);
        autentique.Discard(owner, input.Key, input.DocumentId);
        if (store.Read(input.Key) is not { } record) return new(null, null);
        record = record with { Updated = clock.GetUtcNow(), Files = record.Files.Select(f => f.Kind != OpmeKinds.Invoice ? f
            : f with { Current = null, Signed = 0, Signers = 0 }).ToArray() };
        store.Write(record);
        if (record.Card is not { Link: { } link, Marker: { } marker } card ||
            card.Tasks.FirstOrDefault(t => t.Complete && OpmeKinds.OfTask(t.Name) == OpmeKinds.Invoice) is not { } done) return new(View(record), null);
        try
        {
            var tasks = card.Tasks.Select(t => t.Id == done.Id ? t with { Complete = false } : t).ToArray();
            await trello.ApplyChecklistAsync(card.BoardId, link.Id, marker, tasks, token, done.Id);
            record = record with { Card = card with { Tasks = tasks } };
            store.Write(record);
            return new(View(record), null);
        }
        catch (TrelloException) { return new(View(record), $"O item “{done.Name}” continua marcado no cartão. Desmarque no Trello."); }
    }

    private static string Text(string? value, string fallback, int max)
    {
        var text = value == null ? fallback : Regex.Replace(value, @"[\p{Cc}\p{Cf}\s]+", " ").Trim();
        return text.Length > max ? text[..max] : text;
    }

    private static string FileName(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || !name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) || name.StartsWith('.') || name.StartsWith('~') ||
            name.Any(c => char.IsControl(c) || "/\\:*?\"<>|".Contains(c)))
            throw new TrelloException(400, "Nome de documento inválido.");
        return name.Normalize();
    }

    public async Task<OpmeProcess> SaveAsync(string owner, OpmeSave input, CancellationToken token)
    {
        Validate(input.Key);
        if (input.Files?.Any(f => !OpmeKinds.All.Contains(f.Kind)) == true) throw new TrelloException(400, "Tipo de documento inválido.");
        if (input.Total is < 0 or >= 1000000000m) throw new TrelloException(400, "Confira o valor da nota.");
        var payment = input.Payment == null ? null : PaymentDetails.Validate(input.Payment);
        using var guard = store.Lock(input.Key);
        var now = clock.GetUtcNow();
        var old = store.Read(input.Key);
        var files = (old?.Files ?? []).ToList();
        foreach (var file in input.Files ?? [])
        {
            var name = FileName(file.Name);
            var index = files.FindIndex(f => f.Kind == file.Kind);
            // Documento refeito: a versão assinada anterior deixa de valer, e o anexo antigo sai quando o novo entrar.
            if (index < 0) files.Add(new(file.Kind, name));
            else if (files[index].Name != name) files[index] = new(file.Kind, name, AttachmentId: files[index].AttachmentId, Attached: files[index].Attached);
        }
        var folder = Text(input.Folder, "", 200);
        var record = new OpmeRecord(input.Key, store.Sandbox, old?.Owner ?? owner, input.Year, input.Month, folder,
            Text(input.Patient, old?.Patient ?? "", 120), input.Surgery ?? old?.Surgery, Text(input.Supplier, old?.Supplier ?? "", 120),
            input.Issued ?? old?.Issued, input.Total ?? old?.Total, input.Due ?? old?.Due,
            payment == null ? old?.Payment : payment.Length == 0 ? null : payment, input.EntryBox is { } b ? new(b.Page, b.PageWidth, b.PageHeight, b.X, b.Y, b.Width, b.Height) : old?.EntryBox, files.ToArray(),
            old?.Card, old?.Created ?? now, now);
        if (record.Supplier.Length < 2) throw new TrelloException(400, "Informe o fornecedor da nota.");
        store.Write(record);
        // A pasta recebeu outra nota antes do cartão: o rascunho da nota trocada não fica solto na lista.
        foreach (var other in store.All().Where(r => r.Key != record.Key && r.Year == record.Year && r.Month == record.Month && r.Card == null &&
            string.Equals(r.Folder, record.Folder, StringComparison.OrdinalIgnoreCase))) store.Delete(other.Key);
        if (old?.Card?.Link is { } link && record.Payment != old.Payment) await Describe(record, link, token);
        return View(record);
    }

    private async Task Describe(OpmeRecord record, TrelloCardLink link, CancellationToken token)
    {
        var board = await trello.BoardAsync(token);
        if (await trello.TrackedCardAsync(board.Board.Id, link.Id, token) is not { Closed: false } card) return;
        var description = PaymentDetails.Apply(card.Description, record.Payment);
        if (description != card.Description.Replace("\r", "")) await trello.UpdateDescriptionAsync(link.Id, description, token);
    }

    /// <summary>
    /// Procura um cartão aberto desta NF que não veio deste processo: o vinculado na central, o da Captura ou um feito à mão na
    /// lista acompanhada. Devolve o aviso quando há registro e nenhum cartão identificado.
    /// </summary>
    private async Task<(TrelloCardLink? Card, string[] Notices)> Existing(OpmeRecord record, string boardId, string? source, CancellationToken token)
    {
        var notices = Registered(record.Key, record.Created).ToList();
        async Task<TrelloCardLink?> Active(string id) =>
            await trello.TrackedCardAsync(boardId, id, token) is { Closed: false } card ? new(card.Id, card.Url) : null;

        if (store.Reservation<CaptureReservation>(record.Key)?.Card is { } captured && await Active(captured.Id) is { } fromCapture) return (fromCapture, []);
        await using var db = await factory.CreateDbContextAsync(token);
        var note = await db.Danfes.AsNoTracking().Where(n => n.AccessKey == record.Key).Select(n => new { n.TrelloId, n.TrelloStage }).SingleOrDefaultAsync(token);
        if (note?.TrelloId != null)
        {
            if (await Active(note.TrelloId) is { } tracked) return (tracked, []);
            notices.Add("O acompanhamento registra um cartão desta nota que não está mais aberto no quadro.");
        }
        if (note?.TrelloStage is TrelloFlow.Analysis or TrelloFlow.Paid)
            notices.Add("O acompanhamento mostra esta nota como já encaminhada ou paga.");
        if (source == null) return (null, notices.ToArray());
        var number = Number(record.Key);
        var matches = (await trello.TrackingCardsAsync(boardId, source, token)).Where(c => !c.Closed && CardAdoption.Read(c) is { } data &&
            data.Number == number && (data.Key != null ? data.Key == record.Key : CardAdoption.SameSupplier(data.Supplier, record.Supplier))).Take(2).ToArray();
        if (matches.Length == 1) return (new(matches[0].Id, matches[0].Url), []);
        if (matches.Length > 1) notices.Add("Há mais de um cartão com esta NF e este fornecedor na lista acompanhada.");
        return (null, notices.ToArray());
    }

    private async Task<string?> Source(TrelloStructure structure, CancellationToken token)
    {
        try { return await documents.Source(token) is var id && structure.Lists.Any(l => l.Id == id && !l.Closed) ? id : null; }
        catch (TrelloException e) when (e.Status == 409) { return null; }
    }

    public async Task<OpmeCardPlan> PrepareAsync(string key, CancellationToken token)
    {
        var record = Require(key);
        using var guard = store.Lock(key);
        var structure = await trello.BoardAsync(token);
        var board = structure.Board;
        if (board.Closed) throw new TrelloException(409, "O quadro do Trello está arquivado.");
        var notices = new List<string>();
        if (record.Card is { Rejected: false } card && card.BoardId == board.Id)
        {
            // Uma criação sem resposta deixa o marcador no quadro: procure antes de sugerir outra.
            var link = card.Link ?? (card.Marker == null ? null : await trello.FindCardAsync(board.Id, card.Marker, token));
            if (link != null && await trello.TrackedCardAsync(board.Id, link.Id, token) is { Closed: false })
            {
                if (card.Link == null) store.Write(record = record with { Card = card with { Link = link } });
                return new("criado", board.Name, [], null, [], [], link, null, View(record));
            }
            notices.Add(card.Link != null ? "O cartão deste processo foi arquivado ou excluído no Trello."
                : "Uma criação anterior não foi confirmada pelo Trello e o cartão não está no quadro.");
        }
        var source = await Source(structure, token);
        var (existing, others) = await Existing(record, board.Id, source, token);
        // O modelo do OPME vem primeiro, mesmo oculto no Trello; os demais continuam disponíveis.
        var templates = await trello.TemplatesAsync(board.Id, token, "OPME");
        notices.AddRange(others);
        return new(existing != null ? "encontrado" : notices.Count > 0 ? "registro" : "pronto", board.Name,
            structure.Lists.Where(l => !l.Closed).ToArray(), source, structure.Labels, templates, existing,
            existing != null ? "Já existe um cartão aberto desta nota no Trello." : notices.Count > 0 ? string.Join(" ", notices) : null, View(record));
    }

    public async Task<OpmeCardPlan> CreateAsync(OpmeCardInput input, CancellationToken token)
    {
        var record = Require(input.Key);
        using var guard = store.Lock(input.Key);
        record = store.Read(input.Key)!;
        var structure = await trello.CurrentBoardAsync(token);
        var board = structure.Board;
        OpmeCardPlan Plan(string status, string? notice = null, TrelloCardLink? link = null) => new(status, board.Name, [], null, [], [], link, notice, View(record));
        if (record.Card?.Link is { } current && await trello.TrackedCardAsync(board.Id, current.Id, token) is { Closed: false }) return Plan("criado", link: current);
        // Cartão novo: os anexos do anterior não valem para ele.
        OpmeFile[] Fresh() => record.Files.Select(f => f with { AttachmentId = null, Attached = null }).ToArray();

        var source = await Source(structure, token);
        var (existing, notices) = input is { Confirmed: true, UseCard: null } ? (null, []) : await Existing(record, board.Id, source, token);
        if (input.UseCard != null)
        {
            if (existing?.Id != input.UseCard) throw new TrelloException(409, "O cartão encontrado mudou. Confira de novo antes de usar.");
            record = record with { Files = Fresh(), Card = new(board.Id, board.Name, null, [], existing), Updated = clock.GetUtcNow() };
            store.Write(record);
            if (record.Payment != null) await Describe(record, existing, token);
            return Plan("criado", link: existing);
        }
        if (!input.Confirmed)
        {
            if (existing != null) return Plan("encontrado", "Já existe um cartão aberto desta nota no Trello.", existing);
            if (record.Card is { Rejected: false }) notices = [.. notices, "Uma criação anterior deste cartão não foi confirmada."];
            if (notices.Length > 0) return Plan("registro", string.Join(" ", notices));
        }

        var (title, description) = (input.Title?.Trim() ?? "", input.Description?.Trim() ?? "");
        if (title.Length == 0 || title.Any(char.IsControl) || description.Length == 0 || (title + description).Contains(record.Key, StringComparison.Ordinal))
            throw new TrelloException(400, "Confira o título e a descrição. A chave da nota não vai para o cartão.");
        var request = new InvoiceCardRequest { Key = record.Key, Sandbox = record.Sandbox, ListId = input.ListId ?? "", TemplateId = input.TemplateId ?? "",
            TaskIds = input.TaskIds ?? [], CheckedIds = [], Title = title, Description = PaymentDetails.Apply(description, record.Payment),
            LabelIds = input.LabelIds, Due = input.Due ?? default };
        var tasks = await InvoiceCardService.ChecklistAsync(trello, structure, request, token);
        token.ThrowIfCancellationRequested();
        var card = new OpmeCard(board.Id, board.Name, "Fiora · " + Guid.NewGuid().ToString("N"), tasks);
        // Grave a intenção antes do pedido: sem resposta, a próxima abertura procura o marcador no quadro.
        record = record with { Files = Fresh(), Card = card, Due = input.Due, Updated = clock.GetUtcNow() };
        store.Write(record);
        try
        {
            var link = await trello.CreateCardAsync(board.Id, request, card.Marker!, token);
            if (link.Id == request.TemplateId) return Plan("registro", "O Trello não confirmou o cartão. Confira o quadro antes de continuar.");
            record = record with { Card = card with { Link = link } };
            store.Write(record);
            return Plan("criado", link: link);
        }
        catch (TrelloException e) when (e.Rejected || e.Status == 429)
        {
            store.Write(record with { Card = card with { Rejected = true } });
            throw;
        }
        catch (TrelloException) { return Plan("registro", "O Trello não confirmou o cartão. Confira o quadro antes de continuar."); }
    }

    private static readonly Regex SignedName = new(@"^(?<base>.+?) - ASSINADA(?: [0-9a-f]{16})?\.pdf$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static bool Same(string a, string b) => a.Normalize().Equals(b.Normalize(), StringComparison.OrdinalIgnoreCase);
    private static string Base(string name) => name[..^4];

    private async Task<TrackingCard> Card(OpmeRecord record, CancellationToken token)
    {
        if (record.Card?.Link is not { } link) throw new TrelloException(409, "Crie o cartão antes de anexar os documentos.");
        return await trello.TrackedCardAsync(record.Card.BoardId, link.Id, token) is { Closed: false } card ? card
            : throw new TrelloException(409, "O cartão deste processo foi arquivado ou excluído no Trello.");
    }

    /// <summary>Anexa a versão mais recente do documento e só então retira do cartão as versões que ela substitui.</summary>
    private async Task<(OpmeFile File, bool Added)> Attach(TrackingCard card, OpmeFile file, string name, byte[] pdf, CancellationToken token)
    {
        var uploads = card.Attachments.Where(a => a.IsUpload).ToArray();
        var same = uploads.FirstOrDefault(a => Same(a.Name, name) && a.Bytes == pdf.LongLength);
        var current = same ?? await trello.AttachAsync(card.Id, name, pdf, "application/pdf", token);
        var stem = Base(file.Name);
        foreach (var old in uploads.Where(a => a.Id != current.Id && (a.Id == file.AttachmentId || Same(a.Name, stem + ".pdf") || Same(a.Name, name) ||
            SignedName.Match(a.Name) is { Success: true } m && Same(m.Groups["base"].Value, stem))))
        {
            // Sem permissão para excluir, o cartão fica com as duas versões. A nova já está lá.
            try { await trello.DeleteAttachmentAsync(card.Id, old.Id, token); }
            catch (TrelloException e) when (e.Rejected) { break; }
        }
        return (file with { AttachmentId = current.Id, Attached = name }, same == null);
    }

    public async Task<OpmeProcess> AttachAsync(string key, string kind, string name, byte[] pdf, CancellationToken token)
    {
        name = FileName(name);
        InvoiceDocuments.ValidateFile(name, pdf, key);
        Require(key);
        using var guard = store.Lock(key);
        var record = store.Read(key)!;
        var index = Array.FindIndex(record.Files, f => f.Kind == kind);
        if (index < 0 || !Same(record.Files[index].Latest, name)) throw new TrelloException(409, "Este documento não é a versão atual do processo. Atualize a tela.");
        var files = record.Files.ToArray();
        (files[index], _) = await Attach(await Card(record, token), files[index], files[index].Latest, pdf, token);
        record = record with { Files = files, Updated = clock.GetUtcNow() };
        store.Write(record);
        return View(record);
    }

    /// <summary>
    /// Busca as versões assinadas, troca os anexos do cartão e marca no checklist o que já está completo. Cada falha vira um
    /// aviso: um documento com problema não impede o outro.
    /// </summary>
    public async Task<OpmeSync> SyncAsync(string owner, string key, CancellationToken token)
    {
        Require(key);
        using var guard = store.Lock(key);
        var record = store.Read(key)!;
        var problems = new List<string>();
        var signed = new List<OpmeSignedFile>();
        var attached = 0;
        TrackingCard? card = null;
        async Task<TrackingCard> Target() => card ??= await Card(record, token);
        foreach (var kind in OpmeKinds.Signed)
        {
            var file = record.Files.FirstOrDefault(f => f.Kind == kind);
            if (file == null) continue;
            var linked = record.Card?.Link != null;
            try
            {
                if (!file.Complete)
                {
                    // A versão já lida só é baixada de novo quando falta colocá-la no cartão.
                    var pending = linked && file.Current != null && !file.OnCard;
                    var version = await autentique.VersionAsync(owner, kind == OpmeKinds.Invoice ? null : kind, key, pending ? 0 : file.Signed, token);
                    if (version != null) file = file with { Signers = version.Signers };
                    if (version?.Pdf is { } pdf)
                    {
                        file = file with { Signed = version.Signed,
                            Current = Base(file.Name) + " - ASSINADA " + Convert.ToHexString(SHA256.HashData(pdf))[..16].ToLowerInvariant() + ".pdf" };
                        Update(file);
                        if (linked)
                        {
                            (file, var added) = await Attach(await Target(), file, file.Latest, pdf, token);
                            if (added) attached++;
                        }
                    }
                    Update(file);
                }
            }
            catch (Exception e) when (e is TrelloException or SigningException) { problems.Add(e.Message); }
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException && !token.IsCancellationRequested)
            { problems.Add("O Autentique não respondeu. Sincronize de novo em alguns minutos."); }
            if (file.Current != null) signed.Add(new(kind, file.Current, Base(file.Name), file.Signed, file.Signers));
        }
        if (record.Card is { Link: not null, Marker: not null, Tasks.Length: > 0 } board)
        {
            var done = record.Files.Where(f => OpmeKinds.Signed.Contains(f.Kind) ? f.Complete : f.OnCard).Select(f => f.Kind)
                .Concat(record.Payment != null ? [OpmeKinds.Slip] : []).ToHashSet();
            var tasks = board.Tasks.Select(t => t with { Complete = t.Complete || OpmeKinds.OfTask(t.Name) is { } kind && done.Contains(kind) }).ToArray();
            if (!tasks.SequenceEqual(board.Tasks))
            {
                try
                {
                    await trello.ApplyChecklistAsync(board.BoardId, board.Link.Id, board.Marker, tasks, token);
                    record = record with { Card = board with { Tasks = tasks } };
                }
                catch (TrelloException) { problems.Add("O checklist do cartão mudou no Trello. Marque os itens por lá."); }
            }
        }
        store.Write(record with { Updated = signed.Count > 0 || attached > 0 ? clock.GetUtcNow() : record.Updated });
        return new(View(record), signed.ToArray(), attached, problems.Distinct().ToArray());

        void Update(OpmeFile file)
        {
            record = record with { Files = record.Files.Select(f => f.Kind == file.Kind ? file : f).ToArray() };
            store.Write(record);
        }
    }

    public OpmeSupplier[] Suppliers() => store.SupplierList();

    public OpmeSupplier SaveSupplier(OpmeSupplierInput input)
    {
        var name = Text(input.Name, "", 120);
        if (!Regex.IsMatch(input.Cnpj ?? "", "^[0-9]{14}$") || name.Length < 2) throw new TrelloException(400, "Confira o CNPJ e o nome do fornecedor.");
        var payment = PaymentDetails.Validate(input.Payment);
        var supplier = new OpmeSupplier(input.Cnpj!, name, payment.Length == 0 ? null : payment);
        store.Save(supplier);
        return supplier;
    }
}
