namespace Fiora.Domain.Entities;

public class Batch
{
    /// <summary>Número do lote que guarda o saldo de um produto sem controle de lote no espelho.</summary>
    public const string Untracked = "SEM LOTE";
    /// <summary>Validade do lote <see cref="Untracked"/>: o produto não vence para o cálculo de risco e de compra.</summary>
    public static readonly DateTime NoExpiry = new(9999, 12, 31, 0, 0, 0, DateTimeKind.Utc);

    public int Id { get; set; }
    public int ItemId { get; set; }
    public string BatchNumber { get; set; } = string.Empty;
    public DateTime Validity { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }

    public Item Item { get; set; } = null!;
    public ICollection<StockBalance> StockBalances { get; set; } = new List<StockBalance>();
}
