namespace Fiora.Domain.Entities;

/// <summary>
/// Quantidade consumida por setor numa competência, lida do R_SAI_SETOR_ESP_CONSO junto com o preço. O código do produto
/// fica como no relatório (texto, zeros à esquerda preservados), sem chave estrangeira, como em monthly_item_prices.
/// Reimportar a competência substitui o conjunto.
/// </summary>
public sealed class SectorConsumption
{
    public DateOnly ReferenceMonth { get; set; }
    public string ProductCode { get; set; } = string.Empty;
    public string SectorCode { get; set; } = string.Empty;
    public string SectorName { get; set; } = string.Empty;
    /// <summary>Soma de Qtd Moviment. das linhas do produto no setor, com sinal (devoluções reduzem).</summary>
    public decimal Quantity { get; set; }
    /// <summary>Soma de Valor Total; nula quando alguma linha não traz o valor.</summary>
    public decimal? Value { get; set; }
}
