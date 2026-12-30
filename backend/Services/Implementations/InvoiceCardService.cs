using Fiora.Infrastructure.Json;
using Fiora.Models;
using Fiora.Services.Tracking;
using Fiora.Services.Interfaces;

namespace Fiora.Services.Implementatios;

public sealed class InvoiceCardService(ITrelloService trello, SigningStore store, IConfiguration config, InvoiceDocuments? documents = null)
    : IInvoiceCardService
{
    /// <summary>Cartão criado ou escolhido na Captura. <c>Replaces</c> é o cartão que a nota tinha antes.</summary>
    private sealed record Reservation(string? DocumentId, string BoardId, string BoardName, string Marker,
        CardTask[] Pending, TrelloCardLink? Card = null, bool Rejected = false, string? Replaces = null, string? Key = null);

    // O cartão não depende do envio ao Autentique nem da conta que enviou: a etapa da assinatura pode vir depois.
    private (string Id, SigningReceipt? Receipt) Open(string key, bool sandbox)
    {
        try { PortalDanfeService.ValidateKey(key); }
        catch (CaptureException) { throw new TrelloException(400, "Chave da NF-e inválida."); }
        if (sandbox != config.GetValue("Autentique:Sandbox", true))
            throw new TrelloException(409, "O ambiente do Autentique mudou. Reabra a nota.");
        var id = SigningStore.Id(key, sandbox);
        var receipt = store.Read<SigningEntry>(id) is { } entry && entry.Key == key && entry.Receipt.Sandbox == sandbox &&
            entry.Receipt is { Status: "sent", DocumentId.Length: > 0 } sent ? sent : null;
        return ("card-" + id, receipt);
    }

    private static InvoiceCardPlan Result(Reservation item) =>
        new(item.Card == null ? "unknown" : item.Pending.Length > 0 ? "partial" : "created", item.BoardName, [], [], item.Card);

    private Reservation? Reserved(string id) => store.Read<Reservation>(id) is { Rejected: false } item ? item : null;

    /// <summary>Cartão aberto que já é desta NF, criado aqui, vinculado no acompanhamento ou feito à mão na lista.</summary>
    private async Task<(TrelloCardLink? Card, string? Linked, string[] Notices)> Existing(string key, Reservation? item, string boardId, CancellationToken token)
    {
        var notices = new List<string>();
        if (item?.Card is { } own && item.BoardId == boardId)
        {
            if (await trello.TrackedCardAsync(boardId, own.Id, token) is { Closed: false } card)
                return (new(card.Id, card.Url), own.Id, ["Já existe um cartão cadastrado para esta nota no Trello."]);
            notices.Add("O cartão criado pela Captura foi arquivado ou excluído no Trello.");
        }
        else if (item is { Card: null }) notices.Add("Uma criação anterior não foi confirmada pelo Trello e o cartão não está no quadro.");
        if (documents == null) return (null, item?.Card?.Id, notices.ToArray());
        var (found, linked, others) = await documents.Existing(key, token);
        return (found, linked ?? item?.Card?.Id, found != null ? others : [.. notices, .. others]);
    }

    public async Task<InvoiceCardPlan> PrepareAsync(SigningLookup lookup, CancellationToken token)
    {
        var (id, _) = Open(lookup.Key, lookup.Sandbox);
        using var guard = store.Lock(id);
        var item = Reserved(id);
        var source = documents == null ? null : await documents.Source(token);
        var structure = await trello.BoardAsync(token);
        if (structure.Board.Closed) throw new TrelloException(409, "O quadro do Trello está arquivado.");
        if (item is { Card: null } && item.BoardId == structure.Board.Id && await trello.FindCardAsync(item.BoardId, item.Marker, token) is { } found)
        {
            // A criação sem resposta chegou ao quadro: é o próprio cartão desta etapa, não um registro anterior.
            item = item with { Card = found };
            store.Write(id, item);
            return Result(item);
        }
        if (item is { Card: not null, Pending.Length: > 0 }) return Result(item);
        var (card, _, notices) = await Existing(lookup.Key, item, structure.Board.Id, token);
        var templates = await trello.TemplatesAsync(structure.Board.Id, token);
        return new(card != null ? "existing" : notices.Length > 0 ? "registered" : "ready", structure.Board.Name,
            structure.Lists.Where(l => !l.Closed && (source == null || source == l.Id)).ToArray(), structure.Labels, card,
            templates[0], templates, notices.Length > 0 ? string.Join(" ", notices) : null);
    }

    public async Task<InvoiceCardPlan> UseAsync(InvoiceCardUse input, CancellationToken token)
    {
        var (id, receipt) = Open(input.Key, input.Sandbox);
        using var guard = store.Lock(id);
        var item = Reserved(id);
        var board = (await trello.CurrentBoardAsync(token)).Board;
        var (card, linked, _) = await Existing(input.Key, item, board.Id, token);
        if (card?.Id != input.CardId) throw new TrelloException(409, "O cartão encontrado mudou. Confira de novo antes de usar.");
        if (item?.Card?.Id != card.Id)
        {
            item = new(receipt?.DocumentId, board.Id, board.Name, "", [], card, Replaces: linked == card.Id ? null : linked, Key: input.Key);
            store.Write(id, item);
        }
        return Result(item);
    }

    public async Task<InvoiceCardPlan> CompleteAsync(SigningLookup lookup, CancellationToken token)
    {
        var (id, _) = Open(lookup.Key, lookup.Sandbox);
        using var guard = store.Lock(id);
        var item = Reserved(id) ?? throw new TrelloException(409, "Confira primeiro a criação do cartão.");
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

    public async Task<InvoiceCardPlan> CreateAsync(InvoiceCardRequest input, CancellationToken token)
    {
        var (id, receipt) = Open(input.Key, input.Sandbox);
        using var guard = store.Lock(id);
        var item = Reserved(id);
        if (documents != null && input.ListId != await documents.Source(token)) throw new TrelloException(409,"Confira a lista acompanhada.");
        var current = (await trello.BoardAsync(token)).Board;
        var (known, linked, notices) = await Existing(input.Key, item, current.Id, token);
        if (!input.Confirmed)
        {
            // Sem a confirmação do aviso, uma repetição do pedido nunca cria um segundo cartão.
            if (item is { Card: null }) return Result(item);
            if (known != null || notices.Length > 0)
                return new(known != null ? "existing" : "registered", current.Name, [], [], known, Notice: string.Join(" ", notices));
        }

        if (!string.IsNullOrEmpty(input.Quotation) && !System.Text.RegularExpressions.Regex.IsMatch(input.Quotation,@"^[0-9]{7}$"))
            throw new TrelloException(400,"Informe a cotação com sete dígitos.");
        var text = input.Title + "\n" + input.Description;
        if (input.Title.Any(char.IsControl) || text.Contains(input.Key, StringComparison.Ordinal) ||
            receipt?.Signers.Any(s => !string.IsNullOrEmpty(s.Link) && text.Contains(s.Link, StringComparison.OrdinalIgnoreCase)) == true)
            throw new TrelloException(400, "Confira o título e remova a chave da nota e os links individuais de assinatura.");
        var structure = await trello.CurrentBoardAsync(token);
        var tasks = await ChecklistAsync(trello, structure, input, token);
        token.ThrowIfCancellationRequested();
        var reservation = new Reservation(receipt?.DocumentId, structure.Board.Id, structure.Board.Name,
            "Fiora · " + Guid.NewGuid().ToString("N"), tasks, Replaces: known?.Id ?? linked, Key: input.Key);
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
