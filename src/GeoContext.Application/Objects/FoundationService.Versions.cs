using System.Collections.Immutable;
using System.Text.Json;

namespace GeoContext;

public sealed partial class FoundationService
{
    private InformationObjectVersion MakeSignedVersion(Address key, string type, string homeDid, JsonElement content,
        PolicyDocument policy, ImmutableArray<AuthorRecord> baseAuthors, Address? previous, Address? derivedFrom,
        ImmutableArray<Address> links, string signerDid, string signatureRole, DateTimeOffset now)
    {
        if (type is ObjectTypes.Research or ObjectTypes.Template)
            ValidateContentOrThrow(type, content);
        var fixedPolicy = policy.Fixed ? policy : FixedPolicy(policy, now);
        var authors = baseAuthors.IsDefault ? ImmutableArray<AuthorRecord>.Empty : baseAuthors;
        if (previous == null && !authors.IsEmpty)
            authors = [.. authors.Select(a => a with { FirstVersion = key.Version })];
        if (signatureRole is SignatureRoles.Author or SignatureRoles.Coauthor)
        {
            if (authors.IsDefaultOrEmpty) authors = [];
            if (!authors.Any(a => a.Did == signerDid))
                authors = [.. authors, new AuthorRecord(signerDid, signatureRole, now, key.Version, "signature")];
        }
        var placeholder = new InformationObjectVersion(key, type, homeDid, content.Clone(), fixedPolicy, authors,
            [], now, now, previous, derivedFrom, links, "");
        var hash = ObjectPayload.Hash(placeholder);
        var signature = signatures.Sign(signerDid, hash, signatureRole, now);
        if (!signatures.Verify(hash, signature))
            throw new InvalidOperationException("Сервис подписи сформировал недействительную подпись.");
        return placeholder with { PayloadHash = hash, Signatures = [signature], KnownAt = DateTimeOffset.UtcNow };
    }

    private InformationObjectVersion MakeNextVersion(InformationObjectVersion previous, JsonElement content,
        ImmutableArray<Address> links, string signerDid, string signatureRole, DateTimeOffset now)
    {
        var nextKey = VersionHistory.Next(store, previous.Key);
        return MakeSignedVersion(nextKey, previous.Type, previous.HomeDid, content, previous.Policy, previous.Authors,
            previous.Key, previous.DerivedFrom, links, signerDid, signatureRole, now);
    }

    private static void CheckIfMatch(InformationObjectVersion version, string? ifMatch)
    {
        if (string.IsNullOrWhiteSpace(ifMatch))
            throw FoundationException.BadRequest("Требуется заголовок If-Match с ETag текущей версии.");
        if (!string.Equals(ifMatch.Trim(), Etag(version), StringComparison.Ordinal))
            throw FoundationException.Conflict("Версия объекта устарела.", "version_conflict");
    }

    private void CheckDraftIfMatch(DraftObject draft, string? ifMatch)
    {
        if (string.IsNullOrWhiteSpace(ifMatch))
            throw FoundationException.BadRequest("Требуется заголовок If-Match с ETag черновика.");
        if (!string.Equals(ifMatch.Trim(), DraftEtag(draft), StringComparison.Ordinal))
            throw FoundationException.Conflict("Черновик изменён другим запросом.", "version_conflict");
    }

    private void ValidateContent(string type, JsonElement content)
    {
        var errors = FoundationContent.Validate(type, content, catalog);
        if (errors.Count == 0) return;
        throw FoundationException.Validation("Нарушены правила содержимого объекта.",
            new Dictionary<string, string> { ["content"] = "invalid_content" });
    }

    private void ValidateContentOrThrow(string type, JsonElement content)
    {
        var errors = FoundationContent.Validate(type, content, catalog);
        if (errors.Count != 0) throw FoundationException.Validation(errors[0]);
    }
}
