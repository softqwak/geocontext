using System.Collections.Immutable;
using System.Text.Json;

namespace GeoContext;

public sealed partial class FoundationService
{
    private static Dictionary<string, bool> DefaultPermissions() => new(StringComparer.Ordinal)
    {
        [Rights.View] = true,
        [Rights.Use] = true,
        [Rights.Derive] = false,
        [Rights.Supplement] = false
    };

    private static string Etag(InformationObjectVersion version) => "\"" + version.PayloadHash + "\"";

    private string DraftEtag(DraftObject draft)
    {
        var element = JsonSerializer.SerializeToElement(new
        {
            draft.Id, draft.Type, draft.CreatorDid, draft.Content, draft.Policy, draft.DerivedFrom
        }, FoundationJson.Options);
        return "\"dr-" + CanonicalJson.Hash(CanonicalJson.Encode(element))[..32] + "\"";
    }

    private static string DefaultEtag(Dictionary<string, bool> permissions, int version)
    {
        var element = JsonSerializer.SerializeToElement(new
        {
            permissions = permissions.OrderBy(x => x.Key, StringComparer.Ordinal)
                .Select(x => new[] { x.Key, x.Value ? "1" : "0" }).ToArray(),
            version
        }, FoundationJson.Options);
        return "\"dp-" + CanonicalJson.Hash(CanonicalJson.Encode(element))[..32] + "\"";
    }

    /// <summary>Политика по умолчанию для будущих объектов агента.</summary>
    /// <param name="did">DID агента.</param>
    /// <returns>Представление настройки.</returns>
    public DefaultPolicyView GetDefaultPolicy(string did)
    {
        var record = store.GetDefaultPolicy(did);
        if (record == null)
        {
            var defaults = DefaultPermissions();
            return new DefaultPolicyView(defaults, 0, DateTimeOffset.UnixEpoch,
                DefaultEtag(defaults, 0));
        }
        return new DefaultPolicyView(new Dictionary<string, bool>(record.Permissions, StringComparer.Ordinal),
            record.Version, record.UpdatedAt, DefaultEtag(record.Permissions, record.Version));
    }

    /// <summary>Меняет политику по умолчанию только для будущих объектов текущего агента.</summary>
    /// <param name="did">DID агента.</param>
    /// <param name="input">Новая матрица прав.</param>
    /// <param name="ifMatch">ETag текущей настройки.</param>
    /// <returns>Новая настройка.</returns>
    public DefaultPolicyView SetDefaultPolicy(string did, DefaultPolicyInput input, string? ifMatch)
    {
        var current = GetDefaultPolicy(did);
        if (string.IsNullOrWhiteSpace(ifMatch))
            throw FoundationException.BadRequest("Требуется заголовок If-Match с ETag политики.");
        if (!string.Equals(ifMatch.Trim(), current.Etag, StringComparison.Ordinal))
            throw FoundationException.Conflict("Настройка политики устарела.", "version_conflict");
        var permissions = PolicyDocument.Normalize(input.Permissions);
        var next = new AgentPolicyDefault(did, permissions, current.Version + 1, DateTimeOffset.UtcNow);
        store.SaveDefaultPolicy(next);
        return new DefaultPolicyView(new Dictionary<string, bool>(permissions, StringComparer.Ordinal), next.Version,
            next.UpdatedAt, DefaultEtag(permissions, next.Version));
    }

    private PolicyDocument ResolvePolicyForNew(string agentDid, PolicySpec? spec, PolicyDocument? inherited,
        Address? inheritFrom, string inheritedKind, DateTimeOffset? fixedAt)
    {
        if (spec?.Permissions != null)
            return PolicyDocument.Create(spec.Permissions, agentDid,
                new PolicyOrigin("author_explicit", inheritFrom), fixedAt);
        if (inherited != null)
            return PolicyDocument.Create(inherited.Permissions, inherited.AuthorDid,
                new PolicyOrigin(inheritedKind, inheritFrom), fixedAt);
        var record = store.GetDefaultPolicy(agentDid);
        var permissions = record?.Permissions ?? DefaultPermissions();
        return PolicyDocument.Create(permissions, agentDid, new PolicyOrigin("author_default"), fixedAt);
    }

    private PolicyDocument FixedPolicy(PolicyDocument policy, DateTimeOffset at) =>
        policy with
        {
            Permissions = new Dictionary<string, bool>(policy.Permissions, StringComparer.Ordinal),
            Fixed = true,
            FixedAt = policy.FixedAt ?? at
        };

    private static PolicyView ToPolicyView(PolicyDocument policy) => new(
        policy.Id, policy.Version,
        new Dictionary<string, bool>(policy.Permissions, StringComparer.Ordinal),
        policy.AuthorDid,
        new PolicyOriginView(policy.Origin.Kind, policy.Origin.From),
        policy.Fixed, policy.FixedAt);

    private static ImmutableArray<AuthorRecord> InheritAuthors(ImmutableArray<AuthorRecord> authors, Address source)
    {
        if (authors.IsDefaultOrEmpty) return [];
        return [.. authors.Select(a => a with { Origin = "inherited", From = source })];
    }
}
