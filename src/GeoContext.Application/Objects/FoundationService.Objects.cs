using System.Collections.Immutable;

namespace GeoContext;

public sealed partial class FoundationService
{
    /// <summary>Создаёт и подписывает объект расширяемого вида, зарегистрированного в каталоге.</summary>
    /// <param name="did">DID сеанса.</param>
    /// <param name="input">Вид, содержимое, политика и ссылки.</param>
    /// <returns>Подписанная версия.</returns>
    public ObjectView CreateObject(string did, GenericObjectInput input)
    {
        if (!catalog.IsKnown(input.Type)) throw FoundationException.Validation("Неизвестный вид объекта.");
        if (input.Type is ObjectTypes.Run or ObjectTypes.Report or ObjectTypes.Statement)
            throw FoundationException.Validation("Запуск, отчёт и утверждение создаются только штатными операциями.");
        var access = Access(did);
        var prepared = PrepareObject(access, input.Type, input.Content);
        var now = DateTimeOffset.UtcNow;
        ImmutableArray<AuthorRecord> inherited = [];
        PolicyDocument policy;
        if (input.DerivedFrom is Address derived)
        {
            var source = access.Require(derived);
            if (source.Type != input.Type)
                throw FoundationException.Validation("Производный объект должен иметь тот же вид, что исходный.");
            access.RequireDerive(source);
            inherited = InheritAuthors(source.Authors, source.Key);
            policy = input.Policy?.Permissions != null
                ? PolicyDocument.Create(input.Policy.Permissions, did, new PolicyOrigin("author_explicit", derived), now)
                : PolicyDocument.Create(source.Policy.Permissions, source.Policy.AuthorDid,
                    new PolicyOrigin("derived", derived), now);
        }
        else if (input.InheritFrom is Address inherit)
        {
            var source = access.Require(inherit);
            policy = input.Policy?.Permissions != null
                ? PolicyDocument.Create(input.Policy.Permissions, did, new PolicyOrigin("author_explicit", inherit), now)
                : PolicyDocument.Create(source.Policy.Permissions, source.Policy.AuthorDid,
                    new PolicyOrigin("inherited", inherit), now);
        }
        else
            policy = ResolvePolicyForNew(did, input.Policy, null, null, "inherited", now);
        var links = prepared.Links.ToList();
        if (input.Links != null)
            foreach (var link in input.Links)
            {
                if (links.Contains(link)) continue;
                if (input.Type is ObjectTypes.Question or ObjectTypes.Research or ObjectTypes.Template)
                    throw FoundationException.Validation("Связи должны соответствовать содержимому объекта.");
                access.Require(link);
                links.Add(link);
            }
        var role = inherited.IsEmpty || inherited.Any(a => a.Did == did)
            ? SignatureRoles.Author : SignatureRoles.Coauthor;
        var key = new Address(Guid.NewGuid(), VersionId.New());
        var version = MakeSignedVersion(key, input.Type, did, prepared.Content, policy, inherited, null,
            input.DerivedFrom, [.. links], did, role, now);
        store.Append(version);
        return ToView(version, Access(did));
    }

    // ---------------- Материалы ----------------

    /// <summary>Создаёт подписанный материал от имени текущего агента.</summary>
    /// <param name="did">DID сеанса.</param>
    /// <param name="input">Данные материала.</param>
    /// <returns>Подписанная версия.</returns>
    public ObjectView CreateMaterial(string did, MaterialInput input) =>
        CreateMaterial(did, input, Guid.NewGuid());

    // Привязка файла к ID материала исключает чтение чужого оригинала по известному SHA.
    internal static string PdfStorageKey(Guid id, string sha) =>
        Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes($"material-pdf/{id:D}/{sha}")));

    /// <summary>Сохраняет оригинальный PDF и подписывает материал с извлечённым текстом.</summary>
    public ObjectView CreatePdf(string did, string name, byte[] bytes, PolicySpec? policy, IDocumentStorage files)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        var pages = PdfText.Read(stream);
        var sha = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes));
        var input = new MaterialInput("document", name, "application/pdf",
            string.Join("\n\n", pages.Select(page => page.Text)), Sha256: sha, Policy: policy);
        var id = Guid.NewGuid();
        files.Save(bytes, PdfStorageKey(id, sha));
        return CreateMaterial(did, input, id);
    }

    /// <summary>Читает PDF после проверки прав на запрошенную версию материала.</summary>
    public byte[]? ReadPdf(string did, Address key, IDocumentStorage files)
    {
        var view = GetTyped(did, ObjectTypes.Material, key);
        var content = FoundationContent.Parse<MaterialContent>(view.Content);
        return content is { MediaType: "application/pdf", Sha256: { } sha }
            ? files.Read(PdfStorageKey(key.Id, sha)) : null;
    }

    private ObjectView CreateMaterial(string did, MaterialInput input, Guid id)
    {
        var now = DateTimeOffset.UtcNow;
        var content = FoundationContent.ToElement(new MaterialContent(input.Kind, input.Title,
            input.MediaType ?? (input.Kind == "geojson" ? "application/geo+json" : "text/plain"),
            input.Text, input.GeoJson, input.Sha256));
        ValidateContentOrThrow(ObjectTypes.Material, content);
        var policy = ResolvePolicyForNew(did, input.Policy, null, null, "inherited", now);
        var key = new Address(id, VersionId.New());
        var version = MakeSignedVersion(key, ObjectTypes.Material, did, content, policy, [], null, null, [], did,
            SignatureRoles.Author, now);
        store.Append(version);
        return ToView(version, Access(did));
    }

    /// <summary>Создаёт новую версию материала; политика и авторы сохраняются, подпись фиксирует редактора.</summary>
    /// <param name="did">DID сеанса.</param>
    /// <param name="key">Текущая версия материала.</param>
    /// <param name="input">Изменения.</param>
    /// <param name="ifMatch">ETag текущей версии.</param>
    /// <returns>Новая версия.</returns>
    public ObjectView UpdateMaterial(string did, Address key, UpdateMaterialInput input, string? ifMatch)
    {
        var access = Access(did);
        var current = access.Require(key, ObjectTypes.Material);
        access.RequireSupplement(current);
        CheckIfMatch(current, ifMatch);
        var old = FoundationContent.Parse<MaterialContent>(current.Content);
        var next = new MaterialContent(input.Kind ?? old.Kind, input.Title ?? old.Title, input.MediaType ?? old.MediaType,
            input.Text ?? old.Text, input.ClearGeoJson ? null : input.GeoJson ?? old.GeoJson, input.Sha256 ?? old.Sha256);
        var content = FoundationContent.ToElement(next);
        ValidateContentOrThrow(ObjectTypes.Material, content);
        var version = MakeNextVersion(current, content, [], did, SignatureRoles.Editor, DateTimeOffset.UtcNow);
        store.Append(version);
        return ToView(version, Access(did));
    }
}
