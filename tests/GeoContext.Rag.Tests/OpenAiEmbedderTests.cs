using System.Net;
using System.Text;
using System.Text.Json;
using GeoContext.Rag;
using Xunit;

namespace GeoContext.Rag.Tests;

/// <summary>Проверки OpenAI-совместимого клиента эмбеддингов llama.cpp.</summary>
public class OpenAiEmbedderTests
{
    private sealed class Handler(Func<HttpRequestMessage, string, HttpResponseMessage> responder) : HttpMessageHandler
    {
        public List<string> Bodies { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var body = request.Content == null ? "" : await request.Content.ReadAsStringAsync(ct);
            Bodies.Add(body);
            return responder(request, body);
        }
    }

    /// <summary>Клиент отправляет модель и входные тексты и собирает векторы по index.</summary>
    [Fact]
    public void EmbedSendsOpenAiRequestAndReadsData()
    {
        var handler = new Handler((request, body) =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("http://embedding:8080/v1/embeddings", request.RequestUri!.ToString());
            using var doc = JsonDocument.Parse(body);
            Assert.Equal("bge-m3", doc.RootElement.GetProperty("model").GetString());
            Assert.Equal(2, doc.RootElement.GetProperty("input").GetArrayLength());
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """{"object":"list","data":[{"object":"embedding","index":1,"embedding":[0.0,1.0]},{"object":"embedding","index":0,"embedding":[1.0,0.0]}]}""",
                    Encoding.UTF8, "application/json")
            };
        });
        var options = new OllamaOptions { Url = "http://embedding:8080/", Api = "openai", EmbedModel = "bge-m3", EmbedDim = 2, EmbedBatchSize = 8 };
        var embedder = new OpenAiEmbedder(new HttpClient(handler), options);
        var vectors = embedder.Embed(["first", "second"]);
        Assert.Equal(2, vectors.Length);
        Assert.Equal([1.0f, 0.0f], vectors[0]);
        Assert.Equal([0.0f, 1.0f], vectors[1]);
        Assert.Single(handler.Bodies);
    }

    /// <summary>Неверная размерность ответа отклоняется как недоступность провайдера.</summary>
    [Fact]
    public void EmbedRejectsDimensionMismatch()
    {
        var handler = new Handler((_, _) => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"data":[{"index":0,"embedding":[1.0,2.0,3.0]}]}""", Encoding.UTF8, "application/json")
        });
        var options = new OllamaOptions { Url = "http://embedding:8080", Api = "openai", EmbedModel = "bge-m3", EmbedDim = 2 };
        var embedder = new OpenAiEmbedder(new HttpClient(handler), options);
        var error = Assert.Throws<RagException>(() => embedder.Embed(["text"]));
        Assert.Equal("service_unavailable", error.Code);
    }

    /// <summary>Health проверяет /health llama-server.</summary>
    [Fact]
    public void HealthChecksServerHealthEndpoint()
    {
        var handler = new Handler((request, _) =>
        {
            Assert.Equal("http://embedding:8080/health", request.RequestUri!.ToString());
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        var embedder = new OpenAiEmbedder(new HttpClient(handler), new OllamaOptions { Url = "http://embedding:8080", Api = "openai" });
        Assert.True(embedder.Health());
    }
}
