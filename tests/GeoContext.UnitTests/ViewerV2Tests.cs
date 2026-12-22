using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Xunit;

namespace GeoContext;

/// <summary>Проверки протокола VIEWER-ASSERTION/2 и общих байтовых векторов.</summary>
public class ViewerV2Tests
{
    internal const string ServicePrivateKey =
        "MIGHAgEAMBMGByqGSM49AgEGCCqGSM49AwEHBG0wawIBAQQgMViuBnP2ohg98nbuzO+ed/OZxmhFiEJ2o2y4NlcCAu6hRANCAATR3qOm4HzEX0AX3sdN4qnoR8Qqevj7x32vjsStkR+/nrucRZ2K3t+Aoxvr7pyc59sUxfX9ji8B6bPWp7dDr88a";
    internal const string AgentPrivateKey =
        "MIGHAgEAMBMGByqGSM49AgEGCCqGSM49AwEHBG0wawIBAQQgcY6r5fpaiGS/7na/u9YY3Ulf2L5ie++bDAtp+4fdMCGhRANCAARjQEkjHTb0UPHI6o3Ges7r+7ZbKZfYpuU7EfcvzU0W3QDbWRWDL/jax+4XcLqCWTAZ4WwJKOMfmDSU7t+ldHmO";
    internal const string ServiceDid =
        "did:cybercore:MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAE0d6jpuB8xF9AF97HTeKp6EfEKnr4-8d9r47ErZEfv567nEWdit7fgKMb6-6cnOfbFMX1_Y4vAemz1qe3Q6_PGg";
    internal const string AgentDid =
        "did:cybercore:MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEY0BJIx029FDxyOqNxnrO6_u2WymX2KblOxH3L81NFt0A21kVgy_42sfuF3C6glkwGeFsCSjjH5g0lO7fpXR5jg";
    internal const string Callback = "https://app.geocontext.ru/auth/callback";
    internal const string Exchange = "/api/geocontext/viewer/session";
    internal const string State = "AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8";
    internal const string Challenge = "ICEiIyQlJicoKSorLC0uLzAxMjM0NTY3ODk6Ozw9Pj8";
    internal const long RequestTimestamp = 1766400000;
    internal const long RequestExpires = 1766400300;
    internal const string RequestNonce = "0123456789abcdef0123456789abcdef";
    internal const long AssertionTimestamp = 1766400001;
    internal const long AssertionExpires = 1766400061;
    internal const string AssertionNonce = "fedcba9876543210fedcba9876543210";
    internal const string RequestHash = "88a2f7f35e75504fc411d9a984faa57beec6f4565a5f62487d70688810cafa51";
    internal static readonly string RequestPayloadBase64 =
        "VklFV0VSLVJFUVVFU1QvMgpwdXJwb3NlPXZpZXdlci1sYXVuY2gtcmVxdWVzdC8yCnNlcnZpY2VEaWQ9ZGlkOmN5YmVyY29yZTpNRmt3RXdZSEtvWkl6ajBDQVFZSUtvWkl6ajBEQVFjRFFnQUUwZDZqcHVCOHhGOUFGOTdIVGVLcDZFZkVLbnI0LThkOXI0N0VyWkVmdjU2N25FV2RpdDdmZ0tNYjYtNmNuT2ZiRk1YMV9ZNHZBZW16MXFlM1E2X1BHZwphZ2VudERpZD1kaWQ6Y3liZXJjb3JlOk1Ga3dFd1lIS29aSXpqMENBUVlJS29aSXpqMERBUWNEUWdBRVkwQkpJeDAyOUZEeHlPcU54bnJPNl91Mld5bVgyS2JsT3hIM0w4MU5GdDBBMjFrVmd5XzQyc2Z1RjNDNmdsa3dHZUZzQ1Nqakg1ZzBsTzdmcFhSNWpnCmNhbGxiYWNrPWh0dHBzOi8vYXBwLmdlb2NvbnRleHQucnUvYXV0aC9jYWxsYmFjawpzdGF0ZT1BQUVDQXdRRkJnY0lDUW9MREEwT0R4QVJFaE1VRlJZWEdCa2FHeHdkSGg4CmNoYWxsZW5nZT1JQ0VpSXlRbEppY29LU29yTEMwdUx6QXhNak0wTlRZM09EazZPenc5UGo4CmV4Y2hhbmdlUGF0aD0vYXBpL2dlb2NvbnRleHQvdmlld2VyL3Nlc3Npb24KZXhwaXJlc z0xNzY2NDAwMzAw".Replace(" ", "");
    internal const string AssertionEnvelopeJson =
        """{"version":2,"agentDid":"did:cybercore:MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEY0BJIx029FDxyOqNxnrO6_u2WymX2KblOxH3L81NFt0A21kVgy_42sfuF3C6glkwGeFsCSjjH5g0lO7fpXR5jg","timestamp":1766400001,"nonce":"fedcba9876543210fedcba9876543210","signature":"MS1YhGQIiucC1fINAziDjLiW6eDYNOsh13Bmftp164uRnmkAwld/Zit78QgWrd1b1ZNm5bI8en273LBC4ktiJA==","payload":"VklFV0VSLUFTU0VSVElPTi8yCnB1cnBvc2U9dmlld2VyLWFzc2VydGlvbi8yCmF1ZD1kaWQ6Y3liZXJjb3JlOk1Ga3dFd1lIS29aSXpqMENBUVlJS29aSXpqMERBUWNEUWdBRTBkNmpwdUI4eEY5QUY5N0hUZUtwNkVmRUtucjQtOGQ5cjQ3RXJaRWZ2NTY3bkVXZGl0N2ZnS01iNi02Y25PZmJGTVgxX1k0dkFlbXoxcWUzUTZfUEdnCnNlcnZpY2VEaWQ9ZGlkOmN5YmVyY29yZTpNRmt3RXdZSEtvWkl6ajBDQVFZSUtvWkl6ajBEQVFjRFFnQUUwZDZqcHVCOHhGOUFGOTdIVGVLcDZFZkVLbnI0LThkOXI0N0VyWkVmdjU2N25FV2RpdDdmZ0tNYjYtNmNuT2ZiRk1YMV9ZNHZBZW16MXFlM1E2X1BHZwpzdWJqZWN0PWRpZDpjeWJlcmNvcmU6TUZrd0V3WUhLb1pJemowQ0FRWUlLb1pJemowREFRY0RRZ0FFWTBCSkl4MDI5RkR4eU9xTnhuck82X3UyV3ltWDJLYmxPeEgzTDgxTkZ0MEEyMWtWZ3lfNDJzZnVGM0M2Z2xrd0dlRnNDU2pqSDVnMGxPN2ZwWFI1amcKYWdlbnREaWQ9ZGlkOmN5YmVyY29yZTpNRmt3RXdZSEtvWkl6ajBDQVFZSUtvWkl6ajBEQVFjRFFnQUVZMEJKSXgwMjlGRHh5T3FOeG5yTzZfdTJXeW1YMktibE94SDNMODFORnQwQTIxa1ZneV80MnNmdUYzQzZnbGt3R2VGc0NTampINWcwbE83ZnBYUjVqZwpjYWxsYmFjaz1odHRwczovL2FwcC5nZW9jb250ZXh0LnJ1L2F1dGgvY2FsbGJhY2sKc3RhdGU9QUFFQ0F3UUZCZ2NJQ1FvTERBME9EeEFSRWhNVUZSWVhHQmthR3h3ZEhoOApjaGFsbGVuZ2U9SUNFaUl5UWxKaWNvS1NvckxDMHVMekF4TWpNME5UWTNPRGs2T3p3OVBqOApleGNoYW5nZVBhdGg9L2FwaS9nZW9jb250ZXh0L3ZpZXdlci9zZXNzaW9uCnJlcXVlc3RIYXNoPTg4YTJmN2YzNWU3NTUwNGZjNDExZDlhOTg0ZmFhNTdiZWVjNmY0NTY1YTVmNjI0ODdkNzA2ODg4MTBjYWZhNTEKcmVxdWVzdEV4cGlyZXM9MTc2NjQwMDMwMApwcmluY2lwYWxQcmVzZW50PXRydWUKcHJpbmNpcGFsVHlwZT1wZXJzb24KZXhwaXJlcz0xNzY2NDAwMDYx"}""";

    internal static LoginAttemptV2 Attempt() => new(
        Store.Digest(State), Store.Digest("browser"), "https://agent.example", AgentDid,
        ServiceDid, Callback, Exchange, Store.Digest(Challenge), RequestHash, RequestExpires, RequestExpires);

    /// <summary>Фиксированные байтовые векторы запроса и утверждения проверяются и совпадают.</summary>
    [Fact]
    public void WireVectorsMatch()
    {
        using var serviceKey = ECDsa.Create();
        serviceKey.ImportPkcs8PrivateKey(Convert.FromBase64String(ServicePrivateKey), out _);
        Assert.Equal(ServiceDid, Viewer.Did(serviceKey));
        Assert.Equal(Callback, "https://app.geocontext.ru/auth/callback");
        var payload = ViewerV2.BuildLaunchRequestPayload(ServiceDid, AgentDid, Callback, State, Challenge, Exchange, RequestExpires);
        Assert.Equal(RequestPayloadBase64, Convert.ToBase64String(payload));
        Assert.Equal(RequestHash, ViewerV2.Sha256Hex(payload));
        var canonical = ViewerV2.BuildLaunchSignatureCanonical(payload, RequestTimestamp, RequestNonce);
        Assert.Equal("POST\n/api/viewer/v2/request\n" + RequestHash + "\n1766400000\n" + RequestNonce, canonical);

        var envelope = ViewerV2.BuildLaunchRequestEnvelope(ServiceDid, AgentDid, Callback, State, Challenge,
            Exchange, RequestTimestamp, RequestNonce, RequestExpires, serviceKey);
        using var doc = JsonDocument.Parse(envelope);
        Assert.Equal(ServiceDid, doc.RootElement.GetProperty("serviceDid").GetString());
        Assert.Equal(RequestPayloadBase64, doc.RootElement.GetProperty("payload").GetString());
        var signature = doc.RootElement.GetProperty("signature").GetString()!;
        Assert.True(Viewer.VerifyDetached(ServiceDid, Encoding.UTF8.GetBytes(canonical), signature));

        using var agentKey = ECDsa.Create();
        agentKey.ImportPkcs8PrivateKey(Convert.FromBase64String(AgentPrivateKey), out _);
        Assert.Equal(AgentDid, Viewer.Did(agentKey));
        var attempt = Attempt();
        Assert.True(ViewerV2.TryVerifyAssertion(Encoding.UTF8.GetBytes(AssertionEnvelopeJson), attempt, State,
            AssertionTimestamp, ViewerV2.DefaultClockSkewSeconds, ViewerV2.MaxAssertionTtlSeconds, out var proof, out var error), error);
        Assert.NotNull(proof);
        Assert.Equal(AgentDid, proof!.Subject);
        Assert.Equal(AssertionExpires, proof.Expires);
        Assert.Equal(RequestHash, proof.RequestHash);
    }

    /// <summary>Отклоняются подмена подписанных полей, срока, окна часов, подписи и типа протокола.</summary>
    /// <param name="change">Вариант нарушения.</param>
    [Theory]
    [InlineData("callback")]
    [InlineData("state")]
    [InlineData("challenge")]
    [InlineData("service")]
    [InlineData("requestHash")]
    [InlineData("requestExpires")]
    [InlineData("expired")]
    [InlineData("longExpiry")]
    [InlineData("future")]
    [InlineData("signature")]
    [InlineData("v1")]
    [InlineData("extraField")]
    public void RejectsInvalidAssertion(string change)
    {
        using var agentKey = ECDsa.Create();
        agentKey.ImportPkcs8PrivateKey(Convert.FromBase64String(AgentPrivateKey), out _);
        var attempt = Attempt();
        var now = AssertionTimestamp;
        byte[] envelope;
        if (change == "v1")
        {
            envelope = JsonSerializer.SerializeToUtf8Bytes(new
            {
                agentDid = AgentDid, timestamp = now, nonce = AssertionNonce, signature = "AAAA", payload = "AAAA"
            });
        }
        else if (change == "extraField")
        {
            using var doc = JsonDocument.Parse(AssertionEnvelopeJson);
            var dict = doc.RootElement.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetRawText());
            envelope = Encoding.UTF8.GetBytes("{" + string.Join(",", dict.Select(p => $"\"{p.Key}\":{p.Value}")) + ",\"extra\":1}");
        }
        else
        {
            var callback = change == "callback" ? "https://evil.example/auth/callback" : Callback;
            var state = change == "state" ? ViewerV2.NewState() : State;
            var challenge = change == "challenge" ? ViewerV2.NewState() : Challenge;
            var service = change == "service" ? "did:cybercore:MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAE0d6jpuB8xF9AF97HTeKp6EfEKnr4+8d9r47ErZEfv567nEWdit7fgKMb6+6cnOfbFMX1/Y4vAemz1qe3Q6/PGg" : ServiceDid;
            var requestHash = change == "requestHash" ? new string('a', 64) : RequestHash;
            var requestExpires = change == "requestExpires" ? RequestExpires + 1 : RequestExpires;
            var timestamp = change == "future" ? now + 61 : now;
            var expires = change == "expired" ? now : change == "longExpiry" ? timestamp + 61 : timestamp + 60;
            envelope = ViewerV2.BuildAssertionEnvelope(service, AgentDid, callback, state, challenge, Exchange,
                Encoding.UTF8.GetBytes("x"), requestExpires, timestamp, AssertionNonce, expires, agentKey);
            // Для requestHash подменяем хеш напрямую: BuildAssertionEnvelope вычисляет его из тела.
            if (change == "requestHash")
            {
                var asPayload = ViewerV2.BuildAssertionPayload(service, AgentDid, callback, state, challenge,
                    Exchange, requestHash, requestExpires, expires);
                var canonical = ViewerV2.BuildAssertionSignatureCanonical(asPayload, Exchange, timestamp, AssertionNonce);
                var signature = agentKey.SignData(Encoding.UTF8.GetBytes(canonical), HashAlgorithmName.SHA256,
                    DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
                envelope = JsonSerializer.SerializeToUtf8Bytes(new
                {
                    version = 2, agentDid = AgentDid, timestamp, nonce = AssertionNonce,
                    signature = Convert.ToBase64String(signature), payload = Convert.ToBase64String(asPayload)
                });
            }
            if (change == "signature")
            {
                // Меняем байт подписи в готовом конверте, сохраняя корректную длину Base64.
                using var doc = JsonDocument.Parse(envelope);
                var sig = Convert.FromBase64String(doc.RootElement.GetProperty("signature").GetString()!);
                sig[0] ^= 1;
                envelope = JsonSerializer.SerializeToUtf8Bytes(new
                {
                    version = 2, agentDid = AgentDid, timestamp = doc.RootElement.GetProperty("timestamp").GetInt64(),
                    nonce = AssertionNonce, signature = Convert.ToBase64String(sig),
                    payload = doc.RootElement.GetProperty("payload").GetString()
                });
            }
        }
        Assert.False(ViewerV2.TryVerifyAssertion(envelope, attempt, change == "state" ? State : State,
            now, ViewerV2.DefaultClockSkewSeconds, ViewerV2.MaxAssertionTtlSeconds, out _, out _));
    }

    /// <summary>Проверяет строгие правила для state, callback и пути обмена.</summary>
    [Fact]
    public void ValidatesWireValues()
    {
        Assert.True(ViewerV2.IsValidStateOrChallenge(State));
        Assert.False(ViewerV2.IsValidStateOrChallenge(State + "="));
        Assert.False(ViewerV2.IsValidStateOrChallenge(State[..42] + "B"));
        Assert.True(ViewerV2.IsValidNonce(RequestNonce));
        Assert.False(ViewerV2.IsValidNonce(RequestNonce.ToUpperInvariant()));
        Assert.True(ViewerV2.IsValidCallbackUrl(Callback));
        Assert.False(ViewerV2.IsValidCallbackUrl("http://app.geocontext.ru/auth/callback"));
        Assert.False(ViewerV2.IsValidCallbackUrl("https://app.geocontext.ru/other"));
        Assert.False(ViewerV2.IsValidCallbackUrl("https://app.geocontext.ru/auth/callback?x=1"));
        Assert.False(ViewerV2.IsValidCallbackUrl("https://user@app.geocontext.ru/auth/callback"));
        Assert.False(ViewerV2.IsValidCallbackUrl("https://*.geocontext.ru/auth/callback"));
        Assert.True(ViewerV2.IsValidExchangePath(Exchange));
        Assert.False(ViewerV2.IsValidExchangePath("/api/x?y=1"));
        Assert.False(ViewerV2.IsValidExchangePath("api/x"));
    }
}
