using GeoContext;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
var deployment = Deployment.Read(builder.Configuration);
var storage = StoragePaths.Read(builder.Configuration);
storage.EnsureCreated();
builder.Services.AddSingleton(deployment);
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
builder.Services.AddRazorPages(options =>
{
    if (deployment.Public) options.Conventions.AddPageRoute("/Public", "");
});
builder.WebHost.ConfigureKestrel(k => k.Limits.MaxRequestBodySize = 16384);
builder.Services.AddDbContext<AuditStore>(o => o.UseSqlite($"Data Source={Path.Combine(storage.Audit, "events.db")}"));
builder.Services.AddScoped<Journal>();
builder.Services.AddScoped<IResearchStore, ResearchStore>();
builder.Services.AddScoped<ResearchService>();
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
var app = builder.Build();
var did = Store.ServiceDid(Path.Combine(storage.Keys, "service.pk8"));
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
app.Run();
