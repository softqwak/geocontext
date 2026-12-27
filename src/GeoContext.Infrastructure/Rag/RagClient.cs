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
    public async Task<RagHealthResult?> HealthAsync(CancellationToken ct = default)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(3));
            using var result = await RequestAsync(HttpMethod.Get, "v1/health", null, null, timeout.Token);
            var root = result.RootElement;
            static bool Flag(JsonElement root, string name) =>
                root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;
            var embeddingReady = root.TryGetProperty("embedding", out _)
                ? Flag(root, "embedding")
                : Flag(root, "ollama");
            var rerankerReady = Flag(root, "reranker");
            RagModelHealth Model(string role, bool ready, int? dimensions) =>
                root.TryGetProperty("models", out var models) && models.ValueKind == JsonValueKind.Object &&
                models.TryGetProperty(role, out var model) && model.ValueKind == JsonValueKind.Object
                    ? new RagModelHealth(
                        model.TryGetProperty("model", out var name) && name.ValueKind == JsonValueKind.String
                            ? name.GetString() : null,
                        ready,
                        dimensions,
                        model.TryGetProperty("source", out var source) && source.ValueKind == JsonValueKind.String
                            ? source.GetString() : null)
                    : new RagModelHealth(null, ready, dimensions, null);
            int? embeddingDimensions = null;
            if (root.TryGetProperty("models", out var modelInfo) && modelInfo.ValueKind == JsonValueKind.Object &&
                modelInfo.TryGetProperty("embedding", out var embedding) &&
                embedding.ValueKind == JsonValueKind.Object &&
                embedding.TryGetProperty("dimensions", out var dims) && dims.TryGetInt32(out var dimValue))
                embeddingDimensions = dimValue;
            var generationReady = root.TryGetProperty("generation", out var generation)
                ? generation.ValueKind == JsonValueKind.True
                : Flag(root, "ollama");
            var mode = root.TryGetProperty("mode", out var modeElement) &&
                       modeElement.ValueKind == JsonValueKind.String
                ? modeElement.GetString()
                : null;
            return new RagHealthResult(embeddingReady, rerankerReady, Flag(root, "qdrant"),
                Model("embedding", embeddingReady, embeddingDimensions),
                Model("reranker", rerankerReady, null), generationReady, mode);
        }
        catch (RagClientException) { return null; }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return null; }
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
    public async Task<RagGenerateResult> GenerateAsync(RagScopeRequest scope, RagGenerateRequest request,
        CancellationToken ct = default)
    {
        using var result = await RequestAsync(HttpMethod.Post, "v1/generate", new
        {
            scope = ScopeToken(scope),
            question = request.Question,
            mode = request.Mode,
            sources = request.Sources.Select(source => new Dictionary<string, object?>
            {
                ["address"] = source.Address,
                ["doc_id"] = source.Doc.Id,
                ["version"] = source.Doc.Version,
                ["source"] = source.Source,
                ["title"] = source.Title,
                ["section"] = source.Section,
                ["page"] = source.Page,
                ["text"] = source.Text
            }).ToArray(),
            llm = new Dictionary<string, object?>
            {
                ["provider"] = request.Generation.Provider,
                ["model"] = request.Generation.Model,
                ["api_key"] = request.Generation.ApiKey
            }
        }, null, ct);
        var root = result.RootElement;
        var citations = new List<RagCitation>();
        if (root.TryGetProperty("citations", out var citationArray) && citationArray.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in citationArray.EnumerateArray())
            {
                var doc = item.GetProperty("doc");
                citations.Add(new RagCitation(
                    item.GetProperty("n").GetInt32(),
                    item.GetProperty("chunk_id").GetString() ?? "",
                    new RagDocRef(doc.GetProperty("id").GetString() ?? "", doc.GetProperty("version").GetInt32()),
                    item.GetProperty("source").GetString() ?? "",
                    item.GetProperty("title").GetString() ?? "",
                    item.GetProperty("section").GetString() ?? "",
                    item.TryGetProperty("page", out var page) && page.ValueKind == JsonValueKind.Number
                        ? page.GetInt32() : null,
                    DoubleOrNull(item, "rerank_score")));
            }
        }
        var messages = new List<RagPromptMessage>();
        if (root.TryGetProperty("messages", out var messageArray) && messageArray.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in messageArray.EnumerateArray())
            {
                messages.Add(new RagPromptMessage(
                    item.TryGetProperty("role", out var role) ? role.GetString() ?? "" : "",
                    item.TryGetProperty("content", out var content) ? content.GetString() ?? "" : ""));
            }
        }
        var promptTokens = 0;
        var completionTokens = 0;
        var totalTokens = 0;
        if (root.TryGetProperty("usage", out var usage) && usage.ValueKind == JsonValueKind.Object)
        {
            if (usage.TryGetProperty("prompt_tokens", out var prompt) && prompt.TryGetInt32(out var promptValue))
                promptTokens = promptValue;
            if (usage.TryGetProperty("completion_tokens", out var completion) &&
                completion.TryGetInt32(out var completionValue))
                completionTokens = completionValue;
            if (usage.TryGetProperty("total_tokens", out var total) && total.TryGetInt32(out var totalValue))
                totalTokens = totalValue;
        }
        if (totalTokens == 0) totalTokens = promptTokens + completionTokens;
        var latency = new Dictionary<string, long>(StringComparer.Ordinal);
        if (root.TryGetProperty("latency_ms", out var latencyElement) &&
            latencyElement.ValueKind == JsonValueKind.Object)
        {
            foreach (var item in latencyElement.EnumerateObject())
                if (item.Value.ValueKind == JsonValueKind.Number && item.Value.TryGetInt64(out var value))
                    latency[item.Name] = value;
        }
        return new RagGenerateResult(
            root.TryGetProperty("answer", out var answer) ? answer.GetString() ?? "" : "",
            citations,
            messages,
            root.TryGetProperty("provider", out var provider) ? provider.GetString() ?? "unknown" : "unknown",
            root.TryGetProperty("model", out var model) ? model.GetString() ?? "" : "",
            root.TryGetProperty("mode", out var mode) ? mode.GetString() ?? request.Mode : request.Mode,
            root.TryGetProperty("prompt_version", out var promptVersion) ? promptVersion.GetString() ?? "v1" : "v1",
            new RagUsage(promptTokens, completionTokens, totalTokens),
            latency);
    }

    /// <inheritdoc/>
    public IAsyncEnumerable<RagEvent> QueryAsync(RagScopeRequest scope, string question, string mode, int topK,
        CancellationToken ct = default) => QueryAsync(scope, question, mode, topK, null, ct);

    /// <inheritdoc/>
    public async IAsyncEnumerable<RagEvent> QueryAsync(RagScopeRequest scope, string question, string mode, int topK,
        RagGenerationOptions? generation, [EnumeratorCancellation] CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "v1/query");
        var body = new Dictionary<string, object?>
        {
            ["scope"] = ScopeToken(scope), ["question"] = question, ["mode"] = mode, ["top_k"] = topK, ["stream"] = true
        };
        if (generation != null)
            body["llm"] = new Dictionary<string, object?>
            {
                ["provider"] = generation.Provider, ["model"] = generation.Model, ["api_key"] = generation.ApiKey
            };
        request.Content = JsonContent.Create(body, options: Json);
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
