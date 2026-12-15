using System.Text.RegularExpressions;

namespace Fiora.Services.Import;

public sealed record PositionRow(int Line, string Code, string Name, string StockCode, string Unit, string Species, string Class, string Subclass,
    decimal Minimum, decimal Maximum, decimal ReorderPoint, decimal Quantity, decimal AverageCost, decimal Value);
public sealed record PositionFile(List<PositionRow> Rows, decimal Total);

/// <summary>
/// Lê a posição de estoque (Soul MV, R_POS_EST) exportada em CSV: blocos de espécie, classe e subclasse, seguidos de uma
/// linha por produto e estoque. Confere o total de cada espécie e o total geral com a soma das linhas.
/// </summary>
public static partial class StockPositionCsvReader
{
    private static readonly string[] Columns = ["ESTOQ", "UNIDADE", "ESTMINIMO", "ESTMAXIMO", "PPEDIDO", "ESTOQUEATUAL", "CUSTOMEDIO", "VLTOTAL"];
    private const decimal Tolerance = 0.01m;

    [GeneratedRegex(@"^(\d+)\s+(\S.*)$")]
    private static partial Regex Labeled();
    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    public static async Task<PositionFile> ReadAsync(Stream stream, CancellationToken token)
    {
        using var csv = CsvReportFormat.CreateReader(stream);
        var rows = new List<PositionRow>();
        var keys = new HashSet<(string, string)>();
        string? species = null, @class = null, subclass = null;
        var header = false;
        decimal speciesSum = 0;
        decimal? total = null;
        while (await csv.ReadAsync(token))
        {
            var fields = Enumerable.Range(0, csv.FieldCount).Select(i => csv.GetString(i).Trim()).ToArray();
            if (fields.All(f => f.Length == 0)) continue;
            InvalidDataException Error(string message) => new($"Linha {csv.LineNumber}: {message}");
            if (total != null) throw Error("Conteúdo depois do total geral.");
            if (fields.Length != 11) throw Error("Estrutura inesperada para a posição de estoque (R_POS_EST).");
            var title = CsvReportFormat.Header(fields[0]);
            if (title is "ESPECIE" or "CLASSE" or "SUBCLASSE")
            {
                var label = Label(fields[2]) ?? throw Error($"{fields[0].TrimEnd(':')} sem código.");
                if (title == "ESPECIE") { species = label; @class = subclass = null; speciesSum = 0; }
                else if (title == "CLASSE") { if (species == null) throw Error("Classe antes da espécie."); @class = label; subclass = null; }
                else { if (@class == null) throw Error("Subclasse antes da classe."); subclass = label; }
                continue;
            }
            if (fields[0].Length > 0) throw Error($"Linha não reconhecida: {fields[0]}.");
            if (fields[3].Length > 0 && CsvReportFormat.Header(fields[3]) == Columns[0])
            {
                if (!fields.Skip(3).Select(CsvReportFormat.Header).SequenceEqual(Columns)) throw Error("Cabeçalho incompatível com a posição de estoque (R_POS_EST).");
                header = true;
                continue;
            }
            if (CsvReportFormat.Header(fields[1]) == "PRODUTO") continue;
            var mark = CsvReportFormat.Header(fields[2]);
            if (mark is "TOTALDAESPECIE" or "TOTALGERAL")
            {
                if (!CsvReportFormat.TryDecimal(fields[10], out var informed)) throw Error("Total inválido.");
                var sum = mark == "TOTALGERAL" ? rows.Sum(r => r.Value) : speciesSum;
                if (Math.Abs(Math.Round(sum, 2, MidpointRounding.AwayFromZero) - informed) > Tolerance)
                    throw Error($"{(mark == "TOTALGERAL" ? "Total geral" : "Total da espécie " + species)} de {informed.ToString("N2", CsvReportFormat.Culture)} não confere com a soma das linhas ({sum.ToString("N2", CsvReportFormat.Culture)}).");
                if (mark == "TOTALGERAL") total = informed;
                continue;
            }
            if (!header) throw Error("Cabeçalho da posição de estoque (R_POS_EST) não encontrado.");
            if (subclass == null) throw Error("Produto fora de uma subclasse.");
            var product = Labeled().Match(fields[2]);
            if (!product.Success) throw Error($"Produto sem código: {fields[2]}.");
            var stock = fields[3];
            if (stock.Length == 0 || !stock.All(char.IsDigit)) throw Error($"Estoque inválido: {stock}.");
            var numbers = new decimal[6];
            for (var i = 0; i < 6; i++)
                if (!CsvReportFormat.TryDecimal(fields[5 + i], out numbers[i])) throw Error($"Número inválido: {fields[5 + i]}.");
            var code = product.Groups[1].Value;
            if (!keys.Add((code, stock))) throw Error($"Produto {code} repetido no estoque {stock}.");
            rows.Add(new PositionRow((int)csv.LineNumber, code, Spaces().Replace(product.Groups[2].Value, " "), stock, fields[4], species!, @class!, subclass,
                numbers[0], numbers[1], numbers[2], numbers[3], numbers[4], numbers[5]));
            speciesSum += numbers[5];
        }
        if (total == null) throw new InvalidDataException("Total geral da posição de estoque não encontrado. Confira se o arquivo está completo.");
        if (rows.Count == 0) throw new InvalidDataException("A posição de estoque não tem produtos.");
        return new(rows, total.Value);
    }

    private static string? Label(string text)
    {
        var match = Labeled().Match(text.Trim());
        return match.Success ? match.Groups[1].Value + " " + Spaces().Replace(match.Groups[2].Value, " ") : null;
    }

    /// <summary>Nome da espécie, classe ou subclasse sem o código.</summary>
    public static string NameOf(string label) => label[(label.IndexOf(' ') + 1)..];
}
