using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GeoContext;

/// <summary>Ошибка сервисной основы с HTTP-статусом и устойчивым кодом.</summary>
/// <param name="code">Устойчивый машинный код ошибки.</param>
/// <param name="status">HTTP-статус.</param>
/// <param name="message">Безопасное описание для клиента.</param>
/// <param name="fieldErrors">Ошибки полей: идентификатор поля к коду ошибки.</param>
public sealed class FoundationException(string code, int status, string message,
    IReadOnlyDictionary<string, string>? fieldErrors = null) : Exception(message)
{
    /// <summary>Устойчивый машинный код.</summary>
    public string Code { get; } = code;
    /// <summary>HTTP-статус ответа.</summary>
    public int Status { get; } = status;
    /// <summary>Ошибки отдельных полей.</summary>
    public IReadOnlyDictionary<string, string>? FieldErrors { get; } = fieldErrors;

    /// <summary>Объект не найден или скрыт политикой.</summary>
    /// <param name="message">Описание без раскрытия существования.</param>
    /// <returns>Ошибка 404.</returns>
    public static FoundationException NotFound(string message = "Объект не найден.") =>
        new("not_found", 404, message);

    /// <summary>Недостаточно права при видимом объекте.</summary>
    /// <param name="message">Причина отказа.</param>
    /// <returns>Ошибка 403.</returns>
    public static FoundationException Forbidden(string message) => new("forbidden", 403, message);

    /// <summary>Нарушение правил данных.</summary>
    /// <param name="message">Описание нарушения.</param>
    /// <param name="fieldErrors">Ошибки полей.</param>
    /// <returns>Ошибка 422.</returns>
    public static FoundationException Validation(string message,
        IReadOnlyDictionary<string, string>? fieldErrors = null) =>
        new("validation_failed", 422, message, fieldErrors);

    /// <summary>Конфликт состояния.</summary>
    /// <param name="message">Описание конфликта.</param>
    /// <param name="code">Код конфликта.</param>
    /// <returns>Ошибка 409 либо 412.</returns>
    public static FoundationException Conflict(string message, string code = "conflict") =>
        new(code, code == "version_conflict" ? 412 : 409, message);

    /// <summary>Некорректный запрос или заголовок.</summary>
    /// <param name="message">Описание ошибки.</param>
    /// <returns>Ошибка 400.</returns>
    public static FoundationException BadRequest(string message) => new("invalid_request", 400, message);
}

/// <summary>Содержимое исследования: название и точные версии вопросов.</summary>
/// <param name="Title">Название; может быть пустым до запуска.</param>
/// <param name="Questions">Упорядоченные ссылки на вопросы; требуется хотя бы одна.</param>
/// <param name="AdditionalFields">Дополнительные поля схемы, не заменяющие ядро.</param>
public sealed record ResearchContent(string Title, List<Address> Questions,
    Dictionary<string, JsonElement>? AdditionalFields = null);

/// <summary>Лёгкая ссылка на утверждение-контекст другого исследования.</summary>
/// <param name="Research">Точная версия исследования, из которого получено утверждение.</param>
/// <param name="Title">Название исследования на момент формирования утверждения.</param>
public sealed record StatementResearchLink(Address Research, string Title);

/// <summary>Точная версия объекта в контексте или основании утверждения.</summary>
public abstract record StatementReference(Guid Id, [property: JsonIgnore] VersionId RevisionId)
{
    /// <summary>Адресуемая версия объекта.</summary>
    [JsonIgnore]
    public VersionId Version => RevisionId;

    /// <summary>Идентификатор новой версии.</summary>
    [JsonPropertyName("versionId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? Uuid
    {
        get => RevisionId.Uuid;
        init
        {
            if (RevisionId.IsValid || value == null || value == Guid.Empty) throw new JsonException();
            RevisionId = new VersionId(value.Value);
        }
    }

    /// <summary>Номер только для ранее подписанных адресов и протокола документов.</summary>
    [JsonPropertyName("version"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? LegacyVersion
    {
        get => RevisionId.IsUuid ? null : RevisionId.LegacyNumber;
        init
        {
            if (RevisionId.IsValid || value is null or <= 0) throw new JsonException();
            RevisionId = value.Value;
        }
    }
}

/// <summary>Утверждение как контекст вопроса: только содержание и ссылки на исследования.</summary>
/// <param name="Id">Идентификатор утверждения.</param>
/// <param name="RevisionId">Точная версия утверждения.</param>
/// <param name="Title">Заголовок утверждения.</param>
/// <param name="Text">Содержание утверждения.</param>
/// <param name="ResearchLinks">Уникальные ссылки на исследования-основания.</param>
public sealed record StatementContext(Guid Id, VersionId RevisionId, string Title, string Text,
    List<StatementResearchLink> ResearchLinks) : StatementReference(Id, RevisionId);

/// <summary>Содержимое вопроса: текст, привязанные версии материалов и утверждения-контексты.</summary>
/// <param name="Text">Формулировка вопроса.</param>
/// <param name="Materials">Привязанные версии материалов.</param>
/// <param name="Position">Позиция при создании; итоговый порядок задаёт исследование.</param>
/// <param name="Statements">Лёгкие утверждения-контексты без результатов и доказательств.</param>
public sealed record QuestionContent(string Text, List<Address> Materials, int Position = 0,
    List<StatementContext>? Statements = null);

/// <summary>Содержимое материала: документ или GeoJSON.</summary>
/// <param name="Kind">document или geojson.</param>
/// <param name="Title">Название материала.</param>
/// <param name="MediaType">MIME-тип.</param>
/// <param name="Text">Текст документа либо подпись материала.</param>
/// <param name="GeoJson">Геометрия или коллекция GeoJSON.</param>
/// <param name="Sha256">Необязательный SHA-256 исходного файла.</param>
public sealed record MaterialContent(
    string Kind,
    string Title,
    string MediaType,
    string? Text = null,
    JsonElement? GeoJson = null,
    string? Sha256 = null);

/// <summary>Содержимое шаблона: название-заготовка и производные вопросы каркаса.</summary>
/// <param name="Title">Название-заготовка исследования.</param>
/// <param name="Questions">Упорядоченные вопросы каркаса.</param>
public sealed record TemplateContent(string Title, List<Address> Questions);

/// <summary>Снимок материала внутри запуска.</summary>
/// <param name="Material">Точная версия материала.</param>
/// <param name="Title">Название материала.</param>
/// <param name="Kind">Вид материала.</param>
/// <param name="Authors">Авторы версии материала.</param>
/// <param name="Policy">Политика версии материала.</param>
/// <param name="PayloadHash">Хеш подписанной версии материала.</param>
public sealed record RunMaterialSnapshot(
    Address Material,
    string Title,
    string Kind,
    ImmutableArray<AuthorRecord> Authors,
    PolicyDocument Policy,
    string PayloadHash);

/// <summary>Снимок вопроса внутри запуска.</summary>
/// <param name="Question">Точная версия вопроса.</param>
/// <param name="Position">Позиция в исследовании на момент запуска.</param>
/// <param name="Text">Формулировка из снимка.</param>
/// <param name="Authors">Авторы вопроса.</param>
/// <param name="Policy">Политика вопроса.</param>
/// <param name="Materials">Версии материалов, привязанные к вопросу.</param>
/// <param name="Statements">Утверждения-контексты вопроса без результатов и доказательств.</param>
public sealed record RunQuestionSnapshot(
    Address Question,
    int Position,
    string Text,
    ImmutableArray<AuthorRecord> Authors,
    PolicyDocument Policy,
    ImmutableArray<RunMaterialSnapshot> Materials,
    List<StatementContext>? Statements = null);

/// <summary>Снимок запуска: версия исследования, вопросы, авторы, политики и материалы.</summary>
/// <param name="Research">Точная версия исследования.</param>
/// <param name="ResearchTitle">Название исследования.</param>
/// <param name="ResearchAuthors">Авторы исследования.</param>
/// <param name="ResearchPolicy">Политика исследования.</param>
/// <param name="Questions">Упорядоченные вопросы снимка.</param>
/// <param name="ExecutorDid">DID текущего агента-исполнителя.</param>
/// <param name="State">Состояние запуска.</param>
/// <param name="StartedAt">Время начала.</param>
/// <param name="CompletedAt">Время завершения.</param>
/// <param name="Failure">Причина технического сбоя.</param>
/// <param name="Report">Ссылка на подписанный отчёт.</param>
public sealed record RunContent(
    Address Research,
    string ResearchTitle,
    ImmutableArray<AuthorRecord> ResearchAuthors,
    PolicyDocument ResearchPolicy,
    ImmutableArray<RunQuestionSnapshot> Questions,
    string ExecutorDid,
    string State,
    DateTimeOffset StartedAt,
    DateTimeOffset? CompletedAt,
    string? Failure,
    Address? Report);

/// <summary>Доказательство в отчёте со ссылкой на версию материала, автором и подписью.</summary>
/// <param name="Fragment">Фрагмент материала.</param>
/// <param name="Material">Точная версия материала.</param>
/// <param name="MaterialTitle">Название материала на момент отчёта.</param>
/// <param name="MaterialKind">Вид материала.</param>
/// <param name="MaterialAuthorDid">DID основного автора материала.</param>
/// <param name="MaterialAuthors">Снимок авторов материала.</param>
/// <param name="MaterialSignature">Снимок подписи материала.</param>
public sealed record EvidenceRecord(
    string Fragment,
    Address Material,
    string MaterialTitle,
    string MaterialKind,
    string MaterialAuthorDid,
    ImmutableArray<AuthorRecord> MaterialAuthors,
    SignatureRecord MaterialSignature);

/// <summary>Сообщение, отправленное модели.</summary>
/// <param name="Role">Роль: system или user.</param>
/// <param name="Content">Текст сообщения.</param>
public sealed record ModelMessage(string Role, string Content);

/// <summary>Расход токенов при вызове модели.</summary>
/// <param name="PromptTokens">Токены запроса.</param>
/// <param name="CompletionTokens">Токены ответа.</param>
/// <param name="TotalTokens">Всего токенов.</param>
public sealed record ModelUsage(int PromptTokens, int CompletionTokens, int TotalTokens);

/// <summary>Сохранённый обмен с моделью: запрос, ответ и сведения о вызове.</summary>
/// <param name="Provider">Поставщик генерации.</param>
/// <param name="Model">Модель.</param>
/// <param name="PromptVersion">Версия промпта.</param>
/// <param name="Messages">Сообщения, отправленные модели.</param>
/// <param name="Response">Ответ модели.</param>
/// <param name="Usage">Расход токенов.</param>
/// <param name="LatencyMs">Тайминги вызова в миллисекундах.</param>
public sealed record ModelExchange(
    string Provider,
    string Model,
    string PromptVersion,
    ImmutableArray<ModelMessage> Messages,
    string Response,
    ModelUsage Usage,
    IReadOnlyDictionary<string, long>? LatencyMs = null);

/// <summary>Ответ по одному вопросу отчёта.</summary>
/// <param name="Question">Точная версия вопроса из снимка запуска.</param>
/// <param name="Position">Позиция вопроса.</param>
/// <param name="QuestionText">Формулировка из снимка.</param>
/// <param name="Authors">Авторы вопроса на момент запуска.</param>
/// <param name="Status">Статус из формальной схемы.</param>
/// <param name="Confidence">Числовая уверенность от 0 до 1.</param>
/// <param name="ConfidenceExplanation">Пояснение к уверенности.</param>
/// <param name="Answer">Текст ответа.</param>
/// <param name="Evidence">Доказательства.</param>
public sealed record ReportQuestionAnswer(
    Address Question,
    int Position,
    string QuestionText,
    ImmutableArray<AuthorRecord> Authors,
    string Status,
    double Confidence,
    string ConfidenceExplanation,
    string Answer,
    ImmutableArray<EvidenceRecord> Evidence)
{
    /// <summary>Обмен с моделью для этого ответа; отсутствует у результатов без LLM.</summary>
    public ModelExchange? Model { get; init; }
}

/// <summary>Содержимое подписанного отчёта, привязанного к запуску.</summary>
/// <param name="Run">Точная версия запуска.</param>
/// <param name="Research">Точная версия исследования из снимка.</param>
/// <param name="ResearchTitle">Название исследования.</param>
/// <param name="ExecutorDid">DID агента-исполнителя.</param>
/// <param name="Answers">Ответы по вопросам в порядке снимка.</param>
public sealed record ReportContent(
    Address Run,
    Address Research,
    string ResearchTitle,
    string ExecutorDid,
    ImmutableArray<ReportQuestionAnswer> Answers);

/// <summary>Краткая ссылка на агента-исполнителя в утверждении.</summary>
/// <param name="Did">DID агента.</param>
/// <param name="Name">Необязательное отображаемое имя.</param>
public sealed record StatementAgentRef(string Did, string? Name = null);

/// <summary>Ссылка утверждения на исследование-основание.</summary>
/// <param name="Id">Идентификатор исследования.</param>
/// <param name="RevisionId">Точная версия исследования.</param>
/// <param name="Title">Название исследования.</param>
/// <param name="Policy">Политика исследования без смешивания с политиками других источников.</param>
public sealed record StatementResearchSource(Guid Id, VersionId RevisionId, string Title, PolicyDocument Policy) : StatementReference(Id, RevisionId);

/// <summary>Ссылка утверждения на вопрос-основание.</summary>
/// <param name="Id">Идентификатор вопроса.</param>
/// <param name="RevisionId">Точная версия вопроса.</param>
/// <param name="Text">Формулировка вопроса.</param>
/// <param name="Authors">Авторы вопроса на момент результата.</param>
public sealed record StatementQuestionSource(Guid Id, VersionId RevisionId, string Text,
    ImmutableArray<AuthorRecord> Authors) : StatementReference(Id, RevisionId);

/// <summary>Ссылка утверждения на запуск-основание.</summary>
/// <param name="Id">Идентификатор запуска.</param>
/// <param name="RevisionId">Точная версия запуска.</param>
/// <param name="Number">Порядковый номер запуска в исследовании.</param>
/// <param name="StartedAt">Время начала запуска.</param>
/// <param name="CompletedAt">Время завершения запуска.</param>
/// <param name="ExecutorDid">DID исполнителя запуска.</param>
/// <param name="Executor">Краткая ссылка на исполнителя.</param>
public sealed record StatementRunSource(Guid Id, VersionId RevisionId, int Number, DateTimeOffset StartedAt,
    DateTimeOffset? CompletedAt, string ExecutorDid, StatementAgentRef? Executor = null) : StatementReference(Id, RevisionId);

/// <summary>Ссылка утверждения на результат запуска.</summary>
/// <param name="Id">Идентификатор результата (отчёта).</param>
/// <param name="RevisionId">Точная версия результата.</param>
/// <param name="CreatedAt">Время создания результата.</param>
/// <param name="ExecutorDid">DID исполнителя результата.</param>
/// <param name="Executor">Краткая ссылка на исполнителя.</param>
/// <param name="Signature">Подпись результата.</param>
public sealed record StatementResultInfo(Guid Id, VersionId RevisionId, DateTimeOffset CreatedAt, string ExecutorDid,
    StatementAgentRef? Executor = null, SignatureRecord? Signature = null) : StatementReference(Id, RevisionId);

/// <summary>Материал-доказательство в основании утверждения со своей политикой.</summary>
/// <param name="Fragment">Фрагмент материала.</param>
/// <param name="Material">Точная версия материала.</param>
/// <param name="Title">Название материала.</param>
/// <param name="Kind">Вид материала.</param>
/// <param name="Authors">Авторы материала.</param>
/// <param name="AuthorDid">DID основного автора материала.</param>
/// <param name="Signature">Подпись материала.</param>
/// <param name="Policy">Собственная политика материала.</param>
public sealed record StatementEvidenceRecord(string Fragment, Address Material, string Title, string Kind,
    ImmutableArray<AuthorRecord> Authors, string AuthorDid, SignatureRecord Signature, PolicyDocument Policy);

/// <summary>Результат исследования в основании утверждения с сохранённым снимком источника.</summary>
/// <param name="Research">Исследование с его политикой.</param>
/// <param name="Question">Вопрос с авторами.</param>
/// <param name="Run">Запуск.</param>
/// <param name="Result">Результат запуска и его подпись.</param>
/// <param name="Status">Статус ответа из результата.</param>
/// <param name="Confidence">Уверенность от 0 до 1.</param>
/// <param name="ConfidenceExplanation">Пояснение к уверенности.</param>
/// <param name="Answer">Текст ответа.</param>
/// <param name="Evidence">Материалы-основания с индивидуальными политиками.</param>
public sealed record StatementResultSource(StatementResearchSource Research, StatementQuestionSource Question,
    StatementRunSource Run, StatementResultInfo Result, string Status, double Confidence,
    string ConfidenceExplanation, string Answer, ImmutableArray<StatementEvidenceRecord> Evidence)
{
    /// <summary>Обмен с моделью из отчёта-основания; отсутствует у старых результатов.</summary>
    public ModelExchange? Model { get; init; }
}

/// <summary>Содержимое подписанного утверждения.</summary>
/// <param name="Title">Заголовок утверждения.</param>
/// <param name="Text">Неизменяемое содержание утверждения.</param>
/// <param name="Results">Результаты-основания из одного или разных исследований.</param>
public sealed record StatementContent(string Title, string Text, ImmutableArray<StatementResultSource> Results);

/// <summary>Сводка отчёта для списков и шапки.</summary>
/// <param name="QuestionCount">Число вопросов.</param>
/// <param name="AnsweredCount">Число содержательных ответов.</param>
/// <param name="AverageConfidence">Средняя уверенность.</param>
/// <param name="EvidenceCount">Число доказательств.</param>
/// <param name="StatusCounts">Распределение по статусам.</param>
public sealed record ReportSummary(int QuestionCount, int AnsweredCount, double AverageConfidence,
    int EvidenceCount, Dictionary<string, int> StatusCounts);

/// <summary>Происхождение политики в ответе API.</summary>
/// <param name="Kind">Вид происхождения.</param>
/// <param name="From">Адрес источника наследования.</param>
public sealed record PolicyOriginView(string Kind, Address? From);

/// <summary>Представление политики в ответе API.</summary>
/// <param name="Id">Идентификатор набора прав.</param>
/// <param name="Version">Версия политики.</param>
/// <param name="Permissions">Матрица прав.</param>
/// <param name="AuthorDid">DID автора политики.</param>
/// <param name="Origin">Происхождение.</param>
/// <param name="Fixed">Зафиксирована ли политика подписью.</param>
/// <param name="FixedAt">Время фиксации.</param>
public sealed record PolicyView(string Id, int Version, Dictionary<string, bool> Permissions, string AuthorDid,
    PolicyOriginView Origin, bool Fixed, DateTimeOffset? FixedAt);

/// <summary>Действующая матрица прав для текущего агента и её основание.</summary>
/// <param name="Permissions">Права, включая расширенные.</param>
/// <param name="Basis">author (собственный объект) либо policy.</param>
public sealed record RightsView(Dictionary<string, bool> Permissions, string Basis);

/// <summary>Подписанная версия информационного объекта в ответе API.</summary>
/// <param name="Key">Адрес версии.</param>
/// <param name="Type">Вид объекта.</param>
/// <param name="Status">signed.</param>
/// <param name="HomeDid">Владелец хранилища объекта.</param>
/// <param name="Content">Содержимое вида.</param>
/// <param name="Policy">Политика версии.</param>
/// <param name="Rights">Права текущего агента.</param>
/// <param name="Authors">Авторы и соавторы.</param>
/// <param name="EditorDid">Редактор текущей версии, если он не автор.</param>
/// <param name="Signatures">Подписи версии.</param>
/// <param name="CreatedAt">Время создания версии.</param>
/// <param name="UpdatedAt">Время изменения записи.</param>
/// <param name="Previous">Предыдущая версия.</param>
/// <param name="DerivedFrom">Исходная версия производного объекта.</param>
/// <param name="Links">Ссылки на использованные версии.</param>
/// <param name="Etag">Сильный ETag версии.</param>
/// <param name="Summary">Сводка отчёта для вида report.</param>
public sealed record ObjectView(
    Address Key,
    string Type,
    string Status,
    string HomeDid,
    JsonElement Content,
    PolicyView Policy,
    RightsView Rights,
    ImmutableArray<AuthorRecord> Authors,
    string? EditorDid,
    ImmutableArray<SignatureRecord> Signatures,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    Address? Previous,
    Address? DerivedFrom,
    ImmutableArray<Address> Links,
    string Etag,
    ReportSummary? Summary = null)
{
    /// <summary>Время первого принятия версии узлом, если оно известно.</summary>
    public DateTimeOffset? KnownAt { get; init; }
}

/// <summary>Черновик информационного объекта в ответе API.</summary>
/// <param name="Id">Идентификатор будущего объекта.</param>
/// <param name="Type">Вид объекта.</param>
/// <param name="Status">draft.</param>
/// <param name="CreatorDid">DID создателя.</param>
/// <param name="Content">Содержимое.</param>
/// <param name="Policy">Политика до фиксации.</param>
/// <param name="Rights">Права создателя.</param>
/// <param name="CreatedAt">Время создания.</param>
/// <param name="UpdatedAt">Время изменения.</param>
/// <param name="DerivedFrom">Исходная версия.</param>
/// <param name="Etag">ETag черновика.</param>
public sealed record DraftView(
    Guid Id,
    string Type,
    string Status,
    string CreatorDid,
    JsonElement Content,
    PolicyView Policy,
    RightsView Rights,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    Address? DerivedFrom,
    string Etag);

/// <summary>Страница выборки с непрозрачным курсором.</summary>
/// <typeparam name="T">Тип элемента.</typeparam>
/// <param name="Items">Элементы страницы.</param>
/// <param name="NextCursor">Курсор следующей страницы либо null.</param>
public sealed record Page<T>(IReadOnlyList<T> Items, string? NextCursor);

/// <summary>Ссылка на контрагента в ответе API.</summary>
/// <param name="Did">DID контрагента.</param>
/// <param name="Status">active или revoked.</param>
/// <param name="CreatedAt">Время установления связи.</param>
/// <param name="UpdatedAt">Время изменения.</param>
public sealed record CounterpartyView(string Did, string Status, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

/// <summary>Элемент окружения: контрагент и доступный объект.</summary>
/// <param name="CounterpartyDid">DID контрагента-источника.</param>
/// <param name="Object">Доступный объект.</param>
public sealed record EnvironmentItem(string CounterpartyDid, ObjectView Object);

/// <summary>Краткая запись истории запусков.</summary>
/// <param name="Run">Адрес запуска.</param>
/// <param name="State">Состояние.</param>
/// <param name="StartedAt">Время начала.</param>
/// <param name="CompletedAt">Время завершения.</param>
/// <param name="Research">Версия исследования из снимка.</param>
/// <param name="ExecutorDid">DID исполнителя.</param>
/// <param name="Report">Адрес отчёта.</param>
/// <param name="Failure">Причина сбоя.</param>
public sealed record RunHistoryItem(Address Run, string State, DateTimeOffset StartedAt, DateTimeOffset? CompletedAt,
    Address Research, string ExecutorDid, Address? Report, string? Failure);

/// <summary>Различие текущей настройки исследования и последнего запуска.</summary>
/// <param name="Code">Код различия.</param>
/// <param name="Message">Описание для человека.</param>
/// <param name="Question">Связанный вопрос, если есть.</param>
public sealed record DivergenceChange(string Code, string Message, Address? Question = null);

/// <summary>Результат сравнения исследования с последним запуском.</summary>
/// <param name="HasRuns">Был ли хотя бы один запуск.</param>
/// <param name="CurrentResearch">Текущая последняя версия исследования.</param>
/// <param name="LastRun">Последний запуск.</param>
/// <param name="Diverged">Есть ли расхождения.</param>
/// <param name="Changes">Список расхождений.</param>
public sealed record DivergenceView(bool HasRuns, Address CurrentResearch, RunHistoryItem? LastRun, bool Diverged,
    IReadOnlyList<DivergenceChange> Changes);

/// <summary>Результат запуска исследования.</summary>
/// <param name="Run">Подписанный запуск.</param>
/// <param name="Report">Подписанный отчёт при успехе.</param>
public sealed record RunOutcome(ObjectView Run, ObjectView? Report);

/// <summary>Результат применения шаблона или копии.</summary>
/// <param name="Research">Новое подписанное исследование.</param>
/// <param name="QuestionDraft">Черновик вопроса для пустого старта, если создан.</param>
/// <param name="Question">Первый подписанный вопрос пустого исследования.</param>
public sealed record StartResearchResult(ObjectView Research, DraftView? QuestionDraft = null,
    ObjectView? Question = null);

/// <summary>Результат изменения исследования и вопроса.</summary>
/// <param name="Research">Новая версия исследования.</param>
/// <param name="Question">Новая версия или созданная версия вопроса.</param>
public sealed record QuestionMutationResult(ObjectView Research, ObjectView Question);

/// <summary>Ответ отчёта со сводкой.</summary>
/// <param name="Report">Подписанный отчёт.</param>
/// <param name="Summary">Сводка.</param>
public sealed record ReportResponse(ObjectView Report, ReportSummary Summary);

/// <summary>Политика по умолчанию для будущих объектов агента.</summary>
/// <param name="Permissions">Матрица прав.</param>
/// <param name="Version">Версия настроек.</param>
/// <param name="UpdatedAt">Время изменения.</param>
/// <param name="Etag">ETag настройки.</param>
public sealed record DefaultPolicyView(Dictionary<string, bool> Permissions, int Version, DateTimeOffset UpdatedAt,
    string Etag);

/// <summary>Спецификация политики в запросе. Без объекта действует политика по умолчанию или наследование.</summary>
/// <param name="Permissions">Матрица прав.</param>
public sealed record PolicySpec(Dictionary<string, bool>? Permissions = null);

/// <summary>Запрос создания материала.</summary>
/// <param name="Kind">document или geojson.</param>
/// <param name="Title">Название.</param>
/// <param name="MediaType">MIME-тип.</param>
/// <param name="Text">Текст документа или описание.</param>
/// <param name="GeoJson">GeoJSON.</param>
/// <param name="Sha256">Необязательный SHA-256.</param>
/// <param name="Policy">Политика нового материала.</param>
public sealed record MaterialInput(string Kind, string Title, string? MediaType = null, string? Text = null,
    JsonElement? GeoJson = null, string? Sha256 = null, PolicySpec? Policy = null);

/// <summary>Запрос старта исследования одним из трёх способов.</summary>
/// <param name="Mode">empty, template или copy.</param>
/// <param name="Title">Название нового исследования.</param>
/// <param name="Template">Версия шаблона для режима template.</param>
/// <param name="SourceResearch">Версия исследования для режима copy.</param>
/// <param name="Policy">Политика нового исследования.</param>
/// <param name="QuestionPolicy">Политика первого вопроса пустого исследования.</param>
/// <param name="FirstQuestionText">Текст первого вопроса пустого исследования.</param>
/// <param name="AdditionalFields">Дополнительные поля исследования.</param>
public sealed record StartResearchInput(string Mode = "empty", string? Title = null, Address? Template = null,
    Address? SourceResearch = null, PolicySpec? Policy = null, PolicySpec? QuestionPolicy = null,
    string? FirstQuestionText = null, Dictionary<string, JsonElement>? AdditionalFields = null);

/// <summary>Запрос изменения содержания исследования.</summary>
/// <param name="Title">Новое название; null сохраняет прежнее.</param>
/// <param name="Questions">Новый упорядоченный список вопросов; null сохраняет прежний.</param>
/// <param name="AdditionalFields">Дополнительные поля; null сохраняет прежние.</param>
/// <param name="ClearAdditionalFields">Очистить дополнительные поля.</param>
public sealed record UpdateResearchInput(string? Title = null, List<Address>? Questions = null,
    Dictionary<string, JsonElement>? AdditionalFields = null, bool ClearAdditionalFields = false);

/// <summary>Запрос создания нового вопроса в исследовании.</summary>
/// <param name="Text">Текст вопроса.</param>
/// <param name="Materials">Привязанные версии материалов.</param>
/// <param name="Policy">Политика нового вопроса; по умолчанию наследуется от исследования.</param>
/// <param name="Statements">Утверждения-контексты; сервер сохраняет только их содержание и ссылки.</param>
public sealed record AddQuestionInput(string Text, List<Address>? Materials = null, PolicySpec? Policy = null,
    List<StatementContext>? Statements = null);

/// <summary>Запрос добавления существующей версии вопроса по ссылке.</summary>
/// <param name="Question">Версия вопроса.</param>
public sealed record LinkQuestionInput(Address Question);

/// <summary>Запрос изменения текста вопроса и/или утверждений-контекстов.</summary>
/// <param name="Text">Новый текст; null сохраняет прежний.</param>
/// <param name="Statements">Новый список утверждений-контекстов; null сохраняет прежний.</param>
public sealed record UpdateQuestionInput(string? Text = null, List<StatementContext>? Statements = null);

/// <summary>Запрос привязки материала к вопросу.</summary>
/// <param name="Material">Точная версия материала.</param>
public sealed record AttachMaterialInput(Address Material);

/// <summary>Запрос новой версии материала.</summary>
/// <param name="Kind">document или geojson; null сохраняет.</param>
/// <param name="Title">Название; null сохраняет.</param>
/// <param name="MediaType">MIME-тип; null сохраняет.</param>
/// <param name="Text">Текст; null сохраняет.</param>
/// <param name="GeoJson">GeoJSON; null сохраняет.</param>
/// <param name="ClearGeoJson">Очистить GeoJSON.</param>
/// <param name="Sha256">Новый SHA-256; null сохраняет.</param>
public sealed record UpdateMaterialInput(string? Kind = null, string? Title = null, string? MediaType = null,
    string? Text = null, JsonElement? GeoJson = null, bool ClearGeoJson = false, string? Sha256 = null);

/// <summary>Запрос производного вопроса.</summary>
/// <param name="Text">Новый текст; null сохраняет текст исходного вопроса.</param>
public sealed record DeriveQuestionInput(string? Text = null);

/// <summary>Запрос сохранения шаблона из версии исследования.</summary>
/// <param name="Title">Название-заготовка; null берёт название исследования.</param>
public sealed record CreateTemplateInput(string? Title = null);

/// <summary>Ссылка на результат-основание в запросе утверждения.</summary>
/// <param name="Result">Точная версия результата (отчёта).</param>
/// <param name="Question">Точная версия вопроса из результата.</param>
/// <param name="Run">Точная версия запуска; проверяется по результату.</param>
/// <param name="Research">Точная версия исследования; проверяется по результату.</param>
public sealed record StatementResultInput(Address? Result = null, Address? Question = null, Address? Run = null,
    Address? Research = null);

/// <summary>Запрос принятия и подписи утверждения либо его новой версии.</summary>
/// <param name="Title">Заголовок утверждения.</param>
/// <param name="Text">Содержание утверждения.</param>
/// <param name="Results">Результаты-основания; полный снимок строится сервером по ссылкам.</param>
/// <param name="BasedOn">Предыдущая версия утверждения для обновления.</param>
/// <param name="Policy">Политика нового утверждения до фиксации подписью.</param>
public sealed record CreateStatementInput(string? Title = null, string? Text = null,
    List<StatementResultInput>? Results = null, Address? BasedOn = null, PolicySpec? Policy = null);

/// <summary>Запрос создания объекта расширяемого вида.</summary>
/// <param name="Type">Зарегистрированный вид объекта.</param>
/// <param name="Content">Содержимое вида.</param>
/// <param name="Policy">Политика нового объекта.</param>
/// <param name="InheritFrom">Версия-источник политики по умолчанию.</param>
/// <param name="DerivedFrom">Исходная версия производного объекта.</param>
/// <param name="Links">Дополнительные точные ссылки.</param>
public sealed record GenericObjectInput(string Type, JsonElement Content, PolicySpec? Policy = null,
    Address? InheritFrom = null, Address? DerivedFrom = null, List<Address>? Links = null);

/// <summary>Запрос черновика.</summary>
/// <param name="Type">Вид объекта.</param>
/// <param name="Content">Содержимое.</param>
/// <param name="Policy">Политика до первой подписи.</param>
/// <param name="InheritFrom">Версия-источник политики по умолчанию.</param>
/// <param name="DerivedFrom">Версия-основание производного черновика.</param>
public sealed record DraftInput(string Type, JsonElement Content, PolicySpec? Policy = null,
    Address? InheritFrom = null, Address? DerivedFrom = null);

/// <summary>Запрос изменения черновика.</summary>
/// <param name="Content">Новое содержимое; null сохраняет.</param>
/// <param name="Policy">Новая политика до подписи; null сохраняет.</param>
public sealed record UpdateDraftInput(JsonElement? Content = null, PolicySpec? Policy = null);

/// <summary>Запрос связи с контрагентом.</summary>
/// <param name="Did">DID контрагента.</param>
public sealed record CounterpartyInput(string Did);

/// <summary>Запрос политики по умолчанию для будущих объектов.</summary>
/// <param name="Permissions">Матрица прав.</param>
public sealed record DefaultPolicyInput(Dictionary<string, bool> Permissions);

/// <summary>Сводка синтетического набора.</summary>
/// <param name="AlreadyPresent">Набор уже был создан ранее.</param>
/// <param name="Agents">DID участников.</param>
/// <param name="Objects">Число созданных подписанных версий.</param>
/// <param name="Runs">Число запусков.</param>
/// <param name="Reports">Число отчётов.</param>
/// <param name="Statements">Число утверждений.</param>
public sealed record SeedResult(bool AlreadyPresent, IReadOnlyList<string> Agents, int Objects, int Runs,
    int Reports, int Statements = 0);

/// <summary>Проверка и разбор содержимого по видам объектов.</summary>
public static class FoundationContent
{
    /// <summary>Сериализует типизированное содержимое в JSON-элемент.</summary>
    /// <typeparam name="T">Тип содержимого.</typeparam>
    /// <param name="content">Содержимое.</param>
    /// <returns>JSON-элемент.</returns>
    public static JsonElement ToElement<T>(T content) =>
        JsonSerializer.SerializeToElement(content, FoundationJson.Options);

    /// <summary>Разбирает содержимое вида.</summary>
    /// <typeparam name="T">Целевой тип.</typeparam>
    /// <param name="content">JSON-элемент.</param>
    /// <returns>Типизированное содержимое.</returns>
    public static T Parse<T>(JsonElement content) =>
        content.Deserialize<T>(FoundationJson.Options) ??
        throw FoundationException.Validation("Содержимое объекта не задано.");

    /// <summary>Проверяет содержимое встроенных и зарегистрированных видов.</summary>
    /// <param name="type">Вид объекта.</param>
    /// <param name="content">JSON-элемент.</param>
    /// <param name="catalog">Реестр видов.</param>
    /// <returns>Список ошибок; пустой при корректности.</returns>
    public static IReadOnlyList<string> Validate(string type, JsonElement content, IObjectTypeCatalog catalog)
    {
        var definition = catalog.Find(type) ?? throw FoundationException.Validation("Неизвестный вид объекта.");
        if (content.ValueKind != JsonValueKind.Object) return ["Содержимое должно быть JSON-объектом."];
        var errors = new List<string>();
        try
        {
            switch (type)
            {
                case ObjectTypes.Research:
                    var research = Parse<ResearchContent>(content);
                    if (research.Title == null) errors.Add("Не указано название.");
                    if (research.Questions == null) errors.Add("Не указан список вопросов.");
                    else
                    {
                        if (research.Questions.Count == 0)
                            errors.Add("Требуется хотя бы один вопрос.");
                        if (research.Questions.Any(x => x.Id == Guid.Empty || !x.Version.IsValid))
                            errors.Add("Некорректная ссылка на вопрос.");
                        if (research.Questions.Select(x => x.Id).Distinct().Count() != research.Questions.Count)
                            errors.Add("Вопрос может входить в исследование только одной версией.");
                    }
                    if (research.AdditionalFields != null &&
                        research.AdditionalFields.Any(x => string.IsNullOrWhiteSpace(x.Key) ||
                                                            x.Value.ValueKind == JsonValueKind.Undefined))
                        errors.Add("Некорректные дополнительные поля.");
                    break;
                case ObjectTypes.Question:
                    var question = Parse<QuestionContent>(content);
                    if (question.Text == null) errors.Add("Не указан текст вопроса.");
                    if (question.Materials == null) errors.Add("Не указан список материалов.");
                    else
                    {
                        if (question.Materials.Any(x => x.Id == Guid.Empty || !x.Version.IsValid))
                            errors.Add("Некорректная ссылка на материал.");
                        if (question.Materials.Select(x => x.Id).Distinct().Count() != question.Materials.Count)
                            errors.Add("Материал может быть привязан к вопросу только одной версией.");
                    }
                    ValidateStatementContexts(question.Statements, errors);
                    break;
                case ObjectTypes.Material:
                    var material = Parse<MaterialContent>(content);
                    if (material.Kind is not ("document" or "geojson")) errors.Add("Вид материала должен быть document или geojson.");
                    if (string.IsNullOrWhiteSpace(material.Title)) errors.Add("Не указано название материала.");
                    if (string.IsNullOrWhiteSpace(material.MediaType)) errors.Add("Не указан MIME-тип материала.");
                    if (material.Kind == "geojson")
                    {
                        if (material.GeoJson is not { ValueKind: JsonValueKind.Object } geo ||
                            !geo.TryGetProperty("type", out var geoType) || geoType.ValueKind != JsonValueKind.String ||
                            string.IsNullOrWhiteSpace(geoType.GetString()))
                            errors.Add("GeoJSON должен быть объектом с полем type.");
                    }
                    if (material.Sha256 is { } sha && (sha.Length != 64 || !sha.All(Uri.IsHexDigit)))
                        errors.Add("Некорректный SHA-256 материала.");
                    break;
                case ObjectTypes.Template:
                    var template = Parse<TemplateContent>(content);
                    if (template.Title == null) errors.Add("Не указано название-заготовка.");
                    if (template.Questions == null) errors.Add("Не указан список вопросов шаблона.");
                    else
                    {
                        if (template.Questions.Count == 0)
                            errors.Add("Требуется хотя бы один вопрос.");
                        if (template.Questions.Any(x => x.Id == Guid.Empty || !x.Version.IsValid))
                            errors.Add("Некорректная ссылка на вопрос шаблона.");
                        if (template.Questions.Select(x => x.Id).Distinct().Count() != template.Questions.Count)
                            errors.Add("Вопрос может входить в шаблон только одной версией.");
                    }
                    break;
                case ObjectTypes.Run:
                    var run = Parse<RunContent>(content);
                    ValidateRun(run, errors);
                    break;
                case ObjectTypes.Report:
                    var report = Parse<ReportContent>(content);
                    ValidateReport(report, errors);
                    break;
                case ObjectTypes.Statement:
                    var statement = Parse<StatementContent>(content);
                    ValidateStatement(statement, errors);
                    break;
                default:
                    if (definition.Validate != null) errors.AddRange(definition.Validate(content));
                    break;
            }
        }
        catch (JsonException)
        {
            errors.Add("Некорректная структура содержимого.");
        }
        return errors;
    }

    private static void ValidateRun(RunContent run, List<string> errors)
    {
        if (string.IsNullOrWhiteSpace(run.ExecutorDid)) errors.Add("Не указан исполнитель запуска.");
        if (!new[] { RunStates.Queued, RunStates.Running, RunStates.Succeeded, RunStates.Failed }.Contains(run.State))
            errors.Add("Некорректное состояние запуска.");
        if (run.Questions == null) errors.Add("Не указан снимок вопросов.");
        else
            foreach (var question in run.Questions)
            {
                if (question.Question.Id == Guid.Empty || !question.Question.Version.IsValid)
                    errors.Add("Некорректная ссылка на вопрос в снимке.");
                if (question.Text == null) errors.Add("Пустая формулировка в снимке.");
                var hasMaterials = question.Materials != null && question.Materials.Length > 0;
                var hasStatements = question.Statements != null && question.Statements.Count > 0;
                if (!hasMaterials && !hasStatements)
                    errors.Add("В снимке вопроса нет материалов или утверждений-контекстов.");
                ValidateStatementContexts(question.Statements, errors);
            }
        if (run.State == RunStates.Failed && string.IsNullOrWhiteSpace(run.Failure))
            errors.Add("У сбойного запуска должна быть причина.");
        if (run.State == RunStates.Succeeded && run.Failure != null)
            errors.Add("Успешный запуск не может содержать ошибку.");
        if (run.State == RunStates.Succeeded && run.Report == null)
            errors.Add("У успешного запуска должна быть ссылка на отчёт.");
    }

    private static void ValidateReport(ReportContent report, List<string> errors)
    {
        if (string.IsNullOrWhiteSpace(report.ExecutorDid)) errors.Add("Не указан исполнитель отчёта.");
        if (report.Answers == null || report.Answers.Length == 0) errors.Add("В отчёте нет ответов по вопросам.");
        else
            foreach (var answer in report.Answers)
            {
                if (answer.Question.Id == Guid.Empty || !answer.Question.Version.IsValid)
                    errors.Add("Некорректная ссылка на вопрос отчёта.");
                if (string.IsNullOrWhiteSpace(answer.QuestionText))
                    errors.Add("Пустая формулировка вопроса в отчёте.");
                if (!ReportStatuses.IsValid(answer.Status))
                    errors.Add("Недопустимый статус ответа.");
                if (double.IsNaN(answer.Confidence) || double.IsInfinity(answer.Confidence) ||
                    answer.Confidence < 0 || answer.Confidence > 1)
                    errors.Add("Уверенность должна быть числом от 0 до 1.");
                if (string.IsNullOrWhiteSpace(answer.ConfidenceExplanation))
                    errors.Add("Не указано пояснение к уверенности.");
                if (answer.Answer == null) errors.Add("Не указан текст ответа.");
                if (answer.Status is ReportStatuses.Answered or ReportStatuses.Partial &&
                    string.IsNullOrWhiteSpace(answer.Answer))
                    errors.Add("Содержательный статус требует текста ответа.");
                if (answer.Evidence == null) errors.Add("Не указан список доказательств.");
                else
                    foreach (var evidence in answer.Evidence)
                    {
                        if (evidence.Material.Id == Guid.Empty || !evidence.Material.Version.IsValid)
                            errors.Add("Некорректная ссылка на материал в доказательстве.");
                        if (evidence.Fragment == null) errors.Add("Не указан фрагмент доказательства.");
                        if (string.IsNullOrWhiteSpace(evidence.MaterialAuthorDid))
                            errors.Add("Не указан автор материала в доказательстве.");
                    }
                ValidateModelExchange(answer.Model, errors);
            }
    }

    private static void ValidateModelExchange(ModelExchange? model, List<string> errors)
    {
        if (model == null) return;
        if (string.IsNullOrWhiteSpace(model.Provider)) errors.Add("Не указан поставщик модели.");
        if (string.IsNullOrWhiteSpace(model.Model)) errors.Add("Не указана модель.");
        if (model.Messages.IsDefault) errors.Add("Не указаны сообщения модели.");
        if (model.Response == null) errors.Add("Не указан ответ модели.");
        if (model.Usage == null || model.Usage.PromptTokens < 0 || model.Usage.CompletionTokens < 0 ||
            model.Usage.TotalTokens < 0)
            errors.Add("Некорректный расход токенов модели.");
    }

    private static void ValidateStatementContexts(List<StatementContext>? statements, List<string> errors)
    {
        if (statements == null) return;
        if (statements.Any(x => x == null))
            errors.Add("Утверждение-контекст не задано.");
        else if (statements.Select(x => x!.Id).Distinct().Count() != statements.Count)
            errors.Add("Утверждение может входить в вопрос только одной версией.");
        foreach (var statement in statements)
        {
            if (statement == null) continue;
            if (statement.Id == Guid.Empty || !statement.Version.IsValid)
                errors.Add("Некорректная ссылка на утверждение-контекст.");
            if (statement.Title == null || statement.Text == null)
                errors.Add("У утверждения-контекста не указаны заголовок или содержание.");
            if (statement.ResearchLinks == null)
                errors.Add("У утверждения-контекста не указан список исследований.");
            else if (statement.ResearchLinks.Any(link => link.Research.Id == Guid.Empty || !link.Research.Version.IsValid))
                errors.Add("Некорректная ссылка на исследование в утверждении-контексте.");
        }
    }

    private static void ValidateStatement(StatementContent statement, List<string> errors)
    {
        if (string.IsNullOrWhiteSpace(statement.Title)) errors.Add("Не указан заголовок утверждения.");
        if (string.IsNullOrWhiteSpace(statement.Text)) errors.Add("Не указано содержание утверждения.");
        if (statement.Results == null || statement.Results.Length == 0)
        {
            errors.Add("У утверждения нет результатов-оснований.");
            return;
        }
        foreach (var source in statement.Results)
        {
            if (source == null)
            {
                errors.Add("Основание утверждения не задано.");
                continue;
            }
            if (source.Research == null || source.Question == null || source.Run == null || source.Result == null)
            {
                errors.Add("В основании утверждения не указаны ссылки на исследование, вопрос, запуск или результат.");
                continue;
            }
            if (source.Research.Id == Guid.Empty || !source.Research.Version.IsValid || source.Research.Title == null ||
                source.Research.Policy == null)
                errors.Add("Некорректная ссылка на исследование в основании утверждения.");
            if (source.Question.Id == Guid.Empty || !source.Question.Version.IsValid || source.Question.Text == null ||
                source.Question.Authors == null)
                errors.Add("Некорректная ссылка на вопрос в основании утверждения.");
            if (source.Run.Id == Guid.Empty || !source.Run.Version.IsValid || source.Run.Number < 1 ||
                string.IsNullOrWhiteSpace(source.Run.ExecutorDid))
                errors.Add("Некорректная ссылка на запуск в основании утверждения.");
            if (source.Result.Id == Guid.Empty || !source.Result.Version.IsValid ||
                string.IsNullOrWhiteSpace(source.Result.ExecutorDid))
                errors.Add("Некорректная ссылка на результат в основании утверждения.");
            if (!ReportStatuses.IsValid(source.Status)) errors.Add("Недопустимый статус результата в утверждении.");
            if (double.IsNaN(source.Confidence) || double.IsInfinity(source.Confidence) ||
                source.Confidence < 0 || source.Confidence > 1)
                errors.Add("Уверенность результата в утверждении должна быть числом от 0 до 1.");
            if (string.IsNullOrWhiteSpace(source.ConfidenceExplanation))
                errors.Add("Не указано пояснение к уверенности в утверждении.");
            if (source.Answer == null) errors.Add("Не указан текст ответа в утверждении.");
            if (source.Status is ReportStatuses.Answered or ReportStatuses.Partial &&
                string.IsNullOrWhiteSpace(source.Answer))
                errors.Add("Содержательный статус требует текста ответа в утверждении.");
            if (source.Evidence == null)
            {
                errors.Add("Не указан список доказательств в основании утверждения.");
                continue;
            }
            foreach (var evidence in source.Evidence)
            {
                if (evidence == null)
                {
                    errors.Add("Доказательство утверждения не задано.");
                    continue;
                }
                if (evidence.Material.Id == Guid.Empty || !evidence.Material.Version.IsValid)
                    errors.Add("Некорректная ссылка на материал в основании утверждения.");
                if (evidence.Fragment == null) errors.Add("Не указан фрагмент доказательства в утверждении.");
                if (string.IsNullOrWhiteSpace(evidence.Title)) errors.Add("Не указано название материала в утверждении.");
                if (evidence.Kind is not ("document" or "geojson"))
                    errors.Add("Недопустимый вид материала в утверждении.");
                if (string.IsNullOrWhiteSpace(evidence.AuthorDid))
                    errors.Add("Не указан автор материала в утверждении.");
                if (evidence.Signature == null) errors.Add("Не указана подпись материала в утверждении.");
                if (evidence.Policy == null) errors.Add("Не указана политика материала в утверждении.");
            }
            ValidateModelExchange(source.Model, errors);
        }
    }
}
