using System.Collections.Immutable;
using System.Text;
using System.Text.Json;

namespace GeoContext;

/// <summary>Подпись и проверка подписи информационных объектов.</summary>
public interface IObjectSignatureService
{
    /// <summary>DID ключа узла.</summary>
    string ServiceDid { get; }
    /// <summary>Подписывает каноническую версию от имени агента.</summary>
    /// <param name="signerDid">DID агента-подписанта.</param>
    /// <param name="payloadHash">Хеш канонической версии.</param>
    /// <param name="role">Роль подписи.</param>
    /// <param name="signedAt">Время подписи.</param>
    /// <returns>Подпись с криптографическими данными.</returns>
    SignatureRecord Sign(string signerDid, string payloadHash, string role, DateTimeOffset signedAt);
    /// <summary>Проверяет сохранённую подпись версии.</summary>
    /// <param name="payloadHash">Хеш версии.</param>
    /// <param name="signature">Подпись.</param>
    /// <returns>Истина при корректной подписи.</returns>
    bool Verify(string payloadHash, SignatureRecord signature);
}

/// <summary>Материал, переданный исполнителю для вопроса.</summary>
/// <param name="Material">Адрес версии.</param>
/// <param name="Title">Название.</param>
/// <param name="Kind">document или geojson.</param>
/// <param name="Text">Текст.</param>
/// <param name="GeoJson">GeoJSON.</param>
public sealed record RunnerMaterial(Address Material, string Title, string Kind, string? Text, JsonElement? GeoJson);

/// <summary>Утверждение-контекст, переданное исполнителю без результатов и доказательств.</summary>
/// <param name="Statement">Адрес версии утверждения.</param>
/// <param name="Title">Заголовок утверждения.</param>
/// <param name="Text">Содержание утверждения.</param>
public sealed record RunnerStatement(Address Statement, string Title, string Text);

/// <summary>Вопрос снимка, переданный исполнителю.</summary>
/// <param name="Question">Адрес версии вопроса.</param>
/// <param name="Text">Формулировка.</param>
/// <param name="Materials">Материалы вопроса.</param>
/// <param name="Statements">Утверждения-контексты вопроса.</param>
public sealed record RunnerQuestion(Address Question, string Text, ImmutableArray<RunnerMaterial> Materials,
    ImmutableArray<RunnerStatement> Statements = default);

/// <summary>Фрагмент доказательства, найденный исполнителем.</summary>
/// <param name="Material">Адрес версии материала.</param>
/// <param name="Fragment">Фрагмент.</param>
public sealed record RunnerEvidence(Address Material, string Fragment);

/// <summary>Ответ исполнителя по одному вопросу.</summary>
/// <param name="Status">Статус из формальной схемы.</param>
/// <param name="Confidence">Уверенность от 0 до 1.</param>
/// <param name="ConfidenceExplanation">Пояснение к уверенности.</param>
/// <param name="Answer">Текст ответа.</param>
/// <param name="Evidence">Доказательства.</param>
public sealed record RunnerAnswer(string Status, double Confidence, string ConfidenceExplanation, string Answer,
    ImmutableArray<RunnerEvidence> Evidence)
{
    /// <summary>Обмен с моделью, если ответ получен через LLM.</summary>
    public ModelExchange? Model { get; init; }
}

/// <summary>Результат выполнения запуска по снимку.</summary>
/// <param name="Answers">Ответы в порядке вопросов.</param>
public sealed record RunnerResult(ImmutableArray<RunnerAnswer> Answers);

/// <summary>Исполнитель запуска исследования. Реализация может быть заменена внешним агентом или LLM.</summary>
public interface IResearchRunner
{
    /// <summary>Выполняет снимок вопросов.</summary>
    /// <param name="questions">Вопросы и материалы снимка.</param>
    /// <param name="ct">Токен отмены.</param>
    /// <returns>Ответы по вопросам.</returns>
    RunnerResult Execute(IReadOnlyList<RunnerQuestion> questions, CancellationToken ct = default);

    /// <summary>Асинхронно выполняет снимок вопросов с доступом к владельцу для внешнего вызова.</summary>
    /// <param name="questions">Вопросы и материалы снимка.</param>
    /// <param name="ownerDid">DID владельца сеанса.</param>
    /// <param name="ct">Токен отмены.</param>
    /// <returns>Ответы по вопросам.</returns>
    Task<RunnerResult> ExecuteAsync(IReadOnlyList<RunnerQuestion> questions, string ownerDid,
        CancellationToken ct = default) => Task.FromResult(Execute(questions, ct));
}

/// <summary>Учебный детерминированный исполнитель: извлекает фрагменты из привязанных материалов без сети и LLM.</summary>
public sealed class DeterministicResearchRunner : IResearchRunner
{
    /// <inheritdoc/>
    public RunnerResult Execute(IReadOnlyList<RunnerQuestion> questions, CancellationToken ct = default)
    {
        var answers = ImmutableArray.CreateBuilder<RunnerAnswer>(questions.Count);
        foreach (var question in questions)
        {
            ct.ThrowIfCancellationRequested();
            var evidence = ImmutableArray.CreateBuilder<RunnerEvidence>();
            foreach (var material in question.Materials)
            {
                var fragment = Fragment(material);
                if (!string.IsNullOrWhiteSpace(fragment)) evidence.Add(new RunnerEvidence(material.Material, fragment));
            }
            if (evidence.Count == 0)
            {
                var statement = question.Statements.IsDefaultOrEmpty
                    ? null : question.Statements.FirstOrDefault(s => !string.IsNullOrWhiteSpace(s.Text));
                if (statement != null)
                {
                    var snippet = Trim(statement.Text, 280);
                    var title = string.IsNullOrWhiteSpace(statement.Title) ? "утверждению" : $"утверждению «{statement.Title}»";
                    answers.Add(new RunnerAnswer(ReportStatuses.Answered, 0.5,
                        "Уверенность 0.50: ответ построен по содержанию утверждения-контекста без собственных материалов вопроса (учебный исполнитель).",
                        $"По {title}: {snippet}", []));
                    continue;
                }
                answers.Add(new RunnerAnswer(ReportStatuses.InsufficientData, 0.2,
                    "Уверенность 0.2: в привязанных материалах и утверждениях-контекстах нет данных для ответа (учебный исполнитель).",
                    "В привязанных материалах и утверждениях-контекстах недостаточно данных для содержательного ответа.", []));
                continue;
            }
            var first = question.Materials.First(m => m.Material == evidence[0].Material);
            var text = $"По материалу «{first.Title}»: {evidence[0].Fragment}";
            var confidence = Math.Round(Math.Clamp(0.5 + 0.1 * Math.Min(evidence.Count, 3), 0, 0.9), 2);
            var contextNote = question.Statements.IsDefaultOrEmpty ? "" : $" и контекстных утверждений: {question.Statements.Length}";
            answers.Add(new RunnerAnswer(ReportStatuses.Answered, confidence,
                $"Уверенность {confidence:0.00}: ответ собран из {evidence.Count} привязанных материалов{contextNote} учебным детерминированным исполнителем.",
                text, evidence.ToImmutable()));
        }
        return new RunnerResult(answers.ToImmutable());
    }

    private static string Fragment(RunnerMaterial material)
    {
        if (!string.IsNullOrWhiteSpace(material.Text))
            return Trim(material.Text, 280);
        if (material.GeoJson is { ValueKind: JsonValueKind.Object } geo)
        {
            var type = geo.TryGetProperty("type", out var t) ? t.GetString() ?? "GeoJSON" : "GeoJSON";
            var features = geo.TryGetProperty("features", out var f) && f.ValueKind == JsonValueKind.Array
                ? f.GetArrayLength() : 0;
            return $"{material.Title}: {type}, объектов: {features}.";
        }
        return "";
    }

    private static string Trim(string value, int max)
    {
        var compact = value.Trim().Replace("\r", " ").Replace("\n", " ");
        return compact.Length <= max ? compact : compact[..max] + "…";
    }
}

/// <summary>Исполняет операцию с идемпотентностью по ключу владельца и операции.</summary>
public sealed class IdempotencyService(IFoundationStore store)
{
    /// <summary>Проверяет и при необходимости воспроизводит результат операции.</summary>
    /// <typeparam name="T">Тип результата.</typeparam>
    /// <param name="owner">DID владельца.</param>
    /// <param name="operation">Стабильное имя операции вместе с параметрами адреса.</param>
    /// <param name="key">Заголовок Idempotency-Key.</param>
    /// <param name="request">Тело запроса для вычисления хеша.</param>
    /// <param name="statusCode">HTTP-статус успешного создания.</param>
    /// <param name="action">Действие, возвращающее результат и Location.</param>
    /// <returns>Результат и признак повтора.</returns>
    public IdempotentResult<T> Execute<T>(string owner, string operation, string? key, object? request,
        int statusCode, Func<(T Value, string? Location)> action)
    {
        if (string.IsNullOrWhiteSpace(key) || key.Length > 200)
            throw FoundationException.BadRequest("Требуется заголовок Idempotency-Key длиной до 200 символов.");
        var hash = RequestHash(request);
        var existing = store.FindIdempotency(owner, operation, key);
        if (existing != null)
        {
            if (existing.RequestHash != hash)
                throw FoundationException.Conflict("Ключ идемпотентности уже использован с другим телом запроса.");
            var replayed = JsonSerializer.Deserialize<T>(existing.ResponseBody, FoundationJson.Options) ??
                           throw FoundationException.Conflict("Не удалось восстановить результат повтора.");
            return new IdempotentResult<T>(replayed, existing.Location, existing.StatusCode, true);
        }
        var (value, location) = action();
        var body = JsonSerializer.Serialize(value, FoundationJson.Options);
        store.SaveIdempotency(new IdempotencyRecord(owner, operation, key, hash, statusCode, body, location,
            DateTimeOffset.UtcNow));
        return new IdempotentResult<T>(value, location, statusCode, false);
    }

    private static string RequestHash(object? request)
    {
        if (request == null) return CanonicalJson.Hash("null");
        var element = JsonSerializer.SerializeToElement(request, FoundationJson.Options);
        return CanonicalJson.Hash(CanonicalJson.Encode(element));
    }
}

/// <summary>Результат идемпотентного выполнения.</summary>
/// <typeparam name="T">Тип значения.</typeparam>
/// <param name="Value">Значение.</param>
/// <param name="Location">Заголовок Location.</param>
/// <param name="StatusCode">HTTP-статус.</param>
/// <param name="Replayed">Результат воспроизведён из сохранённой записи.</param>
public sealed record IdempotentResult<T>(T Value, string? Location, int StatusCode, bool Replayed);
