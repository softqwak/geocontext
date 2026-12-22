using System.Security.Cryptography;
using System.Text;
using Xunit;

namespace GeoContext;

/// <summary>Проверки личной статистики и настроек локального RAG без HTTP.</summary>
public class AccountServiceTests
{
    private sealed class MemoryStorage : IDocumentStorage
    {
        public Dictionary<string, byte[]> Files { get; } = new();
        public string Save(byte[] content, string sha256) { Files[sha256] = content; return sha256; }
        public bool Exists(string relativePath) => Files.ContainsKey(relativePath);
        public byte[]? Read(string relativePath) => Files.GetValueOrDefault(relativePath);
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

    private static (AccountService Service, FoundationService Foundation, string Did, Ticket Ticket, MemoryStorage Storage, MemoryKeys Keys) Create()
    {
        var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var signer = new LocalSignatureService(key);
        var store = new MemoryFoundationStoreForAccount();
        var storage = new MemoryStorage();
        var foundation = new FoundationService(store, signer);
        var settings = new MemorySettings();
        var keys = new MemoryKeys();
        var account = new AccountService(store, settings, storage, new RagSettings { Enabled = true }, keys);
        return (account, foundation, signer.ServiceDid, new Ticket("s", signer.ServiceDid, long.MaxValue), storage, keys);
    }

    private sealed class MemoryFoundationStoreForAccount : IFoundationStore
    {
        private readonly List<InformationObjectVersion> rows = [];
        private readonly Dictionary<string, DraftObject> drafts = new();
        private readonly Dictionary<string, AgentPolicyDefault> policies = new();
        private readonly Dictionary<(string, string, string), IdempotencyRecord> receipts = new();
        public InformationObjectVersion[] ReadObjects() => rows.ToArray();
        public InformationObjectVersion? Find(Address key) => rows.FirstOrDefault(x => x.Key == key);
        public InformationObjectVersion[] FindById(Guid id) => rows.Where(x => x.Key.Id == id).OrderBy(x => x.Key.Version).ToArray();
        public void Append(params InformationObjectVersion[] items) => rows.AddRange(items);
        public DraftObject[] ReadDrafts() => drafts.Values.ToArray();
        public DraftObject? FindDraft(Guid id) => drafts.GetValueOrDefault(id.ToString());
        public void SaveDraft(DraftObject draft) => drafts[draft.Id.ToString()] = draft;
        public void DeleteDraft(Guid id) => drafts.Remove(id.ToString());
        public CounterpartyLink[] ReadLinks() => [];
        public void SaveLink(CounterpartyLink link) { }
        public AgentPolicyDefault? GetDefaultPolicy(string did) => policies.GetValueOrDefault(did);
        public void SaveDefaultPolicy(AgentPolicyDefault policy) => policies[policy.Did] = policy;
        public string? GetMetadata(string key) => null;
        public void SetMetadata(string key, string value) { }
        public IdempotencyRecord? FindIdempotency(string owner, string operation, string key) => receipts.GetValueOrDefault((owner, operation, key));
        public void SaveIdempotency(IdempotencyRecord record) => receipts[(record.OwnerDid, record.Operation, record.Key)] = record;
    }

    private static RagConfigUpdate From(AccountRagConfig config, Func<RagConfigUpdate, RagConfigUpdate>? change = null)
    {
        var update = new RagConfigUpdate
        {
            Version = config.Version, Enabled = config.Enabled, SearchMode = config.SearchMode, TopK = config.TopK,
            Threshold = config.Threshold, ChunkSize = config.ChunkSize, ChunkOverlap = config.ChunkOverlap,
            EmbeddingModel = config.EmbeddingModel, GenerationModel = config.GenerationModel, Provider = config.Provider,
            MonthlyLimit = config.MonthlyLimit == null ? null : new AccountMoneyLimitInput
            {
                Amount = config.MonthlyLimit.Amount, Currency = config.MonthlyLimit.Currency
            },
            OnLimit = config.OnLimit
        };
        return change == null ? update : change(update);
    }

    /// <summary>Проверяет версию, ошибки полей, переиндексацию и сохранение RAG.</summary>
    [Fact]
    public void RagConfigValidatesVersionFieldsAndReindex()
    {
        var (account, _, _, _, _, _) = Create();
        var config = account.GetRagConfig();
        Assert.Equal(1, config.Version);
        Assert.Equal("semantic", config.SearchMode);
        Assert.Throws<FoundationException>(() => account.UpdateRagConfig("did:test:alice", From(config, x => { x.Version = 99; return x; })));

        var invalid = Assert.Throws<FoundationException>(() => account.UpdateRagConfig("did:test:alice",
            From(config, x => { x.TopK = 0; x.ChunkOverlap = x.ChunkSize; return x; })));
        Assert.Equal(422, invalid.Status);
        Assert.NotNull(invalid.FieldErrors);
        Assert.True(invalid.FieldErrors!.ContainsKey("topK"));
        Assert.True(invalid.FieldErrors!.ContainsKey("chunkOverlap"));

        var saved = account.UpdateRagConfig("did:test:alice", From(config, x =>
        {
            x.ChunkSize = 600;
            x.TopK = 7;
            return x;
        }));
        Assert.Equal(2, saved.Config.Version);
        Assert.Equal(7, saved.Config.TopK);
        Assert.Equal(600, saved.Config.ChunkSize);
        Assert.True(saved.ReindexRequired);
        Assert.Contains("chunkSize", saved.EffectiveForNewRuns);
        Assert.Contains("topK", saved.EffectiveForNewRuns);
        Assert.NotNull(saved.ReindexReason);
        Assert.Equal(600, account.GetRagConfig().ChunkSize);
    }

    /// <summary>Проверяет сохранение, проверку и удаление ключа внешнего LLM.</summary>
    [Fact]
    public void ExternalLlmKeyIsValidatedAndUsedForGeneration()
    {
        var (account, _, did, _, _, _) = Create();
        var invalid = Assert.Throws<FoundationException>(() => account.SetLlmKey(did,
            new LlmKeyUpdate { Provider = "local", Model = "qwen3:4b", ApiKey = "sk-test" }));
        Assert.Equal(422, invalid.Status);
        Assert.True(invalid.FieldErrors!.ContainsKey("provider"));
        var empty = Assert.Throws<FoundationException>(() => account.SetLlmKey(did,
            new LlmKeyUpdate { Provider = "openai", Model = "gpt-4o-mini", ApiKey = "  " }));
        Assert.True(empty.FieldErrors!.ContainsKey("apiKey"));

        var status = account.SetLlmKey(did,
            new LlmKeyUpdate { Provider = "openai", Model = "gpt-4o-mini", ApiKey = "sk-secret-value" });
        Assert.True(status.Configured);
        Assert.Equal("openai", status.Provider);
        Assert.Equal("gpt-4o-mini", status.Model);
        var generation = account.GetGenerationOptions();
        Assert.Equal("openai", generation.Provider);
        Assert.Equal("gpt-4o-mini", generation.Model);
        Assert.Equal("sk-secret-value", generation.ApiKey);

        account.DeleteLlmKey();
        Assert.False(account.GetLlmKeyStatus().Configured);
        Assert.Null(account.GetGenerationOptions().ApiKey);
    }

    /// <summary>Проверяет подсчёт исследований, файлов, запусков, отчётов и ошибок.</summary>
    [Fact]
    public void StatsCountObjectsFilesRunsReportsAndErrors()
    {
        var (account, foundation, did, _, storage, keys) = Create();
        var study = foundation.CreateMaterial(did, new MaterialInput("document", "Правило", "text/plain", "Текст правила"));
        var started = foundation.StartResearch(did, new StartResearchInput("empty", "Исследование"));
        var question = foundation.UpdateQuestion(did, started.Question!.Key,
            new UpdateQuestionInput("Что запрещено?"), started.Question!.Etag);
        var attached = foundation.AttachMaterial(did, question.Key, new AttachMaterialInput(study.Key), question.Etag);
        var updated = foundation.UpdateResearch(did, started.Research.Key,
            new UpdateResearchInput("Проверка", [attached.Key]), started.Research.Etag);
        var run = foundation.RunResearch(did, updated.Key);
        Assert.NotNull(run);

        var stats = account.GetStats(did, "30d", "UTC");
        Assert.Equal("30d", stats.Period.Kind);
        Assert.Equal(1, stats.Files.Uploaded);
        Assert.True(stats.Files.Bytes > 0);
        Assert.Equal(1, stats.Studies.Created);
        Assert.Equal(1, stats.Reports.Completed);
        Assert.Equal(1, stats.Runs.Succeeded);
        Assert.Equal(0, stats.Runs.Failed);
        Assert.Equal(1, stats.Activity.Count(x => x.Files > 0));
        Assert.Equal(1, stats.Activity.Count(x => x.Reports > 0));
        Assert.Empty(stats.Errors);

        var empty = account.GetStats(did, "all", "Europe/Moscow");
        Assert.Equal("all", empty.Period.Kind);
        Assert.Null(empty.Period.From);
        Assert.Equal(90, empty.Activity.Count);
        Assert.Throws<FoundationException>(() => account.GetStats(did, "bad", "UTC"));
        Assert.Throws<FoundationException>(() => account.GetStats(did, "7d", "Not/AZone"));
    }
}
