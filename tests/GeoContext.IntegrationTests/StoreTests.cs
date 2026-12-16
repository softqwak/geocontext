using Microsoft.EntityFrameworkCore;
using Xunit;
namespace GeoContext;

/// <summary>Проверки протокола и границ доверия.</summary>
public class StoreTests
{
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

    sealed class Temp : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory().FullName;
        public void Dispose() => Directory.Delete(Path, true);
    }
}
