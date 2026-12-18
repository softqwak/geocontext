using Microsoft.EntityFrameworkCore;
using Xunit;

namespace GeoContext;

/// <summary>Обновление схемы, повторное открытие и границы владельца.</summary>
public class ResearchStoreTests
{
    /// <summary>Пример появляется один раз, с отдельными версиями для каждого владельца.</summary>
    [Fact]
    public void ExampleIsPersonalAndStable()
    {
        using var db = new Store(new DbContextOptionsBuilder<Store>().UseSqlite("Data Source=:memory:").Options);
        db.Database.OpenConnection();
        db.Upgrade();
        var service = new ResearchService(new ResearchStore(db));
        var a = new Ticket("a", "alice", 100);
        var b = new Ticket("b", "bob", 100);
        var custom = service.Create(a, new("data", "Собственный план"))[0];
        var rows = service.Workspace(a);
        Assert.False(custom.Example);
        Assert.Equal(28, rows.Length);
        var group = Assert.Single(rows, r => r.Kind == Kind.Group);
        Assert.Null(group.Execution);
        var runs = group.Links.Select(key => service.Get(a, key)!.Execution!).ToArray();
        Assert.Equal(3, runs.Length);
        Assert.Contains(runs[0].Result!.Value, runs[2].Inputs);
        Assert.Contains(runs[1].Result!.Value, runs[2].Inputs);
        var attempts = rows.Where(r => r.Lesson == "sensor" && r.Execution != null).ToArray();
        Assert.Equal(2, attempts.Length);
        Assert.Equal(attempts[0].Question, attempts[1].Question);
        Assert.Null(attempts[0].Execution!.Result);
        Assert.NotNull(attempts[1].Execution!.Result);
        Assert.Equal(rows.Select(r => r.Key), service.Workspace(a).Select(r => r.Key));
        var claim = Assert.Single(rows, r => r.Kind == Kind.Claim);
        var result = service.Get(a, Assert.Single(claim.Links))!;
        var run = service.Get(a, result.ProducedBy!.Value)!;
        Assert.Equal(2, run.Execution!.Inputs.Length);
        Assert.All(service.Workspace(b), r =>
        {
            Assert.True(r.Example);
            Assert.Null(service.Get(a, r.Key));
        });
        Assert.Null(service.Get(b, claim.Key));
    }

    /// <summary>База 0.2 сохраняет сессию, история сохраняет точные основания.</summary>
    [Fact]
    public void Reopen()
    {
        var path = Path.GetTempFileName();
        try
        {
            var options = new DbContextOptionsBuilder<Store>().UseSqlite($"Data Source={path};Pooling=False").Options;
            var a = new Ticket("a", "alice", 100);
            var b = new Ticket("b", "bob", 100);
            Address data, result, claim;
            using (var db = new Store(options))
            {
                db.Database.EnsureCreated();
                db.Database.ExecuteSqlRaw("PRAGMA user_version=2");
                db.Tickets.Add(a);
                db.SaveChanges();
                db.Upgrade();
                var service = new ResearchService(new ResearchStore(db));
                Address Save(Proposal p) => service.Create(a, p).Last().Key;
                data = Save(new("data", "До"));
                var q = new Question(Save(new("problem", "Т")), Save(new("context", "К", [data])));
                result = Save(new("run", "Ответ", Question: q, Method: "М", MethodVersion: "1"));
                claim = Save(new("claim", "Вывод", [result]));
                Save(new("data", "После", Previous: data));
            }
            using var reopened = new Store(options);
            reopened.Upgrade();
            Assert.Equal(a, Assert.Single(reopened.Tickets));
            var api = new ResearchService(new ResearchStore(reopened));
            Assert.Equal("До", api.Get(a, data)!.Text);
            Assert.Equal(result, Assert.Single(api.Get(a, claim)!.Links));
            var run = api.Get(a, result)!.ProducedBy!.Value;
            Assert.Equal(data, Assert.Single(api.Get(a, run)!.Execution!.Inputs));
            Assert.Null(api.Get(b, result));
            Assert.Throws<ResearchException>(() => api.Create(b, new("claim", "Чужое", [result])));
            Assert.Throws<ResearchException>(() => api.Create(b, new("data", "Чужое", Previous: data)));
            Assert.Empty(api.List(b));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
