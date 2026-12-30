using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Fiora.Infrastructure.Json;
using Fiora.Models;
using Fiora.Services.Implementatios;
using Xunit;

namespace Fiora.Consumption.Tests;

public sealed class AutentiqueTests : IDisposable
{
    private static readonly string Fixture = Path.GetFullPath("../../../Fixtures/Autentique", AppContext.BaseDirectory);
    private readonly byte[] pdf = File.ReadAllBytes(Path.Combine(Fixture, "synthetic.pdf"));
    private readonly StampRegion[] fields = JsonSerializer.Deserialize<StampRegion[]>(File.ReadAllBytes(Path.Combine(Fixture, "regions.json")),
        new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
    private readonly string folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
    private readonly IDataProtectionProvider protection = new EphemeralDataProtectionProvider();
    private static readonly Responsible[] People = [
        new() { Field = "RECEBIMENTO", Name = "Teste A", Email = "a@example.invalid", Role = "Recebimento" },
        new() { Field = "ATESTO_1", Name = "Teste B", Email = "b@example.invalid", Role = "Gestora" },
        new() { Field = "ATESTO_2", Name = "Teste C", Email = "c@example.invalid", Role = "Diretor" }];

    private static string Key()
    {
        const string prefix = "3526111234567800019555001000002849112345678";
        var sum = prefix.Reverse().Select((ch,i) => (ch - '0') * (i % 8 + 2)).Sum();
        return prefix + ((11 - sum % 11) % 11 % 10);
    }

    private sealed class TestEnvironment : IWebHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Testing";
        public string WebRootPath { get; set; } = "";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public string ApplicationName { get; set; } = "Test";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed class Transport : HttpMessageHandler
    {
        public int Created;
        public int Links;
        public int Checks;
        public bool Timeout;
        public bool Signed;
        public int Downloads;
        public byte[]? Uploaded;
        public JsonElement Operations;
        public object[] Found = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            if (request.Method == HttpMethod.Get)
            {
                Assert.Null(request.Headers.Authorization);
                Assert.Equal("https://api.autentique.com.br/signed.pdf",request.RequestUri!.AbsoluteUri);
                Downloads++;
                return new(HttpStatusCode.OK) { Content = new ByteArrayContent("%PDF-%%EOF"u8.ToArray()) };
            }
            Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
            Assert.Equal("https://api.autentique.com.br/v2/graphql", request.RequestUri?.AbsoluteUri);
            if (request.Content is MultipartFormDataContent form)
            {
                Created++;
                var parts = form.ToArray();
                Assert.Equal(3, parts.Length);
                Operations = JsonSerializer.Deserialize<JsonElement>(await parts[0].ReadAsStringAsync(token));
                Assert.Contains("sandbox:true", Operations.GetProperty("query").GetString()!.Replace("\n",""));
                Assert.Equal("""{"0":["variables.file"]}""", await parts[1].ReadAsStringAsync(token));
                Uploaded = await parts[2].ReadAsByteArrayAsync(token);
                if (Timeout) throw new TaskCanceledException();
                return Response(new { createDocument = new { id = "doc", name = "BEE 2849",
                    files = new { original = "https://storage.googleapis.com/example.invalid/test.pdf" },
                    signatures = People.Reverse().Select(p => new { public_id = p.Field, email = p.Email, action = new { name = "SIGN" } }) } });
            }
            var body = await request.Content!.ReadAsStringAsync(token);
            if (body.Contains("files { signed }"))
                return Response(new {document = new {id="doc", sandbox=true,
                    files = new { signed="https://api.autentique.com.br/signed.pdf" },
                    signatures=People.Select((p,i)=> new { action=new {name="SIGN"},signed=Signed && i==0 ? new {created_at="2026-12-12"} : null }) }});
            if (body.Contains("createLinkToSignature"))
            {
                Links++;
                return Response(new { s0 = new { short_link = "https://assina.ae/teste" } });
            }
            Assert.Contains("onlySandbox: true", body);
            Checks++;
            return Response(new { documents = new { data = Found } });
        }
        private static HttpResponseMessage Response(object data) =>
            new(HttpStatusCode.OK) { Content = JsonContent.Create(new { data }) };
    }

    private AutentiqueService Make(Transport handler, bool sandbox = true)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection().Build();
        config["Autentique:Enabled"] = "true";
        config["Autentique:Sandbox"] = sandbox.ToString();
        config["Autentique:ApiToken"] = Guid.NewGuid().ToString();
        config["Autentique:StoragePath"] = folder;
        return new(new HttpClient(handler) { BaseAddress = new Uri("https://api.autentique.com.br/") },
            config, new SigningStore(config, protection, new TestEnvironment()), TimeProvider.System);
    }

    [Fact]
    public async Task OnlyOwnerCanDownloadLatestPartialPdfWithoutForwardingBearer()
    {
        var transport=new Transport();
        var service=Make(transport);
        await service.SendAsync("user",new SigningRequest(Key(),"BEE 2849",true,People,fields),pdf,default);
        Assert.Null(await service.LatestAsync("user",Key(),default));
        transport.Signed=true;
        await Assert.ThrowsAsync<SigningException>(()=>service.LatestAsync("other",Key(),default));
        Assert.Equal("%PDF-%%EOF"u8.ToArray(),await service.LatestAsync("user",Key(),default));
        Assert.Equal(1,transport.Downloads);
        Assert.Equal(1,transport.Created);
    }

    [Fact]
    public async Task LocalReceiptResumesOnlyTheSameOwnerAndEnvironmentWithoutCallingAutentique()
    {
        var transport = new Transport();
        var service = Make(transport);
        Assert.Null(service.Registered("user", Key()));
        Assert.Equal(400, Assert.Throws<SigningException>(() => service.Registered("user", "bad")).Status);
        var input = new SigningRequest(Key(), "BEE 2849", true, People, fields);
        var sent = await service.SendAsync("user", input, pdf, default);
        var resumed = Make(transport).Registered("user", Key());
        Assert.Equal("sent", resumed!.Status);
        Assert.Equal(sent.DocumentId, resumed.DocumentId);
        Assert.Equal(sent.Signers, resumed.Signers);
        Assert.Null(Make(transport, false).Registered("user", Key()));
        Assert.Equal(409, Assert.Throws<SigningException>(() => service.Registered("other", Key())).Status);
        Assert.Equal(1, transport.Created);
        Assert.Equal(1, transport.Links);
        Assert.Equal(0, transport.Checks);
    }

    [Fact]
    public async Task SendsStampedPdfOnlyAndReusesProtectedReceipt()
    {
        var transport = new Transport();
        var service = Make(transport);
        // Signatários fora de ordem: o servidor reordena para recebimento, gestora e diretor.
        var input = new SigningRequest(Key(), "BEE 2849", true, People.Reverse().ToArray(), fields);
        service.Configure(new() { Signers = People });
        Assert.Equal(People, Make(transport).Settings().Signers);
        var sent = await service.SendAsync("user", input, pdf, default);
        Assert.Equal("sent", sent.Status);
        Assert.Equal("RECEBIMENTO", sent.Signers[0].PublicId);
        Assert.Equal("https://assina.ae/teste", sent.Signers[0].Link);
        Assert.Equal("https://storage.googleapis.com/example.invalid/test.pdf", sent.DocumentUrl);
        Assert.Equal(pdf, transport.Uploaded);
        var values = transport.Operations.GetProperty("variables");
        Assert.True(values.GetProperty("document").GetProperty("sortable").GetBoolean());
        Assert.Equal(new[] { "RECEBIMENTO", "ATESTO_1", "ATESTO_2" }, values.GetProperty("signers").EnumerateArray()
            .Select(p => People.Single(x => x.Email == p.GetProperty("email").GetString()).Field).ToArray());
        Assert.False(values.GetProperty("document").GetProperty("new_signature_style").GetBoolean());
        foreach (var person in values.GetProperty("signers").EnumerateArray())
        {
            var field = fields.Single(f => f.Id == People.Single(p => p.Email == person.GetProperty("email").GetString()).Field);
            Assert.Equal("SIGN", person.GetProperty("action").GetString());
            var positions = person.GetProperty("positions").Deserialize<SignaturePosition[]>(
                new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
            AssertPlacement(field, positions);
        }
        Assert.Equal("doc", (await Make(transport).SendAsync("user", input, pdf, default)).DocumentId);
        await Assert.ThrowsAsync<SigningException>(() => service.SendAsync("other", input, pdf, default));
        Assert.Equal(1, transport.Created);
        Assert.Equal(1, transport.Links);
    }

    // Reconstitui a área visível com a calibração do PDF de referência.
    private static SigningBox Visible(StampRegion field, SignaturePosition position)
    {
        var date = position.Element == "DATE";
        var x = double.Parse(position.X, System.Globalization.CultureInfo.InvariantCulture) * field.PageWidth / 100;
        var y = double.Parse(position.Y, System.Globalization.CultureInfo.InvariantCulture) * field.PageHeight / 100;
        Assert.True(x >= 0 && y >= 0);
        var w = (date ? 130 : 144) * position.Scale;
        var h = (date ? 11 : 39) * position.Scale;
        return new(x + 64 - w / 2, y + (date ? 15.5 : 23.5) - h / 2, w, h);
    }

    private static void AssertPlacement(StampRegion field, SignaturePosition[] positions)
    {
        Assert.Equal(new[] { "SIGNATURE", "DATE" }, positions.Select(p => p.Element));
        var box = field.Signature;
        var bottom = 0d;
        foreach (var p in positions)
        {
            Assert.Equal(field.Page, p.Z);
            Assert.InRange(p.Scale, .5, 4);
            var ink = Visible(field, p);
            Assert.Equal(Math.Max(64, box.X + box.Width / 2), ink.X + ink.Width / 2, .00001);
            Assert.True(ink.X >= box.X + 1.99);
            Assert.InRange(ink.X + ink.Width, box.X, box.X + box.Width - 1.99);
            Assert.True(ink.Y >= box.Y + 1.99);
            Assert.InRange(ink.Y + ink.Height, box.Y, box.Y + box.Height - 1.99);
            if (p.Element == "DATE") Assert.Equal(bottom + 1.25, ink.Y, .00001);
            bottom = ink.Y + ink.Height;
        }
    }

    [Fact]
    public void LargerAttestationsAndCloserDatesStayBetweenOriginalStampTexts()
    {
        var config = new ConfigurationBuilder().Build();
        foreach (var field in fields)
        {
            var positions = SignaturePlacement.Positions(field, config);
            var receipt = field.Id == "RECEBIMENTO";
            var previousScale = receipt ? .805 : .610;
            Assert.Equal(previousScale, positions[1].Scale);
            if (receipt) Assert.Equal(previousScale, positions[0].Scale);
            else Assert.InRange(positions[0].Scale, previousScale * 1.29, previousScale * 1.30);
            var signature = Visible(field, positions[0]);
            var date = Visible(field, positions[1]);
            var unit = field.Width / (receipt ? 282 : 364);
            // Conferência independente pelos limites dos textos e da borda nos JPEGs.
            Assert.True(signature.Y > field.Y + (receipt ? 17 : 51) * unit);
            Assert.True(date.Y > signature.Y + signature.Height);
            Assert.True(date.Y + date.Height < field.Y + (receipt ? 118 : 134) * unit);
            // A data anterior atingia o contrato ou a borda inferior.
            var oldCenter = field.Signature.Y + 1 + 48 * previousScale + 2 + 15.5;
            Assert.True(date.Y + date.Height / 2 < oldCenter - 7);
        }
    }

    [Fact]
    public void RejectsUnplaceableOriginAndProtectsSmallReceiptAtPageEdge()
    {
        var config = new ConfigurationBuilder().Build();
        var receipt = fields.Single(f => f.Id == "RECEBIMENTO");
        var k = 36d / 89;
        var small = receipt with { Signature = new(9 * k, 23 * k, 264 * k, 36) };
        AssertPlacement(small, SignaturePlacement.Positions(small, config));
        Assert.Throws<SigningException>(() => SignaturePlacement.Positions(
            small with { Signature = new(0, 0, 96, 36) }, config));
    }

    [Theory]
    [InlineData(0, 1, 20, 30, 96, 36)]
    [InlineData(90, 2, 640, 502, 165, 55)]
    [InlineData(180, 3, 209, 625, 180, 44)]
    [InlineData(270, 4, 41, 20, 197, 42)]
    public void BothElementsStayInsideMovedOrResizedStamp(int angle, int page, double x, double y, double width, double height)
    {
        var config = new ConfigurationBuilder().Build();
        foreach (var field in fields)
        {
            var adjusted = field with { Rotation = angle, Page = page, PageWidth = angle % 180 == 0 ? 595 : 842,
                PageHeight = angle % 180 == 0 ? 842 : 595, Signature = new(x, y, width, height) };
            AssertPlacement(adjusted, SignaturePlacement.Positions(adjusted, config));
        }
        Assert.Throws<SigningException>(() => SignaturePlacement.Positions(fields[0] with {
            Signature = new(x,y,96,35) }, config));
    }

    [Fact]
    public async Task DiscardedSendingAllowsAnotherVersionAndIsNeverMistakenForIt()
    {
        var transport = new Transport();
        var service = Make(transport);
        var input = new SigningRequest(Key(), "BEE 2849", true, People, fields);
        var other = pdf.Concat("\n%nova versao"u8.ToArray()).ToArray();
        service.Discard("user", Key(), null);
        await service.SendAsync("user", input, pdf, default);
        Assert.Equal(422, (await Assert.ThrowsAsync<SigningException>(() => service.SendAsync("user", input, other, default))).Status);
        // Só quem enviou desconsidera, e só o envio que estava na tela.
        Assert.Equal(409, Assert.Throws<SigningException>(() => service.Discard("other", Key(), "doc")).Status);
        Assert.Equal(409, Assert.Throws<SigningException>(() => service.Discard("user", Key(), "antigo")).Status);
        Assert.Equal("sent", service.Registered("user", Key())!.Status);

        service.Discard("user", Key(), "doc");
        Assert.Null(service.Registered("user", Key()));
        Assert.Null(await service.LatestAsync("user", Key(), default));
        service.Discard("user", Key(), "doc");
        transport.Timeout = true;
        Assert.Equal("unknown", (await service.SendAsync("user", input, other, default)).Status);
        Assert.Equal(2, transport.Created);
        // O Autentique só lista o documento desconsiderado: ele não confirma o envio novo.
        var positions = transport.Operations.GetProperty("variables").GetProperty("signers").EnumerateArray()
            .ToDictionary(s => s.GetProperty("email").GetString()!, s => s.GetProperty("positions"));
        object Document(string id) => new { id, name = "BEE 2849", created_at = DateTimeOffset.UtcNow, files = new { original = "https://storage.googleapis.com/example.invalid/test.pdf" },
            signatures = People.Select(p => new { public_id = p.Field, email = p.Email, action = new { name = "SIGN" }, link = new { short_link = "https://assina.ae/teste" }, positions = positions[p.Email] }) };
        transport.Found = [Document("doc")];
        Assert.Equal("unknown", (await service.CheckAsync("user", new() { Key = Key(), Sandbox = true }, default)).Status);
        transport.Found = [Document("doc"), Document("novo")];
        var confirmed = await service.CheckAsync("user", new() { Key = Key(), Sandbox = true }, default);
        Assert.Equal(("sent", "novo"), (confirmed.Status, confirmed.DocumentId));
    }

    [Fact]
    public async Task InvalidPositionAndTimeoutNeverTriggerAnotherCreation()
    {
        var transport = new Transport { Timeout = true };
        var service = Make(transport);
        var input = new SigningRequest(Key(), "BEE 2849", true, People, fields);
        await Assert.ThrowsAsync<SigningException>(() => service.SendAsync("user", input with {
            Regions = [fields[0] with { X = 50 }, fields[1], fields[2]] }, pdf, default));
        await Assert.ThrowsAsync<SigningException>(() => service.SendAsync("user", input with { Sandbox = false }, pdf, default));
        await Assert.ThrowsAsync<SigningException>(() => service.SendAsync("user", input, "%PDF-1.7"u8.ToArray(), default));
        Assert.Equal(0, transport.Created);
        Assert.Equal("unknown", (await service.SendAsync("user", input, pdf, default)).Status);
        Assert.Equal("unknown", Make(transport).Registered("user", Key())!.Status);
        Assert.Equal(0, transport.Checks);
        Assert.Equal("unknown", (await Make(transport).SendAsync("user", input, pdf, default)).Status);
        Assert.Equal("unknown", (await service.CheckAsync("user", new() { Key = Key(), Sandbox = true }, default)).Status);
        Assert.Equal(1, transport.Created);
        Assert.Equal(1, transport.Checks);
    }

    public void Dispose() { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
}
