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
}
