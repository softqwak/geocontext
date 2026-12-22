using GeoContext;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
var deployment = Deployment.Read(builder.Configuration);
var storage = StoragePaths.Read(builder.Configuration);
storage.EnsureCreated();
builder.Services.AddSingleton(deployment);
builder.Services.AddSingleton(storage);
if (deployment.Public)
{
    builder.Services.AddRateLimiter(options =>
    {
        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        options.GlobalLimiter = System.Threading.RateLimiting.PartitionedRateLimiter.Create<HttpContext, string>(
            _ => System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter("public",
                _ => new() { PermitLimit = 120, Window = TimeSpan.FromSeconds(10) }));
    });
}
builder.Services.AddDbContext<Store>(o => o.UseSqlite($"Data Source={Path.Combine(storage.Data, "geo.db")}"));
builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(storage.Keys));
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
var serviceKey = Store.LoadServiceKey(Path.Combine(storage.Keys, "service.pk8"));
var did = Viewer.Did(serviceKey);
var signatureService = new LocalSignatureService(serviceKey);
builder.Services.AddSingleton<IObjectSignatureService>(signatureService);
var app = builder.Build();
app.Lifetime.ApplicationStopping.Register(signatureService.Dispose);
using (var scope = app.Services.CreateScope())
{
    scope.ServiceProvider.GetRequiredService<Store>().Upgrade();
    scope.ServiceProvider.GetRequiredService<AuditStore>().Database.EnsureCreated();
}
var log = app.Services.GetRequiredService<ILogger<Journal>>();
app.Lifetime.ApplicationStarted.Register(() => log.LogInformation(1000, "Started {Version} {CorrelationId}", Journal.Version, Guid.NewGuid()));
app.Lifetime.ApplicationStopping.Register(() => log.LogInformation(1001, "Stopping {Version} {CorrelationId}", Journal.Version, Guid.NewGuid()));
app.Use(Journal.Observe);
app.MapViewer(did, deployment);
app.MapCompatibility(did);
app.MapDocuments("__Host-geo");
app.MapRag("__Host-geo");
app.MapAccount("__Host-geo");
app.Run();
