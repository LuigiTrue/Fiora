using System.Text.Json;
using Fiora.Domain.Entities;
using Fiora.Models;
using Fiora.Services.Interfaces;

namespace Fiora.Services.Tracking;

public static class TrelloFlow
{
    public const string InList = "Na lista", Analysis = "Movido para análise", Returned = "Devolvida",
        Paid = "Pago por inferência do Trello";

    public static string? Source(InvoiceSettings settings) =>
        JsonSerializer.Deserialize<Dictionary<string,string>>(settings.ListStages)?
            .FirstOrDefault(x => x.Value == "Origem").Key;

    public const string CardNotFound =
        "O cartão vinculado não foi encontrado no Trello (excluído ou movido para outro quadro). Se a NF tiver outro cartão na lista de origem, o vínculo é refeito na próxima leitura.";

    public static string Marker(string list, string card) => $"origem/{list}/{card}";

    public static void Missing(Danfe n, TrackingClock clock)
    {
        if (n.TrelloStage != Analysis)
            throw new TrelloException(404,CardNotFound);
        n.TrelloStage = n.Operation = Paid;
        n.Paid = clock.Today;
        clock.Log(n, Paid, "Cartão em análise ficou inacessível. Data da detecção, sem confirmação bancária.",
            "Fiora", "Trello");
    }

    public static void Observe(Danfe n, TrackingCard card, string source, TrelloList[] lists,
        ListMove[] history, TrackingClock clock)
    {
        string Name(string id) => lists.FirstOrDefault(l => l.Id == id)?.Name ?? id;
        var marker = Marker(source,card.Id);
        var known = n.Events.Any(e => e.ExternalId == marker);
        if (!known)
        {
            if (card.ListId != source) throw new TrelloException(409,"Cartão fora da lista de origem.");
            clock.Log(n,"Lista de origem",Name(source),"Fiora","Trello",externalId:marker);
        }
        var previous = known ? n.TrelloStage : null;
        var home = card.ListId == source;
        var returned = previous == Paid || home && previous == Analysis;
        var departed = !home && previous is InList or Returned;
        bool sentEvent = false, returnEvent = false;
        foreach (var move in history.OrderBy(m => m.At))
        {
            if (n.Events.Any(e => e.ExternalId == move.Id)) continue;
            var kind = move.From == source ? "Encaminhamento" : move.To == source ? "Devolução" : "Movimentação";
            if (kind == "Movimentação" && !known && !sentEvent) continue;
            var day = clock.Day(move.At);
            clock.Log(n,kind,Name(move.From)+" → "+Name(move.To),"Trello","Trello",day,move.Id);
            n.Events[^1].Created = move.At.ToUniversalTime();
            InvoiceRegister.Movement(n,kind,day);
            sentEvent |= kind == "Encaminhamento";
            returnEvent |= kind == "Devolução";
        }
        if (departed && !sentEvent)
        {
            clock.Log(n,"Encaminhamento","Saída observada para "+Name(card.ListId),"Fiora","Trello");
            InvoiceRegister.Movement(n,"Encaminhamento",clock.Today);
        }
        if (returned && !returnEvent)
            clock.Log(n,"Devolução","Cartão acessível novamente em "+Name(card.ListId),"Fiora","Trello");
        if (n.Paid != null)
        {
            clock.Log(n,"Reabertura","Cartão visível. Baixa anterior de "+n.Paid.Value.ToString("dd/MM/yyyy")+" revertida.","Fiora","Trello");
            n.Paid = null;
            foreach (var part in n.Parts) part.Paid = null;
        }
        n.TrelloId = card.Id;
        n.TrelloUrl = card.Url;
        n.TrelloList = Name(card.ListId);
        n.TrelloStage = !home ? Analysis : returned || previous == Returned || returnEvent && sentEvent ? Returned : InList;
        if (!home) return;
        n.Attachments = JsonSerializer.Serialize(card.Attachments.Select(a => a.Name));
        n.HasSlip = card.Attachments.Any(InvoiceSync.LooksLikeSlip);
        if (card.Due is { } due && n.PaymentDueAt == null)
        {
            if (n.Parts.Count == 0) n.Parts.Add(new() { Source = "Vencimento do cartão" });
            if (n.Parts.Count == 1 && n.Parts[0].Source == "Vencimento do cartão")
                n.Parts[0].Due = clock.Day(due);
        }
    }
}
