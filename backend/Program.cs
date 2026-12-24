using Fiora.Services.Tracking;
using Microsoft.AspNetCore.Mvc;
using Fiora.Api;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Infrastructure.Identity;
using Fiora.Services.Implementatios;
using Fiora.Services.Import;
using Fiora.Infrastructure.Json;
using Fiora.Models;
using Fiora.Services.Import.Interfaces;
using Fiora.Services.Interfaces;

var builder = WebApplication.CreateBuilder(args);

var port = Environment.GetEnvironmentVariable("PORT");
if (!string.IsNullOrWhiteSpace(port))
    builder.WebHost.UseUrls($"http://0.0.0.0:{port}");

builder.Services.AddControllers(o => o.Filters.Add<CsrfFilter>());
builder.Services.AddProblemDetails();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(o =>
{
    o.SupportNonNullableReferenceTypes();
    o.AddSecurityDefinition("Identity", new() { Type = Microsoft.OpenApi.Models.SecuritySchemeType.ApiKey,
        In = Microsoft.OpenApi.Models.ParameterLocation.Cookie, Name = ".AspNetCore.Identity.Application" });
    o.OperationFilter<ApiOperationFilter>();
});
builder.Services.AddHttpContextAccessor();
builder.Services.AddAntiforgery(o =>
{
    o.HeaderName = "X-CSRF-TOKEN";
    o.Cookie.HttpOnly = true;
    o.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
});
// Fora do contêiner local as chaves ficam em memória. Em produção, o caminho aponta para o disco persistente,
// pois elas protegem cookies, tickets e os dados fiscais gravados no banco.
var keysPath = builder.Configuration["DataProtection:KeysPath"];
var dataProtection = builder.Services.AddDataProtection();
if (!string.IsNullOrWhiteSpace(keysPath))
    dataProtection.PersistKeysToFileSystem(Directory.CreateDirectory(keysPath));
builder.Services.AddDbContextFactory<AppDbContext>(options =>
{
    options.UseNpgsql(DatabaseConnectionString.GetRequired(builder.Configuration, builder.Environment.EnvironmentName));
});
builder.Services.AddIdentity<ApplicationUser, IdentityRole>(options =>
{
    options.User.RequireUniqueEmail = true;
    options.SignIn.RequireConfirmedAccount = false;

    options.Password.RequiredLength = 8;
    options.Password.RequireDigit = true;
    options.Password.RequireLowercase = true;
    options.Password.RequireUppercase = true;
    options.Password.RequireNonAlphanumeric = true;

    options.Lockout.AllowedForNewUsers = true;
    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
})
    .AddEntityFrameworkStores<AppDbContext>()
    .AddDefaultTokenProviders();
builder.Services.ConfigureApplicationCookie(options =>
{
    options.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = 401; return Task.CompletedTask; };
    options.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = 403; return Task.CompletedTask; };
    options.Events.OnValidatePrincipal = SessionValidation.ValidateAsync;
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
        ? CookieSecurePolicy.SameAsRequest
        : CookieSecurePolicy.Always;
    options.SlidingExpiration = true;
    options.ExpireTimeSpan = TimeSpan.FromHours(8);
});
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(Access.ReadModules, p => p.RequireRole(AuthRoles.All));
    options.AddPolicy(Access.EditOperations, p => p.RequireRole(AuthRoles.Admin, AuthRoles.Farmacia, AuthRoles.Almoxarifado));
});
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownNetworks.Clear();
    options.KnownProxies.Clear();
});

// Application services
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<TrackingCache>();
builder.Services.AddSingleton<SyncGate>();
builder.Services.AddSingleton<TrackingClock>();
builder.Services.AddScoped<InvoiceRules>();
builder.Services.AddScoped<InvoiceRegister>();
builder.Services.AddScoped<InvoiceProducts>();
builder.Services.AddScoped<TrackingBridge>();
builder.Services.AddScoped<InvoiceDocuments>();
builder.Services.AddScoped<TrackingDashboard>();
builder.Services.AddScoped<InvoiceSync>();
builder.Services.AddHostedService<InvoiceWorker>();
builder.Services.AddScoped<IPurchaseRequestService, Fiora.Services.Purchasing.PurchaseRequestService>();
builder.Services.AddScoped<IDanfeService, DanfeService>();
builder.Services.Configure<TrelloOptions>(builder.Configuration.GetSection("Trello"));
builder.Services.AddSingleton<TrelloState>();
builder.Services.AddScoped<IInvoiceCardService, InvoiceCardService>();
builder.Services.AddHttpClient<ITrelloService, TrelloService>(client =>
{
    client.BaseAddress = new Uri("https://api.trello.com/1/");
    client.Timeout = TimeSpan.FromSeconds(12);
    client.MaxResponseContentBufferSize = 8 * 1024 * 1024;
}).RemoveAllLoggers().ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
builder.Services.AddSingleton<SigningStore>();
builder.Services.AddHttpClient<IAutentiqueService, AutentiqueService>(client =>
{
    client.BaseAddress = new Uri("https://api.autentique.com.br/");
    client.Timeout = TimeSpan.FromSeconds(22);
    client.MaxResponseContentBufferSize = 20 * 1024 * 1024;
}).RemoveAllLoggers().ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
builder.Services.Configure<GoogleDriveOptions>(builder.Configuration.GetSection("GoogleDrive"));
builder.Services.AddSingleton<Fiora.Services.Drive.DriveState>();
builder.Services.AddHttpClient<Fiora.Services.Drive.GoogleDriveService>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(30);
    client.MaxResponseContentBufferSize = 25 * 1024 * 1024;
}).RemoveAllLoggers().ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
builder.Services.AddScoped<Fiora.Services.Drive.DriveIndex>();
builder.Services.AddScoped<Fiora.Services.Drive.QuotationLocator>();
builder.Services.AddScoped<Fiora.Services.Purchasing.PurchaseSolicitationService>();
builder.Services.AddHostedService<Fiora.Services.Drive.DriveIndexWorker>();
builder.Services.AddHttpClient<Fiora.Services.Intelligence.IpcaService>(client =>
{
    client.BaseAddress = new Uri("https://api.bcb.gov.br/");
    client.Timeout = TimeSpan.FromSeconds(20);
    client.MaxResponseContentBufferSize = 1024 * 1024;
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
builder.Services.AddHostedService<Fiora.Services.Intelligence.IpcaWorker>();
builder.Services.AddScoped<Fiora.Services.Intelligence.StockAttentionService>();
builder.Services.AddScoped<Fiora.Services.Intelligence.CriticalDismissals>();
builder.Services.AddScoped<Fiora.Services.Documents.SupportingPdf>();
builder.Services.AddSingleton<PortalDanfeLimit>();
builder.Services.AddHttpClient<IPortalDanfeService, PortalDanfeService>(client =>
{
    client.BaseAddress = new Uri("https://portaldanfe.com/");
    client.Timeout = TimeSpan.FromSeconds(30);
    client.MaxResponseContentBufferSize = 20 * 1024 * 1024;
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
builder.Services.AddScoped<ISupplierService, SupplierService>();
builder.Services.AddScoped<IQuotationService, QuotationService>();
builder.Services.AddScoped<IStockJsonService, StockJsonService>();

builder.Services.AddScoped<IUserSettingsService, UserSettingsService>();
builder.Services.AddScoped<IJsonImportService, JsonImportService>();

// Consultas, análises e importadores.
builder.Services.AddScoped<IStockExpiryRiskService, StockExpiryRiskService>();
builder.Services.AddScoped<IStockTransferQueryService, StockTransferQueryService>();
builder.Services.AddScoped<IConsumptionAnalysisService, ConsumptionAnalysisService>();
builder.Services.AddScoped<StockProductSettings>();
builder.Services.AddScoped<Fiora.Services.Purchasing.KitService>();
builder.Services.AddScoped<Fiora.Services.Purchasing.QuotationReportService>();
builder.Services.AddScoped<Fiora.Services.Purchasing.DeliveryTracking>();
builder.Services.AddScoped<Fiora.Services.Import.StockPositionService>();
builder.Services.AddScoped<Fiora.Services.Purchasing.AccuracyService>();
builder.Services.AddScoped<Fiora.Services.Replenishment.StockCheckService>();
builder.Services.AddScoped<Fiora.Services.Replenishment.ProductCatalogService>();
builder.Services.AddScoped<Fiora.Services.Replenishment.ReplenishmentPlanService>();
builder.Services.AddScoped<Fiora.Services.Intelligence.DataHealthService>();
builder.Services.AddScoped<Fiora.Services.Intelligence.AbcXyzService>();
builder.Services.AddScoped<Fiora.Services.Intelligence.ProductFamilyService>();
builder.Services.AddScoped<Fiora.Services.Intelligence.HomeDashboardService>();
builder.Services.AddScoped<Fiora.Services.Intelligence.AreaIndicatorsService>();
builder.Services.AddScoped<Fiora.Services.Intelligence.StockItemsService>();
builder.Services.AddScoped<Fiora.Services.Intelligence.ProductSheetService>();
builder.Services.AddScoped<IItemCatalogService, ItemCatalogService>();
builder.Services.AddScoped<StockDashboard>();
builder.Services.AddScoped<IExecutiveInventory, ExecutiveInventory>();
builder.Services.AddScoped<IAbcConsumptionDashboard, AbcConsumptionDashboard>();
builder.Services.AddScoped<IAbcClassificationService, AbcClassificationService>();
builder.Services.AddScoped<IXyzCriticalityService, XyzCriticalityService>();
builder.Services.AddScoped<IConsumptionForecastService, ConsumptionForecastService>();
builder.Services.AddScoped<IInventoryAnalysisService, InventoryAnalysisService>();
builder.Services.AddScoped<IPurchasePlanningService, PurchasePlanningService>();
builder.Services.AddScoped<IConsumptionDataQualityService, ConsumptionDataQualityService>();
builder.Services.AddOptions<ConsumptionReportsImportOptions>()
    .Bind(builder.Configuration.GetSection("ConsumptionReportsImport"))
    .Validate(o => o.PreviewLifetimeMinutes > 0 && o.MaximumFileSize > 0,
        "A validade da prévia e o tamanho dos arquivos devem ser positivos.")
    .ValidateOnStart();
builder.Services.AddSingleton<ISectorConsumptionImportService, SectorConsumptionImportService>();
builder.Services.AddSingleton<IConsumptionImportService, ConsumptionImportService>();
builder.Services.AddSingleton<IStockEntryImportService, StockEntryImportService>();
builder.Services.AddSingleton<IMonthlyPriceImportService, MonthlyPriceImportService>();
builder.Services.AddScoped<IConsumptionAggregationService, ConsumptionAggregationService>();

builder.Services.AddScoped<PdfStorageService>();
builder.Services.AddScoped<PdfParserService>();
builder.Services.AddScoped<StockMirrorImport>();
builder.Services.AddScoped<MonthlyReports>();
builder.Services.AddScoped<Fiora.Services.Purchasing.PurchaseWorkflow>();

var app = builder.Build();

// Usado pelo comando de pré-deploy: aplica as migrations e, se configurado, cria roles e o administrador inicial.
if (args.Contains("--migrate") || args.Contains("--seed-admin"))
{
    await using var scope = app.Services.CreateAsyncScope();
    if (args.Contains("--migrate"))
    {
        await using var db = await scope.ServiceProvider.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();
        // Mais de um serviço pode publicar ao mesmo tempo no mesmo banco. A trava vale enquanto a conexão estiver aberta: o segundo
        // espera e encontra as migrations já aplicadas. Banco que ainda não existe é criado pelo próprio MigrateAsync.
        if (await db.GetService<IRelationalDatabaseCreator>().ExistsAsync())
        {
            db.Database.SetCommandTimeout(TimeSpan.FromMinutes(10));
            await db.Database.OpenConnectionAsync();
            await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_lock(1380997470)");
        }
        await db.Database.MigrateAsync();
    }

    var adminName = app.Configuration["IdentitySeed:AdminUserName"] ?? IdentitySeedData.DefaultAdminUserName;
    if (!string.IsNullOrWhiteSpace(app.Configuration["IdentitySeed:AdminPassword"]))
    {
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var existing = await users.FindByNameAsync(adminName);
        await IdentitySeedData.SeedAsync(scope.ServiceProvider, app.Configuration);
        if (existing is null)
            Console.WriteLine($"Administrador '{adminName}' criado com a senha de IdentitySeed__AdminPassword.");
        else if (app.Configuration.GetValue<bool>("IdentitySeed:ResetPassword"))
        {
            // Redefinição pontual: remova IdentitySeed__ResetPassword depois do deploy.
            var token = await users.GeneratePasswordResetTokenAsync(existing);
            var reset = await users.ResetPasswordAsync(existing, token, app.Configuration["IdentitySeed:AdminPassword"]!);
            if (!reset.Succeeded)
                throw new InvalidOperationException("Falha ao redefinir a senha do administrador: " +
                    string.Join("; ", reset.Errors.Select(e => e.Description)));
            await users.ResetAccessFailedCountAsync(existing);
            await users.SetLockoutEndDateAsync(existing, null);
            Console.WriteLine($"Senha do administrador '{adminName}' redefinida e bloqueio removido. Remova IdentitySeed__ResetPassword.");
        }
        else
            Console.WriteLine($"Administrador '{adminName}' já existia: a senha atual foi mantida. " +
                "Para redefini-la, defina IdentitySeed__ResetPassword=true e faça um novo deploy.");
    }
    else if (args.Contains("--seed-admin"))
        throw new InvalidOperationException("Defina IdentitySeed__AdminPassword para criar o administrador inicial.");
    else
        Console.WriteLine("IdentitySeed__AdminPassword ausente: nenhum administrador foi criado.");
    return;
}

app.UseForwardedHeaders();
app.UseExceptionHandler();
if (!app.Environment.IsDevelopment())
    app.UseHsts();

app.UseStatusCodePages();
app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();
if (app.Environment.IsDevelopment())
{
    app.UseSwagger(o => o.RouteTemplate = "openapi/{documentName}.json");
    app.UseSwaggerUI(o => o.SwaggerEndpoint("/openapi/v1.json", "Fiora v1"));
}
app.MapGet("/healthz", () => Results.Text("ok")).ExcludeFromDescription();
app.MapControllers();
app.MapFallback("/api/{**path}", () => Results.NotFound());
app.MapFallbackToFile("index.html");
app.Run();

public partial class Program { }
