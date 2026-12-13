using Fiora.Infrastructure.Json;

namespace Fiora.Services.Import;

public sealed class StockMirrorImport(PdfParserService parser, PdfStorageService storage)
{
    public const int MaximumBytes = 10 * 1024 * 1024;

    public async Task<int> ImportAsync(Stream content, string fileName, CancellationToken token = default)
    {
        if (!string.Equals(Path.GetExtension(fileName), ".pdf", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Selecione o espelho de estoque em PDF.");
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        try
        {
            await using (var target = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                var buffer = new byte[81920];
                int read;
                while ((read = await content.ReadAsync(buffer, token)) > 0)
                {
                    if (target.Length + read > MaximumBytes) throw new InvalidDataException("O limite do PDF é 10 MB.");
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
}
