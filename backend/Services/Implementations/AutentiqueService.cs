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
    private static readonly string[] SigningOrder = ["RECEBIMENTO", "ATESTO_1", "ATESTO_2"];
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

    /// <summary>NF assinada por todos. Enquanto falta alguém, não há versão a guardar: ela se chamaria “ASSINADA” sem estar.</summary>
    public async Task<byte[]?> LatestAsync(string owner, string key, CancellationToken token)
    {
        Check(key, Sandbox);
        var receipt = Registered(owner,key);
        if (receipt?.Status != "sent" || receipt.DocumentId == null) return null;
        return (await Download(receipt.DocumentId, receipt.Signers.Length - 1, token)).Pdf;
    }

    public async Task<SignedVersion?> VersionAsync(string owner, string? kind, string key, int known, CancellationToken token)
    {
        Check(key, Sandbox);
        var receipt = kind == null ? Registered(owner, key) : RegisteredSupporting(owner, kind, key);
        return receipt?.Status != "sent" || receipt.DocumentId == null ? null : await Download(receipt.DocumentId, known, token);
    }

    /// <summary>
    /// Atualiza nos recibos quem já assinou, sem depender da conta que enviou. Recebe os registros do cofre (nota, entrada ou
    /// cotação), consulta vários documentos por pedido e devolve os que não puderam ser conferidos. Nada é enviado nem assinado.
    /// </summary>
    public async Task<string[]> RefreshAsync(string[] ids, CancellationToken token)
    {
        if (!Enabled || string.IsNullOrEmpty(Token)) throw new SigningException(503, "A integração com o Autentique não está configurada.");
        var pending = ids.Distinct().Select(id => (Id: id, Entry: store.Read<SigningEntry>(id)))
            .Where(e => e.Entry is { Receipt: { Status: "sent", DocumentId: not null } receipt } && receipt.Sandbox == Sandbox &&
                receipt.Signers.Any(s => s.Status != "signed")).ToArray();
        var failed = new List<string>();
        foreach (var group in pending.Chunk(10))
        {
            var fields = group.Select((e, i) => $"d{i}: document(id: {JsonSerializer.Serialize(e.Entry!.Receipt.DocumentId)}) {{ id sandbox " +
                "signatures { public_id email action { name } link { short_link } signed { created_at } } }");
            using var request = Request(JsonContent.Create(new { query = "query { " + string.Join(" ", fields) + " }" }), Token!);
            JsonElement data;
            try
            {
                using var response = await http.SendAsync(request, token);
                if (!response.IsSuccessStatusCode) throw Unavailable(response.StatusCode);
                data = Child(await response.Content.ReadFromJsonAsync<JsonElement>(token), "data");
            }
            catch (Exception ex) when (ex is HttpRequestException or JsonException or NotSupportedException or IOException ||
                ex is OperationCanceledException && !token.IsCancellationRequested)
            { throw Unavailable(null); }
            for (var i = 0; i < group.Length; i++)
            {
                var doc = Child(data, "d" + i);
                var (id, _) = group[i];
                if (Value(doc, "id") != group[i].Entry!.Receipt.DocumentId || Child(doc, "signatures").ValueKind != JsonValueKind.Array ||
                    Child(doc, "sandbox").ValueKind != (Sandbox ? JsonValueKind.True : JsonValueKind.False)) { failed.Add(id); continue; }
                IDisposable held;
                // Outra pessoa está enviando ou conferindo o mesmo documento: fica para a próxima verificação.
                try { held = store.Lock(id); }
                catch (SigningException e) when (e.Status == 409) { failed.Add(id); continue; }
                using var guard = held;
                var entry = store.Read<SigningEntry>(id);
                if (entry?.Receipt.DocumentId != Value(doc, "id")) { failed.Add(id); continue; }
                var people = Child(doc, "signatures").EnumerateArray().Where(s => Value(Child(s, "action"), "name") == "SIGN").ToArray();
                var signers = entry!.Receipt.Signers.Select(known =>
                {
                    var match = people.FirstOrDefault(s => Value(s, "public_id") is { } publicId && publicId == known.PublicId);
                    if (match.ValueKind != JsonValueKind.Object)
                        match = people.FirstOrDefault(s => string.Equals(Value(s, "email"), known.Person.Email, StringComparison.OrdinalIgnoreCase));
                    if (match.ValueKind != JsonValueKind.Object) return known;
                    // Assinatura já registrada não volta a ficar pendente.
                    return known with { Status = known.Status == "signed" || Value(Child(match, "signed"), "created_at") != null ? "signed" : "pending",
                        Link = known.Link ?? SafeUrl(Value(Child(match, "link"), "short_link")) };
                }).ToArray();
                if (!signers.SequenceEqual(entry.Receipt.Signers) || signers.Any(s => s.Link == null && s.Status != "signed"))
                    await SaveReceipt(id, entry with { Receipt = entry.Receipt with { Signers = signers } }, token);
            }
        }
        return failed.ToArray();
    }

    private static SigningException Unavailable(HttpStatusCode? status) => status == HttpStatusCode.TooManyRequests
        ? new(429, "Limite do Autentique atingido. Aguarde um minuto e verifique de novo.")
        : status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden ? new(503, "O Autentique recusou o acesso. Confira a credencial no servidor.")
        : new(503, "O Autentique não respondeu. Verifique de novo em alguns minutos.");

    /// <summary>PDF assinado de um registro do cofre, com quantas pessoas já assinaram.</summary>
    public async Task<SignedVersion?> SignedAsync(string id, CancellationToken token)
    {
        if (!Enabled || string.IsNullOrEmpty(Token)) throw new SigningException(503, "A integração com o Autentique não está configurada.");
        return store.Read<SigningEntry>(id) is { Receipt: { Status: "sent", DocumentId: { } document } receipt } && receipt.Sandbox == Sandbox
            ? await Download(document, 0, token) : null;
    }

    private async Task<SignedVersion> Download(string documentId, int known, CancellationToken token)
    {
        const string query = "query($id:UUID!) { document(id:$id) { id sandbox files { signed } signatures { action { name } signed { created_at } } } }";
        using var request = Request(JsonContent.Create(new { query, variables = new { id = documentId } }),Token!);
        using var response = await http.SendAsync(request,token);
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(token);
        var doc = Child(Child(body,"data"),"document");
        if (Value(doc,"id") != documentId || Child(doc,"sandbox").ValueKind != (Sandbox ? JsonValueKind.True : JsonValueKind.False)
            || Child(doc,"signatures").ValueKind != JsonValueKind.Array || Child(body,"errors").ValueKind == JsonValueKind.Array)
            throw new SigningException(502,"Não foi possível conferir a versão do documento no Autentique.");
        var people = Child(doc,"signatures").EnumerateArray().Where(person => Value(Child(person,"action"),"name") == "SIGN").ToArray();
        var signed = people.Count(person => Value(Child(person,"signed"),"created_at") != null);
        if (signed == 0 || signed <= known) return new(signed, people.Length, null);
        var url = SafeUrl(Value(Child(doc,"files"),"signed"),true)
            ?? throw new SigningException(409,"O Autentique ainda está preparando a versão assinada. Sincronize novamente.");
        // Client sem cabeçalhos de autenticação, redirecionamentos ou logs de URL.
        using var download = await http.GetAsync(url,token);
        download.EnsureSuccessStatusCode();
        var bytes = await download.Content.ReadAsByteArrayAsync(token);
        if (bytes.Length > 20 * 1024 * 1024 || !bytes.AsSpan().StartsWith("%PDF-"u8) || bytes.AsSpan().IndexOf("%%EOF"u8)<0)
            throw new SigningException(502,"PDF de assinatura inválido ou acima de 20 MiB.");
        return new(signed, people.Length, bytes);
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
        var placements = input.Regions.ToDictionary(f => f.Id, f => SignaturePlacement.Positions(f, config));
        // Ordem do processo: recebimento, gestora e diretor. Com sortable, o Autentique só libera cada assinatura após a anterior.
        var ordered = input.Signers.OrderBy(s => Array.IndexOf(SigningOrder, s.Field) is var i and >= 0 ? i : int.MaxValue).ToArray();
        return await Create(owner, id, input.Key, input.Title, input.Sandbox!.Value, ordered, input.Regions, placements,
            pdf, "atesto.pdf", "Já existe um registro para outra versão desta NF. Confira o documento no Autentique.", token);
    }

    // Documentos de apoio da NF (cotação e entrada): um único signatário, o responsável pelo recebimento.
    public static readonly string[] SupportingKinds = ["cotacao", "entrada"];

    private string SupportingId(string kind, string key, bool? sandbox)
    {
        if (!SupportingKinds.Contains(kind)) throw new SigningException(400, "Tipo de documento inválido.");
        return kind + "-" + Check(key, sandbox);
    }

    public async Task<SigningReceipt> SendSupportingAsync(string owner, SupportingSigningRequest input, byte[] pdf, StampRegion region,
        CancellationToken token)
    {
        var id = SupportingId(input.Kind, input.Key, input.Sandbox);
        if (!Text(input.Title, 150)) throw new SigningException(400, "Confira o título do documento.");
        var person = input.Signer;
        if (person is null || person.Field != "RECEBIMENTO" || !Text(person.Name, 120) || !Text(person.Role, 100) ||
            !Text(person.Email, 254) || !MailAddress.TryCreate(person.Email, out var email) || email.Address != person.Email ||
            !email.Host.Contains('.'))
            throw new SigningException(400, "Confira o nome, a função e o e-mail do responsável pelo recebimento.");
        if (!pdf.AsSpan().StartsWith("%PDF-"u8) || pdf.Length > 20 * 1024 * 1024 || region.Id != "RECEBIMENTO")
            throw new SigningException(400, "Envie o PDF de até 20 MiB e o local da assinatura.");
        var placements = new Dictionary<string, SignaturePosition[]> { ["RECEBIMENTO"] = SignaturePlacement.Positions(region, config) };
        return await Create(owner, id, input.Key, input.Title, input.Sandbox!.Value, [person], [region], placements,
            pdf, input.Kind + ".pdf", "Já existe um envio de outra versão deste documento. Confira-o no Autentique.", token);
    }

    public SigningReceipt? RegisteredSupporting(string owner, string kind, string key)
    {
        var sandbox = Sandbox;
        if (!SupportingKinds.Contains(kind)) throw new SigningException(400, "Tipo de documento inválido.");
        var entry = store.Read<SigningEntry>(kind + "-" + RegistrationId(key, sandbox));
        if (entry == null || entry.Receipt.Status == "rejected") return null;
        EnsureOwner(entry, owner);
        if (entry.Key != key || entry.Receipt.Sandbox != sandbox ||
            (entry.Receipt.Status == "sent" && string.IsNullOrWhiteSpace(entry.Receipt.DocumentId)))
            throw new SigningException(409, "Confira o registro do envio deste documento no Fiora.");
        return entry.Receipt;
    }

    public async Task<SigningReceipt> CheckSupportingAsync(string owner, string kind, SigningLookup lookup, CancellationToken token) =>
        await CheckEntry(owner, SupportingId(kind, lookup.Key, lookup.Sandbox), lookup.Sandbox, token);

    /// <summary>Versão assinada do documento de apoio. Com um só signatário, a primeira assinatura conclui o documento.</summary>
    public async Task<byte[]?> LatestSupportingAsync(string owner, string kind, string key, CancellationToken token)
    {
        SupportingId(kind, key, Sandbox);
        var receipt = RegisteredSupporting(owner, kind, key);
        if (receipt?.Status != "sent" || receipt.DocumentId == null) return null;
        return (await Download(receipt.DocumentId, 0, token)).Pdf;
    }

    private async Task<SigningReceipt> Create(string owner, string id, string key, string title, bool sandbox, Responsible[] signers,
        StampRegion[] regions, Dictionary<string, SignaturePosition[]> placements, byte[] pdf, string fileName, string conflict,
        CancellationToken token)
    {
        var digest = Convert.ToHexString(SHA256.HashData(pdf));
        using var guard = store.Lock(id);
        var old = store.Read<SigningEntry>(id);
        if (old is not null && old.Receipt.Status != "rejected")
        {
            EnsureOwner(old, owner);
            if (old.Digest != digest) throw new SigningException(422, conflict);
            return old.Receipt;
        }

        var query = """
            mutation Fiora($document: DocumentInput!, $signers: [SignerInput!]!, $file: Upload!) {
              createDocument(document: $document, signers: $signers, file: $file, sandbox:
            """ + (sandbox ? "true" : "false") + ") { " + Selection + " } }";
        var variables = new {
            document = new { name = title, sortable = signers.Length > 1, new_signature_style = false },
            signers = signers.Select(s => new {
                email = s.Email, action = "SIGN",
                positions = placements[s.Field]
            }).ToArray(), file = (object?)null
        };
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(JsonSerializer.Serialize(new { query, variables }, Json)), "operations");
        form.Add(new StringContent("""{"0":["variables.file"]}"""), "map");
        form.Add(new ByteArrayContent(pdf) { Headers = { ContentType = new MediaTypeHeaderValue("application/pdf") } }, "0", fileName);
        using var request = Request(form, Token!);
        token.ThrowIfCancellationRequested();
        var receipt = new SigningReceipt(title, sandbox, "unknown", clock.GetUtcNow(), null, null,
            signers.Select(s => new SignatureReceipt(s, null, null, "unknown")).ToArray());
        var entry = new SigningEntry(key, digest, owner, regions, receipt, placements);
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
        if (people.Count == 0 || people.Select(p => p.PublicId).Distinct().Count() != pending.Signers.Length) return result;
        return result with { Signers = people.ToArray(), Status = "sent",
            SentAt = DateTimeOffset.TryParse(Value(doc, "created_at"), out var sentAt) ? sentAt : pending.SentAt };
    }

    private async Task<SigningReceipt> SaveReceipt(string id, SigningEntry entry, CancellationToken token)
    {
        store.Write(id, entry);
        var receipt = entry.Receipt;
        if (receipt.Status != "sent" || receipt.Signers.All(s => s.Link != null || s.Status == "signed") || token.IsCancellationRequested) return receipt;
        // Uma única operação com aliases para os links ausentes. Nunca repetir a criação do documento.
        var fields = receipt.Signers.Select((s, i) => s.Link != null || s.Status == "signed" ? "" :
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

    public Task<SigningReceipt> CheckAsync(string owner, SigningLookup lookup, CancellationToken token) =>
        CheckEntry(owner, Check(lookup.Key, lookup.Sandbox), lookup.Sandbox, token);

    private async Task<SigningReceipt> CheckEntry(string owner, string id, bool sandbox, CancellationToken token)
    {
        using var guard = store.Lock(id);
        var entry = store.Read<SigningEntry>(id);
        if (entry == null || entry.Receipt.Status == "rejected")
            throw new SigningException(404, "Nenhum envio reservado. Você pode confirmar o envio.");
        EnsureOwner(entry, owner);
        var current = entry.Receipt;
        if (current.Status == "sent") return current;
        var filter = sandbox ? ", onlySandbox: true" : "";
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
