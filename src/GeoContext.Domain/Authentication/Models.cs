namespace GeoContext;

/// <summary>Ответ агента до проверки.</summary>
/// <param name="AgentDid">Заявленный DID агента.</param>
/// <param name="Timestamp">Время подписи в секундах Unix.</param>
/// <param name="Nonce">Одноразовое значение.</param>
/// <param name="Signature">Подпись P1363 в Base64.</param>
/// <param name="Payload">Подписанное содержимое в Base64.</param>
public record Assertion(string AgentDid, long Timestamp, string Nonce, string Signature, string Payload);
/// <summary>Проверенное подтверждение для обмена.</summary>
/// <param name="Subject">Проверенный DID владельца.</param>
/// <param name="Nonce">Одноразовое значение.</param>
/// <param name="Expires">Исключающая граница срока в секундах Unix.</param>
public record Verified(string Subject, string Nonce, long Expires);
/// <summary>Серверная сессия.</summary>
/// <param name="Id">Внутренний идентификатор записи.</param>
/// <param name="Subject">Проверенный DID владельца.</param>
/// <param name="Expires">Исключающая граница срока в секундах Unix.</param>
public record Ticket(string Id, string Subject, long Expires);
/// <summary>Погашенный идентификатор в области DID.</summary>
/// <param name="Id">Внутренний идентификатор записи.</param>
/// <param name="Expires">Исключающая граница срока в секундах Unix.</param>
public record UsedNonce(string Id, long Expires);
/// <summary>Привязка попытки к браузеру.</summary>
/// <param name="Id">Внутренний идентификатор записи.</param>
/// <param name="Expires">Исключающая граница срока в секундах Unix.</param>
public record LoginAttempt(string Id, long Expires);
/// <summary>Попытка входа VIEWER-ASSERTION/2, привязанная к браузеру, агенту, сервису и callback.</summary>
/// <param name="Id">SHA-256 значения state в hex.</param>
/// <param name="BrowserHash">SHA-256 секрета cookie браузера в hex.</param>
/// <param name="AgentOrigin">Нормализованный HTTPS-origin выбранного агента.</param>
/// <param name="ExpectedAgentDid">Заранее подтверждённый DID агента.</param>
/// <param name="ServiceDid">DID сервиса Геоконтекст.</param>
/// <param name="Callback">Точный адрес возврата кабинета.</param>
/// <param name="ExchangePath">Точный путь обмена утверждения.</param>
/// <param name="ChallengeHash">SHA-256 значения challenge в hex.</param>
/// <param name="RequestHash">SHA-256 исходных байтов подписанного запроса в hex.</param>
/// <param name="RequestExpires">Срок действия запроса запуска в секундах Unix.</param>
/// <param name="Expires">Исключающая граница срока попытки в секундах Unix.</param>
public record LoginAttemptV2(
    string Id, string BrowserHash, string AgentOrigin, string ExpectedAgentDid,
    string ServiceDid, string Callback, string ExchangePath, string ChallengeHash,
    string RequestHash, long RequestExpires, long Expires);
/// <summary>Проверенное утверждение VIEWER-ASSERTION/2 для атомарного погашения.</summary>
/// <param name="Subject">Проверенный DID владельца, равный DID агента.</param>
/// <param name="AgentDid">DID агента-подписанта.</param>
/// <param name="Nonce">Одноразовое значение утверждения.</param>
/// <param name="Expires">Исключающая граница срока утверждения в секундах Unix.</param>
/// <param name="ServiceDid">DID сервиса из утверждения.</param>
/// <param name="Callback">Адрес возврата из утверждения.</param>
/// <param name="ExchangePath">Путь обмена из утверждения.</param>
/// <param name="RequestHash">Хеш исходного запроса запуска.</param>
/// <param name="RequestExpires">Срок исходного запроса запуска.</param>
/// <param name="ChallengeHash">SHA-256 значения challenge в hex.</param>
public record VerifiedV2(
    string Subject, string AgentDid, string Nonce, long Expires,
    string ServiceDid, string Callback, string ExchangePath,
    string RequestHash, long RequestExpires, string ChallengeHash);
