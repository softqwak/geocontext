using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace GeoContext.Rag;

/// <summary>Потоковый клиент OpenAI-совместимого API /chat/completions.</summary>
public sealed class OpenAiLlm(HttpClient http, OpenAiOptions openAi, string apiKey) : ILlm
{
    /// <inheritdoc/>
    public IEnumerable<string> Stream(IReadOnlyList<ChatMessage> messages, LlmCallOptions options)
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
