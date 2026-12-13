namespace Fiora.Domain.Entities;

public sealed class StockEntry
{
    public long Id { get; set; }
    public Guid ImportId { get; set; }
    public int ItemId { get; set; }
    public Item Item { get; set; } = null!;
    public DateOnly EntryDate { get; set; }
    public string DocumentTypeCode { get; set; } = "";
    public string ProductDescription { get; set; } = "";
    public string Unit { get; set; } = "";
    public string Supplier { get; set; } = "";
    public string? InvoiceNumber { get; set; }
    public string Sector { get; set; } = "";
    public decimal AverageCost { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal Quantity { get; set; }
    public decimal TotalValue { get; set; }
}
