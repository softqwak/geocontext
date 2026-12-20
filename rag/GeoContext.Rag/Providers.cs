using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GeoContext.Rag;

/// <summary>Провайдер плотных эмбеддингов.</summary>
public interface IEmbedder
{
    /// <summary>Размерность вектора.</summary>
    int Dim { get; }
    /// <summary>Считает векторы для текстов.</summary>
    float[][] Embed(IReadOnlyList<string> texts);
    /// <summary>Проверка доступности.</summary>
    bool Health();
}

/// <summary>Провайдер разреженных BM25-векторов.</summary>
public interface ISparseEncoder
{
    /// <summary>Возвращает индексы и веса терминов.</summary>
    (int[] Indices, float[] Values)[] Encode(IReadOnlyList<string> texts);
}

/// <summary>Реранкер пар вопрос–фрагмент.</summary>
public interface IReranker
{
    /// <summary>Возвращает индекс и логит релевантности.</summary>
    List<(int Index, double Score)> Rerank(string query, IReadOnlyList<string> documents, int topN);
    /// <summary>Проверка доступности.</summary>
    bool Health();
}

/// <summary>Параметры вызова LLM, собранные из режима и конфигурации.</summary>
public sealed record LlmCallOptions
{
    /// <summary>Имя модели.</summary>
    public string Model { get; init; } = "qwen3:4b";
    /// <summary>Флаг think для qwen3.</summary>
    public bool? Think { get; init; }
    /// <summary>Температура.</summary>
    public double Temperature { get; init; } = 0.2;
    /// <summary>Размер контекста.</summary>
    public int NumCtx { get; init; } = 4096;
    /// <summary>Максимум новых токенов.</summary>
    public int MaxTokens { get; init; } = 600;
    /// <summary>Время удержания модели.</summary>
    public string KeepAlive { get; init; } = "2m";
    /// <summary>Top-p.</summary>
    public double? TopP { get; init; }
    /// <summary>Top-k.</summary>
    public int? TopK { get; init; }
    /// <summary>Presence penalty.</summary>
    public double? PresencePenalty { get; init; }
}

/// <summary>Провайдер генерации ответа.</summary>
public interface ILlm
{
    /// <summary>Потоковый вызов с сообщениями чата.</summary>
    IEnumerable<string> Stream(IReadOnlyList<ChatMessage> messages, LlmCallOptions options);
    /// <summary>Проверка доступности.</summary>
    bool Health();
}

/// <summary>Сообщение чата LLM.</summary>
/// <param name="Role">Роль.</param>
/// <param name="Content">Текст.</param>
public sealed record ChatMessage(string Role, string Content);

/// <summary>Токенизация и оценка длины текста.</summary>
public static partial class TextUtil
{
    [GeneratedRegex(@"[\p{L}\p{N}_]+", RegexOptions.Compiled)]
    private static partial Regex WordRegex();

    /// <summary>Слова в нижнем регистре.</summary>
    public static List<string> Tokenize(string text)
    {
        var result = new List<string>();
        foreach (Match match in WordRegex().Matches(text ?? "")) result.Add(match.Value.ToLowerInvariant());
        return result;
    }

    /// <summary>Приблизительная оценка токенов: около 1.3 на слово.</summary>
    public static int EstimateTokens(string text) => Math.Max(1, (int)Math.Round(Tokenize(text).Count * 1.3));

    /// <summary>SHA-256 в нижнем регистре hex.</summary>
    public static string Sha256(ReadOnlySpan<byte> data) => Convert.ToHexStringLower(SHA256.HashData(data));
}

/// <summary>Детерминированные эмбеддинги на хешах слов и триграмм для тестов и разработки без GPU.</summary>
public sealed class FakeEmbedder(int dim = 64) : IEmbedder
{
    /// <inheritdoc/>
    public int Dim { get; } = dim;

    /// <inheritdoc/>
    public float[][] Embed(IReadOnlyList<string> texts)
    {
        var result = new float[texts.Count][];
        for (var i = 0; i < texts.Count; i++)
        {
            var vec = new double[Dim];
            foreach (var token in TextUtil.Tokenize(texts[i]))
            {
                foreach (var gram in Ngrams(token))
                {
                    var digest = SHA256.HashData(Encoding.UTF8.GetBytes(gram));
                    var index = (int)(BitConverter.ToUInt32(digest, 0) % (uint)Dim);
                    var sign = (digest[4] & 1) == 0 ? 1.0 : -1.0;
                    vec[index] += sign * (1.0 + 0.2 * gram.Length / 3.0);
                }
            }
            var norm = Math.Sqrt(vec.Sum(v => v * v)) is var n && n > 0 ? n : 1.0;
            result[i] = vec.Select(v => (float)(v / norm)).ToArray();
        }
        return result;
    }

    private static IEnumerable<string> Ngrams(string token) =>
        token.Length <= 3 ? [token] : [token, token[..3], token[^3..]];

    /// <inheritdoc/>
    public bool Health() => true;
}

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

/// <summary>Детерминированный BM25-подобный разреженный энкодер.</summary>
public sealed class HashBm25(int dimensions = 65536) : ISparseEncoder
{
    /// <inheritdoc/>
    public (int[] Indices, float[] Values)[] Encode(IReadOnlyList<string> texts)
    {
        var result = new List<(int[], float[])>();
        foreach (var text in texts)
        {
            var tokens = TextUtil.Tokenize(text);
            if (tokens.Count == 0) { result.Add(([], [])); continue; }
            var counts = tokens.GroupBy(x => x).ToDictionary(g => g.Key, g => g.Count());
            var weights = new Dictionary<int, double>();
            foreach (var (token, freq) in counts)
            {
                var digest = SHA256.HashData(Encoding.UTF8.GetBytes(token));
                var index = (int)(BitConverter.ToUInt32(digest, 0) % (uint)dimensions);
                double tf = freq * 2.5 / (freq + 1.5 * (0.25 + 0.75 * tokens.Count / (double)tokens.Count));
                var idf = Math.Log(1 + 1.0 / (1.0 + freq)) + 1.0;
                weights[index] = weights.GetValueOrDefault(index) + tf * idf;
            }
            var indices = weights.Keys.OrderBy(x => x).ToArray();
            result.Add((indices, indices.Select(i => (float)Math.Round(weights[i], 6)).ToArray()));
        }
        return result.ToArray();
    }
}

/// <summary>Фейковый лексический реранкер для тестов и режима без GPU.</summary>
public sealed class FakeReranker(bool enabled = true) : IReranker
{
    /// <inheritdoc/>
    public List<(int Index, double Score)> Rerank(string query, IReadOnlyList<string> documents, int topN)
    {
        if (!enabled) throw new RagException("service_unavailable", "Реранкер отключён", 503);
        var q = TextUtil.Tokenize(query).ToHashSet();
        var scored = new List<(int, double)>();
        for (var i = 0; i < documents.Count; i++)
        {
            var tokens = TextUtil.Tokenize(documents[i]);
            var matched = q.Count(word => tokens.Any(token => Similar(word, token)));
            var union = q.Count + Math.Max(0, tokens.Distinct().Count() - matched);
            var score = (matched / (double)(union == 0 ? 1 : union)) * 6.0 - 1.5;
            scored.Add((i, Math.Round(score, 4)));
        }
        return scored.OrderByDescending(x => x.Item2).ThenBy(x => x.Item1).Take(topN).ToList();
    }

    private static bool Similar(string left, string right) =>
        left == right || (left.Length >= 4 && right.Length >= 4 && left[..4] == right[..4]);

    /// <inheritdoc/>
    public bool Health() => enabled;
}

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

/// <summary>Детерминированная фейковая LLM: цитирует первый источник.</summary>
public sealed class FakeLlm(string? answer = null) : ILlm
{
    /// <summary>Текст «ответа нет».</summary>
    public const string NoAnswer = "В предоставленных документах ответа нет.";

    /// <inheritdoc/>
    public IEnumerable<string> Stream(IReadOnlyList<ChatMessage> messages, LlmCallOptions options)
    {
        string text;
        if (answer != null) text = answer;
        else
        {
            var user = messages.LastOrDefault(m => m.Role == "user")?.Content ?? "";
            var match = Regex.Match(user, @"\[1\][^\n]*\n(.+)", RegexOptions.Singleline);
            if (!match.Success) text = NoAnswer;
            else
            {
                var snippet = match.Groups[1].Value.Trim().Split("\n\n")[0].Trim();
                if (snippet.Length > 160) snippet = snippet[..160].Trim();
                text = $"По документу: {snippet} [1].";
            }
        }
        for (var i = 0; i < text.Length; i += 8) yield return text.Substring(i, Math.Min(8, text.Length - i));
    }

    /// <inheritdoc/>
    public bool Health() => true;
}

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

