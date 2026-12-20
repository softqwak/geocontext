using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GeoContext.Rag;

/// <summary>Точка индекса.</summary>
public sealed class VectorPoint
{
    /// <summary>UUIDv5 точки.</summary>
    public string Id { get; set; } = "";
    /// <summary>Плотный вектор.</summary>
    public float[] Dense { get; set; } = [];
    /// <summary>Индексы разреженного вектора.</summary>
    public int[] SparseIndices { get; set; } = [];
    /// <summary>Веса разреженного вектора.</summary>
    public float[] SparseValues { get; set; } = [];
    /// <summary>Данные фрагмента.</summary>
    public ChunkPayload Payload { get; set; } = new();
}

/// <summary>Данные фрагмента в payload Qdrant (без секретов, текст хранится только в индексе).</summary>
public sealed class ChunkPayload
{
    /// <summary>Текст фрагмента.</summary>
    public string Text { get; set; } = "";
    /// <summary>Ключ владельца.</summary>
    public string OwnerKey { get; set; } = "";
    /// <summary>Адрес версии документа.</summary>
    public string DocAddress { get; set; } = "";
    /// <summary>Идентификатор документа.</summary>
    public string DocId { get; set; } = "";
    /// <summary>Номер версии.</summary>
    public int DocVersion { get; set; }
    /// <summary>Источник.</summary>
    public string Source { get; set; } = "";
    /// <summary>Заголовок.</summary>
    public string Title { get; set; } = "";
    /// <summary>Раздел.</summary>
    public string Section { get; set; } = "";
    /// <summary>Страница.</summary>
    public int? Page { get; set; }
    /// <summary>Номер чанка.</summary>
    public int ChunkIndex { get; set; }
    /// <summary>Язык.</summary>
    public string Lang { get; set; } = "ru";
    /// <summary>MIME.</summary>
    public string Mime { get; set; } = "";
    /// <summary>Хеш текста чанка.</summary>
    public string ContentHash { get; set; } = "";
    /// <summary>Число токенов.</summary>
    public int TokenCount { get; set; }
    /// <summary>Версия индекса.</summary>
    public string IndexVersion { get; set; } = "v1";
    /// <summary>Время создания Unix.</summary>
    public long CreatedAt { get; set; }
}

/// <summary>Найденная точка с оценкой.</summary>
/// <param name="Id">Идентификатор точки.</param>
/// <param name="Score">Оценка сходства.</param>
/// <param name="Payload">Payload.</param>
public sealed record IndexHit(string Id, double Score, ChunkPayload Payload);

/// <summary>Обязательный фильтр: владелец всегда, адреса/метаданные — дополнительно.</summary>
public sealed class IndexFilter
{
    /// <summary>Ключ владельца.</summary>
    public required string OwnerKey { get; init; }
    /// <summary>Допустимые адреса версий; null — без ограничения списком.</summary>
    public string[]? DocAddresses { get; init; }
    /// <summary>Ограничение по документу (для удаления версий).</summary>
    public string? DocId { get; init; }
    /// <summary>Ограничение по точному адресу версии.</summary>
    public string? DocAddress { get; init; }
    /// <summary>Ограничение по версии.</summary>
    public int? DocVersion { get; init; }
    /// <summary>Исключить версию документа.</summary>
    public int? ExcludeDocVersion { get; init; }
    /// <summary>Ограничение по языку.</summary>
    public string[]? Lang { get; init; }
    /// <summary>Ограничение по источнику.</summary>
    public string[]? Source { get; init; }
    /// <summary>Ограничение по заголовку.</summary>
    public string[]? Title { get; init; }
    /// <summary>Ограничение по MIME.</summary>
    public string[]? Mime { get; init; }

    /// <summary>Проверяет payload без Qdrant (используется фейковым индексом).</summary>
    public bool Matches(ChunkPayload p)
    {
        if (p.OwnerKey != OwnerKey) return false;
        if (DocAddresses != null && !DocAddresses.Contains(p.DocAddress, StringComparer.Ordinal)) return false;
        if (DocId != null && p.DocId != DocId) return false;
        if (DocAddress != null && p.DocAddress != DocAddress) return false;
        if (DocVersion != null && p.DocVersion != DocVersion) return false;
        if (ExcludeDocVersion != null && p.DocVersion == ExcludeDocVersion) return false;
        if (Lang is { Length: > 0 } && !Lang.Contains(p.Lang, StringComparer.Ordinal)) return false;
        if (Source is { Length: > 0 } && !Source.Contains(p.Source, StringComparer.Ordinal)) return false;
        if (Title is { Length: > 0 } && !Title.Contains(p.Title, StringComparer.Ordinal)) return false;
        if (Mime is { Length: > 0 } && !Mime.Contains(p.Mime, StringComparer.Ordinal)) return false;
        return true;
    }
}

/// <summary>Интерфейс векторного индекса.</summary>
public interface IVectorIndex
{
    /// <summary>Создаёт коллекцию и индексы payload при отсутствии.</summary>
    void Ensure(string collection, int dim);
    /// <summary>Записывает точки батчами.</summary>
    void Upsert(string collection, IReadOnlyList<VectorPoint> points);
    /// <summary>Удаляет точки по фильтру и возвращает их число.</summary>
    int Delete(string collection, IndexFilter filter);
    /// <summary>Dense-поиск.</summary>
    List<IndexHit> SearchDense(string collection, float[] vector, int limit, IndexFilter filter);
    /// <summary>Sparse-поиск.</summary>
    List<IndexHit> SearchSparse(string collection, int[] indices, float[] values, int limit, IndexFilter filter);
    /// <summary>Число точек по фильтру.</summary>
    int Count(string collection, IndexFilter? filter = null);
    /// <summary>Доступность индекса.</summary>
    bool Health();
}

/// <summary>Индекс в памяти для тестов и разработки без Qdrant.</summary>
public sealed class FakeVectorIndex : IVectorIndex
{
    /// <summary>Коллекции и точки.</summary>
    public Dictionary<string, Dictionary<string, VectorPoint>> Collections { get; } = new(StringComparer.Ordinal);

    /// <inheritdoc/>
    public void Ensure(string collection, int dim)
    {
        if (!Collections.ContainsKey(collection)) Collections[collection] = new(StringComparer.Ordinal);
    }

    /// <inheritdoc/>
    public void Upsert(string collection, IReadOnlyList<VectorPoint> points)
    {
        Ensure(collection, points.FirstOrDefault()?.Dense.Length ?? 0);
        foreach (var point in points) Collections[collection][point.Id] = point;
    }

    /// <inheritdoc/>
    public int Delete(string collection, IndexFilter filter)
    {
        if (!Collections.TryGetValue(collection, out var points)) return 0;
        var doomed = points.Where(kv => filter.Matches(kv.Value.Payload)).Select(kv => kv.Key).ToArray();
        foreach (var id in doomed) points.Remove(id);
        return doomed.Length;
    }

    /// <inheritdoc/>
    public List<IndexHit> SearchDense(string collection, float[] vector, int limit, IndexFilter filter)
    {
        if (!Collections.TryGetValue(collection, out var points)) return [];
        var hits = new List<IndexHit>();
        foreach (var (id, point) in points)
        {
            if (!filter.Matches(point.Payload)) continue;
            double score = 0;
            var count = Math.Min(vector.Length, point.Dense.Length);
            for (var i = 0; i < count; i++) score += vector[i] * point.Dense[i];
            var norm = Math.Sqrt(point.Dense.Sum(v => (double)v * v));
            hits.Add(new IndexHit(id, score / (norm > 0 ? norm : 1.0), point.Payload));
        }
        return hits.OrderByDescending(x => x.Score).ThenBy(x => x.Id, StringComparer.Ordinal).Take(limit).ToList();
    }

    /// <inheritdoc/>
    public List<IndexHit> SearchSparse(string collection, int[] indices, float[] values, int limit, IndexFilter filter)
    {
        if (!Collections.TryGetValue(collection, out var points)) return [];
        var query = new Dictionary<int, float>();
        for (var i = 0; i < indices.Length && i < values.Length; i++) query[indices[i]] = values[i];
        var hits = new List<IndexHit>();
        foreach (var (id, point) in points)
        {
            if (!filter.Matches(point.Payload)) continue;
            double score = 0;
            var stored = new Dictionary<int, float>();
            for (var i = 0; i < point.SparseIndices.Length && i < point.SparseValues.Length; i++)
                stored[point.SparseIndices[i]] = point.SparseValues[i];
            foreach (var (index, value) in query) score += value * stored.GetValueOrDefault(index);
            if (score > 0) hits.Add(new IndexHit(id, score, point.Payload));
        }
        return hits.OrderByDescending(x => x.Score).ThenBy(x => x.Id, StringComparer.Ordinal).Take(limit).ToList();
    }

    /// <inheritdoc/>
    public int Count(string collection, IndexFilter? filter = null) =>
        Collections.TryGetValue(collection, out var points)
            ? points.Values.Count(p => filter == null || filter.Matches(p.Payload)) : 0;

    /// <inheritdoc/>
    public bool Health() => true;
}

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
