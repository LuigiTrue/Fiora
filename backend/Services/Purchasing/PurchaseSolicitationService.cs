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
    DateOnly? LastPurchaseOn,
    /// <summary>Quantidade × último preço do Soul MV. Vazio sem preço.</summary>
    decimal? RequestedValue,
    /// <summary>Valor das notas que entregaram o item. Vazio quando alguma chegada não tem valor (Registro de Produtos).</summary>
    decimal? ReceivedValue,
    DateOnly? LastArrival,
    /// <summary>Dias depois da data máxima: até hoje, com saldo (<c>LateOpen</c>), ou até a chegada que completou o item.</summary>
    [property: Required] int DaysLate,
    [property: Required] bool LateOpen,
    [property: Required] SolicitationArrival[] Arrivals,
    [property: Required] DeliveryStatus State,
    /// <summary>Data prevista de entrega e fornecedor: da cotação ou digitados no Acompanhamento de Entregas.</summary>
    DateOnly? Expected,
    string? Supplier);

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
    [property: Required] SolicitationInvoiceView[] Invoices,
    [property: Required] decimal RequestedValue,
    [property: Required] decimal ReceivedValue,
    /// <summary>Algum item sem último preço ou com chegada sem valor: os totais cobrem só o que tem valor.</summary>
    [property: Required] bool PartialValue,
    [property: Required] int LateItems,
    [property: Required] int DaysLate,
    /// <summary>Todas as cotações em que a solicitação foi encontrada, da primeira para a última.</summary>
    [property: Required] string[] Quotations,
    /// <summary>Almoxarifado, CAF ou o nome do setor do título da SC.</summary>
    [property: Required] string Destination)
{
    /// <summary>
    /// A SC tem itens fora do acesso de quem consulta: situação e valores são só dos itens mostrados, o total e o arquivo da SC
    /// não aparecem, e ela não pode ser encerrada aqui.
    /// </summary>
    [Required] public bool Restricted { get; init; }
}

/// <summary>Uma solicitação sem os itens.</summary>
public sealed record SolicitationSummary(
    [property: Required] int Id,
    [property: Required] string Number,
    string? Quotation,
    DateOnly? IssuedOn,
    DateOnly? Deadline,
    string? Requester,
    [property: Required] string Status,
    [property: Required] int Items,
    [property: Required] int Complete,
    [property: Required] int LateItems,
    [property: Required] int DaysLate,
    [property: Required] decimal RequestedValue,
    [property: Required] decimal ReceivedValue,
    [property: Required] bool PartialValue,
    [property: Required] string[] Quotations);

/// <summary>Item de uma solicitação encontrado pela busca de produto.</summary>
public sealed record SolicitationProductLine(
    [property: Required] SolicitationSummary Solicitation,
    [property: Required] SolicitationLineView Line);

public sealed record SolicitationProductSearch(
    [property: Required] DateOnly Today,
    [property: Required] SolicitationProductLine[] Lines,
    [property: Required] int Total);

public sealed record SolicitationPeriodInput(
    [Required] DateOnly From,
    [Required] DateOnly To);

public sealed record SolicitationScanStatus(
    [property: Required] bool DriveReady,
    [property: Required] int Folders,
    [property: Required] int Scanned,
    DateTimeOffset? LastScan);

public sealed record SolicitationOverview(
    [property: Required] SolicitationView[] Solicitations,
    [property: Required] int Total,
    [property: Required] SolicitationScanStatus Scan,
    [property: Required] bool Editable,
    [property: Required] DateOnly From,
    [property: Required] DateOnly To,
    /// <summary>SCs citadas nos comprovantes de entrada e ainda não importadas, de qualquer período.</summary>
    [property: Required] MissingSolicitation[] Missing);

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
    QuotationReportService quotations, TimeProvider clock, ILogger<PurchaseSolicitationService> log)
{
    public const string FromDrive = "Google Drive", FromFile = "Arquivo";
    public const string Open = "Aberta", Partial = "Parcial", ToConfirm = "A confirmar", Delivered = "Entregue", Closed = "Encerrada";
    /// <summary>Pastas lidas por varredura. Uma pasta custa uma ou duas listagens e o download dos PDFs ainda não analisados.</summary>
    public const int MaxPerSweep = 40;
    /// <summary>PDFs baixados por pasta numa leitura; o resto fica para a próxima (os já analisados não são baixados de novo).</summary>
    public const int MaxFilesPerScan = 25;
    /// <summary>PDF maior que isso não é analisado: o relatório do Soul MV com mais de cem itens tem dezenas de KB.</summary>
    public const long MaxFileBytes = 5 * 1024 * 1024;
    private static readonly TimeSpan Retry = TimeSpan.FromHours(24);

    /// <summary>PDF de uma pasta de cotação.</summary>
    public sealed record FolderFile(string Id, string Name, long? Size, DateTimeOffset? Modified);

    /// <summary>Resultado da análise de uma pasta. <c>Pending</c>: PDFs que ficaram para a próxima leitura.</summary>
    public sealed record FolderResult(string[] Numbers, int Analyzed, int Pending, string? Error);

    // ------------------------------------------------------------------ leitura dos arquivos

    /// <summary>Lê a solicitação de uma pasta de cotação do Drive (a pasta e as subpastas diretas).</summary>
    public async Task<SolicitationImport> ScanFolderAsync(string folderId, string quotation, string actor, CancellationToken ct)
    {
        var folder = index.Folder(folderId);
        var files = (await index.FilesAsync(folderId, quotation, ct))
            .Where(f => f.MimeType == "application/pdf" || f.Name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
            .Select(f => new FolderFile(f.Id, f.Name, f.Size, f.Modified)).ToList();
        var result = await ScanFilesAsync(folderId, folder.Name, quotation, files, async (id, token) =>
        {
            var (item, data) = await index.DownloadAsync(id, token);
            return (GoogleDriveService.FileName(item), data);
        }, actor, ct);
        return new(result.Numbers.Length, 1, result.Numbers, result.Numbers.Length > 0
            ? $"{(result.Numbers.Length == 1 ? "Solicitação" : "Solicitações")} {string.Join(", ", result.Numbers)} encontrada(s) na pasta {folder.Name}."
            : result.Pending > 0 ? $"{result.Analyzed} PDF(s) da pasta {folder.Name} analisados sem solicitação; faltam {result.Pending}."
            : result.Error ?? $"Nenhuma solicitação de compra nos PDFs da pasta {folder.Name}.");
    }

    /// <summary>
    /// Analisa os PDFs da pasta até achar a solicitação de compra. O nome do arquivo não é padronizado e não conta: cada
    /// PDF é lido, do menor para o maior, e vale o que o cabeçalho diz (número da solicitação). PDF já analisado na mesma
    /// versão não é baixado de novo; se ele tinha solicitação, a pasta só ganha a ligação com a cotação. A mesma solicitação
    /// em várias pastas (reaproveitada em outra cotação) é guardada uma vez, pelo número, e ligada a cada cotação.
    /// </summary>
    public async Task<FolderResult> ScanFilesAsync(string folderId, string folderName, string quotation, IReadOnlyList<FolderFile> files,
        Func<string, CancellationToken, Task<(string Name, byte[] Data)>> download, string actor, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var ids = files.Select(f => f.Id).ToArray();
        var cache = await db.Set<SolicitationFileScan>().Where(f => ids.Contains(f.FileId)).ToDictionaryAsync(f => f.FileId, ct);
        bool Same(FolderFile f) => cache.TryGetValue(f.Id, out var c) && c.Modified == f.Modified;
        var numbers = new List<string>();
        foreach (var known in files.Where(f => Same(f) && cache[f.Id].Numbers != null))
            foreach (var number in cache[known.Id].Numbers!.Split(',', StringSplitOptions.RemoveEmptyEntries))
                if (await LinkAsync(number, quotation, folderId, folderName, known.Id, known.Name, ct)) numbers.Add(number);
        var todo = files.Where(f => !Same(f) && (f.Size ?? 0) <= MaxFileBytes).OrderBy(f => f.Size ?? long.MaxValue).ThenBy(f => f.Id, StringComparer.Ordinal).ToList();
        var analyzed = 0;
        string? error = null;
        foreach (var file in numbers.Count > 0 ? [] : todo)
        {
            if (analyzed == MaxFilesPerScan) break;
            analyzed++;
            SolicitationRead[] read = [];
            string? problem = null;
            string name = file.Name;
            try
            {
                (name, var data) = await download(file.Id, ct);
                read = SolicitationPdf.Read(data);
            }
            catch (DriveException ex) when (ex.Status is 404 or 403 or 413 or 415) { problem = ex.Message; }
            catch (Exception ex) when (ex is not OperationCanceledException and not DriveException and not HttpRequestException)
            { problem = "PDF ilegível."; }
            foreach (var r in read)
                numbers.Add(await SaveAsync(r, quotation, FromDrive, file.Id, name, file.Modified, folderId, folderName, actor, ct));
            if (!cache.TryGetValue(file.Id, out var entry)) db.Add(cache[file.Id] = entry = new SolicitationFileScan { FileId = file.Id });
            entry.Modified = file.Modified;
            entry.FolderId = folderId;
            entry.Numbers = read.Length == 0 ? null : Cut(string.Join(",", read.Select(r => r.Number).Distinct()), 200);
            entry.Error = Cut(problem, 300);
            entry.ScannedAt = clock.GetUtcNow();
            await db.SaveChangesAsync(ct);
            if (problem != null) error = $"{file.Name}: {problem}";
            if (read.Length > 0) break;
        }
        var distinct = numbers.Distinct().ToArray();
        var pending = distinct.Length > 0 ? 0 : todo.Count - analyzed;
        // Pasta com PDFs ainda por analisar fica sem registro, para a próxima varredura continuar dela.
        var scan = await db.Set<SolicitationFolderScan>().SingleOrDefaultAsync(s => s.FolderId == folderId, ct);
        if (pending > 0) { if (scan != null) db.Remove(scan); }
        else
        {
            if (scan == null) db.Add(scan = new SolicitationFolderScan { FolderId = folderId });
            scan.Quotation = quotation;
            scan.ScannedAt = clock.GetUtcNow();
            scan.Found = distinct.Length;
            scan.Error = Cut(error, 300);
        }
        await db.SaveChangesAsync(ct);
        return new(distinct, analyzed, pending, error);
    }

    /// <summary>Liga a cotação a uma solicitação já guardada. Falso se o número não estiver guardado.</summary>
    private async Task<bool> LinkAsync(string number, string quotation, string? folderId, string? folderName, string? fileId, string? fileName,
        CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var row = await db.Set<PurchaseSolicitation>().Include(s => s.Quotations).SingleOrDefaultAsync(s => s.Number == number, ct);
        if (row == null) return false;
        Link(row, quotation, folderId, folderName, fileId, fileName);
        await db.SaveChangesAsync(ct);
        return true;
    }

    private void Link(PurchaseSolicitation row, string quotation, string? folderId, string? folderName, string? fileId, string? fileName)
    {
        row.Quotation ??= quotation;
        var link = row.Quotations.FirstOrDefault(q => q.Quotation == quotation);
        if (link == null) row.Quotations.Add(link = new SolicitationQuotation { Quotation = quotation, LinkedAt = clock.GetUtcNow() });
        link.FolderId = folderId ?? link.FolderId;
        link.FolderName = Cut(folderName, 255) ?? link.FolderName;
        link.FileId = fileId ?? link.FileId;
        link.FileName = Cut(fileName, 255) ?? link.FileName;
    }

    /// <summary>
    /// PDF enviado pela tela. A SC sem cotação também é guardada: as entradas a encontram pelo comprovante, pelo produto ou pelo
    /// fornecedor, e a cotação se liga a ela depois, pelo Drive ou por outro envio. Com <paramref name="onlySolicitation"/>, o
    /// relatório de cotação é recusado.
    /// </summary>
    public async Task<SolicitationImport> ImportFileAsync(byte[] data, string fileName, string? quotation, string actor, CancellationToken ct,
        bool onlySolicitation = false)
    {
        if (quotation != null && !Regex.IsMatch(quotation, "^[0-9]{7}$")) throw new SupportingPdfException(400, "Informe a cotação com sete dígitos.");
        var read = SolicitationPdf.Read(data);
        if (read.Length == 0)
        {
            // O mesmo envio aceita o relatório de produtos confirmados da cotação, de onde sai o prazo de entrega.
            if (!onlySolicitation && QuotationReportPdf.Read(data) is { } report) return await quotations.ImportAsync(report, quotation, Path.GetFileName(fileName), ct);
            throw new SupportingPdfException(422, onlySolicitation ? "Não reconheci uma SC neste PDF. Gere o relatório da solicitação no Soul MV e envie de novo."
                : "Não reconheci uma SC nem um relatório de cotação neste PDF. Confira se é o arquivo com os itens.");
        }
        var name = Path.GetFileName(fileName);
        var numbers = new List<string>();
        foreach (var s in read)
            numbers.Add(await SaveAsync(s, quotation, FromFile, null, name.Length > 255 ? name[..255] : name, null, null, null, actor, ct));
        return new(numbers.Count, 0, numbers.ToArray(), $"{(numbers.Count == 1 ? "Solicitação" : "Solicitações")} {string.Join(", ", numbers)} guardada(s).");
    }

    /// <summary>
    /// Grava ou atualiza pelo número do cabeçalho, sem duplicar a solicitação reaproveitada em outra cotação: a cotação
    /// vira mais uma ligação. O conteúdo só é trocado por um arquivo mais novo que o já lido (ou enviado à mão). Linhas são
    /// casadas por código e unidade para não perder as entregas já conferidas. A cotação da pasta prevalece sobre a do PDF.
    /// </summary>
    private async Task<string> SaveAsync(SolicitationRead read, string? quotation, string source, string? fileId, string fileName,
        DateTimeOffset? modified, string? folderId, string? folderName, string actor, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var row = await db.Set<PurchaseSolicitation>().Include(s => s.Lines).Include(s => s.Quotations)
            .SingleOrDefaultAsync(s => s.Number == read.Number, ct);
        var cotation = quotation ?? read.Quotation;
        if (row != null && modified is DateTimeOffset at && at < (row.FileModified ?? row.ReadAt))
        {
            // Cópia mais antiga da mesma solicitação: só liga a cotação.
            if (cotation != null) Link(row, cotation, folderId, folderName, fileId, fileName);
            await db.SaveChangesAsync(ct);
            return read.Number;
        }
        if (row == null) db.Add(row = new PurchaseSolicitation { Number = read.Number });
        if (cotation != null) Link(row, cotation, folderId, folderName, fileId, fileName);
        row.IssuedOn = read.IssuedOn ?? row.IssuedOn;
        row.Requester = Cut(read.Requester, 255);
        row.RequesterCode = Cut(read.RequesterCode, 6);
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
        var terms = await quotations.SweepAsync(ct);
        return new(numbers.Count, due.Count, numbers.Distinct().ToArray(), (due.Count == 0
            ? "Todas as pastas de cotação já foram lidas." : $"{due.Count} pasta(s) lida(s), {numbers.Distinct().Count()} SC(s).") +
            (terms > 0 ? $" Prazos lidos de {terms} cotação(ões)." : ""));
    }

    /// <summary>Período máximo de uma leitura por período, em dias.</summary>
    public const int MaxPeriodDays = 93;
    /// <summary>Pastas lidas por chamada da leitura por período; o resto fica para a próxima.</summary>
    public const int MaxPeriodFolders = 60;

    /// <summary>
    /// Pastas de cotação dos PDFs do período: o PDF precisa estar na pasta da cotação (nome com "ID &lt;7 dígitos&gt;") ou
    /// em até duas subpastas dela. O nome do arquivo não conta: quem diz se é solicitação é o cabeçalho, na leitura.
    /// </summary>
    public static (string FolderId, string Number)[] PeriodFolders(DriveSnapshot snapshot, IEnumerable<DriveItem> files) => files
        .SelectMany(f => f.Parents.Where(snapshot.Folders.ContainsKey).Take(1))
        .Select(parent =>
        {
            for (var (current, depth) = ((string?)parent, 0); current != null && depth < 3 && snapshot.Folders.TryGetValue(current, out var folder);
                 (current, depth) = (folder.Parent, depth + 1))
                if (QuotationFolders.Numbers(folder.Name).FirstOrDefault(n => n.Strong) is { Number: not null } found)
                    return (FolderId: current, found.Number);
            return default;
        })
        .Where(f => f.FolderId != null).Distinct().OrderByDescending(f => f.Number, StringComparer.Ordinal).ToArray();

    /// <summary>
    /// Lê as solicitações salvas no Drive no período (arquivo criado ou alterado entre <paramref name="from"/> e
    /// <paramref name="to"/>, no horário de Brasília). Pastas com os arquivos já lidos na mesma versão são puladas, então
    /// repetir continua de onde parou.
    /// </summary>
    public async Task<SolicitationImport> PeriodAsync(DateOnly from, DateOnly to, string actor, CancellationToken ct)
    {
        ValidatePeriod(from, to);
        var snapshot = index.Require();
        if (!drive.Ready) throw new DriveException(409, "Conecte o Google Drive em Configurações.");
        var zone = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
        DateTimeOffset At(DateOnly day)
        {
            var local = day.ToDateTime(TimeOnly.MinValue);
            return new DateTimeOffset(local, zone.GetUtcOffset(local));
        }
        var files = await drive.PdfsChangedAsync(At(from), At(to.AddDays(1)), ct);
        var folders = PeriodFolders(snapshot, files);
        await using var db = await factory.CreateDbContextAsync(ct);
        var ids = files.Select(f => f.Id).ToArray();
        var cache = await db.Set<SolicitationFileScan>().AsNoTracking().Where(f => ids.Contains(f.FileId))
            .ToDictionaryAsync(f => f.FileId, f => (f.Modified, f.Numbers), ct);
        var quotations = folders.Select(f => f.Number).ToArray();
        var linked = (await db.Set<SolicitationQuotation>().AsNoTracking().Where(q => quotations.Contains(q.Quotation))
            .Select(q => q.Quotation).ToListAsync(ct)).ToHashSet();
        // Pasta a ler: ainda sem solicitação e com PDF novo ou alterado, ou com a solicitação já lida alterada no Drive.
        var due = folders.Where(f => files.Where(file => Inside(snapshot, file, f.FolderId)).Any(file =>
            !cache.TryGetValue(file.Id, out var c) ? !linked.Contains(f.Number)
            : c.Modified != file.Modified && (c.Numbers != null || !linked.Contains(f.Number)))).ToList();
        var numbers = new List<string>();
        var read = 0;
        foreach (var (folderId, number) in due.Take(MaxPeriodFolders))
        {
            ct.ThrowIfCancellationRequested();
            try { numbers.AddRange((await ScanFolderAsync(folderId, number, actor, ct)).Numbers); read++; }
            catch (DriveException ex) when (ex.Status is 404 or 403) { /* Pasta removida ou sem acesso. */ }
        }
        var distinct = numbers.Distinct().ToArray();
        var left = Math.Max(0, due.Count - MaxPeriodFolders);
        var period = $"{from:dd/MM/yyyy} a {to:dd/MM/yyyy}";
        var message = folders.Length == 0 ? $"Nenhum PDF salvo em pasta de cotação no Drive de {period}."
            : due.Count == 0 ? $"As {folders.Length} pasta(s) de cotação com PDF de {period} já estavam lidas."
            : $"{read} pasta(s) lida(s) de {period}, {distinct.Length} solicitação(ões)." +
              (left > 0 ? $" Faltam {left} pasta(s): repita a leitura daqui a um minuto." : "");
        return new(distinct.Length, read, distinct, message);
    }

    /// <summary>Confere o período antes de gastar a leitura manual do minuto.</summary>
    public void ValidatePeriod(DateOnly from, DateOnly to)
    {
        if (to < from) throw new SupportingPdfException(400, "O fim do período vem antes do início.");
        if (to > Today) throw new SupportingPdfException(400, "O período não pode terminar no futuro.");
        if (to.DayNumber - from.DayNumber + 1 > MaxPeriodDays)
            throw new SupportingPdfException(400, $"Escolha um período de até {MaxPeriodDays} dias.");
    }

    private static bool Inside(DriveSnapshot snapshot, DriveItem file, string folderId) => file.Parents.Any(p =>
    {
        for (var (current, depth) = ((string?)p, 0); current != null && depth < 3 && snapshot.Folders.TryGetValue(current, out var folder);
             (current, depth) = (folder.Parent, depth + 1))
            if (current == folderId) return true;
        return false;
    });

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

    private DateOnly Today => SolicitationProgress.Day(clock.GetUtcNow());

    /// <summary>Todas as solicitações com o recebido de cada item. A distribuição das chegadas é feita sobre todas, para não contar duas vezes.</summary>
    private async Task<List<SolicitationView>> ViewsAsync(AppDbContext db, CancellationToken ct)
    {
        var rows = await db.Set<PurchaseSolicitation>().AsNoTracking().Include(s => s.Lines).Include(s => s.Quotations).AsSplitQuery()
            .ToListAsync(ct);
        var ids = rows.Select(r => r.Id).ToArray();
        var receipts = await db.Set<SolicitationReceipt>().AsNoTracking().Where(r => ids.Contains(r.SolicitationId)).ToListAsync(ct);
        var states = await SolicitationDelivery.ReadAsync(db, rows, ct);
        var today = Today;
        var notes = receipts.ToLookup(x => x.SolicitationId);
        if (db.Access.All) return rows.Select(r => View(r, notes[r.Id].ToList(), states, today)).ToList();
        // SC sem item liberado não aparece; com parte dos itens fora do acesso, some o que diz respeito à SC inteira.
        var restricted = await RestrictedAsync(db, rows.Where(r => r.Lines.Count > 0).Select(r => r.Id).ToArray(), ct);
        return rows.Where(r => r.Lines.Count > 0).Select(r => View(r, notes[r.Id].ToList(), states, today)).Select(v => restricted.Contains(v.Id)
            ? v with { Restricted = true, Total = null, FileUrl = null, Warning = null } : v).ToList();
    }

    /// <summary>Das SCs informadas, as que têm item fora do acesso.</summary>
    private static async Task<HashSet<int>> RestrictedAsync(AppDbContext db, int[] ids, CancellationToken ct)
    {
        if (db.Access.All) return [];
        var shown = await db.Set<PurchaseSolicitationLine>().Where(l => ids.Contains(l.SolicitationId)).Select(l => l.Id).ToArrayAsync(ct);
        return (await db.Set<PurchaseSolicitationLine>().IgnoreQueryFilters().Where(l => ids.Contains(l.SolicitationId) && !shown.Contains(l.Id))
            .Select(l => l.SolicitationId).Distinct().ToListAsync(ct)).ToHashSet();
    }

    private static IOrderedEnumerable<SolicitationView> Ordered(IEnumerable<SolicitationView> views) => views
        .OrderBy(v => v.Status == Closed).ThenBy(v => v.Status == Delivered).ThenByDescending(v => v.IssuedOn).ThenByDescending(v => v.Id);

    /// <summary>
    /// SCs emitidas no período (padrão e máximo: 3 meses). Quando o fornecedor não entrega, o setor abre outra SC e a antiga
    /// nunca recebe entrada, por isso as mais velhas ficam de fora. O recebido continua calculado sobre todas.
    /// </summary>
    public async Task<SolicitationOverview> ReadAsync(DateOnly? from, DateOnly? to, bool all, bool editable, CancellationToken ct)
    {
        var (start, end) = Period(from, to, Today);
        await using var db = await factory.CreateDbContextAsync(ct);
        var views = (await ViewsAsync(db, ct)).Where(v => (v.IssuedOn ?? SolicitationProgress.Day(v.ReadAt)) is var issued && issued >= start && issued <= end).ToList();
        var shown = Ordered(views.Where(v => all || v.Status is Open or Partial or ToConfirm)).ToArray();
        var scans = await db.Set<SolicitationFolderScan>().AsNoTracking().Select(s => s.ScannedAt).ToListAsync(ct);
        var folders = index.Current?.Numbers.Values.SelectMany(v => v).Where(f => f.Strong).Select(f => f.FolderId).Distinct().Count() ?? 0;
        return new(shown, views.Count, new(drive.Ready && index.Current != null, folders, scans.Count, scans.Count > 0 ? scans.Max() : null), editable,
            start, end, await InvoiceEntryService.MissingAsync(db, ct));
    }

    /// <summary>Período das telas de SC: sem datas, os últimos 3 meses; com datas, no máximo 3 meses corridos.</summary>
    public static (DateOnly From, DateOnly To) Period(DateOnly? from, DateOnly? to, DateOnly today)
    {
        var end = to ?? (from is DateOnly f && f.AddMonths(OpenSolicitations.WindowMonths) < today ? f.AddMonths(OpenSolicitations.WindowMonths) : today);
        var start = from ?? end.AddMonths(-OpenSolicitations.WindowMonths);
        if (end < start) throw new SupportingPdfException(400, "O fim do período vem antes do início.");
        if (end.AddMonths(-OpenSolicitations.WindowMonths) > start) throw new SupportingPdfException(400, "Escolha um período de até 3 meses.");
        return (start, end);
    }

    /// <summary>Busca de produto nas solicitações: por código (com ou sem zeros à esquerda) ou por termos da descrição.</summary>
    public const int MaxSearch = 200;

    public async Task<SolicitationProductSearch> SearchAsync(string? text, string[] codes, CancellationToken ct)
    {
        var keys = codes.Select(c => c.Trim()).Where(c => c.Length > 0).Select(SolicitationProgress.CodeKey).ToHashSet();
        var query = (text ?? "").Trim();
        var terms = InvoiceRules.Normalize(query).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var numeric = query.Length > 0 && query.All(char.IsAsciiDigit);
        if (keys.Count == 0 && terms.Length == 0) return new(Today, [], 0);
        await using var db = await factory.CreateDbContextAsync(ct);
        var views = await ViewsAsync(db, ct);
        bool Fits(SolicitationLineView l)
        {
            if (keys.Count > 0) return keys.Contains(SolicitationProgress.CodeKey(l.Code));
            if (numeric && SolicitationProgress.CodeKey(l.Code) == SolicitationProgress.CodeKey(query)) return true;
            var description = InvoiceRules.Normalize(l.Description);
            return terms.All(t => description.Contains(t, StringComparison.Ordinal));
        }
        var found = Ordered(views).SelectMany(v => v.Lines.Where(Fits).Select(l => new SolicitationProductLine(Summary(v), l))).ToList();
        return new(Today, found.Take(MaxSearch).ToArray(), found.Count);
    }

    private static SolicitationSummary Summary(SolicitationView v) => new(v.Id, v.Number, v.Quotation, v.IssuedOn, v.Deadline, v.Requester, v.Status,
        v.Lines.Length, v.Lines.Count(l => !l.Pending), v.LateItems, v.DaysLate, v.RequestedValue, v.ReceivedValue, v.PartialValue, v.Quotations);

    private static SolicitationView View(PurchaseSolicitation s, List<SolicitationReceipt> receipts, Dictionary<int, LineState> states,
        DateOnly today)
    {
        var closed = s.ClosedAt != null;
        var lines = s.Lines.OrderBy(l => l.Position).Select(l =>
        {
            var state = states[l.Id];
            var p = state.Progress;
            var missing = state.Missing;
            // A data combinada com o fornecedor vale mais que a máxima da SC.
            var due = state.Terms.Expected ?? s.Deadline;
            var lateOpen = !closed && missing > 0 && today > due;
            var days = due is not DateOnly deadline ? 0
                : lateOpen ? today.DayNumber - deadline.DayNumber
                : missing == 0 && p.Last is DateOnly last && last > deadline ? last.DayNumber - deadline.DayNumber : 0;
            return new SolicitationLineView(l.Id, l.Position, l.Code, l.Description, l.Unit, l.Quantity, p.Received, missing, missing > 0,
                l.Abc, l.LastSupplier, l.LastPrice, l.LastPurchaseOn, l.LastPrice is decimal price ? decimal.Round(l.Quantity * price, 2) : null,
                p.Value, p.Last, days, lateOpen, p.Arrivals, state.Status, state.Terms.Expected, state.Terms.Supplier);
        }).ToArray();
        var status = closed || lines.All(l => l.State == DeliveryStatus.Cancelado) ? Closed
            : lines.Any(l => l.Pending) ? lines.Any(l => l.Delivered > 0) ? Partial : Open
            : lines.Any(l => l.State == DeliveryStatus.AConfirmar) ? ToConfirm : Delivered;
        var invoices = receipts.GroupBy(r => r.InvoiceKey).Select(g => new SolicitationInvoiceView(g.First().InvoiceNumber, g.First().Supplier,
            g.Max(r => r.CheckedAt), g.Count(), g.Count(r => r.LineId == null))).OrderBy(i => i.CheckedAt).ToArray();
        var late = lines.Where(l => l.LateOpen).ToList();
        return new(s.Id, s.Number, s.Quotation, s.IssuedOn, s.Requester, s.Reason, s.MvStatus, s.Deadline, s.Total, s.Source, s.FileName,
            s.FileId == null ? null : QuotationFolders.FileUrl(s.FileId), s.FolderName, s.Warning, s.ReadAt, status, closed, lines, invoices,
            lines.Sum(l => l.RequestedValue ?? 0), lines.Sum(l => l.ReceivedValue ?? 0),
            lines.Any(l => l.RequestedValue == null || l.ReceivedValue == null), late.Count, late.Count > 0 ? late.Max(l => l.DaysLate) : 0,
            s.Quotations.OrderBy(q => q.LinkedAt).ThenBy(q => q.Id).Select(q => q.Quotation)
                .Prepend(s.Quotation).OfType<string>().Distinct().ToArray(), Destination(s.RequesterCode, s.Requester));
    }

    public const string Warehouse = "Almoxarifado", Pharmacy = "CAF", NoDestination = "Não informado";

    /// <summary>
    /// Estoque destino pelo setor do título da SC: 3704 é o Almoxarifado geral e 3660 a CAF; os outros aparecem com o próprio
    /// nome. SC lida antes de o Fiora guardar o código é reconhecida pelo nome do setor.
    /// </summary>
    public static string Destination(string? code, string? sector)
    {
        if (code?.TrimStart('0') is { Length: > 0 } number) return number == "3704" ? Warehouse : number == "3660" ? Pharmacy : Name(sector) ?? "Setor " + number;
        var plain = InvoiceRules.Normalize(sector ?? "");
        return Regex.IsMatch(plain, @"\bCAF\b") ? Pharmacy : plain.Contains("ALMOXARIFADO", StringComparison.Ordinal) ? Warehouse : Name(sector) ?? NoDestination;

        static string? Name(string? sector) => string.IsNullOrWhiteSpace(sector) ? null : sector.Trim();
    }

    /// <summary>
    /// Encerra (ou reabre) à mão: item cancelado no Soul MV ou saldo que não virá. Falso quando a SC não existe ou não tem item no
    /// acesso. Vale para a SC inteira, então com item fora do acesso é recusado.
    /// </summary>
    public async Task<bool> CloseAsync(int id, bool close, string actor, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var row = await db.Set<PurchaseSolicitation>().SingleOrDefaultAsync(s => s.Id == id, ct);
        if (row == null || !db.Access.All && !await db.Set<PurchaseSolicitationLine>().AnyAsync(l => l.SolicitationId == id, ct)) return false;
        if ((await RestrictedAsync(db, [id], ct)).Count > 0)
            throw new TrackingException($"A SC {row.Number} tem itens fora do seu acesso. Peça a um administrador para {(close ? "encerrar" : "reabrir")}.", 409);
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
            .Where(s => s.Quotation == input.Quotation || s.Quotations.Any(q => q.Quotation == input.Quotation)).ToListAsync(ct);
        if (found.Count == 0 && drive.Ready && index.Current != null && await FolderAsync(db, input.Quotation, ct) is { } folder)
        {
            try
            {
                await ScanFolderAsync(folder, input.Quotation, actor, ct);
                found = await db.Set<PurchaseSolicitation>().AsNoTracking().Include(s => s.Lines)
                    .Where(s => s.Quotation == input.Quotation || s.Quotations.Any(q => q.Quotation == input.Quotation)).ToListAsync(ct);
            }
            catch (DriveException) { /* Sem Drive agora: segue sem a solicitação. */ }
        }
        if (found.Count == 0)
            return Result("sem-solicitacao", $"Nenhuma solicitação de compra guardada para a cotação {input.Quotation}. " +
                "Confira a pasta da cotação no Drive ou envie o PDF em Pedidos de compras → Solicitações (SC).");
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
            Value = m.Invoice.UnitPrice is decimal price && Math.Abs(price * m.Invoice.Quantity) < 10000000000000000m
                ? decimal.Round(price * m.Invoice.Quantity, 2) : null,
            CheckedBy = Cut(actor, 256)!, CheckedAt = now
        }));
        await db.SaveChangesAsync(ct);
        var block = SolicitationCheck.Block(numbers, input.Quotation, findings, waiting, matched);
        return new(findings.Length == 0 ? "confere" : "divergente", findings.Length == 0
            ? "A NF confere com a solicitação de compra." : $"{findings.Length} divergência(s) com a solicitação de compra.",
            numbers, findings, waiting, matched, block);
    }

    /// <summary>
    /// Tira da conferência os itens da SC fora do acesso. O que é só da nota (sem código do cadastro) fica: quem confere já tem o
    /// documento. O texto do cartão avisa que há divergência em outros itens.
    /// </summary>
    public static SolicitationCheckResult Restrict(SolicitationCheckResult result, AccessScope viewer, string? quotation)
    {
        if (viewer.All) return result;
        bool Visible(CheckFinding f) => f.Code == null || viewer.ItemKeys.Contains(SolicitationProgress.CodeKey(f.Code));
        var findings = result.Findings.Where(Visible).ToArray();
        var waiting = result.Waiting.Where(Visible).ToArray();
        var hidden = result.Findings.Length - findings.Length;
        if (hidden == 0 && waiting.Length == result.Waiting.Length) return result;
        var others = hidden == 0 ? "" : hidden == 1 ? "1 divergência em item fora do acesso de quem conferiu." : $"{hidden} divergências em itens fora do acesso de quem conferiu.";
        var block = findings.Length == 0 && hidden > 0
            ? $"{(result.Solicitations.Length == 1 ? "Solicitação" : "Solicitações")} {string.Join(", ", result.Solicitations)} · cotação {quotation}"
            : SolicitationCheck.Block(result.Solicitations, quotation ?? "", findings, waiting, result.Matched);
        return result with
        {
            Findings = findings, Waiting = waiting, Block = hidden == 0 ? block : block + "\n" + others,
            Message = hidden == 0 ? result.Message : result.Message + " " + others,
        };
    }

    private static SolicitationCheckResult Result(string status, string message) => new(status, message, [], [], [], 0, "");
}
