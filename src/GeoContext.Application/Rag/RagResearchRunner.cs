using System.Collections.Immutable;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GeoContext;

/// <summary>Исполнитель запусков исследования через RAG-сервис и настроенную модель.</summary>
public sealed class RagResearchRunner(IRagClient rag, RagSettings settings, AccountService account)
    : IResearchRunner
{
    private const string NoAnswer = "В предоставленных документах ответа нет.";
    private const int SourceBudgetTokens = 2400;
    private const int MinSourceTokens = 180;
    private const int MaxSourceTokens = 650;
    private const int MaxScanChars = 250_000;
    private static readonly Regex WordRegex = new(@"[\p{L}\p{N}_]+", RegexOptions.Compiled);
    private static readonly Regex SectionRegex = new(@"\b\d+(?:\.\d+){1,}\b", RegexOptions.Compiled);
    private static readonly HashSet<string> StopWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "какой", "какая", "какое", "какие", "какого", "каких", "сколько", "чем", "что", "где", "почему",
        "как", "для", "это", "или", "при", "над", "под", "без", "все", "есть", "было", "были", "будет",
        "можно", "на", "в", "во", "по", "из", "от", "до", "за", "к", "ко", "с", "со", "у", "о", "об",
        "а", "и", "но", "не", "ни", "же", "бы", "то", "его", "ее", "их", "они", "она", "оно", "этот",
        "эта", "эти", "тот", "та", "те", "the", "and", "for", "with", "from", "that", "this", "which",
        "what", "how", "are", "was", "were", "not", "into", "over", "about", "ответь", "приведи",
        "ссылку", "ссылками", "источник"
    };

    /// <inheritdoc/>
    public RunnerResult Execute(IReadOnlyList<RunnerQuestion> questions, CancellationToken ct = default) =>
        ExecuteAsync(questions, "", ct).GetAwaiter().GetResult();

    /// <inheritdoc/>
    public async Task<RunnerResult> ExecuteAsync(IReadOnlyList<RunnerQuestion> questions, string ownerDid,
        CancellationToken ct = default)
    {
        if (!settings.Enabled)
            throw new RagClientException("Сервис RAG отключён в настройках узла", 503);
        if (!account.GetRagConfig().Enabled)
            throw new RagClientException("RAG отключён в настройках узла", 503);
        var generation = account.GetGenerationOptions();
        var answers = ImmutableArray.CreateBuilder<RunnerAnswer>(questions.Count);
        foreach (var question in questions)
        {
            ct.ThrowIfCancellationRequested();
            var sources = BuildSources(question, out var materialByNumber, out var fragmentsByNumber);
            if (sources.Count == 0)
            {
                answers.Add(new RunnerAnswer(ReportStatuses.InsufficientData, 0.2,
                    "Уверенность 0.20: в вопросе нет материалов или утверждений для передачи модели.",
                    NoAnswer, []));
                continue;
            }
            var allowed = sources.Select(source => source.Address).ToArray();
            var scope = new RagScopeRequest(ownerDid, allowed, Guid.NewGuid().ToString("N"));
            var generated = await rag.GenerateAsync(scope,
                new RagGenerateRequest(question.Text, "fast", sources, generation), ct);
            var response = generated.Answer.Trim();
            var answerText = string.IsNullOrWhiteSpace(response) ? NoAnswer : response;
            var citedNumbers = generated.Citations.Select(citation => citation.N).Distinct().OrderBy(n => n).ToArray();
            var citedMaterials = citedNumbers.Where(materialByNumber.ContainsKey).ToArray();
            var evidence = ImmutableArray.CreateBuilder<RunnerEvidence>();
            foreach (var number in citedMaterials)
            {
                var material = materialByNumber[number];
                evidence.Add(new RunnerEvidence(material.Material,
                    fragmentsByNumber.TryGetValue(number, out var fragment) ? fragment : Fragment(material)));
            }
            var noAnswer = string.IsNullOrWhiteSpace(response) ||
                           response.Contains(NoAnswer, StringComparison.OrdinalIgnoreCase);
            var status = noAnswer ? ReportStatuses.InsufficientData : ReportStatuses.Answered;
            var confidence = noAnswer
                ? 0.2
                : Math.Round(Math.Clamp(0.5 + 0.1 * Math.Min(citedMaterials.Length, 3), 0, 0.9), 2);
            var explanation = noAnswer
                ? $"Уверенность 0.20: модель {generated.Provider}/{generated.Model} не нашла ответа в переданных материалах."
                : $"Уверенность {confidence:0.00}: ответ модели {generated.Provider}/{generated.Model}, " +
                  $"источников в ответе: {citedNumbers.Length}.";
            var usage = generated.Usage.TotalTokens > 0
                ? generated.Usage
                : generated.Usage with
                {
                    TotalTokens = generated.Usage.PromptTokens + generated.Usage.CompletionTokens
                };
            var model = new ModelExchange(
                generated.Provider,
                generated.Model,
                generated.PromptVersion,
                [.. generated.Messages.Select(message => new ModelMessage(message.Role, message.Content))],
                response,
                new ModelUsage(usage.PromptTokens, usage.CompletionTokens, usage.TotalTokens),
                new Dictionary<string, long>(generated.LatencyMs, StringComparer.Ordinal));
            answers.Add(new RunnerAnswer(status, confidence, explanation, answerText, evidence.ToImmutable())
            {
                Model = model
            });
        }
        return new RunnerResult(answers.ToImmutable());
    }

    private static List<RagGenerateSource> BuildSources(RunnerQuestion question,
        out Dictionary<int, RunnerMaterial> materialByNumber, out Dictionary<int, string> fragmentsByNumber)
    {
        var sources = new List<RagGenerateSource>();
        var materials = new Dictionary<int, RunnerMaterial>();
        var fragments = new Dictionary<int, string>();
        var count = question.Materials.Length + (question.Statements.IsDefault ? 0 : question.Statements.Length);
        var perSourceTokens = Math.Clamp(SourceBudgetTokens / Math.Max(1, count), MinSourceTokens, MaxSourceTokens);
        var terms = QuestionTerms(question.Text);
        var sections = SectionRegex.Matches(question.Text).Select(match => match.Value.ToLowerInvariant()).Distinct().ToList();
        var candidates = new List<(RunnerMaterial Material, string Snippet, float Score)>();
        foreach (var material in question.Materials)
        {
            var text = MaterialText(material);
            if (string.IsNullOrWhiteSpace(text)) continue;
            var snippet = SelectExcerpt(text, question.Text, perSourceTokens, material.Kind == "geojson");
            if (string.IsNullOrWhiteSpace(snippet)) continue;
            candidates.Add((material, snippet, ScoreChunk(snippet, terms, sections)));
        }
        var topScore = candidates.Count == 0 ? 0f : candidates.Max(item => item.Score);
        var threshold = topScore > 0 ? Math.Max(1f, topScore * 0.65f) : 0f;
        foreach (var candidate in candidates)
        {
            // Минимальный RAG оставляет в промпте только материалы, близкие к лучшему
            // по лексическому совпадению с вопросом: так шумовые CSV/JSON не мешают модели.
            if (topScore > 0 && candidate.Score < threshold) continue;
            var material = candidate.Material;
            var docId = "material:" + material.Material.Id.ToString("D");
            var reference = SourceReference(docId, material.Material.Version);
            var address = reference.Id + "/" + reference.Version;
            sources.Add(new RagGenerateSource(address, reference,
                material.Title, material.Title, "", null, candidate.Snippet));
            materials[sources.Count] = material;
            fragments[sources.Count] = FragmentText(candidate.Snippet, question.Text);
        }
        if (!question.Statements.IsDefault)
        {
            foreach (var statement in question.Statements)
            {
                if (string.IsNullOrWhiteSpace(statement.Text)) continue;
                var docId = "statement:" + statement.Statement.Id.ToString("D");
                var reference = SourceReference(docId, statement.Statement.Version);
                var address = reference.Id + "/" + reference.Version;
                var title = string.IsNullOrWhiteSpace(statement.Title) ? "Утверждение" : statement.Title;
                var snippet = SelectExcerpt(statement.Text.Trim(), question.Text, perSourceTokens, false);
                if (string.IsNullOrWhiteSpace(snippet)) continue;
                sources.Add(new RagGenerateSource(address, reference,
                    title, title, "", null, snippet));
            }
        }
        materialByNumber = materials;
        fragmentsByNumber = fragments;
        return sources;
    }

    // RAG v1 принимает числовую версию. Каждый UUID задаёт отдельный неизменяемый источник.
    private static RagDocRef SourceReference(string id, VersionId version) =>
        version.IsUuid ? new RagDocRef($"{id}:{version}", 1) : new RagDocRef(id, version.LegacyNumber);

    private static string MaterialText(RunnerMaterial material)
    {
        if (!string.IsNullOrWhiteSpace(material.Text)) return material.Text.Trim();
        if (material.GeoJson is not { ValueKind: JsonValueKind.Object } geo) return "";
        var type = geo.TryGetProperty("type", out var typeElement) && typeElement.ValueKind == JsonValueKind.String
            ? typeElement.GetString() ?? "GeoJSON"
            : "GeoJSON";
        var summary = new StringBuilder();
        if (type == "FeatureCollection" && geo.TryGetProperty("features", out var featureElement) &&
            featureElement.ValueKind == JsonValueKind.Array)
        {
            var features = featureElement.GetArrayLength();
            summary.Append(material.Title).Append(": ").Append(type).Append(", объектов: ").Append(features).Append('.');
            var index = 0;
            foreach (var feature in featureElement.EnumerateArray())
            {
                if (++index > 20) { summary.Append("\n…"); break; }
                summary.Append("\nОбъект ").Append(index).Append(": ");
                DescribeGeoJsonObject(summary, feature, material.Title);
            }
            return summary.ToString();
        }
        summary.Append(material.Title).Append(": ").Append(type).Append(". ");
        DescribeGeoJsonObject(summary, geo, material.Title);
        return summary.ToString();
    }

    private static void DescribeGeoJsonObject(StringBuilder summary, JsonElement element, string fallbackTitle)
    {
        if (element.ValueKind != JsonValueKind.Object) return;
        if (element.TryGetProperty("geometry", out var geometry) && geometry.ValueKind == JsonValueKind.Object)
        {
            if (geometry.TryGetProperty("type", out var geometryType) &&
                geometryType.ValueKind == JsonValueKind.String)
                summary.Append("геометрия ").Append(geometryType.GetString()).Append("; ");
        }
        else if (element.TryGetProperty("type", out var directType) && directType.ValueKind == JsonValueKind.String)
        {
            summary.Append("геометрия ").Append(directType.GetString()).Append("; ");
        }
        if (element.TryGetProperty("properties", out var properties) && properties.ValueKind == JsonValueKind.Object)
        {
            var count = 0;
            foreach (var property in properties.EnumerateObject())
            {
                if (count++ >= 16) { summary.Append("…; "); break; }
                string? value = property.Value.ValueKind switch
                {
                    JsonValueKind.String => property.Value.GetString(),
                    JsonValueKind.Number => property.Value.GetRawText(),
                    JsonValueKind.True => "да",
                    JsonValueKind.False => "нет",
                    _ => null
                };
                if (string.IsNullOrWhiteSpace(value)) continue;
                if (value.Length > 320) value = value[..320] + "…";
                summary.Append(property.Name).Append(": ").Append(value).Append("; ");
            }
        }
        else
        {
            summary.Append(fallbackTitle).Append("; ");
        }
    }

    private static string SelectExcerpt(string text, string question, int maxTokens, bool isGeoJson)
    {
        var charLimit = Math.Max(160, maxTokens * 3);
        if (isGeoJson || (TextUtilEstimate(text) <= maxTokens && text.Length <= charLimit))
            return TrimToBudget(text, maxTokens, charLimit);
        var chunks = ChunkText(text, Math.Max(400, Math.Min(1400, charLimit - 100)));
        if (chunks.Count == 0) return TrimToBudget(text, maxTokens, charLimit);
        if (chunks.Count == 1) return TrimToBudget(chunks[0], maxTokens, charLimit);
        var terms = QuestionTerms(question);
        var sections = SectionRegex.Matches(question).Select(match => match.Value.ToLowerInvariant()).Distinct().ToList();
        var ranked = chunks.Select((chunk, index) => (Index: index, Text: chunk, Score: ScoreChunk(chunk, terms, sections)))
            .OrderByDescending(item => item.Score).ThenBy(item => item.Index).ToList();
        var maxWords = MaxWords(maxTokens);
        var chosen = new List<(int Index, string Text)>();
        var usedWords = 0;
        var usedChars = 0;
        var topScore = ranked[0].Score;
        var threshold = topScore > 0 ? Math.Max(0.5f, topScore * 0.4f) : 0f;
        foreach (var item in ranked)
        {
            if (topScore > 0 && item.Score < threshold) break;
            if (chosen.Count > 0 && (usedWords + WordCount(item.Text) > maxWords ||
                                     usedChars + item.Text.Length + 3 > charLimit))
                continue;
            var textPart = TrimToBudget(item.Text, maxTokens, charLimit);
            chosen.Add((item.Index, textPart));
            usedWords += WordCount(textPart);
            usedChars += textPart.Length + 3;
            if (usedWords >= maxWords || usedChars >= charLimit) break;
        }
        if (chosen.Count == 0) return TrimToBudget(chunks[0], maxTokens, charLimit);
        return string.Join("\n…\n", chosen.OrderBy(item => item.Index).Select(item => item.Text));
    }

    private static List<string> ChunkText(string text, int chunkLimit)
    {
        var normalized = text.Replace("\r\n", "\n").Replace('\r', '\n');
        var chunks = new List<string>();
        var pages = Regex.Split(normalized,
            @"(?=^---\s*страница\s+\d+\s*---\s*$)", RegexOptions.Multiline | RegexOptions.IgnoreCase);
        foreach (var page in pages)
        {
            var trimmed = page.Trim();
            if (trimmed.Length == 0) continue;
            if (trimmed.Length <= Math.Min(1800, chunkLimit + 300))
            {
                chunks.Add(trimmed);
                continue;
            }
            var current = new StringBuilder();
            foreach (var rawLine in trimmed.Split('\n'))
            {
                var line = rawLine.Trim();
                if (line.Length == 0) continue;
                var pieces = line.Length > chunkLimit ? SplitLong(line, chunkLimit).ToList() : [line];
                foreach (var piece in pieces)
                {
                    if (current.Length > 0 && current.Length + piece.Length + 1 > chunkLimit)
                    {
                        chunks.Add(current.ToString());
                        current.Clear();
                    }
                    if (current.Length > 0) current.Append('\n');
                    current.Append(piece);
                }
            }
            if (current.Length > 0) chunks.Add(current.ToString());
        }
        return chunks;
    }

    private static IEnumerable<string> SplitLong(string text, int limit)
    {
        var scan = text.Length <= MaxScanChars ? text : text[..MaxScanChars];
        var start = 0;
        while (start < scan.Length)
        {
            var length = Math.Min(limit, scan.Length - start);
            var end = start + length;
            if (end < scan.Length)
            {
                var windowStart = Math.Max(start, end - 400);
                var window = scan[windowStart..end];
                var sentence = window.LastIndexOfAny(['.', '!', '?']);
                if (sentence > window.Length / 2)
                    end = windowStart + sentence + 1;
                else
                {
                    var cut = scan.LastIndexOfAny([' ', '\n', ';', ','], end - 1, Math.Min(length, 400));
                    if (cut > start + limit / 2) end = cut + 1;
                }
            }
            var piece = scan[start..end].Trim();
            if (piece.Length > 0) yield return piece;
            if (end >= scan.Length) break;
            start = Math.Max(end - 100, start + 1);
            while (start < scan.Length && char.IsWhiteSpace(scan[start])) start++;
        }
    }

    private static List<string> QuestionTerms(string question) =>
        WordRegex.Matches(question ?? "").Select(match => match.Value.ToLowerInvariant())
            .Where(term => term.Length >= 2 && !StopWords.Contains(term)).Distinct().ToList();

    private static float ScoreChunk(string chunk, List<string> terms, List<string> sections)
    {
        var lower = chunk.ToLowerInvariant();
        var score = 0f;
        foreach (var section in sections)
            if (lower.Contains(section)) score += 12f;
        foreach (var term in terms)
        {
            if (lower.Contains(term)) { score += 3f; continue; }
            if (term.Length < 4) continue;
            var stemLength = Math.Min(5, term.Length);
            var stem = term[..stemLength];
            if (lower.Contains(stem)) score += 1f;
        }
        return score;
    }

    private static int TextUtilEstimate(string text) => Math.Max(1, (int)Math.Round(WordCount(text) * 1.3));
    private static int WordCount(string text) => text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
    private static int MaxWords(int maxTokens) => Math.Max(20, (int)Math.Floor(maxTokens / 1.3));

    private static string TrimToBudget(string text, int maxTokens, int charLimit)
    {
        var maxWords = MaxWords(maxTokens);
        var words = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var result = words.Length <= maxWords ? text.Trim() : string.Join(' ', words.Take(maxWords)) + " …";
        if (result.Length <= charLimit) return result;
        var cut = result.LastIndexOfAny([' ', '\n', '.', ';', ','], Math.Min(charLimit, result.Length - 1),
            Math.Min(charLimit, 200));
        if (cut < charLimit / 2) cut = charLimit;
        return result[..cut].TrimEnd() + "…";
    }

    private static string FragmentText(string text, string? question = null)
    {
        if (!string.IsNullOrWhiteSpace(question))
        {
            var lines = text.Replace("\r\n", "\n").Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Select(line => line.Trim()).Where(line => line.Length > 0).ToList();
            if (lines.Count > 1)
            {
                var terms = QuestionTerms(question);
                var sections = SectionRegex.Matches(question).Select(match => match.Value.ToLowerInvariant())
                    .Distinct().ToList();
                var best = 0;
                var bestScore = float.MinValue;
                for (var index = 0; index < lines.Count; index++)
                {
                    var score = ScoreChunk(lines[index], terms, sections);
                    if (score > bestScore) { bestScore = score; best = index; }
                }
                var fragment = new StringBuilder(lines[best]);
                for (var index = best + 1; index < lines.Count && fragment.Length < 240; index++)
                    fragment.Append(' ').Append(lines[index]);
                text = fragment.ToString();
            }
        }
        var compact = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return compact.Length <= 280 ? compact : compact[..280] + "…";
    }

    private static string Fragment(RunnerMaterial material) => FragmentText(MaterialText(material));
}
