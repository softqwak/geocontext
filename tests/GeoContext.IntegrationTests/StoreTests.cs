using Microsoft.EntityFrameworkCore;
using Xunit;
namespace GeoContext;

/// <summary>Проверки протокола и границ доверия.</summary>
public class StoreTests
{
    /// <summary>Просроченные попытки освобождают место при следующем входе.</summary>
    [Fact]
    public void PendingAttemptLimit()
    {
        using var folder = new Temp();
        using var db = new Store(new DbContextOptionsBuilder<Store>()
            .UseSqlite($"Data Source={folder.Path}/test.db;Pooling=False").Options);
        db.Upgrade();
        db.Attempts.AddRange(Enumerable.Range(0, 1024).Select(i => new LoginAttempt(i.ToString(), 100)));
        db.SaveChanges();
        Assert.False(db.Begin("state", "browser", 99));
        Assert.True(db.Begin("state", "browser", 100));
        Assert.Single(db.Attempts);
    }

    /// <summary>Из двух подключений только одно может погасить подтверждение.</summary>
    [Fact]
    public async Task SingleExchangeAcrossConnections()
    {
        using var folder = new Temp();
        var key = Path.Combine(folder.Path, "key");
        Assert.Equal(Store.ServiceDid(key), Store.ServiceDid(key));
        var options = new DbContextOptionsBuilder<Store>().UseSqlite($"Data Source={folder.Path}/test.db;Pooling=False").Options;
        var proof = new Verified("alice", "one", 160);
        using (var db = new Store(options))
        {
            db.Database.EnsureCreated();
            db.Begin("a", "browser", 100);
            db.Begin("b", "browser", 100);
            Assert.Null(db.Exchange("a", "different", proof, 100));
        }
        var results = await Task.WhenAll(new[] { "a", "b" }.Select(state => Task.Run(() =>
        {
            using var db = new Store(options);
            return db.Exchange(state, "browser", proof, 100);
        })));
        var token = Assert.Single(results, t => t != null);
        using var check = new Store(options);
        Assert.Equal("alice", check.Read(token, 101)?.Subject);
        Assert.Null(check.Read(token, 1900));
        Assert.Single(check.Nonces);
        Assert.Single(check.Tickets);
    }

    /// <summary>Обмен /2 атомарно погашает state, challenge и nonce и не допускает повтор или чужой браузер.</summary>
    [Fact]
    public async Task SingleV2ExchangeAcrossConnections()
    {
        using var folder = new Temp();
        var options = new DbContextOptionsBuilder<Store>()
            .UseSqlite($"Data Source={folder.Path}/test.db;Pooling=False").Options;
        const string state = "AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8";
        const string challenge = "ICEiIyQlJicoKSorLC0uLzAxMjM0NTY3ODk6Ozw9Pj8";
        const string requestHash = "88a2f7f35e75504fc411d9a984faa57beec6f4565a5f62487d70688810cafa51";
        const string agentDid = "did:cybercore:agent";
        const long now = 1000;
        LoginAttemptV2 Attempt(string id = state, long expires = 1300) => new(
            Store.Digest(id), Store.Digest("browser"), "https://agent.example", agentDid,
            "did:cybercore:service", "https://app.geocontext.example/auth/callback",
            "/api/geocontext/viewer/session", Store.Digest(challenge), requestHash, 1300, expires);
        VerifiedV2 Proof(string nonce = "one") => new(agentDid, agentDid, nonce, 1100,
            "did:cybercore:service", "https://app.geocontext.example/auth/callback",
            "/api/geocontext/viewer/session", requestHash, 1300, Store.Digest(challenge));
        using (var db = new Store(options))
        {
            db.Upgrade();
            Assert.True(db.BeginV2(Attempt(), now));
            Assert.Null(db.ExchangeV2(state, "different", Proof(), now, 1800));
            Assert.NotNull(db.FindAttemptV2(state, now));
            Assert.Null(db.FindAttemptV2(state, 1300));
        }
        var results = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => Task.Run(() =>
        {
            using var db = new Store(options);
            return db.ExchangeV2(state, "browser", Proof("same"), now, 1800);
        })));
        var token = Assert.Single(results, value => value != null);
        using (var check = new Store(options))
        {
            Assert.Equal(agentDid, check.Read(token, now + 1)?.Subject);
            Assert.Equal(agentDid, check.Read(token, now + 1799)?.Subject);
            Assert.Null(check.Read(token, now + 1800));
            Assert.Single(check.Nonces);
            Assert.Single(check.Tickets);
            Assert.Null(check.FindAttemptV2(state, now));
        }
        const string second = "AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh9";
        var nextAttempt = Attempt(second) with
        {
            Id = Store.Digest(second), BrowserHash = Store.Digest("browser")
        };
        using (var replay = new Store(options))
        {
            Assert.True(replay.BeginV2(nextAttempt, now));
        }
        using (var replay = new Store(options))
        {
            Assert.Null(replay.ExchangeV2(second, "browser", Proof("same"), now, 1800));
            Assert.Single(replay.Nonces);
        }
    }

    /// <summary>Попытка /2 работает в базе, где миграция создала только LoginAttemptsV2.</summary>
    [Fact]
    public void V2AttemptUsesMigratedTableOnLegacyDatabase()
    {
        using var folder = new Temp();
        var options = new DbContextOptionsBuilder<Store>()
            .UseSqlite($"Data Source={folder.Path}/test.db;Pooling=False").Options;
        const string state = "AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8";
        using (var legacy = new Store(options))
        {
            legacy.Database.EnsureCreated();
            legacy.Database.ExecuteSqlRaw("DROP TABLE IF EXISTS LoginAttemptsV2");
            legacy.Database.ExecuteSqlRaw("DROP TABLE IF EXISTS AttemptsV2");
            legacy.Database.ExecuteSqlRaw("PRAGMA user_version=6");
        }
        using var db = new Store(options);
        db.Upgrade();
        var attempt = new LoginAttemptV2(
            Store.Digest(state), Store.Digest("browser"), "https://agent.example", "did:cybercore:agent",
            "did:cybercore:service", "https://app.geocontext.example/auth/callback",
            "/api/geocontext/viewer/session", Store.Digest("challenge"), "hash", 1300, 1300);
        Assert.True(db.BeginV2(attempt, 1000));
        Assert.NotNull(db.FindAttemptV2(state, 1000));
    }

    sealed class Temp : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory().FullName;
        public void Dispose() => Directory.Delete(Path, true);
    }
}
