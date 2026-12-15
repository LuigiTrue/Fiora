using System.Text.Json.Serialization;

namespace Fiora.Models.Purchasing;

/// <summary>Padrão de demanda de Syntetos, Boylan e Croston (2005), mais o esporádico do plano da Fase 5.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum DemandKind { Suave, Erratico, Intermitente, Irregular, Esporadico }

/// <param name="Kind">Vazio quando o histórico tem menos de <see cref="DemandPattern.MinimumWeeks"/> semanas completas.</param>
/// <param name="Adi">Intervalo médio entre semanas com saída (semanas observadas ÷ semanas com saída).</param>
/// <param name="Cv2">Quadrado do coeficiente de variação das semanas com saída (desvio populacional).</param>
public sealed record DemandProfile(DemandKind? Kind, int Weeks, int WeeksWithDemand, decimal? Adi, decimal? Cv2);

/// <summary>
/// P4: classifica o consumo semanal das últimas 52 semanas completas. Dia coberto por importação sem registro vale
/// zero; semana com dia sem importação fica de fora. Cortes de Syntetos, Boylan e Croston: ADI 1,32 e CV² 0,49.
/// Menos de 2 semanas com saída no período é esporádico (seção 2 da Fase 5).
/// </summary>
public static class DemandPattern
{
    public const int WeeksWindow = 52;
    public const int MinimumWeeks = 8;
    public const decimal AdiLimit = 1.32m;
    public const decimal Cv2Limit = 0.49m;

    /// <summary>Somas das semanas completas que terminam em <paramref name="end"/>, da mais recente para a mais antiga.</summary>
    public static List<decimal> Weeks(IReadOnlyDictionary<DateOnly, decimal> days, DateOnly end, int window = WeeksWindow)
    {
        var weeks = new List<decimal>();
        for (var i = 0; i < window; i++)
        {
            decimal total = 0;
            var complete = true;
            for (var d = 0; d < 7 && complete; d++)
                if (days.TryGetValue(end.AddDays(-7 * i - d), out var q)) total += q;
                else complete = false;
            if (complete) weeks.Add(Math.Max(0, total));
        }
        return weeks;
    }

    public static DemandProfile Classify(IReadOnlyList<decimal> weeks)
    {
        var positive = weeks.Where(w => w > 0).ToArray();
        if (weeks.Count < MinimumWeeks) return new(null, weeks.Count, positive.Length, null, null);
        if (positive.Length < 2) return new(DemandKind.Esporadico, weeks.Count, positive.Length, null, null);
        var adi = Math.Round((decimal)weeks.Count / positive.Length, 4);
        var mean = positive.Average();
        var variance = positive.Sum(w => (w - mean) * (w - mean)) / positive.Length;
        var cv2 = Math.Round(variance / (mean * mean), 4);
        var kind = adi < AdiLimit ? cv2 < Cv2Limit ? DemandKind.Suave : DemandKind.Erratico
            : cv2 < Cv2Limit ? DemandKind.Intermitente : DemandKind.Irregular;
        return new(kind, weeks.Count, positive.Length, adi, cv2);
    }
}
