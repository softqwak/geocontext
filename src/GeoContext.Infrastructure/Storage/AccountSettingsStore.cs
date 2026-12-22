using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace GeoContext;

/// <summary>Хранилище настроек личного кабинета в geo.db поверх общего подключения Store.</summary>
public sealed class AccountSettingsStore(Store db) : IAccountSettingsStore
{
    private SqliteConnection Connection()
    {
        var connection = (SqliteConnection)db.Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open) connection.Open();
        return connection;
    }

    /// <inheritdoc/>
    public StoredAccountSetting? Get(string key)
    {
        using var command = Connection().CreateCommand();
        command.CommandText = "SELECT Key, Version, Body, UpdatedAt FROM AccountSettings WHERE Key=$key";
        command.Parameters.AddWithValue("$key", key);
        using var reader = command.ExecuteReader();
        if (!reader.Read()) return null;
        return new StoredAccountSetting(
            reader.GetString(0),
            reader.GetInt32(1),
            reader.GetString(2),
            DateTimeOffset.Parse(reader.GetString(3), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind));
    }

    /// <inheritdoc/>
    public void Save(StoredAccountSetting setting)
    {
        using var command = Connection().CreateCommand();
        command.CommandText = """
            INSERT INTO AccountSettings(Key, Version, Body, UpdatedAt)
            VALUES($key, $version, $body, $updated)
            ON CONFLICT(Key) DO UPDATE SET
                Version=excluded.Version, Body=excluded.Body, UpdatedAt=excluded.UpdatedAt
            """;
        command.Parameters.AddWithValue("$key", setting.Key);
        command.Parameters.AddWithValue("$version", setting.Version);
        command.Parameters.AddWithValue("$body", setting.Body);
        command.Parameters.AddWithValue("$updated", setting.UpdatedAt.ToString("O", CultureInfo.InvariantCulture));
        command.ExecuteNonQuery();
    }

    /// <inheritdoc/>
    public void Delete(string key)
    {
        using var command = Connection().CreateCommand();
        command.CommandText = "DELETE FROM AccountSettings WHERE Key=$key";
        command.Parameters.AddWithValue("$key", key);
        command.ExecuteNonQuery();
    }
}
