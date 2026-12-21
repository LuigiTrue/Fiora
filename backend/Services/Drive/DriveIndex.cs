using System.Text.RegularExpressions;
using Fiora.Models;
using Fiora.Services.Tracking;

namespace Fiora.Services.Drive;

public sealed record DriveFolder(string Id, string Name, string? Parent);
public sealed record QuotationFolder(string FolderId, bool Strong);

/// <summary>Árvore de pastas a partir da raiz configurada. Guarda só nomes e IDs, nunca conteúdo.</summary>
public sealed class DriveSnapshot(string rootId, string rootName, Dictionary<string, DriveFolder> folders,
    Dictionary<string, List<QuotationFolder>> numbers, DateTimeOffset builtAt)
{
    public string RootId { get; } = rootId;
    public string RootName { get; } = rootName;
    public IReadOnlyDictionary<string, DriveFolder> Folders { get; } = folders;
    public IReadOnlyDictionary<string, List<QuotationFolder>> Numbers { get; } = numbers;
    public DateTimeOffset BuiltAt { get; } = builtAt;

    public string Path(string id)
    {
        var names = new List<string>();
        for (var current = id; current != null && names.Count < 12 && Folders.TryGetValue(current, out var folder); current = folder.Parent)
            names.Add(folder.Name);
        names.Reverse();
        return string.Join(" / ", names);
    }
}

public static class QuotationFolders
{
    private static Regex Rx(string pattern) => new(pattern, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200));
    // "ID 1234567 - PEDIDO 0012026 - ..." : o número da cotação vem depois de ID.
    private static readonly Regex Strong = Rx(@"(?<![A-Z0-9])ID\s*[-–:.#Nº°]*\s*(\d{7})(?!\d)");
    private static readonly Regex Seven = Rx(@"(?<!\d)\d{7}(?!\d)");
    // Pedido (001/2026 escrito 0012026), OC, solicitação e NF também têm sete dígitos.
    private static readonly Regex Other = Rx(@"(?:PEDIDO|PED|OC|O\.C|ORDEM(?: DE COMPRA)?|SOL|SOLIC|SOLICITACAO|PROCESSO|PROC|NF|NOTA|EMPENHO|CHAVE|CNPJ)[\s.:#Nº°-]*$");

    /// <summary>Números de cotação no nome da pasta. Com "ID", vale só o número dele.</summary>
    public static (string Number, bool Strong)[] Numbers(string name)
    {
        var text = InvoiceRules.Normalize(name);
        var strong = Strong.Matches(text).Select(m => m.Groups[1].Value).Distinct().ToArray();
        if (strong.Length > 0) return strong.Select(n => (n, true)).ToArray();
        return Seven.Matches(text).Where(m => !Other.IsMatch(text[..m.Index]))
            .Select(m => m.Value).Distinct().Select(n => (n, false)).ToArray();
    }

    public sealed record FileKind(string Kind, bool Signable, int Rank);

    /// <summary>Classifica os documentos da pasta da cotação. Só o relatório de produtos confirmados vai para assinatura.</summary>
    public static FileKind Classify(string fileName, string? number)
    {
        var name = InvoiceRules.Normalize(fileName);
        if (number != null && Regex.IsMatch(name, @"(?<![A-Z0-9])COTACAO[_\s-]*0*" + number + @"[_\s-]*RELATORIO"))
            return new("Relatório de produtos confirmados", true, 0);
        if (Regex.IsMatch(name, @"RELATORIO[_\s-]*DE[_\s-]*PRODUTOS[_\s-]*CONFIRMADOS"))
            return new("Relatório de produtos confirmados", true, 1);
        if (Regex.IsMatch(name, @"^R_SOL_COM|SOLICITACAO[_\s-]*DE[_\s-]*COMPRA|PEDIDO[_\s-]*DE[_\s-]*COMPRA"))
            return new("Pedido de compras", false, 2);
        if (Regex.IsMatch(name, @"(?<![A-Z])ATA(?![A-Z])")) return new("Ata", false, 3);
        if (Regex.IsMatch(name, @"BANCO[_\s-]*DE[_\s-]*PRECOS|^\d+_COTACAO_")) return new("Banco de Preços", false, 4);
        if (Regex.IsMatch(name, @"DIARIO[_\s-]*OFICIAL")) return new("Diário Oficial", false, 5);
        return new("Outro documento", false, 6);
    }

    public static string FolderUrl(string id) => "https://drive.google.com/drive/folders/" + id;
    public static string FileUrl(string id) => "https://drive.google.com/file/d/" + id + "/view";
}

public sealed class DriveIndex(GoogleDriveService drive, DriveState state, TimeProvider clock)
{
    private const int MaxFolders = 25000, MaxDepth = 12;

    public DriveSnapshot? Current => state.Snapshot;

    public DriveSnapshot Require() => state.Snapshot ?? throw new DriveException(409, state.Indexing
        ? "O índice do Google Drive está sendo montado. Tente novamente em alguns instantes."
        : state.IndexError ?? "O índice do Google Drive ainda não foi montado. Atualize o índice em Configurações → Google Drive.");

    /// <summary>Remonta a árvore inteira a partir da raiz. Uma montagem por vez.</summary>
    public async Task<DriveIndexStatus> RebuildAsync(CancellationToken token, bool manual = false)
    {
        if (manual && clock.GetUtcNow() - state.LastManualIndex < TimeSpan.FromSeconds(60) && state.Snapshot != null)
            throw new DriveException(429, "O índice acabou de ser atualizado. Aguarde um minuto.");
        if (!await state.IndexGate.WaitAsync(0, token)) return Status();
        state.Indexing = true;
        try
        {
            if (manual) state.LastManualIndex = clock.GetUtcNow();
            var root = await drive.FileAsync(drive.RootId, token);
            if (root.MimeType != GoogleDriveService.FolderType || root.Trashed)
                throw new DriveException(409, "O ID configurado não corresponde a uma pasta ativa do Google Drive.");
            var folders = new Dictionary<string, DriveFolder> { [root.Id] = new(root.Id, root.Name, null) };
            var level = new List<string> { root.Id };
            for (var depth = 0; level.Count > 0 && depth < MaxDepth; depth++)
            {
                var children = await drive.ChildrenAsync(level, true, token);
                var next = new List<string>();
                var parents = level.ToHashSet();
                foreach (var child in children)
                {
                    if (folders.ContainsKey(child.Id)) continue;
                    var parent = child.Parents.FirstOrDefault(parents.Contains);
                    if (parent == null) continue;
                    folders[child.Id] = new(child.Id, child.Name, parent);
                    next.Add(child.Id);
                    if (folders.Count > MaxFolders) throw new DriveException(507, "A pasta raiz tem pastas demais para indexar.");
                }
                level = next;
            }
            var numbers = new Dictionary<string, List<QuotationFolder>>();
            foreach (var folder in folders.Values)
                foreach (var (number, strong) in QuotationFolders.Numbers(folder.Name))
                {
                    if (!numbers.TryGetValue(number, out var list)) numbers[number] = list = [];
                    list.Add(new(folder.Id, strong));
                }
            state.Snapshot = new DriveSnapshot(root.Id, root.Name, folders, numbers, clock.GetUtcNow());
            state.IndexError = null;
            return Status();
        }
        catch (DriveException ex)
        {
            state.IndexError = ex.Message;
            throw;
        }
        finally
        {
            state.Indexing = false;
            state.IndexGate.Release();
        }
    }

    public DriveIndexStatus Status()
    {
        var snapshot = state.Snapshot;
        return new(snapshot?.Folders.Count ?? 0, snapshot?.Numbers.Count ?? 0, snapshot?.BuiltAt, state.Indexing,
            state.IndexError, snapshot?.RootName);
    }

    /// <summary>Pastas da cotação. Com "ID" no nome, a correspondência é forte e as fracas são descartadas.</summary>
    public DriveFolderMatch[] Find(string number)
    {
        var snapshot = Require();
        if (!snapshot.Numbers.TryGetValue(number, out var list)) return [];
        var strong = list.Where(f => f.Strong).ToList();
        return (strong.Count > 0 ? strong : list).Where(f => snapshot.Folders.ContainsKey(f.FolderId))
            .Select(f => new DriveFolderMatch(f.FolderId, snapshot.Folders[f.FolderId].Name, snapshot.Path(f.FolderId), f.Strong,
                QuotationFolders.FolderUrl(f.FolderId)))
            .OrderByDescending(f => f.Strong).ThenBy(f => f.Path, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public DriveFolderMatch Folder(string id)
    {
        var snapshot = Require();
        if (!snapshot.Folders.TryGetValue(id, out var folder))
            throw new DriveException(404, "Pasta fora da raiz configurada do Google Drive.");
        var strong = QuotationFolders.Numbers(folder.Name).Any(n => n.Strong);
        return new(id, folder.Name, snapshot.Path(id), strong, QuotationFolders.FolderUrl(id));
    }

    /// <summary>Documentos da pasta e de suas subpastas diretas, em ordem de relevância.</summary>
    public async Task<DriveFileView[]> FilesAsync(string folderId, string? number, CancellationToken token)
    {
        var snapshot = Require();
        if (!snapshot.Folders.ContainsKey(folderId)) throw new DriveException(404, "Pasta fora da raiz configurada do Google Drive.");
        var items = await drive.ChildrenAsync([folderId], false, token);
        var subfolders = items.Where(i => i.MimeType == GoogleDriveService.FolderType).Select(i => i.Id).Take(20).ToArray();
        if (subfolders.Length > 0)
            items.AddRange((await drive.ChildrenAsync(subfolders, false, token)).Where(i => i.MimeType != GoogleDriveService.FolderType));
        var names = items.Where(i => i.MimeType == GoogleDriveService.FolderType).ToDictionary(i => i.Id, i => i.Name);
        return items.Where(i => i.MimeType != GoogleDriveService.FolderType && GoogleDriveService.Downloadable(i))
            .Select(i =>
            {
                var kind = QuotationFolders.Classify(i.Name, number);
                var parent = i.Parents.FirstOrDefault(names.ContainsKey);
                return (Kind: kind, View: new DriveFileView(i.Id, GoogleDriveService.FileName(i), i.MimeType, i.Size, kind.Kind,
                    kind.Signable && (i.MimeType == "application/pdf" || i.Name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)),
                    i.Modified, QuotationFolders.FileUrl(i.Id), parent == null ? "" : names[parent]));
            })
            .OrderBy(x => x.Kind.Rank).ThenByDescending(x => x.View.Modified).Select(x => x.View).ToArray();
    }

    /// <summary>Baixa um arquivo somente se ele estiver em uma pasta da raiz indexada.</summary>
    public async Task<(DriveItem Item, byte[] Data)> DownloadAsync(string fileId, CancellationToken token)
    {
        var snapshot = Require();
        var item = await drive.FileAsync(fileId, token);
        if (item.Trashed || item.MimeType == GoogleDriveService.FolderType || !item.Parents.Any(snapshot.Folders.ContainsKey))
            throw new DriveException(404, "Arquivo fora das pastas de cotação indexadas.");
        return (item, await drive.DownloadAsync(item, token));
    }
}

/// <summary>Monta o índice ao iniciar e o renova periodicamente. Sem configuração, apenas aguarda.</summary>
public sealed class DriveIndexWorker(IServiceScopeFactory scopes, IConfiguration config, ILogger<DriveIndexWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var minutes = Math.Clamp(config.GetValue("GoogleDrive:IndexMinutes", 30), 0, 1440);
        if (minutes == 0) return;
        try { await Task.Delay(TimeSpan.FromSeconds(45), stoppingToken); }
        catch (OperationCanceledException) { return; }
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(Math.Max(minutes, 10)));
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var drive = scope.ServiceProvider.GetRequiredService<GoogleDriveService>();
                if (!drive.Ready) continue;
                await scope.ServiceProvider.GetRequiredService<DriveIndex>().RebuildAsync(stoppingToken);
                await scope.ServiceProvider.GetRequiredService<QuotationLocator>().RunAsync(stoppingToken);
                await scope.ServiceProvider.GetRequiredService<Purchasing.PurchaseSolicitationService>().SweepAsync("Fiora", stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested && ex is not OutOfMemoryException)
            { log.LogWarning("Índice do Google Drive não atualizado. Nova tentativa no próximo intervalo."); }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
