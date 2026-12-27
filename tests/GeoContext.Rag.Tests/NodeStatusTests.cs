using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace GeoContext.Rag.Tests;

/// <summary>Проверки сводки узла: конфигурация RAG, доступность сервиса и готовность моделей различаются.</summary>
public class NodeStatusTests
{
    private sealed class Temp : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory().FullName;
        public void Dispose()
        {
            try { Directory.Delete(Path, true); } catch (IOException) { }
        }
    }

    private sealed class FakeRagClient : IRagClient
    {
        public RagHealthResult? Health { get; set; }

        public Task<RagHealthResult?> HealthAsync(CancellationToken ct = default) => Task.FromResult(Health);

        public Task<RagIngestResult> IngestAsync(RagScopeRequest scope, RagDocumentMeta doc, string relativePath,
            CancellationToken ct = default) => throw new NotSupportedException();

        public Task<RagJobState?> GetJobAsync(RagScopeRequest scope, string jobId, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<int> DeleteDocumentAsync(RagScopeRequest scope, string docId, int version,
            CancellationToken ct = default) => throw new NotSupportedException();

        public Task<RagSearchResult> SearchAsync(RagScopeRequest scope, string query, int topK, bool rerank,
            CancellationToken ct = default) => throw new NotSupportedException();

        public async IAsyncEnumerable<RagEvent> QueryAsync(RagScopeRequest scope, string question, string mode,
            int topK, [EnumeratorCancellation] CancellationToken ct = default)
        {
            await Task.CompletedTask;
            yield break;
        }
    }

    private sealed class NodeApp : IAsyncDisposable
    {
        public required WebApplication App { get; init; }
        public required HttpClient Client { get; init; }
        public required FakeRagClient Rag { get; init; }

        public async ValueTask DisposeAsync()
        {
            await App.StopAsync();
            await App.DisposeAsync();
            Client.Dispose();
        }
    }

    private static async Task<NodeApp> Build(bool enabled, FakeRagClient rag)
    {
        var folder = new Temp();
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.Services.AddDbContext<Store>(o => o.UseSqlite($"Data Source={Path.Combine(folder.Path, "geo.db")};Pooling=False"));
        builder.Services.AddDbContext<AuditStore>(o => o.UseSqlite($"Data Source={Path.Combine(folder.Path, "events.db")};Pooling=False"));
        builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(folder.Path, "keys")));
        builder.Services.AddScoped<Journal>();
        builder.Services.AddScoped<IdempotencyService>();
        builder.Services.AddScoped<IFoundationStore, FoundationStore>();
        builder.Services.AddScoped<IAccountSettingsStore, AccountSettingsStore>();
        builder.Services.AddScoped<ILlmKeyStore, ProtectedLlmKeyStore>();
        builder.Services.AddSingleton<IDocumentStorage>(new DocumentFileStorage(folder.Path));
        builder.Services.AddSingleton(new RagSettings { Enabled = enabled, BaseUrl = "http://127.0.0.1:1" });
        builder.Services.AddSingleton<IRagClient>(rag);
        builder.Services.AddSingleton(new StoragePaths(folder.Path, folder.Path, folder.Path));
        builder.Services.AddScoped<AccountService>();
        var app = builder.Build();
        var session = Store.Token();
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<Store>();
            db.Upgrade();
            db.Tickets.Add(new Ticket(Store.Digest(session), "did:test:alice", long.MaxValue));
            db.SaveChanges();
            scope.ServiceProvider.GetRequiredService<AuditStore>().Database.EnsureCreated();
        }
        app.MapAccount("session");
        app.Urls.Add("http://127.0.0.1:0");
        await app.StartAsync();
        var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        client.DefaultRequestHeaders.Add("Cookie", "session=" + session);
        return new NodeApp { App = app, Client = client, Rag = rag };
    }

    private static readonly RagHealthResult Ready = new(true, true, true,
        new RagModelHealth("bge-m3", true, 1024, "local"),
        new RagModelHealth("bge-reranker-v2-m3", true, null, "local"));

    private static readonly RagHealthResult Partial = new(true, false, true,
        new RagModelHealth("bge-m3", true, 1024, "local"),
        new RagModelHealth("bge-reranker-v2-m3", false, null, "local"));

    private static JsonElement RagService(JsonElement node) =>
        node.GetProperty("services").EnumerateArray()
            .Single(item => item.GetProperty("id").GetString() == "rag");

    /// <summary>Включённый RAG различает доступный сервис, отказ и частичную готовность моделей.</summary>
    [Fact]
    public async Task EnabledRagReflectsHealthAndModelReadiness()
    {
        var fake = new FakeRagClient();
        var app = await Build(true, fake);
        await using (app)
        {
            fake.Health = Ready;
            var ready = await app.Client.GetFromJsonAsync<JsonElement>("/api/v2/node");
            Assert.Equal("ok", ready.GetProperty("status").GetString());
            var ragReady = RagService(ready);
            Assert.True(ragReady.GetProperty("configured").GetBoolean());
            Assert.True(ragReady.GetProperty("available").GetBoolean());
            Assert.True(ragReady.GetProperty("modelsReady").GetBoolean());
            Assert.Equal("ok", ragReady.GetProperty("status").GetString());
            Assert.Equal("ok", ready.GetProperty("models").GetProperty("status").GetString());

            fake.Health = null;
            var down = await app.Client.GetFromJsonAsync<JsonElement>("/api/v2/node");
            Assert.NotEqual("ok", down.GetProperty("status").GetString());
            Assert.Equal("degraded", down.GetProperty("status").GetString());
            var ragDown = RagService(down);
            Assert.True(ragDown.GetProperty("configured").GetBoolean());
            Assert.False(ragDown.GetProperty("available").GetBoolean());
            Assert.False(ragDown.GetProperty("modelsReady").GetBoolean());
            Assert.Equal("down", ragDown.GetProperty("status").GetString());
            Assert.Equal("down", down.GetProperty("models").GetProperty("status").GetString());
            var modelsOnly = await app.Client.GetFromJsonAsync<JsonElement>("/api/v2/node/models");
            Assert.Equal("down", modelsOnly.GetProperty("status").GetString());

            fake.Health = Partial;
            var partial = await app.Client.GetFromJsonAsync<JsonElement>("/api/v2/node");
            Assert.Equal("degraded", partial.GetProperty("status").GetString());
            var ragPartial = RagService(partial);
            Assert.True(ragPartial.GetProperty("available").GetBoolean());
            Assert.False(ragPartial.GetProperty("modelsReady").GetBoolean());
            Assert.Equal("degraded", ragPartial.GetProperty("status").GetString());
            var models = partial.GetProperty("models");
            Assert.Equal("degraded", models.GetProperty("status").GetString());
            Assert.True(models.GetProperty("embedding").GetProperty("ready").GetBoolean());
            Assert.False(models.GetProperty("reranker").GetProperty("ready").GetBoolean());
        }
    }

    /// <summary>Минимальный RAG считается готовым по модели генерации, даже без эмбеддингов и реранкера.</summary>
    [Fact]
    public async Task EnabledMinimalRagIsReadyByGeneration()
    {
        var minimal = new RagHealthResult(false, false, false,
            new RagModelHealth("bge-m3", false, 1024, "local"),
            new RagModelHealth("bge-reranker-v2-m3", false, null, "local"), true, "minimal");
        var fake = new FakeRagClient { Health = minimal };
        var app = await Build(true, fake);
        await using (app)
        {
            var node = await app.Client.GetFromJsonAsync<JsonElement>("/api/v2/node");
            Assert.Equal("ok", node.GetProperty("status").GetString());
            var rag = RagService(node);
            Assert.Equal("ok", rag.GetProperty("status").GetString());
            Assert.True(rag.GetProperty("modelsReady").GetBoolean());
            var models = node.GetProperty("models");
            Assert.Equal("ok", models.GetProperty("status").GetString());
            Assert.Equal("minimal", models.GetProperty("mode").GetString());
            Assert.False(models.GetProperty("embedding").GetProperty("active").GetBoolean());
            Assert.True(models.GetProperty("generation").GetProperty("ready").GetBoolean());
        }
    }

    /// <summary>Отключённый RAG не считается доступным сервисом и не даёт общий статус ok.</summary>
    [Fact]
    public async Task DisabledRagIsSeparateFromAvailability()
    {
        var fake = new FakeRagClient { Health = Ready };
        var app = await Build(false, fake);
        await using (app)
        {
            var node = await app.Client.GetFromJsonAsync<JsonElement>("/api/v2/node");
            Assert.NotEqual("ok", node.GetProperty("status").GetString());
            var rag = RagService(node);
            Assert.False(rag.GetProperty("configured").GetBoolean());
            Assert.False(rag.GetProperty("available").GetBoolean());
            Assert.False(rag.GetProperty("modelsReady").GetBoolean());
            Assert.Equal("disabled", rag.GetProperty("status").GetString());
            Assert.Equal("disabled", node.GetProperty("models").GetProperty("status").GetString());
        }
    }
}
