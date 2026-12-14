namespace Fiora.Domain.Entities;

public partial class Danfe
{
    public string? AccessKey { get; set; }
    public string? Series { get; set; }
    public DateOnly? Issued { get; set; }
    public string? Origin { get; set; }
    public string? FiscalState { get; set; }
    public string? LocalPdf { get; set; }
    public string? ProtectedFacts { get; set; }
    public string? PaymentMode { get; set; }
    public string? Contract { get; set; }
    public string? QuoteState { get; set; }
    public string? TrelloId { get; set; }
    public string? TrelloList { get; set; }
    public string? TrelloStage { get; set; }
    public string? TrelloUrl { get; set; }
    public string? TrelloTitle { get; set; }
    public string? Attachments { get; set; }
    public bool? HasSlip { get; set; }
    public string? SigningId { get; set; }
    public bool? SigningSandbox { get; set; }
    public DateTimeOffset? SyncedAt { get; set; }
    public DateTimeOffset? AttemptedAt { get; set; }
    public string? SyncError { get; set; }
    public string? Operation { get; set; }
    public DateOnly? FirstForward { get; set; }
    public DateOnly? LastForward { get; set; }
    public DateOnly? Paid { get; set; }
    public int Revision { get; set; }
    public List<InvoicePart> Parts { get; set; } = [];
    public List<InvoiceIssue> Issues { get; set; } = [];
    public List<InvoiceEvent> Events { get; set; } = [];
}

public sealed class InvoicePart
{
    public int Id { get; set; }
    public int DanfeId { get; set; }
    public DateOnly? Due { get; set; }
    public decimal? Amount { get; set; }
    public DateOnly? Paid { get; set; }
    public string Source { get; set; } = "";
}

public sealed class InvoiceIssue
{
    public int Id { get; set; }
    public int DanfeId { get; set; }
    public string Kind { get; set; } = "";
    public string Description { get; set; } = "";
    public string State { get; set; } = "";
    public string Evidence { get; set; } = "";
    public string Source { get; set; } = "";
    public DateTimeOffset Identified { get; set; }
    public DateTimeOffset? Resolved { get; set; }
    public string? Resolver { get; set; }
    public string? Notes { get; set; }
    public bool Reviewed { get; set; }
}

public sealed class InvoiceEvent
{
    public long Id { get; set; }
    public int DanfeId { get; set; }
    public string Kind { get; set; } = "";
    public string Source { get; set; } = "";
    public string Author { get; set; } = "";
    public string Detail { get; set; } = "";
    public DateTimeOffset Created { get; set; }
    public DateOnly Day { get; set; }
    public string? ExternalId { get; set; }
}

public sealed class InvoiceSettings
{
    public int Id { get; set; }
    public int Critical { get; set; } = 3;
    public int High { get; set; } = 7;
    public int Moderate { get; set; } = 15;
    public string ListStages { get; set; } = "{}";
    public DateTimeOffset? Success { get; set; }
    public DateTimeOffset? LastTry { get; set; }
    public string? Failure { get; set; }
    public int Revision { get; set; }
}
