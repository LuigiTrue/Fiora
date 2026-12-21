using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using Fiora.Infrastructure.Json;
using Fiora.Models;

namespace Fiora.Services.Drive;

public sealed class DriveException(int status, string message, string? code = null) : Exception(message)
{
    public int Status { get; } = status;
    /// <summary>Código curto usado no retorno da autorização. Nunca reflete texto do Google.</summary>
    public string Code { get; } = code ?? "falha";
}

public sealed record DriveItem(string Id, string Name, string MimeType, string[] Parents, long? Size,
    DateTimeOffset? Modified, bool Trashed);

/// <summary>Refresh token gravado pela conexão feita pelo Admin. Fica no cofre protegido do servidor.</summary>
public sealed record DriveToken(string RefreshToken, string? Account, DateTimeOffset ConnectedAt, string? ConnectedBy);

// Estado do processo: autorizações pendentes, token de acesso em memória e índice de pastas.
public sealed class DriveState(TimeProvider clock)
{
    public sealed record Pending(string Verifier, string User, string RedirectUri, DateTimeOffset Expires);
    private readonly ConcurrentDictionary<string, Pending> pending = new();
    internal readonly SemaphoreSlim TokenGate = new(1, 1);
    internal string? AccessToken;
    internal string? AccessFor;
    internal DateTimeOffset AccessExpires;
    internal readonly SemaphoreSlim IndexGate = new(1, 1);
    internal volatile DriveSnapshot? Snapshot;
    internal volatile string? IndexError;
    internal volatile bool Indexing;
    internal DateTimeOffset LastManualIndex;

    public string Begin(string user, string redirectUri, out string challenge)
    {
        var now = clock.GetUtcNow();
        foreach (var old in pending.Where(p => p.Value.Expires < now).Select(p => p.Key).ToArray())
            pending.TryRemove(old, out _);
        if (pending.Count > 50) throw new DriveException(429, "Muitas autorizações pendentes. Aguarde alguns minutos.");
        var state = Base64Url(RandomNumberGenerator.GetBytes(32));
        var verifier = Base64Url(RandomNumberGenerator.GetBytes(48));
        challenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        pending[state] = new(verifier, user, redirectUri, now.AddMinutes(10));
        return state;
    }

    public Pending? Take(string state) =>
        pending.TryRemove(state, out var item) && item.Expires >= clock.GetUtcNow() ? item : null;

    internal void Forget()
    {
        AccessToken = null;
        AccessFor = null;
        AccessExpires = default;
    }

    internal static string Base64Url(byte[] data) =>
        Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

public sealed class GoogleDriveService(HttpClient http, IOptions<GoogleDriveOptions> options, DriveState state,
    SigningStore store, TimeProvider clock)
{
    public const string Scope = "https://www.googleapis.com/auth/drive.readonly";
    public const string FolderType = "application/vnd.google-apps.folder";
    private const string TokenId = "google-drive-token";
    private const string Fields = "id,name,mimeType,parents,size,modifiedTime,trashed";
    private const int MaxDownload = 20 * 1024 * 1024;
    private static readonly Regex DriveId = new("^[A-Za-z0-9_-]{10,128}$");
    private GoogleDriveOptions Settings => options.Value;

    public static bool ValidId(string? id) => id != null && DriveId.IsMatch(id);
    public bool ClientConfigured => Settings.ClientId.Trim().EndsWith(".apps.googleusercontent.com", StringComparison.Ordinal) &&
        Settings.ClientSecret.Trim().Length >= 10 && !Settings.ClientSecret.Any(char.IsWhiteSpace);
    public bool RootConfigured => ValidId(Settings.RootFolderId.Trim());
    public string RootId => RootConfigured ? Settings.RootFolderId.Trim()
        : throw new DriveException(503, "Configure GoogleDrive__RootFolderId com o ID da pasta raiz das cotações.");

    private DriveToken? Stored()
    {
        try { return store.Read<DriveToken>(TokenId); }
        catch (Exception ex) when (ex is SigningException or CryptographicException or JsonException or IOException or UnauthorizedAccessException)
        { return null; }
    }

    private (string Token, string Source, DriveToken? Stored)? Credential()
    {
        var configured = Settings.RefreshToken.Trim();
        if (configured.Length > 0) return (configured, "Variável do servidor", null);
        return Stored() is { RefreshToken.Length: > 0 } saved ? (saved.RefreshToken, "Conexão pelo Fiora", saved) : null;
    }

    public bool Ready => ClientConfigured && RootConfigured && Credential() != null;

    public DriveStatus Status(string redirectUri)
    {
        var credential = Credential();
        var snapshot = state.Snapshot;
        return new(ClientConfigured, RootConfigured, credential != null, credential?.Source, credential?.Stored?.Account,
            credential?.Stored?.ConnectedAt, redirectUri,
            new(snapshot?.Folders.Count ?? 0, snapshot?.Numbers.Count ?? 0, snapshot?.BuiltAt, state.Indexing,
                state.IndexError, snapshot?.RootName));
    }

    public string AuthorizationUrl(string user, string redirectUri)
    {
        if (!ClientConfigured)
            throw new DriveException(503, "Configure GoogleDrive__ClientId e GoogleDrive__ClientSecret no servidor.", "config");
        var key = state.Begin(user, redirectUri, out var challenge);
        var query = new Dictionary<string, string>
        {
            ["client_id"] = Settings.ClientId.Trim(), ["redirect_uri"] = redirectUri, ["response_type"] = "code",
            ["scope"] = Scope, ["access_type"] = "offline", ["prompt"] = "consent", ["include_granted_scopes"] = "true",
            ["state"] = key, ["code_challenge"] = challenge, ["code_challenge_method"] = "S256",
        };
        return "https://accounts.google.com/o/oauth2/v2/auth?" +
            string.Join("&", query.Select(p => p.Key + "=" + Uri.EscapeDataString(p.Value)));
    }

    public async Task CompleteAsync(string user, string key, string code, CancellationToken token)
    {
        var pending = state.Take(key) ?? throw new DriveException(400, "A autorização expirou. Conecte novamente.", "estado");
        if (pending.User != user) throw new DriveException(403, "A autorização foi iniciada por outra conta.", "estado");
        if (code.Length is 0 or > 2048 || code.Any(char.IsControl))
            throw new DriveException(400, "Código de autorização inválido.", "token");
        var data = await Token(new()
        {
            ["code"] = code, ["client_id"] = Settings.ClientId.Trim(), ["client_secret"] = Settings.ClientSecret.Trim(),
            ["redirect_uri"] = pending.RedirectUri, ["grant_type"] = "authorization_code", ["code_verifier"] = pending.Verifier,
        }, token);
        var refresh = Text(data, "refresh_token");
        var scopes = (Text(data, "scope") ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (!scopes.Contains(Scope) && !scopes.Contains("https://www.googleapis.com/auth/drive"))
            throw new DriveException(403, "A autorização não incluiu a leitura do Google Drive.", "escopo");
        if (string.IsNullOrEmpty(refresh))
            throw new DriveException(502, "O Google não devolveu a autorização permanente. Remova o acesso do Fiora na conta Google e conecte novamente.", "token");
        Remember(data, refresh);
        // A leitura da conta usa a credencial gravada; sem ela, AccessAsync recusaria o acesso recém-obtido.
        var previous = Stored();
        using (store.Lock(TokenId))
            store.Write(TokenId, new DriveToken(refresh, "Conta Google", clock.GetUtcNow(), user));
        string account;
        try { account = await AccountAsync(token); }
        catch
        {
            using (store.Lock(TokenId))
            {
                if (previous != null) store.Write(TokenId, previous);
                else store.Delete(TokenId);
            }
            throw;
        }
        using (store.Lock(TokenId))
            store.Write(TokenId, new DriveToken(refresh, account, clock.GetUtcNow(), user));
    }

    public async Task DisconnectAsync(CancellationToken token)
    {
        var saved = Stored();
        if (saved != null)
        {
            try
            {
                using var content = new FormUrlEncodedContent(new Dictionary<string, string> { ["token"] = saved.RefreshToken });
                using var response = await http.PostAsync("https://oauth2.googleapis.com/revoke", content, token);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { /* A remoção local continua. */ }
            using (store.Lock(TokenId)) store.Delete(TokenId);
        }
        state.Forget();
    }

    private void Remember(JsonElement data, string refresh)
    {
        var access = Text(data, "access_token");
        if (string.IsNullOrEmpty(access)) throw new DriveException(502, "O Google não devolveu o acesso ao Drive.", "token");
        var seconds = data.TryGetProperty("expires_in", out var e) && e.TryGetInt32(out var s) ? s : 3600;
        state.AccessToken = access;
        state.AccessFor = Fingerprint(refresh);
        state.AccessExpires = clock.GetUtcNow().AddSeconds(Math.Clamp(seconds, 60, 7200) - 60);
    }

    /// <summary>Código de erro do Google reduzido a letras, números e sublinhado, seguro para log.</summary>
    public static string SafeCode(string? value)
    {
        var clean = new string((value ?? "").Where(c => char.IsAsciiLetterOrDigit(c) || c == '_').Take(40).ToArray());
        return clean.Length == 0 ? "desconhecido" : clean;
    }

    private static string Fingerprint(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    private async Task<JsonElement> Token(Dictionary<string, string> form, CancellationToken token)
    {
        using var content = new FormUrlEncodedContent(form);
        HttpResponseMessage response;
        try { response = await http.PostAsync("https://oauth2.googleapis.com/token", content, token); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !token.IsCancellationRequested)
        { throw new DriveException(503, "Falha na comunicação com o Google. Tente novamente.", "token"); }
        using (response)
        {
            JsonElement body;
            try { body = (await response.Content.ReadFromJsonAsync<JsonElement>(token)).Clone(); }
            catch (Exception ex) when (ex is JsonException or NotSupportedException)
            { throw new DriveException(502, "O Google devolveu uma resposta inesperada.", "token"); }
            if (response.IsSuccessStatusCode) return body;
            throw Text(body, "error") switch
            {
                "invalid_grant" => new DriveException(401,
                    "A autorização do Google Drive expirou ou foi revogada. Conecte a conta novamente em Configurações → Google Drive.", "token"),
                "invalid_client" or "unauthorized_client" => new DriveException(503,
                    "O Google recusou o cliente OAuth. Confira o ID e a chave secreta configurados no servidor.", "config"),
                "redirect_uri_mismatch" => new DriveException(400,
                    "O endereço de retorno não está autorizado no cliente OAuth. Cadastre o endereço mostrado em Configurações.", "config"),
                var other => new DriveException(502, $"O Google recusou a autorização ({SafeCode(other)}). Tente novamente.", "token")
            };
        }
    }

    private async Task<string> AccessAsync(CancellationToken token, bool renew = false)
    {
        if (!ClientConfigured) throw new DriveException(503, "Configure o cliente OAuth do Google Drive no servidor.");
        var credential = Credential() ?? throw new DriveException(503,
            "Conecte a conta Google em Configurações → Google Drive.");
        var fingerprint = Fingerprint(credential.Token);
        if (!renew && state.AccessToken != null && state.AccessFor == fingerprint && clock.GetUtcNow() < state.AccessExpires)
            return state.AccessToken;
        await state.TokenGate.WaitAsync(token);
        try
        {
            if (!renew && state.AccessToken != null && state.AccessFor == fingerprint && clock.GetUtcNow() < state.AccessExpires)
                return state.AccessToken;
            var data = await Token(new()
            {
                ["client_id"] = Settings.ClientId.Trim(), ["client_secret"] = Settings.ClientSecret.Trim(),
                ["refresh_token"] = credential.Token, ["grant_type"] = "refresh_token",
            }, token);
            Remember(data, credential.Token);
            return state.AccessToken!;
        }
        finally { state.TokenGate.Release(); }
    }

    private async Task<HttpResponseMessage> Send(string url, CancellationToken token)
    {
        for (var attempt = 0; ; attempt++)
        {
            var access = await AccessAsync(token, attempt > 0);
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", access);
            HttpResponseMessage response;
            try { response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token); }
            catch (TaskCanceledException) when (!token.IsCancellationRequested)
            { throw new DriveException(504, "O Google Drive demorou para responder. Tente novamente."); }
            catch (HttpRequestException)
            { throw new DriveException(503, "Falha na comunicação com o Google Drive. Tente novamente."); }
            if (response.StatusCode == HttpStatusCode.Unauthorized && attempt == 0)
            {
                response.Dispose();
                continue;
            }
            if (response.IsSuccessStatusCode) return response;
            var status = response.StatusCode;
            var reason = "";
            try { reason = await response.Content.ReadAsStringAsync(token); }
            catch (Exception ex) when (ex is HttpRequestException or IOException) { }
            response.Dispose();
            throw status switch
            {
                HttpStatusCode.NotFound => new DriveException(404, "Arquivo ou pasta não encontrado no Google Drive, ou sem acesso pela conta conectada."),
                HttpStatusCode.Unauthorized => new DriveException(401, "O Google recusou o acesso. Conecte a conta novamente em Configurações → Google Drive."),
                HttpStatusCode.TooManyRequests => new DriveException(429, "Limite de consultas ao Google Drive atingido. Aguarde alguns minutos."),
                HttpStatusCode.Forbidden when reason.Contains("RateLimitExceeded", StringComparison.OrdinalIgnoreCase)
                    || reason.Contains("rateLimit", StringComparison.OrdinalIgnoreCase) =>
                    new DriveException(429, "Limite de consultas ao Google Drive atingido. Aguarde alguns minutos."),
                HttpStatusCode.Forbidden when reason.Contains("accessNotConfigured", StringComparison.OrdinalIgnoreCase)
                    || reason.Contains("SERVICE_DISABLED", StringComparison.Ordinal) =>
                    new DriveException(503, "A Google Drive API não está ativada no projeto do Google Cloud.", "api"),
                HttpStatusCode.Forbidden when reason.Contains("cannotDownloadFile", StringComparison.OrdinalIgnoreCase)
                    || reason.Contains("downloadQuota", StringComparison.OrdinalIgnoreCase) =>
                    new DriveException(403, "O Google Drive não permite baixar este arquivo com a conta conectada."),
                HttpStatusCode.Forbidden => new DriveException(403, "A conta conectada não tem acesso a este item do Google Drive."),
                _ => new DriveException(503, "O Google Drive está indisponível. Tente novamente mais tarde.")
            };
        }
    }

    private async Task<JsonElement> Json(string url, CancellationToken token)
    {
        using var response = await Send(url, token);
        try { return (await response.Content.ReadFromJsonAsync<JsonElement>(token)).Clone(); }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or HttpRequestException or IOException)
        { throw new DriveException(502, "O Google Drive devolveu dados inesperados. Tente novamente."); }
    }

    private static string? Text(JsonElement item, string key) =>
        item.ValueKind == JsonValueKind.Object && item.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() : null;

    private static DriveItem Item(JsonElement f)
    {
        var id = Text(f, "id");
        if (!ValidId(id)) throw new DriveException(502, "O Google Drive devolveu um identificador inesperado.");
        var parents = f.TryGetProperty("parents", out var p) && p.ValueKind == JsonValueKind.Array
            ? p.EnumerateArray().Select(x => x.GetString()).OfType<string>().Where(ValidId).ToArray() : [];
        long? size = long.TryParse(Text(f, "size"), out var bytes) ? bytes : null;
        DateTimeOffset? modified = DateTimeOffset.TryParse(Text(f, "modifiedTime"), out var at) ? at : null;
        var name = (Text(f, "name") ?? "").Trim();
        return new(id!, name.Length > 255 ? name[..255] : name, Text(f, "mimeType") ?? "",
            parents, size, modified, f.TryGetProperty("trashed", out var t) && t.ValueKind == JsonValueKind.True);
    }

    public async Task<string> AccountAsync(CancellationToken token)
    {
        var data = await Json("https://www.googleapis.com/drive/v3/about?fields=user(emailAddress,displayName)", token);
        var user = data.TryGetProperty("user", out var u) ? u : default;
        return Text(user, "emailAddress") ?? Text(user, "displayName") ?? "Conta Google";
    }

    public async Task<DriveItem> FileAsync(string id, CancellationToken token)
    {
        if (!ValidId(id)) throw new DriveException(400, "Identificador do Google Drive inválido.");
        return Item(await Json($"https://www.googleapis.com/drive/v3/files/{id}?supportsAllDrives=true&fields={Fields}", token));
    }

    /// <summary>Filhos diretos das pastas informadas, em lotes. Apenas itens fora da lixeira.</summary>
    public async Task<List<DriveItem>> ChildrenAsync(IReadOnlyCollection<string> parents, bool foldersOnly, CancellationToken token)
    {
        var result = new List<DriveItem>();
        foreach (var batch in parents.Where(ValidId).Distinct().Chunk(30))
        {
            var filter = "trashed = false" + (foldersOnly ? $" and mimeType = '{FolderType}'" : "") +
                " and (" + string.Join(" or ", batch.Select(id => $"'{id}' in parents")) + ")";
            string? page = null;
            var pages = 0;
            do
            {
                var url = "https://www.googleapis.com/drive/v3/files?pageSize=1000&supportsAllDrives=true&includeItemsFromAllDrives=true" +
                    $"&fields=nextPageToken,files({Fields})&q={Uri.EscapeDataString(filter)}" +
                    (page == null ? "" : "&pageToken=" + Uri.EscapeDataString(page));
                var data = await Json(url, token);
                if (data.TryGetProperty("files", out var files) && files.ValueKind == JsonValueKind.Array)
                    result.AddRange(files.EnumerateArray().Select(Item).Where(i => !i.Trashed));
                page = Text(data, "nextPageToken");
                if (++pages > 200) throw new DriveException(502, "A listagem do Google Drive não terminou. Tente novamente.");
            } while (!string.IsNullOrEmpty(page));
        }
        return result;
    }

    /// <summary>
    /// PDFs criados ou alterados no intervalo [from, to), em todos os drives que a conta enxerga. Quem chama filtra pelas
    /// pastas do índice. Limite de 20 páginas de 1.000 arquivos.
    /// </summary>
    public async Task<List<DriveItem>> PdfsChangedAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken token)
    {
        static string At(DateTimeOffset at) => at.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture);
        var filter = $"trashed = false and mimeType = 'application/pdf' and ((createdTime >= '{At(from)}' and createdTime < '{At(to)}')" +
            $" or (modifiedTime >= '{At(from)}' and modifiedTime < '{At(to)}'))";
        var result = new List<DriveItem>();
        string? page = null;
        var pages = 0;
        do
        {
            var url = "https://www.googleapis.com/drive/v3/files?pageSize=1000&supportsAllDrives=true&includeItemsFromAllDrives=true&corpora=allDrives" +
                $"&fields=nextPageToken,files({Fields})&q={Uri.EscapeDataString(filter)}" + (page == null ? "" : "&pageToken=" + Uri.EscapeDataString(page));
            var data = await Json(url, token);
            if (data.TryGetProperty("files", out var files) && files.ValueKind == JsonValueKind.Array)
                result.AddRange(files.EnumerateArray().Select(Item).Where(i => !i.Trashed));
            page = Text(data, "nextPageToken");
            if (++pages >= 20 && !string.IsNullOrEmpty(page))
                throw new DriveException(413, "Arquivos demais no período. Escolha um intervalo menor.");
        } while (!string.IsNullOrEmpty(page));
        return result;
    }

    private static readonly Dictionary<string, string> Exports = new()
    {
        ["application/vnd.google-apps.document"] = "application/pdf",
        ["application/vnd.google-apps.spreadsheet"] = "application/pdf",
        ["application/vnd.google-apps.presentation"] = "application/pdf",
    };

    public static bool Downloadable(DriveItem item) => !item.MimeType.StartsWith("application/vnd.google-apps.", StringComparison.Ordinal)
        || Exports.ContainsKey(item.MimeType);

    /// <summary>Nome usado ao gravar: arquivos do Google Docs viram PDF.</summary>
    public static string FileName(DriveItem item)
    {
        var name = new string(item.Name.Select(c => char.IsControl(c) || "/\\:*?\"<>|".Contains(c) ? ' ' : c).ToArray()).Trim().TrimStart('.', '~');
        if (name.Length == 0) name = "documento";
        if (Exports.ContainsKey(item.MimeType) && !name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)) name += ".pdf";
        return name.Length > 200 ? name[..200] : name;
    }

    public async Task<byte[]> DownloadAsync(DriveItem item, CancellationToken token)
    {
        if (!Downloadable(item)) throw new DriveException(415, "Este tipo de item do Google Drive não pode ser baixado.");
        if (item.Size is > MaxDownload) throw new DriveException(413, "Arquivo acima de 20 MiB.");
        var url = Exports.TryGetValue(item.MimeType, out var export)
            ? $"https://www.googleapis.com/drive/v3/files/{item.Id}/export?mimeType={Uri.EscapeDataString(export)}"
            : $"https://www.googleapis.com/drive/v3/files/{item.Id}?alt=media&supportsAllDrives=true";
        using var response = await Send(url, token);
        if (response.Content.Headers.ContentLength is > MaxDownload) throw new DriveException(413, "Arquivo acima de 20 MiB.");
        await using var stream = await response.Content.ReadAsStreamAsync(token);
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(chunk, token)) > 0)
        {
            if (buffer.Length + read > MaxDownload) throw new DriveException(413, "Arquivo acima de 20 MiB.");
            buffer.Write(chunk, 0, read);
        }
        return buffer.ToArray();
    }

    public async Task<DriveConnection> TestAsync(CancellationToken token)
    {
        var account = await AccountAsync(token);
        var root = await FileAsync(RootId, token);
        if (root.MimeType != FolderType || root.Trashed)
            throw new DriveException(409, "O ID configurado não corresponde a uma pasta ativa do Google Drive.");
        var children = await ChildrenAsync([root.Id], true, token);
        return new(account, root.Name, children.Count, clock.GetUtcNow());
    }
}
