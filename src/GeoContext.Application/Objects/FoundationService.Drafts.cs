using System.Collections.Immutable;

namespace GeoContext;

public sealed partial class FoundationService
{
    /// <summary>Создаёт черновик объекта до первой подписи с редактируемой политикой.</summary>
    /// <param name="did">DID сеанса.</param>
    /// <param name="input">Данные черновика.</param>
    /// <returns>Черновик.</returns>
    public DraftView CreateDraft(string did, DraftInput input)
    {
        if (input.Type is not (ObjectTypes.Research or ObjectTypes.Question or ObjectTypes.Material or ObjectTypes.Template))
            throw FoundationException.Validation("Черновики поддерживаются для исследования, вопроса, материала и шаблона.");
        if (!catalog.IsKnown(input.Type)) throw FoundationException.Validation("Неизвестный вид объекта.");
        ValidateContent(input.Type, input.Content);
        var access = Access(did);
        PolicyDocument policy;
        if (input.DerivedFrom is Address derived)
        {
            var source = access.Require(derived);
            if (source.Type != input.Type)
                throw FoundationException.Validation("Производный черновик должен иметь тот же вид, что исходный объект.");
            access.RequireDerive(source);
        }
        if (input.Policy?.Permissions != null)
            policy = PolicyDocument.Create(input.Policy.Permissions, did,
                new PolicyOrigin("author_explicit", input.InheritFrom ?? input.DerivedFrom), null);
        else if (input.InheritFrom is Address inherit)
            policy = PolicyDocument.Create(access.Require(inherit).Policy.Permissions,
                access.Require(inherit).Policy.AuthorDid, new PolicyOrigin("inherited", inherit), null);
        else if (input.DerivedFrom is Address derivedFrom)
        {
            var source = access.Require(derivedFrom);
            policy = PolicyDocument.Create(source.Policy.Permissions, source.Policy.AuthorDid,
                new PolicyOrigin("derived", derivedFrom), null);
        }
        else
        {
            var defaults = store.GetDefaultPolicy(did)?.Permissions ?? DefaultPermissions();
            policy = PolicyDocument.Create(defaults, did, new PolicyOrigin("author_default"), null);
        }
        var now = DateTimeOffset.UtcNow;
        var draft = new DraftObject(Guid.NewGuid(), input.Type, did, input.Content.Clone(), policy, now, now,
            input.DerivedFrom);
        store.SaveDraft(draft);
        return ToDraftView(draft, access);
    }

    /// <summary>Читает собственный черновик.</summary>
    /// <param name="did">DID сеанса.</param>
    /// <param name="id">Идентификатор черновика.</param>
    /// <returns>Черновик.</returns>
    public DraftView GetDraft(string did, Guid id)
    {
        var draft = store.FindDraft(id);
        if (draft == null || draft.CreatorDid != did) throw FoundationException.NotFound();
        return ToDraftView(draft, Access(did));
    }

    /// <summary>Меняет содержимое или политику черновика до подписи.</summary>
    /// <param name="did">DID сеанса.</param>
    /// <param name="id">Идентификатор черновика.</param>
    /// <param name="input">Изменения.</param>
    /// <param name="ifMatch">ETag черновика.</param>
    /// <returns>Изменённый черновик.</returns>
    public DraftView UpdateDraft(string did, Guid id, UpdateDraftInput input, string? ifMatch)
    {
        var draft = store.FindDraft(id);
        if (draft == null || draft.CreatorDid != did) throw FoundationException.NotFound();
        CheckDraftIfMatch(draft, ifMatch);
        var content = input.Content ?? draft.Content;
        ValidateContent(draft.Type, content);
        var policy = draft.Policy;
        if (input.Policy?.Permissions != null)
            policy = PolicyDocument.Create(input.Policy.Permissions, did,
                new PolicyOrigin("author_explicit", draft.Policy.Origin.From), null);
        var next = draft with
        {
            Content = content.Clone(), Policy = policy, UpdatedAt = DateTimeOffset.UtcNow
        };
        store.SaveDraft(next);
        return ToDraftView(next, Access(did));
    }

    /// <summary>Подписывает черновик первой версией как автор и фиксирует политику.</summary>
    /// <param name="did">DID сеанса.</param>
    /// <param name="id">Идентификатор черновика.</param>
    /// <returns>Подписанная версия.</returns>
    public ObjectView SignDraft(string did, Guid id)
    {
        var draft = store.FindDraft(id);
        if (draft == null || draft.CreatorDid != did) throw FoundationException.NotFound();
        var access = Access(did);
        var prepared = PrepareObject(access, draft.Type, draft.Content);
        var now = DateTimeOffset.UtcNow;
        var inherited = ImmutableArray<AuthorRecord>.Empty;
        if (draft.DerivedFrom is Address derived)
        {
            var source = access.Require(derived);
            inherited = InheritAuthors(source.Authors, source.Key);
        }
        var role = inherited.IsEmpty || inherited.Any(a => a.Did == did) ? SignatureRoles.Author : SignatureRoles.Coauthor;
        var key = new Address(draft.Id, VersionId.New());
        if (store.FindById(key.Id).Length != 0) throw FoundationException.Conflict("Версия уже существует.");
        var policy = FixedPolicy(draft.Policy, now);
        var version = MakeSignedVersion(key, draft.Type, did, prepared.Content, policy, inherited, null,
            draft.DerivedFrom, prepared.Links, did, role, now);
        store.Append(version);
        store.DeleteDraft(draft.Id);
        return ToView(version, Access(did));
    }

    /// <summary>Удаляет неопубликованный черновик.</summary>
    /// <param name="did">DID сеанса.</param>
    /// <param name="id">Идентификатор черновика.</param>
    /// <param name="ifMatch">ETag черновика.</param>
    public void DeleteDraft(string did, Guid id, string? ifMatch)
    {
        var draft = store.FindDraft(id);
        if (draft == null || draft.CreatorDid != did) throw FoundationException.NotFound();
        CheckDraftIfMatch(draft, ifMatch);
        store.DeleteDraft(id);
    }
}
