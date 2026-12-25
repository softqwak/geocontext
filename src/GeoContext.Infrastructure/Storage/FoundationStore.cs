using System.Data.Common;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace GeoContext;

/// <summary>Хранилище сервисной основы в geo.db поверх общей базы.</summary>
public sealed class FoundationStore(Store db) : IFoundationStore
{
    private DbConnection Connection()
    {
        var connection = db.Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open) connection.Open();
        return connection;
    }

    private static SqliteCommand Command(DbConnection connection, string sql, DbTransaction? transaction = null)
    {
        var command = connection.CreateCommand();
        command.CommandText = sql;
        if (transaction != null) command.Transaction = (SqliteTransaction)transaction;
        return (SqliteCommand)command;
    }

    private static void Add(SqliteCommand command, string name, object? value) =>
        command.Parameters.AddWithValue(name, value ?? DBNull.Value);

    /// <inheritdoc/>
    public InformationObjectVersion[] ReadObjects()
    {
        using var command = Command(Connection(), "SELECT Body FROM InformationObjects ORDER BY rowid");
        using var reader = command.ExecuteReader();
        var result = new List<InformationObjectVersion>();
        while (reader.Read())
            result.Add(JsonSerializer.Deserialize<InformationObjectVersion>(reader.GetString(0), FoundationJson.Options)!);
        return result.ToArray();
    }

    /// <inheritdoc/>
    public InformationObjectVersion? Find(Address key)
    {
        using var command = Command(Connection(),
            "SELECT Body FROM InformationObjects WHERE ObjectId=$id AND VersionId=$version");
        Add(command, "$id", key.Id.ToString());
        Add(command, "$version", key.Version.ToString());
        using var reader = command.ExecuteReader();
        return reader.Read()
            ? JsonSerializer.Deserialize<InformationObjectVersion>(reader.GetString(0), FoundationJson.Options)
            : null;
    }

    /// <inheritdoc/>
    public InformationObjectVersion[] FindById(Guid id)
    {
        using var command = Command(Connection(),
            "SELECT Body FROM InformationObjects WHERE ObjectId=$id ORDER BY rowid");
        Add(command, "$id", id.ToString());
        using var reader = command.ExecuteReader();
        var result = new List<InformationObjectVersion>();
        while (reader.Read())
            result.Add(JsonSerializer.Deserialize<InformationObjectVersion>(reader.GetString(0), FoundationJson.Options)!);
        return result.ToArray();
    }

    /// <inheritdoc/>
    public void Append(params InformationObjectVersion[] rows)
    {
        var connection = Connection();
        using var transaction = connection.BeginTransaction();
        try
        {
            foreach (var row in rows)
            {
                if (!row.Key.Version.IsValid || row.Key.Id == Guid.Empty)
                    throw new InvalidOperationException("Некорректный адрес версии.");
                using var command = Command(connection, """
                    INSERT INTO InformationObjects(
                        ObjectId, VersionId, Type, HomeDid, Body, PayloadHash, PreviousVersionId,
                        CreatedAt, UpdatedAt, DerivedFromId, DerivedFromVersionId)
                    VALUES($id, $version, $type, $home, $body, $hash, $previous, $created, $updated, $fromId, $fromVersion)
                    """, transaction);
                Add(command, "$id", row.Key.Id.ToString());
                Add(command, "$version", row.Key.Version.ToString());
                Add(command, "$type", row.Type);
                Add(command, "$home", row.HomeDid);
                Add(command, "$body", JsonSerializer.Serialize(row, FoundationJson.Options));
                Add(command, "$hash", row.PayloadHash);
                Add(command, "$previous", row.Previous?.Version.ToString());
                Add(command, "$created", row.CreatedAt.ToString("O"));
                Add(command, "$updated", row.UpdatedAt.ToString("O"));
                Add(command, "$fromId", row.DerivedFrom?.Id.ToString());
                Add(command, "$fromVersion", row.DerivedFrom?.Version.ToString());
                command.ExecuteNonQuery();
            }
            transaction.Commit();
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == 19)
        {
            transaction.Rollback();
            throw FoundationException.Conflict("Версия объекта уже существует.", "version_conflict");
        }
    }

    /// <inheritdoc/>
    public DraftObject[] ReadDrafts()
    {
        using var command = Command(Connection(), "SELECT Body FROM ObjectDrafts ORDER BY rowid");
        using var reader = command.ExecuteReader();
        var result = new List<DraftObject>();
        while (reader.Read())
            result.Add(JsonSerializer.Deserialize<DraftObject>(reader.GetString(0), FoundationJson.Options)!);
        return result.ToArray();
    }

    /// <inheritdoc/>
    public DraftObject? FindDraft(Guid id)
    {
        using var command = Command(Connection(), "SELECT Body FROM ObjectDrafts WHERE Id=$id");
        Add(command, "$id", id.ToString());
        using var reader = command.ExecuteReader();
        return reader.Read()
            ? JsonSerializer.Deserialize<DraftObject>(reader.GetString(0), FoundationJson.Options)
            : null;
    }

    /// <inheritdoc/>
    public void SaveDraft(DraftObject draft)
    {
        using var command = Command(Connection(), """
            INSERT INTO ObjectDrafts(Id, Type, CreatorDid, Body, CreatedAt, UpdatedAt)
            VALUES($id, $type, $creator, $body, $created, $updated)
            ON CONFLICT(Id) DO UPDATE SET
                Type=excluded.Type, CreatorDid=excluded.CreatorDid, Body=excluded.Body, UpdatedAt=excluded.UpdatedAt
            """);
        Add(command, "$id", draft.Id.ToString());
        Add(command, "$type", draft.Type);
        Add(command, "$creator", draft.CreatorDid);
        Add(command, "$body", JsonSerializer.Serialize(draft, FoundationJson.Options));
        Add(command, "$created", draft.CreatedAt.ToString("O"));
        Add(command, "$updated", draft.UpdatedAt.ToString("O"));
        command.ExecuteNonQuery();
    }

    /// <inheritdoc/>
    public void DeleteDraft(Guid id)
    {
        using var command = Command(Connection(), "DELETE FROM ObjectDrafts WHERE Id=$id");
        Add(command, "$id", id.ToString());
        command.ExecuteNonQuery();
    }

    /// <inheritdoc/>
    public CounterpartyLink[] ReadLinks()
    {
        using var command = Command(Connection(),
            "SELECT AgentA, AgentB, Status, CreatedAt, UpdatedAt FROM CounterpartyLinks ORDER BY AgentA, AgentB");
        using var reader = command.ExecuteReader();
        var result = new List<CounterpartyLink>();
        while (reader.Read())
            result.Add(new CounterpartyLink(reader.GetString(0), reader.GetString(1), reader.GetString(2) == "active",
                DateTimeOffset.Parse(reader.GetString(3), System.Globalization.CultureInfo.InvariantCulture),
                DateTimeOffset.Parse(reader.GetString(4), System.Globalization.CultureInfo.InvariantCulture)));
        return result.ToArray();
    }

    /// <inheritdoc/>
    public void SaveLink(CounterpartyLink link)
    {
        using var command = Command(Connection(), """
            INSERT INTO CounterpartyLinks(AgentA, AgentB, Status, CreatedAt, UpdatedAt)
            VALUES($a, $b, $status, $created, $updated)
            ON CONFLICT(AgentA, AgentB) DO UPDATE SET
                Status=excluded.Status, UpdatedAt=excluded.UpdatedAt
            """);
        Add(command, "$a", link.AgentA);
        Add(command, "$b", link.AgentB);
        Add(command, "$status", link.Active ? "active" : "revoked");
        Add(command, "$created", link.CreatedAt.ToString("O"));
        Add(command, "$updated", link.UpdatedAt.ToString("O"));
        command.ExecuteNonQuery();
    }

    /// <inheritdoc/>
    public AgentPolicyDefault? GetDefaultPolicy(string did)
    {
        using var command = Command(Connection(),
            "SELECT Permissions, Version, UpdatedAt FROM AgentPolicyDefaults WHERE Did=$did");
        Add(command, "$did", did);
        using var reader = command.ExecuteReader();
        if (!reader.Read()) return null;
        var permissions = JsonSerializer.Deserialize<Dictionary<string, bool>>(reader.GetString(0),
                              FoundationJson.Options) ?? new Dictionary<string, bool>();
        return new AgentPolicyDefault(did, permissions, reader.GetInt32(1),
            DateTimeOffset.Parse(reader.GetString(2), System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <inheritdoc/>
    public void SaveDefaultPolicy(AgentPolicyDefault policy)
    {
        using var command = Command(Connection(), """
            INSERT INTO AgentPolicyDefaults(Did, Permissions, Version, UpdatedAt)
            VALUES($did, $permissions, $version, $updated)
            ON CONFLICT(Did) DO UPDATE SET
                Permissions=excluded.Permissions, Version=excluded.Version, UpdatedAt=excluded.UpdatedAt
            """);
        Add(command, "$did", policy.Did);
        Add(command, "$permissions", JsonSerializer.Serialize(policy.Permissions, FoundationJson.Options));
        Add(command, "$version", policy.Version);
        Add(command, "$updated", policy.UpdatedAt.ToString("O"));
        command.ExecuteNonQuery();
    }

    /// <inheritdoc/>
    public string? GetMetadata(string key)
    {
        using var command = Command(Connection(), "SELECT Value FROM FoundationMetadata WHERE Key=$key");
        Add(command, "$key", key);
        using var reader = command.ExecuteReader();
        return reader.Read() ? reader.GetString(0) : null;
    }

    /// <inheritdoc/>
    public void SetMetadata(string key, string value)
    {
        using var command = Command(Connection(), """
            INSERT INTO FoundationMetadata(Key, Value) VALUES($key, $value)
            ON CONFLICT(Key) DO UPDATE SET Value=excluded.Value
            """);
        Add(command, "$key", key);
        Add(command, "$value", value);
        command.ExecuteNonQuery();
    }

    /// <inheritdoc/>
    public IdempotencyRecord? FindIdempotency(string owner, string operation, string key)
    {
        using var command = Command(Connection(), """
            SELECT RequestHash, StatusCode, Body, Location, CreatedAt
            FROM Idempotency WHERE OwnerDid=$owner AND Operation=$operation AND Key=$key
            """);
        Add(command, "$owner", owner);
        Add(command, "$operation", operation);
        Add(command, "$key", key);
        using var reader = command.ExecuteReader();
        if (!reader.Read()) return null;
        return new IdempotencyRecord(owner, operation, key, reader.GetString(0), reader.GetInt32(1),
            reader.GetString(2), reader.IsDBNull(3) ? null : reader.GetString(3),
            DateTimeOffset.Parse(reader.GetString(4), System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <inheritdoc/>
    public void SaveIdempotency(IdempotencyRecord record)
    {
        using var command = Command(Connection(), """
            INSERT INTO Idempotency(OwnerDid, Operation, Key, RequestHash, StatusCode, Body, Location, CreatedAt)
            VALUES($owner, $operation, $key, $hash, $status, $body, $location, $created)
            """);
        Add(command, "$owner", record.OwnerDid);
        Add(command, "$operation", record.Operation);
        Add(command, "$key", record.Key);
        Add(command, "$hash", record.RequestHash);
        Add(command, "$status", record.StatusCode);
        Add(command, "$body", record.ResponseBody);
        Add(command, "$location", record.Location);
        Add(command, "$created", record.CreatedAt.ToString("O"));
        command.ExecuteNonQuery();
    }
}
