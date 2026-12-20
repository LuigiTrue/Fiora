namespace Fiora.Domain.Entities;

/// <summary>
/// Produto separado no estoque de origem (ou pedido a ele) para um estoque da reposição, com os lotes. Vale até a próxima
/// importação do espelho: depois dela o saldo do destino já traz a transferência e a sugestão volta a sair só do espelho.
/// O Id vem do navegador, para que repetir o envio não duplique a separação. O histórico fica para o gráfico de consumo e
/// reposição.
/// </summary>
public sealed class ReplenishmentPick
{
    public Guid Id { get; set; }
    /// <summary>Estoque que recebe: 997, 998 ou 1059.</summary>
    public string Destination { get; set; } = "";
    /// <summary>Estoque que entrega: 1059, CAF (999) ou Almoxarifado (996).</summary>
    public string Source { get; set; } = "";
    public int ItemId { get; set; }
    public string Unit { get; set; } = "";
    /// <summary>Soma dos lotes.</summary>
    public decimal Quantity { get; set; }
    public DateTimeOffset At { get; set; }
    /// <summary>Usuário que marcou a separação.</summary>
    public string Actor { get; set; } = "";
    public List<ReplenishmentPickLot> Lots { get; set; } = [];
}

public sealed class ReplenishmentPickLot
{
    public Guid PickId { get; set; }
    public string BatchNumber { get; set; } = "";
    /// <summary>Validade do lote no espelho; vazia quando o lote informado não está nele.</summary>
    public DateOnly? Validity { get; set; }
    public decimal Quantity { get; set; }
}
