using System.Globalization;

namespace Fiora.Services.Import;

/// <summary>
/// Lê o espelho de estoque (Soul MV, R_CONF_LOTE) exportado em CSV. Diferente do PDF, o CSV traz também as linhas
/// de produtos sem controle de lote e os lotes sem dígito, que o parser do PDF não consegue separar do ruído.
/// </summary>
/// <summary>Produto cujo estoque atual ficou um pouco acima da soma dos lotes, dentro da tolerância.</summary>
public sealed record StockMirrorDifference(string Code, string Name, decimal Informed, decimal Batches);

public static class StockMirrorCsvReader
{
    /// <summary>
    /// O Soul MV às vezes informa um estoque atual 1 ou 2 unidades acima da soma dos lotes listados. Essa folga é aceita
    /// com aviso; uma leitura desalinhada produz diferenças maiores ou lotes acima do estoque, que continuam recusadas.
    /// </summary>
    public const decimal ToleranceUnits = 2m, ToleranceShare = 0.01m;

    private static readonly string[] Header =
        ["PRODUTO", "", "UNIDADE", "ESTOQUEATUAL", "", "LOTE", "", "VALIDADE", "", "EST", "", "QTKIT", "", "ENDERECO", "", "QUANTIDADE", "", "QTDIG", "FABRICANTE"];
    // Os valores ficam uma coluna à direita dos títulos, exceto código, descrição e unidade.
    private const int Code = 0, Name = 1, Unit = 2, Total = 4, Batch = 6, Validity = 8, Location = 10, Quantity = 16;

    public static async Task<List<ProductStock>> ReadAsync(Stream stream, CancellationToken token, ICollection<StockMirrorDifference>? differences = null)
    {
        using var csv = CsvReportFormat.CreateReader(stream);
        var products = new List<ProductStock>();
        var totals = new Dictionary<ProductStock, decimal>();
        // Posição de cada coluna canônica na página atual: o Soul MV omite colunas vazias da página.
        int[]? columns = null;
        var width = 0;
        ProductStock? current = null;
        while (await csv.ReadAsync(token))
        {
            var fields = Enumerable.Range(0, csv.FieldCount).Select(i => csv.GetString(i).Trim()).ToArray();
            if (fields.All(f => f.Length == 0)) continue;
            InvalidDataException Error(string message) => new($"Linha {csv.LineNumber}: {message}");
            if (CsvReportFormat.Header(fields[0]) == Header[0])
            {
                columns = Align(fields.Select(CsvReportFormat.Header).ToArray())
                    ?? throw Error("Cabeçalho incompatível com o espelho de estoque (R_CONF_LOTE).");
                width = fields.Length;
                continue;
            }
            if (columns is null) throw Error("Cabeçalho do relatório R_CONF_LOTE não encontrado.");
            if (fields.Length != width) throw Error("Estrutura do espelho inesperada.");
            var page = fields;
            fields = columns.Select(i => i < 0 ? "" : page[i]).ToArray();

            var code = fields[Code];
            if (code.Length > 0)
            {
                if (!code.All(char.IsDigit)) throw Error($"Código de produto inválido: {code}.");
                // Na quebra de página o Soul MV repete o código com o restante da descrição.
                if (current?.Code == code)
                {
                    current.Name = (current.Name + " " + fields[Name]).Trim();
                    if (fields[Unit].Length > 0 && current.Unit.Length == 0) current.Unit = fields[Unit];
                }
                else
                {
                    if (products.Any(p => p.Code == code)) throw Error($"Produto {code} repetido fora da quebra de página.");
                    if (!CsvReportFormat.TryDecimal(fields[Total], out var total)) throw Error("Estoque atual inválido.");
                    current = new ProductStock { Code = code, Name = fields[Name], Unit = fields[Unit], TotalStock = total };
                    products.Add(current);
                    totals[current] = 0;
                }
            }
            if (fields[Location].Length == 0)
            {
                if (fields[Batch].Length > 0 || fields[Quantity].Length > 0) throw Error("Lote sem estoque.");
                continue;
            }
            if (current is null) throw Error("Lote sem produto.");
            if (!CsvReportFormat.TryDecimal(fields[Quantity], out var quantity)) throw Error("Quantidade inválida.");
            DateTime? validity = null;
            if (fields[Validity].Length > 0)
            {
                if (!DateTime.TryParseExact(fields[Validity], "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                    throw Error("Validade inválida. Use dd/MM/aaaa.");
                validity = date;
            }
            var lot = current.Batches.FirstOrDefault(b => b.Batch == fields[Batch]);
            if (lot is null)
            {
                lot = new BatchStock { Batch = fields[Batch], Validity = validity };
                current.Batches.Add(lot);
            }
            // O Soul MV pode listar o mesmo lote com duas validades: vale a mais próxima.
            else if (validity < lot.Validity) lot.Validity = validity;
            lot.Locations.Add(new StockLocation { LocationId = fields[Location], Quantity = quantity });
            totals[current] += quantity;
        }
        if (products.Count == 0) throw new InvalidDataException("O espelho de estoque não possui itens válidos para importação.");
        // O estoque atual do produto é a soma dos lotes em todos os estoques: a diferença indica leitura incompleta,
        // salvo a pequena folga do próprio Soul MV (ver ToleranceUnits), que vale a soma dos lotes e gera aviso.
        foreach (var product in products)
        {
            var gap = product.TotalStock - totals[product];
            if (gap == 0) continue;
            if (gap < 0 || gap > Math.Max(ToleranceUnits, product.TotalStock * ToleranceShare))
                throw new InvalidDataException(
                    $"Produto {product.Code}: o estoque atual ({Number(product.TotalStock)}) não confere com a soma dos lotes ({Number(totals[product])}).");
            differences?.Add(new StockMirrorDifference(product.Code, product.Name, product.TotalStock, totals[product]));
            product.TotalStock = totals[product];
        }
        return products;
    }

    private static string Number(decimal value) => value.ToString("#,0.###", CsvReportFormat.Culture);

    /// <summary>
    /// Casa o cabeçalho de uma página com o canônico. Numa página em que uma coluna sem título ficou vazia
    /// (por exemplo, a da descrição quando só há continuação de produto), o Soul MV a omite do cabeçalho e das linhas.
    /// Só colunas sem título podem faltar; devolve null se os títulos não conferem.
    /// </summary>
    private static int[]? Align(string[] titles)
    {
        var map = new int[Header.Length];
        var next = 0;
        for (var i = 0; i < Header.Length; i++)
        {
            if (next < titles.Length && titles[next] == Header[i]) map[i] = next++;
            else if (Header[i].Length == 0) map[i] = -1;
            else return null;
        }
        return next == titles.Length ? map : null;
    }
}
