namespace GeoContext;

/// <summary>Ошибка HTTP-клиента RAG с кодом и статусом.</summary>
public sealed class RagClientException(string message, int status = 503) : Exception(message)
{
    /// <summary>HTTP-статус или 503 при недоступности.</summary>
    public int Status { get; } = status;
}

/// <summary>Настройки интеграции с сервисом RAG.</summary>
public sealed class RagSettings
{
    /// <summary>Включена ли интеграция; при false приложение работает без RAG.</summary>
    public bool Enabled { get; init; }
    /// <summary>Базовый адрес внутреннего сервиса RAG.</summary>
    public string BaseUrl { get; init; } = "http://rag:8000";
    /// <summary>Файл секрета HMAC для scope-токена.</summary>
    public string SecretFile { get; init; } = "";
    /// <summary>Срок жизни scope-токена в секундах.</summary>
    public int TokenTtlSeconds { get; init; } = 60;
    /// <summary>Максимальный размер загружаемого файла в байтах.</summary>
    public long MaxUploadBytes { get; init; } = 25 * 1024 * 1024;
    /// <summary>Таймаут HTTP-запроса к RAG в секундах.</summary>
    public int RequestTimeoutSeconds { get; init; } = 150;
}

/// <summary>Явный выбор поставщика и модели генерации для запроса RAG.</summary>
/// <param name="Provider">Идентификатор поставщика: local или openai.</param>
/// <param name="Model">Модель или null для режима по умолчанию.</param>
/// <param name="ApiKey">API-ключ внешнего провайдера; не журналируется.</param>
public sealed record RagGenerationOptions(string Provider, string Model, string? ApiKey);

/// <summary>Состояние локальной модели обработки документов или поиска.</summary>
/// <param name="Model">Имя модели или null, если сервер его не сообщил.</param>
/// <param name="Ready">Готова ли модель к работе.</param>
/// <param name="Dimensions">Размерность эмбеддингов; для реранкера null.</param>
/// <param name="Source">Источник модели: local или bundled.</param>
public sealed record RagModelHealth(string? Model, bool Ready, int? Dimensions, string? Source);

/// <summary>Состояние сервиса RAG для кабинета и API узла.</summary>
/// <param name="Embedding">Доступна ли модель эмбеддингов.</param>
/// <param name="Reranker">Доступен ли реранкер.</param>
/// <param name="Qdrant">Доступно ли векторное хранилище.</param>
/// <param name="EmbeddingModel">Сведения о модели эмбеддингов.</param>
/// <param name="RerankerModel">Сведения о реранкере.</param>
/// <param name="Generation">Доступна ли модель генерации по явным источникам.</param>
/// <param name="Mode">Режим сервиса: full или minimal.</param>
public sealed record RagHealthResult(bool Embedding, bool Reranker, bool Qdrant,
    RagModelHealth EmbeddingModel, RagModelHealth RerankerModel,
    bool Generation = false, string? Mode = null);

/// <summary>Область доступа, для которой подписывается scope-токен.</summary>
/// <param name="OwnerDid">DID владельца из сессии.</param>
/// <param name="AllowedDocs">Допустимые адреса версий документов.</param>
/// <param name="RequestId">Идентификатор запроса для jti.</param>
public sealed record RagScopeRequest(string OwnerDid, string[] AllowedDocs, string RequestId);

/// <summary>Метаданные документа для индексации.</summary>
/// <param name="Address">Адрес версии.</param>
/// <param name="DocId">Идентификатор документа.</param>
/// <param name="Version">Версия.</param>
/// <param name="Source">Имя файла.</param>
/// <param name="Title">Заголовок.</param>
/// <param name="Mime">MIME-тип.</param>
/// <param name="Lang">Язык.</param>
/// <param name="Sha256">SHA-256 содержимого.</param>
public sealed record RagDocumentMeta(string Address, string DocId, int Version, string Source, string Title,
    string Mime, string Lang, string Sha256);

/// <summary>Ответ на постановку индексации.</summary>
/// <param name="JobId">Идентификатор задания.</param>
/// <param name="State">Состояние.</param>
public sealed record RagIngestResult(string JobId, string State);

/// <summary>Состояние задания индексации.</summary>
/// <param name="Id">Идентификатор.</param>
/// <param name="State">queued, running, done или error.</param>
/// <param name="ChunksDone">Готово чанков.</param>
/// <param name="ChunksTotal">Всего чанков.</param>
/// <param name="Error">Ошибка.</param>
public sealed record RagJobState(string Id, string State, int ChunksDone, int ChunksTotal, string? Error);

/// <summary>Ссылка на версию документа в результате RAG.</summary>
/// <param name="Id">Идентификатор документа.</param>
/// <param name="Version">Версия.</param>
public sealed record RagDocRef(string Id, int Version);

/// <summary>Найденный фрагмент.</summary>
/// <param name="ChunkId">Идентификатор чанка.</param>
/// <param name="Doc">Документ.</param>
/// <param name="Source">Источник.</param>
/// <param name="Title">Заголовок.</param>
/// <param name="Section">Раздел.</param>
/// <param name="Page">Страница.</param>
/// <param name="ContentHash">Хеш.</param>
/// <param name="DenseScore">Dense-оценка.</param>
/// <param name="RerankScore">Логит реранкера.</param>
/// <param name="Text">Текст.</param>
public sealed record RagHit(string ChunkId, RagDocRef Doc, string Source, string Title, string Section, int? Page,
    string ContentHash, double? DenseScore, double? RerankScore, string Text);

/// <summary>Ответ смыслового поиска.</summary>
/// <param name="Hits">Фрагменты.</param>
/// <param name="IndexVersion">Версия индекса.</param>
/// <param name="RerankerUsed">Использован ли реранкер.</param>
/// <param name="Warning">Предупреждение.</param>
public sealed record RagSearchResult(IReadOnlyList<RagHit> Hits, string IndexVersion, bool RerankerUsed, string? Warning);

/// <summary>Метаданные источника в потоке RAG.</summary>
/// <param name="ChunkId">Идентификатор чанка.</param>
/// <param name="Doc">Документ.</param>
/// <param name="Source">Источник.</param>
/// <param name="Title">Заголовок.</param>
/// <param name="Section">Раздел.</param>
/// <param name="Page">Страница.</param>
/// <param name="RerankScore">Оценка реранкера.</param>
public sealed record RagSource(string ChunkId, RagDocRef Doc, string Source, string Title, string Section, int? Page,
    double? RerankScore)
{
    /// <summary>Текст из внутреннего потока. Клиенту доступны только подтверждённые цитаты.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string? Text { get; init; }
}

/// <summary>Цитата из ответа RAG.</summary>
/// <param name="N">Номер ссылки.</param>
/// <param name="ChunkId">Идентификатор чанка.</param>
/// <param name="Doc">Документ.</param>
/// <param name="Source">Источник.</param>
/// <param name="Title">Заголовок.</param>
/// <param name="Section">Раздел.</param>
/// <param name="Page">Страница.</param>
/// <param name="RerankScore">Оценка реранкера.</param>
public sealed record RagCitation(int N, string ChunkId, RagDocRef Doc, string Source, string Title, string Section,
    int? Page, double? RerankScore);

/// <summary>Итог ответа RAG.</summary>
/// <param name="Answer">Текст ответа.</param>
/// <param name="Citations">Цитаты.</param>
/// <param name="Mode">Режим.</param>
/// <param name="Model">Модель.</param>
/// <param name="IndexVersion">Версия индекса.</param>
/// <param name="PromptVersion">Версия промпта.</param>
/// <param name="Provider">Поставщик генерации.</param>
public sealed record RagAnswer(string Answer, IReadOnlyList<RagCitation> Citations, string Mode, string Model,
    string IndexVersion, string PromptVersion, string Provider = "unknown");

/// <summary>Сообщение, отправленное модели.</summary>
/// <param name="Role">Роль: system или user.</param>
/// <param name="Content">Текст сообщения.</param>
public sealed record RagPromptMessage(string Role, string Content);

/// <summary>Расход токенов генерации.</summary>
/// <param name="PromptTokens">Токены запроса.</param>
/// <param name="CompletionTokens">Токены ответа.</param>
/// <param name="TotalTokens">Всего токенов.</param>
public sealed record RagUsage(int PromptTokens, int CompletionTokens, int TotalTokens);

/// <summary>Источник, явно переданный RAG-сервису для генерации.</summary>
/// <param name="Address">Адрес версии в scope-токене.</param>
/// <param name="Doc">Документ и версия.</param>
/// <param name="Source">Имя источника.</param>
/// <param name="Title">Заголовок.</param>
/// <param name="Section">Раздел.</param>
/// <param name="Page">Страница.</param>
/// <param name="Text">Текст фрагмента.</param>
public sealed record RagGenerateSource(string Address, RagDocRef Doc, string Source, string Title, string Section,
    int? Page, string Text);

/// <summary>Запрос генерации по явно переданным источникам.</summary>
/// <param name="Question">Вопрос.</param>
/// <param name="Mode">Режим генерации.</param>
/// <param name="Sources">Упорядоченные источники.</param>
/// <param name="Generation">Параметры поставщика и модели.</param>
public sealed record RagGenerateRequest(string Question, string Mode, IReadOnlyList<RagGenerateSource> Sources,
    RagGenerationOptions Generation);

/// <summary>Итог генерации по явно переданным источникам.</summary>
/// <param name="Answer">Ответ модели.</param>
/// <param name="Citations">Цитаты, упомянутые в ответе.</param>
/// <param name="Messages">Отправленные модели сообщения.</param>
/// <param name="Provider">Поставщик генерации.</param>
/// <param name="Model">Модель.</param>
/// <param name="Mode">Режим генерации.</param>
/// <param name="PromptVersion">Версия промпта.</param>
/// <param name="Usage">Расход токенов.</param>
/// <param name="LatencyMs">Тайминги в миллисекундах.</param>
public sealed record RagGenerateResult(string Answer, IReadOnlyList<RagCitation> Citations,
    IReadOnlyList<RagPromptMessage> Messages, string Provider, string Model, string Mode, string PromptVersion,
    RagUsage Usage, IReadOnlyDictionary<string, long> LatencyMs);

/// <summary>Событие потока RAG.</summary>
/// <param name="Type">sources, token, done или error.</param>
/// <param name="Sources">Источники.</param>
/// <param name="Text">Токен.</param>
/// <param name="Answer">Итог.</param>
/// <param name="Code">Код ошибки.</param>
/// <param name="Message">Сообщение ошибки.</param>
public sealed record RagEvent(string Type, IReadOnlyList<RagSource>? Sources = null, string? Text = null,
    RagAnswer? Answer = null, string? Code = null, string? Message = null);

/// <summary>Клиент внутреннего сервиса RAG.</summary>
public interface IRagClient
{
    /// <summary>Читает состояние сервиса RAG и его моделей.</summary>
    /// <param name="ct">Токен отмены.</param>
    /// <returns>Состояние RAG либо null, если сервис недоступен.</returns>
    Task<RagHealthResult?> HealthAsync(CancellationToken ct = default) =>
        Task.FromResult<RagHealthResult?>(null);

    /// <summary>Ставит версию документа в очередь индексации.</summary>
    Task<RagIngestResult> IngestAsync(RagScopeRequest scope, RagDocumentMeta doc, string relativePath, CancellationToken ct = default);
    /// <summary>Читает состояние задания.</summary>
    Task<RagJobState?> GetJobAsync(RagScopeRequest scope, string jobId, CancellationToken ct = default);
    /// <summary>Удаляет версию документа из активного индекса.</summary>
    Task<int> DeleteDocumentAsync(RagScopeRequest scope, string docId, int version, CancellationToken ct = default);
    /// <summary>Выполняет гибридный поиск без генерации.</summary>
    Task<RagSearchResult> SearchAsync(RagScopeRequest scope, string query, int topK, bool rerank, CancellationToken ct = default);
    /// <summary>Выполняет запрос с цитатами и потоком событий.</summary>
    IAsyncEnumerable<RagEvent> QueryAsync(RagScopeRequest scope, string question, string mode, int topK, CancellationToken ct = default);

    /// <summary>Выполняет запрос с явным поставщиком, моделью и ключом генерации.</summary>
    /// <param name="scope">Scope-токен и допустимые версии.</param>
    /// <param name="question">Вопрос.</param>
    /// <param name="mode">Режим генерации.</param>
    /// <param name="topK">Число фрагментов.</param>
    /// <param name="generation">Параметры генерации или null для локального режима.</param>
    /// <param name="ct">Токен отмены.</param>
    IAsyncEnumerable<RagEvent> QueryAsync(RagScopeRequest scope, string question, string mode, int topK,
        RagGenerationOptions? generation, CancellationToken ct = default) =>
        QueryAsync(scope, question, mode, topK, ct);

    /// <summary>Выполняет генерацию по явно переданным источникам без поиска по индексу.</summary>
    /// <param name="scope">Scope-токен и допустимые адреса источников.</param>
    /// <param name="request">Вопрос, источники и параметры генерации.</param>
    /// <param name="ct">Токен отмены.</param>
    /// <returns>Ответ модели и сведения о вызове.</returns>
    Task<RagGenerateResult> GenerateAsync(RagScopeRequest scope, RagGenerateRequest request,
        CancellationToken ct = default) =>
        Task.FromException<RagGenerateResult>(new NotSupportedException(
            "Клиент RAG не поддерживает генерацию по явным источникам."));
}

/// <summary>Хранилище оригиналов документов в томе данных приложения.</summary>
public interface IDocumentStorage
{
    /// <summary>Атомарно сохраняет оригинал по SHA-256 и возвращает относительный путь.</summary>
    string Save(byte[] content, string sha256);
    /// <summary>Проверяет наличие оригинала.</summary>
    bool Exists(string relativePath);
    /// <summary>Читает оригинал по относительному пути.</summary>
    byte[]? Read(string relativePath);
}

/// <summary>Состояние индексации версии документа.</summary>
/// <param name="Key">Адрес версии.</param>
/// <param name="State">pending, queued, ingesting, indexed, stale, error или excluded.</param>
/// <param name="JobId">Идентификатор задания RAG.</param>
/// <param name="IndexVersion">Версия индекса.</param>
/// <param name="Error">Ошибка.</param>
/// <param name="Updated">Время обновления.</param>
public sealed record DocumentIndexState(Address Key, string State, string? JobId, string? IndexVersion,
    string? Error, DateTimeOffset Updated);

/// <summary>Хранилище состояний индексации в geo.db.</summary>
public interface IDocumentIndexStore
{
    /// <summary>Читает состояние версии.</summary>
    DocumentIndexState? Get(string owner, Address key);
    /// <summary>Сохраняет или обновляет состояние владельца.</summary>
    void Save(string owner, DocumentIndexState state);
}
