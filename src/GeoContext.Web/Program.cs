using System.Text.Encodings.Web;
using System.Text.Unicode;
using System.Threading.RateLimiting;
using GeoContext;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.WebEncoders;

var builder = WebApplication.CreateBuilder(args);
var deployment = Deployment.Read(builder.Configuration);
var storage = StoragePaths.Read(builder.Configuration);
storage.EnsureCreated();
builder.Services.AddSingleton(deployment);
builder.Services.AddSingleton(storage);
builder.Services.AddSingleton<IAgentDiscovery>(_ => AgentDiscovery.Default);
builder.Services.AddSingleton(sp => new AgentAvatarCache(sp.GetRequiredService<IAgentDiscovery>()));
builder.Services.AddSingleton<PublicAgentDirectory>();
if (deployment.Public)
{
    var loginPerMinute = int.TryParse(builder.Configuration["RateLimits:LoginPerMinute"], out var loginLimit) && loginLimit > 0
        ? loginLimit : 30;
    var uploadPerMinute = int.TryParse(builder.Configuration["RateLimits:UploadPerMinute"], out var uploadLimit) && uploadLimit > 0
        ? uploadLimit : 10;
    builder.Services.AddRateLimiter(options =>
    {
        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(
            _ => RateLimitPartition.GetFixedWindowLimiter("public",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 120, Window = TimeSpan.FromSeconds(10) }));
        options.AddPolicy("login", context => RateLimitPartition.GetFixedWindowLimiter(
            "login:" + context.Connection.RemoteIpAddress?.ToString(),
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = loginPerMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0
            }));
        options.AddPolicy("upload", context => RateLimitPartition.GetFixedWindowLimiter(
            "upload:" + context.Connection.RemoteIpAddress?.ToString(),
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = uploadPerMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0
            }));
        options.OnRejected = async (context, token) =>
        {
            var http = context.HttpContext;
            http.Response.StatusCode = StatusCodes.Status429TooManyRequests;
            http.Response.ContentType = "application/problem+json";
            http.Response.Headers.CacheControl = "no-store";
            try
            {
                http.RequestServices.GetService<Journal>()?.Write(http, AuditEvent.RateLimited);
            }
            catch (Exception)
            {
                // Отказ журнала не должен превращать 429 в 500.
            }
            await http.Response.WriteAsJsonAsync(new
            {
                type = "urn:geocontext:problem:rate_limited",
                title = "rate_limited",
                status = 429,
                code = "rate_limited",
                detail = "Слишком много запросов. Повторите позже."
            }, cancellationToken: token);
        };
    });
}
builder.Services.AddDbContext<Store>(o => o.UseSqlite($"Data Source={Path.Combine(storage.Data, "geo.db")}"));
builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(storage.Keys));
builder.Services.Configure<WebEncoderOptions>(options =>
    options.TextEncoderSettings = new TextEncoderSettings(UnicodeRanges.All));
builder.Services.AddRazorPages(options =>
{
    // Изменяющие запросы защищены проверкой Origin в UseViewer, как и HTTP API.
    options.Conventions.ConfigureFilter(new IgnoreAntiforgeryTokenAttribute());
    options.Conventions.AddPageRoute("/ResearchList", "workspace");
    options.Conventions.AddPageRoute("/RunDetail", "results/{id:guid}/{version:int}");
});
builder.WebHost.ConfigureKestrel(k => k.Limits.MaxRequestBodySize = 16384);
builder.Services.AddDbContext<AuditStore>(o => o.UseSqlite($"Data Source={Path.Combine(storage.Audit, "events.db")}"));
builder.Services.AddScoped<Journal>();
builder.Services.AddScoped<IResearchStore, ResearchStore>();
builder.Services.AddSingleton<IObjectTypeCatalog>(_ => ObjectTypeCatalog.CreateDefault());
builder.Services.AddSingleton<DeterministicResearchRunner>();
builder.Services.AddScoped<IResearchRunner, RagResearchRunner>();
builder.Services.AddScoped<IFoundationStore, FoundationStore>();
builder.Services.AddScoped<IAccountSettingsStore, AccountSettingsStore>();
builder.Services.AddScoped<ILlmKeyStore, ProtectedLlmKeyStore>();
builder.Services.AddScoped<AccountService>();
builder.Services.AddScoped<IdempotencyService>();
builder.Services.AddScoped<ISyntheticDatasetSeeder>(services => new SyntheticDatasetSeeder(
    services.GetRequiredService<IFoundationStore>(),
    services.GetRequiredService<IObjectSignatureService>(),
    services.GetRequiredService<IObjectTypeCatalog>(),
    services.GetRequiredService<DeterministicResearchRunner>()));
builder.Services.AddScoped<FoundationService>();
var ragSettings = new RagSettings
{
    Enabled = bool.TryParse(builder.Configuration["Rag:Enabled"], out var ragEnabled) && ragEnabled,
    BaseUrl = builder.Configuration["Rag:BaseUrl"] ?? "http://rag:8000",
    SecretFile = builder.Configuration["Rag:SecretFile"] ?? "",
    TokenTtlSeconds = int.TryParse(builder.Configuration["Rag:TokenTtlSeconds"], out var ttl) ? ttl : 60,
    MaxUploadBytes = long.TryParse(builder.Configuration["Rag:MaxUploadBytes"], out var maxUpload)
        ? maxUpload : 25 * 1024 * 1024,
    RequestTimeoutSeconds = int.TryParse(builder.Configuration["Rag:RequestTimeoutSeconds"], out var timeout)
        ? timeout : 150
};
builder.Services.AddSingleton(ragSettings);
builder.Services.AddSingleton<IRagClient, HttpRagClient>();
builder.Services.AddSingleton<IDocumentStorage>(_ => new DocumentFileStorage(storage.Data));
builder.Services.AddScoped<IDocumentIndexStore, DocumentIndexStore>();
builder.Services.AddScoped<KnowledgeService>();
builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole(o =>
{
    o.UseUtcTimestamp = true;
    o.TimestampFormat = "O";
    o.IncludeScopes = false;
});
// Встроенные категории могут выводить query string, SQL или исключения с данными.
builder.Logging.AddFilter((category, level) => category == nameof(Journal) && level >= LogLevel.Information);
builder.Logging.AddFilter(nameof(Journal), LogLevel.Information);
var keyPath = Path.Combine(storage.Keys, "service.pk8");
var keyCreated = !File.Exists(keyPath);
var serviceKey = Store.LoadServiceKey(keyPath);
var did = Viewer.Did(serviceKey);
var signatureService = new LocalSignatureService(serviceKey);
var viewerSigner = new ViewerV2Signer(Store.LoadServiceKey(keyPath), did);
builder.Services.AddSingleton(viewerSigner);
builder.Services.AddSingleton<IObjectSignatureService>(signatureService);
var app = builder.Build();
app.Lifetime.ApplicationStopping.Register(signatureService.Dispose);
app.Lifetime.ApplicationStopping.Register(viewerSigner.Dispose);
using (var scope = app.Services.CreateScope())
{
    scope.ServiceProvider.GetRequiredService<Store>().Upgrade();
    scope.ServiceProvider.GetRequiredService<AuditStore>().Database.EnsureCreated();
    if (keyCreated)
        scope.ServiceProvider.GetRequiredService<Journal>().WriteSystem(AuditEvent.ServiceKeyCreated);
}
var log = app.Services.GetRequiredService<ILogger<Journal>>();
app.Lifetime.ApplicationStarted.Register(() => log.LogInformation(1000, "Started {Version} {CorrelationId}", Journal.Version, Guid.NewGuid()));
app.Lifetime.ApplicationStopping.Register(() => log.LogInformation(1001, "Stopping {Version} {CorrelationId}", Journal.Version, Guid.NewGuid()));
app.Use(Journal.Observe);
app.UseViewer(deployment);
app.UseStaticFiles();
app.UseRouting();
if (deployment.Public) app.UseRateLimiter();
var agentDirectory = app.Services.GetRequiredService<PublicAgentDirectory>();
app.MapViewer(deployment, viewerSigner, agentDirectory, embeddedUi: true);
app.MapFoundation(ViewerEndpoints.SessionCookie, agentDirectory);
app.MapCompatibility(deployment, viewerSigner, agentDirectory);
app.MapDocuments(ViewerEndpoints.SessionCookie, deployment, agentDirectory);
app.MapRag(ViewerEndpoints.SessionCookie, agentDirectory);
app.MapAccount(ViewerEndpoints.SessionCookie, agentDirectory);
app.MapEmbeddedUiAssets();
app.MapRazorPages();
app.Run();
