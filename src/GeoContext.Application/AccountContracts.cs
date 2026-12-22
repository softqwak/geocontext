namespace GeoContext;

/// <summary>Денежный лимит в конфигурации RAG.</summary>
/// <param name="Amount">Сумма лимита.</param>
/// <param name="Currency">Трёхбуквенный код валюты.</param>
public sealed record AccountMoneyLimit(decimal Amount, string Currency);

/// <summary>Денежный лимит из запроса обновления RAG.</summary>
public sealed class AccountMoneyLimitInput
{
    /// <summary>Сумма лимита.</summary>
    public decimal? Amount { get; set; }
    /// <summary>Трёхбуквенный код валюты.</summary>
    public string? Currency { get; set; }
}

/// <summary>Сохранённая конфигурация RAG для личного кабинета.</summary>
/// <param name="Version">Версия конфигурации.</param>
/// <param name="Enabled">Признак включения RAG.</param>
/// <param name="SearchMode">Режим поиска: fulltext или semantic.</param>
/// <param name="TopK">Максимальное число фрагментов.</param>
/// <param name="Threshold">Порог сходства от нуля до единицы.</param>
/// <param name="ChunkSize">Целевой размер фрагмента в токенах.</param>
/// <param name="ChunkOverlap">Перекрытие фрагментов.</param>
/// <param name="EmbeddingModel">Модель индексации.</param>
/// <param name="GenerationModel">Модель генерации.</param>
/// <param name="Provider">Идентификатор поставщика модели.</param>
/// <param name="MonthlyLimit">Необязательный месячный лимит.</param>
/// <param name="OnLimit">Поведение при достижении лимита: block или degrade.</param>
/// <param name="UpdatedAt">Время последнего изменения.</param>
public sealed record AccountRagConfig(
    int Version,
    bool Enabled,
    string SearchMode,
    int TopK,
    double Threshold,
    int ChunkSize,
    int ChunkOverlap,
    string EmbeddingModel,
    string GenerationModel,
    string Provider,
    AccountMoneyLimit? MonthlyLimit,
    string OnLimit,
    DateTimeOffset UpdatedAt);

/// <summary>Запрос обновления конфигурации RAG.</summary>
public sealed class RagConfigUpdate
{
    /// <summary>Ожидаемая версия конфигурации.</summary>
    public int? Version { get; set; }
    /// <summary>Признак включения RAG.</summary>
    public bool? Enabled { get; set; }
    /// <summary>Режим поиска.</summary>
    public string? SearchMode { get; set; }
    /// <summary>Максимальное число фрагментов.</summary>
    public int? TopK { get; set; }
    /// <summary>Порог сходства.</summary>
    public double? Threshold { get; set; }
    /// <summary>Размер фрагмента.</summary>
    public int? ChunkSize { get; set; }
    /// <summary>Перекрытие фрагментов.</summary>
    public int? ChunkOverlap { get; set; }
    /// <summary>Модель индексации.</summary>
    public string? EmbeddingModel { get; set; }
    /// <summary>Модель генерации.</summary>
    public string? GenerationModel { get; set; }
    /// <summary>Поставщик модели.</summary>
    public string? Provider { get; set; }
    /// <summary>Месячный лимит или null.</summary>
    public AccountMoneyLimitInput? MonthlyLimit { get; set; }
    /// <summary>Поведение при достижении лимита.</summary>
    public string? OnLimit { get; set; }
}

/// <summary>Результат сохранения конфигурации RAG.</summary>
/// <param name="Config">Сохранённая конфигурация.</param>
/// <param name="EffectiveForNewRuns">Изменённые поля, действующие для новых запусков.</param>
/// <param name="ReindexRequired">Нужна ли переиндексация.</param>
/// <param name="ReindexReason">Причина переиндексации или null.</param>
public sealed record AccountRagUpdateResult(
    AccountRagConfig Config,
    IReadOnlyList<string> EffectiveForNewRuns,
    bool ReindexRequired,
    string? ReindexReason);

/// <summary>Период личной статистики.</summary>
/// <param name="Kind">period: 7d, 30d или all.</param>
/// <param name="From">Начало периода или null для all.</param>
/// <param name="To">Конец периода.</param>
/// <param name="Timezone">Часовой пояс пользователя.</param>
public sealed record StatsPeriod(string Kind, DateTimeOffset? From, DateTimeOffset To, string Timezone);

/// <summary>Сводка по исследованиям.</summary>
/// <param name="Created">Число созданных исследований.</param>
/// <param name="RecordBytes">Объём записей исследований.</param>
public sealed record StatsStudies(int Created, long RecordBytes);

/// <summary>Сводка по загруженным файлам.</summary>
/// <param name="Uploaded">Число загруженных материалов.</param>
/// <param name="Bytes">Объём материалов.</param>
public sealed record StatsFiles(int Uploaded, long Bytes);

/// <summary>Сводка по запускам исследований.</summary>
/// <param name="Total">Всего завершённых запусков.</param>
/// <param name="Succeeded">Успешные запуски.</param>
/// <param name="Failed">Неуспешные запуски.</param>
public sealed record StatsRuns(int Total, int Succeeded, int Failed);

/// <summary>Сводка по отчётам.</summary>
/// <param name="Completed">Число сформированных отчётов.</param>
public sealed record StatsReports(int Completed);

/// <summary>Оценка стоимости LLM.</summary>
/// <param name="Amount">Сумма оценки.</param>
/// <param name="Currency">Код валюты.</param>
/// <param name="TariffPeriod">Тарифный период.</param>
/// <param name="Estimated">Признак оценки.</param>
public sealed record StatsCostEstimate(decimal Amount, string Currency, string TariffPeriod, bool Estimated = true);

/// <summary>Сводка использования LLM.</summary>
/// <param name="Requests">Число запросов.</param>
/// <param name="InputTokens">Входные токены.</param>
/// <param name="OutputTokens">Выходные токены.</param>
/// <param name="EstimatedCost">Оценка стоимости или null.</param>
public sealed record StatsLlm(int Requests, int InputTokens, int OutputTokens, StatsCostEstimate? EstimatedCost);

/// <summary>Дневная активность владельца.</summary>
/// <param name="Date">Дата в часовом поясе пользователя.</param>
/// <param name="Studies">Созданные исследования.</param>
/// <param name="RecordBytes">Объём записей исследований.</param>
/// <param name="Files">Загруженные файлы.</param>
/// <param name="FileBytes">Объём загруженных файлов.</param>
/// <param name="RunsSucceeded">Успешные запуски.</param>
/// <param name="RunsFailed">Неуспешные запуски.</param>
/// <param name="Reports">Сформированные отчёты.</param>
/// <param name="LlmRequests">Запросы к LLM.</param>
/// <param name="InputTokens">Входные токены.</param>
/// <param name="OutputTokens">Выходные токены.</param>
public sealed record StatsActivityDay(
    string Date,
    int Studies,
    long RecordBytes,
    int Files,
    long FileBytes,
    int RunsSucceeded,
    int RunsFailed,
    int Reports,
    int LlmRequests,
    int InputTokens,
    int OutputTokens);

/// <summary>Ссылка на версию материала в ошибке статистики.</summary>
/// <param name="Id">Идентификатор материала.</param>
/// <param name="Version">Номер версии.</param>
public sealed record StatsMaterialRef(string Id, int Version);

/// <summary>Ошибка запуска или индексации в личной статистике.</summary>
/// <param name="Id">Идентификатор ошибки.</param>
/// <param name="Kind">Вид ошибки: run или indexing.</param>
/// <param name="Title">Заголовок ошибки.</param>
/// <param name="OccurredAt">Время события.</param>
/// <param name="Code">Код ошибки.</param>
/// <param name="ResearchId">Идентификатор исследования или null.</param>
/// <param name="RunId">Идентификатор запуска или null.</param>
/// <param name="Material">Ссылка на материал или null.</param>
public sealed record StatsError(
    string Id,
    string Kind,
    string Title,
    DateTimeOffset OccurredAt,
    string Code,
    string? ResearchId,
    string? RunId,
    StatsMaterialRef? Material);

/// <summary>Персональная статистика текущего агента.</summary>
/// <param name="Period">Период.</param>
/// <param name="GeneratedAt">Время формирования ответа.</param>
/// <param name="Studies">Исследования.</param>
/// <param name="Files">Файлы.</param>
/// <param name="Runs">Запуски.</param>
/// <param name="Reports">Отчёты.</param>
/// <param name="Llm">Использование LLM.</param>
/// <param name="Activity">Активность по дням.</param>
/// <param name="Errors">Ошибки.</param>
public sealed record PersonalStats(
    StatsPeriod Period,
    DateTimeOffset GeneratedAt,
    StatsStudies Studies,
    StatsFiles Files,
    StatsRuns Runs,
    StatsReports Reports,
    StatsLlm Llm,
    IReadOnlyList<StatsActivityDay> Activity,
    IReadOnlyList<StatsError> Errors);

/// <summary>Описание поставщика моделей для личного кабинета.</summary>
/// <param name="Id">Идентификатор поставщика.</param>
/// <param name="Name">Отображаемое имя.</param>
/// <param name="Kind">Вид: local или external.</param>
/// <param name="Models">Доступные модели.</param>
public sealed record AccountLlmProvider(string Id, string Name, string Kind, string[] Models);

/// <summary>Состояние сохранённого ключа LLM без раскрытия секрета.</summary>
/// <param name="Configured">Задан ли ключ.</param>
/// <param name="Provider">Поставщик или null.</param>
/// <param name="Model">Модель или null.</param>
/// <param name="UpdatedAt">Время изменения или null.</param>
public sealed record AccountLlmKeyStatus(bool Configured, string? Provider, string? Model, DateTimeOffset? UpdatedAt);

/// <summary>Запрос сохранения ключа LLM.</summary>
public sealed class LlmKeyUpdate
{
    /// <summary>Идентификатор внешнего поставщика.</summary>
    public string? Provider { get; set; }
    /// <summary>Модель или null для модели по умолчанию.</summary>
    public string? Model { get; set; }
    /// <summary>API-ключ; write-only, не возвращается и не журналируется.</summary>
    public string? ApiKey { get; set; }
}

/// <summary>Защищённое хранилище ключа внешнего LLM.</summary>
public interface ILlmKeyStore
{
    /// <summary>Возвращает состояние ключа без секрета.</summary>
    /// <returns>Метаданные ключа.</returns>
    AccountLlmKeyStatus GetStatus();

    /// <summary>Расшифровывает текущий ключ только для внутреннего вызова RAG.</summary>
    /// <returns>Ключ либо null.</returns>
    string? GetSecret();

    /// <summary>Шифрует и сохраняет ключ вместе с метаданными.</summary>
    /// <param name="provider">Идентификатор поставщика.</param>
    /// <param name="model">Модель или null.</param>
    /// <param name="apiKey">Секретное значение ключа.</param>
    /// <param name="updatedAt">Время изменения.</param>
    /// <param name="actorDid">DID владельца.</param>
    void Save(string provider, string? model, string apiKey, DateTimeOffset updatedAt, string actorDid);

    /// <summary>Удаляет сохранённый ключ.</summary>
    void Delete();
}

/// <summary>Сохранённое служебное значение личного кабинета.</summary>
/// <param name="Key">Ключ настройки.</param>
/// <param name="Version">Версия настройки.</param>
/// <param name="Body">JSON-тело настройки.</param>
/// <param name="UpdatedAt">Время изменения.</param>
public sealed record StoredAccountSetting(string Key, int Version, string Body, DateTimeOffset UpdatedAt);

/// <summary>Хранилище настроек личного кабинета в geo.db.</summary>
public interface IAccountSettingsStore
{
    /// <summary>Читает настройку по ключу.</summary>
    /// <param name="key">Ключ настройки.</param>
    /// <returns>Настройка либо null.</returns>
    StoredAccountSetting? Get(string key);

    /// <summary>Создаёт или заменяет настройку.</summary>
    /// <param name="setting">Новое значение.</param>
    void Save(StoredAccountSetting setting);

    /// <summary>Удаляет настройку по ключу.</summary>
    /// <param name="key">Ключ настройки.</param>
    void Delete(string key);
}
