using System.Net.Http.Json;
using System.Text.Json;

namespace GeoContext.Rag;

/// <summary>Клиент OpenAI-совместимого эндпоинта эмбеддингов POST /v1/embeddings (llama.cpp).</summary>
public sealed class OpenAiEmbedder(HttpClient http, OllamaOptions options) : IEmbedder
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
                    using var response = http.PostAsJsonAsync($"{options.Url.TrimEnd('/')}/v1/embeddings", new
                    {
                        model = options.EmbedModel, input = slice
                    }).GetAwaiter().GetResult();
                    if ((int)response.StatusCode >= 500)
                        throw new RagException("service_unavailable", "Сервер эмбеддингов вернул ошибку", 503);
                    response.EnsureSuccessStatusCode();
                    using var doc = JsonDocument.Parse(response.Content.ReadAsStringAsync().GetAwaiter().GetResult());
                    if (!doc.RootElement.TryGetProperty("data", out var data) || data.GetArrayLength() != slice.Length)
                        throw new RagException("service_unavailable", "Сервер эмбеддингов вернул неполный ответ", 503);
                    var vectors = new float[slice.Length][];
                    foreach (var item in data.EnumerateArray())
                    {
                        var index = item.TryGetProperty("index", out var value) && value.TryGetInt32(out var i) ? i : -1;
                        if (index < 0 || index >= slice.Length || vectors[index] != null)
                            throw new RagException("service_unavailable", "Некорректные индексы эмбеддингов", 503);
                        var embedding = item.GetProperty("embedding");
                        vectors[index] = embedding.EnumerateArray().Select(x => x.GetSingle()).ToArray();
                        if (vectors[index].Length != Dim)
                            throw new RagException("service_unavailable", "Размерность эмбеддингов не совпадает с конфигурацией", 503);
                    }
                    result.AddRange(vectors);
                    last = null;
                    break;
                }
                catch (TaskCanceledException e)
                {
                    last = new RagException("gateway_timeout", "Таймаут эмбеддингов", 504);
                    last.Data["inner"] = e.Message;
                }
                catch (HttpRequestException e)
                {
                    last = new RagException("service_unavailable", "Сервер эмбеддингов недоступен", 503);
                    last.Data["inner"] = e.Message;
                }
                catch (JsonException e)
                {
                    last = new RagException("service_unavailable", "Некорректный ответ сервера эмбеддингов", 503);
                    last.Data["inner"] = e.Message;
                }
                catch (Exception e) when (e is KeyNotFoundException or InvalidOperationException)
                {
                    last = new RagException("service_unavailable", "Некорректный ответ сервера эмбеддингов", 503);
                    last.Data["inner"] = e.Message;
                }
            }
            if (last != null) throw last;
        }
        return result.ToArray();
    }

    /// <inheritdoc/>
    public bool Health()
    {
        try { return http.GetAsync($"{options.Url.TrimEnd('/')}/health").GetAwaiter().GetResult().IsSuccessStatusCode; }
        catch (Exception) { return false; }
    }
}
