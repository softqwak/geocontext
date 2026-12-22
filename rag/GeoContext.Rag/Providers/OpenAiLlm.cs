using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace GeoContext.Rag;

/// <summary>Потоковый клиент OpenAI-совместимого API /chat/completions.</summary>
public sealed class OpenAiLlm(HttpClient http, OpenAiOptions openAi, string apiKey) : ILlm, IUsageReportingLlm
{
    /// <inheritdoc/>
    public IEnumerable<string> Stream(IReadOnlyList<ChatMessage> messages, LlmCallOptions options) =>
        StreamCore(messages, options, null);

    /// <inheritdoc/>
    public IEnumerable<string> StreamWithUsage(IReadOnlyList<ChatMessage> messages, LlmCallOptions options,
        Action<UsageInfo> onUsage) => StreamCore(messages, options, onUsage);

    private IEnumerable<string> StreamCore(IReadOnlyList<ChatMessage> messages, LlmCallOptions options,
        Action<UsageInfo>? onUsage)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post,
            $"{openAi.BaseUrl.TrimEnd('/')}/chat/completions");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
        var body = new Dictionary<string, object?>
        {
            ["model"] = options.Model,
            ["messages"] = messages.Select(m => new { role = m.Role, content = m.Content }).ToArray(),
            ["stream"] = true,
            ["stream_options"] = new { include_usage = true },
            ["temperature"] = options.Temperature,
            ["max_tokens"] = options.MaxTokens
        };
        if (options.TopP != null) body["top_p"] = options.TopP;
        request.Content = JsonContent.Create(body);
        using var response = Send(request);
        using var stream = response.Content.ReadAsStream();
        using var reader = new StreamReader(stream, Encoding.UTF8);
        while (reader.ReadLine() is { } line)
        {
            if (string.IsNullOrWhiteSpace(line) || line.StartsWith(':')) continue;
            if (!line.StartsWith("data:", StringComparison.Ordinal)) continue;
            var payload = line[5..].Trim();
            if (payload == "[DONE]") break;
            using var doc = JsonDocument.Parse(payload);
            if (doc.RootElement.TryGetProperty("error", out _))
                throw new RagException("service_unavailable", "Ошибка внешнего провайдера", 503);
            if (onUsage != null && doc.RootElement.TryGetProperty("usage", out var usage) &&
                usage.ValueKind == JsonValueKind.Object)
            {
                var prompt = usage.TryGetProperty("prompt_tokens", out var p) && p.TryGetInt32(out var pv) ? pv : 0;
                var completion = usage.TryGetProperty("completion_tokens", out var c) && c.TryGetInt32(out var cv) ? cv : 0;
                onUsage(new UsageInfo { PromptTokens = prompt, CompletionTokens = completion });
            }
            if (!doc.RootElement.TryGetProperty("choices", out var choices) ||
                choices.ValueKind != JsonValueKind.Array || choices.GetArrayLength() == 0) continue;
            var choice = choices[0];
            if (!choice.TryGetProperty("delta", out var delta)) continue;
            if (delta.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.String)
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
                throw new RagException("service_unavailable", "Внешний провайдер вернул ошибку", 503);
            }
            return response;
        }
        catch (TaskCanceledException) { throw new RagException("gateway_timeout", "Таймаут внешнего провайдера", 504); }
        catch (HttpRequestException) { throw new RagException("service_unavailable", "Внешний провайдер недоступен", 503); }
    }

    /// <inheritdoc/>
    public bool Health()
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"{openAi.BaseUrl.TrimEnd('/')}/models");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
            using var response = http.Send(request);
            return response.IsSuccessStatusCode;
        }
        catch (Exception) { return false; }
    }
}
