using Fiora.Services.Import;

namespace Fiora.Models.Purchasing;

/// <summary>
/// Etapa sugerida pela espécie do produto na posição de estoque (R_POS_EST, Fase 5, P9). A sugestão só aparece para
/// confirmação na aba Sem etapa; a subclasse Hemodiálise vai para o setor. Espécies sem correspondência clara (produto químico, rouparia, permanentes…) ficam sem sugestão.
/// </summary>
public static class StockFamily
{
    private static readonly (string[] Words, int Section)[] Rules =
    [
        (["MEDICAMENTO"], 0),
        // Cirurgias são OPME de ortopedia: mesma etapa do tipo "implantes ortopédicos e fixação".
        (["MATERIAL HOSPITALAR", "EQUIP ENFERMAGEM CONSUMO", "CIRURGIAS"], 1),
        (["HIGIENE", "LIMPEZA"], 2),
        (["EXPEDIENTE", "IMPRESSOS"], 3),
        (["NUTRICAO", "DIETA", "GENEROS ALIMENTICIOS"], Sections.Nutrition),
    ];

    public static int? Section(string species, string subclass = "")
    {
        var name = CsvReportFormat.Label(StockPositionCsvReader.NameOf(species));
        // Bens permanentes (equipamentos, móveis) não entram no pedido de consumo.
        if (name.Contains("PERMANENTE")) return null;
        if (CsvReportFormat.Label(subclass).Contains("HEMODIALISE")) return Sections.Hemodialysis;
        foreach (var (words, section) in Rules)
            if (words.Any(name.Contains)) return section;
        return null;
    }
}
