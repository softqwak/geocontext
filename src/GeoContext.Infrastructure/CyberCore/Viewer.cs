using System.Security.Cryptography;
using System.Text;
using System.Globalization;

namespace GeoContext;

/// <summary>Проверяет подтверждения VIEWER-ASSERTION/1 автономно по открытому ключу из DID.</summary>
public static class Viewer
{
    /// <summary>Фиксированный путь, входящий в подписанные данные.</summary>
    public const string Path = "/api/geocontext/viewer/session";
    const string Prefix = "did:cybercore:";
    /// <summary>Кодирует открытый ключ как did:cybercore.</summary>
    /// <param name="key">Ключ с экспортируемой публичной частью SPKI.</param>
    /// <returns>Идентификатор без заполнения Base64Url.</returns>
    public static string Did(ECDsa key) => Prefix + Convert.ToBase64String(key.ExportSubjectPublicKeyInfo())
        .TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>Извлекает открытый ключ P-256 из did:cybercore.</summary>
    /// <param name="did">DID агента или узла.</param>
    /// <returns>Ключ проверки подписи либо null.</returns>
    public static ECDsa? TryImportDid(string did)
    {
        if (did is not { Length: <= 200 } || !did.StartsWith(Prefix, StringComparison.Ordinal)) return null;
        try
        {
            var key = ECDsa.Create();
            var raw = did[Prefix.Length..].Replace('-', '+').Replace('_', '/');
            var spki = Convert.FromBase64String(raw.PadRight((raw.Length + 3) / 4 * 4, '='));
            key.ImportSubjectPublicKeyInfo(spki, out var read);
            if (read != spki.Length || Did(key) != did ||
                key.ExportParameters(false).Curve.Oid.Value != ECCurve.NamedCurves.nistP256.Oid.Value)
            {
                key.Dispose();
                return null;
            }
            return key;
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>Проверяет, что адрес задаёт HTTPS-origin агента без пути, параметров и учётных данных.</summary>
    /// <param name="value">Адрес агента из запроса или настройки.</param>
    /// <param name="origin">Нормализованный адрес вида https://host[:port].</param>
    /// <returns>Истина, если адрес указывает на origin агента.</returns>
    public static bool TryAgentOrigin(string? value, out string origin)
    {
        origin = string.Empty;
        if (string.IsNullOrWhiteSpace(value) || value != value.Trim() ||
            !Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps || uri.UserInfo != "" ||
            uri.PathAndQuery != "/" || uri.Fragment != "" || uri.IsUnc ||
            string.IsNullOrEmpty(uri.Host))
            return false;
        origin = uri.GetLeftPart(UriPartial.Authority);
        return true;
    }

    /// <summary>Проверяет отсоединённую подпись P1363 по открытому ключу из DID.</summary>
    /// <param name="did">DID ключа.</param>
    /// <param name="message">Подписанные байты.</param>
    /// <param name="signatureBase64">Подпись P1363 в Base64.</param>
    /// <returns>Истина при корректной подписи.</returns>
    public static bool VerifyDetached(string did, byte[] message, string signatureBase64)
    {
        using var key = TryImportDid(did);
        if (key == null) return false;
        try
        {
            return key.VerifyData(message, Convert.FromBase64String(signatureBase64),
                HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException or ArgumentException)
        {
            return false;
        }
    }

    /// <summary>Проверяет подпись, поля и временное окно до погашения nonce.</summary>
    /// <param name="a">Недоверенный ответ агента.</param>
    /// <param name="audience">Ожидаемый DID сервиса.</param>
    /// <param name="now">Текущее время Unix в секундах.</param>
    /// <returns>Проверенные поля либо null при отказе.</returns>
    /// <remarks>Однократность обеспечивает хранилище в транзакции выдачи сессии.</remarks>
    public static Verified? Verify(Assertion a, string audience, long now)
    {
        if (a.AgentDid is not { Length: <= 200 } || !a.AgentDid.StartsWith(Prefix, StringComparison.Ordinal)
            || a.Nonce?.Length != 32 || !Guid.TryParseExact(a.Nonce, "N", out _)
            || a.Timestamp < now - 60 || a.Timestamp > now + 60
            || a.Signature is null || a.Payload is null) return null;
        try
        {
            var bytes = Convert.FromBase64String(a.Payload);
            var lines = Encoding.UTF8.GetString(bytes).Split('\n');
            if (lines.Length != 6 || lines[0] != "VIEWER-ASSERTION/1"
                || lines[1] != "aud=" + audience || lines[2] != "subject=" + a.AgentDid
                || !lines[3].StartsWith("expires=", StringComparison.Ordinal)
                || !long.TryParse(lines[3].AsSpan(8), NumberStyles.None, CultureInfo.InvariantCulture, out var expires)
                || expires <= now || expires <= a.Timestamp || expires > a.Timestamp + 60
                || lines[4] != "principalPresent=true" || lines[5] != "principalType=person") return null;

            using var key = TryImportDid(a.AgentDid);
            if (key == null) return null;
            var hash = Convert.ToHexStringLower(SHA256.HashData(bytes));
            // Подписан хеш исходных байтов. Повторная сериализация изменит подпись.
            var canonical = FormattableString.Invariant($"POST\n{Path}\n{hash}\n{a.Timestamp}\n{a.Nonce}");
            return key.VerifyData(Encoding.UTF8.GetBytes(canonical), Convert.FromBase64String(a.Signature),
                HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation)
                ? new(a.AgentDid, a.Nonce, expires) : null;
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException or ArgumentException or NotSupportedException)
        { return null; }
    }
}
