using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace GeoContext;

/// <summary>Ошибка сценария документов и RAG с HTTP-статусом.</summary>
public sealed class KnowledgeException(string message, int status = 422) : Exception(message)
{
    /// <summary>HTTP-статус ответа.</summary>
    public int Status { get; } = status;
}

/// <summary>Документ с состоянием индексации для API и интерфейса.</summary>
/// <param name="Revision">Версия документа.</param>
/// <param name="State">Состояние индексации.</param>
public sealed record DocumentView(Revision Revision, DocumentIndexState? State);

/// <summary>Запрос смыслового поиска.</summary>
/// <param name="Query">Вопрос.</param>
/// <param name="Context">Контекст, задающий область поиска.</param>
/// <param name="Documents">Явный список версий документов.</param>
/// <param name="TopK">Число фрагментов.</param>
/// <param name="Rerank">Использовать ли реранкер.</param>
public sealed record RagSearchProposal(string Query, Address? Context = null, Address[]? Documents = null,
    int TopK = 5, bool Rerank = true);

/// <summary>Запрос RAG-запуска исследования.</summary>
/// <param name="Problem">Версия задачи.</param>
/// <param name="Context">Версия контекста.</param>
/// <param name="Mode">fast, quality или russian.</param>
/// <param name="TopK">Число фрагментов.</param>
public sealed record RagRunProposal(Address Problem, Address Context, string Mode = "fast", int TopK = 6);

/// <summary>Запрос по одной версии документа владельца.</summary>
/// <param name="Document">Точный адрес документа.</param>
/// <param name="Question">Вопрос владельца.</param>
/// <param name="Mode">Режим генерации.</param>
/// <param name="TopK">Число фрагментов.</param>
public sealed record DocumentRunProposal(Address Document, string Question, string Mode = "fast", int TopK = 6);

/// <summary>Сохранённый отчёт RAG, доступный без подключения к модели.</summary>
/// <param name="Run">Адрес запуска.</param>
/// <param name="Question">Исходный вопрос.</param>
/// <param name="Inputs">Версии входных объектов.</param>
/// <param name="Parameters">Параметры выполнения и сведения о поставщике.</param>
/// <param name="Result">Адрес результата.</param>
/// <param name="Answer">Текст ответа.</param>
/// <param name="Citations">Проверенные ссылки.</param>
/// <param name="Failure">Причина сбоя.</param>
public sealed record RagReport(Address Run, string Question, ImmutableArray<Address> Inputs, JsonElement Parameters,
    Address? Result, string? Answer, ImmutableArray<Citation> Citations, string? Failure);

/// <summary>Событие для браузера в потоке RAG-запуска.</summary>
/// <param name="Type">sources, token, done или error.</param>
/// <param name="Sources">Источники.</param>
/// <param name="Text">Токен.</param>
/// <param name="Run">Адрес запуска.</param>
/// <param name="Result">Адрес результата.</param>
/// <param name="Citations">Цитаты.</param>
/// <param name="Code">Код ошибки.</param>
/// <param name="Message">Сообщение ошибки.</param>
public sealed record KnowledgeEvent(string Type, IReadOnlyList<RagSource>? Sources = null, string? Text = null,
    Address? Run = null, Address? Result = null, IReadOnlyList<Citation>? Citations = null, string? Code = null,
    string? Message = null);

/// <summary>Результат выполнения RAG-запуска.</summary>
/// <param name="Run">Адрес запуска.</param>
/// <param name="Result">Адрес результата, если запуск успешен.</param>
/// <param name="Failure">Причина сбоя.</param>
public sealed record RagRunOutcome(Address Run, Address? Result, string? Failure);

/// <summary>Сценарии документов, смыслового поиска и RAG-запусков.</summary>
public sealed class KnowledgeService(IResearchStore store, IDocumentStorage storage, IDocumentIndexStore indexStates,
    IRagClient rag, RagSettings settings, AccountService? account = null)
{
    private static readonly string[] AllowedExtensions = [".pdf", ".docx", ".html", ".htm", ".txt", ".md", ".markdown"];
    /// <summary>Версия метода RAG-запуска.</summary>
    public const string RagMethodVersion = "1";

    /// <summary>Адрес версии документа в формате RAG.</summary>
    public static string DocAddress(Address key) => $"doc:{key.Id}/{key.Version}";

    /// <summary>Идентификатор документа в формате RAG.</summary>
    public static string RagDocId(Address key) => $"doc:{key.Id}";

    private Notebook Notebook(Ticket session) => new(session.Subject, store.Read(session.Subject));

    /// <summary>Список последних версий документов владельца с состоянием индексации.</summary>
    public DocumentView[] ListDocuments(Ticket session)
    {
        var rows = store.Read(session.Subject).Where(r => r.Kind == Kind.Document)
            .GroupBy(r => r.Key.Id).Select(g => g.OrderByDescending(r => r.Key.Version.LegacyNumber).First())
            .OrderByDescending(r => r.Created).ToArray();
        return rows.Select(r => new DocumentView(r, indexStates.Get(session.Subject, r.Key))).ToArray();
    }

    /// <summary>Метаданные версии документа; состояние опрашивается у RAG, если задание активно.</summary>
    public DocumentView? GetDocument(Ticket session, Address key)
    {
        var revision = Notebook(session).Find(key);
        if (revision == null || revision.Kind != Kind.Document) return null;
        var state = indexStates.Get(session.Subject, key);
        if (settings.Enabled && state != null && state.State is "queued" or "ingesting" && state.JobId != null)
        {
            try
            {
                var scope = Scope(session, [DocAddress(key)]);
                var job = rag.GetJobAsync(scope, state.JobId).GetAwaiter().GetResult();
                if (job != null)
                {
                    var mapped = job.State switch
                    {
                        "queued" => "queued", "running" => "ingesting", "done" => "indexed", "error" => "error",
                        _ => state.State
                    };
                    var next = state with
                    {
                        State = mapped,
                        Error = mapped == "error" ? job.Error ?? "Ошибка индексации" : null,
                        IndexVersion = mapped == "indexed" ? "v1" : state.IndexVersion,
                        Updated = DateTimeOffset.UtcNow
                    };
                    if (mapped != state.State || next.Error != state.Error)
                    {
                        indexStates.Save(session.Subject, next);
                        state = next;
                    }
                }
            }
            catch (Exception)
            {
                // Недоступность RAG не должна ломать чтение метаданных: состояние остаётся прежним.
            }
        }
        return new DocumentView(revision, state);
    }

    /// <summary>Загружает файл, сохраняет оригинал по SHA-256 и создаёт версию документа.</summary>
    public DocumentView Upload(Ticket session, string fileName, string? mime, byte[] content, Address? previous = null)
    {
        var name = Path.GetFileName(fileName ?? "").Trim();
        if (name.Length == 0) throw new KnowledgeException("Не указано имя файла");
        var extension = Path.GetExtension(name).ToLowerInvariant();
        if (!AllowedExtensions.Contains(extension)) throw new KnowledgeException("Недопустимый тип файла");
        if (content.Length == 0) throw new KnowledgeException("Файл пуст");
        if (content.Length > settings.MaxUploadBytes) throw new KnowledgeException("Файл превышает допустимый размер", 413);
        var sha = Convert.ToHexStringLower(SHA256.HashData(content));
        var notebook = Notebook(session);
        var existing = notebook.FindExisting(sha);
        if (existing != null) return new DocumentView(existing, indexStates.Get(session.Subject, existing.Key));
        var resolvedMime = string.IsNullOrWhiteSpace(mime) || mime == "application/octet-stream"
            ? MimeFor(extension) : mime.Split(';')[0].Trim();
        var title = name;
        var proposal = new Proposal(Kind.Document, title, Previous: previous, Sha256: sha, Mime: resolvedMime,
            Size: content.Length, Pages: null, Lang: DetectLang(content), Origin: $"upload:{session.Subject}");
        var rows = store.Append(session.Subject, book => book.Prepare(proposal));
        var revision = rows[^1];
        var relativePath = storage.Save(content, sha);
        var initial = new DocumentIndexState(revision.Key, settings.Enabled ? "queued" : "pending", null, null, null,
            DateTimeOffset.UtcNow);
        indexStates.Save(session.Subject, initial);
        if (settings.Enabled)
        {
            try
            {
                var meta = new RagDocumentMeta(DocAddress(revision.Key), RagDocId(revision.Key), revision.Key.Version.LegacyNumber,
                    name, Path.GetFileNameWithoutExtension(name), resolvedMime, DetectLang(content) ?? "ru", sha);
                var result = rag.IngestAsync(Scope(session, [DocAddress(revision.Key)]), meta, relativePath,
                    CancellationToken.None).GetAwaiter().GetResult();
                initial = initial with { State = "queued", JobId = result.JobId, Updated = DateTimeOffset.UtcNow };
                indexStates.Save(session.Subject, initial);
            }
            catch (Exception e) when (e is RagClientException or HttpRequestException or TaskCanceledException)
            {
                initial = initial with
                {
                    State = "error", Error = e is RagClientException re ? re.Message : "Сервис RAG недоступен",
                    Updated = DateTimeOffset.UtcNow
                };
                indexStates.Save(session.Subject, initial);
            }
        }
        return new DocumentView(revision, initial);
    }

    /// <summary>Повторно ставит версию документа в очередь индексации.</summary>
    public DocumentView Reindex(Ticket session, Address key)
    {
        var revision = Notebook(session).Find(key);
        if (revision == null || revision.Kind != Kind.Document) throw new KnowledgeException("Документ не найден", 404);
        if (!settings.Enabled) throw new KnowledgeException("Смысловой поиск отключён в настройках", 503);
        if (revision.Document == null) throw new KnowledgeException("У версии нет метаданных документа");
        var state = new DocumentIndexState(key, "queued", null, null, null, DateTimeOffset.UtcNow);
        try
        {
            var relative = revision.Document.Sha256;
            if (!storage.Exists(relative)) throw new KnowledgeException("Оригинал документа отсутствует в томе", 422);
            var meta = new RagDocumentMeta(DocAddress(key), RagDocId(key), key.Version.LegacyNumber, revision.Text,
                Path.GetFileNameWithoutExtension(revision.Text), revision.Document.Mime,
                revision.Document.Lang ?? "ru", revision.Document.Sha256);
            var result = rag.IngestAsync(Scope(session, [DocAddress(key)]), meta, relative).GetAwaiter().GetResult();
            state = state with { JobId = result.JobId };
        }
        catch (RagClientException e)
        {
            state = state with { State = "error", Error = e.Message };
            indexStates.Save(session.Subject, state);
            throw new KnowledgeException(e.Message, e.Status);
        }
        indexStates.Save(session.Subject, state);
        return new DocumentView(revision, state);
    }

    /// <summary>Исключает версию документа из активного поиска, сохраняя историю.</summary>
    public DocumentView Exclude(Ticket session, Address key)
    {
        var revision = Notebook(session).Find(key);
        if (revision == null || revision.Kind != Kind.Document) throw new KnowledgeException("Документ не найден", 404);
        if (settings.Enabled)
        {
            try
            {
                rag.DeleteDocumentAsync(Scope(session, [DocAddress(key)]), RagDocId(key), key.Version.LegacyNumber)
                    .GetAwaiter().GetResult();
            }
            catch (RagClientException e)
            {
                throw new KnowledgeException(e.Message, e.Status);
            }
        }
        var state = new DocumentIndexState(key, "excluded", null, null, null, DateTimeOffset.UtcNow);
        indexStates.Save(session.Subject, state);
        return new DocumentView(revision, state);
    }

    /// <summary>Читает оригинал версии документа владельца.</summary>
    public byte[]? ReadOriginal(Ticket session, Address key)
    {
        var revision = Notebook(session).Find(key);
        if (revision == null || revision.Kind != Kind.Document || revision.Document == null) return null;
        return storage.Read(revision.Document.Sha256);
    }

    /// <summary>Собирает точные версии документов из контекста с учётом вложенных контекстов.</summary>
    public Address[] ContextDocuments(Notebook book, Address contextKey)
    {
        var root = book.Find(contextKey) ?? throw new KnowledgeException("Контекст недоступен");
        if (root.Kind != Kind.Context) throw new KnowledgeException("Версия не является контекстом");
        var pending = new Stack<Address>();
        var seen = new HashSet<Address>();
        var docs = new List<Address>();
        foreach (var link in root.Links) pending.Push(link);
        while (pending.TryPop(out var key))
        {
            if (!seen.Add(key)) continue;
            var item = book.Find(key) ?? throw new KnowledgeException("Контекст ссылается на недоступную версию");
            if (item.Kind == Kind.Context)
                foreach (var child in item.Links) pending.Push(child);
            else if (item.Kind == Kind.Document) docs.Add(key);
        }
        return docs.OrderBy(d => d.Id).ThenBy(d => d.Version.LegacyNumber).ToArray();
    }

    private Address[] AllowedDocuments(Notebook book, RagSearchProposal proposal)
    {
        var docs = new List<Address>();
        if (proposal.Context is Address context) docs.AddRange(ContextDocuments(book, context));
        if (proposal.Documents is { Length: > 0 })
        {
            foreach (var key in proposal.Documents)
            {
                var item = book.Find(key);
                if (item == null || item.Kind != Kind.Document)
                    throw new KnowledgeException("Документ вне области владельца или не является документом");
                docs.Add(key);
            }
        }
        if (proposal.Context == null && proposal.Documents is not { Length: > 0 })
        {
            docs.AddRange(book.Items.Where(r => r.Kind == Kind.Document)
                .GroupBy(r => r.Key.Id).Select(g => g.OrderByDescending(r => r.Key.Version.LegacyNumber).First().Key));
        }
        return docs.Distinct().OrderBy(d => d.Id).ThenBy(d => d.Version.LegacyNumber).ToArray();
    }

    private RagScopeRequest Scope(Ticket session, string[] allowedDocs) =>
        new(session.Subject, allowedDocs, Guid.NewGuid().ToString("N"));

    /// <summary>Смысловой поиск по документам из контекста или явно указанным.</summary>
    public RagSearchResult Search(Ticket session, RagSearchProposal proposal)
    {
        if (!settings.Enabled) throw new KnowledgeException("Смысловой поиск отключён в настройках", 503);
        if (string.IsNullOrWhiteSpace(proposal.Query)) throw new KnowledgeException("Пустой поисковый запрос");
        var book = Notebook(session);
        var docs = AllowedDocuments(book, proposal);
        if (docs.Length == 0) return new RagSearchResult([], "v1", false, null);
        try
        {
            return rag.SearchAsync(Scope(session, docs.Select(DocAddress).ToArray()), proposal.Query,
                Math.Clamp(proposal.TopK, 1, 50), proposal.Rerank).GetAwaiter().GetResult();
        }
        catch (RagClientException e)
        {
            throw new KnowledgeException(e.Message, e.Status);
        }
    }

    /// <summary>Создаёт задачу и контекст в одной транзакции и запускает запрос по версии владельца.</summary>
    public async Task<RagReport> RunDocumentAsync(Ticket session, DocumentRunProposal request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Question) || request.Question.Length > 8192)
            throw new KnowledgeException("Укажите вопрос длиной до 8192 символов");
        if (request.Mode is not ("fast" or "quality" or "russian"))
            throw new KnowledgeException("Неизвестный режим генерации");
        if (GetDocument(session, request.Document) is not { } document)
            throw new KnowledgeException("Документ не найден", 404);
        if (!settings.Enabled) throw new KnowledgeException("Смысловой поиск отключён", 503);
        if (document.State?.State != "indexed")
            throw new KnowledgeException("Версия не проиндексирована", 409);
        var inputs = store.Append(session.Subject, book =>
        [
            book.Prepare(new Proposal(Kind.Problem, request.Question))[0],
            book.Prepare(new Proposal(Kind.Context, document.Revision.Text, [request.Document]))[0]
        ]);
        var proposal = new RagRunProposal(inputs[0].Key, inputs[1].Key, request.Mode, request.TopK);
        var outcome = await RunAsync(session, proposal, _ => Task.CompletedTask, ct);
        return GetReport(session, outcome.Run)!;
    }

    /// <summary>Читает запуск и связанный результат только из истории текущего владельца.</summary>
    public RagReport? GetReport(Ticket session, Address key)
    {
        var book = Notebook(session);
        if (book.Find(key) is not { Kind: Kind.Run, Execution: { Method: "rag" } execution } run) return null;
        var result = execution.Result is Address address ? book.Find(address) : null;
        if (execution.Result != null && result?.ProducedBy != key) return null;
        return new RagReport(key, run.Text, execution.Inputs, JsonSerializer.Deserialize<JsonElement>(execution.Parameters),
            execution.Result, result?.Text, result?.Citations ?? [], execution.Failure);
    }

    /// <summary>Выполняет RAG-запуск, проверяет цитаты и атомарно сохраняет результат или сбой.</summary>
    public async Task<RagRunOutcome> RunAsync(Ticket session, RagRunProposal proposal,
        Func<KnowledgeEvent, Task> emit, CancellationToken ct)
    {
        var book = Notebook(session);
        var problem = book.Find(proposal.Problem);
        var context = book.Find(proposal.Context);
        if (problem == null || problem.Kind != Kind.Problem) throw new KnowledgeException("Задача недоступна");
        if (context == null || context.Kind != Kind.Context) throw new KnowledgeException("Контекст недоступен");
        var question = new Question(proposal.Problem, proposal.Context);
        var mode = string.IsNullOrWhiteSpace(proposal.Mode) ? "fast" : proposal.Mode;
        var topK = Math.Clamp(proposal.TopK, 1, 50);
        if (!settings.Enabled)
        {
            var failure = SaveFailure(session, question, mode, topK, "Смысловой поиск отключён в настройках");
            await emit(new KnowledgeEvent("error", Run: failure, Code: "service_unavailable",
                Message: "Смысловой поиск отключён в настройках"));
            return new RagRunOutcome(failure, null, "Смысловой поиск отключён в настройках");
        }
        var docs = ContextDocuments(book, proposal.Context);
        if (docs.Length == 0)
        {
            var failure = SaveFailure(session, question, mode, topK, "В контексте нет документов");
            await emit(new KnowledgeEvent("error", Run: failure, Code: "validation_error",
                Message: "В контексте нет документов"));
            return new RagRunOutcome(failure, null, "В контексте нет документов");
        }
        var allowedAddresses = docs.Select(DocAddress).ToHashSet(StringComparer.Ordinal);
        IReadOnlyList<RagSource>? sources = null;
        RagAnswer? answer = null;
        // ResponseHeadersRead ограничивает ожидание заголовков. Общий срок охватывает и чтение NDJSON.
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(settings.RequestTimeoutSeconds, 1, 86400)));
        try
        {
            var generation = account?.GetGenerationOptions();
            await foreach (var item in rag.QueryAsync(Scope(session, [.. allowedAddresses]), problem.Text, mode, topK,
                               generation, deadline.Token)
                               .WithCancellation(deadline.Token))
            {
                if (item.Type == "sources")
                {
                    if (sources != null || item.Sources == null || item.Sources.Any(s =>
                        !allowedAddresses.Contains($"{s.Doc.Id}/{s.Doc.Version}")))
                        throw new RagClientException("Недопустимый набор источников");
                    sources = item.Sources;
                    await emit(new KnowledgeEvent("sources", Sources: sources));
                }
                else if (item.Type == "token")
                {
                    await emit(new KnowledgeEvent("token", Text: item.Text));
                }
                else if (item.Type == "done")
                {
                    answer = item.Answer;
                }
                else if (item.Type == "error")
                {
                    var message = item.Message ?? "Ошибка сервиса RAG";
                    var failure = SaveFailure(session, question, mode, topK, message);
                    await emit(new KnowledgeEvent("error", Run: failure, Code: item.Code ?? "service_unavailable", Message: message));
                    return new RagRunOutcome(failure, null, message);
                }
            }
            deadline.Token.ThrowIfCancellationRequested();
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            const string message = "Истекло время ожидания ответа RAG";
            var failure = SaveFailure(session, question, mode, topK, message);
            await emit(new KnowledgeEvent("error", Run: failure, Code: "gateway_timeout", Message: message));
            return new RagRunOutcome(failure, null, message);
        }
        catch (OperationCanceledException)
        {
            var failure = SaveFailure(session, question, mode, topK, "Соединение прервано");
            return new RagRunOutcome(failure, null, "Соединение прервано");
        }
        catch (RagClientException e)
        {
            var failure = SaveFailure(session, question, mode, topK, e.Message);
            await emit(new KnowledgeEvent("error", Run: failure, Code: "service_unavailable", Message: e.Message));
            return new RagRunOutcome(failure, null, e.Message);
        }
        catch (Exception e) when (e is IOException or HttpRequestException or JsonException or KeyNotFoundException
            or FormatException)
        {
            const string message = "Ошибка чтения потока RAG";
            var failure = SaveFailure(session, question, mode, topK, message);
            await emit(new KnowledgeEvent("error", Run: failure, Code: "service_unavailable", Message: message));
            return new RagRunOutcome(failure, null, message);
        }
        if (answer == null)
        {
            var failure = SaveFailure(session, question, mode, topK, "RAG-сервис не вернул итог");
            await emit(new KnowledgeEvent("error", Run: failure, Code: "service_unavailable",
                Message: "RAG-сервис не вернул итог"));
            return new RagRunOutcome(failure, null, "RAG-сервис не вернул итог");
        }
        var converted = answer.Citations.Select(c => new Citation(c.N, c.ChunkId, c.Doc.Id, c.Doc.Version,
            c.Source, c.Title, c.Section, c.Page, c.RerankScore)).ToArray();
        var (valid, error) = ValidateAnswer(answer.Answer, converted, allowedAddresses);
        for (var i = 0; valid && i < converted.Length; i++)
        {
            var citation = converted[i];
            if (sources == null || citation.N > sources.Count ||
                sources[citation.N - 1] is not { } source || source.Doc != answer.Citations[i].Doc ||
                source.ChunkId != citation.ChunkId || source.Page != citation.Page ||
                source.Section != citation.Section || source.Source != citation.Source ||
                source.Title != citation.Title || string.IsNullOrWhiteSpace(source.Text))
            {
                (valid, error) = (false, "Цитата не совпадает с фрагментом источника");
                break;
            }
            converted[i] = citation with { Quote = source.Text };
        }
        if (!valid)
        {
            var failure = SaveFailure(session, question, mode, topK, $"Проверка цитат не пройдена: {error}",
                answer.IndexVersion, answer.PromptVersion, answer.Model);
            await emit(new KnowledgeEvent("error", Run: failure, Code: "validation_error", Message: error));
            return new RagRunOutcome(failure, null, error);
        }
        var parameters = JsonSerializer.Serialize(new
        {
            mode, topK, provider = answer.Provider, model = answer.Model, indexVersion = answer.IndexVersion, promptVersion = answer.PromptVersion
        });
        var rows = store.Append(session.Subject, b => b.Prepare(new Proposal(Kind.Run, answer.Answer,
            Question: question, Method: "rag", MethodVersion: RagMethodVersion, Parameters: parameters,
            Citations: converted)));
        var run = rows[0].Key;
        var resultKey = rows[^1].Key;
        await emit(new KnowledgeEvent("done", Run: run, Result: resultKey, Citations: converted));
        return new RagRunOutcome(run, resultKey, null);
    }

    private Address SaveFailure(Ticket session, Question question, string mode, int topK, string failure,
        string? indexVersion = null, string? promptVersion = null, string? model = null)
    {
        var parameters = JsonSerializer.Serialize(new
        {
            mode, topK, model, indexVersion = indexVersion ?? "v1", promptVersion = promptVersion ?? "v1"
        });
        var rows = store.Append(session.Subject, b => b.Prepare(new Proposal(Kind.Run, null, Question: question,
            Method: "rag", MethodVersion: RagMethodVersion, Parameters: parameters, Failure: failure)));
        return rows[0].Key;
    }

    /// <summary>Проверка ответа до сохранения: каждый [n] имеет цитату, каждая цитата — из области поиска.</summary>
    public static (bool Valid, string Error) ValidateAnswer(string answer, IReadOnlyList<Citation> citations,
        IReadOnlyCollection<string> allowedDocs)
    {
        if (string.IsNullOrWhiteSpace(answer)) return (false, "Пустой ответ");
        var numbers = citations.Select(c => c.N).ToHashSet();
        if (numbers.Count != citations.Count || numbers.Any(n => n <= 0))
            return (false, "Некорректная нумерация цитат");
        var references = ReferencedNumbers(answer).ToArray();
        foreach (var (number, _) in references)
            if (!numbers.Contains(number)) return (false, $"Ссылка [{number}] не имеет цитаты");
        if (references.Length != numbers.Count) return (false, "Цитата без ссылки");
        if (numbers.Count == 0 && answer.Trim() is not
            ("В предоставленных документах ответа нет." or "В предоставленных документах ответа нет"))
            return (false, "Ответ без источников");
        foreach (var citation in citations)
        {
            if (!allowedDocs.Contains($"{citation.DocId}/{citation.DocVersion}"))
                return (false, "Цитата указывает на документ вне области поиска");
            if (string.IsNullOrEmpty(citation.ChunkId) || string.IsNullOrEmpty(citation.DocId))
                return (false, "Некорректная цитата");
        }
        return (true, "");
    }

    /// <summary>Номера ссылок [n] в порядке появления.</summary>
    public static IEnumerable<(int Number, int Index)> ReferencedNumbers(string answer)
    {
        var seen = new HashSet<int>();
        foreach (System.Text.RegularExpressions.Match match in
                 System.Text.RegularExpressions.Regex.Matches(answer ?? "", @"\[(\d+)\]"))
        {
            if (!int.TryParse(match.Groups[1].Value, out var number)) number = 0;
            if (seen.Add(number)) yield return (number, match.Index);
        }
    }

    private static string MimeFor(string extension) => extension switch
    {
        ".pdf" => "application/pdf",
        ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        ".html" or ".htm" => "text/html",
        ".md" or ".markdown" => "text/markdown",
        _ => "text/plain"
    };

    private static string? DetectLang(byte[] content)
    {
        var text = Encoding.UTF8.GetString(content.AsSpan(0, Math.Min(content.Length, 4096)));
        return text.Any(c => c is >= 'А' and <= 'я' or 'Ё' or 'ё') ? "ru" : "en";
    }
}
