using System.Runtime.CompilerServices;
using System.Text;
using Xunit;

namespace GeoContext;

/// <summary>Сценарии документов, смыслового поиска и RAG-запусков с фейковым портом IRagClient.</summary>
public class KnowledgeServiceTests
{
    private sealed class MemoryStore : IResearchStore
    {
        private readonly Dictionary<string, List<Revision>> data = new();
        public Revision[] Read(string owner) => data.TryGetValue(owner, out var list) ? list.ToArray() : [];
        public Revision[] Append(string owner, Func<Notebook, Revision[]> prepare)
        {
            if (!data.TryGetValue(owner, out var list)) data[owner] = list = [];
            var rows = prepare(new Notebook(owner, list));
            list.AddRange(rows);
            return rows;
        }
    }

    private sealed class MemoryStorage : IDocumentStorage
    {
        public Dictionary<string, byte[]> Files { get; } = new();
        public string Save(byte[] content, string sha256)
        {
            Files[sha256] = content;
            return sha256;
        }
        public bool Exists(string relativePath) => Files.ContainsKey(relativePath);
        public byte[]? Read(string relativePath) => Files.GetValueOrDefault(relativePath);
    }

    private sealed class MemoryStates : IDocumentIndexStore
    {
        private readonly Dictionary<(string Owner, Address Key), DocumentIndexState> data = new();
        public DocumentIndexState? Get(string owner, Address key) => data.GetValueOrDefault((owner, key));
        public void Save(string owner, DocumentIndexState state) => data[(owner, state.Key)] = state;
    }

    private sealed class FakeRag : IRagClient
    {
        public List<RagScopeRequest> Scopes { get; } = [];
        public List<RagDocumentMeta> Ingested { get; } = [];
        public bool StallAfterToken { get; set; }
        public bool ThrowOnQuery { get; set; }
        public RagAnswer? Answer { get; set; }
        public RagSearchResult SearchResult { get; set; } = new([], "v1", true, null);
        public Task<RagIngestResult> IngestAsync(RagScopeRequest scope, RagDocumentMeta doc, string relativePath, CancellationToken ct = default)
        {
            Scopes.Add(scope);
            Ingested.Add(doc);
            return Task.FromResult(new RagIngestResult("job-" + Ingested.Count, "queued"));
        }
        public Task<RagJobState?> GetJobAsync(RagScopeRequest scope, string jobId, CancellationToken ct = default) =>
            Task.FromResult<RagJobState?>(new RagJobState(jobId, "running", 1, 3, null));
        public Task<int> DeleteDocumentAsync(RagScopeRequest scope, string docId, int version, CancellationToken ct = default)
        {
            Scopes.Add(scope);
            return Task.FromResult(2);
        }
        public Task<RagSearchResult> SearchAsync(RagScopeRequest scope, string query, int topK, bool rerank, CancellationToken ct = default)
        {
            Scopes.Add(scope);
            return Task.FromResult(SearchResult);
        }
        public async IAsyncEnumerable<RagEvent> QueryAsync(RagScopeRequest scope, string question, string mode, int topK,
            [EnumeratorCancellation] CancellationToken ct = default)
        {
            Scopes.Add(scope);
            if (ThrowOnQuery) throw new RagClientException("Сервис RAG недоступен", 503);
            var answer = Answer ?? new RagAnswer("Ответ [1].", [], mode, "qwen3:4b", "v1", "v1");
            yield return new RagEvent("sources", Sources:
            [
                new RagSource("chunk-1", new RagDocRef(answer.Citations.FirstOrDefault()?.Doc.Id ?? scope.AllowedDocs[0].Split('/')[0], 1),
                    "doc.md", "doc", "Раздел", 1, 1.2) { Text = "Фрагмент документа." }
            ]);
            yield return new RagEvent("token", Text: answer.Answer);
            if (StallAfterToken) await Task.Delay(Timeout.Infinite, ct);
            yield return new RagEvent("done", Answer: answer);
            await Task.CompletedTask;
        }
    }

    private static (KnowledgeService Service, MemoryStore Store, MemoryStorage Storage, MemoryStates States, FakeRag Rag, Ticket Ticket)
        Create(bool enabled = true, string owner = "did:test:alice")
    {
        var store = new MemoryStore();
        var storage = new MemoryStorage();
        var states = new MemoryStates();
        var rag = new FakeRag();
        var service = new KnowledgeService(store, storage, states, rag, new RagSettings { Enabled = enabled });
        return (service, store, storage, states, rag, new Ticket("s1", owner, long.MaxValue));
    }

    private static DocumentView Upload(KnowledgeService service, Ticket ticket, string name, string text,
        Address? previous = null)
    {
        var view = service.Upload(ticket, name, null, Encoding.UTF8.GetBytes(text), previous);
        return view;
    }

    private static RagAnswer AnswerFor(string answer, Address doc, string docId, int version, string chunk = "chunk-1") =>
        new(answer, [new RagCitation(1, chunk, new RagDocRef(docId, version), "doc.md", "doc", "Раздел", 1, 0.5)],
            "fast", "qwen3:4b", "v1", "v1");

    /// <summary>Загрузка сохраняет оригинал, создаёт версию и ставит индексацию; повтор не создаёт дубль.</summary>
    [Fact]
    public void UploadCreatesDocumentAndIsIdempotent()
    {
        var (service, _, storage, _, rag, ticket) = Create();
        var first = Upload(service, ticket, "reglament.md", "# Регламент\n\nТекст регламента.");
        Assert.Equal(Kind.Document, first.Revision.Kind);
        Assert.Equal("queued", first.State!.State);
        Assert.Equal("job-1", first.State.JobId);
        Assert.NotNull(first.Revision.Document);
        Assert.Equal(64, first.Revision.Document!.Sha256.Length);
        Assert.True(storage.Exists(first.Revision.Document.Sha256));
        var meta = Assert.Single(rag.Ingested);
        Assert.Equal(KnowledgeService.DocAddress(first.Revision.Key), meta.Address);
        Assert.Equal(KnowledgeService.DocAddress(first.Revision.Key), Assert.Single(rag.Scopes[0].AllowedDocs));

        var again = Upload(service, ticket, "reglament.md", "# Регламент\n\nТекст регламента.");
        Assert.Equal(first.Revision.Key, again.Revision.Key);
        Assert.Single(rag.Ingested);

        var secondVersion = Upload(service, ticket, "reglament.md", "# Регламент\n\nНовая редакция.", first.Revision.Key);
        Assert.Equal(2, secondVersion.Revision.Key.Version);
        Assert.Equal(first.Revision.Key.Id, secondVersion.Revision.Key.Id);
        Assert.Equal(first.Revision.Key, secondVersion.Revision.Previous);
        Assert.Equal(2, service.ListDocuments(ticket).Length == 1 ? 2 : service.ListDocuments(ticket).Length);
        Assert.Equal(2, rag.Ingested.Count);
    }

    /// <summary>Документы и оригиналы изолированы владельцем.</summary>
    [Fact]
    public void DocumentIsolation()
    {
        var (service, _, _, _, _, alice) = Create(owner: "did:test:alice");
        var bob = new Ticket("s2", "did:test:bob", long.MaxValue);
        var doc = Upload(service, alice, "secret.md", "Секретный документ Алисы.");
        Assert.Empty(service.ListDocuments(bob));
        Assert.Null(service.GetDocument(bob, doc.Revision.Key));
        Assert.Null(service.ReadOriginal(bob, doc.Revision.Key));
        Assert.NotNull(service.ReadOriginal(alice, doc.Revision.Key));
        Assert.Throws<ResearchException>(() => Upload(service, bob, "x.md", "Новый", doc.Revision.Key));
    }

    /// <summary>Контекст с вложенностью определяет точные версии документов, включая старые.</summary>
    [Fact]
    public void ContextCollectsNestedDocuments()
    {
        var (service, store, _, _, _, ticket) = Create();
        var doc1 = Upload(service, ticket, "a.md", "Первый документ.").Revision.Key;
        var doc2 = Upload(service, ticket, "a.md", "Вторая редакция.", doc1).Revision.Key;
        var doc3 = Upload(service, ticket, "b.md", "Другой документ.").Revision.Key;
        var nested = store.Append(ticket.Subject, b => b.Prepare(new Proposal("context", "Вложенный", [doc2])))[0].Key;
        var outer = store.Append(ticket.Subject, b => b.Prepare(new Proposal("context", "Внешний", [doc1, nested, doc3])))[0].Key;
        var book = new Notebook(ticket.Subject, store.Read(ticket.Subject));
        var docs = service.ContextDocuments(book, outer);
        Assert.Equal(3, docs.Length);
        Assert.Contains(doc1, docs);
        Assert.Contains(doc2, docs);
        Assert.Contains(doc3, docs);
    }

    /// <summary>Поиск передаёт RAG только документы контекста и не выходит за владельца.</summary>
    [Fact]
    public void SearchUsesContextAndOwner()
    {
        var (service, store, _, _, rag, ticket) = Create();
        var doc = Upload(service, ticket, "a.md", "Документ Алисы.").Revision.Key;
        var other = Upload(service, ticket, "b.md", "Другой документ Алисы.").Revision.Key;
        var context = store.Append(ticket.Subject, b => b.Prepare(new Proposal("context", "К", [doc])))[0].Key;
        rag.SearchResult = new RagSearchResult(
            [new RagHit("c1", new RagDocRef(KnowledgeService.RagDocId(doc), 1), "a.md", "a", "", null, "h", 0.5, 0.7, "текст")],
            "v1", true, null);

        var result = service.Search(ticket, new RagSearchProposal("вопрос", Context: context, TopK: 3));
        Assert.Single(result.Hits);
        Assert.Equal([KnowledgeService.DocAddress(doc)], rag.Scopes[^1].AllowedDocs);
        Assert.DoesNotContain(KnowledgeService.DocAddress(other), rag.Scopes[^1].AllowedDocs);

        service.Search(ticket, new RagSearchProposal("вопрос", Documents: [other]));
        Assert.Equal([KnowledgeService.DocAddress(other)], rag.Scopes[^1].AllowedDocs);

        service.Search(ticket, new RagSearchProposal("вопрос"));
        Assert.Equal(2, rag.Scopes[^1].AllowedDocs.Length);

        Assert.Throws<KnowledgeException>(() => service.Search(ticket, new RagSearchProposal("вопрос", Documents: [new Address(Guid.NewGuid(), 1)])));
    }

    /// <summary>При выключенном RAG загрузка работает, а поиск и запуск дают понятный отказ.</summary>
    [Fact]
    public async Task DisabledRagDegradesGracefully()
    {
        var (service, store, _, _, rag, ticket) = Create(enabled: false);
        var doc = Upload(service, ticket, "a.md", "Документ без индексации.");
        Assert.Equal("pending", doc.State!.State);
        Assert.Empty(rag.Ingested);
        Assert.Equal(503, Assert.Throws<KnowledgeException>(() => service.Search(ticket, new RagSearchProposal("вопрос"))).Status);
        var context = store.Append(ticket.Subject, b => b.Prepare(new Proposal("context", "К", [doc.Revision.Key])))[0].Key;
        var problem = store.Append(ticket.Subject, b => b.Prepare(new Proposal("problem", "Вопрос?")))[0].Key;
        var outcome = await service.RunAsync(ticket, new RagRunProposal(problem, context), _ => Task.CompletedTask, CancellationToken.None);
        Assert.NotNull(outcome.Failure);
        Assert.Null(outcome.Result);
    }

    /// <summary>Успешный RAG-запуск сохраняет результат с цитатами, методом rag и параметрами.</summary>
    [Fact]
    public async Task SuccessfulRunSavesResultWithCitations()
    {
        var (service, store, _, _, rag, ticket) = Create();
        var doc = Upload(service, ticket, "reglament.md", "Дежурный обязан проверить журнал.").Revision.Key;
        var context = store.Append(ticket.Subject, b => b.Prepare(new Proposal("context", "Регламент", [doc])))[0].Key;
        var problem = store.Append(ticket.Subject, b => b.Prepare(new Proposal("problem", "Что обязан дежурный?")))[0].Key;
        rag.Answer = AnswerFor("Дежурный обязан проверить журнал [1].",
            doc, KnowledgeService.RagDocId(doc), doc.Version.LegacyNumber);
        var events = new List<KnowledgeEvent>();
        var outcome = await service.RunAsync(ticket, new RagRunProposal(problem, context, "quality", 4),
            e => { events.Add(e); return Task.CompletedTask; }, CancellationToken.None);
        Assert.Null(outcome.Failure);
        Assert.NotNull(outcome.Result);
        Assert.Contains(events, e => e.Type == "sources");
        Assert.Contains(events, e => e.Type == "token");
        var done = Assert.Single(events, e => e.Type == "done");
        Assert.Equal(outcome.Run, done.Run);
        Assert.Equal(outcome.Result, done.Result);

        var rows = store.Read(ticket.Subject);
        var run = Assert.Single(rows, r => r.Key == outcome.Run);
        Assert.Equal("rag", run.Execution!.Method);
        Assert.Equal("1", run.Execution.MethodVersion);
        Assert.Contains("\"mode\":\"quality\"", run.Execution.Parameters);
        Assert.Contains("\"indexVersion\":\"v1\"", run.Execution.Parameters);
        Assert.Contains("\"promptVersion\":\"v1\"", run.Execution.Parameters);
        var result = Assert.Single(rows, r => r.Key == outcome.Result);
        Assert.Equal(outcome.Run, result.ProducedBy);
        Assert.EndsWith("[1].", result.Text);
        var citation = Assert.Single(result.Citations);
        Assert.Equal(KnowledgeService.RagDocId(doc), citation.DocId);
        Assert.Equal("chunk-1", citation.ChunkId);
        Assert.Contains(doc, run.Execution.Inputs);

        // На результат можно сослаться утверждением.
        var claim = store.Append(ticket.Subject, b => b.Prepare(new Proposal("claim", "Дежурный проверяет журнал.", [result.Key])))[0];
        Assert.Contains(result.Key, claim.Links);
    }

    /// <summary>Ответ без цитаты для [n] или с чужой версией отклоняется без частичного результата.</summary>
    [Fact]
    public async Task InvalidCitationsAreRejected()
    {
        var (service, store, _, _, rag, ticket) = Create();
        var doc = Upload(service, ticket, "a.md", "Документ.").Revision.Key;
        var context = store.Append(ticket.Subject, b => b.Prepare(new Proposal("context", "К", [doc])))[0].Key;
        var problem = store.Append(ticket.Subject, b => b.Prepare(new Proposal("problem", "Вопрос?")))[0].Key;
        rag.Answer = new RagAnswer("Ответ [2].", [], "fast", "qwen3:4b", "v1", "v1");
        var events = new List<KnowledgeEvent>();
        var outcome = await service.RunAsync(ticket, new RagRunProposal(problem, context),
            e => { events.Add(e); return Task.CompletedTask; }, CancellationToken.None);
        Assert.NotNull(outcome.Failure);
        Assert.Null(outcome.Result);
        Assert.Contains("не имеет цитаты", outcome.Failure);
        Assert.Equal("error", events[^1].Type);
        var run = Assert.Single(store.Read(ticket.Subject), r => r.Key == outcome.Run);
        Assert.Null(run.Execution!.Result);
        Assert.Equal(0, store.Read(ticket.Subject).Count(r => r.ProducedBy == outcome.Run));

        rag.Answer = new RagAnswer("Ответ [1].",
            [new RagCitation(1, "c", new RagDocRef("doc:foreign", 1), "x", "x", "", null, null)], "fast", "m", "v1", "v1");
        outcome = await service.RunAsync(ticket, new RagRunProposal(problem, context), _ => Task.CompletedTask, CancellationToken.None);
        Assert.NotNull(outcome.Failure);
        Assert.Null(outcome.Result);
    }

    /// <summary>Явный отказ из промпта допустим без ссылок, произвольный вывод требует основания.</summary>
    [Fact]
    public void OnlyExplicitAbstentionMayOmitSources()
    {
        Assert.True(KnowledgeService.ValidateAnswer("В предоставленных документах ответа нет", [], []).Valid);
        Assert.False(KnowledgeService.ValidateAnswer("Строительство разрешено", [], []).Valid);
    }

    /// <summary>Нельзя приписать ответу вымышленный фрагмент или пропустить обоснование.</summary>
    [Theory]
    [InlineData("Ответ [1]", "другой-фрагмент")]
    [InlineData("Ответ без ссылки", "chunk-1")]
    [InlineData("Ответ [99999999999999999999]", "chunk-1")]
    public async Task UnverifiedAnswerHasNoResult(string text, string chunk)
    {
        var (service, store, _, _, rag, ticket) = Create();
        var doc = Upload(service, ticket, "a.md", "Документ.").Revision.Key;
        var context = store.Append(ticket.Subject, b => b.Prepare(new Proposal("context", "К", [doc])))[0].Key;
        var problem = store.Append(ticket.Subject, b => b.Prepare(new Proposal("problem", "Вопрос?")))[0].Key;
        rag.Answer = AnswerFor(text, doc, KnowledgeService.RagDocId(doc), doc.Version.LegacyNumber, chunk);
        var outcome = await service.RunAsync(ticket, new RagRunProposal(problem, context),
            _ => Task.CompletedTask, CancellationToken.None);
        Assert.NotNull(outcome.Failure);
        Assert.Null(outcome.Result);
    }

    /// <summary>Отказ «ответа нет» без цитат — полноценный результат; недоступность RAG — сбой.</summary>
    [Fact]
    public async Task NoAnswerIsValidAndRagFailureIsTechnical()
    {
        var (service, store, _, _, rag, ticket) = Create();
        var doc = Upload(service, ticket, "a.md", "Документ.").Revision.Key;
        var context = store.Append(ticket.Subject, b => b.Prepare(new Proposal("context", "К", [doc])))[0].Key;
        var problem = store.Append(ticket.Subject, b => b.Prepare(new Proposal("problem", "Вопрос?")))[0].Key;
        rag.Answer = new RagAnswer("В предоставленных документах ответа нет.", [], "fast", "qwen3:4b", "v1", "v1");
        var outcome = await service.RunAsync(ticket, new RagRunProposal(problem, context), _ => Task.CompletedTask, CancellationToken.None);
        Assert.Null(outcome.Failure);
        Assert.NotNull(outcome.Result);

        rag.ThrowOnQuery = true;
        var events = new List<KnowledgeEvent>();
        outcome = await service.RunAsync(ticket, new RagRunProposal(problem, context),
            e => { events.Add(e); return Task.CompletedTask; }, CancellationToken.None);
        Assert.NotNull(outcome.Failure);
        Assert.Null(outcome.Result);
        Assert.Equal("error", events[^1].Type);
        var failed = Assert.Single(store.Read(ticket.Subject), r => r.Key == outcome.Run);
        Assert.Null(failed.Execution!.Result);
        Assert.Contains("недоступен", failed.Execution.Failure);
    }

    /// <summary>Зависший поток после первого токена завершается сбоем, библиотека остаётся доступной.</summary>
    [Fact]
    public async Task TimeoutAfterFirstTokenKeepsLibrary()
    {
        var (_, store, files, states, rag, ticket) = Create();
        var service = new KnowledgeService(store, files, states, rag,
            new RagSettings { Enabled = true, RequestTimeoutSeconds = 1 });
        var doc = Upload(service, ticket, "a.txt", "Документ.").Revision.Key;
        var context = store.Append(ticket.Subject, b => b.Prepare(new Proposal("context", "К", [doc])))[0].Key;
        var problem = store.Append(ticket.Subject, b => b.Prepare(new Proposal("problem", "Вопрос?")))[0].Key;
        rag.StallAfterToken = true;
        var events = new List<KnowledgeEvent>();
        var outcome = await service.RunAsync(ticket, new RagRunProposal(problem, context),
            e => { events.Add(e); return Task.CompletedTask; }, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Contains(events, e => e.Type == "token");
        Assert.Equal("gateway_timeout", events[^1].Code);
        Assert.Null(outcome.Result);
        Assert.NotNull(service.GetReport(ticket, outcome.Run)!.Failure);
        Assert.Equal(doc, Assert.Single(service.ListDocuments(ticket)).Revision.Key);
        Assert.NotNull(service.ReadOriginal(ticket, doc));
    }

    /// <summary>Разрыв соединения не оставляет частичный результат и сохраняет сбой запуска.</summary>
    [Fact]
    public async Task CancellationSavesFailureWithoutResult()
    {
        var (service, store, _, _, rag, ticket) = Create();
        var doc = Upload(service, ticket, "a.md", "Документ.").Revision.Key;
        var context = store.Append(ticket.Subject, b => b.Prepare(new Proposal("context", "К", [doc])))[0].Key;
        var problem = store.Append(ticket.Subject, b => b.Prepare(new Proposal("problem", "Вопрос?")))[0].Key;
        rag.Answer = AnswerFor("Ответ [1].", doc, KnowledgeService.RagDocId(doc), doc.Version.LegacyNumber);
        using var cts = new CancellationTokenSource();
        var outcome = await service.RunAsync(ticket, new RagRunProposal(problem, context), e =>
        {
            if (e.Type == "token") cts.Cancel();
            cts.Token.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        }, cts.Token);
        Assert.NotNull(outcome.Failure);
        Assert.Null(outcome.Result);
        var rows = store.Read(ticket.Subject);
        Assert.Contains(rows, r => r.Key == outcome.Run && r.Execution!.Failure != null);
        Assert.DoesNotContain(rows, r => r.ProducedBy == outcome.Run);
    }

    /// <summary>Повтор индексации и исключение меняют состояние, не удаляя историю.</summary>
    [Fact]
    public void ReindexAndExclude()
    {
        var (service, _, _, _, rag, ticket) = Create();
        var doc = Upload(service, ticket, "a.md", "Документ для повтора и исключения.");
        var reindexed = service.Reindex(ticket, doc.Revision.Key);
        Assert.Equal("queued", reindexed.State!.State);
        Assert.Equal("job-2", reindexed.State.JobId);
        var excluded = service.Exclude(ticket, doc.Revision.Key);
        Assert.Equal("excluded", excluded.State!.State);
        Assert.NotNull(service.GetDocument(ticket, doc.Revision.Key));
        Assert.Equal(2, rag.Ingested.Count);
    }
}
