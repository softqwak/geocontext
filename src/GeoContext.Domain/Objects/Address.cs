using System.Text.Json;
using System.Text.Json.Serialization;

namespace GeoContext;

/// <summary>Точный адрес состояния информационного объекта.</summary>
public readonly record struct Address(Guid Id, [property: JsonIgnore] VersionId Version)
{
    /// <summary>Идентификатор новой версии.</summary>
    [JsonPropertyName("versionId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? Uuid
    {
        get => Version.Uuid;
        init
        {
            if (Version.IsValid || value == null || value == Guid.Empty) throw new JsonException();
            Version = new VersionId(value.Value);
        }
    }

    /// <summary>Номер только для ранее подписанных адресов и протокола документов.</summary>
    [JsonPropertyName("version"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? LegacyVersion
    {
        get => Version.IsUuid ? null : Version.LegacyNumber;
        init
        {
            if (Version.IsValid || value is null or <= 0) throw new JsonException();
            Version = value.Value;
        }
    }
}
