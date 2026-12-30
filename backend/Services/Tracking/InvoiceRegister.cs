using System.ComponentModel.DataAnnotations;
using Fiora.Services.Interfaces;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Infrastructure.Json;
using Fiora.Models;
using Fiora.Services.Implementatios;

namespace Fiora.Services.Tracking;

public sealed record ReviewInvoice(int Revision, string Action, string? Value, string? Note, DateOnly? Date, int? PartId, decimal? Amount);
public sealed record Registration([property: Required] int Id,
    [property: Required] bool Existing);
public sealed record IssueView([property: Required] string Kind,
    [property: Required] string Description,
    [property: Required] string State,
    [property: Required] string Evidence,
    [property: Required] string Source,
    [property: Required] DateTimeOffset Identified, DateTimeOffset? Resolved, string? Resolver, string? Notes,
    [property: Required] string Label);
public sealed record PartView([property: Required] int Id, DateOnly? Due, decimal? Amount, DateOnly? Paid,
    [property: Required] string Source);
public sealed record EventView([property: Required] string Kind,
    [property: Required] string Detail,
    [property: Required] string Author,
    [property: Required] string Source,
    [property: Required] DateOnly Day,
    [property: Required] DateTimeOffset Created);
public sealed record InvoiceDetail([property: Required] int Id,
    [property: Required] int Revision, string? Key,
    [property: Required] string Number, string? Series,
    [property: Required] string Supplier, string? Cnpj,
    DateOnly? Issued, DateTime? Entry,
    decimal? Total, string? Origin, string? Situation, string? Pdf, string? Mode, string? Contract,
    string? Quote, string? QuoteState, FiscalFacts? Facts, string? CardId, string? CardUrl, string? List, string? Stage,
    [property: Required] string[] Attachments, string? SigningId, bool? Sandbox, string? DocumentUrl, string? Operation, DateOnly? Paid, DateTimeOffset? Synced,
    string? Error,
    [property: Required] PartView[] Parts,
    [property: Required] IssueView[] Issues,
    [property: Required] EventView[] Events,
    Fiora.Services.Drive.QuotationLinkView? Drive = null);

public sealed class InvoiceRegister(IDbContextFactory<AppDbContext> factory, IDataProtectionProvider provider,
    SigningStore store, IConfiguration config, TrackingClock clock, InvoiceRules rules)
{
    private readonly IDataProtector protector = provider.CreateProtector("Fiora.Invoices.Facts.v1");
    private sealed record CardRecord(string? DocumentId, TrelloCardLink? Card, string BoardId, bool Rejected = false, string? Replaces = null);

    // Recupera cartões anteriores à central apenas quando o recibo protegido confirma quadro, NF e documento.
    public async Task RecoverCards(string boardId, TrackingCard[] cards, CancellationToken ct)
    {
        if (cards.Length == 0) return;
        var sandbox = config.GetValue("Autentique:Sandbox",true);
        var wanted = cards.ToDictionary(c => c.Id);
        await using var db = await factory.CreateDbContextAsync(ct);
        var ids = wanted.Keys.ToArray();
        foreach (var linked in await db.Danfes.Where(n => n.TrelloId != null && ids.Contains(n.TrelloId))
            .Select(n => n.TrelloId!).ToListAsync(ct)) wanted.Remove(linked);
        if (wanted.Count == 0) return;
        try
        {
            foreach (var file in store.CardReservations(sandbox))
            {
                ct.ThrowIfCancellationRequested();
                var reservation = store.Read<CardRecord>(file);
                if (reservation?.Card == null || reservation.BoardId != boardId ||
                    !wanted.TryGetValue(reservation.Card.Id, out var card)) continue;
                var entry = store.Read<SigningEntry>(file[5..]);
                if (entry?.Receipt.Status != "sent" || entry.Receipt.Sandbox != sandbox ||
                    reservation.DocumentId != entry.Receipt.DocumentId ||
                    file != "card-" + SigningStore.Id(entry.Key,sandbox)) continue;
                var key = entry.Key;
                PortalDanfeService.ValidateKey(key);
                var data = Regex.Match(card.Description.Replace("\r",""),
                    @"(?m)^Fornecedor: ([^\n]{1,255})\nNF-e (\d{1,9}) · Série (\d{1,3})\nEmissão: (\d{2}/\d{2}/\d{4})\nTotal: R\$\s*([0-9.]+,\d{2})$");
                var br = System.Globalization.CultureInfo.GetCultureInfo("pt-BR");
                if (!data.Success || int.Parse(data.Groups[2].Value) != int.Parse(key[25..34]) ||
                    int.Parse(data.Groups[3].Value) != int.Parse(key[22..25]) ||
                    !DateOnly.TryParseExact(data.Groups[4].Value,"dd/MM/yyyy",br,System.Globalization.DateTimeStyles.None,out var issued) ||
                    !decimal.TryParse(data.Groups[5].Value,System.Globalization.NumberStyles.Number,br,out var total)) continue;
                var number = int.Parse(key[25..34]).ToString();
                var series = int.Parse(key[22..25]).ToString();
                if (await db.Danfes.AnyAsync(n => n.AccessKey == key ||
                    n.Supplier.Cnpj == key.Substring(6,14) && n.DanfeNumber == number && (n.Series == null || n.Series == series),ct)) continue;
                await Import(new(key,number,series,data.Groups[1].Value.Trim(),key[6..20],issued,total,
                    null,null,[]),"Fiora","Trello",ct);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException or JsonException or SigningException)
        { throw new TrelloException(502,"Não foi possível recuperar os vínculos locais dos cartões."); }
    }
    public static IQueryable<Danfe> Full(AppDbContext db) => db.Danfes.AsSplitQuery().Include(n => n.Supplier)
        .Include(n => n.Quotation).Include(n => n.Parts).Include(n => n.Issues).Include(n => n.Events);
    public FiscalFacts? Facts(Danfe invoice) => invoice.ProtectedFacts == null ? null :
        JsonSerializer.Deserialize<FiscalFacts>(protector.Unprotect(invoice.ProtectedFacts));

    public async Task<InvoiceDetail> Detail(int id, CancellationToken ct, string? owner = null, bool includeHistory = true)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var query = includeHistory ? Full(db) : db.Danfes.AsSplitQuery().Include(n=>n.Supplier)
            .Include(n=>n.Quotation).Include(n=>n.Parts).Include(n=>n.Issues.Where(i=>i.State!=InvoiceRules.Closed));
        var n = await query.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw Missing();
        string? documentUrl = null;
        if (n.SigningId != null && n.SigningSandbox is bool sandbox && n.AccessKey != null && owner != null)
        {
            try
            {
                var receipt = store.Read<SigningEntry>(SigningStore.Id(n.AccessKey,sandbox));
                if (receipt?.Owner == owner && receipt.Receipt.DocumentId == n.SigningId)
                    documentUrl = receipt.Receipt.DocumentUrl;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException or JsonException or SigningException)
            { /* O registro fiscal independe da disponibilidade do recibo. */ }
        }
        var drive = n.QuotationId == null || n.Quotation == null ? null
            : await db.Set<QuotationDriveLink>().AsNoTracking().SingleOrDefaultAsync(l => l.QuotationId == n.QuotationId, ct);
        return new(n.Id, n.Revision, n.AccessKey, n.DanfeNumber, n.Series, n.Supplier.Name, n.Supplier.Cnpj,
            n.Issued, n.ReceivedAt, CardAdoption.UnknownTotal(n.Origin,n.AccessKey,n.Value) ? null : n.Value, n.Origin, n.FiscalState, n.LocalPdf, n.PaymentMode, n.Contract,
            n.Quotation?.QuotationNumber, n.QuoteState, Facts(n), n.TrelloId, n.TrelloUrl, n.TrelloList, n.TrelloStage,
            n.Attachments == null ? [] : JsonSerializer.Deserialize<string[]>(n.Attachments) ?? [], n.SigningId, n.SigningSandbox, documentUrl,
            n.Operation, n.Paid, n.SyncedAt, n.SyncError,
            n.Parts.OrderBy(p => p.Due).Select(p => new PartView(p.Id,p.Due,p.Amount,p.Paid,p.Source)).ToArray(),
            n.Issues.Select(i => new IssueView(i.Kind,i.Description,i.State,i.Evidence,i.Source,i.Identified,i.Resolved,i.Resolver,i.Notes,
                InvoiceRules.Label(i.Kind,i.Description,i.State,i.Evidence))).ToArray(),
            n.Events.OrderByDescending(e => e.Created).ThenByDescending(e => e.Id)
                .Select(e => new EventView(e.Kind,e.Detail,e.Author,e.Source,e.Day,e.Created)).ToArray(),
            drive == null ? null : Fiora.Services.Drive.QuotationLocator.View(n.Quotation!.QuotationNumber, drive));
    }

    private static TrackingException Missing() => new("Nota não encontrada.", 404);
    private static async Task<Quotation> FindQuote(AppDbContext db, string code, CancellationToken ct) =>
        await db.Quotations.FirstOrDefaultAsync(q => q.QuotationNumber == code, ct) ?? new() { QuotationNumber = code };

    /// <param name="cardId">Quando informado, o XML só pode completar a ficha criada por esse cartão.</param>
    public async Task<Registration> Import(InvoiceInput input, string actor, string source, CancellationToken ct, string? cardId = null)
    {
        for (int attempt = 0; ; attempt++)
        {
            try { return await ImportOnce(input, actor, source, ct, cardId); }
            catch (DbUpdateException e) when (attempt < 2 && e.InnerException is PostgresException { SqlState: "23505" }) { }
        }
    }

    private async Task<Registration> ImportOnce(InvoiceInput x, string actor, string source, CancellationToken ct, string? cardId)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        // Serializa também a verificação alternativa quando não há chave no XML.
        await using var tx = db.Database.IsNpgsql() ? await db.Database.BeginTransactionAsync(ct) : null;
        if (tx != null)
        {
            var identity = $"{x.Cnpj}/{x.Series}/{x.Number}";
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({identity}, 0))",ct);
        }
        var existing = x.Key == null ? null : await Full(db).SingleOrDefaultAsync(d => d.AccessKey == x.Key,ct);
        if (cardId != null && existing != null && existing.TrelloId != cardId)
            throw new TrackingException("A chave deste XML já pertence a outra ficha. Confira a pasta e o cartão.",409);
        Danfe n;
        if (existing != null)
        {
            if (existing.Value != x.Total || existing.Issued != null && existing.Issued != x.Issued ||
                existing.Supplier.Cnpj != x.Cnpj || existing.Series != x.Series || existing.DanfeNumber != x.Number)
                throw new TrackingException("A chave já consta em uma ficha com dados divergentes. Confira os dados originais.",409);
            if (existing.ProtectedFacts != null || x.Facts == null) return new(existing.Id,true);

            // Uma chave conferida manualmente permite completar o cadastro sem perder correções.
            n = existing;
            n.Revision++;
            n.Issued ??= x.Issued;
            n.PaymentMode ??= x.Facts.Mode;
            n.FiscalState ??= x.Situation;
            clock.Log(n,"Importação","Ficha complementada pelo XML. Dados manuais preservados.",actor,source);
        }
        else if ((cardId != null ? await ForCard(db, x, cardId, ct) : await Adopted(db, x, ct)) is { } adopted)
        {
            // A ficha criada pelo cartão recebe os dados fiscais e mantém o vínculo, as pendências e o histórico.
            n = existing = adopted;
            if (n.Value != 0 && n.Value != x.Total || n.Series != null && n.Series != x.Series ||
                n.Issued != null && n.Issued != x.Issued)
                throw new TrackingException("A ficha criada pelo cartão do Trello tem dados divergentes. Confira o cartão e a nota.",409);
            if (n.Supplier.Cnpj != x.Cnpj)
                n.Supplier = await db.Suppliers.SingleOrDefaultAsync(s => s.Cnpj == x.Cnpj, ct) ?? new() { Name = x.Supplier, Cnpj = x.Cnpj };
            n.Revision++;
            n.AccessKey = x.Key;
            n.Series = x.Series;
            n.Issued = x.Issued;
            n.Value = x.Total;
            n.FiscalState ??= x.Situation;
            n.PaymentMode ??= x.Facts?.Mode;
            n.Origin = source;
            clock.Log(n,"Importação","Ficha criada pelo cartão do Trello completada pelos dados da nota.",actor,source);
        }
        else
        {
            var supplier = await db.Suppliers.SingleOrDefaultAsync(s => s.Cnpj == x.Cnpj, ct);
            if (supplier != null && await db.Danfes.AnyAsync(d => d.SupplierId == supplier.Id && d.DanfeNumber == x.Number &&
                (d.Series == null || d.Series == x.Series) && (d.AccessKey == null || x.Key == null), ct))
                throw new TrackingException("Possível duplicidade. Confira a chave na ficha existente antes de importar.",409);

            n = new Danfe { Supplier = supplier ?? new() { Name = x.Supplier, Cnpj = x.Cnpj }, AccessKey = x.Key,
                DanfeNumber = x.Number, Series = x.Series, Issued = x.Issued, Value = x.Total, FiscalState = x.Situation,
                Origin = source, PaymentMode = x.Facts?.Mode, Revision = 1 };
            clock.Log(n, "Cadastro", "Nota registrada", actor, source);
        }
        if (x.Facts is { } facts)
        {
            n.ProtectedFacts = protector.Protect(JsonSerializer.Serialize(facts));
            if (x.Parts.Length > 0 && n.Parts.Count == 1 && n.Parts[0].Source == "Vencimento do cartão")
            {
                clock.Log(n,"Parcela",$"Vencimento do cartão {n.Parts[0].Due:dd/MM/yyyy} substituído pelas parcelas do XML.",actor,source);
                n.Parts.Clear();
            }
            if (n.Quotation == null && !facts.Ambiguous && facts.Quotes.Length == 1)
                n.Quotation = await FindQuote(db, facts.Quotes[0], ct);
            n.Contract = facts.Contracts.Length == 1 ? facts.Contracts[0] : null;
        }
        if (n.Parts.Count == 0 && n.PaymentDueAt == null)
        {
            foreach (var part in x.Parts)
                n.Parts.Add(new() { Due = part.Due, Amount = part.Amount, Paid = n.Paid, Source = source });
        }
        else if (x.Parts.Length != 0)
        {
            clock.Log(n,"Parcelas do XML",string.Join(" · ",x.Parts.Select(p => $"{p.Due:dd/MM/yyyy} {p.Amount}")),actor,source);
        }
        ReadLinks(n);
        rules.Evaluate(n, x.Facts);
        if (existing == null) db.Danfes.Add(n);
        await db.SaveChangesAsync(ct);
        if (tx != null) await tx.CommitAsync(ct);
        return new(n.Id, existing != null);
    }

    private static async Task<Danfe> ForCard(AppDbContext db, InvoiceInput x, string cardId, CancellationToken ct)
    {
        var n = await Full(db).SingleOrDefaultAsync(d => d.TrelloId == cardId, ct);
        if (n == null || n.Origin != CardAdoption.Origin || n.AccessKey != null || n.DanfeNumber != x.Number ||
            n.Supplier.Cnpj != null && n.Supplier.Cnpj != x.Cnpj)
            throw new TrackingException("O XML não corresponde à nota do cartão. Confira a pasta.",409);
        return n;
    }

    private static async Task<Danfe?> Adopted(AppDbContext db, InvoiceInput x, CancellationToken ct)
    {
        var candidates = (await Full(db).Where(d => d.Origin == CardAdoption.Origin && d.AccessKey == null &&
                d.DanfeNumber == x.Number && (d.Supplier.Cnpj == null || d.Supplier.Cnpj == x.Cnpj)).ToListAsync(ct))
            .Where(d => d.Supplier.Cnpj == x.Cnpj || CardAdoption.SameSupplier(d.Supplier.Name, x.Supplier)).ToArray();
        if (candidates.Length > 1)
            throw new TrackingException("Mais de uma ficha criada por cartão do Trello corresponde à nota. Confira os cartões.",409);
        return candidates.SingleOrDefault();
    }

    // Usa apenas o ID do recibo. Links individuais e endereços dos signatários ficam no cofre original.
    public bool ReadLinks(Danfe n)
    {
        if (n.AccessKey == null) return false;
        var sandbox = config.GetValue("Autentique:Sandbox", true);
        var id = SigningStore.Id(n.AccessKey, sandbox);
        try
        {
            var entry = store.Read<SigningEntry>(id);
            var previous = (n.SigningId, n.TrelloId);
            if (entry?.Receipt.Status == "sent" && entry.Key == n.AccessKey && entry.Receipt.Sandbox == sandbox)
            {
                n.SigningId = entry.Receipt.DocumentId;
                n.SigningSandbox = sandbox;
            }
            // O cartão pode ter nascido antes do envio à assinatura; de outra versão do documento, não serve.
            if (store.Read<CardRecord>("card-" + id) is { Rejected: false, Card: { } card } reservation && card.Id != n.TrelloId &&
                (reservation.DocumentId == null || reservation.DocumentId == n.SigningId) &&
                (n.TrelloId == null || reservation.Replaces == n.TrelloId))
            {
                if (n.TrelloId != null)
                {
                    clock.Log(n, "Vínculo refeito", $"Cartão {n.TrelloId} substituído pelo cartão {card.Id}, criado ou escolhido na Captura.", "Fiora", "Captura");
                    // Etapa, anexos e boleto eram do cartão anterior. A próxima leitura da lista preenche os do novo.
                    n.TrelloStage = n.TrelloList = n.Attachments = null;
                    n.HasSlip = null;
                    n.SyncedAt = n.AttemptedAt = null;
                }
                n.TrelloId = card.Id;
                n.TrelloUrl = card.Url;
            }
            if (previous == (n.SigningId, n.TrelloId)) return false;
            clock.Log(n, "Vínculos", $"Envio {n.SigningId} · cartão {n.TrelloId ?? "pendente"}", "Fiora", "Recibos locais");
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException or JsonException or SigningException)
        { return false; }
    }

    public async Task Refresh(string key, string? pdf, CancellationToken ct, DateOnly? due = null, string? quotation = null)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var n = await Full(db).FirstOrDefaultAsync(n => n.AccessKey == key, ct);
        if (n == null) return;
        var changed = ReadLinks(n);
        if (pdf is { Length: > 0 and < 256 } && pdf.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)
            && !pdf.Any(c => char.IsControl(c) || c is '/' or '\\') && pdf != n.LocalPdf)
        {
            n.LocalPdf = pdf;
            changed = true;
        }
        if (n.TrelloId != null && due != null)
        {
            if (n.Parts.Count == 0 && n.PaymentDueAt == null && n.Paid == null)
            {
                n.Parts.Add(new() { Due = due, Source = "Vencimento do cartão" });
                changed = true;
            }
            if (n.Quotation?.QuotationNumber != quotation && quotation != null && Regex.IsMatch(quotation, "^[0-9]{7}$"))
            {
                n.Quotation = await FindQuote(db, quotation, ct);
                changed = true;
                clock.Log(n,"Cotação",quotation,"Fiora","Prévia do cartão");
            }
        }
        if (!changed) return;
        rules.Evaluate(n, Facts(n));
        n.Revision++;
        await db.SaveChangesAsync(ct);
    }

    public static void Movement(Danfe n, string kind, DateOnly day)
    {
        if (kind != "Encaminhamento") return;
        if (n.FirstForward == null || day < n.FirstForward) n.FirstForward = day;
        if (n.LastForward == null || day > n.LastForward) n.LastForward = day;
    }

    public async Task Review(int id, ReviewInvoice input, string actor, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var n = await Full(db).SingleOrDefaultAsync(n => n.Id == id, ct) ?? throw Missing();
        if (n.Revision != input.Revision) throw new TrackingException("A nota mudou. Reabra a ficha antes de salvar.",409);
        var action = input.Action;
        var value = input.Value?.Trim() ?? "";
        var note = input.Note?.Trim();
        if (string.IsNullOrWhiteSpace(note) || note.Length > 600 || value.Length > 120)
            throw new TrackingException("Informe uma justificativa ou referência de até 600 caracteres.");
        var day = input.Date ?? clock.Today;
        var detail = value;
        var invalid = new TrackingException("Confira a operação, a data e os dados informados.");
        if (action != "Parcela" && day > clock.Today) throw invalid;
        switch (action)
        {
            case "Resolver": case "Carta de correção": case "Reabrir":
                var issue = n.Issues.SingleOrDefault(i => i.Kind == value) ?? throw invalid;
                var close = action != "Reabrir";
                if (close == (issue.State == InvoiceRules.Closed)) throw invalid;
                issue.State = close ? InvoiceRules.Closed : InvoiceRules.Possible;
                issue.Reviewed = close;
                issue.Notes = note;
                issue.Resolved = close ? clock.Now : null;
                issue.Resolver = close ? actor : null;
                if (!close) issue.Identified = clock.Now;
                detail = issue.Kind + " · " + issue.Description + " · " + issue.Evidence;
                break;
            case "Cotação" when Regex.IsMatch(value, @"^[0-9]{7}$"):
                detail = $"{n.Quotation?.QuotationNumber} → {value}";
                n.Quotation = await FindQuote(db, value, ct);
                break;
            case "Documento" when value is "Localizada" or "Não localizada" or "Aguardando conferência" or "Não verificada":
                detail = $"{n.QuoteState} → {value}";
                n.QuoteState = value;
                if (n.Issues.SingleOrDefault(i => i.Kind == "Cotação") is { } document)
                    document.Reviewed = false;
                break;
            case "Modalidade" when value is "Pix" or "Boleto" or "Transferência":
                detail = $"{n.PaymentMode} → {value}";
                if (n.PaymentMode != value)
                    foreach (var flag in n.Issues.Where(i => i.Kind is "Boleto" or "Pagamento"))
                        flag.Reviewed = false;
                n.PaymentMode = value;
                break;
            case "Entrada" when input.Date != null:
                detail = $"{n.ReceivedAt:dd/MM/yyyy} → {day:dd/MM/yyyy}";
                n.ReceivedAt = day.ToDateTime(TimeOnly.MinValue);
                break;
            case "Parcela" when input.Date != null && n.Paid == null && input.Amount is null or (>= 0 and < 10000000000000000m):
                var part = input.PartId == null ? new InvoicePart() : n.Parts.SingleOrDefault(p => p.Id == input.PartId && p.Paid == null) ?? throw invalid;
                detail = $"{part.Due:dd/MM/yyyy} {part.Amount} ({part.Source}) → {day:dd/MM/yyyy} {input.Amount}";
                part.Due = day;
                part.Amount = input.Amount ?? part.Amount;
                part.Source = "Manual";
                if (input.PartId == null) n.Parts.Add(part);
                break;
            case "Pagamento": case "Pagamento de parcela": case "Encaminhamento": case "Devolução":
                throw new TrackingException("O fluxo de pagamento é atualizado exclusivamente pelo Trello.");
            case "Cartão" when Regex.IsMatch(value, "^[a-fA-F0-9]{24}$"):
                // Cartão excluído ou levado para outro quadro: a troca fica liberada para não prender a nota no erro.
                if (n.TrelloStage is TrelloFlow.Analysis or TrelloFlow.Paid or TrelloFlow.Returned or TrelloFlow.InList
                    && n.SyncError != TrelloFlow.CardNotFound)
                    throw new TrackingException("Esta nota já está vinculada à lista acompanhada.");
                detail = $"{n.TrelloId} → {value}";
                n.TrelloId = value.ToLowerInvariant();
                n.TrelloUrl = n.Attachments = n.TrelloList = n.TrelloStage = null;
                n.HasSlip = null;
                n.SyncedAt = n.AttemptedAt = null;
                break;
            case "Chave" when n.AccessKey == null:
                try { PortalDanfeService.ValidateKey(value); } catch (CaptureException) { throw invalid; }
                if (n.Supplier.Cnpj != null && value[6..20] != n.Supplier.Cnpj || int.Parse(value[25..34]).ToString() != n.DanfeNumber ||
                    n.Series != null && int.Parse(value[22..25]).ToString() != n.Series) throw invalid;
                // Fichas criadas pelo cartão só conhecem o nome do fornecedor. A chave traz o CNPJ.
                if (n.Supplier.Cnpj == null)
                    n.Supplier = await db.Suppliers.SingleOrDefaultAsync(s => s.Cnpj == value.Substring(6,14), ct)
                        ?? new() { Name = n.Supplier.Name, Cnpj = value[6..20] };
                n.AccessKey = value;
                n.Series = int.Parse(value[22..25]).ToString();
                detail = "Chave conferida";
                ReadLinks(n);
                break;
            default: throw invalid;
        }
        clock.Log(n, action, detail + " · " + note, actor, day: day);
        if (action is "Resolver" or "Carta de correção" or "Reabrir")
            clock.Log(n, action == "Reabrir" ? "Abertura" : "Resolução", value, actor);
        n.Revision++;
        rules.Evaluate(n, Facts(n));
        await db.SaveChangesAsync(ct);
    }
}
