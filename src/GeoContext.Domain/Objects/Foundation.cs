using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GeoContext;

/// <summary>Базовые виды информационных объектов первого этапа.</summary>
public static class ObjectTypes
{
    /// <summary>Исследование.</summary>
    public const string Research = "research";
    /// <summary>Вопрос исследования.</summary>
    public const string Question = "question";
    /// <summary>Материал: документ или GeoJSON.</summary>
    public const string Material = "material";
    /// <summary>Шаблон каркаса исследования.</summary>
    public const string Template = "template";
    /// <summary>Запуск исследования.</summary>
    public const string Run = "run";
    /// <summary>Отчёт запуска.</summary>
    public const string Report = "report";
    /// <summary>Подписанное утверждение на основе результатов исследований.</summary>
    public const string Statement = "statement";
}

/// <summary>Имена прав матрицы политики.</summary>
public static class Rights
{
    /// <summary>Обнаруживать объект и читать его содержимое.</summary>
    public const string View = "view";
    /// <summary>Включать версию по ссылке, цитировать и использовать в запуске.</summary>
    public const string Use = "use";
    /// <summary>Создавать производный объект с наследованием авторов и политики.</summary>
    public const string Derive = "derive";
    /// <summary>Создавать новые версии и подписывать вклад соавтором.</summary>
    public const string Supplement = "supplement";

    /// <summary>Базовые права первого этапа в стабильном порядке.</summary>
    public static readonly ImmutableArray<string> Base = [View, Use, Derive, Supplement];
}

/// <summary>Роли подписи информационного объекта.</summary>
public static class SignatureRoles
{
    /// <summary>Автор создания объекта или производного вклада.</summary>
    public const string Author = "author";
    /// <summary>Соавтор, явно подписавший вклад после разрешённой правки.</summary>
    public const string Coauthor = "coauthor";
    /// <summary>Редактор новой версии без включения в авторы.</summary>
    public const string Editor = "editor";
}

/// <summary>Состояния запуска.</summary>
public static class RunStates
{
    /// <summary>Запуск ожидает выполнения.</summary>
    public const string Queued = "queued";
    /// <summary>Запуск выполняется.</summary>
    public const string Running = "running";
    /// <summary>Запуск успешно завершён.</summary>
    public const string Succeeded = "succeeded";
    /// <summary>Запуск завершён техническим сбоем.</summary>
    public const string Failed = "failed";
}

/// <summary>Формальная схема статуса ответа по вопросу отчёта.</summary>
public static class ReportStatuses
{
    /// <summary>Получен содержательный ответ.</summary>
    public const string Answered = "answered";
    /// <summary>Получен частичный ответ.</summary>
    public const string Partial = "partial";
    /// <summary>Данных недостаточно для вывода.</summary>
    public const string InsufficientData = "insufficient_data";
    /// <summary>В доступных материалах ответа нет.</summary>
    public const string NoAnswer = "no_answer";
    /// <summary>Ошибка выполнения по вопросу.</summary>
    public const string Failed = "failed";

    /// <summary>Допустимые значения статуса.</summary>
    public static readonly ImmutableArray<string> All = [Answered, Partial, InsufficientData, NoAnswer, Failed];

    /// <summary>Проверяет допустимость статуса.</summary>
    /// <param name="status">Проверяемое значение.</param>
    /// <returns>Истина для значения из перечисления.</returns>
    public static bool IsValid(string? status) => status != null && All.Contains(status);
}

/// <summary>Способы подписи версии.</summary>
public static class SignatureSchemes
{
    /// <summary>Подпись ключом, открытая часть которого входит в DID агента.</summary>
    public const string Did = "did:cybercore";
    /// <summary>Аттестация узла для DID агента, прошедшего проверенный сеанс.</summary>
    public const string SessionAttested = "session-attested";
}

/// <summary>Описание зарегистрированного вида объекта для расширения новыми типами.</summary>
/// <param name="Type">Стабильный код вида.</param>
/// <param name="Validate">Необязательная проверка содержимого. Возвращает список ошибок.</param>
public sealed record ObjectTypeDefinition(string Type, Func<JsonElement, IReadOnlyList<string>>? Validate = null);

/// <summary>Реестр видов объектов. Новые виды регистрируются без изменения ядра версий и подписей.</summary>
public interface IObjectTypeCatalog
{
    /// <summary>Все зарегистрированные виды.</summary>
    IReadOnlyCollection<string> Types { get; }
    /// <summary>Проверяет наличие вида.</summary>
    /// <param name="type">Код вида.</param>
    /// <returns>Истина, если вид зарегистрирован.</returns>
    bool IsKnown(string type);
    /// <summary>Возвращает описание вида либо null.</summary>
    /// <param name="type">Код вида.</param>
    /// <returns>Описание вида.</returns>
    ObjectTypeDefinition? Find(string type);
}

/// <summary>Расширяемый реестр видов информационных объектов.</summary>
public sealed class ObjectTypeCatalog : IObjectTypeCatalog
{
    private readonly Dictionary<string, ObjectTypeDefinition> definitions = new(StringComparer.Ordinal);

    /// <summary>Создаёт реестр с базовыми видами первого этапа.</summary>
    public static ObjectTypeCatalog CreateDefault()
    {
        var catalog = new ObjectTypeCatalog();
        foreach (var type in new[] { ObjectTypes.Research, ObjectTypes.Question, ObjectTypes.Material,
                     ObjectTypes.Template, ObjectTypes.Run, ObjectTypes.Report, ObjectTypes.Statement })
            catalog.Register(new ObjectTypeDefinition(type));
        return catalog;
    }

    /// <inheritdoc/>
    public IReadOnlyCollection<string> Types => definitions.Keys;

    /// <summary>Регистрирует новый вид объекта.</summary>
    /// <param name="definition">Описание вида.</param>
    public void Register(ObjectTypeDefinition definition)
    {
        if (string.IsNullOrWhiteSpace(definition.Type))
            throw new ArgumentException("Вид объекта не задан.", nameof(definition));
        definitions[definition.Type] = definition;
    }

    /// <inheritdoc/>
    public bool IsKnown(string type) => definitions.ContainsKey(type);

    /// <inheritdoc/>
    public ObjectTypeDefinition? Find(string type) => definitions.GetValueOrDefault(type);
}

/// <summary>Происхождение политики.</summary>
/// <param name="Kind">author_default, author_explicit, inherited или derived.</param>
/// <param name="From">Адрес версии-источника для наследования или производного объекта.</param>
public sealed record PolicyOrigin(string Kind, Address? From = null);

/// <summary>Неизменяемая политика версии информационного объекта.</summary>
/// <param name="Id">Стабильный идентификатор набора прав.</param>
/// <param name="Version">Версия политики.</param>
/// <param name="Permissions">Матрица прав, включая базовые и дополнительные права.</param>
/// <param name="AuthorDid">DID автора политики.</param>
/// <param name="Origin">Происхождение политики.</param>
/// <param name="Fixed">Политика зафиксирована подписью.</param>
/// <param name="FixedAt">Время фиксации политики.</param>
public sealed record PolicyDocument(
    string Id,
    int Version,
    Dictionary<string, bool> Permissions,
    string AuthorDid,
    PolicyOrigin Origin,
    bool Fixed,
    DateTimeOffset? FixedAt = null)
{
    /// <summary>Проверяет наличие права.</summary>
    /// <param name="right">Имя права.</param>
    /// <returns>Истина, если право разрешено.</returns>
    public bool Allows(string right) => Permissions.TryGetValue(right, out var allowed) && allowed;

    /// <summary>Сравнивает матрицу, автора и происхождение политики.</summary>
    /// <param name="other">Другая политика.</param>
    /// <returns>Истина при совпадении неизменяемых полей.</returns>
    public bool SameImmutableAs(PolicyDocument other)
    {
        if (AuthorDid != other.AuthorDid || Origin.Kind != other.Origin.Kind || Origin.From != other.Origin.From ||
            Permissions.Count != other.Permissions.Count) return false;
        return Permissions.All(pair =>
            other.Permissions.TryGetValue(pair.Key, out var value) && value == pair.Value);
    }

    /// <summary>Создаёт снимок политики с детерминированным идентификатором.</summary>
    /// <param name="permissions">Матрица прав.</param>
    /// <param name="authorDid">Автор политики.</param>
    /// <param name="origin">Происхождение.</param>
    /// <param name="fixedAt">Момент фиксации либо null до подписи.</param>
    /// <returns>Новый снимок политики.</returns>
    public static PolicyDocument Create(IReadOnlyDictionary<string, bool> permissions, string authorDid,
        PolicyOrigin origin, DateTimeOffset? fixedAt = null)
    {
        var normalized = Normalize(permissions);
        var material = new
        {
            permissions = normalized.OrderBy(x => x.Key, StringComparer.Ordinal)
                .Select(x => new[] { x.Key, x.Value ? "1" : "0" }).ToArray(),
            authorDid, originKind = origin.Kind, originFrom = origin.From
        };
        var element = JsonSerializer.SerializeToElement(material, FoundationJson.Options);
        var hash = CanonicalJson.Hash(CanonicalJson.Encode(element));
        return new PolicyDocument("pol:" + hash[..32], 1, normalized, authorDid, origin, fixedAt != null, fixedAt);
    }

    /// <summary>Приводит словарь прав к стабильному виду с обязательными базовыми правами.</summary>
    /// <param name="permissions">Исходный словарь или null.</param>
    /// <returns>Новый словарь прав.</returns>
    public static Dictionary<string, bool> Normalize(IReadOnlyDictionary<string, bool>? permissions)
    {
        var result = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (var right in Rights.Base) result[right] = false;
        if (permissions != null)
            foreach (var pair in permissions)
                if (!string.IsNullOrWhiteSpace(pair.Key)) result[pair.Key] = pair.Value;
        return result;
    }
}

/// <summary>Запись авторства версии: из подписи или унаследованная от исходного объекта.</summary>
/// <param name="Did">DID агента-автора.</param>
/// <param name="Role">author или coauthor.</param>
/// <param name="Since">Время подписи или исходной атрибуции.</param>
/// <param name="FirstVersion">Первая версия, в которой появился автор.</param>
/// <param name="Origin">signature или inherited.</param>
/// <param name="From">Адрес исходного объекта для унаследованной атрибуции.</param>
public sealed record AuthorRecord(
    string Did,
    string Role,
    DateTimeOffset Since,
    VersionId FirstVersion,
    string Origin,
    Address? From = null);

/// <summary>Подпись версии с криптографическими данными для последующей проверки.</summary>
/// <param name="SignerDid">DID подписавшего агента.</param>
/// <param name="Role">author, coauthor или editor.</param>
/// <param name="SignedAt">Время подписи в UTC.</param>
/// <param name="Algorithm"> Алгоритм подписи.</param>
/// <param name="KeyId">DID ключа проверки.</param>
/// <param name="Scheme">Схема подписи.</param>
/// <param name="PayloadHash">SHA-256 канонического payload версии.</param>
/// <param name="Signature">Подпись P1363 в Base64.</param>
/// <param name="Verified">Результат проверки на сервере.</param>
public sealed record SignatureRecord(
    string SignerDid,
    string Role,
    DateTimeOffset SignedAt,
    string Algorithm,
    string KeyId,
    string Scheme,
    string PayloadHash,
    string Signature,
    bool Verified);

/// <summary>Версия информационного объекта как неизменяемый снимок.</summary>
/// <param name="Key">Точный адрес версии.</param>
/// <param name="Type">Вид объекта.</param>
/// <param name="HomeDid">DID агента, в хранилище которого создан объект.</param>
/// <param name="Content">Содержимое вида.</param>
/// <param name="Policy">Зафиксированная или черновая политика.</param>
/// <param name="Authors">Авторы и соавторы версии.</param>
/// <param name="Signatures">Подписи версии.</param>
/// <param name="CreatedAt">Время создания версии.</param>
/// <param name="UpdatedAt">Время последнего изменения записи.</param>
/// <param name="Previous">Предыдущая версия того же объекта.</param>
/// <param name="DerivedFrom">Исходная версия для производного объекта.</param>
/// <param name="Links">Ссылки на использованные версии других объектов.</param>
/// <param name="PayloadHash">Хеш канонической формы версии.</param>
public sealed record InformationObjectVersion(
    Address Key,
    string Type,
    string HomeDid,
    JsonElement Content,
    PolicyDocument Policy,
    ImmutableArray<AuthorRecord> Authors,
    ImmutableArray<SignatureRecord> Signatures,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    Address? Previous,
    Address? DerivedFrom,
    ImmutableArray<Address> Links,
    string PayloadHash)
{
    /// <summary>Когда этот узел впервые принял версию. Для старых записей неизвестно.</summary>
    public DateTimeOffset? KnownAt { get; init; }
}

/// <summary>Неопубликованный черновик до первой подписи.</summary>
/// <param name="Id">Идентификатор будущего объекта.</param>
/// <param name="Type">Вид объекта.</param>
/// <param name="CreatorDid">DID создателя черновика.</param>
/// <param name="Content">Редактируемое содержимое.</param>
/// <param name="Policy">Редактируемая до подписи политика.</param>
/// <param name="CreatedAt">Время создания.</param>
/// <param name="UpdatedAt">Время изменения.</param>
/// <param name="DerivedFrom">Исходная версия для производного черновика.</param>
public sealed record DraftObject(
    Guid Id,
    string Type,
    string CreatorDid,
    JsonElement Content,
    PolicyDocument Policy,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    Address? DerivedFrom = null);

/// <summary>Связь агентов в окружении (контрагенты).</summary>
/// <param name="AgentA">Первый DID в каноническом порядке.</param>
/// <param name="AgentB">Второй DID в каноническом порядке.</param>
/// <param name="Active">Связь активна.</param>
/// <param name="CreatedAt">Время установления.</param>
/// <param name="UpdatedAt">Время последнего изменения.</param>
public sealed record CounterpartyLink(string AgentA, string AgentB, bool Active, DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
    /// <summary>Возвращает DID второй стороны для указанного агента.</summary>
    /// <param name="agentDid">DID текущего агента.</param>
    /// <returns>DID контрагента либо null.</returns>
    public string? Other(string agentDid) => agentDid == AgentA ? AgentB : agentDid == AgentB ? AgentA : null;
}

/// <summary>Каноническое представление JSON для подписи версии.</summary>
public static class CanonicalJson
{
    /// <summary>Кодирует JSON с сортировкой свойств объектов.</summary>
    /// <param name="element">Элемент JSON.</param>
    /// <returns>Строка канонического JSON.</returns>
    public static string Encode(JsonElement element)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
            Write(writer, element);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>Вычисляет SHA-256 строки в нижнем hex.</summary>
    /// <param name="text">Строка UTF-8.</param>
    /// <returns>Хеш в шестнадцатеричном виде.</returns>
    public static string Hash(string text) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    private static void Write(Utf8JsonWriter writer, JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (var property in element.EnumerateObject().OrderBy(p => p.Name, StringComparer.Ordinal))
                {
                    writer.WritePropertyName(property.Name);
                    Write(writer, property.Value);
                }
                writer.WriteEndObject();
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in element.EnumerateArray()) Write(writer, item);
                writer.WriteEndArray();
                break;
            case JsonValueKind.String:
                writer.WriteStringValue(element.GetString());
                break;
            case JsonValueKind.Number:
                writer.WriteRawValue(element.GetRawText());
                break;
            case JsonValueKind.True:
                writer.WriteBooleanValue(true);
                break;
            case JsonValueKind.False:
                writer.WriteBooleanValue(false);
                break;
            default:
                writer.WriteNullValue();
                break;
        }
    }
}

/// <summary>Каноническая форма и хеш версии объекта.</summary>
public static class ObjectPayload
{
    /// <summary>Вычисляет хеш версии без списка подписей.</summary>
    /// <param name="version">Версия объекта.</param>
    /// <returns>SHA-256 в нижнем hex.</returns>
    public static string Hash(InformationObjectVersion version)
    {
        var payload = new
        {
            id = version.Key.Id,
            versionId = version.Key.Version.Uuid,
            version = version.Key.Version.IsUuid ? (int?)null : version.Key.Version.LegacyNumber,
            type = version.Type,
            homeDid = version.HomeDid,
            content = version.Content,
            policy = version.Policy,
            authors = version.Authors,
            previous = version.Previous,
            derivedFrom = version.DerivedFrom,
            links = version.Links,
            createdAt = version.CreatedAt
        };
        var element = JsonSerializer.SerializeToElement(payload, FoundationJson.Options);
        return CanonicalJson.Hash(CanonicalJson.Encode(element));
    }
}

/// <summary>Каноническое сообщение подписи версии объекта.</summary>
public static class SignatureMessage
{
    /// <summary>Формирует сообщение для подписи P-256.</summary>
    /// <param name="payloadHash">Хеш канонической версии.</param>
    /// <param name="signerDid">DID подписанта.</param>
    /// <param name="role">Роль подписи.</param>
    /// <param name="signedAt">Время подписи.</param>
    /// <param name="keyId">DID ключа проверки.</param>
    /// <returns>Байты сообщения UTF-8.</returns>
    public static byte[] Build(string payloadHash, string signerDid, string role, DateTimeOffset signedAt, string keyId)
    {
        var message = FormattableString.Invariant(
            $"GEOCONTEXT-OBJECT-SIGNATURE/1\n{payloadHash}\n{signerDid}\n{role}\n{signedAt.UtcDateTime:O}\n{keyId}");
        return Encoding.UTF8.GetBytes(message);
    }
}

/// <summary>Общие параметры JSON доменной модели.</summary>
public static class FoundationJson
{
    /// <summary>Параметры сериализации с camelCase и без экранирования кириллицы.</summary>
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };
}
