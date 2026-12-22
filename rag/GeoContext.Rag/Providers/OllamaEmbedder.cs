using System.Net.Http.Json;
using System.Text.Json;

namespace GeoContext.Rag;

/// <summary>Клиент Ollama POST /api/embed.</summary>
public sealed class OllamaEmbedder(HttpClient http, OllamaOptions options) : IEmbedder
{
    /// <inheritdoc/>
    public int Dim => options.EmbedDim;

    /// <inheritdoc/>
    public float[][] Embed(IReadOnlyList<string> texts)
    {
        var result = new List<float[]>();
        var batch = Math.Max(1, options.EmbedBatchSize);
        for (var start = 0; start < texts.Count; start += batch)
        {
            var slice = texts.Skip(start).Take(batch).ToArray();
            Exception? last = null;
            for (var attempt = 0; attempt < 3; attempt++)
            {
                try
                {
                    using var response = http.PostAsJsonAsync($"{options.Url.TrimEnd('/')}/api/embed", new
                    {
                        model = options.EmbedModel, input = slice, keep_alive = options.KeepAlive
                    }).GetAwaiter().GetResult();
                    if ((int)response.StatusCode >= 500) throw new RagException("service_unavailable", "Ollama вернула ошибку", 503);
                    response.EnsureSuccessStatusCode();
                    using var doc = JsonDocument.Parse(response.Content.ReadAsStringAsync().GetAwaiter().GetResult());
                    if (!doc.RootElement.TryGetProperty("embeddings", out var embeddings) || embeddings.GetArrayLength() != slice.Length)
                        throw new RagException("service_unavailable", "Ollama вернула неполный ответ эмбеддингов", 503);
                    foreach (var item in embeddings.EnumerateArray())
                        result.Add(item.EnumerateArray().Select(x => x.GetSingle()).ToArray());
                    last = null;
                    break;
                }
                catch (TaskCanceledException e) { last = new RagException("gateway_timeout", "Таймаут эмбеддингов Ollama", 504); last.Data["inner"] = e.Message; }
                catch (HttpRequestException e) { last = new RagException("service_unavailable", "Ollama недоступна", 503); last.Data["inner"] = e.Message; }
                catch (JsonException e) { last = new RagException("service_unavailable", "Некорректный ответ Ollama", 503); last.Data["inner"] = e.Message; }
            }
            if (last != null) throw last;
        }
        return result.ToArray();
    }

    /// <inheritdoc/>
    public bool Health()
    {
        try { return http.GetAsync($"{options.Url.TrimEnd('/')}/api/tags").GetAwaiter().GetResult().IsSuccessStatusCode; }
        catch (Exception) { return false; }
    }
}
