using System.Security.Cryptography;
using System.Text;
using Xunit;
namespace GeoContext;

/// <summary>Проверки протокола и границ доверия.</summary>
public class ViewerTests
{
    /// <summary>Проверка изменения подписанных полей.</summary>
    /// <param name="change">Вариант входных данных.</param>
    [Theory]
    [InlineData("valid")]
    [InlineData("expired")]
    [InlineData("future")]
    [InlineData("path")]
    [InlineData("audience")]
    [InlineData("subject")]
    [InlineData("signature")]
    [InlineData("presence")]
    [InlineData("curve")]
    public void ChecksSignedFields(string change)
    {
        using var key = ECDsa.Create(change == "curve" ? ECCurve.NamedCurves.nistP384 : ECCurve.NamedCurves.nistP256);
        var did = Viewer.Did(key);
        var now = 1000;
        var ts = change switch { "expired" => 940, "future" => 1061, _ => 1000 };
        var nonce = Guid.NewGuid().ToString("N");
        var subject = change == "subject" ? "someone" : did;
        var present = change == "presence" ? "false" : "true";
        var data = Encoding.UTF8.GetBytes($"VIEWER-ASSERTION/1\naud=test\nsubject={subject}\nexpires={ts + 60}\nprincipalPresent={present}\nprincipalType=person");
        var hash = Convert.ToHexStringLower(SHA256.HashData(data));
        var path = change == "path" ? "/wrong" : "/api/geocontext/viewer/session";
        var signature = key.SignData(Encoding.UTF8.GetBytes($"POST\n{path}\n{hash}\n{ts}\n{nonce}"), HashAlgorithmName.SHA256);
        if (change == "signature") signature[0] ^= 1;
        var a = new Assertion(did, ts, nonce, Convert.ToBase64String(signature), Convert.ToBase64String(data));
        Assert.Equal(change == "valid", Viewer.Verify(a, change == "audience" ? "other" : "test", now) != null);
    }

    /// <summary>Проверяет допустимые и опасные адреса агента для входа по ссылке.</summary>
    /// <param name="value">Проверяемый адрес.</param>
    /// <param name="valid">Ожидаемый результат.</param>
    [Theory]
    [InlineData("https://valentinkuzichev.hub.cybercore-hub.ru/", true)]
    [InlineData("https://valentinkuzichev.hub.cybercore-hub.ru", true)]
    [InlineData("https://agent1.localhost/", true)]
    [InlineData("http://valentinkuzichev.hub.cybercore-hub.ru/", false)]
    [InlineData("https://user@valentinkuzichev.hub.cybercore-hub.ru/", false)]
    [InlineData("https://valentinkuzichev.hub.cybercore-hub.ru/path", false)]
    [InlineData("https://valentinkuzichev.hub.cybercore-hub.ru/?x=1", false)]
    [InlineData("https://valentinkuzichev.hub.cybercore-hub.ru/#fragment", false)]
    [InlineData(" https://valentinkuzichev.hub.cybercore-hub.ru/ ", false)]
    public void AcceptsOnlyHttpsAgentOrigins(string value, bool valid)
    {
        Assert.Equal(valid, Viewer.TryAgentOrigin(value, out _));
    }

    /// <summary>Нормализует адрес реального агента на хабе до origin без завершающей косой черты.</summary>
    [Fact]
    public void NormalizesAgentOrigin()
    {
        Assert.True(Viewer.TryAgentOrigin("https://valentinkuzichev.hub.cybercore-hub.ru/", out var origin));
        Assert.Equal("https://valentinkuzichev.hub.cybercore-hub.ru", origin);
    }
}
