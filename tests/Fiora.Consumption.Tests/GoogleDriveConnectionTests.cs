using System.Net;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;
using Fiora.Models;
using Fiora.Services.Drive;
using Fiora.Infrastructure.Json;
using Xunit;

namespace Fiora.Consumption.Tests;

// Respostas simuladas do Google; nenhum dado real.
public class GoogleDriveConnectionTests
{
    private readonly Fake fake = new();
    private readonly GoogleDriveService service;
    private readonly DriveState state = new(TimeProvider.System);

    public GoogleDriveConnectionTests()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection().Build();
        config["Autentique:StoragePath"] = Directory.CreateTempSubdirectory().FullName;
        var store = new SigningStore(config, new EphemeralDataProtectionProvider(), new TestEnvironment());
        var options = Options.Create(new GoogleDriveOptions
        {
            ClientId = "123-teste.apps.googleusercontent.com", ClientSecret = "segredo-de-teste", RootFolderId = "PastaRaizDeTeste01",
        });
        service = new GoogleDriveService(new HttpClient(fake), options, state, store, TimeProvider.System);
    }

    private string Begin() => state.Begin("admin", "https://fiora.test/api/google-drive/retorno", out _);

    [Fact]
    public async Task ConnectionStoresTokenAndReadsAccount()
    {
        await service.CompleteAsync("admin", Begin(), "codigo", CancellationToken.None);

        var status = service.Status("https://fiora.test/api/google-drive/retorno");
        Assert.True(status.Connected);
        Assert.Equal("compras@example.com", status.Account);
        Assert.Equal(1, fake.TokenCalls);
    }

    [Fact]
    public async Task FailedAccountReadDoesNotKeepConnection()
    {
        fake.AboutStatus = HttpStatusCode.Forbidden;
        fake.AboutBody = """{"error":{"errors":[{"reason":"accessNotConfigured"}]}}""";

        var error = await Assert.ThrowsAsync<DriveException>(() => service.CompleteAsync("admin", Begin(), "codigo", CancellationToken.None));

        Assert.Equal("api", error.Code);
        Assert.False(service.Status("https://fiora.test/api/google-drive/retorno").Connected);
    }

    private sealed class Fake : HttpMessageHandler
    {
        public int TokenCalls;
        public HttpStatusCode AboutStatus = HttpStatusCode.OK;
        public string AboutBody = """{"user":{"emailAddress":"compras@example.com","displayName":"Compras"}}""";

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var url = request.RequestUri!.ToString();
            if (url.StartsWith("https://oauth2.googleapis.com/token", StringComparison.Ordinal))
            {
                TokenCalls++;
                return Json(HttpStatusCode.OK, """{"access_token":"acesso","refresh_token":"renovacao","expires_in":3600,"scope":"https://www.googleapis.com/auth/drive.readonly"}""");
            }
            if (url.StartsWith("https://www.googleapis.com/drive/v3/about", StringComparison.Ordinal))
            {
                Assert.Equal("acesso", request.Headers.Authorization?.Parameter);
                return Json(AboutStatus, AboutBody);
            }
            return Json(HttpStatusCode.NotFound, "{}");
        }

        private static Task<HttpResponseMessage> Json(HttpStatusCode status, string body) =>
            Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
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
}
