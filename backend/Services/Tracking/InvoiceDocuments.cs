using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Infrastructure.Json;
using Fiora.Models;
using Fiora.Services.Interfaces;
using Fiora.Services.Opme;

namespace Fiora.Services.Tracking;

// Key nula indica ficha criada pelo cartão que aguarda o XML na pasta.
public sealed record CardFolder([property:Required] string CardId, string? Key,
    [property:Required] string Supplier,[property:Required] string Number,
    [property:Required] TrelloAttachment[] Attachments, [property:Required] bool CanReadSigned);

public sealed record ReplaceResult([property:Required] string[] Removed, [property:Required] string[] Kept);
public sealed record CardPayment([property:Required] string CardId, string? Current,
    [property:Required] PaymentDetailsView Suggested);

public sealed class InvoiceDocuments(IDbContextFactory<AppDbContext> factory, ITrelloService trello,
    SigningStore store, IConfiguration config, InvoiceRegister? register = null)
{
    // "<base>.pdf" sem assinatura e "<base> - ASSINADA <hash>.pdf" assinado, como gravados pela captura.
    private static readonly Regex SignedName = new(@"^(?<base>.+?) - ASSINADA(?: [0-9a-f]{16})?\.pdf$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200));
    private static bool Same(string a, string b) => a.Normalize().Equals(b.Normalize(), StringComparison.OrdinalIgnoreCase);

    public async Task<string> Source(CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var settings = await db.Set<InvoiceSettings>().AsNoTracking().SingleOrDefaultAsync(ct) ?? new();
        return TrelloFlow.Source(settings) ?? config["Tracking:SourceListId"]
            ?? throw new TrelloException(409,"Selecione a lista acompanhada antes de criar cartões.");
    }

    /// <summary>
    /// Cartão aberto desta NF, vinculado no acompanhamento ou identificado na lista pelo número e fornecedor, com o que a pessoa
    /// precisa saber antes de criar outro. <c>Linked</c> é o vínculo registrado, mesmo que o cartão não exista mais.
    /// </summary>
    public async Task<(TrelloCardLink? Card, string? Linked, string[] Notices)> Existing(string key, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var n = await db.Danfes.AsNoTracking().Include(n=>n.Supplier).SingleOrDefaultAsync(n=>n.AccessKey==key,ct);
        if (n == null) return (null,null,[]);
        const string found = "Já existe um cartão cadastrado para esta nota no Trello.";
        var notices = new List<string>();
        if (n.TrelloStage is TrelloFlow.Analysis or TrelloFlow.Paid || n.Paid != null)
            notices.Add("O acompanhamento mostra esta nota como já encaminhada ou paga.");
        var board = await trello.BoardAsync(ct);
        var linked = n.TrelloId;
        if (linked != null)
        {
            if (await trello.TrackedCardAsync(board.Board.Id,linked,ct) is { Closed: false } card)
                return (new(card.Id,card.Url),linked,[found,.. notices]);
            notices.Insert(0,"O cartão registrado para esta nota não está mais aberto no quadro.");
        }
        n.TrelloId = null;
        var match = new InvoiceSync.BoardIndex(await trello.TrackingCardsAsync(board.Board.Id,await Source(ct),ct)).Match(n);
        if (match.Card is { } other) return (new(other.Id,other.Url),linked,[found,.. notices]);
        if (match.Ambiguous) notices.Add("Há mais de um possível cartão desta nota na lista acompanhada.");
        return (null,linked,notices.ToArray());
    }

    public static string? FolderSupplier(TrackingCard card,string number)
    {
        var text = card.Description.Replace("\r","");
        var matches = Regex.Matches(text,@"(?m)^Fornecedor: ([^\n]{1,255})\nNF-e (\d{1,9})\b");
        var title = Regex.Match(card.Title,@"(?:^| - )NF\s+(\d{1,9}) - (.+?) - COTA[ÇC][ÃA]O(?: |$)",RegexOptions.IgnoreCase);
        if (title.Success && title.Groups[1].Value != number) return null;
        if (matches.Count == 0) return title.Success ? title.Groups[2].Value.Trim() : null;
        if (matches.Count != 1 || matches[0].Groups[2].Value != number) return null;
        var supplier = matches[0].Groups[1].Value.Trim();
        return title.Success && InvoiceRules.Normalize(title.Groups[2].Value.Trim()) != InvoiceRules.Normalize(supplier)
            ? null : supplier;
    }

    public async Task<CardFolder[]> Folders(string owner, string? cardId, int? invoiceId, CancellationToken ct)
    {
        var source = await Source(ct);
        var board = await trello.BoardAsync(ct);
        if (board.Board.Closed) throw new TrelloException(409,"Quadro arquivado.");
        await using var db = await factory.CreateDbContextAsync(ct);
        if (invoiceId != null)
        {
            cardId = await db.Danfes.Where(n=>n.Id==invoiceId).Select(n=>n.TrelloId).SingleOrDefaultAsync(ct);
            if (cardId == null) return [];
        }
        if (cardId != null && !Regex.IsMatch(cardId,"^[a-f0-9]{24}$"))
            throw new TrelloException(400,"Cartão inválido.");
        var cards = cardId == null ? await trello.TrackingCardsAsync(board.Board.Id,source,ct)
            : await trello.TrackedCardAsync(board.Board.Id,cardId,ct) is { } one ? [one] : Array.Empty<TrackingCard>();
        // Os cartões do OPME têm pasta, documentos e sincronização próprios.
        var opme = new OpmeStore(store,config).CardIds();
        var available = cards.Where(c=>!c.Closed && c.ListId==source && !opme.Contains(c.Id)).ToDictionary(c=>c.Id);
        if (available.Count == 0) return [];
        var ids = available.Keys.ToArray();
        var notes = await db.Danfes.AsNoTracking().Where(n=>(n.AccessKey!=null || n.Origin==CardAdoption.Origin) &&
                n.TrelloId!=null && ids.Contains(n.TrelloId))
            .Select(n=>new {n.TrelloId,n.DanfeNumber,n.AccessKey,n.SigningId,n.SigningSandbox,n.LocalPdf,n.Supplier.Name}).ToListAsync(ct);
        var result = new List<CardFolder>();
        var sandboxed = config.GetValue("Autentique:Sandbox",true);
        var captured = ids.Except(notes.Where(n=>n.AccessKey!=null).Select(n=>n.TrelloId!)).Any() ? CapturedCards.Keys(store,sandboxed) : [];
        bool Sent(string key) => store.Read<SigningEntry>(SigningStore.Id(key,sandboxed)) is { } entry && entry.Owner == owner && entry.Receipt.Status == "sent";
        string? Supplier(TrackingCard card, string number) => FolderSupplier(card,number) ??
            (CardAdoption.Read(card) is { } data && data.Number == number ? data.Supplier : null);
        foreach (var card in available.Values.Where(c=>captured.ContainsKey(c.Id) && notes.All(n=>n.TrelloId != c.Id)))
        {
            // Nota sem ficha no banco: a chave vem do cartão feito na Captura e só vale para o mesmo número.
            var key = captured[card.Id];
            var number = int.Parse(key[25..34]).ToString();
            if (Supplier(card,number) is { Length: > 0 } name) result.Add(new(card.Id,key,name,number,card.Attachments,Sent(key)));
        }
        foreach (var note in notes)
        {
            var card = available[note.TrelloId!];
            // Cartões sem a descrição do Fiora usam o fornecedor do título, como na criação da ficha.
            var supplier = Supplier(card,note.DanfeNumber);
            if (string.IsNullOrWhiteSpace(supplier)) continue;
            // Uma edição da descrição do cartão não pode redirecionar a leitura para outra pasta.
            if (!CardAdoption.SameSupplier(note.Name, supplier)
                && !string.Equals(note.LocalPdf, supplier+" "+note.DanfeNumber+".pdf",StringComparison.OrdinalIgnoreCase))
                continue;
            if (note.AccessKey == null)
            {
                var key = captured.GetValueOrDefault(card.Id) is { } own && int.Parse(own[25..34]).ToString() == note.DanfeNumber ? own : null;
                result.Add(new(card.Id,key,supplier,note.DanfeNumber,card.Attachments,key != null && Sent(key)));
                continue;
            }
            var signed = false;
            if (note.SigningSandbox is bool sandbox && sandbox == sandboxed)
            {
                var entry = store.Read<SigningEntry>(SigningStore.Id(note.AccessKey!,sandbox));
                signed = entry?.Owner == owner && entry.Receipt.DocumentId == note.SigningId && entry.Receipt.Status == "sent";
            }
            result.Add(new(card.Id,note.AccessKey!,supplier,note.DanfeNumber,card.Attachments,signed));
        }
        return result.ToArray();
    }

    public static string ValidateFile(string name, byte[] data, string key)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 240 || name.StartsWith('.') || name.StartsWith("~")
            || name.Any(c=>char.IsControl(c) || "/\\:*?\"<>|".Contains(c)))
            throw new TrelloException(400,"Nome de documento inválido.");
        var span = data.AsSpan();
        return Path.GetExtension(name).ToLowerInvariant() switch {
            ".pdf" when span.StartsWith("%PDF-"u8) && span.IndexOf("%%EOF"u8)>=0 => "application/pdf",
            ".xml" when InvoiceXml.Read(data).Key == key => "application/xml",
            ".jpg" or ".jpeg" when span.StartsWith(new byte[]{255,216,255}) => "image/jpeg",
            ".png" when span.StartsWith(new byte[]{137,80,78,71,13,10,26,10}) => "image/png",
            ".docx" or ".xlsx" or ".odt" or ".ods" when span.StartsWith("PK\x03\x04"u8) => "application/octet-stream",
            ".doc" or ".xls" when span.StartsWith(new byte[]{208,207,17,224,161,177,26,225}) => "application/octet-stream",
            ".txt" when !span.Contains((byte)0) => "text/plain",
            _ => throw new TrelloException(400,"Confira o formato, o conteúdo e a chave do documento.")
        };
    }

    public async Task<bool> Upload(string owner, string id, string key, string name, byte[] data, CancellationToken ct)
    {
        if (!Regex.IsMatch(id,"^[a-f0-9]{24}$")) throw new TrelloException(400,"Cartão inválido.");
        using var guard = store.Lock("anexos-"+id);
        var folder = (await Folders(owner,id,null,ct)).SingleOrDefault();
        if (folder == null || folder.Key != key)
            throw new TrelloException(409,"O cartão mudou de lista ou não corresponde à NF.");
        var mime = ValidateFile(name,data,key);
        var prior = folder.Attachments.FirstOrDefault(a=>a.IsUpload && a.Name.Normalize().Equals(name.Normalize(),StringComparison.OrdinalIgnoreCase));
        if (prior != null)
        {
            if (prior.Bytes != data.LongLength) throw new TrelloException(409,"Já existe outro arquivo com este nome no cartão.");
            return false;
        }
        await trello.AttachAsync(id,name,data,mime,ct);
        return true;
    }

    /// <summary>
    /// Depois que a versão assinada está no cartão, remove as anteriores do mesmo documento: o original sem assinatura
    /// e versões assinadas mais antigas. Só toca anexos enviados por upload com o número da NF no nome.
    /// </summary>
    public async Task<ReplaceResult> Replace(string owner, string id, string key, string name, CancellationToken ct)
    {
        if (!Regex.IsMatch(id,"^[a-f0-9]{24}$")) throw new TrelloException(400,"Cartão inválido.");
        var match = name.Length <= 240 ? SignedName.Match(name) : Match.Empty;
        if (!match.Success) throw new TrelloException(400,"Informe o nome de um PDF assinado.");
        using var guard = store.Lock("anexos-"+id);
        var folder = (await Folders(owner,id,null,ct)).SingleOrDefault();
        if (folder == null || folder.Key != key)
            throw new TrelloException(409,"O cartão mudou de lista ou não corresponde à NF.");
        var baseName = match.Groups["base"].Value.Trim();
        if (!Regex.IsMatch(baseName, @"(?<!\d)0*" + Regex.Escape(folder.Number) + @"(?!\d)"))
            throw new TrelloException(400,"O documento não pertence a esta NF.");
        var current = folder.Attachments.FirstOrDefault(a => a.IsUpload && Same(a.Name, name) && a.Bytes > 0)
            ?? throw new TrelloException(409,"Anexe a versão assinada antes de substituir as anteriores.");
        var older = folder.Attachments.Where(a => a.IsUpload && a.Id != current.Id && (Same(a.Name, baseName + ".pdf") ||
            SignedName.Match(a.Name) is { Success: true } m && Same(m.Groups["base"].Value.Trim(), baseName))).ToList();
        var removed = new List<string>();
        var kept = new List<string>();
        foreach (var attachment in older)
        {
            if (kept.Count > 0) { kept.Add(attachment.Name); continue; }
            try
            {
                await trello.DeleteAttachmentAsync(id, attachment.Id, ct);
                removed.Add(attachment.Name);
            }
            catch (TrelloException ex) when (ex.Rejected) { kept.Add(attachment.Name); }
        }
        return new(removed.ToArray(), kept.ToArray());
    }

    private async Task<(Danfe Note, TrackingCard Card)> LinkedCard(int invoiceId, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var note = await db.Danfes.AsNoTracking().SingleOrDefaultAsync(n => n.Id == invoiceId, ct)
            ?? throw new TrelloException(404,"Nota não encontrada.");
        if (note.TrelloId == null) throw new TrelloException(409,"Esta nota ainda não tem cartão vinculado.");
        if (note.TrelloStage is TrelloFlow.Analysis or TrelloFlow.Paid || note.Paid != null)
            throw new TrelloException(409,"Nota já encaminhada ou paga. O cartão não é mais alterado pelo Fiora.");
        var board = await trello.BoardAsync(ct);
        var card = await trello.TrackedCardAsync(board.Board.Id, note.TrelloId, ct);
        if (card == null || card.Closed) throw new TrelloException(409,"Cartão vinculado arquivado ou inacessível.");
        return (note, card);
    }

    private static string? CurrentBlock(string description)
    {
        var text = description.Replace("\r","");
        var start = text.IndexOf(PaymentDetails.Start, StringComparison.Ordinal);
        var end = start < 0 ? -1 : text.IndexOf(PaymentDetails.End, start, StringComparison.Ordinal);
        return start >= 0 && end > start ? text[(start + PaymentDetails.Start.Length)..end].Trim() : null;
    }

    /// <summary>Bloco atual do cartão e a sugestão lida nas informações complementares da NF.</summary>
    public async Task<CardPayment> Payment(int invoiceId, CancellationToken ct)
    {
        var (note, card) = await LinkedCard(invoiceId, ct);
        var facts = register?.Facts(note);
        return new(card.Id, CurrentBlock(card.Description), PaymentDetails.Parse(facts?.Text));
    }

    public async Task<CardPayment> SavePayment(int invoiceId, string? block, CancellationToken ct)
    {
        var content = PaymentDetails.Validate(block);
        var (note, card) = await LinkedCard(invoiceId, ct);
        using var guard = store.Lock("anexos-"+card.Id);
        var description = PaymentDetails.Apply(card.Description, content);
        if (description.Length > 16000) throw new TrelloException(422,"A descrição do cartão ficaria longa demais.");
        if (description != card.Description.Replace("\r","")) await trello.UpdateDescriptionAsync(card.Id, description, ct);
        return new(card.Id, content.Length == 0 ? null : content, PaymentDetails.Parse(register?.Facts(note)?.Text));
    }
}
