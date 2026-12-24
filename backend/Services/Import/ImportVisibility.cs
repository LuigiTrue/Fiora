using Fiora.Data;
using Fiora.Models.Analytics;

namespace Fiora.Services.Import;

/// <summary>
/// Os relatórios do Soul MV trazem o hospital inteiro e são gravados inteiros. O que volta para a tela passa por aqui: só os
/// produtos do acesso de quem importou, com a contagem dos outros.
/// </summary>
public static class ImportVisibility
{
    public static MonthlyImportPreviewDto For(this MonthlyImportPreviewDto preview, AccessScope viewer)
    {
        if (viewer.All) return preview;
        var codes = viewer.ItemCodes.ToHashSet(StringComparer.Ordinal);
        var products = preview.Products.Where(p => codes.Contains(p.ProductCode)).ToArray();
        return preview with { Products = products, HiddenProducts = preview.Products.Count - products.Length, Issues = Issues(preview.Issues, codes) };
    }

    public static ConsumptionImportResultDto For(this ConsumptionImportResultDto result, AccessScope viewer)
    {
        if (!viewer.All) result.Issues = Issues(result.Issues, viewer.ItemCodes.ToHashSet(StringComparer.Ordinal));
        return result;
    }

    public static StockMirrorDifference[] For(this IReadOnlyList<StockMirrorDifference> differences, AccessScope viewer)
    {
        if (viewer.All) return [.. differences];
        var codes = viewer.ItemCodes.ToHashSet(StringComparer.Ordinal);
        return differences.Where(d => codes.Contains(d.Code)).ToArray();
    }

    /// <summary>O problema continua na lista, porque explica a recusa do arquivo; o código do produto fora do acesso, não.</summary>
    private static ConsumptionImportIssueDto[] Issues(IReadOnlyList<ConsumptionImportIssueDto> issues, HashSet<string> codes) => issues
        .Select(i => i.ItemCode is not { Length: > 0 } code || codes.Contains(code) ? i : new ConsumptionImportIssueDto
        {
            RowNumber = i.RowNumber, ColumnName = i.ColumnName, Code = i.Code, Severity = i.Severity,
            Message = i.Message.Replace(code, "fora do seu acesso", StringComparison.Ordinal),
        }).ToArray();
}
