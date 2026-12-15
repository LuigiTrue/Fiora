namespace Fiora.Models.Purchasing;

/// <summary>
/// P5: proteção estatística do item pelo nível de serviço. Método conforme o padrão de demanda (P4):
/// erro de previsão para suaves e erráticos, quantil empírico para intermitentes e irregulares e nenhuma
/// previsão para esporádicos, que dependem do mínimo operacional.
/// </summary>
/// <param name="Level">Nível de serviço da matriz ABC × criticidade, de 0 a 1.</param>
/// <param name="Reserve">Estoque de segurança calculado; vazio quando falta histórico para o método.</param>
public sealed record Protection(DemandProfile Pattern, decimal Level, string Method, decimal? Reserve, string Reason, int Samples, decimal? LeadDeviation = null);

public static class ServiceLevel
{
    /// <summary>Matriz aceita em 14/12/2026 como ponto de partida; revisar com o nível realizado (P8).</summary>
    public static decimal For(string? abc, string? xyz) => (xyz, abc) switch
    {
        ("Z", _) => 0.99m,
        ("Y", "C") => 0.95m,
        ("Y", _) => 0.97m,
        (_, "A") => 0.95m,
        (_, "B") => 0.93m,
        _ => 0.90m,
    };

    public const int MinimumTrials = 4;
    public const int MinimumBlocks = 30;

    /// <summary>Inversa da normal padrão (Acklam), com erro relativo abaixo de 1,2e-9 no intervalo usado.</summary>
    public static double Z(double p)
    {
        if (p is <= 0 or >= 1) throw new ArgumentOutOfRangeException(nameof(p));
        double[] a = [-3.969683028665376e+01, 2.209460984245205e+02, -2.759285104469687e+02, 1.383577518672690e+02, -3.066479806614716e+01, 2.506628277459239e+00];
        double[] b = [-5.447609879822406e+01, 1.615858368580409e+02, -1.556989798598866e+02, 6.680131188771972e+01, -1.328068155288572e+01];
        double[] c = [-7.784894002430293e-03, -3.223964580411365e-01, -2.400758277161838e+00, -2.549732539343734e+00, 4.374664141464968e+00, 2.938163982698783e+00];
        double[] d = [7.784695709041462e-03, 3.224671290700398e-01, 2.445134137142996e+00, 3.754408661907416e+00];
        const double low = 0.02425;
        if (p < low)
        {
            var q = Math.Sqrt(-2 * Math.Log(p));
            return (((((c[0] * q + c[1]) * q + c[2]) * q + c[3]) * q + c[4]) * q + c[5]) / ((((d[0] * q + d[1]) * q + d[2]) * q + d[3]) * q + 1);
        }
        if (p > 1 - low) return -Z(1 - p);
        var r = p - 0.5;
        var s = r * r;
        return (((((a[0] * s + a[1]) * s + a[2]) * s + a[3]) * s + a[4]) * s + a[5]) * r / (((((b[0] * s + b[1]) * s + b[2]) * s + b[3]) * s + b[4]) * s + 1);
    }

    /// <summary>Quantil empírico pela posição mais próxima (o menor valor que cobre a fração pedida).</summary>
    public static decimal Quantile(IReadOnlyList<decimal> values, decimal level)
    {
        var sorted = values.OrderBy(v => v).ToArray();
        var index = (int)Math.Ceiling(level * sorted.Length) - 1;
        return sorted[Math.Clamp(index, 0, sorted.Length - 1)];
    }

    /// <param name="errors">Erros dos ensaios retrospectivos da janela escolhida (previsto − observado no horizonte).</param>
    /// <param name="blocks">Somas de todos os blocos de dias do horizonte no último ano.</param>
    /// <param name="demand">Demanda prevista no horizonte.</param>
    /// <param name="leadDeviation">Desvio do prazo realizado do fornecedor, em dias (P7). Soma d² × σ_L² à variância do erro.</param>
    /// <param name="rate">Consumo diário previsto, para o termo do prazo.</param>
    public static Protection Compute(DemandProfile pattern, string? abc, string? xyz, IReadOnlyList<decimal> errors,
        IReadOnlyList<decimal> blocks, decimal? demand, decimal? leadDeviation = null, decimal? rate = null)
    {
        var level = For(abc, xyz);
        var pct = $"{level * 100:0}%";
        Protection ByError()
        {
            var rmse = (decimal)Math.Sqrt((double)(errors.Sum(e => e * e) / errors.Count));
            var lead = leadDeviation is decimal sl && rate is decimal d ? d * sl : 0;
            var sigma = (decimal)Math.Sqrt((double)(rmse * rmse + lead * lead));
            var reserve = Math.Round((decimal)Z((double)level) * sigma, 6);
            return new(pattern, level, "Erro de previsão", reserve,
                $"z de {pct} × erro quadrático médio de {rmse:0.###} em {errors.Count} ensaios retrospectivos" +
                (lead > 0 ? $", somado ao desvio de {leadDeviation:0.#} dias no prazo do fornecedor." : "."), errors.Count, lead > 0 ? leadDeviation : null);
        }
        Protection ByQuantile()
        {
            var q = Quantile(blocks, level);
            return new(pattern, level, "Quantil empírico", Math.Max(0, q - (demand ?? 0)),
                $"Quantil de {pct} das somas de {blocks.Count} blocos do horizonte no último ano ({q:0.###}), menos a demanda prevista.", blocks.Count);
        }
        Protection Missing(string why) => new(pattern, level, "Sem base", null, why, 0);
        return pattern.Kind switch
        {
            null => Missing($"Histórico com {pattern.Weeks} semanas completas; são necessárias {DemandPattern.MinimumWeeks}."),
            DemandKind.Esporadico => new(pattern, level, "Sem previsão", 0,
                "Esporádico: compra sob demanda. Para item crítico, cadastre o mínimo operacional fixo.", 0),
            DemandKind.Suave or DemandKind.Erratico when errors.Count >= MinimumTrials => ByError(),
            DemandKind.Intermitente or DemandKind.Irregular when blocks.Count >= MinimumBlocks => ByQuantile(),
            DemandKind.Suave or DemandKind.Erratico when blocks.Count >= MinimumBlocks => ByQuantile() with
                { Reason = $"Sem {MinimumTrials} ensaios retrospectivos. " + ByQuantile().Reason },
            _ => Missing("Histórico insuficiente para o método do padrão."),
        };
    }
}
