using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace GeoContext;

/// <summary>Хранение сервисной основы, обновление схемы и сохранность несвязанных данных.</summary>
public class FoundationStoreTests
{
    private sealed class Temp : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory().FullName;
        public void Dispose()
        {
            try { Directory.Delete(Path, true); } catch (IOException) { }
        }
    }

    /// <summary>Старые исследования, документы RAG, сессии и новые таблицы сохраняются.</summary>
    [Fact]
    public void UpgradePreservesOldResearchAndPersistsFoundationData()
    {
        using var folder = new Temp();
        var dbPath = Path.Combine(folder.Path, "geo.db");
        var keyPath = Path.Combine(folder.Path, "service.pk8");
        var options = new DbContextOptionsBuilder<Store>()
            .UseSqlite($"Data Source={dbPath};Pooling=False").Options;
        var ticket = new Ticket("s1", "did:test:alice", 1000);
        var documentKey = new Address(Guid.NewGuid(), 1);
        var oldKey = new Address(Guid.NewGuid(), 1);
        var documentRevision = new Revision(documentKey, "did:test:alice", DateTimeOffset.UtcNow, Kind.Document,
            "a.md", [])
        {
            Document = new DocumentInfo(new string('a', 64), "text/markdown", 10, null, "ru", "upload")
        };
        var oldRevision = new Revision(oldKey, "did:test:alice", DateTimeOffset.UtcNow, Kind.Data, "Старое исследование", []);
        using (var db = new Store(options))
        {
            db.Database.EnsureCreated();
            db.Database.ExecuteSqlRaw("""
                CREATE TABLE Revisions(
                    Owner TEXT NOT NULL, ObjectId TEXT NOT NULL, Version INTEGER NOT NULL,
                    Body TEXT NOT NULL, PRIMARY KEY(Owner, ObjectId, Version))
                """);
            db.Database.ExecuteSqlRaw("PRAGMA user_version=4");
            db.Tickets.Add(ticket);
            db.SaveChanges();
            db.Database.ExecuteSqlRaw(
                "INSERT INTO Revisions(Owner, ObjectId, Version, Body) VALUES({0}, {1}, {2}, {3})",
                ticket.Subject, documentKey.Id.ToString(), 1, JsonSerializer.Serialize(documentRevision));
            db.Database.ExecuteSqlRaw(
                "INSERT INTO Revisions(Owner, ObjectId, Version, Body) VALUES({0}, {1}, {2}, {3})",
                ticket.Subject, oldKey.Id.ToString(), 1, JsonSerializer.Serialize(oldRevision));
            db.Upgrade();
        }
        using (var key = Store.LoadServiceKey(keyPath))
        using (var signer = new LocalSignatureService(key))
        using (var db = new Store(options))
        {
            db.Upgrade();
            Assert.Equal(ticket, Assert.Single(db.Tickets));
            var rows = db.Database.SqlQueryRaw<string>("SELECT Body AS Value FROM Revisions").AsEnumerable().ToList();
            Assert.Equal(2, rows.Count);
            Assert.Contains(JsonSerializer.Serialize(documentRevision), rows);
            Assert.Contains(JsonSerializer.Serialize(oldRevision), rows);
            Assert.Equal(7, db.Database.SqlQueryRaw<int>("PRAGMA user_version").AsEnumerable().Single());
            var store = new FoundationStore(db);
            var service = new FoundationService(store, signer);
            var did = signer.ServiceDid;
            var material = service.CreateMaterial(did, new MaterialInput("document", "Новый", "text/plain", "Текст"));
            var draft = service.CreateDraft(did, new DraftInput(ObjectTypes.Question,
                FoundationContent.ToElement(new QuestionContent("Черновик", []))));
            service.AddCounterparty(did, "did:test:bob");
            var defaults = service.GetDefaultPolicy(did);
            service.SetDefaultPolicy(did, new DefaultPolicyInput(new Dictionary<string, bool>
            {
                [Rights.View] = true, [Rights.Use] = true, [Rights.Derive] = true, [Rights.Supplement] = true
            }), defaults.Etag);
            var idem = service.Idempotency.Execute<string>(did, "test", "k1", new { a = 1 }, 201, () => ("ok", null));
            Assert.False(idem.Replayed);

            // Повторное открытие сохраняет версии, черновики, связи, политику и идемпотентность.
            using var reopened = new Store(options);
            reopened.Upgrade();
            var store2 = new FoundationStore(reopened);
            var service2 = new FoundationService(store2, signer);
            Assert.Equal(material.Key, service2.GetObject(did, material.Key).Key);
            Assert.Equal(draft.Id, service2.GetDraft(did, draft.Id).Id);
            Assert.Equal("did:test:bob", Assert.Single(service2.ListCounterparties(did).Items).Did);
            Assert.Equal(1, service2.GetDefaultPolicy(did).Version);
            var replay = service2.Idempotency.Execute<string>(did, "test", "k1", new { a = 1 }, 201, () =>
                throw new InvalidOperationException());
            Assert.True(replay.Replayed);
            Assert.Equal("ok", replay.Value);
        }
    }
}
