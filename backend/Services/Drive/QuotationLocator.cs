using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Services.Tracking;

namespace Fiora.Services.Drive;

public sealed record QuotationLinkView(
    [property: Required] string Quotation,
    [property: Required] string FolderId,
    [property: Required] string FolderName,
    [property: Required] string FolderPath,
    [property: Required] string FolderUrl,
    string? ReportFileId,
    string? ReportFileName,
    [property: Required] string Source,
    string? ConfirmedBy,
    [property: Required] DateTimeOffset ConfirmedAt);

/// <summary>
/// Liga cotações às pastas do Google Drive e marca o documento da cotação como localizado na Central.
/// O vínculo automático exige uma única pasta com "ID &lt;número&gt;" no nome e o relatório de produtos confirmados nela.
/// </summary>
public sealed class QuotationLocator(IDbContextFactory<AppDbContext> factory, DriveIndex index, InvoiceRegister register,
    InvoiceRules rules, TrackingClock clock, TrackingCache cache, ILogger<QuotationLocator> log)
{
    public const string Located = "Localizada", Automatic = "Automático", Manual = "Manual";
    private const int MaxPerRun = 60;

    public static QuotationLinkView View(string quotation, QuotationDriveLink link) => new(quotation, link.FolderId, link.FolderName,
        link.FolderPath, QuotationFolders.FolderUrl(link.FolderId), link.ReportFileId, link.ReportFileName, link.Source,
        link.ConfirmedBy, link.ConfirmedAt);

    public async Task<QuotationLinkView?> LinkedAsync(string quotation, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var row = await (from q in db.Quotations.AsNoTracking()
                         join l in db.Set<QuotationDriveLink>().AsNoTracking() on q.Id equals l.QuotationId
                         where q.QuotationNumber == quotation
                         select l).SingleOrDefaultAsync(ct);
        return row == null ? null : View(quotation, row);
    }

    /// <summary>Procura as pastas das cotações pendentes. Uma consulta de arquivos por cotação, no máximo <see cref="MaxPerRun"/>.</summary>
    public async Task<int> RunAsync(CancellationToken ct)
    {
        if (index.Current == null) return 0;
        await using var db = await factory.CreateDbContextAsync(ct);
        var pending = await db.Danfes.AsNoTracking()
            .Where(n => n.QuotationId != null && n.Paid == null && (n.QuoteState == null || n.QuoteState != Located) &&
                n.TrelloStage != TrelloFlow.Analysis && n.TrelloStage != TrelloFlow.Paid)
            .Select(n => new { n.QuotationId, n.Quotation!.QuotationNumber })
            .Distinct().OrderByDescending(n => n.QuotationId).Take(MaxPerRun).ToListAsync(ct);
        var marked = 0;
        foreach (var item in pending)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var link = await db.Set<QuotationDriveLink>().AsNoTracking().SingleOrDefaultAsync(l => l.QuotationId == item.QuotationId, ct)
                    ?? await DiscoverAsync(item.QuotationId!.Value, item.QuotationNumber, ct);
                if (link != null) marked += await MarkAsync(item.QuotationId!.Value, link, "Fiora", ct);
            }
            catch (DriveException ex) when (ex.Status is 404 or 403)
            { /* Pasta removida ou sem acesso: a cotação continua pendente. */ }
        }
        if (marked > 0) log.LogInformation("Google Drive: {Count} nota(s) com a cotação localizada.", marked);
        return marked;
    }

    private async Task<QuotationDriveLink?> DiscoverAsync(int quotationId, string number, CancellationToken ct)
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(number, "^[0-9]{7}$")) return null;
        var folders = index.Find(number);
        if (folders.Length != 1 || !folders[0].Strong) return null;
        var files = await index.FilesAsync(folders[0].Id, number, ct);
        var report = files.FirstOrDefault(f => f.Signable);
        if (report == null) return null;
        return await SaveAsync(quotationId, folders[0], report, Automatic, null, ct);
    }

    /// <summary>Confirma a pasta escolhida por uma pessoa. Substitui um vínculo anterior da mesma cotação.</summary>
    public async Task<QuotationLinkView> LinkAsync(string number, string folderId, string actor, CancellationToken ct)
    {
        var folder = index.Folder(folderId);
        var files = await index.FilesAsync(folderId, number, ct);
        var report = files.FirstOrDefault(f => f.Signable);
        await using var db = await factory.CreateDbContextAsync(ct);
        var quotation = await db.Quotations.SingleOrDefaultAsync(q => q.QuotationNumber == number, ct);
        if (quotation == null)
        {
            quotation = new Quotation { QuotationNumber = number };
            db.Quotations.Add(quotation);
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateException)
            {
                db.ChangeTracker.Clear();
                quotation = await db.Quotations.SingleAsync(q => q.QuotationNumber == number, ct);
            }
        }
        var link = await SaveAsync(quotation.Id, folder, report, Manual, actor, ct);
        await MarkAsync(quotation.Id, link, actor, ct);
        return View(number, link);
    }

    private async Task<QuotationDriveLink> SaveAsync(int quotationId, Models.DriveFolderMatch folder, Models.DriveFileView? report,
        string source, string? actor, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var link = await db.Set<QuotationDriveLink>().SingleOrDefaultAsync(l => l.QuotationId == quotationId, ct);
        if (link == null)
        {
            link = new QuotationDriveLink { QuotationId = quotationId };
            db.Add(link);
        }
        link.FolderId = folder.Id;
        link.FolderName = Cut(folder.Name, 255);
        link.FolderPath = Cut(folder.Path, 1024);
        link.ReportFileId = report?.Id;
        link.ReportFileName = report == null ? null : Cut(report.Name, 255);
        link.Source = source;
        link.ConfirmedBy = actor == null ? null : Cut(actor, 256);
        link.ConfirmedAt = clock.Now;
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) when (link.Id == 0)
        {
            // Outra execução gravou o vínculo da mesma cotação primeiro.
            db.ChangeTracker.Clear();
            link = await db.Set<QuotationDriveLink>().AsNoTracking().SingleAsync(l => l.QuotationId == quotationId, ct);
        }
        return link;
    }

    private static string Cut(string value, int max) => value.Length > max ? value[..max] : value;

    /// <summary>Marca como localizada a cotação das notas ainda em acompanhamento.</summary>
    private async Task<int> MarkAsync(int quotationId, QuotationDriveLink link, string actor, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var notes = await InvoiceRegister.Full(db).Where(n => n.QuotationId == quotationId && n.Paid == null &&
                (n.QuoteState == null || n.QuoteState != Located) &&
                n.TrelloStage != TrelloFlow.Analysis && n.TrelloStage != TrelloFlow.Paid)
            .ToListAsync(ct);
        foreach (var n in notes)
        {
            var before = n.QuoteState ?? "Não verificada";
            n.QuoteState = Located;
            if (n.Issues.SingleOrDefault(i => i.Kind == "Cotação") is { } issue) issue.Reviewed = false;
            clock.Log(n, "Documento", $"{before} → {Located} · Pasta {link.FolderName}", actor, "Google Drive");
            n.Revision++;
            rules.Evaluate(n, register.Facts(n));
        }
        if (notes.Count == 0) return 0;
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return 0; }
        cache.Invalidate();
        return notes.Count;
    }
}
