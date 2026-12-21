using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Models;
using Fiora.Services.Documents;
using Fiora.Services.Drive;

namespace Fiora.Services.Purchasing;

/// <summary>
/// Prazo de entrega e fornecedor de cada produto, lidos do relatório de produtos confirmados da cotação. Procura o relatório na
/// pasta das cotações das SCs dos últimos 3 meses, depois da leitura das SCs, e aceita o PDF enviado pela tela. Guarda a última
/// versão por cotação. Sem relatório, o prazo fica em branco para o comprador preencher.
/// </summary>
public sealed class QuotationReportService(IDbContextFactory<AppDbContext> factory, DriveIndex index, GoogleDriveService drive, TimeProvider clock,
    ILogger<QuotationReportService> log)
{
    /// <summary>Cotações conferidas por varredura. Cada uma custa uma ou duas listagens e, se o arquivo mudou, um download.</summary>
    public const int MaxPerSweep = 40;
    /// <summary>A cotação sai depois da SC e pode ganhar outro fornecedor: a pasta é conferida de novo depois deste tempo.</summary>
    private static readonly TimeSpan Recheck = TimeSpan.FromHours(12);

    /// <summary>Confere as pastas das cotações das SCs recentes e devolve quantas cotações tiveram o prazo lido agora.</summary>
    public async Task<int> SweepAsync(CancellationToken ct)
    {
        if (index.Current is not { } snapshot || !drive.Ready) return 0;
        var now = clock.GetUtcNow();
        var since = OpenSolicitations.Since(SolicitationProgress.Day(now));
        List<(string Quotation, string FolderId)> due;
        await using (var db = await factory.CreateDbContextAsync(ct))
        {
            var folders = await (from q in db.Set<SolicitationQuotation>().AsNoTracking()
                                 join s in db.Set<PurchaseSolicitation>().AsNoTracking() on q.SolicitationId equals s.Id
                                 where q.FolderId != null && s.ClosedAt == null && s.IssuedOn >= since
                                 select new { q.Quotation, FolderId = q.FolderId! }).ToListAsync(ct);
            var read = await db.Set<QuotationReport>().AsNoTracking().ToDictionaryAsync(r => r.Quotation, r => r.ReadAt, ct);
            due = folders.DistinctBy(f => f.Quotation).Where(f => snapshot.Folders.ContainsKey(f.FolderId))
                .Where(f => !read.TryGetValue(f.Quotation, out var at) || now - at >= Recheck)
                .OrderBy(f => read.TryGetValue(f.Quotation, out var at) ? at : DateTimeOffset.MinValue).Take(MaxPerSweep)
                .Select(f => (f.Quotation, f.FolderId)).ToList();
        }
        var found = 0;
        foreach (var (quotation, folder) in due)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var file = (await index.FilesAsync(folder, quotation, ct)).Where(f => f.Signable).MaxBy(f => f.Modified);
                if (await ReadAsync(quotation, file == null ? null : new(file.Id, file.Name, file.Size, file.Modified),
                        async (id, token) => (await index.DownloadAsync(id, token)).Data, ct)) found++;
            }
            catch (DriveException ex) when (ex.Status is 404 or 403) { /* Pasta removida ou sem acesso: tenta de novo no próximo índice. */ }
        }
        if (found > 0) log.LogInformation("Google Drive: prazos lidos de {Count} cotação(ões).", found);
        return found;
    }

    /// <summary>Lê o relatório da cotação se ele mudou desde a última leitura. Verdadeiro quando há prazos novos guardados.</summary>
    public async Task<bool> ReadAsync(string quotation, PurchaseSolicitationService.FolderFile? file, Func<string, CancellationToken, Task<byte[]>> download,
        CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var row = await db.Set<QuotationReport>().Include(r => r.Offers).SingleOrDefaultAsync(r => r.Quotation == quotation, ct);
        if (row != null && (file == null || row.FileId == file.Id && row.FileModified == file.Modified))
        {
            // Nada novo na pasta: o que já foi lido, ou enviado à mão, continua valendo.
            row.ReadAt = clock.GetUtcNow();
            await db.SaveChangesAsync(ct);
            return false;
        }
        if (row == null) db.Add(row = new QuotationReport { Quotation = quotation });
        QuotationReportRead? read = null;
        string? error = null;
        if (file == null) error = "O relatório de produtos confirmados ainda não está na pasta da cotação.";
        else
        {
            try { read = QuotationReportPdf.Read(await download(file.Id, ct)); }
            catch (Exception ex) when (ex is SupportingPdfException or DriveException { Status: 404 or 403 or 413 or 415 }) { error = ex.Message; }
            if (read == null) error ??= "Não reconheci o relatório de produtos confirmados neste PDF.";
            else if (read.Quotation != quotation) (read, error) = (null, "O relatório da pasta é de outra cotação.");
        }
        Store(row, read, file?.Id, file?.Name, file?.Modified, error);
        await db.SaveChangesAsync(ct);
        return read is { Items.Length: > 0 };
    }

    /// <summary>Relatório enviado pela tela, para quando o Drive não está conectado ou o arquivo está fora da pasta.</summary>
    public async Task<SolicitationImport> ImportAsync(QuotationReportRead read, string? quotation, string fileName, CancellationToken ct)
    {
        if (quotation != null && quotation != read.Quotation)
            throw new SupportingPdfException(400, $"Este relatório é da cotação {read.Quotation}, não da {quotation}.");
        if (read.Items.Length == 0) throw new SupportingPdfException(422, $"Não encontrei produtos confirmados no relatório da cotação {read.Quotation}.");
        await using var db = await factory.CreateDbContextAsync(ct);
        var row = await db.Set<QuotationReport>().Include(r => r.Offers).SingleOrDefaultAsync(r => r.Quotation == read.Quotation, ct);
        if (row == null) db.Add(row = new QuotationReport { Quotation = read.Quotation });
        Store(row, read, null, fileName, null, null);
        await db.SaveChangesAsync(ct);
        var number = read.Solicitation;
        var known = number != null && await db.Set<PurchaseSolicitation>().AnyAsync(s => s.Number == number, ct)
            || await db.Set<SolicitationQuotation>().AnyAsync(q => q.Quotation == read.Quotation, ct);
        var terms = read.Items.Count(i => i.TermDays != null && i.ConfirmedOn != null);
        return new(0, 0, number == null ? [] : [number], $"Cotação {read.Quotation} lida: {read.Items.Length} produto(s), {terms} com prazo de entrega." +
            (known ? "" : " A SC dela ainda não está no Fiora: envie o PDF da SC para ligar as duas."));
    }

    private void Store(QuotationReport row, QuotationReportRead? read, string? fileId, string? fileName, DateTimeOffset? modified, string? error)
    {
        row.SolicitationNumber = read?.Solicitation;
        row.FileId = fileId;
        row.FileName = Cut(fileName, 255);
        row.FileModified = modified;
        row.Error = Cut(error, 300);
        row.ReadAt = clock.GetUtcNow();
        row.Offers.Clear();
        row.Offers.AddRange((read?.Items ?? []).Select(i => new QuotationOffer
        {
            Quotation = row.Quotation, Code = i.Code, Supplier = Cut(i.Supplier, 255), SupplierCnpj = Cut(i.Cnpj, 14),
            Quantity = i.Quantity, UnitPrice = i.UnitPrice, ConfirmedOn = i.ConfirmedOn, TermDays = i.TermDays,
        }));
    }

    private static string? Cut(string? value, int max) => value?.Length > max ? value[..max] : value;
}
