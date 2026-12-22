using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace GeoContext.Rag;

/// <summary>Потоковый клиент Ollama /api/chat.</summary>
public sealed class OllamaLlm(HttpClient http, OllamaOptions ollama) : ILlm
{
    /// <inheritdoc/>
    public IEnumerable<string> Stream(IReadOnlyList<ChatMessage> messages, LlmCallOptions options)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{ollama.Url.TrimEnd('/')}/api/chat");
        var body = new Dictionary<string, object?>
        {
            ["model"] = options.Model,
            ["messages"] = messages.Select(m => new { role = m.Role, content = m.Content }).ToArray(),
            ["stream"] = true,
            ["keep_alive"] = options.KeepAlive,
            ["options"] = new Dictionary<string, object?>
            {
                ["num_ctx"] = options.NumCtx,
                ["temperature"] = options.Temperature,
                ["num_predict"] = options.MaxTokens,
                ["top_p"] = options.TopP,
                ["top_k"] = options.TopK,
                ["presence_penalty"] = options.PresencePenalty
            }.Where(kv => kv.Value != null).ToDictionary(kv => kv.Key, kv => kv.Value)
        };
        if (options.Think != null) body["think"] = options.Think;
        request.Content = JsonContent.Create(body);
        using var response = Send(request);
        using var stream = response.Content.ReadAsStream();
        using var reader = new StreamReader(stream, Encoding.UTF8);
        while (reader.ReadLine() is { } line)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            using var doc = JsonDocument.Parse(line);
            if (doc.RootElement.TryGetProperty("error", out _))
                throw new RagException("service_unavailable", "Ошибка генерации Ollama", 503);
            if (doc.RootElement.TryGetProperty("message", out var message) &&
                message.TryGetProperty("content", out var content))
            {
                var token = content.GetString();
                if (!string.IsNullOrEmpty(token)) yield return token;
            }
        }
    }

    private HttpResponseMessage Send(HttpRequestMessage request)
    {
        try
        {
            var response = http.Send(request, HttpCompletionOption.ResponseHeadersRead);
            if (!response.IsSuccessStatusCode)
            {
                response.Dispose();
                throw new RagException("service_unavailable", "Ollama недоступна", 503);
            }
            return response;
        }
        catch (TaskCanceledException) { throw new RagException("gateway_timeout", "Таймаут генерации Ollama", 504); }
        catch (HttpRequestException) { throw new RagException("service_unavailable", "Ollama недоступна", 503); }
    }

    /// <inheritdoc/>
    public bool Health()
    {
        try { return http.GetAsync($"{ollama.Url.TrimEnd('/')}/api/tags").GetAwaiter().GetResult().IsSuccessStatusCode; }
        catch (Exception) { return false; }
    }
}
