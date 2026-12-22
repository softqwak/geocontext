using System.Security.Cryptography;

namespace GeoContext;

/// <summary>Локальная подпись P-256: ключом DID агента либо ключом узла с аттестацией сеанса.</summary>
public sealed class LocalSignatureService : IObjectSignatureService, IDisposable
{
    /// <summary>Имя алгоритма подписи.</summary>
    public const string AlgorithmName = "ES256";

    private readonly ECDsa serviceKey;
    private readonly Dictionary<string, ECDsa> managedKeys;
    private readonly object gate = new();

    /// <summary>Создаёт сервис подписи с ключом узла и необязательными ключами тестовых/синтетических агентов.</summary>
    /// <param name="serviceKey">Ключ узла P-256.</param>
    /// <param name="managedKeys">Ключи агентов, для которых DID совпадает с открытой частью ключа.</param>
    public LocalSignatureService(ECDsa serviceKey, IReadOnlyDictionary<string, ECDsa>? managedKeys = null)
    {
        this.serviceKey = serviceKey;
        ServiceDid = Viewer.Did(serviceKey);
        managedKeys ??= new Dictionary<string, ECDsa>();
        this.managedKeys = managedKeys.ToDictionary(x => x.Key, x => x.Value, StringComparer.Ordinal);
    }

    /// <inheritdoc/>
    public string ServiceDid { get; }

    /// <inheritdoc/>
    public SignatureRecord Sign(string signerDid, string payloadHash, string role, DateTimeOffset signedAt)
    {
        var now = signedAt.ToUniversalTime();
        if (managedKeys.TryGetValue(signerDid, out var agentKey) && Viewer.Did(agentKey) == signerDid)
        {
            var message = SignatureMessage.Build(payloadHash, signerDid, role, now, signerDid);
            string signature;
            lock (gate)
                signature = Convert.ToBase64String(agentKey.SignData(message, HashAlgorithmName.SHA256,
                    DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
            var record = new SignatureRecord(signerDid, role, now, AlgorithmName, signerDid,
                SignatureSchemes.Did, payloadHash, signature, true);
            if (!Verify(payloadHash, record))
                throw new InvalidOperationException("Не удалось проверить созданную подпись.");
            return record;
        }
        var attestedMessage = SignatureMessage.Build(payloadHash, signerDid, role, now, ServiceDid);
        string attested;
        lock (gate)
            attested = Convert.ToBase64String(serviceKey.SignData(attestedMessage, HashAlgorithmName.SHA256,
                DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
        var attestedRecord = new SignatureRecord(signerDid, role, now, AlgorithmName, ServiceDid,
            SignatureSchemes.SessionAttested, payloadHash, attested, true);
        if (!Verify(payloadHash, attestedRecord))
            throw new InvalidOperationException("Не удалось проверить созданную подпись.");
        return attestedRecord;
    }

    /// <inheritdoc/>
    public bool Verify(string payloadHash, SignatureRecord signature)
    {
        if (signature.Algorithm != AlgorithmName || signature.PayloadHash != payloadHash) return false;
        string? keyDid = signature.Scheme switch
        {
            SignatureSchemes.Did when signature.KeyId == signature.SignerDid => signature.KeyId,
            SignatureSchemes.SessionAttested when signature.KeyId == ServiceDid => ServiceDid,
            _ => null
        };
        if (keyDid == null) return false;
        var message = SignatureMessage.Build(payloadHash, signature.SignerDid, signature.Role,
            signature.SignedAt, signature.KeyId);
        return Viewer.VerifyDetached(keyDid, message, signature.Signature);
    }

    /// <summary>Освобождает ключ узла. Ключи агентов принадлежат вызывающему коду.</summary>
    public void Dispose() => serviceKey.Dispose();
}

/// <summary>Подпись синтетических агентов их ключами с делегированием остальных подписей основному сервису.</summary>
public sealed class CompositeSignatureService : IObjectSignatureService
{
    private readonly IObjectSignatureService fallback;
    private readonly IReadOnlyDictionary<string, ECDsa> keys;

    /// <summary>Создаёт составной сервис подписи.</summary>
    /// <param name="fallback">Основной сервис для DID без локального ключа.</param>
    /// <param name="keys">Ключи, чей DID совпадает с открытой частью.</param>
    public CompositeSignatureService(IObjectSignatureService fallback, IReadOnlyDictionary<string, ECDsa> keys)
    {
        this.fallback = fallback;
        this.keys = keys;
    }

    /// <inheritdoc/>
    public string ServiceDid => fallback.ServiceDid;

    /// <inheritdoc/>
    public SignatureRecord Sign(string signerDid, string payloadHash, string role, DateTimeOffset signedAt)
    {
        if (!keys.TryGetValue(signerDid, out var key) || Viewer.Did(key) != signerDid)
            return fallback.Sign(signerDid, payloadHash, role, signedAt);
        var now = signedAt.ToUniversalTime();
        var message = SignatureMessage.Build(payloadHash, signerDid, role, now, signerDid);
        var signature = Convert.ToBase64String(key.SignData(message, HashAlgorithmName.SHA256,
            DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
        var record = new SignatureRecord(signerDid, role, now, LocalSignatureService.AlgorithmName, signerDid,
            SignatureSchemes.Did, payloadHash, signature, true);
        if (!Verify(payloadHash, record))
            throw new InvalidOperationException("Не удалось проверить подпись синтетического агента.");
        return record;
    }

    /// <inheritdoc/>
    public bool Verify(string payloadHash, SignatureRecord signature)
    {
        if (signature.Scheme == SignatureSchemes.Did)
        {
            if (signature.Algorithm != LocalSignatureService.AlgorithmName ||
                signature.KeyId != signature.SignerDid || signature.PayloadHash != payloadHash) return false;
            var message = SignatureMessage.Build(payloadHash, signature.SignerDid, signature.Role,
                signature.SignedAt, signature.KeyId);
            return Viewer.VerifyDetached(signature.KeyId, message, signature.Signature);
        }
        return fallback.Verify(payloadHash, signature);
    }
}
