using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GeoContext;

/// <summary>UUID версии объекта или положительный номер из прежнего формата.</summary>
[JsonConverter(typeof(VersionIdConverter))]
public readonly record struct VersionId
{
    private readonly Guid uuid;
    private readonly int number;

    /// <summary>Создаёт адрес версии по UUID.</summary>
    public VersionId(Guid value) => uuid = value;
    private VersionId(int value) => number = value;

    /// <summary>Создаёт независимый идентификатор новой версии.</summary>
    public static VersionId New() => new(Guid.NewGuid());

    /// <summary>UUID версии, если она создана в новом формате.</summary>
    public Guid? Uuid => IsUuid ? uuid : null;

    /// <summary>Указывает, что версия имеет UUID.</summary>
    public bool IsUuid => uuid != Guid.Empty;

    /// <summary>Проверяет заполненность адреса версии.</summary>
    public bool IsValid => IsUuid || number > 0;

    /// <summary>Возвращает номер для старого протокола документов.</summary>
    public int LegacyNumber => !IsUuid ? number : throw new InvalidOperationException("Версия имеет UUID.");

    /// <summary>Сохраняет числовую версию прежнего формата.</summary>
    public static implicit operator VersionId(int value) => new(value);

    /// <summary>Разбирает параметр маршрута или строковый UUID.</summary>
    public static bool TryParse(string? value, out VersionId result)
    {
        if (Guid.TryParseExact(value, "D", out var id) && id != Guid.Empty)
        {
            result = new VersionId(id);
            return true;
        }
        result = default;
        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var n) || n <= 0)
            return false;
        result = n;
        return true;
    }

    /// <inheritdoc/>
    public override string ToString() => IsUuid ? uuid.ToString("D") : number.ToString(CultureInfo.InvariantCulture);
}

/// <summary>Сохраняет исходный тип JSON для воспроизведения подписей прежних версий.</summary>
public sealed class VersionIdConverter : JsonConverter<VersionId>
{
    /// <inheritdoc/>
    public override VersionId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out var number) && number > 0)
            return number;
        if (reader.TokenType == JsonTokenType.String && VersionId.TryParse(reader.GetString(), out var id) && id.IsUuid)
            return id;
        throw new JsonException("Ожидается UUID версии или прежний положительный номер.");
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, VersionId value, JsonSerializerOptions options)
    {
        if (value.IsUuid) writer.WriteStringValue(value.ToString());
        else writer.WriteNumberValue(value.LegacyNumber);
    }
}
