using System.Globalization;
using Fiora.Domain.Entities;

namespace Fiora.Services.Import;

internal static class StockEntryCsvReader
{
    internal sealed record Row(string Code, StockEntry Entry);
    private static readonly string[] Header =
        ["DTENTRADA", "CTD", "PRODUTO", "UNIDADE", "FORNECEDOR", "NOTAFISCAL", "SETOR", "CUSTOMEDIO", "VLUNITARIO", "QTDENTRADA", "VLTOTAL"];

    public static async Task<List<Row>> ReadAsync(Stream stream, DateOnly month, CancellationToken token)
    {
        using var csv = CsvReportFormat.CreateReader(stream);
        var rows = new List<Row>();
        int width = 0;
        decimal? reportedTotal = null;
        while (await csv.ReadAsync(token))
        {
            token.ThrowIfCancellationRequested();
            var fields = Enumerable.Range(0, csv.FieldCount).Select(i => csv.GetString(i).Trim()).ToArray();
            var values = fields.Where(s => s.Length > 0).ToArray();
            if (values.Length == 0) continue;
            InvalidDataException Error(string message) => new($"Linha {csv.LineNumber}: {message}");

            if (CsvReportFormat.Header(fields[0]) == Header[0])
            {
                if (!values.Select(CsvReportFormat.Header).SequenceEqual(Header) || fields.Length is not (11 or 18 or 20))
                    throw Error("Cabeçalho incompatível com o resumo de entradas.");
                width = fields.Length;
                continue;
            }
            if (width == 0) throw Error("Cabeçalho do relatório R_RESUMO_ENTRADA não encontrado.");
            if (values.Length == 1 && (values[0] == "SUPRI-01-283" || values[0].StartsWith("*C.T.D:") ||
                values[0].StartsWith("*As Entradas de Produtos"))) continue;
            if (values[0] == "Total Geral:")
            {
                if (reportedTotal.HasValue || values.Length != 2 || !CsvReportFormat.TryDecimal(values[1], out var total))
                    throw Error("Total geral inválido.");
                reportedTotal = total;
                continue;
            }
            if (reportedTotal.HasValue || fields.Length != width) throw Error("Estrutura de movimentação inesperada.");

            // O Soul MV quebra descrições e fornecedores entre páginas, depois do próximo cabeçalho.
            if (width != 11 && fields[0] == "" && rows.Count > 0 &&
                fields.Where((_, i) => i != 2 && i != 5).All(s => s.Length == 0))
            {
                var previous = rows[^1].Entry;
                previous.ProductDescription = (previous.ProductDescription + " " + fields[2]).Trim();
                previous.Supplier = (previous.Supplier + " " + fields[5]).Trim();
                continue;
            }
            if (!DateOnly.TryParseExact(fields[0], "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                throw Error("Dt Entrada inválida. Use dd/MM/aaaa.");
            if (date.Year != month.Year || date.Month != month.Month)
                throw Error($"Dt Entrada {date:dd/MM/yyyy} fora da competência selecionada ({month:MM/yyyy}).");

            // As células de dados das páginas exportadas estão deslocadas em relação aos títulos.
            string[] data = width == 11 ? fields : [fields[0], fields[1], fields[2], fields[4], fields[5], fields[6],
                fields[8], fields[11], fields[13], fields[width == 20 ? 16 : 15], fields[^1]];
            var product = data[2].Split(" - ", 2, StringSplitOptions.TrimEntries);
            if (product.Length != 2 || product[0].Length is 0 or > 50 || !product[0].All(char.IsAsciiDigit) ||
                product[1].Length == 0 || data[3].Length == 0)
                throw Error("Produto sem código, descrição ou unidade válida.");
            decimal Number(int index, string label) => CsvReportFormat.TryDecimal(data[index], out var n) ? n :
                throw Error($"{label} inválido para o produto {product[0]}.");
            rows.Add(new(product[0], new StockEntry
            {
                EntryDate = date, DocumentTypeCode = data[1], ProductDescription = product[1], Unit = data[3],
                Supplier = data[4], InvoiceNumber = data[5].Length == 0 ? null : data[5], Sector = data[6],
                AverageCost = Number(7, "Custo médio"), UnitPrice = Number(8, "Valor unitário"),
                Quantity = Number(9, "Quantidade de entrada"), TotalValue = Number(10, "Valor total")
            }));
        }
        if (rows.Count == 0) throw new InvalidDataException("O relatório não contém movimentações de entrada.");
        if (reportedTotal is { } expected && rows.Sum(r => r.Entry.TotalValue) != expected)
            throw new InvalidDataException("A soma dos valores das entradas diverge do total geral do relatório.");
        return rows;
    }
}
