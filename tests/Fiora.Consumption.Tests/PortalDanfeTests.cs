using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Fiora.Services.Implementatios;
using Fiora.Services.Interfaces;
using Xunit;

namespace Fiora.Consumption.Tests;

public sealed class PortalDanfeTests
{
    private const string Cnpj = "12345678000195";
    private static readonly string Key = MakeKey(1);
    private static string MakeKey(int number)
    {
        string prefix = $"352611{Cnpj}55001{number:000000000}112345678";
        var sum = prefix.Reverse().Select((ch, i) => (ch - '0') * (i % 8 + 2)).Sum();
        return prefix + ((11 - sum % 11) % 11 % 10);
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = DateTimeOffset.UnixEpoch;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Fake(Func<HttpResponseMessage> reply) : HttpMessageHandler
    {
        public int Calls;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Calls++;
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("https://portaldanfe.com/api/v1/consulta", request.RequestUri!.AbsoluteUri);
            Assert.Equal("application/json", request.Content!.Headers.ContentType!.MediaType);
            var body = await request.Content.ReadFromJsonAsync<JsonElement>(token);
            Assert.Equal("chave", Assert.Single(body.EnumerateObject()).Name);
            return reply();
        }
    }

    private static PortalDanfeService Service(Fake fake, bool enabled = true)
    {
        var clock = new Clock();
        var config = new ConfigurationBuilder().AddInMemoryCollection().Build();
        config["PortalDanfe:Enabled"] = enabled.ToString();
        return new(new HttpClient(fake) { BaseAddress = new("https://portaldanfe.com/") }, config, new(clock), clock);
    }

    [Fact]
    public async Task InvalidAndDisabledNeverReachPortal()
    {
        var fake = new Fake(() => throw new Exception());
        foreach (var bad in new[] { "", Key[..43], Key + "0", Key[..43] + (Key[43] == '1' ? "2" : "1"), new string('0', 44) })
            Assert.Equal(400, (await Assert.ThrowsAsync<CaptureException>(() => Service(fake).CaptureAsync(bad, default))).Status);
        Assert.Equal(503, (await Assert.ThrowsAsync<CaptureException>(() => Service(fake, false).CaptureAsync(Key, default))).Status);
        Assert.Equal(0, fake.Calls);
    }

    private static string Xml(string key, string tradeName, string code = "100") =>
        $"""
        <nfeProc xmlns="http://www.portalfiscal.inf.br/nfe"><NFe><infNFe Id="NFe{key}">
        <emit><CNPJ>{Cnpj}</CNPJ><xNome>Razão Social</xNome><xFant>{tradeName}</xFant></emit>
        </infNFe></NFe><protNFe><infProt><chNFe>{key}</chNFe><cStat>{code}</cStat></infProt></protNFe></nfeProc>
        """;

    private static HttpResponseMessage Reply(string key, string xml, byte[] pdf, string status = "autorizada") =>
        new(HttpStatusCode.OK) { Content = JsonContent.Create(new
        {
            status = "ok", chave = key,
            nota = new { numero = 1, serie = 1, emissao = "2026-11-01", valor_total = 17.25m, situacao = status,
                emitente = new { cnpj = Cnpj, nome = "Nome" } },
            pdf_base64 = pdf, xml_base64 = Encoding.UTF8.GetBytes(xml)
        }) };

    [Theory]
    [InlineData("Loja", "Loja", "autorizada", "100", false)]
    [InlineData(" ", "Razão Social", "cancelada", "100", true)]
    [InlineData("", "Razão Social", "autorizada", "101", true)]
    public async Task PreservesFilesAndWarnsWithoutClaimingAuthenticity(string name, string expected, string status, string code, bool irregular)
    {
        var path = StockPdfFixture.Create();
        try
        {
            var pdf = await File.ReadAllBytesAsync(path);
            var xml = Xml(Key, name, code);
            var fake = new Fake(() => Reply(Key, xml, pdf, status));
            var service = Service(fake);
            var invoice = await service.CaptureAsync(Key, default);
            Assert.Equal(expected, invoice.Fornecedor);
            Assert.Equal(17.25m, invoice.ValorTotal);
            Assert.Equal(irregular, invoice.Irregular);
            Assert.False(invoice.OriginalFiscalVerificado);
            Assert.Equal(pdf, invoice.Pdf);
            Assert.Equal(Encoding.UTF8.GetBytes(xml), invoice.Xml);
            Assert.Equal(429, (await Assert.ThrowsAsync<CaptureException>(() => service.CaptureAsync(Key, default))).Status);
            Assert.Equal(1, fake.Calls);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task InvalidPayloadsAndMismatchedKeysAreRejected()
    {
        var path = StockPdfFixture.Create();
        try
        {
            var pdf = await File.ReadAllBytesAsync(path);
            var xml = Xml(Key, "Loja");
            foreach (var response in new[] {
                Reply(MakeKey(2), xml, pdf), Reply(Key, Xml(MakeKey(2), "Loja"), pdf),
                Reply(Key, "<!DOCTYPE nfeProc>" + xml, pdf), Reply(Key, "<bad", pdf), Reply(Key, xml, [1]),
                new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{") }
            })
            {
                var failure = await Assert.ThrowsAsync<CaptureException>(() => Service(new(() => response)).CaptureAsync(Key, default));
                Assert.Equal(502, failure.Status);
                Assert.DoesNotContain(Key, failure.Message);
            }
        }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData(404, 404)]
    [InlineData(503, 503)]
    [InlineData(500, 503)]
    [InlineData(429, 429)]
    [InlineData(408, 504)]
    [InlineData(400, 400)]
    public async Task MapsFailuresWithoutRetry(int http, int expected)
    {
        var fake = new Fake(() => new((HttpStatusCode)http) { Headers = { RetryAfter = new(TimeSpan.FromSeconds(71)) } });
        var service = Service(fake);
        var error = await Assert.ThrowsAsync<CaptureException>(() => service.CaptureAsync(Key, default));
        Assert.Equal(expected, error.Status);
        if (http == 429)
        {
            Assert.Equal(71, error.RetryAfter);
            Assert.Equal(429, (await Assert.ThrowsAsync<CaptureException>(() => service.CaptureAsync(MakeKey(2), default))).Status);
        }
        Assert.Equal(1, fake.Calls);
    }

    [Fact]
    public async Task TimeoutAndNetworkErrorsAreSafe()
    {
        var timeout = Service(new(() => throw new TaskCanceledException()));
        var unavailable = Service(new(() => throw new HttpRequestException()));
        Assert.Equal(504, (await Assert.ThrowsAsync<CaptureException>(() => timeout.CaptureAsync(Key, default))).Status);
        Assert.Equal(503, (await Assert.ThrowsAsync<CaptureException>(() => unavailable.CaptureAsync(Key, default))).Status);
    }

    [Fact]
    public void SlidingMinuteAndIssuerBackoff()
    {
        var clock = new Clock();
        var limit = new PortalDanfeLimit(clock);
        for (int i = 1; i <= 60; i++) limit.Reserve(MakeKey(i));
        clock.Now = clock.Now.AddSeconds(59);
        Assert.Equal(1, Assert.Throws<CaptureException>(() => limit.Reserve(MakeKey(61))).RetryAfter);
        clock.Now = clock.Now.AddSeconds(1);
        limit.Reserve(Key);
        limit.Pause(Key, "cota_cnpj", TimeSpan.FromHours(1));
        Assert.Equal(3600, Assert.Throws<CaptureException>(() => limit.Reserve(MakeKey(2))).RetryAfter);
    }
}
