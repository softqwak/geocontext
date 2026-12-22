using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace GeoContext;

/// <summary>
/// Проверяет и формирует сообщения протокола <c>VIEWER-ASSERTION/2</c>:
/// подписанный запрос запуска, каноническое утверждение и строгие конверты JSON.
/// </summary>
/// <remarks>
/// Канонические тела — UTF-8 без BOM и завершающего LF, строки разделены LF.
/// Подпись — ECDSA P-256/SHA-256 в формате P1363 Base64 по строке
/// <c>POST\nпуть\nsha256hex(исходные байты тела)\ntimestamp\nnonce</c>.
/// </remarks>
public static class ViewerV2
{
    /// <summary>Первая строка канонического тела запроса запуска.</summary>
    public const string RequestVersionLine = "VIEWER-REQUEST/2";
    /// <summary>Назначение подписи запроса запуска.</summary>
    public const string RequestPurpose = "viewer-launch-request/2";
    /// <summary>Первая строка канонического тела утверждения.</summary>
    public const string AssertionVersionLine = "VIEWER-ASSERTION/2";
    /// <summary>Назначение подписи утверждения, отличное от запроса запуска.</summary>
    public const string AssertionPurpose = "viewer-assertion/2";
    /// <summary>Путь приёма запроса запуска на стороне агента.</summary>
    public const string LaunchEndpointPath = "/api/viewer/v2/request";
    /// <summary>Путь обмена утверждения на стороне сервиса.</summary>
    public const string ExchangePath = "/api/geocontext/viewer/session";
    /// <summary>Максимальный размер JSON-конверта и канонического тела, байт.</summary>
    public const int MaxEnvelopeBytes = 8192;
    /// <summary>Максимальный срок действия запроса запуска, секунды.</summary>
    public const int MaxRequestTtlSeconds = 300;
    /// <summary>Максимальный срок действия утверждения, секунды.</summary>
    public const int MaxAssertionTtlSeconds = 60;
    /// <summary>Допустимое окно часов по умолчанию, секунды.</summary>
    public const int DefaultClockSkewSeconds = 60;

    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private static readonly string[] AssertionFields = ["version", "agentDid", "timestamp", "nonce", "signature", "payload"];

    /// <summary>Кодирует байты в Base64Url без заполнения.</summary>
    /// <param name="data">Исходные байты.</param>
    /// <returns>Строка Base64Url.</returns>
    public static string Base64UrlEncode(byte[] data) =>
        Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>Строго декодирует Base64Url без заполнения и неканонических хвостов.</summary>
    /// <param name="value">Строка Base64Url.</param>
    /// <param name="bytes">Декодированные байты.</param>
    /// <returns>Истина при корректной записи.</returns>
    public static bool TryDecodeBase64Url(string? value, out byte[] bytes)
    {
        bytes = [];
        if (string.IsNullOrEmpty(value)) return false;
        foreach (var c in value)
        {
            var ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '-' || c == '_';
            if (!ok) return false;
        }
        var padded = value.Replace('-', '+').Replace('_', '/');
        padded = (padded.Length % 4) switch
        {
            0 => padded,
            2 => padded + "==",
            3 => padded + "=",
            _ => string.Empty
        };
        if (padded.Length == 0) return false;
        try { bytes = Convert.FromBase64String(padded); }
        catch (FormatException) { bytes = []; return false; }
        if (!string.Equals(Base64UrlEncode(bytes), value, StringComparison.Ordinal))
        {
            bytes = [];
            return false;
        }
        return true;
    }

    /// <summary>Проверяет state/challenge: 32 случайных байта в Base64Url без заполнения.</summary>
    /// <param name="value">Проверяемое значение.</param>
    /// <returns>Истина для 43 символов канонического Base64Url.</returns>
    public static bool IsValidStateOrChallenge(string? value) =>
        value is { Length: 43 } && TryDecodeBase64Url(value, out var bytes) && bytes.Length == 32;

    /// <summary>Проверяет nonce: 32 hex-символа в нижнем регистре.</summary>
    /// <param name="value">Проверяемое значение.</param>
    /// <returns>Истина для корректного nonce.</returns>
    public static bool IsValidNonce(string? value)
    {
        if (value is not { Length: 32 }) return false;
        foreach (var c in value)
            if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) return false;
        return true;
    }

    /// <summary>Проверяет точный HTTPS callback с путём <c>/auth/callback</c>.</summary>
    /// <param name="value">Проверяемый адрес.</param>
    /// <returns>Истина для допустимого адреса возврата.</returns>
    public static bool IsValidCallbackUrl(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 2000) return false;
        if (value.Contains('\r') || value.Contains('\n') || value.Contains('*') || value.Contains('?') || value.Contains('#') ||
            value.Any(char.IsWhiteSpace) || value.Contains('@')) return false;
        if (!value.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return false;
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)) return false;
        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) ||
            !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment) ||
            string.IsNullOrWhiteSpace(uri.Host) || uri.Host.Contains('*')) return false;
        if (!string.Equals(uri.AbsolutePath, "/auth/callback", StringComparison.Ordinal)) return false;
        return string.Equals(value, $"https://{uri.Authority}/auth/callback", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Проверяет путь обмена: начинается с <c>/</c> и не содержит query, fragment и управляющих символов.</summary>
    /// <param name="value">Проверяемый путь.</param>
    /// <returns>Истина для допустимого пути.</returns>
    public static bool IsValidExchangePath(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 2000 || value.Length <= 1 || value[0] != '/') return false;
        if (value.Contains('?') || value.Contains('#') || value.Contains('\r') || value.Contains('\n') ||
            value.Contains('\\') || value.Contains('*')) return false;
        foreach (var c in value)
            if (char.IsControl(c) || char.IsWhiteSpace(c)) return false;
        return true;
    }

    /// <summary>Вычисляет SHA-256 в нижнем hex.</summary>
    /// <param name="data">Исходные байты.</param>
    /// <returns>64 hex-символа.</returns>
    public static string Sha256Hex(byte[] data) => Convert.ToHexStringLower(SHA256.HashData(data));

    /// <summary>Формирует случайное значение из 32 байт в каноническом Base64Url.</summary>
    /// <returns>43 символа Base64Url.</returns>
    public static string NewState() => Base64UrlEncode(RandomNumberGenerator.GetBytes(32));

    /// <summary>Создаёт каноническое тело запроса запуска.</summary>
    /// <param name="serviceDid">DID сервиса.</param>
    /// <param name="agentDid">DID агента.</param>
    /// <param name="callbackUrl">Точный адрес возврата.</param>
    /// <param name="state">Значение state.</param>
    /// <param name="challenge">Значение challenge.</param>
    /// <param name="exchangePath">Путь обмена.</param>
    /// <param name="expires">Срок действия запроса в секундах Unix.</param>
    /// <returns>UTF-8 байты канонического тела.</returns>
    public static byte[] BuildLaunchRequestPayload(string serviceDid, string agentDid, string callbackUrl,
        string state, string challenge, string exchangePath, long expires) =>
        StrictUtf8.GetBytes(string.Join('\n',
            RequestVersionLine,
            "purpose=" + RequestPurpose,
            "serviceDid=" + serviceDid,
            "agentDid=" + agentDid,
            "callback=" + callbackUrl,
            "state=" + state,
            "challenge=" + challenge,
            "exchangePath=" + exchangePath,
            "expires=" + expires.ToString(CultureInfo.InvariantCulture)));

    /// <summary>Создаёт каноническое тело утверждения.</summary>
    /// <param name="serviceDid">DID сервиса.</param>
    /// <param name="agentDid">DID агента и владельца.</param>
    /// <param name="callbackUrl">Точный адрес возврата.</param>
    /// <param name="state">Значение state.</param>
    /// <param name="challenge">Значение challenge.</param>
    /// <param name="exchangePath">Путь обмена.</param>
    /// <param name="requestHash">SHA-256 исходных байтов запроса запуска.</param>
    /// <param name="requestExpires">Срок исходного запроса запуска.</param>
    /// <param name="expires">Срок утверждения в секундах Unix.</param>
    /// <returns>UTF-8 байты канонического тела.</returns>
    public static byte[] BuildAssertionPayload(string serviceDid, string agentDid, string callbackUrl,
        string state, string challenge, string exchangePath, string requestHash, long requestExpires, long expires) =>
        StrictUtf8.GetBytes(string.Join('\n',
            AssertionVersionLine,
            "purpose=" + AssertionPurpose,
            "aud=" + serviceDid,
            "serviceDid=" + serviceDid,
            "subject=" + agentDid,
            "agentDid=" + agentDid,
            "callback=" + callbackUrl,
            "state=" + state,
            "challenge=" + challenge,
            "exchangePath=" + exchangePath,
            "requestHash=" + requestHash,
            "requestExpires=" + requestExpires.ToString(CultureInfo.InvariantCulture),
            "principalPresent=true",
            "principalType=person",
            "expires=" + expires.ToString(CultureInfo.InvariantCulture)));

    /// <summary>Формирует каноническую строку подписи запроса запуска.</summary>
    /// <param name="payloadBytes">Исходные байты тела запроса.</param>
    /// <param name="timestamp">Время подписи в секундах Unix.</param>
    /// <param name="nonce">Одноразовое значение.</param>
    /// <returns>Каноническая строка.</returns>
    public static string BuildLaunchSignatureCanonical(byte[] payloadBytes, long timestamp, string nonce) =>
        string.Join('\n', "POST", LaunchEndpointPath, Sha256Hex(payloadBytes),
            timestamp.ToString(CultureInfo.InvariantCulture), nonce);

    /// <summary>Формирует каноническую строку подписи утверждения.</summary>
    /// <param name="payloadBytes">Исходные байты тела утверждения.</param>
    /// <param name="exchangePath">Путь обмена из утверждения.</param>
    /// <param name="timestamp">Время подписи в секундах Unix.</param>
    /// <param name="nonce">Одноразовое значение.</param>
    /// <returns>Каноническая строка.</returns>
    public static string BuildAssertionSignatureCanonical(byte[] payloadBytes, string exchangePath, long timestamp,
        string nonce) =>
        string.Join('\n', "POST", exchangePath, Sha256Hex(payloadBytes),
            timestamp.ToString(CultureInfo.InvariantCulture), nonce);

    /// <summary>Формирует JSON-конверт подписанного запроса запуска для query-параметра <c>req</c>.</summary>
    /// <param name="serviceDid">DID сервиса.</param>
    /// <param name="agentDid">DID агента.</param>
    /// <param name="callbackUrl">Точный callback.</param>
    /// <param name="state">Значение state.</param>
    /// <param name="challenge">Значение challenge.</param>
    /// <param name="exchangePath">Путь обмена.</param>
    /// <param name="timestamp">Время подписи в секундах Unix.</param>
    /// <param name="nonce">Одноразовое значение.</param>
    /// <param name="expires">Срок запроса запуска.</param>
    /// <param name="signer">Подписывающий ключ сервиса.</param>
    /// <returns>UTF-8 байты JSON-конверта.</returns>
    public static byte[] BuildLaunchRequestEnvelope(string serviceDid, string agentDid, string callbackUrl,
        string state, string challenge, string exchangePath, long timestamp, string nonce, long expires,
        ECDsa signer)
    {
        var payload = BuildLaunchRequestPayload(serviceDid, agentDid, callbackUrl, state, challenge, exchangePath, expires);
        var canonical = BuildLaunchSignatureCanonical(payload, timestamp, nonce);
        var signature = signer.SignData(StrictUtf8.GetBytes(canonical), HashAlgorithmName.SHA256,
            DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        return JsonSerializer.SerializeToUtf8Bytes(new
        {
            serviceDid,
            timestamp,
            nonce,
            signature = Convert.ToBase64String(signature),
            payload = Convert.ToBase64String(payload)
        });
    }

    /// <summary>Проверяет утверждение /2 и все привязки к сохранённой попытке входа.</summary>
    /// <param name="assertionJson">Исходные байты JSON-конверта утверждения.</param>
    /// <param name="attempt">Сохранённая попытка входа.</param>
    /// <param name="expectedState">Значение state из тела обмена.</param>
    /// <param name="now">Текущее время в секундах Unix.</param>
    /// <param name="clockSkewSeconds">Допустимое отклонение часов.</param>
    /// <param name="assertionTtlSeconds">Максимальный срок утверждения.</param>
    /// <param name="proof">Проверенные поля либо null.</param>
    /// <param name="error">Код причины отказа.</param>
    /// <returns>Истина при успешной проверке.</returns>
    public static bool TryVerifyAssertion(byte[] assertionJson, LoginAttemptV2 attempt, string expectedState,
        long now, int clockSkewSeconds, int assertionTtlSeconds, out VerifiedV2? proof, out string error)
    {
        proof = null;
        error = string.Empty;
        if (!TryParseAssertionEnvelope(assertionJson, out var envelope, out error) || envelope is null)
            return false;
        if (!TryParseAssertionPayload(envelope.PayloadBytes, out var payload, out error) || payload is null)
            return false;
        if (!string.Equals(envelope.AgentDid, payload.AgentDid, StringComparison.Ordinal))
        {
            error = "agent_did_mismatch";
            return false;
        }
        using var key = Viewer.TryImportDid(payload.AgentDid);
        if (key is null)
        {
            error = "invalid_agent_did";
            return false;
        }
        if (!string.Equals(payload.Subject, payload.AgentDid, StringComparison.Ordinal))
        {
            error = "subject_mismatch";
            return false;
        }
        if (!string.Equals(payload.AgentDid, attempt.ExpectedAgentDid, StringComparison.Ordinal) ||
            !string.Equals(payload.Aud, attempt.ServiceDid, StringComparison.Ordinal) ||
            !string.Equals(payload.ServiceDid, attempt.ServiceDid, StringComparison.Ordinal) ||
            !string.Equals(payload.Callback, attempt.Callback, StringComparison.Ordinal) ||
            !string.Equals(payload.ExchangePath, attempt.ExchangePath, StringComparison.Ordinal) ||
            !string.Equals(payload.RequestHash, attempt.RequestHash, StringComparison.Ordinal) ||
            payload.RequestExpires != attempt.RequestExpires ||
            !string.Equals(payload.State, expectedState, StringComparison.Ordinal) ||
            !ViewerV2.IsValidStateOrChallenge(payload.State) ||
            !ViewerV2.IsValidStateOrChallenge(payload.Challenge) ||
            Store.Digest(payload.State) != attempt.Id ||
            Store.Digest(payload.Challenge) != attempt.ChallengeHash)
        {
            error = "assertion_binding_mismatch";
            return false;
        }
        if (!payload.PrincipalPresent || !string.Equals(payload.PrincipalType, "person", StringComparison.Ordinal))
        {
            error = "principal_mismatch";
            return false;
        }
        if (!IsValidNonce(envelope.Nonce))
        {
            error = "invalid_nonce";
            return false;
        }
        if (Math.Abs(envelope.Timestamp - now) > clockSkewSeconds)
        {
            error = "timestamp_out_of_window";
            return false;
        }
        if (payload.Expires <= now || payload.Expires <= envelope.Timestamp ||
            payload.Expires > envelope.Timestamp + assertionTtlSeconds)
        {
            error = "invalid_assertion_expiry";
            return false;
        }
        try
        {
            var canonical = BuildAssertionSignatureCanonical(envelope.PayloadBytes, payload.ExchangePath,
                envelope.Timestamp, envelope.Nonce);
            var signature = Convert.FromBase64String(envelope.Signature);
            if (!key.VerifyData(StrictUtf8.GetBytes(canonical), signature, HashAlgorithmName.SHA256,
                    DSASignatureFormat.IeeeP1363FixedFieldConcatenation))
            {
                error = "invalid_signature";
                return false;
            }
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException or ArgumentException)
        {
            error = "invalid_signature";
            return false;
        }
        proof = new VerifiedV2(payload.AgentDid, payload.AgentDid, envelope.Nonce, payload.Expires,
            payload.ServiceDid, payload.Callback, payload.ExchangePath, payload.RequestHash,
            payload.RequestExpires, Store.Digest(payload.Challenge));
        return true;
    }

    /// <summary>Строит проверенное утверждение для тестов и внутренних проверок.</summary>
    /// <param name="serviceDid">DID сервиса.</param>
    /// <param name="agentDid">DID агента.</param>
    /// <param name="callbackUrl">Точный callback.</param>
    /// <param name="state">Значение state.</param>
    /// <param name="challenge">Значение challenge.</param>
    /// <param name="exchangePath">Путь обмена.</param>
    /// <param name="requestPayload">Исходные байты запроса запуска.</param>
    /// <param name="requestExpires">Срок запроса запуска.</param>
    /// <param name="timestamp">Время подписи утверждения.</param>
    /// <param name="nonce">Одноразовое значение.</param>
    /// <param name="expires">Срок утверждения.</param>
    /// <param name="signer">Ключ агента.</param>
    /// <returns>UTF-8 байты JSON-конверта утверждения.</returns>
    public static byte[] BuildAssertionEnvelope(string serviceDid, string agentDid, string callbackUrl,
        string state, string challenge, string exchangePath, byte[] requestPayload, long requestExpires,
        long timestamp, string nonce, long expires, ECDsa signer)
    {
        var requestHash = Sha256Hex(requestPayload);
        var payload = BuildAssertionPayload(serviceDid, agentDid, callbackUrl, state, challenge, exchangePath,
            requestHash, requestExpires, expires);
        var canonical = BuildAssertionSignatureCanonical(payload, exchangePath, timestamp, nonce);
        var signature = signer.SignData(StrictUtf8.GetBytes(canonical), HashAlgorithmName.SHA256,
            DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        return JsonSerializer.SerializeToUtf8Bytes(new
        {
            version = 2,
            agentDid,
            timestamp,
            nonce,
            signature = Convert.ToBase64String(signature),
            payload = Convert.ToBase64String(payload)
        });
    }

    private static bool TryParseAssertionEnvelope(byte[] jsonBytes, out ParsedEnvelope? envelope, out string error)
    {
        envelope = null;
        error = string.Empty;
        if (jsonBytes.Length == 0 || jsonBytes.Length > MaxEnvelopeBytes)
        {
            error = "envelope_size";
            return false;
        }
        if (jsonBytes.Length >= 3 && jsonBytes[0] == 0xEF && jsonBytes[1] == 0xBB && jsonBytes[2] == 0xBF)
        {
            error = "utf8_bom";
            return false;
        }
        try
        {
            using var doc = JsonDocument.Parse(jsonBytes, new JsonDocumentOptions
            {
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow
            });
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                error = "invalid_envelope";
                return false;
            }
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var values = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
            foreach (var property in doc.RootElement.EnumerateObject())
            {
                if (!AssertionFields.Contains(property.Name, StringComparer.Ordinal))
                {
                    error = "envelope_extra_field";
                    return false;
                }
                if (!seen.Add(property.Name))
                {
                    error = "envelope_duplicate_field";
                    return false;
                }
                values[property.Name] = property.Value;
            }
            if (seen.Count != AssertionFields.Length)
            {
                error = "envelope_missing_field";
                return false;
            }
            if (values["version"].ValueKind != JsonValueKind.Number || !values["version"].TryGetInt32(out var version) ||
                version != 2)
            {
                error = "unsupported_version";
                return false;
            }
            if (values["timestamp"].ValueKind != JsonValueKind.Number ||
                !values["timestamp"].TryGetInt64(out var timestamp) ||
                !TryString(values["agentDid"], out var agentDid) ||
                !TryString(values["nonce"], out var nonce) ||
                !TryString(values["signature"], out var signatureBase64) ||
                !TryStrictBase64(signatureBase64, out _) ||
                !TryString(values["payload"], out var payloadBase64) ||
                !TryStrictBase64(payloadBase64, out var payloadBytes) ||
                payloadBytes.Length == 0 || payloadBytes.Length > MaxEnvelopeBytes)
            {
                error = "invalid_envelope";
                return false;
            }
            envelope = new ParsedEnvelope(agentDid, timestamp, nonce, signatureBase64, payloadBytes);
            return true;
        }
        catch (JsonException)
        {
            error = "invalid_json";
            return false;
        }
    }

    private static bool TryParseAssertionPayload(byte[] payloadBytes, out ParsedPayload? payload, out string error)
    {
        payload = null;
        error = string.Empty;
        if (payloadBytes.Length == 0 || payloadBytes.Length > MaxEnvelopeBytes ||
            payloadBytes.Length >= 3 && payloadBytes[0] == 0xEF && payloadBytes[1] == 0xBB && payloadBytes[2] == 0xBF)
        {
            error = "invalid_payload";
            return false;
        }
        string text;
        try { text = StrictUtf8.GetString(payloadBytes); }
        catch (DecoderFallbackException)
        {
            error = "invalid_utf8";
            return false;
        }
        if (text.Contains('\r'))
        {
            error = "invalid_line_endings";
            return false;
        }
        var lines = text.Split('\n');
        if (lines.Length != 15 ||
            !string.Equals(lines[0], AssertionVersionLine, StringComparison.Ordinal) ||
            !string.Equals(lines[1], "purpose=" + AssertionPurpose, StringComparison.Ordinal) ||
            !TryValue(lines[2], "aud=", out var aud) ||
            !TryValue(lines[3], "serviceDid=", out var serviceDid) ||
            !TryValue(lines[4], "subject=", out var subject) ||
            !TryValue(lines[5], "agentDid=", out var agentDid) ||
            !TryValue(lines[6], "callback=", out var callback) ||
            !TryValue(lines[7], "state=", out var state) ||
            !TryValue(lines[8], "challenge=", out var challenge) ||
            !TryValue(lines[9], "exchangePath=", out var exchangePath) ||
            !TryValue(lines[10], "requestHash=", out var requestHash) ||
            !TryValue(lines[11], "requestExpires=", out var requestExpiresText) ||
            !long.TryParse(requestExpiresText, NumberStyles.None, CultureInfo.InvariantCulture, out var requestExpires) ||
            !string.Equals(lines[12], "principalPresent=true", StringComparison.Ordinal) ||
            !string.Equals(lines[13], "principalType=person", StringComparison.Ordinal) ||
            !TryValue(lines[14], "expires=", out var expiresText) ||
            !long.TryParse(expiresText, NumberStyles.None, CultureInfo.InvariantCulture, out var expires) ||
            !IsHexHash(requestHash))
        {
            error = "invalid_assertion_payload";
            return false;
        }
        payload = new ParsedPayload(aud, serviceDid, subject, agentDid, callback, state, challenge,
            exchangePath, requestHash, requestExpires, true, "person", expires);
        return true;
    }

    private static bool IsHexHash(string? value)
    {
        if (value is not { Length: 64 }) return false;
        foreach (var c in value)
            if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) return false;
        return true;
    }

    private static bool TryValue(string line, string prefix, out string value)
    {
        value = string.Empty;
        if (!line.StartsWith(prefix, StringComparison.Ordinal)) return false;
        value = line[prefix.Length..];
        return value.Length > 0;
    }

    private static bool TryString(JsonElement element, out string value)
    {
        value = string.Empty;
        if (element.ValueKind != JsonValueKind.String) return false;
        value = element.GetString() ?? string.Empty;
        return value.Length > 0;
    }

    private static bool TryStrictBase64(string? value, out byte[] bytes)
    {
        bytes = [];
        if (string.IsNullOrEmpty(value) || value.Length % 4 != 0) return false;
        foreach (var c in value)
            if (!((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') ||
                  c == '+' || c == '/' || c == '=')) return false;
        try { bytes = Convert.FromBase64String(value); }
        catch (FormatException) { return false; }
        return string.Equals(Convert.ToBase64String(bytes), value, StringComparison.Ordinal);
    }

    private sealed record ParsedEnvelope(string AgentDid, long Timestamp, string Nonce, string Signature, byte[] PayloadBytes);

    private sealed record ParsedPayload(string Aud, string ServiceDid, string Subject, string AgentDid,
        string Callback, string State, string Challenge, string ExchangePath, string RequestHash,
        long RequestExpires, bool PrincipalPresent, string PrincipalType, long Expires);
}
