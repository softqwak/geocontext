using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;
using Xunit;

namespace GeoContext;

/// <summary>Проверки запуска исследования через RAG-исполнитель и сохранения обмена с моделью.</summary>
public class RagResearchRunnerTests
{
    private sealed class MemoryStorage : IDocumentStorage
    {
        private readonly Dictionary<string, byte[]> files = new();
        public string Save(byte[] content, string sha256) { files[sha256] = content; return sha256; }
        public bool Exists(string relativePath) => files.ContainsKey(relativePath);
        public byte[]? Read(string relativePath) => files.GetValueOrDefault(relativePath);
    }

    private sealed class MemorySettings : IAccountSettingsStore
    {
        private readonly Dictionary<string, StoredAccountSetting> values = new();
        public StoredAccountSetting? Get(string key) => values.GetValueOrDefault(key);
        public void Save(StoredAccountSetting setting) => values[setting.Key] = setting;
        public void Delete(string key) => values.Remove(key);
    }

    private sealed class MemoryKeys : ILlmKeyStore
    {
        private string? provider;
        private string? model;
        private string? secret;
        private DateTimeOffset? updatedAt;
        public AccountLlmKeyStatus GetStatus() => secret == null
            ? new AccountLlmKeyStatus(false, null, null, null)
            : new AccountLlmKeyStatus(true, provider, model, updatedAt);
        public string? GetSecret() => secret;
        public void Save(string provider, string? model, string apiKey, DateTimeOffset updatedAt, string actorDid)
        {
            this.provider = provider;
            this.model = model;
            secret = apiKey;
            this.updatedAt = updatedAt;
        }
        public void Delete() { provider = null; model = null; secret = null; updatedAt = null; }
    }

    private sealed class FakeRagClient : IRagClient
    {
        public bool Fail { get; set; }
        public RagScopeRequest? LastScope { get; private set; }
        public RagGenerateRequest? LastRequest { get; private set; }
        public Task<RagIngestResult> IngestAsync(RagScopeRequest scope, RagDocumentMeta doc, string relativePath,
            CancellationToken ct = default) => throw new NotSupportedException();
        public Task<RagJobState?> GetJobAsync(RagScopeRequest scope, string jobId, CancellationToken ct = default) =>
            throw new NotSupportedException();
        public Task<int> DeleteDocumentAsync(RagScopeRequest scope, string docId, int version,
            CancellationToken ct = default) => throw new NotSupportedException();
        public Task<RagSearchResult> SearchAsync(RagScopeRequest scope, string query, int topK, bool rerank,
            CancellationToken ct = default) => throw new NotSupportedException();
        public async IAsyncEnumerable<RagEvent> QueryAsync(RagScopeRequest scope, string question, string mode, int topK,
            [EnumeratorCancellation] CancellationToken ct = default)
        {
            await Task.CompletedTask;
            yield break;
        }
        public Task<RagGenerateResult> GenerateAsync(RagScopeRequest scope, RagGenerateRequest request,
            CancellationToken ct = default)
        {
            LastScope = scope;
            LastRequest = request;
            if (Fail) throw new RagClientException("Внешний провайдер недоступен", 503);
            var source = request.Sources[0];
            return Task.FromResult(new RagGenerateResult(
                "Ширина охранной зоны 50 метров [1].",
                [new RagCitation(1, "source-1", source.Doc, source.Source, source.Title, "", null, null)],
                [new RagPromptMessage("system", "Правила"), new RagPromptMessage("user", source.Text)],
                "openai", "deepseek-chat", request.Mode, "v1",
                new RagUsage(11, 7, 18),
                new Dictionary<string, long> { ["total"] = 42 }));
        }
    }

    /// <summary>Запуск вызывает RAG-клиент, сохраняет обмен с моделью в отчёте и в основании утверждения.</summary>
    [Fact]
    public void ResearchRunStoresModelExchangeAndCopiesItIntoStatement()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var signer = new LocalSignatureService(key);
        var store = new MemoryFoundationStore();
        var ragSettings = new RagSettings { Enabled = true };
        var keys = new MemoryKeys();
        keys.Save("openai", "deepseek-chat", "sk-secret", DateTimeOffset.UtcNow, signer.ServiceDid);
        var account = new AccountService(store, new MemorySettings(), new MemoryStorage(), ragSettings, keys);
        var rag = new FakeRagClient();
        var runner = new RagResearchRunner(rag, ragSettings, account);
        var service = new FoundationService(store, signer, null, runner);
        var did = signer.ServiceDid;

        var material = service.CreateMaterial(did, new MaterialInput("document", "Регламент охранной зоны",
            "text/plain", "Охранная зона составляет 50 метров от береговой линии."));
        var started = service.StartResearch(did, new StartResearchInput("empty", "Тестирование модели"));
        var question = service.UpdateQuestion(did, started.Question!.Key,
            new UpdateQuestionInput("Фундамент в 25 метрах от береговой линии. Можно ли строить?"),
            started.Question.Etag);
        question = service.AttachMaterial(did, question.Key, new AttachMaterialInput(material.Key), question.Etag);
        var research = service.UpdateResearch(did, started.Research.Key,
            new UpdateResearchInput(Questions: [question.Key]), started.Research.Etag);

        var outcome = service.RunResearch(did, research.Key);
        Assert.NotNull(outcome.Report);
        Assert.NotNull(rag.LastRequest);
        Assert.NotNull(rag.LastScope);
        Assert.Equal(did, rag.LastScope!.OwnerDid);
        Assert.Contains("Можно ли строить", rag.LastRequest!.Question);
        var source = Assert.Single(rag.LastRequest.Sources);
        Assert.Equal("material:" + material.Key.Id.ToString("D") + ":" + material.Key.Version + "/1", source.Address);
        Assert.Contains("50 метров", source.Text);
        Assert.Equal("openai", rag.LastRequest.Generation.Provider);
        Assert.Equal("deepseek-chat", rag.LastRequest.Generation.Model);
        Assert.Equal("sk-secret", rag.LastRequest.Generation.ApiKey);

        var report = JsonSerializer.Deserialize<ReportContent>(outcome.Report!.Content.GetRawText(),
            FoundationJson.Options)!;
        var answer = Assert.Single(report.Answers);
        Assert.Equal("Ширина охранной зоны 50 метров [1].", answer.Answer);
        Assert.NotNull(answer.Model);
        Assert.Equal("openai", answer.Model!.Provider);
        Assert.Equal("deepseek-chat", answer.Model.Model);
        Assert.Equal("v1", answer.Model.PromptVersion);
        Assert.Equal(2, answer.Model.Messages.Length);
        Assert.Equal("system", answer.Model.Messages[0].Role);
        Assert.Contains("50 метров", answer.Model.Messages[1].Content);
        Assert.Equal("Ширина охранной зоны 50 метров [1].", answer.Model.Response);
        Assert.Equal(11, answer.Model.Usage.PromptTokens);
        Assert.Equal(7, answer.Model.Usage.CompletionTokens);
        Assert.Equal(18, answer.Model.Usage.TotalTokens);
        Assert.Equal(42, answer.Model.LatencyMs!["total"]);
        var evidence = Assert.Single(answer.Evidence);
        Assert.Equal(material.Key, evidence.Material);

        var statement = service.CreateStatement(did, new CreateStatementInput(
            "Утверждение о зоне", "Охранная зона 50 метров.",
            [new StatementResultInput(outcome.Report.Key, question.Key, outcome.Run.Key, research.Key)]));
        var statementContent = JsonSerializer.Deserialize<StatementContent>(statement.Content.GetRawText(),
            FoundationJson.Options)!;
        var storedSource = Assert.Single(statementContent.Results);
        Assert.NotNull(storedSource.Model);
        Assert.Equal("openai", storedSource.Model!.Provider);
        Assert.Equal("deepseek-chat", storedSource.Model.Model);
        Assert.Equal("Ширина охранной зоны 50 метров [1].", storedSource.Model.Response);
        Assert.Equal(answer.Model.Messages.Select(message => message.Role),
            storedSource.Model.Messages.Select(message => message.Role));
        Assert.Equal(answer.Model.Messages.Select(message => message.Content),
            storedSource.Model.Messages.Select(message => message.Content));

        rag.Fail = true;
        var failed = service.RunResearch(did, research.Key);
        Assert.Null(failed.Report);
        Assert.Equal(RunStates.Failed, failed.Run.Content.GetProperty("state").GetString());
        Assert.Contains("недоступен", failed.Run.Content.GetProperty("failure").GetString());
    }

    /// <summary>Минимальный RAG получает свойства объектов GeoJSON и релевантные фрагменты длинных документов.</summary>
    [Fact]
    public void MinimalSourcesIncludeGeoJsonPropertiesAndRelevantExcerpts()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var signer = new LocalSignatureService(key);
        var store = new MemoryFoundationStore();
        var ragSettings = new RagSettings { Enabled = true };
        var account = new AccountService(store, new MemorySettings(), new MemoryStorage(), ragSettings, new MemoryKeys());
        var rag = new FakeRagClient();
        var runner = new RagResearchRunner(rag, ragSettings, account);
        var service = new FoundationService(store, signer, null, runner);
        var did = signer.ServiceDid;

        var geo = JsonSerializer.SerializeToElement(new
        {
            type = "FeatureCollection",
            features = new[]
            {
                new
                {
                    type = "Feature",
                    properties = new
                    {
                        title = "Тестовый отрезок",
                        description = "Ожидается одно пересечение границы"
                    },
                    geometry = new { type = "LineString", coordinates = new[] { new[] { 0.22, 52.18 }, new[] { 0.22, 52.19 } } }
                }
            }
        });
        var geoMaterial = service.CreateMaterial(did, new MaterialInput("geojson", "Fulbourn GeoJSON", GeoJson: geo));
        var prefix = string.Join(' ', Enumerable.Repeat("Нерелевантный текст", 1500));
        var suffix = string.Join(' ', Enumerable.Repeat("Другой нерелевантный текст", 1500));
        var longText = prefix + "\n\n--- страница 16 ---\n4.5.2 Views out over open fields from Barleyfields are important.\n\n" +
                       "--- страница 17 ---\n" + suffix;
        var document = service.CreateMaterial(did, new MaterialInput("document", "Fulbourn Appraisal", "text/plain", longText));
        var started = service.StartResearch(did, new StartResearchInput("empty", "Проверка минимального RAG",
            FirstQuestionText: "Сколько раз тестовый отрезок пересекает границу Fulbourn? Какой вид упомянут в §4.5.2?"));
        var question = service.AttachMaterial(did, started.Question!.Key, new AttachMaterialInput(geoMaterial.Key),
            started.Question.Etag);
        question = service.AttachMaterial(did, question.Key, new AttachMaterialInput(document.Key), question.Etag);
        var research = service.UpdateResearch(did, started.Research.Key,
            new UpdateResearchInput(Questions: [question.Key]), started.Research.Etag);

        var outcome = service.RunResearch(did, research.Key);
        Assert.NotNull(outcome.Report);
        var request = Assert.IsType<RagGenerateRequest>(rag.LastRequest);
        Assert.Equal(2, request.Sources.Count);
        Assert.Contains("пересечение границы", request.Sources[0].Text);
        Assert.Contains("4.5.2", request.Sources[1].Text);
        Assert.Contains("Barleyfields", request.Sources[1].Text);
        Assert.DoesNotContain("Нерелевантный текст", request.Sources[1].Text);
        Assert.True(request.Sources[1].Text.Length < longText.Length);
    }
}
