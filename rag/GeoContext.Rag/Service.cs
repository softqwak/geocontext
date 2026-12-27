using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GeoContext.Rag;

/// <summary>Ядро сервиса RAG: индексация, поиск, генерация, очередь и планировщик.</summary>
public sealed class RagService : IDisposable
{
    private static readonly Guid PointNamespace = new("7f2e9f7a-3f6d-5a6e-9a43-0f6a3c6d2f11");
    private readonly RagConfig config;
    private readonly string originalsRoot;
    private readonly byte[] secret;
    private readonly IndexResolver resolver;
    private readonly JsonlLogger logger;
    private readonly JobStore jobs;
    private readonly HttpClient httpLlm;
    private readonly object heavy = new();
    private readonly object phaseLock = new();
    private readonly object wake = new();
    private readonly CancellationTokenSource stop = new();
    private readonly Thread? worker;
    private string phase = "idle";
    private bool disposed;

    /// <summary>Провайдер эмбеддингов.</summary>
    public IEmbedder Embedder { get; set; }
    /// <summary>Провайдер разреженных векторов.</summary>
    public ISparseEncoder Sparse { get; }
    /// <summary>Векторный индекс.</summary>
    public IVectorIndex Index { get; set; }
    /// <summary>Реранкер.</summary>
    public IReranker Reranker { get; set; }
    /// <summary>Провайдер генерации.</summary>
    public ILlm Llm { get; set; }
    /// <summary>Каталог данных.</summary>
    public string DataDir { get; }
    /// <summary>Журнал событий.</summary>
    public JsonlLogger Logger => logger;
    /// <summary>Хранилище заданий.</summary>
    public JobStore Jobs => jobs;
    /// <summary>Версия индекса.</summary>
    public string IndexVersion => config.Service.IndexVersion;
    /// <summary>Нужно ли автоматически запускать фоновый работник.</summary>
    public bool AutoWorker { get; }

    private bool Minimal => string.Equals(config.Providers.Mode, "minimal", StringComparison.OrdinalIgnoreCase);

    private void EnsureFullMode()
    {
        if (Minimal)
            throw new RagException("service_unavailable",
                "Минимальный RAG поддерживает только генерацию по явным источникам", 503);
    }

    /// <summary>Создаёт сервис с реальными или фейковыми провайдерами.</summary>
    public RagService(RagConfig config, bool startWorker = true, IEmbedder? embedder = null,
        IVectorIndex? index = null, IReranker? reranker = null, ILlm? llm = null, ISparseEncoder? sparse = null,
        HttpClient? llmHttp = null)
    {
        this.config = config;
        AutoWorker = startWorker;
        DataDir = config.Service.DataDir;
        Directory.CreateDirectory(DataDir);
        originalsRoot = Path.GetFullPath(config.Service.OriginalsRoot);
        secret = config.Secret();
        resolver = new IndexResolver(config.Storage.Strategy, config.Storage.CollectionPrefix, config.Service.IndexVersion);
        logger = new JsonlLogger(config.Service.LogDir);
        jobs = new JobStore(DataDir);
        Sparse = sparse ?? new HashBm25();
        var httpEmbed = new HttpClient { Timeout = TimeSpan.FromSeconds(35) };
        var httpRerank = new HttpClient { Timeout = TimeSpan.FromSeconds(config.Reranker.TimeoutSec) };
        httpLlm = llmHttp ?? new HttpClient { Timeout = TimeSpan.FromSeconds(config.Llm.TimeoutSec) };
        var httpQdrant = new HttpClient { Timeout = TimeSpan.FromSeconds(config.Qdrant.TimeoutSec) };
        var mode = (config.Providers.Mode ?? "fake").Trim().ToLowerInvariant();
        if (mode == "real")
        {
            var embeddingApi = config.Ollama.Api?.Trim().ToLowerInvariant();
            Embedder = embedder ?? (embeddingApi == "openai"
                ? new OpenAiEmbedder(httpEmbed, config.Ollama)
                : new OllamaEmbedder(httpEmbed, config.Ollama));
            Index = index ?? new QdrantIndex(httpQdrant, config.Qdrant);
            Reranker = reranker ?? new HttpReranker(httpRerank, config.Reranker);
            Llm = llm ?? new OllamaLlm(httpLlm, config.Ollama);
        }
        else if (mode == "minimal")
        {
            // Минимальный режим обслуживает только /v1/generate по явным источникам:
            // индексация, поиск и реранк не используются, поэтому Qdrant и эмбеддинги не нужны.
            Embedder = embedder ?? new FakeEmbedder();
            Index = index ?? new FakeVectorIndex();
            Reranker = reranker ?? new FakeReranker(enabled: false);
            Llm = llm ?? new OllamaLlm(httpLlm, config.Ollama);
        }
        else
        {
            Embedder = embedder ?? new FakeEmbedder();
            Index = index ?? new FakeVectorIndex();
            Reranker = reranker ?? new FakeReranker();
            Llm = llm ?? new FakeLlm();
        }
        if (startWorker)
        {
            worker = new Thread(WorkerLoop) { IsBackground = true, Name = "rag-worker" };
            worker.Start();
        }
    }

    private void WorkerLoop()
    {
        while (!stop.IsCancellationRequested)
        {
            var job = jobs.ClaimNext();
            if (job == null)
            {
                lock (wake) Monitor.Wait(wake, 500);
                continue;
            }
            RunJob(job);
        }
    }

    /// <summary>Синхронно выполняет все задания очереди (тесты и CLI).</summary>
    public void Drain()
    {
        while (jobs.ClaimNext() is { } job) RunJob(job);
    }

    /// <summary>Останавливает фоновый работник.</summary>
    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        stop.Cancel();
        lock (wake) Monitor.PulseAll(wake);
        worker?.Join(3000);
        stop.Dispose();
    }

    private void Pulse()
    {
        lock (wake) Monitor.PulseAll(wake);
    }

    private bool EnterQuery()
    {
        if (!Monitor.TryEnter(heavy, TimeSpan.FromSeconds(config.Service.QueryWaitSeconds)))
            throw new RagException("conflict", "Идёт индексация, повторите запрос позже", 409);
        SetPhase("query");
        return true;
    }

    private void ExitQuery()
    {
        SetPhase("idle");
        Monitor.Exit(heavy);
    }

    private void SetPhase(string value)
    {
        lock (phaseLock) phase = value;
    }

    private string Phase()
    {
        lock (phaseLock) return phase;
    }

    /// <summary>Проверяет scope-токен.</summary>
    public Scope CheckScope(string? token, long? now = null) => ScopeToken.Verify(secret, token, now);

    /// <summary>Состояние сервиса для /v1/health.</summary>
    public object Health()
    {
        var (pending, running) = jobs.Counts();
        var minimal = Minimal;
        var generationReady = SafeHealth(Llm);
        var embeddingReady = !minimal && SafeHealth(Embedder);
        var rerankerReady = !minimal && SafeHealth(Reranker);
        var qdrantReady = !minimal && SafeHealth(Index);
        var localLlmReady = minimal ? generationReady : generationReady && embeddingReady;
        return new
        {
            status = "ok", version = "0.1.0", mode = minimal ? "minimal" : "full",
            ollama = localLlmReady,
            generation = generationReady,
            embedding = embeddingReady,
            reranker = rerankerReady, qdrant = qdrantReady,
            models = new
            {
                embedding = new
                {
                    model = config.Ollama.EmbedModel, dimensions = Embedder.Dim, ready = embeddingReady,
                    active = !minimal, source = config.Ollama.Source
                },
                reranker = new
                {
                    model = config.Reranker.Model, ready = rerankerReady, active = !minimal,
                    source = config.Reranker.Source
                }
            },
            queue = new { pending, running }, phase = Phase(),
            index_version = IndexVersion, modes = config.Modes.Keys.OrderBy(x => x).ToArray()
        };
    }

    private static bool SafeHealth(ILlm provider) { try { return provider.Health(); } catch (Exception) { return false; } }
    private static bool SafeHealth(IEmbedder provider) { try { return provider.Health(); } catch (Exception) { return false; } }
    private static bool SafeHealth(IReranker provider) { try { return provider.Health(); } catch (Exception) { return false; } }
    private static bool SafeHealth(IVectorIndex provider) { try { return provider.Health(); } catch (Exception) { return false; } }

    /// <summary>Ответ на постановку индексации в очередь.</summary>
    public sealed record IngestAccepted(string JobId, string State);

    /// <summary>Ответ на удаление версии из индекса.</summary>
    public sealed record DeleteResult(int DeletedPoints);

    /// <summary>Проверяет оригинал и ставит индексацию в очередь.</summary>
    public IngestAccepted EnqueueIngest(Scope scope, DocMeta doc, string path)
    {
        EnsureFullMode();
        if (!scope.Allows(doc.Address)) throw new RagException("forbidden", "Scope-токен не разрешает индексацию этого документа", 403);
        if (string.IsNullOrWhiteSpace(doc.Address) || string.IsNullOrWhiteSpace(doc.DocId) || doc.Version < 1 ||
            string.IsNullOrWhiteSpace(doc.Source) || string.IsNullOrWhiteSpace(doc.Title) ||
            string.IsNullOrWhiteSpace(doc.Sha256))
            throw new RagException("validation_error", "Не заполнены обязательные поля doc", 422);
        if (string.IsNullOrWhiteSpace(path) || Path.IsPathRooted(path) || path.Split('/', '\\').Contains(".."))
            throw new RagException("forbidden", "Путь к оригиналу должен быть относительным и внутри тома", 403);
        var target = Path.GetFullPath(Path.Combine(originalsRoot, path));
        if (!target.StartsWith(originalsRoot + Path.DirectorySeparatorChar, StringComparison.Ordinal) && target != originalsRoot)
            throw new RagException("forbidden", "Путь выходит за корень тома оригиналов", 403);
        if (!File.Exists(target)) throw new RagException("validation_error", "Оригинал документа не найден", 422);
        var expected = doc.Sha256.Replace("sha256:", "", StringComparison.OrdinalIgnoreCase).ToLowerInvariant();
        if (expected.Length != 64 || expected.Any(c => !Uri.IsHexDigit(c)))
            throw new RagException("validation_error", "Некорректный SHA-256", 422);
        var actual = TextUtil.Sha256(File.ReadAllBytes(target));
        if (actual != expected) throw new RagException("forbidden", "Содержимое оригинала не совпадает с SHA-256", 403);
        var jobId = Guid.NewGuid().ToString("N");
        var payload = new JobPayload { Doc = doc, Path = path.Replace('\\', '/'), OwnerKey = scope.Owner };
        var record = jobs.Enqueue(jobId, scope.Owner, doc.Address, payload);
        logger.Write("ingest", new { @event = "queued", job_id = jobId, doc_address = doc.Address });
        Pulse();
        return new IngestAccepted(jobId, record.State);
    }

    private void RunJob(JobRecord job)
    {
        var watch = Stopwatch.StartNew();
        Monitor.Enter(heavy);
        SetPhase("ingest");
        var doc = job.Payload.Doc;
        try
        {
            var target = Path.GetFullPath(Path.Combine(originalsRoot, job.Payload.Path));
            var pages = Extractor.Extract(new FileInfo(target), doc.Mime).Select(p => (p.Page, Extractor.Clean(p.Text))).ToList();
            var chunks = Chunker.ChunkPages(pages, config.Chunking);
            jobs.Update(job.Id, chunksTotal: chunks.Count);
            var resolved = resolver.Resolve(job.Payload.OwnerKey);
            Index.Ensure(resolved.Collection, Embedder.Dim);
            Index.Delete(resolved.Collection, new IndexFilter { OwnerKey = job.Payload.OwnerKey, DocAddress = doc.Address });
            var batchSize = Math.Max(1, config.Ollama.EmbedBatchSize);
            var done = 0;
            for (var start = 0; start < chunks.Count; start += batchSize)
            {
                var batch = chunks.Skip(start).Take(batchSize).ToArray();
                var texts = batch.Select(c => c.Text).ToList();
                var dense = Embedder.Embed(texts);
                var sparse = Sparse.Encode(texts);
                var points = new List<VectorPoint>();
                for (var i = 0; i < batch.Length; i++)
                {
                    var chunk = batch[i];
                    points.Add(new VectorPoint
                    {
                        Id = UuidV5(PointNamespace, $"{doc.Address}:{chunk.Index}"),
                        Dense = dense[i], SparseIndices = sparse[i].Indices, SparseValues = sparse[i].Values,
                        Payload = new ChunkPayload
                        {
                            Text = chunk.Text, OwnerKey = job.Payload.OwnerKey, DocAddress = doc.Address, DocId = doc.DocId,
                            DocVersion = doc.Version, Source = doc.Source, Title = doc.Title, Section = chunk.Section,
                            Page = chunk.Page, ChunkIndex = chunk.Index, Lang = string.IsNullOrEmpty(doc.Lang) ? "ru" : doc.Lang,
                            Mime = doc.Mime, ContentHash = chunk.ContentHash, TokenCount = chunk.TokenCount,
                            IndexVersion = IndexVersion, CreatedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
                        }
                    });
                }
                Index.Upsert(resolved.Collection, points);
                done += batch.Length;
                jobs.Update(job.Id, chunksDone: done);
            }
            Index.Delete(resolved.Collection, new IndexFilter
            {
                OwnerKey = job.Payload.OwnerKey, DocId = doc.DocId, ExcludeDocVersion = doc.Version
            });
            jobs.Update(job.Id, state: "done");
            logger.Write("ingest", new
            {
                @event = "done", job_id = job.Id, doc_address = doc.Address, chunks = chunks.Count,
                tokens = chunks.Sum(c => c.TokenCount), duration_ms = watch.ElapsedMilliseconds, status = "done",
                index_version = IndexVersion
            });
        }
        catch (Exception e)
        {
            var message = e is RagException rag ? rag.Message : $"Ошибка индексации: {e.GetType().Name}";
            jobs.Update(job.Id, state: "error", error: message);
            logger.Write("ingest", new
            {
                @event = "error", job_id = job.Id, doc_address = doc.Address, status = "error",
                error_code = e is RagException re ? re.Code : e.GetType().Name, duration_ms = watch.ElapsedMilliseconds
            });
        }
        finally
        {
            SetPhase("idle");
            Monitor.Exit(heavy);
        }
    }

    /// <summary>Возвращает состояние задания владельца.</summary>
    public object GetJob(Scope scope, string jobId)
    {
        var job = jobs.Get(jobId);
        if (job == null || job.OwnerKey != scope.Owner) throw new RagException("not_found", "Задание не найдено", 404);
        return job.Public();
    }

    /// <summary>Удаляет точки версии документа владельца.</summary>
    public DeleteResult DeleteDocument(Scope scope, string docId, int version)
    {
        EnsureFullMode();
        if (!Index.Health()) throw new RagException("service_unavailable", "Qdrant недоступен", 503);
        var resolved = resolver.Resolve(scope.Owner);
        Index.Ensure(resolved.Collection, Embedder.Dim);
        var deleted = Index.Delete(resolved.Collection, new IndexFilter
        {
            OwnerKey = scope.Owner, DocId = docId, DocVersion = version
        });
        return new DeleteResult(deleted);
    }

    private IndexFilter BuildFilter(Scope scope, SearchFilters? filters)
    {
        return new IndexFilter
        {
            OwnerKey = scope.Owner, DocAddresses = scope.Docs,
            Lang = filters?.Lang, Source = filters?.Source, Title = filters?.Title, Mime = filters?.Mime
        };
    }

    /// <summary>Гибридный поиск dense+sparse, RRF, дедупликация и реранк с деградацией.</summary>
    public SearchResponse Search(Scope scope, string query, int topK = 6, SearchFilters? filters = null,
        bool rerank = true, string mode = "fast")
    {
        EnsureFullMode();
        if (string.IsNullOrWhiteSpace(query)) throw new RagException("validation_error", "Пустой поисковый запрос", 422);
        if (!Index.Health()) throw new RagException("service_unavailable", "Qdrant недоступен", 503);
        EnterQuery();
        try
        {
            var total = Stopwatch.StartNew();
            var timings = new Dictionary<string, long>();
            var step = Stopwatch.StartNew();
            var qVector = Embedder.Embed([query])[0];
            timings["embed"] = step.ElapsedMilliseconds;
            step.Restart();
            var qSparse = Sparse.Encode([query])[0];
            var resolved = resolver.Resolve(scope.Owner);
            Index.Ensure(resolved.Collection, Embedder.Dim);
            var filter = BuildFilter(scope, filters);
            var denseHits = Index.SearchDense(resolved.Collection, qVector, config.Qdrant.DenseLimit, filter);
            var sparseHits = Index.SearchSparse(resolved.Collection, qSparse.Indices, qSparse.Values, config.Qdrant.SparseLimit, filter);
            timings["search"] = step.ElapsedMilliseconds;
            step.Restart();

            var fusion = new Dictionary<string, (IndexHit Hit, double Score, double? Dense, double? Sparse)>(StringComparer.Ordinal);
            for (var rank = 1; rank <= denseHits.Count; rank++)
            {
                var hit = denseHits[rank - 1];
                var entry = fusion.TryGetValue(hit.Id, out var existing) ? existing : (hit, 0.0, null, null);
                fusion[hit.Id] = (entry.Item1, entry.Item2 + 1.0 / (config.Qdrant.RrfK + rank), hit.Score, entry.Item4);
            }
            for (var rank = 1; rank <= sparseHits.Count; rank++)
            {
                var hit = sparseHits[rank - 1];
                var entry = fusion.TryGetValue(hit.Id, out var existing) ? existing : (hit, 0.0, null, null);
                fusion[hit.Id] = (entry.Item1, entry.Item2 + 1.0 / (config.Qdrant.RrfK + rank), entry.Item3, hit.Score);
            }
            var ordered = fusion.Values.OrderByDescending(x => x.Score).ThenBy(x => x.Hit.Id, StringComparer.Ordinal).ToList();
            var seenHashes = new HashSet<string>(StringComparer.Ordinal);
            var perDoc = new Dictionary<string, int>(StringComparer.Ordinal);
            var candidates = new List<(IndexHit Hit, double Score, double? Dense, double? Sparse)>();
            foreach (var entry in ordered)
            {
                var payload = entry.Hit.Payload;
                var hash = string.IsNullOrEmpty(payload.ContentHash) ? entry.Hit.Id : payload.ContentHash;
                if (!seenHashes.Add(hash)) continue;
                var docKey = string.IsNullOrEmpty(payload.DocAddress) ? payload.DocId : payload.DocAddress;
                if (perDoc.GetValueOrDefault(docKey) >= config.Search.MaxChunksPerDoc) continue;
                perDoc[docKey] = perDoc.GetValueOrDefault(docKey) + 1;
                candidates.Add(entry);
            }
            candidates = candidates.Take(Math.Max(config.Qdrant.FusionLimit, topK)).ToList();
            var modeOptions = config.Modes.GetValueOrDefault(mode) ?? new ModeOptions();
            var rerankCandidates = Math.Max(modeOptions.RerankCandidates, topK);
            candidates = candidates.Take(rerankCandidates).ToList();

            string? warning = null;
            var usedRerank = false;
            var scored = new List<(IndexHit Hit, double Score, double? Dense, double? Sparse, double? Rerank)>();
            if (rerank && candidates.Count > 0)
            {
                try
                {
                    var pairs = Reranker.Rerank(query, candidates.Select(c => c.Hit.Payload.Text).ToList(), candidates.Count);
                    var byIndex = pairs.ToDictionary(x => x.Index, x => x.Score);
                    for (var i = 0; i < candidates.Count; i++)
                    {
                        if (!byIndex.TryGetValue(i, out var score)) continue;
                        if (score >= config.Reranker.ScoreThreshold)
                            scored.Add((candidates[i].Hit, candidates[i].Score, candidates[i].Dense, candidates[i].Sparse, score));
                    }
                    scored = scored.OrderByDescending(x => x.Rerank).ThenByDescending(x => x.Score).ToList();
                    usedRerank = true;
                }
                catch (Exception e)
                {
                    warning = "reranker_unavailable";
                    logger.Write("query", new { @event = "reranker_degraded", code = e is RagException re ? re.Code : e.GetType().Name });
                }
            }
            if (!usedRerank)
                scored = candidates.Select(c => (c.Hit, c.Score, c.Dense, c.Sparse, (double?)null)).ToList();
            timings["rerank"] = step.ElapsedMilliseconds;
            timings["total"] = total.ElapsedMilliseconds;
            var hits = scored.Take(Math.Max(1, topK)).Select(entry => new SearchHit
            {
                ChunkId = entry.Hit.Id,
                Doc = new HitDoc
                {
                    Id = entry.Hit.Payload.DocId, Version = entry.Hit.Payload.DocVersion,
                    Address = entry.Hit.Payload.DocAddress
                },
                Source = entry.Hit.Payload.Source, Title = entry.Hit.Payload.Title, Section = entry.Hit.Payload.Section,
                Page = entry.Hit.Payload.Page, ContentHash = entry.Hit.Payload.ContentHash,
                DenseScore = entry.Dense, RerankScore = usedRerank ? entry.Rerank : null, Text = entry.Hit.Payload.Text
            }).ToList();
            logger.Write("query", new
            {
                @event = "search", owner = scope.Owner, jti = scope.Jti, index_version = IndexVersion,
                hits = hits.Select(h => new { chunk_id = h.ChunkId, doc = $"{h.Doc.Id}/{h.Doc.Version}", rerank_score = h.RerankScore }).ToArray(),
                rerank = usedRerank, warning, latency_ms = timings
            });
            return new SearchResponse
            {
                Hits = hits, LatencyMs = timings, IndexVersion = IndexVersion, RerankerUsed = usedRerank, Warning = warning
            };
        }
        finally { ExitQuery(); }
    }

    private LlmCallOptions OptionsForMode(string mode, RagGenerationOptions? generation)
    {
        if (!config.Modes.TryGetValue(mode, out var options)) throw new RagException("validation_error", "Неизвестный режим генерации", 422);
        return new LlmCallOptions
        {
            Model = string.IsNullOrWhiteSpace(generation?.Model) ? options.Model : generation!.Model!.Trim(),
            Think = options.Think, Temperature = options.Temperature, NumCtx = options.NumCtx,
            MaxTokens = config.Llm.MaxTokens, KeepAlive = config.Llm.KeepAlive, TopP = options.TopP, TopK = options.TopK,
            PresencePenalty = options.PresencePenalty
        };
    }

    private ILlm ResolveLlm(RagGenerationOptions? generation)
    {
        var provider = string.IsNullOrWhiteSpace(generation?.Provider) ? "local" : generation!.Provider!.Trim();
        if (provider is "local" or "ollama") return Llm;
        if (provider == "openai")
        {
            if (string.IsNullOrWhiteSpace(generation?.ApiKey))
                throw new RagException("service_unavailable", "Не задан API-ключ внешнего провайдера", 503);
            return new OpenAiLlm(httpLlm, config.OpenAi, generation.ApiKey);
        }
        throw new RagException("validation_error", "Неизвестный поставщик генерации", 422);
    }

    private (List<SourceMeta> Sources, Dictionary<string, long> Timings) PrepareSources(Scope scope, string question,
        string mode, int topK, SearchFilters? filters)
    {
        var requested = topK > 0 ? topK : config.Search.MaxChunks;
        var found = Search(scope, question, requested, filters, true, mode);
        var maxChunks = Math.Min(requested, config.Search.MaxChunks);
        var sources = new List<SourceMeta>();
        var used = 0;
        foreach (var hit in found.Hits)
        {
            var tokens = TextUtil.EstimateTokens(hit.Text);
            if (sources.Count > 0 && used + tokens > config.Search.MaxContextTokens) continue;
            sources.Add(new SourceMeta
            {
                ChunkId = hit.ChunkId, Doc = hit.Doc, Source = hit.Source, Title = hit.Title, Section = hit.Section,
                Page = hit.Page, RerankScore = hit.RerankScore, Text = hit.Text
            });
            used += tokens;
            if (sources.Count >= maxChunks) break;
        }
        return (sources, found.LatencyMs);
    }

    /// <summary>Поток событий sources, token, done или error.</summary>
    public IEnumerable<QueryEvent> StreamQuery(Scope scope, string question, string mode = "fast", int topK = 6,
        SearchFilters? filters = null, RagGenerationOptions? generation = null)
    {
        using var enumerator = CoreQuery(scope, question, mode, topK, filters, generation).GetEnumerator();
        while (true)
        {
            bool hasNext = false;
            QueryEvent? current = null;
            QueryEvent? failure = null;
            try
            {
                hasNext = enumerator.MoveNext();
                if (hasNext) current = enumerator.Current;
            }
            catch (RagException e)
            {
                failure = new QueryEvent { Type = "error", Code = e.Code, Message = e.Message };
            }
            catch (Exception e)
            {
                logger.Write("query", new { @event = "error", owner = scope.Owner, jti = scope.Jti, code = e.GetType().Name });
                failure = new QueryEvent { Type = "error", Code = "internal_error", Message = "Внутренняя ошибка сервиса RAG" };
            }
            if (failure != null) { yield return failure; yield break; }
            if (!hasNext) yield break;
            yield return current!;
        }
    }

    private IEnumerable<QueryEvent> CoreQuery(Scope scope, string question, string mode, int topK, SearchFilters? filters,
        RagGenerationOptions? generation)
    {
        var started = Stopwatch.StartNew();
        if (string.IsNullOrWhiteSpace(question)) throw new RagException("validation_error", "Пустой вопрос", 422);
        var options = OptionsForMode(mode, generation);
        var (sources, timings) = PrepareSources(scope, question, mode, topK, filters);
        yield return new QueryEvent { Type = "sources", Sources = sources };
        if (sources.Count == 0)
        {
            var answer = Citations.NoAnswer;
            yield return new QueryEvent { Type = "token", Text = answer };
            yield return new QueryEvent
            {
                Type = "done",
                Done = new QueryDone
                {
                    Answer = answer, Citations = [], Mode = mode, Model = "", IndexVersion = IndexVersion,
                    PromptVersion = config.Llm.PromptVersion,
                    Usage = new UsageInfo { PromptTokens = 0, CompletionTokens = TextUtil.EstimateTokens(answer) },
                    LatencyMs = new Dictionary<string, long>(timings)
                    {
                        ["prefill"] = 0, ["generate"] = 0, ["total"] = started.ElapsedMilliseconds
                    }
                }
            };
            yield break;
        }
        var messages = PromptBuilder.Build(question, sources, config.Search.MaxContextTokens);
        var promptTokens = TextUtil.EstimateTokens(string.Join('\n', messages.Select(m => m.Content)));
        var parts = new StringBuilder();
        var generator = ResolveLlm(generation);
        EnterQuery();
        try
        {
            foreach (var token in generator.Stream(messages, options))
            {
                parts.Append(token);
                yield return new QueryEvent { Type = "token", Text = token };
            }
        }
        finally { ExitQuery(); }
        var answerText = parts.ToString().Trim();
        var citations = Citations.ForAnswer(answerText, sources);
        var latency = new Dictionary<string, long>(timings)
        {
            ["prefill"] = timings.GetValueOrDefault("total"),
            ["generate"] = Math.Max(0, started.ElapsedMilliseconds - timings.GetValueOrDefault("total")),
            ["total"] = started.ElapsedMilliseconds
        };
        var done = new QueryDone
        {
            Answer = answerText, Citations = citations, Mode = mode,
            Provider = generator switch { FakeLlm => "fake", OllamaLlm => "ollama", OpenAiLlm => "openai", _ => "custom" },
            Model = generator is FakeLlm ? "fake-v1" : options.Model,
            IndexVersion = IndexVersion, PromptVersion = config.Llm.PromptVersion,
            Usage = new UsageInfo
            {
                PromptTokens = promptTokens, CompletionTokens = TextUtil.EstimateTokens(answerText)
            },
            LatencyMs = latency
        };
        logger.Write("query", new
        {
            @event = "answer", owner = scope.Owner, jti = scope.Jti, mode, provider = done.Provider, model = done.Model,
            index_version = IndexVersion,
            citations = citations.Select(c => new { n = c.N, chunk_id = c.ChunkId, doc = DocAddress(c) }).ToArray(),
            latency_ms = latency, usage = done.Usage
        });
        yield return new QueryEvent { Type = "done", Done = done };
    }

    /// <summary>Выполняет генерацию по явно переданным приложением фрагментам без поиска по индексу.</summary>
    /// <param name="scope">Проверенная область доступа; адреса источников должны входить в неё.</param>
    /// <param name="question">Вопрос пользователя.</param>
    /// <param name="mode">Режим генерации fast, quality или russian.</param>
    /// <param name="sources">Упорядоченные источники с текстами.</param>
    /// <param name="generation">Явный поставщик, модель и ключ или null для локального режима.</param>
    /// <returns>Ответ, сообщения промпта, поставщик, модель, цитаты и расход токенов.</returns>
    public GenerateResult Generate(Scope scope, string question, string mode, IReadOnlyList<SourceMeta> sources,
        RagGenerationOptions? generation = null)
    {
        var started = Stopwatch.StartNew();
        if (string.IsNullOrWhiteSpace(question)) throw new RagException("validation_error", "Пустой вопрос", 422);
        if (question.Length > 8192) throw new RagException("validation_error", "Вопрос длиннее 8192 символов", 422);
        if (sources == null || sources.Count == 0)
            throw new RagException("validation_error", "Не переданы источники для генерации", 422);
        if (sources.Count > 50) throw new RagException("validation_error", "Слишком много источников", 422);
        var ordered = new List<SourceMeta>(sources.Count);
        foreach (var source in sources)
        {
            var address = string.IsNullOrWhiteSpace(source.Doc.Address)
                ? $"{source.Doc.Id}/{source.Doc.Version}" : source.Doc.Address;
            if (!scope.Allows(address))
                throw new RagException("forbidden", "Scope-токен не разрешает источник", 403);
            if (string.IsNullOrWhiteSpace(source.Doc.Id) || string.IsNullOrWhiteSpace(source.Text))
                throw new RagException("validation_error", "Источник без идентификатора или текста", 422);
            ordered.Add(source);
        }
        var options = OptionsForMode(mode, generation);
        var messages = PromptBuilder.Build(question, ordered, config.Search.MaxContextTokens);
        var promptTokens = TextUtil.EstimateTokens(string.Join('\n', messages.Select(m => m.Content)));
        var parts = new StringBuilder();
        UsageInfo? reportedUsage = null;
        var generator = ResolveLlm(generation);
        EnterQuery();
        try
        {
            if (generator is IUsageReportingLlm reporting)
            {
                foreach (var token in reporting.StreamWithUsage(messages, options, usage => reportedUsage = usage))
                    parts.Append(token);
            }
            else
            {
                foreach (var token in generator.Stream(messages, options)) parts.Append(token);
            }
        }
        finally { ExitQuery(); }
        var answerText = parts.ToString().Trim();
        var citations = Citations.ForAnswer(answerText, ordered);
        var usage = reportedUsage is { PromptTokens: > 0 } reported
            ? reported
            : new UsageInfo
            {
                PromptTokens = promptTokens, CompletionTokens = TextUtil.EstimateTokens(answerText)
            };
        var result = new GenerateResult
        {
            Answer = answerText, Citations = citations, Messages = [.. messages], Mode = mode,
            Provider = generator switch { FakeLlm => "fake", OllamaLlm => "ollama", OpenAiLlm => "openai", _ => "custom" },
            Model = generator is FakeLlm ? "fake-v1" : options.Model,
            PromptVersion = config.Llm.PromptVersion, Usage = usage,
            LatencyMs = new Dictionary<string, long> { ["total"] = started.ElapsedMilliseconds }
        };
        logger.Write("query", new
        {
            @event = "generate", owner = scope.Owner, jti = scope.Jti, mode, provider = result.Provider, model = result.Model,
            prompt_version = result.PromptVersion,
            citations = citations.Select(c => new { n = c.N, doc = DocAddress(c) }).ToArray(),
            latency_ms = result.LatencyMs, usage = result.Usage
        });
        return result;
    }

    /// <summary>Выполняет запрос и возвращает итог или бросает ошибку.</summary>
    public QueryDone Query(Scope scope, string question, string mode = "fast", int topK = 6, SearchFilters? filters = null,
        RagGenerationOptions? generation = null)
    {
        QueryDone? done = null;
        foreach (var item in StreamQuery(scope, question, mode, topK, filters, generation))
        {
            if (item.Type == "error")
                throw item.Code switch
                {
                    "validation_error" => new RagException(item.Code!, item.Message!, 422),
                    "conflict" => new RagException(item.Code!, item.Message!, 409),
                    "gateway_timeout" => new RagException(item.Code!, item.Message!, 504),
                    _ => new RagException(item.Code ?? "service_unavailable", item.Message ?? "Ошибка RAG", 503)
                };
            if (item.Type == "done") done = item.Done;
        }
        return done ?? throw new RagException("service_unavailable", "Генерация не завершена", 503);
    }

    private static string DocAddress(Citation citation) => Citations.DocAddress(citation);

    private static string UuidV5(Guid namespaceId, string name)
    {
        var ns = namespaceId.ToByteArray(bigEndian: true);
        var input = Encoding.UTF8.GetBytes(name);
        var data = new byte[ns.Length + input.Length];
        ns.CopyTo(data, 0);
        input.CopyTo(data, ns.Length);
        var hash = SHA1.HashData(data);
        var bytes = hash[..16];
        bytes[6] = (byte)((bytes[6] & 0x0f) | 0x50);
        bytes[8] = (byte)((bytes[8] & 0x3f) | 0x80);
        // ToByteArray(bigEndian: true) использует сетевой порядок, обратное преобразование даёт корректный Guid.
        var guid = new Guid(bytes, bigEndian: true);
        return guid.ToString("D");
    }
}
