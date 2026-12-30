using System.ComponentModel.DataAnnotations;

namespace Fiora.Models;

public sealed record TrelloMember(
    [property: Required] string Id,
    [property: Required] string Username,
    [property: Required] string FullName);

public sealed record TrelloBoard(
    [property: Required] string Id,
    [property: Required] string Name,
    [property: Required] string ShortLink,
    [property: Required] bool Closed);

public sealed record TrelloList(
    [property: Required] string Id,
    [property: Required] string Name,
    [property: Required] bool Closed);

public sealed record TrelloLabel(
    [property: Required] string Id,
    [property: Required] string Name,
    string? Color);

public sealed record TrelloOption(
    [property: Required] string Id,
    [property: Required] string Text);

public sealed record TrelloCustomField(
    [property: Required] string Id,
    [property: Required] string Name,
    [property: Required] string Type,
    [property: Required] TrelloOption[] Options);

public sealed record TrelloStructure(
    [property: Required] TrelloBoard Board,
    [property: Required] TrelloList[] Lists,
    [property: Required] TrelloLabel[] Labels,
    [property: Required] TrelloMember[] Members,
    [property: Required] TrelloCustomField[] CustomFields);

public sealed record TrelloConnection(
    [property: Required] TrelloMember Account,
    [property: Required] TrelloStructure Structure,
    [property: Required] DateTimeOffset CheckedAt);

public sealed record TrelloStatus(
    [property: Required] bool CredentialsConfigured,
    [property: Required] bool BoardConfigured,
    TrelloConnection? Connection);

public sealed record TrelloAttachment(
    [property: Required] string Id,
    [property: Required] string Name,
    string? MimeType,
    long? Bytes,
    [property: Required] bool IsUpload);

public sealed record TrelloCard(
    [property: Required] string Id,
    [property: Required] string Name,
    [property: Required] string IdList,
    [property: Required] bool Archived,
    [property: Required] TrelloAttachment[] Attachments);

public sealed record TrelloComment(
    [property: Required] string Id,
    [property: Required] string Text,
    [property: Required] DateTimeOffset Date,
    [property: Required] string IdMemberCreator);

public sealed record TrelloPage<T>(
    [property: Required] T[] Items,
    string? NextBefore);

public sealed record TrelloCardLink(
    [property: Required] string Id,
    [property: Required] string Url);

public sealed record CardTask(
    [property: Required] string Id,
    [property: Required] string Checklist,
    [property: Required] string Name,
    [property: Required] bool Complete);

public sealed record PaymentTemplate(
    [property: Required] string Id,
    [property: Required] string Name,
    [property: Required] string Description,
    [property: Required] string[] LabelIds,
    [property: Required] CardTask[] Tasks);

public sealed record InvoiceCardRequest
{
    [StringLength(44, MinimumLength = 44)] public required string Key { get; init; }
    public required bool Sandbox { get; init; }
    [StringLength(24, MinimumLength = 24)] public required string ListId { get; init; }
    [StringLength(24, MinimumLength = 24)] public required string TemplateId { get; init; }
    [Required] public required string[] TaskIds { get; init; }
    [Required] public required string[] CheckedIds { get; init; }
    [Required, StringLength(512)] public required string Title { get; init; }
    [Required, StringLength(3000)] public required string Description { get; init; }
    public string[]? LabelIds { get; init; }
    [StringLength(40)] public string? Quotation { get; init; }
    public required DateOnly Due { get; init; }
    /// <summary>A pessoa leu o aviso de cartão ou registro existente e quer criar outro cartão.</summary>
    public bool Confirmed { get; init; }
}

public sealed record InvoiceCardUse
{
    [StringLength(44, MinimumLength = 44)] public required string Key { get; init; }
    public required bool Sandbox { get; init; }
    [StringLength(24, MinimumLength = 24)] public required string CardId { get; init; }
}

/// <param name="Status">ready, existing (há um cartão desta NF), registered (há registro sem cartão aberto), created, partial ou unknown.</param>
/// <param name="Notice">Aviso para mostrar antes de continuar. Ele não impede a criação.</param>
public sealed record InvoiceCardPlan(
    [property: Required] string Status,
    [property: Required] string BoardName,
    [property: Required] TrelloList[] Lists,
    [property: Required] TrelloLabel[] Labels,
    TrelloCardLink? Card, PaymentTemplate? Template = null, PaymentTemplate[]? Templates = null, string? Notice = null);

public sealed record TrackingCard(string Id, string Title, string Description, string ListId, string Url,
    bool Closed, TrelloAttachment[] Attachments, CardTask[]? Tasks = null, DateTimeOffset? Due = null, string[]? Labels = null);
public sealed record ListMove(string Id, string From, string To, DateTimeOffset At);
