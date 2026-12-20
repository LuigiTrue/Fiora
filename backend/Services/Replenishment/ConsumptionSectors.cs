using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Fiora.Services.Import;

namespace Fiora.Services.Replenishment;

/// <summary>
/// <c>Clinical</c>: setor assistencial, atendido pelo 997; <c>Surgical</c>: centro cirúrgico e kits de cirurgia, parto normal
/// e cesariana, atendidos pelo 998; <c>Support</c>: farmácia, almoxarifado e áreas administrativas, abastecidos direto pelo
/// Almoxarifado ou que só movimentam estoque. O consumo deles não entra na reposição.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<SectorGroup>))]
public enum SectorGroup { Clinical, Surgical, Support }

/// <summary>
/// Atribui o consumo de cada setor (R_SAI_SETOR_ESP_CONSO) ao estoque da farmácia que o abastece, como a farmácia descreveu:
/// todo setor assistencial, menos o centro cirúrgico, recebe pelo 997 os produtos vinculados ao 997; o centro cirúrgico e os
/// kits de cirurgia, parto normal e cesariana recebem pelo 998 os vinculados ao 998. O almoxarifado abastece os demais
/// setores direto. Setor com estoque próprio vinculado ao produto (hemodiálise, CME, nutrição ou estoque de mesmo nome) se
/// abastece dele, e aquele consumo também fica fora.
/// </summary>
public static partial class ConsumptionSectors
{
    public const string Pharmacy = "997";
    public const string Surgical = "998";

    private static readonly string[] SupportWords =
    [
        "FARMACIA", "ALMOX", "FRACIONAMENTO", "CAF", "ADMINISTR", "DIRETORIA", "DIRECAO", "FATURAMENTO", "FINANCEIR", "CONTABIL",
        "COMPRAS", "SUPRIMENTO", "RECEPCAO", "PORTARIA", "MANUTENCAO", "LAVANDERIA", "ROUPARIA", "HIGIENIZACAO",
        "HIGIENE E LIMPEZA", "LIMPEZA", "ZELADORIA", "COZINHA", "REFEITORIO", "INFORMATICA", "TECNOLOGIA DA INFORMACAO",
        "RECURSOS HUMANOS", "DEPARTAMENTO PESSOAL", "QUALIDADE", "OUVIDORIA", "ARQUIVO", "SAME",
        "SEGURANCA PATRIMONIAL", "VIGILANCIA PATRIMONIAL", "JURIDICO", "MARKETING", "PATRIMONIO", "ENGENHARIA", "CAPELA",
    ];

    [GeneratedRegex(@"[^A-Z0-9]+", RegexOptions.CultureInvariant)]
    private static partial Regex Separators();

    public static SectorGroup GroupOf(string sectorName)
    {
        var name = Text(sectorName);
        if (IsSurgical(name)) return SectorGroup.Surgical;
        return StartsAny(name, SupportWords) ? SectorGroup.Support : SectorGroup.Clinical;
    }

    /// <summary>
    /// Estoque da farmácia (997 ou 998) que responde pelo consumo do setor para este produto, ou nulo quando o consumo não
    /// entra na reposição. <paramref name="ownStocks"/> são os nomes dos outros estoques vinculados ao produto.
    /// </summary>
    public static string? Destination(string sectorName, bool linkedPharmacy, bool linkedSurgical, IReadOnlyCollection<string> ownStocks) =>
        Destination(GroupOf(sectorName), sectorName, linkedPharmacy, linkedSurgical, ownStocks);

    /// <summary>O mesmo, com o grupo do setor já calculado (a reposição calcula uma vez por nome de setor).</summary>
    public static string? Destination(SectorGroup group, string sectorName, bool linkedPharmacy, bool linkedSurgical,
        IReadOnlyCollection<string> ownStocks) =>
        group switch
        {
            SectorGroup.Surgical => linkedSurgical ? Surgical : null,
            SectorGroup.Clinical => linkedPharmacy && (ownStocks.Count == 0 || !SelfSupplied(sectorName, ownStocks)) ? Pharmacy : null,
            _ => null,
        };

    /// <summary>O setor tem estoque próprio entre os informados: mesmo nome, ou mesma área (hemodiálise, CME, nutrição).</summary>
    public static bool SelfSupplied(string sectorName, IEnumerable<string> stockNames)
    {
        var sector = Text(sectorName);
        var area = Area(sector);
        return stockNames.Select(Text).Any(stock => stock == sector || area != null && Area(stock) == area);
    }

    private static bool IsSurgical(string name) =>
        name.Contains(" CENTRO CIRURG") || name.Contains(" C CIRURG") || name.Contains(" BLOCO CIRURG") ||
        name.Contains(" PARTO NORMAL") || name.Contains(" CESAR") ||
        name.Contains(" KIT") && (name.Contains(" CIRURG") || name.Contains(" PARTO") || name.Contains(" CESAR"));

    private static string? Area(string text) =>
        text.Contains(" HEMODI") ? "HEMODIALISE"
        : text.Contains(" CME ") || text.Contains(" ESTERILIZ") || text.Contains(" CENTRAL DE MATERIA") ? "CME"
        : text.Contains(" NUTRI") || text.Contains(" LACTARIO") || text.Contains(" DIETETIC") ? "NUTRICAO"
        : null;

    private static bool StartsAny(string text, IEnumerable<string> words) => words.Any(w => text.Contains(" " + w, StringComparison.Ordinal));

    private static string Text(string value) => " " + Separators().Replace(CsvReportFormat.Label(value), " ").Trim() + " ";
}
