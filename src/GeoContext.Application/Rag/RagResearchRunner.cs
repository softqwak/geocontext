using System.Collections.Immutable;
using System.Text;
using System.Text.Json;

namespace GeoContext;

/// <summary>Исполнитель запусков исследования через RAG-сервис и настроенную модель.</summary>
public sealed class RagResearchRunner(IRagClient rag, RagSettings settings, AccountService account)
    : IResearchRunner
{
    private const string NoAnswer = "В предоставленных документах ответа нет.";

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
            var sources = BuildSources(question, out var materialByNumber);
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
                evidence.Add(new RunnerEvidence(material.Material, Fragment(material)));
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
        out Dictionary<int, RunnerMaterial> materialByNumber)
    {
        var sources = new List<RagGenerateSource>();
        var materials = new Dictionary<int, RunnerMaterial>();
        foreach (var material in question.Materials)
        {
            var text = MaterialText(material);
            if (string.IsNullOrWhiteSpace(text)) continue;
            var docId = "material:" + material.Material.Id.ToString("D");
            var reference = SourceReference(docId, material.Material.Version);
            var address = reference.Id + "/" + reference.Version;
            sources.Add(new RagGenerateSource(address, reference,
                material.Title, material.Title, "", null, text));
            materials[sources.Count] = material;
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
                sources.Add(new RagGenerateSource(address, reference,
                    title, title, "", null, statement.Text));
            }
        }
        materialByNumber = materials;
        return sources;
    }

    // RAG v1 принимает числовую версию. Каждый UUID задаёт отдельный неизменяемый источник.
    private static RagDocRef SourceReference(string id, VersionId version) =>
        version.IsUuid ? new RagDocRef($"{id}:{version}", 1) : new RagDocRef(id, version.LegacyNumber);

    private static string MaterialText(RunnerMaterial material)
    {
        if (!string.IsNullOrWhiteSpace(material.Text)) return material.Text.Trim();
        if (material.GeoJson is { ValueKind: JsonValueKind.Object } geo)
        {
            var type = geo.TryGetProperty("type", out var typeElement) ? typeElement.GetString() ?? "GeoJSON" : "GeoJSON";
            var features = geo.TryGetProperty("features", out var featureElement) &&
                           featureElement.ValueKind == JsonValueKind.Array
                ? featureElement.GetArrayLength() : 0;
            var properties = new List<string>();
            if (geo.TryGetProperty("properties", out var props) && props.ValueKind == JsonValueKind.Object)
            {
                foreach (var property in props.EnumerateObject())
                {
                    var value = property.Value.ValueKind == JsonValueKind.String
                        ? property.Value.GetString()
                        : property.Value.GetRawText();
                    if (!string.IsNullOrWhiteSpace(value))
                        properties.Add($"{property.Name}: {value}");
                }
            }
            var summary = new StringBuilder();
            summary.Append(material.Title).Append(": ").Append(type).Append(", объектов: ").Append(features).Append('.');
            if (properties.Count > 0) summary.Append(' ').Append(string.Join("; ", properties)).Append('.');
            return summary.ToString();
        }
        return "";
    }

    private static string Fragment(RunnerMaterial material)
    {
        var text = MaterialText(material);
        if (string.IsNullOrWhiteSpace(text)) return "";
        var compact = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return compact.Length <= 280 ? compact : compact[..280] + "…";
    }
}
