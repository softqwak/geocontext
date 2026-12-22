using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GeoContext.Rag;

/// <summary>REST-клиент Qdrant с dense+sparse и обязательными фильтрами payload.</summary>
public sealed class QdrantIndex(HttpClient http, QdrantOptions options) : IVectorIndex
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private JsonElement Request(HttpMethod method, string path, object? body = null)
    {
        try
        {
            using var request = new HttpRequestMessage(method, $"{options.Url.TrimEnd('/')}{path}");
            if (body != null) request.Content = JsonContent.Create(body, options: Json);
            using var response = http.Send(request);
            if (!response.IsSuccessStatusCode) throw new RagException("service_unavailable", "Qdrant вернул ошибку", 503);
            using var doc = JsonDocument.Parse(response.Content.ReadAsStringAsync().GetAwaiter().GetResult());
            return doc.RootElement.Clone();
        }
        catch (TaskCanceledException) { throw new RagException("service_unavailable", "Qdrant недоступен", 503); }
        catch (HttpRequestException) { throw new RagException("service_unavailable", "Qdrant недоступен", 503); }
        catch (JsonException) { throw new RagException("service_unavailable", "Некорректный ответ Qdrant", 503); }
    }

    private object FilterJson(IndexFilter filter)
    {
        var must = new List<object> { Match("owner_key", filter.OwnerKey) };
        if (filter.DocAddresses != null) must.Add(MatchAny("doc_address", filter.DocAddresses));
        if (filter.DocId != null) must.Add(Match("doc_id", filter.DocId));
        if (filter.DocVersion != null) must.Add(Match("doc_version", filter.DocVersion.Value));
        if (filter.Lang is { Length: > 0 }) must.Add(MatchAny("lang", filter.Lang));
        if (filter.Source is { Length: > 0 }) must.Add(MatchAny("source", filter.Source));
        if (filter.Title is { Length: > 0 }) must.Add(MatchAny("title", filter.Title));
        if (filter.Mime is { Length: > 0 }) must.Add(MatchAny("mime", filter.Mime));
        var result = new Dictionary<string, object?> { ["must"] = must };
        if (filter.ExcludeDocVersion != null)
            result["must_not"] = new[] { Match("doc_version", filter.ExcludeDocVersion.Value) };
        return result;
    }

    private static object Match(string key, object value) => new Dictionary<string, object>
    {
        ["key"] = key, ["match"] = new Dictionary<string, object> { ["value"] = value }
    };

    private static object MatchAny(string key, string[] values) => new Dictionary<string, object>
    {
        ["key"] = key, ["match"] = new Dictionary<string, object> { ["any"] = values }
    };

    /// <inheritdoc/>
    public void Ensure(string collection, int dim)
    {
        try
        {
            using var response = http.GetAsync($"{options.Url.TrimEnd('/')}/collections/{collection}").GetAwaiter().GetResult();
            if (response.IsSuccessStatusCode) return;
        }
        catch (Exception) { throw new RagException("service_unavailable", "Qdrant недоступен", 503); }
        Request(HttpMethod.Put, $"/collections/{collection}", new
        {
            vectors = new Dictionary<string, object> { ["dense"] = new { size = dim, distance = "Cosine" } },
            sparse_vectors = new Dictionary<string, object> { ["sparse"] = new { index = new { on_disk = false } } },
            shard_number = 1,
            replication_factor = 1
        });
        foreach (var (field, schema) in new (string, string)[]
        {
            ("owner_key", "keyword"), ("doc_address", "keyword"), ("doc_id", "keyword"), ("doc_version", "integer"),
            ("source", "keyword"), ("lang", "keyword"), ("content_hash", "keyword"), ("section", "keyword"),
            ("page", "integer"), ("index_version", "keyword"), ("mime", "keyword")
        })
            Request(HttpMethod.Put, $"/collections/{collection}/index", new { field_name = field, field_schema = schema });
    }

    /// <inheritdoc/>
    public void Upsert(string collection, IReadOnlyList<VectorPoint> points)
    {
        for (var start = 0; start < points.Count; start += 128)
        {
            var batch = points.Skip(start).Take(128).Select(p => new
            {
                id = p.Id,
                vector = new Dictionary<string, object>
                {
                    ["dense"] = p.Dense,
                    ["sparse"] = new { indices = p.SparseIndices, values = p.SparseValues }
                },
                payload = p.Payload
            }).ToArray();
            Request(HttpMethod.Put, $"/collections/{collection}/points?wait=true", new { points = batch });
        }
    }

    /// <inheritdoc/>
    public int Delete(string collection, IndexFilter filter)
    {
        var result = Request(HttpMethod.Post, $"/collections/{collection}/points/delete?wait=true",
            new { filter = FilterJson(filter) });
        if (result.TryGetProperty("result", out var inner) && inner.TryGetProperty("deleted", out var deleted))
            return deleted.GetInt32();
        return 0;
    }

    private List<IndexHit> Search(string collection, object query, string usingName, int limit, IndexFilter filter)
    {
        var body = new Dictionary<string, object?>
        {
            ["query"] = query, ["using"] = usingName, ["limit"] = limit, ["with_payload"] = true,
            ["filter"] = FilterJson(filter)
        };
        var result = Request(HttpMethod.Post, $"/collections/{collection}/points/query", body);
        var hits = new List<IndexHit>();
        if (!result.TryGetProperty("result", out var inner) || !inner.TryGetProperty("points", out var points)) return hits;
        foreach (var item in points.EnumerateArray())
        {
            var payload = item.GetProperty("payload").Deserialize<ChunkPayload>(Json) ?? new ChunkPayload();
            hits.Add(new IndexHit(item.GetProperty("id").ToString(), item.GetProperty("score").GetDouble(), payload));
        }
        return hits;
    }

    /// <inheritdoc/>
    public List<IndexHit> SearchDense(string collection, float[] vector, int limit, IndexFilter filter) =>
        Search(collection, vector, "dense", limit, filter);

    /// <inheritdoc/>
    public List<IndexHit> SearchSparse(string collection, int[] indices, float[] values, int limit, IndexFilter filter) =>
        Search(collection, new { indices, values }, "sparse", limit, filter);

    /// <inheritdoc/>
    public int Count(string collection, IndexFilter? filter = null)
    {
        var body = filter != null ? new Dictionary<string, object> { ["filter"] = FilterJson(filter), ["exact"] = true }
            : new Dictionary<string, object> { ["exact"] = true };
        var result = Request(HttpMethod.Post, $"/collections/{collection}/points/count", body);
        return result.TryGetProperty("result", out var inner) && inner.TryGetProperty("count", out var count)
            ? count.GetInt32() : 0;
    }

    /// <inheritdoc/>
    public bool Health()
    {
        try { return http.GetAsync($"{options.Url.TrimEnd('/')}/readyz").GetAwaiter().GetResult().IsSuccessStatusCode; }
        catch (Exception) { return false; }
    }
}
