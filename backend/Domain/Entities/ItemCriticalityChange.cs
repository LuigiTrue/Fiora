using Fiora.Models.Analytics;

namespace Fiora.Domain.Entities;

public class ItemCriticalityChange
{
    public int ItemId { get; set; }
    public int Version { get; set; }
    public XyzCriticality? PreviousCriticality { get; set; }
    public XyzCriticality? Criticality { get; set; }
    public string ChangedByUserId { get; set; } = "";
    public DateTimeOffset ChangedAt { get; set; }
    public string? Reason { get; set; }
}
