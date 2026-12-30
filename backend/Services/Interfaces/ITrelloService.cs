using Fiora.Models;

namespace Fiora.Services.Interfaces;

public interface ITrelloService
{
    TrelloStatus Status();
    Task<TrelloAttachment> AttachAsync(string cardId, string name, byte[] bytes, string mime, CancellationToken token);
    Task DeleteAttachmentAsync(string cardId, string attachmentId, CancellationToken token);
    Task UpdateDescriptionAsync(string cardId, string description, CancellationToken token);
    Task<TrackingCard[]> TrackingCardsAsync(string boardId, string listId, CancellationToken token);
    Task<TrackingCard?> TrackedCardAsync(string boardId, string cardId, CancellationToken token);
    Task<ListMove[]> MovesAsync(string boardId, string cardId, CancellationToken token);
    Task<TrelloMember> AccountAsync(CancellationToken token);
    Task<TrelloBoard[]> BoardsAsync(CancellationToken token);
    Task<TrelloStructure> BoardAsync(CancellationToken token);
    Task<TrelloConnection> TestAsync(CancellationToken token);
    Task<TrelloStructure> CurrentBoardAsync(CancellationToken token);
    /// <param name="word">Palavra, sem acento e em maiúsculas, que o modelo desejado traz no nome. Também procura entre os ocultos.</param>
    Task<PaymentTemplate[]> TemplatesAsync(string boardId, CancellationToken token, string? word = null);
    Task<PaymentTemplate> TemplateAsync(string boardId, string templateId, CancellationToken token);
    /// <param name="reopen">Item a desmarcar. Os demais itens incompletos ficam como estão no cartão, porque alguém pode tê-los marcado à mão.</param>
    Task ApplyChecklistAsync(string boardId, string cardId, string marker, CardTask[] tasks, CancellationToken token, string? reopen = null);
    Task<TrelloCardLink> CreateCardAsync(string boardId, InvoiceCardRequest input, string marker, CancellationToken token);
    Task<TrelloCardLink?> FindCardAsync(string boardId, string marker, CancellationToken token);
    Task<TrelloPage<TrelloCard>> CardsAsync(string? before, CancellationToken token);
    Task<TrelloPage<TrelloComment>> CommentsAsync(string cardId, string? before, CancellationToken token);
}

public interface IInvoiceCardService
{
    Task<InvoiceCardPlan> PrepareAsync(string owner, SigningLookup lookup, CancellationToken token);
    Task<InvoiceCardPlan> CompleteAsync(string owner, SigningLookup lookup, CancellationToken token);
    Task<InvoiceCardPlan> CreateAsync(string owner, InvoiceCardRequest input, CancellationToken token);
}

public sealed class TrelloException(int status, string message, int? retryAfter = null, bool rejected = false) : Exception(message)
{
    public bool Rejected { get; } = rejected;
    public int Status { get; } = status;
    public int? RetryAfter { get; } = retryAfter;
}
