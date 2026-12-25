using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace GeoContext;

/// <summary>Журнал неизменяемых снимков в локальной базе узла.</summary>
public sealed class ResearchStore(Store db) : IResearchStore
{
    /// <inheritdoc/>
    public Revision[] Read(string owner) => db.Database
        .SqlQuery<string>($"SELECT Body AS Value FROM Revisions WHERE Owner = {owner} ORDER BY rowid")
        .AsEnumerable().Select(body => JsonSerializer.Deserialize<Revision>(body, FoundationJson.Options)!).ToArray();

    /// <inheritdoc/>
    public Revision[] Append(string owner, Func<Notebook, Revision[]> prepare)
    {
        using var tx = db.Database.BeginTransaction();
        var rows = prepare(new Notebook(owner, Read(owner)));
        foreach (var row in rows)
        {
            if (row.Owner != owner) throw new InvalidOperationException();
            db.Database.ExecuteSql($"""
                INSERT INTO Revisions(Owner, ObjectId, Version, Body)
                VALUES ({owner}, {row.Key.Id}, {row.Key.Version.LegacyNumber}, {JsonSerializer.Serialize(row)})
                """);
        }
        tx.Commit();
        return rows;
    }
}
