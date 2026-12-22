namespace Fiora.Domain.Entities;

/// <summary>
/// Produto retirado da lista de críticos. Vale para todos os usuários até <c>ReturnsOn</c>; depois dessa data o produto volta
/// se continuar crítico. Nada é apagado: restaurar só preenche <c>RestoredBy</c> e <c>RestoredAt</c>.
/// </summary>
public sealed class CriticalDismissal
{
    public int Id { get; set; }
    /// <summary>Mestre da família.</summary>
    public int ItemId { get; set; }
    public string? Reason { get; set; }
    public string DismissedBy { get; set; } = "";
    public DateTimeOffset DismissedAt { get; set; }
    public DateOnly ReturnsOn { get; set; }
    public string? RestoredBy { get; set; }
    public DateTimeOffset? RestoredAt { get; set; }
}

/// <summary>Variação mensal do IPCA em % (série 433 do Banco Central), guardada para a tela não depender da API a cada acesso.</summary>
public sealed class IpcaIndex
{
    /// <summary>Primeiro dia da competência.</summary>
    public DateOnly Month { get; set; }
    public decimal Variation { get; set; }
    public DateTimeOffset FetchedAt { get; set; }
}

/// <summary>Limites da aba Atenção, em uma única linha (<c>Id = 1</c>). Sem linha gravada valem os padrões.</summary>
public sealed class StockAlertSettings
{
    public const int DefaultCoverageDays = 180;
    public const decimal DefaultPriceIncrease = 10;

    public int Id { get; set; } = 1;
    /// <summary>Cobertura acima deste número de dias é estoque alto com pouca demanda.</summary>
    public int CoverageDays { get; set; } = DefaultCoverageDays;
    /// <summary>Aumento real de preço acima deste percentual entra na lista.</summary>
    public decimal PriceIncrease { get; set; } = DefaultPriceIncrease;
    public string? UpdatedBy { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
}
