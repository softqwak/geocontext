using GeoContext;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddDbContext<Store>(o => o.UseSqlite("Data Source=/data/geo.db"));
builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo("/keys"));
builder.Services.AddRazorPages();
builder.WebHost.ConfigureKestrel(k => k.Limits.MaxRequestBodySize = 16384);
builder.Services.AddDbContext<AuditStore>(o => o.UseSqlite("Data Source=/audit/events.db"));
builder.Services.AddScoped<Journal>();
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
var did = Store.ServiceDid("/keys/service.pk8");
using (var scope = app.Services.CreateScope())
{
    scope.ServiceProvider.GetRequiredService<Store>().Upgrade();
    scope.ServiceProvider.GetRequiredService<AuditStore>().Database.EnsureCreated();
}
var log = app.Services.GetRequiredService<ILogger<Journal>>();
app.Lifetime.ApplicationStarted.Register(() => log.LogInformation(1000, "Started {Version} {CorrelationId}", Journal.Version, Guid.NewGuid()));
app.Lifetime.ApplicationStopping.Register(() => log.LogInformation(1001, "Stopping {Version} {CorrelationId}", Journal.Version, Guid.NewGuid()));
app.Use(Journal.Observe);
app.MapViewer(did);
app.Run();
