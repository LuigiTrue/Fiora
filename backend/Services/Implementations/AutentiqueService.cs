using System.Net;
using System.Net.Http.Headers;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text.Json;
using Fiora.Infrastructure.Json;
using Fiora.Models;
using Fiora.Services.Interfaces;

namespace Fiora.Services.Implementatios;

public sealed class AutentiqueService(HttpClient http, IConfiguration config, SigningStore store, TimeProvider clock)
    : IAutentiqueService
{
    private const string Defaults = "signers";
    private const string Selection = """
        id name created_at files { original }
        signatures { public_id email action { name } link { short_link } signed { created_at } }
        """;
    private bool Sandbox => config.GetValue("Autentique:Sandbox", true);
    private string? Token => config["Autentique:ApiToken"]?.Trim();
    private bool Enabled => config.GetValue<bool>("Autentique:Enabled");
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public SigningSettings Settings() => new(Enabled, !string.IsNullOrEmpty(Token), Sandbox,
        store.Read<SigningDefaults>(Defaults)?.Signers ?? []);

    public void Configure(SigningDefaults defaults)
    {
        ValidatePeople(defaults.Signers);
        using var guard = store.Lock(Defaults);
        store.Write(Defaults, defaults);
    }

    private static bool Text(string? value, int max) => !string.IsNullOrWhiteSpace(value) &&
        value.Length <= max && value == value.Trim() && !value.Any(char.IsControl);

    private static void ValidatePeople(Responsible[] people)
    {
        if (people is not { Length: 3 } || !SignaturePlacement.ValidFields(people.Select(s => s?.Field)) ||
            people.Any(s => !Text(s.Name, 120) || !Text(s.Role, 100) || !Text(s.Email, 254) ||
                !MailAddress.TryCreate(s.Email, out var email) || email.Address != s.Email || !email.Host.Contains('.')) ||
            people.Select(s => s.Email).Distinct(StringComparer.OrdinalIgnoreCase).Count() != 3)
            throw new SigningException(400, "Informe três responsáveis com nome, função e e-mails válidos e distintos.");
    }

    private string Check(string key, bool? sandbox)
    {
        if (!Enabled || string.IsNullOrEmpty(Token)) throw new SigningException(503, "A integração com o Autentique não está configurada.");
        if (sandbox != Sandbox) throw new SigningException(409, "O ambiente do Autentique mudou. Reabra o envio.");
        return RegistrationId(key, sandbox.Value);
    }

    private static string RegistrationId(string key, bool sandbox)
    {
        try { PortalDanfeService.ValidateKey(key); }
        catch (CaptureException) { throw new SigningException(400, "Chave da NF-e inválida."); }
        return SigningStore.Id(key, sandbox);
    }

    // Consulta somente o registro local. Nunca envia o documento nem cria links.
    public SigningReceipt? Registered(string owner, string key)
    {
        var sandbox = Sandbox;
        var id = RegistrationId(key, sandbox);
        var entry = store.Read<SigningEntry>(id);
        if (entry == null || entry.Receipt.Status == "rejected") return null;
        EnsureOwner(entry, owner);
        if (entry.Key != key || entry.Receipt.Sandbox != sandbox ||
            (entry.Receipt.Status == "sent" && string.IsNullOrWhiteSpace(entry.Receipt.DocumentId)))
            throw new SigningException(409, "Confira o registro do envio desta NF no Fiora.");
        return entry.Receipt;
    }

    public async Task<byte[]?> LatestAsync(string owner, string key, CancellationToken token)
    {
        Check(key, Sandbox);
        var receipt = Registered(owner,key);
        if (receipt?.Status != "sent" || receipt.DocumentId == null) return null;
        const string query = "query($id:UUID!) { document(id:$id) { id sandbox files { signed } signatures { action { name } signed { created_at } } } }";
        using var request = Request(JsonContent.Create(new { query, variables = new { id = receipt.DocumentId } }),Token!);
        using var response = await http.SendAsync(request,token);
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(token);
        var doc = Child(Child(body,"data"),"document");
        if (Value(doc,"id") != receipt.DocumentId || Child(doc,"sandbox").ValueKind != (Sandbox ? JsonValueKind.True : JsonValueKind.False)
            || Child(doc,"signatures").ValueKind != JsonValueKind.Array || Child(body,"errors").ValueKind == JsonValueKind.Array)
            throw new SigningException(502,"Não foi possível conferir a versão do documento no Autentique.");
        var signed = Child(doc,"signatures").EnumerateArray().Any(person =>
            Value(Child(person,"action"),"name") == "SIGN" && Value(Child(person,"signed"),"created_at") != null);
        if (!signed) return null;
        var url = SafeUrl(Value(Child(doc,"files"),"signed"),true)
            ?? throw new SigningException(409,"O Autentique ainda está preparando a versão assinada. Sincronize novamente.");
        // Client sem cabeçalhos de autenticação, redirecionamentos ou logs de URL.
        using var download = await http.GetAsync(url,token);
        download.EnsureSuccessStatusCode();
        var bytes = await download.Content.ReadAsByteArrayAsync(token);
        if (bytes.Length > 20 * 1024 * 1024 || !bytes.AsSpan().StartsWith("%PDF-"u8) || bytes.AsSpan().IndexOf("%%EOF"u8)<0)
            throw new SigningException(502,"PDF de assinatura inválido ou acima de 20 MiB.");
        return bytes;
    }

    private static HttpRequestMessage Request(HttpContent content, string token) =>
        new(HttpMethod.Post, "v2/graphql") { Content = content, Headers = { Authorization = new("Bearer", token) } };

    private static string? Value(JsonElement item, string key) =>
        item.ValueKind == JsonValueKind.Object && item.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() : null;
    private static JsonElement Child(JsonElement item, string key) =>
        item.ValueKind == JsonValueKind.Object && item.TryGetProperty(key, out var value) ? value : default;

    private static string? SafeUrl(string? url, bool document = false) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == "https" && uri.IsDefaultPort && uri.UserInfo == "" &&
        (uri.Host is "assina.ae" or "autentique.com.br" || uri.Host.EndsWith(".autentique.com.br", StringComparison.OrdinalIgnoreCase)
                || (document && uri.Host == "storage.googleapis.com"))
            ? url : null;

    private static void EnsureOwner(SigningEntry entry, string owner)
    {
        if (entry.Owner != owner) throw new SigningException(409, "Esta NF já possui uma solicitação em outra conta. Consulte o responsável.");
    }

    public async Task<SigningReceipt> SendAsync(string owner, SigningRequest input, byte[] pdf, CancellationToken token)
    {
        var id = Check(input.Key, input.Sandbox);
        if (!Text(input.Title, 150)) throw new SigningException(400, "Confira o título do documento.");
        ValidatePeople(input.Signers);
        SignaturePlacement.Validate(pdf, input.Regions);
        var digest = Convert.ToHexString(SHA256.HashData(pdf));
        var sandbox = input.Sandbox!.Value;
        using var guard = store.Lock(id);
        var old = store.Read<SigningEntry>(id);
        if (old is not null && old.Receipt.Status != "rejected")
        {
            EnsureOwner(old, owner);
            if (old.Digest != digest)
                throw new SigningException(422, "Já existe um registro para outra versão desta NF. Confira o documento no Autentique.");
            return old.Receipt;
        }

        var query = """
            mutation Fiora($document: DocumentInput!, $signers: [SignerInput!]!, $file: Upload!) {
              createDocument(document: $document, signers: $signers, file: $file, sandbox:
            """ + (sandbox ? "true" : "false") + ") { " + Selection + " } }";
        var placements = input.Regions.ToDictionary(f => f.Id, f => SignaturePlacement.Positions(f, config));
        var variables = new {
            document = new { name = input.Title, sortable = false, new_signature_style = false },
            signers = input.Signers.Select(s => new {
                email = s.Email, action = "SIGN",
                positions = placements[s.Field]
            }).ToArray(), file = (object?)null
        };
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(JsonSerializer.Serialize(new { query, variables }, Json)), "operations");
        form.Add(new StringContent("""{"0":["variables.file"]}"""), "map");
        form.Add(new ByteArrayContent(pdf) { Headers = { ContentType = new MediaTypeHeaderValue("application/pdf") } }, "0", "atesto.pdf");
        using var request = Request(form, Token!);
        token.ThrowIfCancellationRequested();
        var receipt = new SigningReceipt(input.Title, sandbox, "unknown", clock.GetUtcNow(), null, null,
            input.Signers.Select(s => new SignatureReceipt(s, null, null, "unknown")).ToArray());
        var entry = new SigningEntry(input.Key, digest, owner, input.Regions, receipt, placements);
        store.Write(id, entry);
        // Depois da reserva, a desconexão do navegador não deve descartar uma resposta válida.
        try
        {
            using var response = await http.SendAsync(request, CancellationToken.None);
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
            {
                store.Write(id, entry with { Receipt = receipt with { Status = "rejected" } });
                throw new SigningException(503, (int)response.StatusCode == 429 ? "Limite do Autentique atingido. Aguarde antes de tentar novamente."
                    : "Autentique recusou o acesso. Confira a credencial no servidor.");
            }
            var data = await response.Content.ReadFromJsonAsync<JsonElement>();
            var document = Child(Child(data, "data"), "createDocument");
            var errors = Child(data, "errors");
            if (document.ValueKind != JsonValueKind.Object && errors.ValueKind == JsonValueKind.Array &&
                errors.GetArrayLength() > 0 && errors.EnumerateArray().All(IsValidationError))
            {
                store.Write(id, entry with { Receipt = receipt with { Status = "rejected" } });
                throw new SigningException(400, "Autentique recusou os dados. Confira os signatários e a configuração dos campos.");
            }
            receipt = Parse(document, receipt);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException or NotSupportedException or IOException)
        {
            return receipt;
        }
        return await SaveReceipt(id, entry with { Receipt = receipt }, token);
    }

    private static bool IsValidationError(JsonElement e) =>
        Value(Child(e, "extensions"), "category") == "validation" ||
        Value(Child(e, "extensions"), "code") is "GRAPHQL_VALIDATION_FAILED" or "GRAPHQL_PARSE_FAILED";

    private static SigningReceipt Parse(JsonElement doc, SigningReceipt pending)
    {
        if (Value(doc, "id") is not { Length: > 0 } documentId) return pending;
        var result = pending with { DocumentId = documentId, DocumentUrl = SafeUrl(Value(Child(doc, "files"), "original"), document: true) };
        var signatures = Child(doc, "signatures");
        if (signatures.ValueKind != JsonValueKind.Array || Value(doc, "name") != pending.Title) return result;
        var people = new List<SignatureReceipt>();
        foreach (var expected in pending.Signers)
        {
            var matches = signatures.EnumerateArray().Where(s => string.Equals(Value(s, "email"), expected.Person.Email,
                StringComparison.OrdinalIgnoreCase) && Value(Child(s, "action"), "name") == "SIGN").ToList();
            if (matches.Count != 1 || Value(matches[0], "public_id") is not { Length: > 0 } publicId) return result;
            var link = SafeUrl(Value(Child(matches[0], "link"), "short_link"));
            people.Add(new(expected.Person, publicId, link, Value(Child(matches[0], "signed"), "created_at") == null ? "pending" : "signed"));
        }
        if (people.Select(p => p.PublicId).Distinct().Count() != 3) return result;
        return result with { Signers = people.ToArray(), Status = "sent",
            SentAt = DateTimeOffset.TryParse(Value(doc, "created_at"), out var sentAt) ? sentAt : pending.SentAt };
    }

    private async Task<SigningReceipt> SaveReceipt(string id, SigningEntry entry, CancellationToken token)
    {
        store.Write(id, entry);
        var receipt = entry.Receipt;
        if (receipt.Status != "sent" || receipt.Signers.All(s => s.Link != null) || token.IsCancellationRequested) return receipt;
        // Uma única operação com aliases para os links ausentes. Nunca repetir a criação do documento.
        var fields = receipt.Signers.Select((s, i) => s.Link != null ? "" :
            $"s{i}: createLinkToSignature(public_id: {JsonSerializer.Serialize(s.PublicId)}) {{ short_link }}");
        try
        {
            using var request = Request(JsonContent.Create(new { query = "mutation { " + string.Join(" ", fields) + " }" }), Token!);
            using var response = await http.SendAsync(request, token);
            if (!response.IsSuccessStatusCode) return receipt;
            var data = Child(await response.Content.ReadFromJsonAsync<JsonElement>(token), "data");
            var updated = receipt.Signers.Select((s,i) => s with {
                Link = s.Link ?? SafeUrl(Value(Child(data, $"s{i}"), "short_link"))
            }).ToArray();
            receipt = receipt with { Signers = updated };
            store.Write(id, entry with { Receipt = receipt });
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException or NotSupportedException or IOException)
        { /* Os pedidos já estão registrados, mesmo sem links. */ }
        return receipt;
    }

    public async Task<SigningReceipt> CheckAsync(string owner, SigningLookup lookup, CancellationToken token)
    {
        var id = Check(lookup.Key, lookup.Sandbox);
        using var guard = store.Lock(id);
        var entry = store.Read<SigningEntry>(id);
        if (entry == null || entry.Receipt.Status == "rejected")
            throw new SigningException(404, "Nenhum envio reservado. Você pode confirmar o envio.");
        EnsureOwner(entry, owner);
        var current = entry.Receipt;
        if (current.Status == "sent") return current;
        var filter = lookup.Sandbox ? ", onlySandbox: true" : "";
        var query = current.DocumentId is { } known
            ? "query { document(id: " + JsonSerializer.Serialize(known) + ") { " + Selection + " } }"
            : "query { documents(limit: 60, page: 1" + filter + ") { data { " +
              Selection + " signatures { positions { x y z element scale } } } } }";
        using var request = Request(JsonContent.Create(new { query }), Token!);
        using var response = await http.SendAsync(request, token);
        if (!response.IsSuccessStatusCode) return current;
        var data = Child(await response.Content.ReadFromJsonAsync<JsonElement>(token), "data");
        if (current.DocumentId != null)
        {
            var doc = Child(data, "document");
            if (Value(doc, "id") != current.DocumentId) return current;
            var resolved = Parse(doc, current);
            return resolved.Status != "sent" ? current : await SaveReceipt(id, entry with { Receipt = resolved }, token);
        }
        var docs = Child(Child(data, "documents"), "data");
        if (docs.ValueKind != JsonValueKind.Array) return current;
        var matches = docs.EnumerateArray().Where(doc =>
                DateTimeOffset.TryParse(Value(doc, "created_at"), out var time) &&
                (time - current.SentAt).Duration() < TimeSpan.FromMinutes(5) && SamePositions(doc, entry))
            .Select(doc => Parse(doc, current)).Where(r => r.Status == "sent").ToList();
        if (matches.Count != 1) return current;
        return await SaveReceipt(id, entry with { Receipt = matches[0] }, token);
    }

    private bool SamePositions(JsonElement document, SigningEntry entry)
    {
        var signatures = Child(document, "signatures");
        if (signatures.ValueKind != JsonValueKind.Array) return false;
        static bool Near(JsonElement v, string key, string expected) =>
            double.TryParse(Child(v, key).ToString(), System.Globalization.CultureInfo.InvariantCulture, out var n) &&
            Math.Abs(n - double.Parse(expected, System.Globalization.CultureInfo.InvariantCulture)) < .01;
        return entry.Receipt.Signers.All(s =>
        {
            var expected = entry.Positions?[s.Person.Field] ??
                [SignaturePlacement.LegacyPosition(entry.Regions.Single(r => r.Id == s.Person.Field), config)];
            return signatures.EnumerateArray().Any(sig =>
                string.Equals(Value(sig,"email"), s.Person.Email, StringComparison.OrdinalIgnoreCase) &&
                Child(sig, "positions") is { ValueKind: JsonValueKind.Array } positions &&
                positions.GetArrayLength() == expected.Length &&
                expected.All(pos => positions.EnumerateArray().Any(p => Value(p, "element") == pos.Element &&
                    Child(p,"z").ToString() == pos.Z.ToString() && Near(p,"x",pos.X) && Near(p,"y",pos.Y) &&
                    Near(p,"scale",pos.Scale.ToString(System.Globalization.CultureInfo.InvariantCulture)))));
        });
    }
}
