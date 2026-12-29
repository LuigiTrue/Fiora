using Fiora.Infrastructure.Json;
using Fiora.Models;
using Fiora.Services.Tracking;
using Fiora.Services.Interfaces;

namespace Fiora.Services.Implementatios;

public sealed class InvoiceCardService(ITrelloService trello, SigningStore store, IConfiguration config, InvoiceDocuments? documents = null)
    : IInvoiceCardService
{
    private sealed record Reservation(string DocumentId, string BoardId, string BoardName, string Marker,
        CardTask[] Pending, TrelloCardLink? Card = null, bool Rejected = false);

    private (string Id, SigningReceipt Receipt) Confirmed(string owner, string key, bool sandbox)
    {
        try { PortalDanfeService.ValidateKey(key); }
        catch (CaptureException) { throw new TrelloException(400, "Chave da NF-e inválida."); }
        if (sandbox != config.GetValue("Autentique:Sandbox", true))
            throw new TrelloException(409, "O ambiente do Autentique mudou. Confira o envio da nota.");
        var id = SigningStore.Id(key, sandbox);
        var entry = store.Read<SigningEntry>(id);
        if (entry == null || entry.Owner != owner || entry.Key != key || entry.Receipt.Sandbox != sandbox ||
            entry.Receipt.Status != "sent" || string.IsNullOrWhiteSpace(entry.Receipt.DocumentId))
            throw new TrelloException(409, "Confirme o envio desta nota ao Autentique com a mesma conta do Fiora.");
        return ("card-" + id, entry.Receipt);
    }

    private static InvoiceCardPlan Result(Reservation item) =>
        new(item.Card == null ? "unknown" : item.Pending.Length > 0 ? "partial" : "created", item.BoardName, [], [], item.Card);

    private Reservation? Existing(string id, SigningReceipt receipt)
    {
        var item = store.Read<Reservation>(id);
        if (item == null || item.Rejected) return null;
        if (item.DocumentId != receipt.DocumentId)
            throw new TrelloException(409, "Já existe uma reserva de cartão para outra versão desta nota.");
        return item;
    }

    public async Task<InvoiceCardPlan> PrepareAsync(string owner, SigningLookup lookup, CancellationToken token)
    {
        var (id, receipt) = Confirmed(owner, lookup.Key, lookup.Sandbox);
        using var guard = store.Lock(id);
        var item = Existing(id, receipt);
        var source = documents == null ? null : await documents.Source(token);
        var prior = documents == null || item is { Card:null } ? null : await documents.Prior(lookup.Key,token);
        if (prior != null && item?.Card == null)
            return new("created",(await trello.BoardAsync(token)).Board.Name,[],[],prior);
        if (item?.Card != null) return Result(item);
        var structure = await trello.BoardAsync(token);
        if (item != null)
        {
            if (structure.Board.Id != item.BoardId) throw new TrelloException(409, "Confira o cartão no quadro original.");
            var found = await trello.FindCardAsync(item.BoardId, item.Marker, token);
            if (found != null)
            {
                item = item with { Card = found };
                store.Write(id, item);
            }
            return Result(item);
        }
        if (structure.Board.Closed) throw new TrelloException(409, "O quadro do Trello está arquivado.");
        var templates = await trello.TemplatesAsync(structure.Board.Id, token);
        return new("ready", structure.Board.Name, structure.Lists.Where(l => !l.Closed && (source == null || source == l.Id)).ToArray(), structure.Labels, null,
            templates[0], templates);
    }

    public async Task<InvoiceCardPlan> CompleteAsync(string owner, SigningLookup lookup, CancellationToken token)
    {
        var (id, receipt) = Confirmed(owner, lookup.Key, lookup.Sandbox);
        using var guard = store.Lock(id);
        var item = Existing(id, receipt) ?? throw new TrelloException(409, "Confira primeiro a criação do cartão.");
        if (item.Card == null || item.Pending.Length == 0) return Result(item);
        if ((await trello.CurrentBoardAsync(token)).Board.Id != item.BoardId)
            throw new TrelloException(409, "Confira o cartão no quadro original.");
        return await Finish(id, item, token);
    }

    private async Task<InvoiceCardPlan> Finish(string id, Reservation item, CancellationToken token)
    {
        try
        {
            await trello.ApplyChecklistAsync(item.BoardId, item.Card!.Id, item.Marker, item.Pending, token);
            item = item with { Pending = [] };
            store.Write(id, item);
        }
        catch (TrelloException) { /* O cartão já existe. Somente o checklist poderá ser retomado. */ }
        return Result(item);
    }

    /// <summary>Confere lista, etiquetas, modelo e vencimento no quadro atual e devolve o checklist do modelo com os itens escolhidos.</summary>
    internal static async Task<CardTask[]> ChecklistAsync(ITrelloService trello, TrelloStructure structure, InvoiceCardRequest input, CancellationToken token)
    {
        var labels = input.LabelIds ?? [];
        if (structure.Board.Closed || !structure.Lists.Any(l => l.Id == input.ListId && !l.Closed) ||
            labels.Length != labels.Distinct().Count() || labels.Any(label => !structure.Labels.Any(l => l.Id == label)))
            throw new TrelloException(400, "Escolha uma lista ativa e etiquetas disponíveis no quadro configurado.");
        var template = await trello.TemplateAsync(structure.Board.Id, input.TemplateId, token);
        if (!input.TaskIds.SequenceEqual(template.Tasks.Select(t => t.Id)) ||
            input.CheckedIds.Except(input.TaskIds).Any())
            throw new TrelloException(400, "O modelo mudou. Confira o checklist novamente.");
        if (input.Due == default) throw new TrelloException(400, "Informe o vencimento do boleto.");
        return template.Tasks.Select(t => t with { Complete = input.CheckedIds.Contains(t.Id) }).ToArray();
    }

    public async Task<InvoiceCardPlan> CreateAsync(string owner, InvoiceCardRequest input, CancellationToken token)
    {
        var (id, receipt) = Confirmed(owner, input.Key, input.Sandbox);
        using var guard = store.Lock(id);
        if (Existing(id, receipt) is { } existing) return Result(existing);
        if (documents != null)
        {
            if (input.ListId != await documents.Source(token))
                throw new TrelloException(409,"Confira a lista acompanhada.");
            if (await documents.Prior(input.Key,token) is { } prior)
                return new("created",(await trello.BoardAsync(token)).Board.Name,[],[],prior);
        }

        if (!string.IsNullOrEmpty(input.Quotation) && !System.Text.RegularExpressions.Regex.IsMatch(input.Quotation,@"^[0-9]{7}$"))
            throw new TrelloException(400,"Informe a cotação com sete dígitos.");
        var text = input.Title + "\n" + input.Description;
        if (input.Title.Any(char.IsControl) || text.Contains(input.Key, StringComparison.Ordinal) ||
            receipt.Signers.Any(s => !string.IsNullOrEmpty(s.Link) && text.Contains(s.Link, StringComparison.OrdinalIgnoreCase)))
            throw new TrelloException(400, "Confira o título e remova a chave da nota e os links individuais de assinatura.");
        var structure = await trello.CurrentBoardAsync(token);
        var tasks = await ChecklistAsync(trello, structure, input, token);
        token.ThrowIfCancellationRequested();
        var reservation = new Reservation(receipt.DocumentId!, structure.Board.Id, structure.Board.Name,
            "Fiora · " + Guid.NewGuid().ToString("N"), tasks);
        // Uma interrupção após o envio jamais libera outra criação sem conferência.
        store.Write(id, reservation);
        try
        {
            var card = await trello.CreateCardAsync(structure.Board.Id, input, reservation.Marker, token);
            if (card.Id == input.TemplateId) return Result(reservation);
            reservation = reservation with { Card = card };
            store.Write(id, reservation);
        }
        catch (TrelloException e) when (e.Rejected || e.Status == 429)
        {
            store.Write(id, reservation with { Rejected = true });
            throw;
        }
        catch (TrelloException) { return Result(reservation); }
        return await Finish(id, reservation, token);
    }
}
