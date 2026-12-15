using System.Globalization;

namespace Fiora.Services.Import;

/// <summary>
/// Lê o espelho de estoque (Soul MV, R_CONF_LOTE) exportado em CSV. Diferente do PDF, o CSV traz também as linhas
/// de produtos sem controle de lote e os lotes sem dígito, que o parser do PDF não consegue separar do ruído.
/// </summary>
public static class StockMirrorCsvReader
{
    private static readonly string[] Header =
        ["PRODUTO", "", "UNIDADE", "ESTOQUEATUAL", "", "LOTE", "", "VALIDADE", "", "EST", "", "QTKIT", "", "ENDERECO", "", "QUANTIDADE", "", "QTDIG", "FABRICANTE"];
    // Os valores ficam uma coluna à direita dos títulos, exceto código, descrição e unidade.
    private const int Code = 0, Name = 1, Unit = 2, Total = 4, Batch = 6, Validity = 8, Location = 10, Quantity = 16;

    public static async Task<List<ProductStock>> ReadAsync(Stream stream, CancellationToken token)
    {
        using var csv = CsvReportFormat.CreateReader(stream);
        var products = new List<ProductStock>();
        var totals = new Dictionary<ProductStock, decimal>();
        var header = false;
        ProductStock? current = null;
        while (await csv.ReadAsync(token))
        {
            var fields = Enumerable.Range(0, csv.FieldCount).Select(i => csv.GetString(i).Trim()).ToArray();
            if (fields.All(f => f.Length == 0)) continue;
            InvalidDataException Error(string message) => new($"Linha {csv.LineNumber}: {message}");
            if (CsvReportFormat.Header(fields[0]) == Header[0])
            {
                if (!fields.Select(CsvReportFormat.Header).SequenceEqual(Header))
                    throw Error("Cabeçalho incompatível com o espelho de estoque (R_CONF_LOTE).");
                header = true;
                continue;
            }
            if (!header) throw Error("Cabeçalho do relatório R_CONF_LOTE não encontrado.");
            if (fields.Length != Header.Length) throw Error("Estrutura do espelho inesperada.");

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
        // O estoque atual do produto é a soma dos lotes em todos os estoques: a diferença indica leitura incompleta.
        if (products.FirstOrDefault(p => p.TotalStock != totals[p]) is { } wrong)
            throw new InvalidDataException($"Produto {wrong.Code}: o estoque atual não confere com a soma dos lotes.");
        return products;
    }
}
