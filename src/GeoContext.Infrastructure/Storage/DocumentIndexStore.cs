using Microsoft.EntityFrameworkCore;

namespace GeoContext;

/// <summary>Хранилище состояний индексации в geo.db поверх общего подключения Store.</summary>
public sealed class DocumentIndexStore(Store db) : IDocumentIndexStore
{
    /// <inheritdoc/>
    public DocumentIndexState? Get(string owner, Address key)
    {
        var connection = db.Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open) connection.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT State, JobId, IndexVersion, Error, Updated FROM DocumentIndex
            WHERE Owner=$owner AND ObjectId=$id AND Version=$version
            """;
        cmd.Parameters.Add(new Microsoft.Data.Sqlite.SqliteParameter("$owner", owner));
        cmd.Parameters.Add(new Microsoft.Data.Sqlite.SqliteParameter("$id", key.Id.ToString()));
        cmd.Parameters.Add(new Microsoft.Data.Sqlite.SqliteParameter("$version", key.Version.LegacyNumber));
        using var reader = cmd.ExecuteReader();
        if (!reader.Read()) return null;
        return new DocumentIndexState(key, reader.GetString(0),
            reader.IsDBNull(1) ? null : reader.GetString(1),
            reader.IsDBNull(2) ? null : reader.GetString(2),
            reader.IsDBNull(3) ? null : reader.GetString(3),
            DateTimeOffset.Parse(reader.GetString(4), System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <inheritdoc/>
    public void Save(string owner, DocumentIndexState state)
    {
        var connection = db.Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open) connection.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            INSERT INTO DocumentIndex(Owner, ObjectId, Version, State, JobId, IndexVersion, Error, Updated)
            VALUES($owner, $id, $version, $state, $job, $iv, $error, $updated)
            ON CONFLICT(Owner, ObjectId, Version) DO UPDATE SET
                State=excluded.State, JobId=excluded.JobId, IndexVersion=excluded.IndexVersion,
                Error=excluded.Error, Updated=excluded.Updated
            """;
        cmd.Parameters.Add(new Microsoft.Data.Sqlite.SqliteParameter("$owner", owner));
        cmd.Parameters.Add(new Microsoft.Data.Sqlite.SqliteParameter("$id", state.Key.Id.ToString()));
        cmd.Parameters.Add(new Microsoft.Data.Sqlite.SqliteParameter("$version", state.Key.Version.LegacyNumber));
        cmd.Parameters.Add(new Microsoft.Data.Sqlite.SqliteParameter("$state", state.State));
        cmd.Parameters.Add(new Microsoft.Data.Sqlite.SqliteParameter("$job", (object?)state.JobId ?? DBNull.Value));
        cmd.Parameters.Add(new Microsoft.Data.Sqlite.SqliteParameter("$iv", (object?)state.IndexVersion ?? DBNull.Value));
        cmd.Parameters.Add(new Microsoft.Data.Sqlite.SqliteParameter("$error", (object?)state.Error ?? DBNull.Value));
        cmd.Parameters.Add(new Microsoft.Data.Sqlite.SqliteParameter("$updated", state.Updated.ToString("O")));
        cmd.ExecuteNonQuery();
    }
}
