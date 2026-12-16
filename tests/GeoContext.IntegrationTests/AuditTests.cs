using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace GeoContext;

/// <summary>Регрессии обновления базы и разграничения доступа.</summary>
public class AuditTests
{
    /// <summary>Обновление поверх схемы 0.1 повторяемо и сохраняет сессии и nonce.</summary>
    [Fact]
    public void UpgradePreservesSessions()
    {
        using var conn = new SqliteConnection("Data Source=:memory:");
        conn.Open();
        var options = new DbContextOptionsBuilder<Store>().UseSqlite(conn).Options;
        using var db = new Store(options);
        db.Database.EnsureCreated();
        db.Begin("state", "cookie", 100);
        var token = db.Exchange("state", "cookie", new Verified("alice", "nonce", 160), 100);
        db.Upgrade();
        db.Upgrade();
        Assert.Equal("alice", db.Read(token, 105)?.Subject);
        Assert.Single(db.Nonces);
    }

    /// <summary>Журнал чужих действий и отказы не попадают в историю владельца.</summary>
    [Fact]
    public void HistoryIsPrivate()
    {
        using var conn = new SqliteConnection("Data Source=:memory:");
        conn.Open();
        using var audit = new AuditStore(new DbContextOptionsBuilder<AuditStore>().UseSqlite(conn).Options);
        audit.Database.EnsureCreated();
        audit.Record(AuditEvent.SignedIn, "a", "alice");
        audit.Record(AuditEvent.SignedOut, "b", "bob");
        audit.Record(AuditEvent.InvalidAssertion, "c");
        audit.Record(AuditEvent.Replay, "d", "alice");
        var entry = Assert.Single(audit.History(new Ticket("1", "alice", 200)));
        Assert.Equal("SignedIn", entry.Action);
        Assert.Equal(DateTimeKind.Utc, entry.Time.Kind);
    }
}
