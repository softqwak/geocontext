using System.Net;
using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace GeoContext.Rag.Tests;

/// <summary>Проверка маршрутов библиотеки и отчёта через два локальных HTTP-сервера.</summary>
public class DocumentRunTests
{
    private sealed class OllamaResponse : HttpMessageHandler
    {
        protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken ct) =>
            new(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"message":{"content":"Строительство [1]."},"done":true}""")
            };

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(Send(request, ct));
    }

    /// <summary>Один документ, проверяемая цитата, изоляция владельцев и отказ генерации.</summary>
    [Fact]
    public async Task DocumentReportSurvivesModelFailure()
    {
        using var env = new RagTestEnv();
        var storage = new DocumentFileStorage(env.Root);
        var worker = env.Service;
        const string loopback = "http://127.0.0.1:0";
        await using var rag = RagHost.Build(env.Config, worker, [loopback]);
        await rag.StartAsync();
        var settings = new RagSettings
        {
            Enabled = true, BaseUrl = rag.Urls.Single(), SecretFile = Path.Combine(env.Root, "scope")
        };
        File.WriteAllBytes(settings.SecretFile, RagTestEnv.Secret);
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        var database = Path.Combine(env.Root, "geo.db");
        builder.Services.AddDbContext<Store>(o => o.UseSqlite($"Data Source={database};Pooling=False"));
        builder.Services.AddSingleton(settings);
        builder.Services.AddSingleton<IDocumentStorage>(storage);
        builder.Services.AddSingleton<IRagClient, HttpRagClient>();
        builder.Services.AddScoped<IResearchStore, ResearchStore>();
        builder.Services.AddScoped<IDocumentIndexStore, DocumentIndexStore>();
        builder.Services.AddScoped<KnowledgeService>();
        await using var api = builder.Build();
        var alice = Store.Token();
        var bob = Store.Token();
        using (var scope = api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<Store>();
            db.Upgrade();
            db.Tickets.AddRange(new Ticket(Store.Digest(alice), "did:test:alice", long.MaxValue),
                new Ticket(Store.Digest(bob), "did:test:bob", long.MaxValue));
            db.SaveChanges();
        }
        api.MapDocuments("session", new Deployment(false, AuthenticationKind.LocalTest,
            "https://geocontext.localhost", "https://geocontext.localhost", [], 1800));
        api.MapRag("session");
        api.Urls.Add(loopback);
        await api.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(api.Urls.Single()) };
        const string library = "/api/documents/";
        const string runs = "/api/rag/document-runs";
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(library)).StatusCode);
        client.DefaultRequestHeaders.Add("Cookie", $"session={alice}");
        var rule = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "A.txt"));
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(rule, Encoding.UTF8, "text/plain"), "file", "A.txt");
        var upload = await client.PostAsync(library, form);
        Assert.Equal(HttpStatusCode.Accepted, upload.StatusCode);
        var key = (await upload.Content.ReadFromJsonAsync<DocumentView>())!.Revision.Key;
        var request = new DocumentRunProposal(key, "Что запрещено внутри зоны A?");
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(runs, request)).StatusCode);
        worker.Drain();
        var response = await client.PostAsJsonAsync(runs, request);
        response.EnsureSuccessStatusCode();
        var report = (await response.Content.ReadFromJsonAsync<RagReport>())!;
        Assert.Null(report.Failure);
        Assert.Equal(key, Assert.Single(report.Inputs));
        Assert.Equal("fake", report.Parameters.GetProperty("provider").GetString());
        Assert.Equal("fake-v1", report.Parameters.GetProperty("model").GetString());
        Assert.Contains("строительство", report.Answer);
        Assert.Contains("[1]", report.Answer);
        var citation = Assert.Single(report.Citations);
        Assert.Equal(1, citation.N);
        Assert.Equal(rule.Trim(), citation.Quote);
        Assert.Equal(KnowledgeService.RagDocId(key), citation.DocId);
        Assert.Equal(key.Version, citation.DocVersion);
        Assert.False(string.IsNullOrWhiteSpace(citation.ChunkId));
        var url = $"/api/rag/runs/{report.Run.Id}/{report.Run.Version}";

        // Проверяем адаптер и передачу имени модели без запуска Ollama и загрузки весов.
        using var transport = new HttpClient(new OllamaResponse());
        worker.Llm = new OllamaLlm(transport, env.Config.Ollama);
        var generated = await client.PostAsJsonAsync(runs, request);
        var ollama = (await generated.Content.ReadFromJsonAsync<RagReport>())!;
        Assert.Null(ollama.Failure);
        Assert.Equal("ollama", ollama.Parameters.GetProperty("provider").GetString());
        Assert.Equal(env.Config.Modes["fast"].Model, ollama.Parameters.GetProperty("model").GetString());

        worker.Llm = new RagServiceTests.BrokenLlm();
        var failed = await client.PostAsJsonAsync(runs, request);
        var failure = (await failed.Content.ReadFromJsonAsync<RagReport>())!;
        Assert.NotNull(failure.Failure);
        Assert.Null(failure.Result);
        Assert.Null(failure.Answer);
        Assert.Empty(failure.Citations);
        Assert.Equal(key, Assert.Single((await client.GetFromJsonAsync<DocumentView[]>(library))!).Revision.Key);
        Assert.Equal(rule, await client.GetStringAsync($"{library}{key.Id}/{key.Version}/content"));
        var saved = await client.GetFromJsonAsync<RagReport>(url);
        Assert.Equal(report.Answer, saved!.Answer);
        Assert.Equal(citation, Assert.Single(saved.Citations));

        client.DefaultRequestHeaders.Remove("Cookie");
        client.DefaultRequestHeaders.Add("Cookie", $"session={bob}");
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync(runs, request)).StatusCode);
    }

    /// <summary>HTTP-клиент передаёт явные источники, scope и параметры модели в /v1/generate.</summary>
    [Fact]
    public async Task HttpRagClientGenerateAsyncRoundTripsPromptAndAnswer()
    {
        using var env = new RagTestEnv();
        await using var server = RagHost.Build(env.Config, env.Service, ["http://127.0.0.1:0"]);
        await server.StartAsync();
        try
        {
            var secretFile = Path.Combine(env.Root, "generate-scope");
            File.WriteAllBytes(secretFile, RagTestEnv.Secret);
            var client = new HttpRagClient(new RagSettings
            {
                Enabled = true, BaseUrl = server.Urls.Single(), SecretFile = secretFile
            });
            var scope = new RagScopeRequest("did:test:alice", ["material:abc/1"], Guid.NewGuid().ToString("N"));
            var request = new RagGenerateRequest("Можно ли строить в 25 метрах?", "fast",
                [
                    new RagGenerateSource("material:abc/1", new RagDocRef("material:abc", 1), "Регламент",
                        "Регламент", "", null, "Охранная зона составляет 50 метров от береговой линии.")
                ],
                new GeoContext.RagGenerationOptions("local", "qwen3:4b", null));
            var result = await client.GenerateAsync(scope, request);
            Assert.Contains("50 метров", result.Answer);
            Assert.Equal(2, result.Messages.Count);
            Assert.Equal("system", result.Messages[0].Role);
            Assert.Contains("Охранная зона составляет 50 метров", result.Messages[1].Content);
            Assert.Equal("fake", result.Provider);
            Assert.Equal("fake-v1", result.Model);
            Assert.Equal("v1", result.PromptVersion);
            Assert.Equal(1, Assert.Single(result.Citations).N);
            Assert.True(result.Usage.PromptTokens > 0);
            Assert.True(result.Usage.CompletionTokens > 0);
            Assert.True(result.Usage.TotalTokens > 0);
            Assert.True(result.LatencyMs.ContainsKey("total"));
        }
        finally
        {
            await server.StopAsync();
        }
    }
}
