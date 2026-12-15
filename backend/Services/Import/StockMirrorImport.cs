using Fiora.Infrastructure.Json;

namespace Fiora.Services.Import;

public sealed class StockMirrorImport(PdfParserService parser, PdfStorageService storage)
{
    public const int MaximumBytes = 10 * 1024 * 1024;

    public async Task<int> ImportAsync(Stream content, string fileName, CancellationToken token = default)
    {
        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        if (extension == ".csv") return await ImportCsvAsync(content, token);
        if (extension != ".pdf")
            throw new InvalidDataException("Selecione o espelho de estoque (R_CONF_LOTE) em CSV ou PDF.");
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        try
        {
            await using (var target = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                var buffer = new byte[81920];
                int read;
                while ((read = await content.ReadAsync(buffer, token)) > 0)
                {
                    if (target.Length + read > MaximumBytes) throw new InvalidDataException("O limite do arquivo é 10 MB.");
                    await target.WriteAsync(buffer.AsMemory(0, read), token);
                }
            }
            var validation = parser.ValidateStockMirrorPdf(path);
            if (!validation.IsValid) throw new InvalidDataException(validation.Message);
            var products = parser.ParseProducts(path);
            token.ThrowIfCancellationRequested();
            await storage.SaveAsync(products);
            return products.Count;
        }
        finally { File.Delete(path); }
    }

    /// <summary>O CSV traz os produtos sem controle de lote, que o PDF omite; é o formato recomendado.</summary>
    private async Task<int> ImportCsvAsync(Stream content, CancellationToken token)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await content.ReadAsync(chunk, token)) > 0)
        {
            if (buffer.Length + read > MaximumBytes) throw new InvalidDataException("O limite do arquivo é 10 MB.");
            buffer.Write(chunk, 0, read);
        }
        buffer.Position = 0;
        List<ProductStock> products;
        try { products = await StockMirrorCsvReader.ReadAsync(buffer, token); }
        catch (Exception error) when (error is not (InvalidDataException or OperationCanceledException))
        {
            throw new InvalidDataException("O arquivo não pôde ser lido como o CSV do espelho de estoque (R_CONF_LOTE).");
        }
        token.ThrowIfCancellationRequested();
        await storage.SaveAsync(products);
        return products.Count;
    }
}
