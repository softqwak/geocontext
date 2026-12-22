using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;

namespace GeoContext;

/// <summary>Подпись scope-токена для RAG тем же форматом, что проверяет сервис.</summary>
public static class RagScopeToken
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    /// <summary>Ключ владельца sha256:&lt;hex&gt; от DID.</summary>
    public static string OwnerKey(string did) =>
        "sha256:" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(did)));

    /// <summary>Формирует компактный токен base64url(payload).base64url(HMAC-SHA256).</summary>
    public static string Sign(byte[] secret, RagScopeRequest scope, int ttlSeconds, DateTimeOffset? now = null)
    {
        var iat = (now ?? DateTimeOffset.UtcNow).ToUnixTimeSeconds();
        var payload = new Dictionary<string, object?>
        {
            ["iss"] = "geocontext", ["aud"] = "rag", ["owner"] = OwnerKey(scope.OwnerDid),
            ["docs"] = scope.AllowedDocs.Distinct(StringComparer.Ordinal).ToArray(),
            ["iat"] = iat, ["exp"] = iat + ttlSeconds, ["jti"] = scope.RequestId
        };
        var body = Base64Url(JsonSerializer.SerializeToUtf8Bytes(payload, Json));
        using var hmac = new HMACSHA256(secret);
        return body + "." + Base64Url(hmac.ComputeHash(Encoding.ASCII.GetBytes(body)));
    }

    private static string Base64Url(byte[] data) =>
        Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

/// <summary>HTTP-клиент внутреннего сервиса RAG.</summary>
public sealed class HttpRagClient : IRagClient
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = true
    };

    private readonly RagSettings settings;
    private readonly HttpClient http;
    private readonly Lazy<byte[]> secret;

    /// <summary>Создаёт клиент с настройками и отдельным HttpClient.</summary>
    public HttpRagClient(RagSettings settings, HttpClient? http = null)
    {
        this.settings = settings;
        this.http = http ?? new HttpClient { Timeout = TimeSpan.FromSeconds(Math.Max(5, settings.RequestTimeoutSeconds)) };
        this.http.BaseAddress ??= new Uri(settings.BaseUrl.TrimEnd('/') + "/");
        secret = new Lazy<byte[]>(() =>
        {
            if (string.IsNullOrWhiteSpace(settings.SecretFile) || !File.Exists(settings.SecretFile))
                throw new RagClientException("Не задан файл секрета scope-токена", 503);
            return File.ReadAllBytes(settings.SecretFile).AsSpan().Trim("\r\n "u8).ToArray();
        });
    }

    private string ScopeToken(RagScopeRequest scope) =>
        RagScopeToken.Sign(secret.Value, scope, settings.TokenTtlSeconds);

    private static async Task<RagClientException> ErrorFrom(HttpResponseMessage response, CancellationToken ct)
    {
        var status = (int)response.StatusCode;
        var message = "Ошибка сервиса RAG";
        try
        {
            var text = await response.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(text);
            if (doc.RootElement.TryGetProperty("error", out var error) &&
                error.TryGetProperty("message", out var msg) && msg.GetString() is { Length: > 0 } value)
                message = value;
        }
        catch (Exception) { }
        return new RagClientException(message, status is 401 or 403 or 404 or 409 or 422 ? status : 503);
    }

    private async Task<JsonDocument> RequestAsync(HttpMethod method, string path, object? body, string? bearer,
        CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body != null) request.Content = JsonContent.Create(body, options: Json);
        if (bearer != null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            throw new RagClientException("Сервис RAG недоступен", 503);
        }
        using (response)
        {
            if (!response.IsSuccessStatusCode) throw await ErrorFrom(response, ct);
            var text = await response.Content.ReadAsStringAsync(ct);
            try { return JsonDocument.Parse(text); }
            catch (JsonException) { throw new RagClientException("Некорректный ответ сервиса RAG", 503); }
        }
    }

    /// <inheritdoc/>
    public async Task<RagIngestResult> IngestAsync(RagScopeRequest scope, RagDocumentMeta doc, string relativePath,
        CancellationToken ct = default)
    {
        using var result = await RequestAsync(HttpMethod.Post, "v1/ingest", new
        {
            scope = ScopeToken(scope),
            doc = new
            {
                address = doc.Address, doc_id = doc.DocId, version = doc.Version, source = doc.Source,
                title = doc.Title, mime = doc.Mime, lang = doc.Lang, sha256 = doc.Sha256
            },
            path = relativePath
        }, null, ct);
        return new RagIngestResult(
            result.RootElement.GetProperty("job_id").GetString() ?? "",
            result.RootElement.TryGetProperty("state", out var state) ? state.GetString() ?? "queued" : "queued");
    }

    /// <inheritdoc/>
    public async Task<RagJobState?> GetJobAsync(RagScopeRequest scope, string jobId, CancellationToken ct = default)
    {
        try
        {
            using var result = await RequestAsync(HttpMethod.Get, $"v1/jobs/{Uri.EscapeDataString(jobId)}", null,
                ScopeToken(scope), ct);
            var root = result.RootElement;
            return new RagJobState(
                root.GetProperty("id").GetString() ?? jobId,
                root.GetProperty("state").GetString() ?? "queued",
                root.TryGetProperty("chunks_done", out var done) ? done.GetInt32() : 0,
                root.TryGetProperty("chunks_total", out var total) ? total.GetInt32() : 0,
                root.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.String
                    ? error.GetString() : null);
        }
        catch (RagClientException e) when (e.Status == 404)
        {
            return null;
        }
    }

    /// <inheritdoc/>
    public async Task<int> DeleteDocumentAsync(RagScopeRequest scope, string docId, int version,
        CancellationToken ct = default)
    {
        using var result = await RequestAsync(HttpMethod.Delete,
            $"v1/documents/{Uri.EscapeDataString(docId)}/{version}", null, ScopeToken(scope), ct);
        return result.RootElement.TryGetProperty("deleted_points", out var deleted) ? deleted.GetInt32() : 0;
    }

    /// <inheritdoc/>
    public async Task<RagSearchResult> SearchAsync(RagScopeRequest scope, string query, int topK, bool rerank,
        CancellationToken ct = default)
    {
        using var result = await RequestAsync(HttpMethod.Post, "v1/search", new
        {
            scope = ScopeToken(scope), query, top_k = topK, rerank
        }, null, ct);
        var root = result.RootElement;
        var hits = new List<RagHit>();
        if (root.TryGetProperty("hits", out var hitArray))
        {
            foreach (var item in hitArray.EnumerateArray())
            {
                var doc = item.GetProperty("doc");
                hits.Add(new RagHit(
                    item.GetProperty("chunk_id").GetString() ?? "",
                    new RagDocRef(doc.GetProperty("id").GetString() ?? "", doc.GetProperty("version").GetInt32()),
                    item.GetProperty("source").GetString() ?? "",
                    item.GetProperty("title").GetString() ?? "",
                    item.GetProperty("section").GetString() ?? "",
                    item.TryGetProperty("page", out var page) && page.ValueKind == JsonValueKind.Number ? page.GetInt32() : null,
                    item.TryGetProperty("content_hash", out var hash) ? hash.GetString() ?? "" : "",
                    DoubleOrNull(item, "dense_score"),
                    DoubleOrNull(item, "rerank_score"),
                    item.GetProperty("text").GetString() ?? ""));
            }
        }
        return new RagSearchResult(
            hits,
            root.TryGetProperty("index_version", out var iv) ? iv.GetString() ?? "v1" : "v1",
            root.TryGetProperty("reranker_used", out var used) && used.GetBoolean(),
            root.TryGetProperty("warning", out var warning) && warning.ValueKind == JsonValueKind.String
                ? warning.GetString() : null);
    }

    private static double? DoubleOrNull(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetDouble() : null;

    /// <inheritdoc/>
    public async IAsyncEnumerable<RagEvent> QueryAsync(RagScopeRequest scope, string question, string mode, int topK,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "v1/query");
        request.Content = JsonContent.Create(new
        {
            scope = ScopeToken(scope), question, mode, top_k = topK, stream = true
        }, options: Json);
        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            throw new RagClientException("Сервис RAG недоступен", 503);
        }
        using (response)
        {
            if (!response.IsSuccessStatusCode) throw await ErrorFrom(response, ct);
            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            while (await reader.ReadLineAsync(ct) is { } line)
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                JsonDocument doc;
                try { doc = JsonDocument.Parse(line); }
                catch (JsonException) { throw new RagClientException("Некорректный поток сервиса RAG", 503); }
                using (doc)
                {
                    var root = doc.RootElement;
                    var type = root.TryGetProperty("type", out var t) ? t.GetString() ?? "" : "";
                    if (type == "sources")
                    {
                        var sources = new List<RagSource>();
                        if (root.TryGetProperty("sources", out var array))
                        {
                            foreach (var item in array.EnumerateArray())
                            {
                                var d = item.GetProperty("doc");
                                sources.Add(new RagSource(
                                    item.GetProperty("chunk_id").GetString() ?? "",
                                    new RagDocRef(d.GetProperty("id").GetString() ?? "", d.GetProperty("version").GetInt32()),
                                    item.GetProperty("source").GetString() ?? "",
                                    item.GetProperty("title").GetString() ?? "",
                                    item.GetProperty("section").GetString() ?? "",
                                    item.TryGetProperty("page", out var page) && page.ValueKind == JsonValueKind.Number
                                        ? page.GetInt32() : null,
                                    DoubleOrNull(item, "rerank_score"))
                                {
                                    Text = item.TryGetProperty("text", out var text) ? text.GetString() : null
                                });
                            }
                        }
                        yield return new RagEvent("sources", Sources: sources);
                    }
                    else if (type == "token")
                    {
                        yield return new RagEvent("token", Text: root.GetProperty("text").GetString() ?? "");
                    }
                    else if (type == "done")
                    {
                        var citations = new List<RagCitation>();
                        if (root.TryGetProperty("citations", out var array))
                        {
                            foreach (var item in array.EnumerateArray())
                            {
                                var d = item.GetProperty("doc");
                                citations.Add(new RagCitation(
                                    item.GetProperty("n").GetInt32(),
                                    item.GetProperty("chunk_id").GetString() ?? "",
                                    new RagDocRef(d.GetProperty("id").GetString() ?? "", d.GetProperty("version").GetInt32()),
                                    item.GetProperty("source").GetString() ?? "",
                                    item.GetProperty("title").GetString() ?? "",
                                    item.GetProperty("section").GetString() ?? "",
                                    item.TryGetProperty("page", out var page) && page.ValueKind == JsonValueKind.Number
                                        ? page.GetInt32() : null,
                                    DoubleOrNull(item, "rerank_score")));
                            }
                        }
                        yield return new RagEvent("done", Answer: new RagAnswer(
                            root.GetProperty("answer").GetString() ?? "", citations,
                            root.GetProperty("mode").GetString() ?? mode,
                            root.TryGetProperty("model", out var model) ? model.GetString() ?? "" : "",
                            root.GetProperty("index_version").GetString() ?? "v1",
                            root.TryGetProperty("prompt_version", out var prompt) ? prompt.GetString() ?? "v1" : "v1",
                            root.TryGetProperty("provider", out var provider) ? provider.GetString() ?? "unknown" : "unknown"));
                    }
                    else if (type == "error")
                    {
                        yield return new RagEvent("error",
                            Code: root.TryGetProperty("code", out var code) ? code.GetString() ?? "service_unavailable" : "service_unavailable",
                            Message: root.TryGetProperty("message", out var message) ? message.GetString() ?? "Ошибка RAG" : "Ошибка RAG");
                    }
                }
            }
        }
    }
}

/// <summary>Оригиналы документов в томе данных приложения, адресуемые по SHA-256.</summary>
public sealed class DocumentFileStorage : IDocumentStorage
{
    private readonly string root;

    /// <summary>Создаёт хранилище в каталоге data/documents.</summary>
    public DocumentFileStorage(string dataRoot)
    {
        root = Path.Combine(dataRoot, "documents");
        Directory.CreateDirectory(root);
    }

    private string PathFor(string relativePath)
    {
        var name = Path.GetFileName(relativePath);
        if (name != relativePath || name.Length != 64 || !name.All(Uri.IsHexDigit))
            throw new ArgumentException("Некорректный путь оригинала", nameof(relativePath));
        return Path.Combine(root, name);
    }

    /// <inheritdoc/>
    public string Save(byte[] content, string sha256)
    {
        var target = PathFor(sha256);
        if (File.Exists(target)) return sha256;
        var temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        File.WriteAllBytes(temp, content);
        try
        {
            File.Move(temp, target);
        }
        catch (IOException) when (File.Exists(target))
        {
            File.Delete(temp);
        }
        return sha256;
    }

    /// <inheritdoc/>
    public bool Exists(string relativePath) => File.Exists(PathFor(relativePath));

    /// <inheritdoc/>
    public byte[]? Read(string relativePath)
    {
        var path = PathFor(relativePath);
        return File.Exists(path) ? File.ReadAllBytes(path) : null;
    }
}

/// <summary>Хранилище состояний индексации в geo.db поверх общего подключения Store.</summary>
public sealed class DocumentIndexStore(Store db) : IDocumentIndexStore
{
    /// <inheritdoc/>
    public DocumentIndexState? Get(string owner, Address key)
    {
        var connection = db.Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open) connection.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT State, JobId, IndexVersion, Error, Updated FROM DocumentIndex
            WHERE Owner=$owner AND ObjectId=$id AND Version=$version
            """;
        cmd.Parameters.Add(new Microsoft.Data.Sqlite.SqliteParameter("$owner", owner));
        cmd.Parameters.Add(new Microsoft.Data.Sqlite.SqliteParameter("$id", key.Id.ToString()));
        cmd.Parameters.Add(new Microsoft.Data.Sqlite.SqliteParameter("$version", key.Version));
        using var reader = cmd.ExecuteReader();
        if (!reader.Read()) return null;
        return new DocumentIndexState(key, reader.GetString(0),
            reader.IsDBNull(1) ? null : reader.GetString(1),
            reader.IsDBNull(2) ? null : reader.GetString(2),
            reader.IsDBNull(3) ? null : reader.GetString(3),
            DateTimeOffset.Parse(reader.GetString(4), System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <inheritdoc/>
    public void Save(string owner, DocumentIndexState state)
    {
        var connection = db.Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open) connection.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            INSERT INTO DocumentIndex(Owner, ObjectId, Version, State, JobId, IndexVersion, Error, Updated)
            VALUES($owner, $id, $version, $state, $job, $iv, $error, $updated)
            ON CONFLICT(Owner, ObjectId, Version) DO UPDATE SET
                State=excluded.State, JobId=excluded.JobId, IndexVersion=excluded.IndexVersion,
                Error=excluded.Error, Updated=excluded.Updated
            """;
        cmd.Parameters.Add(new Microsoft.Data.Sqlite.SqliteParameter("$owner", owner));
        cmd.Parameters.Add(new Microsoft.Data.Sqlite.SqliteParameter("$id", state.Key.Id.ToString()));
        cmd.Parameters.Add(new Microsoft.Data.Sqlite.SqliteParameter("$version", state.Key.Version));
        cmd.Parameters.Add(new Microsoft.Data.Sqlite.SqliteParameter("$state", state.State));
        cmd.Parameters.Add(new Microsoft.Data.Sqlite.SqliteParameter("$job", (object?)state.JobId ?? DBNull.Value));
        cmd.Parameters.Add(new Microsoft.Data.Sqlite.SqliteParameter("$iv", (object?)state.IndexVersion ?? DBNull.Value));
        cmd.Parameters.Add(new Microsoft.Data.Sqlite.SqliteParameter("$error", (object?)state.Error ?? DBNull.Value));
        cmd.Parameters.Add(new Microsoft.Data.Sqlite.SqliteParameter("$updated", state.Updated.ToString("O")));
        cmd.ExecuteNonQuery();
    }
}
