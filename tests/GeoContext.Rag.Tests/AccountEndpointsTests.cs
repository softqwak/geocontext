using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace GeoContext.Rag.Tests;

/// <summary>Проверки HTTP-контракта личного кабинета на /api/v2.</summary>
public class AccountEndpointsTests
{
    private sealed class Temp : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory().FullName;
        public void Dispose()
        {
            try { Directory.Delete(Path, true); } catch (IOException) { }
        }
    }

    /// <summary>Статистика, узел, настройки RAG и операции отвечают по контракту кабинета.</summary>
    [Fact]
    public async Task PersonalAccountEndpointsWorkOnV2()
    {
        using var folder = new Temp();
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        var database = Path.Combine(folder.Path, "geo.db");
        builder.Services.AddDbContext<Store>(o => o.UseSqlite($"Data Source={database};Pooling=False"));
        builder.Services.AddScoped<IFoundationStore, FoundationStore>();
        builder.Services.AddScoped<IAccountSettingsStore, AccountSettingsStore>();
        builder.Services.AddSingleton<IDocumentStorage>(new DocumentFileStorage(folder.Path));
        builder.Services.AddSingleton(new RagSettings { Enabled = true, BaseUrl = "http://127.0.0.1:1" });
        builder.Services.AddSingleton(new StoragePaths(folder.Path, folder.Path, folder.Path));
        builder.Services.AddScoped<AccountService>();
        await using var app = builder.Build();
        var session = Store.Token();
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<Store>();
            db.Upgrade();
            db.Tickets.Add(new Ticket(Store.Digest(session), "did:test:alice", long.MaxValue));
            db.SaveChanges();
        }
        app.MapAccount("session");
        app.Urls.Add("http://127.0.0.1:0");
        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        client.DefaultRequestHeaders.Add("Cookie", $"session={session}");

        var stats = await client.GetFromJsonAsync<JsonElement>("/api/v2/me/stats?period=30d&timezone=Europe%2FMoscow");
        Assert.Equal("30d", stats.GetProperty("period").GetProperty("kind").GetString());
        Assert.Equal("Europe/Moscow", stats.GetProperty("period").GetProperty("timezone").GetString());
        Assert.Equal(30, stats.GetProperty("activity").GetArrayLength());
        Assert.True(stats.TryGetProperty("errors", out _));
        Assert.Equal(0, stats.GetProperty("runs").GetProperty("total").GetInt32());

        var node = await client.GetFromJsonAsync<JsonElement>("/api/v2/node");
        Assert.Equal("ok", node.GetProperty("status").GetString());
        Assert.True(node.GetProperty("sections").GetProperty("rag").GetProperty("available").GetBoolean());
        Assert.False(node.GetProperty("sections").GetProperty("keys").GetProperty("available").GetBoolean());
        Assert.True(node.GetProperty("llm").GetProperty("providers").GetArrayLength() > 0);
        Assert.Equal("local", node.GetProperty("llm").GetProperty("providers")[0].GetProperty("id").GetString());

        var rag = await client.GetFromJsonAsync<JsonElement>("/api/v2/node/rag");
        Assert.Equal(1, rag.GetProperty("version").GetInt32());
        Assert.Equal("local", rag.GetProperty("provider").GetString());
        using var update = await client.PutAsJsonAsync("/api/v2/node/rag", new
        {
            version = 1, enabled = true, searchMode = "semantic", topK = 7, threshold = 0.2,
            chunkSize = 450, chunkOverlap = 54, embeddingModel = "bge-m3", generationModel = "qwen3:4b",
            provider = "local", monthlyLimit = (object?)null, onLimit = "block"
        });
        update.EnsureSuccessStatusCode();
        var updated = await update.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(2, updated.GetProperty("config").GetProperty("version").GetInt32());
        Assert.Equal(7, updated.GetProperty("config").GetProperty("topK").GetInt32());
        Assert.Contains("topK", updated.GetProperty("effectiveForNewRuns").EnumerateArray().Select(x => x.GetString()));
        Assert.False(updated.GetProperty("reindexRequired").GetBoolean());

        using var conflict = await client.PutAsJsonAsync("/api/v2/node/rag", new
        {
            version = 1, enabled = true, searchMode = "semantic", topK = 8, threshold = 0.2,
            chunkSize = 450, chunkOverlap = 54, embeddingModel = "bge-m3", generationModel = "qwen3:4b",
            provider = "local", monthlyLimit = (object?)null, onLimit = "block"
        });
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);

        using var invalid = await client.PutAsJsonAsync("/api/v2/node/rag", new
        {
            version = 2, enabled = true, searchMode = "semantic", topK = 0, threshold = 0.2,
            chunkSize = 450, chunkOverlap = 54, embeddingModel = "bge-m3", generationModel = "qwen3:4b",
            provider = "local", monthlyLimit = (object?)null, onLimit = "block"
        });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalid.StatusCode);
        var problem = await invalid.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(problem.GetProperty("fieldErrors").GetProperty("topK").GetArrayLength() > 0);

        var catalog = await client.GetFromJsonAsync<JsonElement>("/api/v2/node/operations");
        Assert.True(catalog.GetProperty("items").GetArrayLength() > 0);
        Assert.False(catalog.GetProperty("items")[0].GetProperty("available").GetBoolean());
        var log = await client.GetFromJsonAsync<JsonElement>("/api/v2/operations");
        Assert.Equal(0, log.GetProperty("items").GetArrayLength());
        Assert.Equal(JsonValueKind.Null, log.GetProperty("nextCursor").ValueKind);
    }
}
