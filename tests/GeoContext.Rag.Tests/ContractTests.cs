using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using GeoContext.Rag;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace GeoContext.Rag.Tests;

/// <summary>Контрактные проверки HTTP /v1 на реальном Kestrel с фейковыми провайдерами.</summary>
public class ContractTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = true
    };

    private static int FreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    /// <summary>Полный цикл: health, ingest, job, search, query JSON и NDJSON, ошибки, удаление.</summary>
    [Fact]
    public async Task HttpContractFlow()
    {
        using var env = new RagTestEnv();
        var port = FreePort();
        var url = $"http://127.0.0.1:{port}";
        var app = RagHost.Build(env.Config, env.Service, [url]);
        await app.StartAsync();
        try
        {
            using var client = new HttpClient { BaseAddress = new Uri(url) };
            var health = await client.GetAsync("/v1/health");
            Assert.Equal(HttpStatusCode.OK, health.StatusCode);
            using var healthDoc = JsonDocument.Parse(await health.Content.ReadAsStringAsync());
            foreach (var field in new[] { "status", "ollama", "reranker", "qdrant", "queue", "phase", "modes" })
                Assert.True(healthDoc.RootElement.TryGetProperty(field, out _), field);

            var data = Encoding.UTF8.GetBytes("# Reglament\n\nDezhurny proveryaet zhurnal smeny.");
            var sha = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(data));
            File.WriteAllBytes(Path.Combine(env.Originals, sha), data);
            const string address = "doc:abc/1";
            var token = ScopeToken.Sign(RagTestEnv.Secret, Alice, [address], 60);
            var ingest = await client.PostAsJsonAsync("/v1/ingest", new
            {
                scope = token,
                doc = new
                {
                    address, doc_id = "doc:abc", version = 1, source = "r.md", title = "Reglament",
                    mime = "text/markdown", lang = "ru", sha256 = sha
                },
                path = sha
            }, Json);
            Assert.Equal(HttpStatusCode.Accepted, ingest.StatusCode);
            using var ingestDoc = JsonDocument.Parse(await ingest.Content.ReadAsStringAsync());
            var jobId = ingestDoc.RootElement.GetProperty("job_id").GetString()!;
            env.Service.Drain();
            using var jobRequest = new HttpRequestMessage(HttpMethod.Get, $"/v1/jobs/{jobId}");
            jobRequest.Headers.Authorization = new("Bearer", token);
            var job = await client.SendAsync(jobRequest);
            Assert.Equal(HttpStatusCode.OK, job.StatusCode);
            Assert.Contains("\"state\":\"done\"", await job.Content.ReadAsStringAsync());

            var search = await client.PostAsJsonAsync("/v1/search", new { scope = token, query = "zhurnal smeny", top_k = 3 }, Json);
            Assert.Equal(HttpStatusCode.OK, search.StatusCode);
            var searchText = await search.Content.ReadAsStringAsync();
            using var searchDoc = JsonDocument.Parse(searchText);
            var hits = searchDoc.RootElement.GetProperty("hits");
            Assert.True(hits.GetArrayLength() >= 1);
            Assert.Equal("doc:abc", hits[0].GetProperty("doc").GetProperty("id").GetString());
            Assert.True(hits[0].TryGetProperty("rerank_score", out _));

            var query = await client.PostAsJsonAsync("/v1/query", new { scope = token, question = "zhurnal smeny", mode = "fast" }, Json);
            Assert.Equal(HttpStatusCode.OK, query.StatusCode);
            var queryText = await query.Content.ReadAsStringAsync();
            using var queryDoc = JsonDocument.Parse(queryText);
            Assert.NotEmpty(queryDoc.RootElement.GetProperty("answer").GetString()!);
            Assert.True(queryDoc.RootElement.GetProperty("citations").GetArrayLength() >= 1);
            Assert.Equal("v1", queryDoc.RootElement.GetProperty("index_version").GetString());

            var stream = await client.PostAsJsonAsync("/v1/query",
                new { scope = token, question = "zhurnal smeny", stream = true }, Json);
            Assert.Equal(HttpStatusCode.OK, stream.StatusCode);
            var events = (await stream.Content.ReadAsStringAsync()).Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Select(line => JsonDocument.Parse(line)).ToList();
            Assert.Equal("sources", events[0].RootElement.GetProperty("type").GetString());
            Assert.Equal("done", events[^1].RootElement.GetProperty("type").GetString());
            foreach (var item in events) item.Dispose();

            var bad = await client.PostAsJsonAsync("/v1/search", new { scope = "bad.token", query = "x" }, Json);
            Assert.Equal(HttpStatusCode.Unauthorized, bad.StatusCode);
            using var badDoc = JsonDocument.Parse(await bad.Content.ReadAsStringAsync());
            Assert.Equal("unauthorized", badDoc.RootElement.GetProperty("error").GetProperty("code").GetString());
            Assert.False(string.IsNullOrEmpty(badDoc.RootElement.GetProperty("error").GetProperty("request_id").GetString()));

            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync($"/v1/jobs/{jobId}")).StatusCode);
            using var foreignRequest = new HttpRequestMessage(HttpMethod.Get, $"/v1/jobs/{jobId}");
            foreignRequest.Headers.Authorization = new("Bearer", ScopeToken.Sign(RagTestEnv.Secret, Bob, [address], 60));
            Assert.Equal(HttpStatusCode.NotFound, (await client.SendAsync(foreignRequest)).StatusCode);

            using var deleteRequest = new HttpRequestMessage(HttpMethod.Delete, "/v1/documents/doc:abc/1");
            deleteRequest.Headers.Authorization = new("Bearer", token);
            var deleted = await client.SendAsync(deleteRequest);
            Assert.Equal(HttpStatusCode.OK, deleted.StatusCode);
            Assert.Contains("\"deleted_points\"", await deleted.Content.ReadAsStringAsync());

            var validation = await client.PostAsJsonAsync("/v1/search", new { scope = token, query = "" }, Json);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, validation.StatusCode);
            using var validationDoc = JsonDocument.Parse(await validation.Content.ReadAsStringAsync());
            Assert.Equal("validation_error", validationDoc.RootElement.GetProperty("error").GetProperty("code").GetString());
        }
        finally
        {
            await app.StopAsync();
            await app.DisposeAsync();
        }
    }

    private const string Alice = "did:test:alice";
    private const string Bob = "did:test:bob";
}
