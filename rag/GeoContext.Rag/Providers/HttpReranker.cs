using System.Net.Http.Json;
using System.Text.Json;

namespace GeoContext.Rag;

/// <summary>Клиент llama-server POST /rerank (сырой логит кросс-энкодера).</summary>
public sealed class HttpReranker(HttpClient http, RerankerOptions options) : IReranker
{
    /// <inheritdoc/>
    public List<(int Index, double Score)> Rerank(string query, IReadOnlyList<string> documents, int topN)
    {
        try
        {
            using var response = http.PostAsJsonAsync($"{options.Url.TrimEnd('/')}/rerank", new
            {
                model = options.Model, query, documents, top_n = topN
            }).GetAwaiter().GetResult();
            if (!response.IsSuccessStatusCode) throw new RagException("service_unavailable", "Реранкер недоступен", 503);
            using var doc = JsonDocument.Parse(response.Content.ReadAsStringAsync().GetAwaiter().GetResult());
            var pairs = new List<(int, double)>();
            foreach (var item in doc.RootElement.GetProperty("results").EnumerateArray())
                pairs.Add((item.GetProperty("index").GetInt32(), item.GetProperty("relevance_score").GetDouble()));
            return pairs.OrderByDescending(x => x.Item2).ThenBy(x => x.Item1).Take(topN).ToList();
        }
        catch (TaskCanceledException) { throw new RagException("gateway_timeout", "Таймаут реранкера", 504); }
        catch (HttpRequestException) { throw new RagException("service_unavailable", "Реранкер недоступен", 503); }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException)
        { throw new RagException("service_unavailable", "Некорректный ответ реранкера", 503); }
    }

    /// <inheritdoc/>
    public bool Health()
    {
        try { return http.GetAsync($"{options.Url.TrimEnd('/')}/health").GetAwaiter().GetResult().IsSuccessStatusCode; }
        catch (Exception) { return false; }
    }
}
