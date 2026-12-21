using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Models;
using Fiora.Models.Purchasing;
using Fiora.Services.Documents;
using Fiora.Services.Drive;
using Fiora.Services.Tracking;
using Fiora.Services.Implementatios;
using Fiora.Services.Interfaces;

namespace Fiora.Services.Purchasing;

public sealed record SolicitationLineView(
    [property: Required] int Id,
    [property: Required] int Position,
    [property: Required] string Code,
    [property: Required] string Description,
    [property: Required] string Unit,
    [property: Required] decimal Quantity,
    [property: Required] decimal Delivered,
    [property: Required] decimal Missing,
    [property: Required] bool Pending,
    string? Abc,
    string? LastSupplier,
    decimal? LastPrice,
    DateOnly? LastPurchaseOn);

public sealed record SolicitationInvoiceView(
    [property: Required] string Number,
    [property: Required] string Supplier,
    [property: Required] DateTimeOffset CheckedAt,
    [property: Required] int Items,
    [property: Required] int Outside);

public sealed record SolicitationView(
    [property: Required] int Id,
    [property: Required] string Number,
    string? Quotation,
    DateOnly? IssuedOn,
    string? Requester,
    string? Reason,
    string? MvStatus,
    DateOnly? Deadline,
    decimal? Total,
    [property: Required] string Source,
    [property: Required] string FileName,
    string? FileUrl,
    string? FolderName,
    string? Warning,
    [property: Required] DateTimeOffset ReadAt,
    [property: Required] string Status,
    [property: Required] bool Closed,
    [property: Required] SolicitationLineView[] Lines,
    [property: Required] SolicitationInvoiceView[] Invoices);

public sealed record SolicitationScanStatus(
    [property: Required] bool DriveReady,
    [property: Required] int Folders,
    [property: Required] int Scanned,
    DateTimeOffset? LastScan);

public sealed record SolicitationOverview(
    [property: Required] SolicitationView[] Solicitations,
    [property: Required] int Total,
    [property: Required] SolicitationScanStatus Scan,
    [property: Required] bool Editable);

public sealed record SolicitationImport(
    [property: Required] int Read,
    [property: Required] int Folders,
    [property: Required] string[] Numbers,
    [property: Required] string Message);

public sealed record SolicitationCheckInput(
    [Required, StringLength(44, MinimumLength = 44)] string Key,
    [RegularExpression("^[0-9]{7}$")] string? Quotation,
    [Required, StringLength(8 * 1024 * 1024)] string Xml);

public sealed record SolicitationCheckResult(
    [property: Required] string Status,
    [property: Required] string Message,
    [property: Required] string[] Solicitations,
    [property: Required] CheckFinding[] Findings,
    [property: Required] CheckFinding[] Waiting,
    [property: Required] int Matched,
    [property: Required] string Block);

/// <summary>
/// Solicitações de compra do Soul MV guardadas no Fiora. Lê o R_SOL_COM das pastas de cotação do Google Drive
/// (varredura incremental depois de cada índice, ou sob demanda na captura) ou de um PDF enviado, e confere
/// as NFs que chegam pela cotação contra o que foi solicitado. O Fiora não altera nada no Drive.
/// </summary>
public sealed class PurchaseSolicitationService(IDbContextFactory<AppDbContext> factory, DriveIndex index, GoogleDriveService drive,
    TimeProvider clock, ILogger<PurchaseSolicitationService> log)
{
    public const string FromDrive = "Google Drive", FromFile = "Arquivo";
    public const string Open = "Aberta", Partial = "Parcial", Delivered = "Entregue", Closed = "Encerrada";
    /// <summary>Pastas lidas por varredura. Uma pasta custa uma ou duas listagens e um download por solicitação.</summary>
    public const int MaxPerSweep = 40;
    private static readonly TimeSpan Retry = TimeSpan.FromHours(24);
    private const long MaxGuess = 5 * 1024 * 1024;

    // ------------------------------------------------------------------ leitura dos arquivos

    /// <summary>Lê as solicitações de uma pasta de cotação. Arquivos já lidos na mesma versão são pulados.</summary>
    public async Task<SolicitationImport> ScanFolderAsync(string folderId, string quotation, string actor, CancellationToken ct)
    {
        var folder = index.Folder(folderId);
        var files = await index.FilesAsync(folderId, quotation, ct);
        var pdf = files.Where(f => f.MimeType == "application/pdf" || f.Name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)).ToArray();
        var named = pdf.Where(f => f.Kind == "Pedido de compras").ToArray();
        // Sem arquivo com nome de solicitação, tenta os PDFs não classificados, que só viram solicitação se o leitor reconhecer.
        var candidates = named.Length > 0 ? named : pdf.Where(f => f.Kind == "Outro documento" && (f.Size ?? 0) <= MaxGuess).Take(3).ToArray();
        await using var db = await factory.CreateDbContextAsync(ct);
        var known = await db.Set<PurchaseSolicitation>().AsNoTracking().Where(s => s.FolderId == folderId)
            .Select(s => new { s.FileId, s.FileModified, s.Number }).ToListAsync(ct);
        var numbers = new List<string>();
        string? error = null;
        foreach (var file in candidates)
        {
            var same = known.Where(k => k.FileId == file.Id && k.FileModified == file.Modified).Select(k => k.Number).ToArray();
            if (same.Length > 0) { numbers.AddRange(same); continue; }
            try
            {
                var (item, data) = await index.DownloadAsync(file.Id, ct);
                var read = SolicitationPdf.Read(data, file.Name);
                foreach (var s in read)
                    numbers.Add(await SaveAsync(s, quotation, FromDrive, file.Id, GoogleDriveService.FileName(item), file.Modified, folderId,
                        folder.Name, actor, ct));
                if (read.Length == 0 && named.Length > 0) error = $"{file.Name}: nenhuma solicitação reconhecida.";
            }
            catch (SupportingPdfException ex) { error = $"{file.Name}: {ex.Message}"; }
        }
        db.ChangeTracker.Clear();
        var scan = await db.Set<SolicitationFolderScan>().SingleOrDefaultAsync(s => s.FolderId == folderId, ct);
        if (scan == null) db.Add(scan = new SolicitationFolderScan { FolderId = folderId });
        scan.Quotation = quotation;
        scan.ScannedAt = clock.GetUtcNow();
        scan.Found = numbers.Distinct().Count();
        scan.Error = error is { Length: > 300 } ? error[..300] : error;
        await db.SaveChangesAsync(ct);
        var distinct = numbers.Distinct().ToArray();
        return new(distinct.Length, 1, distinct, distinct.Length == 0
            ? error ?? "Nenhuma solicitação de compra encontrada na pasta da cotação."
            : $"{(distinct.Length == 1 ? "Solicitação" : "Solicitações")} {string.Join(", ", distinct)} lida(s) da pasta {folder.Name}.");
    }

    /// <summary>PDF enviado pela tela, para quando o Drive não está conectado ou o arquivo está fora da pasta.</summary>
    public async Task<SolicitationImport> ImportFileAsync(byte[] data, string fileName, string? quotation, string actor, CancellationToken ct)
    {
        if (quotation != null && !Regex.IsMatch(quotation, "^[0-9]{7}$")) throw new SupportingPdfException(400, "Informe a cotação com sete dígitos.");
        var read = SolicitationPdf.Read(data, fileName);
        if (read.Length == 0)
            throw new SupportingPdfException(422, "Não reconheci uma solicitação de compra neste PDF. Confira se é o relatório do Soul MV com os itens.");
        if (quotation == null && read.Any(r => r.Quotation == null))
            throw new SupportingPdfException(400, "Informe a cotação: o relatório do Soul MV não a traz, e é por ela que a NF encontra a solicitação.");
        var name = Path.GetFileName(fileName);
        var numbers = new List<string>();
        foreach (var s in read)
            numbers.Add(await SaveAsync(s, quotation, FromFile, null, name.Length > 255 ? name[..255] : name, null, null, null, actor, ct));
        return new(numbers.Count, 0, numbers.ToArray(), $"{(numbers.Count == 1 ? "Solicitação" : "Solicitações")} {string.Join(", ", numbers)} guardada(s).");
    }

    /// <summary>
    /// Grava ou atualiza pelo número. Linhas são casadas por código e unidade para não perder as entregas já conferidas.
    /// A cotação do nome da pasta prevalece sobre a lida no PDF.
    /// </summary>
    private async Task<string> SaveAsync(SolicitationRead read, string? quotation, string source, string? fileId, string fileName,
        DateTimeOffset? modified, string? folderId, string? folderName, string actor, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var row = await db.Set<PurchaseSolicitation>().Include(s => s.Lines).SingleOrDefaultAsync(s => s.Number == read.Number, ct);
        if (row == null) db.Add(row = new PurchaseSolicitation { Number = read.Number });
        row.Quotation = quotation ?? read.Quotation ?? row.Quotation;
        row.IssuedOn = read.IssuedOn ?? row.IssuedOn;
        row.Requester = Cut(read.Requester, 255);
        row.Reason = Cut(read.Reason, 120);
        row.MvStatus = Cut(read.MvStatus, 60);
        row.Deadline = read.Deadline;
        row.Total = read.Total is decimal total && total < 10000000000000000m ? decimal.Round(total, 2) : null;
        row.Source = source;
        row.FileId = fileId;
        row.FileName = Cut(fileName, 255)!;
        row.FileModified = modified;
        row.FolderId = folderId ?? row.FolderId;
        row.FolderName = Cut(folderName, 255) ?? row.FolderName;
        row.Pages = read.Pages;
        row.Warning = Cut(read.Warning, 500);
        row.ReadBy = Cut(actor, 256)!;
        row.ReadAt = clock.GetUtcNow();
        var kept = new HashSet<PurchaseSolicitationLine>();
        foreach (var item in read.Items)
        {
            var line = row.Lines.FirstOrDefault(l => !kept.Contains(l) && l.Code == item.Code && l.Unit == Cut(item.Unit, 60));
            if (line == null) row.Lines.Add(line = new PurchaseSolicitationLine());
            kept.Add(line);
            line.Code = Cut(item.Code, 20)!;
            line.Description = Cut(item.Description, 500)!;
            line.Unit = Cut(item.Unit, 60)!;
            line.Quantity = decimal.Round(item.Quantity, 3);
            line.Abc = item.Abc;
            line.LastSupplier = Cut(item.LastSupplier, 255);
            line.LastPrice = item.LastPrice is decimal price ? decimal.Round(price, 4) : null;
            line.LastPurchaseOn = item.LastPurchaseOn;
        }
        foreach (var gone in row.Lines.Where(l => !kept.Contains(l)).ToList()) row.Lines.Remove(gone);
        // Posição única por solicitação: renumera em duas passadas para não colidir com o índice.
        var ordered = read.Items.Select(i => row.Lines.First(l => l.Code == Cut(i.Code, 20) && l.Unit == Cut(i.Unit, 60))).Distinct().ToList();
        if (row.Id != 0 && ordered.Any(l => l.Id != 0))
        {
            foreach (var (l, i) in ordered.Select((l, i) => (l, i))) l.Position = -(i + 1);
            await db.SaveChangesAsync(ct);
        }
        foreach (var (l, i) in ordered.Select((l, i) => (l, i))) l.Position = i + 1;
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) when (row.Id == 0)
        {
            // Outra leitura gravou o mesmo número antes: vale a primeira.
            log.LogInformation("Solicitação {Number} já gravada por outra leitura.", read.Number);
        }
        return read.Number;
    }

    private static string? Cut(string? value, int max) => value == null ? null : value.Length > max ? value[..max] : value;

    /// <summary>
    /// Varredura das pastas de cotação do índice: primeiro as já vinculadas a notas, depois as nunca lidas, as de número
    /// mais alto antes. Pastas sem solicitação são relidas depois de 24 h, porque o arquivo pode ser salvo mais tarde.
    /// </summary>
    public async Task<SolicitationImport> SweepAsync(string actor, CancellationToken ct, int max = MaxPerSweep)
    {
        var snapshot = index.Current;
        if (snapshot == null || !drive.Ready) return new(0, 0, [], "Google Drive sem índice.");
        await using var db = await factory.CreateDbContextAsync(ct);
        var scans = await db.Set<SolicitationFolderScan>().AsNoTracking().ToDictionaryAsync(s => s.FolderId, ct);
        var linked = (await db.Set<QuotationDriveLink>().AsNoTracking().Select(l => l.FolderId).ToListAsync(ct)).ToHashSet();
        var now = clock.GetUtcNow();
        var due = snapshot.Numbers.SelectMany(n => n.Value.Where(f => f.Strong).Select(f => (Number: n.Key, f.FolderId)))
            .Where(f => snapshot.Folders.ContainsKey(f.FolderId))
            .Where(f => !scans.TryGetValue(f.FolderId, out var s) || (s.Found == 0 && now - s.ScannedAt >= Retry))
            .OrderByDescending(f => linked.Contains(f.FolderId)).ThenBy(f => scans.ContainsKey(f.FolderId)).ThenByDescending(f => f.Number)
            .Take(max).ToList();
        var numbers = new List<string>();
        foreach (var (number, folderId) in due)
        {
            ct.ThrowIfCancellationRequested();
            try { numbers.AddRange((await ScanFolderAsync(folderId, number, actor, ct)).Numbers); }
            catch (DriveException ex) when (ex.Status is 404 or 403)
            { /* Pasta removida ou sem acesso: tenta de novo no próximo índice. */ }
        }
        if (numbers.Count > 0) log.LogInformation("Google Drive: {Count} solicitação(ões) de compra lida(s).", numbers.Count);
        return new(numbers.Count, due.Count, numbers.Distinct().ToArray(), due.Count == 0
            ? "Todas as pastas de cotação já foram lidas." : $"{due.Count} pasta(s) lida(s), {numbers.Distinct().Count()} solicitação(ões).");
    }

    /// <summary>Pasta da cotação: a vinculada na captura ou a única pasta com "ID &lt;número&gt;" no índice.</summary>
    private async Task<string?> FolderAsync(AppDbContext db, string quotation, CancellationToken ct)
    {
        var linked = await (from q in db.Quotations.AsNoTracking()
                            join l in db.Set<QuotationDriveLink>().AsNoTracking() on q.Id equals l.QuotationId
                            where q.QuotationNumber == quotation
                            select l.FolderId).FirstOrDefaultAsync(ct);
        if (linked != null || index.Current == null) return linked;
        var found = index.Find(quotation);
        return found.Length == 1 && found[0].Strong ? found[0].Id : null;
    }

    // ------------------------------------------------------------------ consulta

    public async Task<SolicitationOverview> ReadAsync(bool all, bool editable, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var rows = await db.Set<PurchaseSolicitation>().AsNoTracking().Include(s => s.Lines).ToListAsync(ct);
        var ids = rows.Select(r => r.Id).ToArray();
        var receipts = await db.Set<SolicitationReceipt>().AsNoTracking().Where(r => ids.Contains(r.SolicitationId)).ToListAsync(ct);
        var views = rows.Select(r => View(r, receipts.Where(x => x.SolicitationId == r.Id).ToList())).ToList();
        var shown = views.Where(v => all || v.Status is Open or Partial)
            .OrderBy(v => v.Status == Closed).ThenBy(v => v.Status == Delivered).ThenByDescending(v => v.IssuedOn).ThenByDescending(v => v.Id).ToArray();
        var scans = await db.Set<SolicitationFolderScan>().AsNoTracking().Select(s => s.ScannedAt).ToListAsync(ct);
        var folders = index.Current?.Numbers.Values.SelectMany(v => v).Where(f => f.Strong).Select(f => f.FolderId).Distinct().Count() ?? 0;
        return new(shown, views.Count, new(drive.Ready && index.Current != null, folders, scans.Count, scans.Count > 0 ? scans.Max() : null), editable);
    }

    private static SolicitationView View(PurchaseSolicitation s, List<SolicitationReceipt> receipts)
    {
        var lines = s.Lines.OrderBy(l => l.Position).Select(l =>
        {
            var delivered = receipts.Where(r => r.LineId == l.Id).Sum(r => r.Counted);
            var missing = Math.Max(0, l.Quantity - delivered);
            return new SolicitationLineView(l.Id, l.Position, l.Code, l.Description, l.Unit, l.Quantity, delivered, missing, missing > 0,
                l.Abc, l.LastSupplier, l.LastPrice, l.LastPurchaseOn);
        }).ToArray();
        var status = s.ClosedAt != null ? Closed : lines.All(l => !l.Pending) ? Delivered : lines.Any(l => l.Delivered > 0) ? Partial : Open;
        var invoices = receipts.GroupBy(r => r.InvoiceKey).Select(g => new SolicitationInvoiceView(g.First().InvoiceNumber, g.First().Supplier,
            g.Max(r => r.CheckedAt), g.Count(), g.Count(r => r.LineId == null))).OrderBy(i => i.CheckedAt).ToArray();
        return new(s.Id, s.Number, s.Quotation, s.IssuedOn, s.Requester, s.Reason, s.MvStatus, s.Deadline, s.Total, s.Source, s.FileName,
            s.FileId == null ? null : QuotationFolders.FileUrl(s.FileId), s.FolderName, s.Warning, s.ReadAt, status, s.ClosedAt != null, lines, invoices);
    }

    /// <summary>Encerra (ou reabre) à mão: item cancelado no Soul MV ou saldo que não virá.</summary>
    public async Task<bool> CloseAsync(int id, bool close, string actor, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var row = await db.Set<PurchaseSolicitation>().SingleOrDefaultAsync(s => s.Id == id, ct);
        if (row == null) return false;
        row.ClosedAt = close ? clock.GetUtcNow() : null;
        row.ClosedBy = close ? Cut(actor, 256) : null;
        await db.SaveChangesAsync(ct);
        return true;
    }

    // ------------------------------------------------------------------ conferência da NF

    /// <summary>
    /// Confere a NF com as solicitações da cotação e registra o que ela entregou. Uma nova conferência da mesma chave
    /// substitui a anterior, então repetir a preparação do cartão não soma duas vezes.
    /// </summary>
    public async Task<SolicitationCheckResult> CheckAsync(SolicitationCheckInput input, string actor, CancellationToken ct)
    {
        PortalDanfeService.ValidateKey(input.Key);
        var xml = InvoiceXml.Items(System.Text.Encoding.UTF8.GetBytes(input.Xml));
        if (xml.Key != null && xml.Key != input.Key) throw new TrackingException("O XML não é desta NF.");
        if (input.Quotation == null)
            return Result("sem-cotacao", "Informe a cotação para conferir a NF com a solicitação de compra.");
        await using var db = await factory.CreateDbContextAsync(ct);
        var found = await db.Set<PurchaseSolicitation>().AsNoTracking().Include(s => s.Lines)
            .Where(s => s.Quotation == input.Quotation).ToListAsync(ct);
        if (found.Count == 0 && drive.Ready && index.Current != null && await FolderAsync(db, input.Quotation, ct) is { } folder)
        {
            try
            {
                await ScanFolderAsync(folder, input.Quotation, actor, ct);
                found = await db.Set<PurchaseSolicitation>().AsNoTracking().Include(s => s.Lines)
                    .Where(s => s.Quotation == input.Quotation).ToListAsync(ct);
            }
            catch (DriveException) { /* Sem Drive agora: segue sem a solicitação. */ }
        }
        if (found.Count == 0)
            return Result("sem-solicitacao", $"Nenhuma solicitação de compra guardada para a cotação {input.Quotation}. " +
                "Confira a pasta da cotação no Drive ou envie o PDF em Compras → OC.");
        var ids = found.Select(s => s.Id).ToArray();
        var before = await db.Set<SolicitationReceipt>().AsNoTracking()
            .Where(r => ids.Contains(r.SolicitationId) && r.InvoiceKey != input.Key && r.LineId != null)
            .GroupBy(r => r.LineId!.Value).Select(g => new { g.Key, Sum = g.Sum(r => r.Counted) }).ToDictionaryAsync(x => x.Key, x => x.Sum, ct);
        var lines = found.SelectMany(s => s.Lines.OrderBy(l => l.Position).Select(l =>
            new SolicitationLineRef(l.Id, s.Number, l.Code, l.Description, l.Unit, l.Quantity, before.GetValueOrDefault(l.Id), l.LastPrice, l.LastSupplier))).ToList();
        var invoice = SolicitationCheck.Group(xml.Items);
        var matches = SolicitationCheck.Match(lines, invoice, xml.Supplier);
        var (findings, waiting) = SolicitationCheck.Findings(lines, matches);
        var numbers = found.Select(s => s.Number).OrderBy(n => n.Length).ThenBy(n => n, StringComparer.Ordinal).ToArray();
        var matched = matches.Count(m => m.Line != null);

        var now = clock.GetUtcNow();
        var supplier = Cut(xml.Supplier, 255) ?? "";
        var owner = found.ToDictionary(s => s.Id, s => s.Lines.Select(l => l.Id).ToHashSet());
        var first = found.OrderBy(s => s.Id).First().Id;
        db.RemoveRange(await db.Set<SolicitationReceipt>().Where(r => r.InvoiceKey == input.Key).ToListAsync(ct));
        db.AddRange(matches.Select(m => new SolicitationReceipt
        {
            SolicitationId = m.Line == null ? first : owner.First(o => o.Value.Contains(m.Line.Id)).Key,
            LineId = m.Line?.Id, InvoiceKey = input.Key, InvoiceNumber = Cut(xml.Number, 9) ?? "", Supplier = supplier,
            ProductCode = Cut(m.Invoice.Code, 60)!, Description = Cut(m.Invoice.Description, 500)!, Unit = Cut(m.Invoice.Unit, 20)!,
            Quantity = decimal.Round(m.Invoice.Quantity, 4), Counted = decimal.Round(m.Counted, 4), SameUnit = m.SameUnit,
            CheckedBy = Cut(actor, 256)!, CheckedAt = now
        }));
        await db.SaveChangesAsync(ct);
        var block = SolicitationCheck.Block(numbers, input.Quotation, findings, waiting, matched);
        return new(findings.Length == 0 ? "confere" : "divergente", findings.Length == 0
            ? "A NF confere com a solicitação de compra." : $"{findings.Length} divergência(s) com a solicitação de compra.",
            numbers, findings, waiting, matched, block);
    }

    private static SolicitationCheckResult Result(string status, string message) => new(status, message, [], [], [], 0, "");
}
