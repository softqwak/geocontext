using System.Security.Cryptography;

namespace GeoContext;

internal sealed class ViewerV2Signer : IDisposable
{
    private readonly ECDsa key;
    private readonly string did;
    private readonly object gate = new();

    internal ViewerV2Signer(ECDsa key, string did)
    {
        this.key = key;
        this.did = did;
    }

    internal string Did => did;

    internal (string Url, string RequestHash) CreateLaunch(string agentOrigin, string agentDid, string callback,
        string state, string challenge, string exchangePath, long timestamp, string nonce, long expires)
    {
        byte[] envelope;
        lock (gate)
            envelope = ViewerV2.BuildLaunchRequestEnvelope(did, agentDid, callback, state, challenge,
                exchangePath, timestamp, nonce, expires, key);
        var payload = ViewerV2.BuildLaunchRequestPayload(did, agentDid, callback, state, challenge,
            exchangePath, expires);
        var url = agentOrigin + ViewerV2.LaunchEndpointPath + "?req=" + ViewerV2.Base64UrlEncode(envelope);
        return (url, ViewerV2.Sha256Hex(payload));
    }

    public void Dispose() => key.Dispose();
}
