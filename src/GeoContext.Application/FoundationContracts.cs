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

/// <summary>Содержимое исследования: название и упорядоченные точные версии вопросов.</summary>
/// <param name="Title">Название; может быть пустым до запуска.</param>
/// <param name="Questions">Упорядоченный список версий вопросов.</param>
/// <param name="AdditionalFields">Дополнительные поля схемы, не заменяющие ядро.</param>
public sealed record ResearchContent(string Title, List<Address> Questions,
    Dictionary<string, JsonElement>? AdditionalFields = null);

/// <summary>Содержимое вопроса: текст и привязанные версии материалов.</summary>
/// <param name="Text">Формулировка вопроса.</param>
/// <param name="Materials">Привязанные версии материалов.</param>
/// <param name="Position">Позиция при создании; итоговый порядок задаёт исследование.</param>
public sealed record QuestionContent(string Text, List<Address> Materials, int Position = 0);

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
public sealed record RunQuestionSnapshot(
    Address Question,
    int Position,
    string Text,
    ImmutableArray<AuthorRecord> Authors,
    PolicyDocument Policy,
    ImmutableArray<RunMaterialSnapshot> Materials);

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
    ImmutableArray<EvidenceRecord> Evidence);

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
    ReportSummary? Summary = null);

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
public sealed record AddQuestionInput(string Text, List<Address>? Materials = null, PolicySpec? Policy = null);

/// <summary>Запрос добавления существующей версии вопроса по ссылке.</summary>
/// <param name="Question">Версия вопроса.</param>
public sealed record LinkQuestionInput(Address Question);

/// <summary>Запрос изменения текста вопроса.</summary>
/// <param name="Text">Новый текст.</param>
public sealed record UpdateQuestionInput(string Text);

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
public sealed record SeedResult(bool AlreadyPresent, IReadOnlyList<string> Agents, int Objects, int Runs, int Reports);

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
                    else if (research.Questions.Any(x => x.Id == Guid.Empty || x.Version < 1))
                        errors.Add("Некорректная ссылка на вопрос.");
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
                        if (question.Materials.Any(x => x.Id == Guid.Empty || x.Version < 1))
                            errors.Add("Некорректная ссылка на материал.");
                        if (question.Materials.Select(x => x.Id).Distinct().Count() != question.Materials.Count)
                            errors.Add("Материал может быть привязан к вопросу только одной версией.");
                    }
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
                    else if (template.Questions.Any(x => x.Id == Guid.Empty || x.Version < 1))
                        errors.Add("Некорректная ссылка на вопрос шаблона.");
                    break;
                case ObjectTypes.Run:
                    var run = Parse<RunContent>(content);
                    ValidateRun(run, errors);
                    break;
                case ObjectTypes.Report:
                    var report = Parse<ReportContent>(content);
                    ValidateReport(report, errors);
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
                if (question.Question.Id == Guid.Empty || question.Question.Version < 1)
                    errors.Add("Некорректная ссылка на вопрос в снимке.");
                if (question.Text == null) errors.Add("Пустая формулировка в снимке.");
                if (question.Materials == null || question.Materials.Length == 0)
                    errors.Add("В снимке вопроса нет материалов.");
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
                if (answer.Question.Id == Guid.Empty || answer.Question.Version < 1)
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
                        if (evidence.Material.Id == Guid.Empty || evidence.Material.Version < 1)
                            errors.Add("Некорректная ссылка на материал в доказательстве.");
                        if (evidence.Fragment == null) errors.Add("Не указан фрагмент доказательства.");
                        if (string.IsNullOrWhiteSpace(evidence.MaterialAuthorDid))
                            errors.Add("Не указан автор материала в доказательстве.");
                    }
            }
    }
}
