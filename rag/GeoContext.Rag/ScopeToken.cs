using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GeoContext.Rag;

/// <summary>Ошибка с кодом HTTP-контракта /v1.</summary>
public sealed class RagException(string code, string message, int status = 400) : Exception(message)
{
    /// <summary>Код ошибки контракта.</summary>
    public string Code { get; } = code;
    /// <summary>HTTP-статус.</summary>
    public int Status { get; } = status;
}

/// <summary>Проверенная область доступа из scope-токена.</summary>
/// <param name="Owner">sha256:&lt;hex&gt; владельца.</param>
/// <param name="Docs">Допустимые адреса версий; null означает все документы владельца.</param>
/// <param name="Jti">Идентификатор запроса.</param>
/// <param name="Exp">Граница срока Unix.</param>
public sealed record Scope(string Owner, string[]? Docs, string Jti, long Exp)
{
    /// <summary>Разрешён ли адрес версии документа.</summary>
    public bool Allows(string address) => Docs == null || Docs.Contains(address, StringComparer.Ordinal);
}

/// <summary>Поля полезной нагрузки scope-токена.</summary>
public sealed class ScopePayload
{
    /// <summary>Издатель.</summary>
    public string Iss { get; set; } = ScopeToken.Issuer;
    /// <summary>Аудитория.</summary>
    public string Aud { get; set; } = ScopeToken.Audience;
    /// <summary>Ключ владельца.</summary>
    public string Owner { get; set; } = "";
    /// <summary>Допустимые адреса версий.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string[]? Docs { get; set; }
    /// <summary>Время выпуска.</summary>
    public long Iat { get; set; }
    /// <summary>Срок действия.</summary>
    public long Exp { get; set; }
    /// <summary>Идентификатор запроса.</summary>
    public string Jti { get; set; } = "";
}

/// <summary>Подпись и проверка компактного scope-токена HMAC-SHA256.</summary>
public static class ScopeToken
{
    /// <summary>Издатель токена.</summary>
    public const string Issuer = "geocontext";
    /// <summary>Аудитория токена.</summary>
    public const string Audience = "rag";
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    /// <summary>Вычисляет ключ владельца из DID.</summary>
    public static string OwnerKey(string did)
    {
        if (string.IsNullOrWhiteSpace(did)) throw new ArgumentException("Пустой DID владельца", nameof(did));
        return "sha256:" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(did)));
    }

    /// <summary>Формирует подписанный токен.</summary>
    public static string Sign(byte[] secret, string owner, string[]? docs = null, int ttl = 60,
        long? now = null, string? jti = null)
    {
        if (!owner.StartsWith("sha256:", StringComparison.Ordinal)) owner = OwnerKey(owner);
        var iat = now ?? DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var payload = new ScopePayload
        {
            Owner = owner, Docs = docs?.Distinct(StringComparer.Ordinal).ToArray(), Iat = iat, Exp = iat + ttl, Jti = jti ?? ""
        };
        var body = Base64Url(JsonSerializer.SerializeToUtf8Bytes(payload, Json));
        using var hmac = new HMACSHA256(secret);
        var signature = Base64Url(hmac.ComputeHash(Encoding.ASCII.GetBytes(body)));
        return body + "." + signature;
    }

    /// <summary>Проверяет подпись, издателя, аудиторию и срок действия.</summary>
    public static Scope Verify(byte[] secret, string? token, long? now = null, int leak = 30)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Split('.').Length != 2)
            throw new RagException("unauthorized", "Некорректный scope-токен", 401);
        var parts = token.Split('.');
        var body = parts[0];
        using var hmac = new HMACSHA256(secret);
        var expected = Encoding.ASCII.GetBytes(Base64Url(hmac.ComputeHash(Encoding.ASCII.GetBytes(body))));
        var actual = Encoding.ASCII.GetBytes(parts[1]);
        if (expected.Length != actual.Length || !CryptographicOperations.FixedTimeEquals(expected, actual))
            throw new RagException("unauthorized", "Подпись scope-токена недействительна", 401);
        ScopePayload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<ScopePayload>(Unbase64Url(body), Json);
        }
        catch (Exception)
        {
            throw new RagException("unauthorized", "Некорректное содержимое scope-токена", 401);
        }
        if (payload == null || payload.Iss != Issuer || payload.Aud != Audience)
            throw new RagException("unauthorized", "Неверный издатель или аудитория токена", 401);
        var current = now ?? DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        if (current >= payload.Exp + leak || current < payload.Iat - leak)
            throw new RagException("unauthorized", "Срок действия scope-токена истёк", 401);
        if (string.IsNullOrEmpty(payload.Owner) || !payload.Owner.StartsWith("sha256:", StringComparison.Ordinal))
            throw new RagException("unauthorized", "Некорректный владелец в токене", 401);
        return new Scope(payload.Owner, payload.Docs, payload.Jti, payload.Exp);
    }

    private static string Base64Url(byte[] data) =>
        Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] Unbase64Url(string text)
    {
        var padded = text.Replace('-', '+').Replace('_', '/');
        padded += new string('=', (4 - padded.Length % 4) % 4);
        return Convert.FromBase64String(padded);
    }
}
