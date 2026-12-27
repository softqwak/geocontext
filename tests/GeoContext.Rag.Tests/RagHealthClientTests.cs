using System.Net;
using System.Text;
using GeoContext.Rag;
using Xunit;

namespace GeoContext.Rag.Tests;

/// <summary>Проверки чтения состояния RAG и моделей из /v1/health.</summary>
public class RagHealthClientTests
{
    private sealed class Handler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Assert.Equal("http://rag:8000/v1/health", request.RequestUri!.ToString());
            return Task.FromResult(new HttpResponseMessage(status)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            });
        }
    }

    /// <summary>Ответ health с моделями разбирается в состояние для кабинета.</summary>
    [Fact]
    public async Task HealthParsesModelsAndReadiness()
    {
        var body = """
            {"status":"ok","embedding":true,"reranker":true,"qdrant":true,
             "models":{"embedding":{"model":"bge-m3","dimensions":1024,"ready":true,"source":"bundled"},
                       "reranker":{"model":"bge-reranker-v2-m3","ready":true,"source":"bundled"}}}
            """;
        var settings = new RagSettings { Enabled = true, BaseUrl = "http://rag:8000" };
        var client = new HttpRagClient(settings, new HttpClient(new Handler(HttpStatusCode.OK, body)));
        var health = await client.HealthAsync();
        Assert.NotNull(health);
        Assert.True(health!.Embedding);
        Assert.True(health.Reranker);
        Assert.True(health.Qdrant);
        Assert.Equal("bge-m3", health.EmbeddingModel.Model);
        Assert.Equal(1024, health.EmbeddingModel.Dimensions);
        Assert.Equal("bundled", health.EmbeddingModel.Source);
        Assert.Equal("bge-reranker-v2-m3", health.RerankerModel.Model);
        Assert.True(health.RerankerModel.Ready);
    }

    /// <summary>Минимальный режим сообщает о готовности генерации без эмбеддингов и Qdrant.</summary>
    [Fact]
    public async Task HealthParsesMinimalModeGenerationReadiness()
    {
        var body = """
            {"status":"ok","mode":"minimal","ollama":true,"generation":true,
             "embedding":false,"reranker":false,"qdrant":false,
             "models":{"embedding":{"model":"bge-m3","dimensions":1024,"ready":false,"active":false,"source":"local"},
                       "reranker":{"model":"bge-reranker-v2-m3","ready":false,"active":false,"source":"local"}}}
            """;
        var settings = new RagSettings { Enabled = true, BaseUrl = "http://rag:8000" };
        var client = new HttpRagClient(settings, new HttpClient(new Handler(HttpStatusCode.OK, body)));
        var health = await client.HealthAsync();
        Assert.NotNull(health);
        Assert.Equal("minimal", health!.Mode);
        Assert.True(health.Generation);
        Assert.False(health.Embedding);
        Assert.False(health.Reranker);
        Assert.False(health.Qdrant);
    }

    /// <summary>Недоступный RAG не ломает состояние узла.</summary>
    [Fact]
    public async Task HealthReturnsNullOnUnavailableService()
    {
        var settings = new RagSettings { Enabled = true, BaseUrl = "http://rag:8000" };
        var client = new HttpRagClient(settings, new HttpClient(new Handler(HttpStatusCode.ServiceUnavailable, "{}")));
        Assert.Null(await client.HealthAsync());
    }
}
