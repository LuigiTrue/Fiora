namespace Fiora.Services.Intelligence;

/// <summary>Limiares de cobertura e de painel definidos em um só lugar. Mude aqui para mudar em todo o sistema.</summary>
public static class StockRules
{
    /// <summary>Cobertura projetada abaixo deste número de dias é crítica.</summary>
    public const int CriticalCoverageDays = 15;

    /// <summary>Dentro da faixa crítica, abaixo deste número de dias a cobertura é urgente (faixa de perigo).</summary>
    public const int UrgentCoverageDays = 7;

    /// <summary>Cobertura acima deste número de dias é excesso no painel legado de estoque.</summary>
    public const int ExcessCoverageDays = 90;

    /// <summary>
    /// Janela do consumo médio diário da cobertura, da projeção de ruptura e do baixo giro: 3 meses. Cobertura e ruptura usam a
    /// maior média entre esta janela e os últimos 30 dias, para o consumo recente pesar mais (decisão de 23/12/2026).
    /// </summary>
    public const int AverageWindowDays = 90;

    /// <summary>
    /// Uso recorrente: o produto saiu em pelo menos este número de semanas diferentes, das 13 da janela acima. Abaixo disso o
    /// consumo é esporádico, e uma média diária não diz quando o estoque acaba.
    /// </summary>
    public const int RecurringWeeks = 3;
    public const int DemandWeeks = 13;

    /// <summary>Na base mensal, o uso é recorrente com saída em pelo menos este número das competências da média.</summary>
    public const int RecurringMonths = 2;

    /// <summary>Mínimo de dias cobertos pelo diário na janela; abaixo disso a média vem das competências mensais.</summary>
    public const int MinimumCoveredDays = 30;

    /// <summary>Competências completas lidas quando o diário não basta. A média usa só as últimas <see cref="AverageMonths"/>.</summary>
    public const int FallbackMonths = 6;
    public const int AverageMonths = 3;

    /// <summary>
    /// Horizonte da projeção de ruptura (Podem faltar, Itens em estoque e Ficha), dividido em janelas de 30 dias (Mês 1 a Mês 3).
    /// Eram 6 meses até 23/12/2026.
    /// </summary>
    public const int RuptureHorizonDays = 90;
    public const int RuptureWindowDays = 30;
    public const int RuptureWindows = 3;

    /// <summary>Até onde a aba Atenção olha para saber se o estoque dura até a entrega da SC, que pode estar marcada para depois de 3 meses.</summary>
    public const int DeliveryHorizonDays = 180;

    /// <summary>Baixo giro: cobertura acima deste número de dias, ou nenhum consumo positivo na janela abaixo.</summary>
    public const int SlowCoverageDays = 180;
    public const int SlowWindowDays = 180;

    /// <summary>Parcela mínima do consumo de um setor para sugerir transferência ao estoque dele, e a janela em competências.</summary>
    public const decimal TransferConcentration = 0.90m;
    public const int TransferWindowMonths = 6;

    /// <summary>Horizonte do alerta de validade (o mesmo da aba Vencimentos).</summary>
    public const int ExpiryAlertDays = 90;

    /// <summary>Estoque da farmácia que guarda controlados e itens de abastecimento direto.</summary>
    public const string PharmacyStockCode = "997";
}
