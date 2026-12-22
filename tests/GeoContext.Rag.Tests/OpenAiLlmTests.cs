using System.Net;
using System.Text;
using System.Text.Json;
using Xunit;

namespace GeoContext.Rag.Tests;

/// <summary>Проверки внешнего OpenAI-совместимого поставщика генерации.</summary>
public class OpenAiLlmTests
{
    private sealed class SseHandler : HttpMessageHandler
    {
        public HttpRequestMessage? Request { get; private set; }
        public string? Body { get; private set; }
        public string? Authorization { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Request = request;
            Authorization = request.Headers.Authorization?.ToString();
            Body = request.Content == null ? null : await request.Content.ReadAsStringAsync(ct);
            var sse = string.Join("\n", new[]
            {
                ": keep-alive",
                "data: {\"choices\":[{\"delta\":{\"content\":\"Ответ \"}}]}",
                "data: {\"choices\":[{\"delta\":{\"content\":\"[1].\"}}]}",
                "data: [DONE]"
            }) + "\n";
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(sse, Encoding.UTF8, "text/event-stream")
            };
        }

        protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken ct) =>
            SendAsync(request, ct).GetAwaiter().GetResult();
    }

    /// <summary>Потоковый ответ разбирается, заголовок и модель передаются, ключ не попадает в тело.</summary>
    [Fact]
    public void OpenAiLlmStreamsTokensWithAuthorization()
    {
        var handler = new SseHandler();
        using var http = new HttpClient(handler);
        var llm = new OpenAiLlm(http, new OpenAiOptions { BaseUrl = "https://api.openai.test/v1" }, "sk-secret");
        var tokens = llm.Stream(
            [new ChatMessage("system", "Правила"), new ChatMessage("user", "Вопрос")],
            new LlmCallOptions { Model = "gpt-4o-mini", Temperature = 0.1, MaxTokens = 100 }).ToList();
        Assert.Equal("Ответ [1].", string.Concat(tokens));
        Assert.Equal("https://api.openai.test/v1/chat/completions", handler.Request!.RequestUri!.ToString());
        Assert.Equal("Bearer sk-secret", handler.Authorization);
        Assert.DoesNotContain("sk-secret", handler.Body ?? "");
        using var body = JsonDocument.Parse(handler.Body!);
        Assert.Equal("gpt-4o-mini", body.RootElement.GetProperty("model").GetString());
        Assert.True(body.RootElement.GetProperty("stream").GetBoolean());
        Assert.Equal("user", body.RootElement.GetProperty("messages")[1].GetProperty("role").GetString());
    }

    /// <summary>Фактический расход токенов из последнего SSE-события передаётся обработчику.</summary>
    [Fact]
    public void OpenAiLlmReportsProviderUsage()
    {
        var handler = new UsageSseHandler();
        using var http = new HttpClient(handler);
        var llm = new OpenAiLlm(http, new OpenAiOptions { BaseUrl = "https://api.openai.test/v1" }, "sk-secret");
        UsageInfo? usage = null;
        var tokens = llm.StreamWithUsage(
            [new ChatMessage("user", "Вопрос")],
            new LlmCallOptions { Model = "deepseek-chat" },
            value => usage = value).ToList();
        Assert.Equal("Ответ", string.Concat(tokens));
        Assert.NotNull(usage);
        Assert.Equal(12, usage!.PromptTokens);
        Assert.Equal(3, usage.CompletionTokens);
        Assert.Equal(15, usage.TotalTokens);
    }

    private sealed class UsageSseHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var sse = string.Join("\n", new[]
            {
                "data: {\"choices\":[{\"delta\":{\"content\":\"Ответ\"}}]}",
                "data: {\"choices\":[],\"usage\":{\"prompt_tokens\":12,\"completion_tokens\":3,\"total_tokens\":15}}",
                "data: [DONE]"
            }) + "\n";
            await Task.CompletedTask;
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(sse, Encoding.UTF8, "text/event-stream")
            };
        }

        protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken ct) =>
            SendAsync(request, ct).GetAwaiter().GetResult();
    }

    /// <summary>RagService использует внешний ключ по запросу и указывает поставщика openai в ответе.</summary>
    [Fact]
    public void RagServiceUsesExternalProviderWhenRequested()
    {
        using var env = new RagTestEnv();
        var (_, _, _, scope, _) = env.AddDocument("did:test:alice", "A.txt",
            "Внутри зоны A запрещено строительство.");
        env.Service.Drain();
        var handler = new SseHandler();
        using var http = new HttpClient(handler);
        using var service = new RagService(env.Config, startWorker: false, embedder: env.Service.Embedder,
            index: env.Service.Index, reranker: env.Service.Reranker, llm: env.Service.Llm, llmHttp: http);
        var done = service.Query(scope, "Что запрещено внутри зоны A?", "fast", 3, null,
            new RagGenerationOptions("openai", "gpt-4o-mini", "sk-secret"));
        Assert.Equal("openai", done.Provider);
        Assert.Equal("gpt-4o-mini", done.Model);
        Assert.Contains("Ответ [1].", done.Answer);
        Assert.Equal("Bearer sk-secret", handler.Authorization);

        var events = service.StreamQuery(scope, "Что запрещено?", "fast", 3, null,
            new RagGenerationOptions("openai", "gpt-4o-mini", null)).ToList();
        Assert.Contains(events, x => x.Type == "error" && x.Code == "service_unavailable");
    }
}
