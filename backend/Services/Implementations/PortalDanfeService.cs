using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml;
using System.Xml.Linq;
using Fiora.Models;
using Fiora.Services.Interfaces;
using UglyToad.PdfPig;

namespace Fiora.Services.Implementatios;

public sealed class PortalDanfeService(HttpClient http, IConfiguration config, PortalDanfeLimit limit, TimeProvider clock)
    : IPortalDanfeService
{
    private sealed record PortalResponse(string Status, string Chave, Invoice Nota,
        [property: JsonPropertyName("pdf_base64")] byte[] Pdf,
        [property: JsonPropertyName("xml_base64")] byte[] Xml);
    private sealed record Invoice(int Numero, int? Serie, DateOnly Emissao,
        [property: JsonPropertyName("valor_total")] decimal? ValorTotal, string Situacao, Issuer Emitente);
    private sealed record Issuer(string Cnpj, string Nome);

    public async Task<CapturedInvoice> CaptureAsync(string key, CancellationToken token)
    {
        ValidateKey(key);
        if (!config.GetValue<bool>("PortalDanfe:Enabled"))
            throw new CaptureException(503, "A integração com o Portal Danfe está desativada.");

        token.ThrowIfCancellationRequested();
        limit.Reserve(key);
        try
        {
            using var response = await http.PostAsJsonAsync("api/v1/consulta", new { chave = key }, token);
            if (response.StatusCode != HttpStatusCode.OK) throw Failure(response);
            var data = await response.Content.ReadFromJsonAsync<PortalResponse>(token);
            if (data is not { Status: "ok", Nota.Emitente: not null, Pdf.Length: > 0, Xml.Length: > 0 }
                || data.Chave != key) throw InvalidResponse();
            return ValidateDocuments(data);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new CaptureException(504, "O Portal Danfe demorou para responder. Tente novamente em instantes.");
        }
        catch (HttpRequestException)
        {
            throw new CaptureException(503, "Não foi possível conectar ao Portal Danfe. Tente novamente mais tarde.");
        }
        catch (Exception ex) when (ex is JsonException or XmlException or FormatException or InvalidOperationException
            or NotSupportedException or ArgumentException or IOException)
        {
            throw InvalidResponse();
        }

        CaptureException Failure(HttpResponseMessage response)
        {
            var code = response.Headers.TryGetValues("X-Error-Code", out var codes) ? codes.FirstOrDefault() : null;
            var retry = response.Headers.RetryAfter;
            return response.StatusCode switch
            {
                HttpStatusCode.NotFound => new(404, "Nota não encontrada. Confira a chave de acesso."),
                HttpStatusCode.BadRequest when code == "data_fora_da_janela" =>
                    new(400, "A data de emissão está fora do período de consulta do Portal Danfe."),
                HttpStatusCode.BadRequest => new(400, "O Portal Danfe recusou a chave. Confira os 44 dígitos."),
                HttpStatusCode.TooManyRequests => limit.Pause(key, code, retry?.Delta ?? (retry?.Date - clock.GetUtcNow())),
                HttpStatusCode.RequestTimeout or HttpStatusCode.GatewayTimeout => new(504, "Tempo de consulta esgotado."),
                >= HttpStatusCode.InternalServerError => new(503, "Portal Danfe indisponível. Tente novamente mais tarde."),
                _ => InvalidResponse()
            };
        }
    }

    internal static void ValidateKey(string key)
    {
        if (key is not { Length: 44 } || !key.All(char.IsAsciiDigit) || key[20..22] != "55" ||
            int.Parse(key[4..6]) is < 1 or > 12 || key[25..34] == "000000000")
            throw new CaptureException(400, "Informe os 44 dígitos da chave de uma NF-e modelo 55.");

        int sum = 0;
        for (int i = 42; i >= 0; i--) sum += (key[i] - '0') * (2 + (42 - i) % 8);
        int remainder = sum % 11;
        if (key[43] - '0' != (remainder < 2 ? 0 : 11 - remainder))
            throw new CaptureException(400, "Dígito verificador inválido. Confira a chave da NF-e.");
    }

    private static CapturedInvoice ValidateDocuments(PortalResponse data)
    {
        var key = data.Chave;
        var note = data.Nota;
        if (note.Emitente.Cnpj != key[6..20] || note.Numero != int.Parse(key[25..34])
            || note.Serie != int.Parse(key[22..25]) || note.Emissao == default
            || note.ValorTotal is null or < 0 || string.IsNullOrWhiteSpace(note.Situacao))
            throw InvalidResponse();

        using var stream = new MemoryStream(data.Xml);
        using var reader = XmlReader.Create(stream, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 8 * 1024 * 1024
        });
        var root = XDocument.Load(reader).Root ?? throw InvalidResponse();
        var ns = root.Name.Namespace;
        var invoice = root.Name == ns + "nfeProc" ? root.Element(ns + "NFe") : root;
        var info = invoice?.Element(ns + "infNFe");
        var issuer = info?.Element(ns + "emit");
        var protocol = root.Element(ns + "protNFe")?.Element(ns + "infProt");
        if (invoice?.Name != ns + "NFe" || (string?)info?.Attribute("Id") != "NFe" + key ||
            issuer?.Element(ns + "CNPJ")?.Value != note.Emitente.Cnpj ||
            (protocol is not null && protocol.Element(ns + "chNFe")?.Value != key))
            throw InvalidResponse();

        var supplier = new[] { issuer!.Element(ns + "xFant")?.Value, issuer.Element(ns + "xNome")?.Value, note.Emitente.Nome }
            .FirstOrDefault(name => !string.IsNullOrWhiteSpace(name))?.Trim() ?? throw InvalidResponse();
        var status = note.Situacao.Trim();
        var irregular = !status.Equals("autorizada", StringComparison.OrdinalIgnoreCase);
        if (protocol?.Element(ns + "cStat")?.Value is string code && code is not ("100" or "150"))
        {
            irregular = true;
            status = code is "101" or "151" or "155" ? "Cancelada" : $"Irregular (cStat {code})";
        }

        if (!data.Pdf.AsSpan().StartsWith("%PDF-"u8) || data.Pdf.AsSpan().IndexOf("%%EOF"u8) < 0)
            throw InvalidResponse();
        try
        {
            using var pdf = PdfDocument.Open(data.Pdf);
            if (pdf.NumberOfPages < 1) throw InvalidResponse();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { throw InvalidResponse(); }

        // A presença de Signature ou protNFe não comprova assinatura nem autorização fiscal.
        return new(supplier, note.Emitente.Cnpj, note.Numero, note.Serie.Value, note.Emissao,
            note.ValorTotal.Value, status, irregular, false, data.Pdf, data.Xml);
    }

    private static CaptureException InvalidResponse() =>
        new(502, "O Portal Danfe retornou dados ou documentos inválidos. Nenhum arquivo foi salvo.");
}
