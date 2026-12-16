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
