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
            Assert.Equal(8, db.Database.SqlQueryRaw<int>("PRAGMA user_version").AsEnumerable().Single());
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

    /// <summary>Схема 7 сохраняет байты старой подписи при переходе к UUID и двум временам.</summary>
    [Fact]
    public void UpgradeKeepsNumericSignatureAndContinuesWithUuid()
    {
        using var folder = new Temp();
        using var key = Store.LoadServiceKey(Path.Combine(folder.Path, "test.pk8"));
        using var signer = new LocalSignatureService(key);
        var options = new DbContextOptionsBuilder<Store>()
            .UseSqlite($"Data Source={Path.Combine(folder.Path, "test.db")};Pooling=False").Options;
        using var db = new Store(options);
        db.Upgrade();
        db.Database.ExecuteSqlRaw("ALTER TABLE InformationObjects RENAME COLUMN VersionId TO Version");
        db.Database.ExecuteSqlRaw("ALTER TABLE InformationObjects RENAME COLUMN PreviousVersionId TO PreviousVersion");
        db.Database.ExecuteSqlRaw("ALTER TABLE InformationObjects RENAME COLUMN DerivedFromVersionId TO DerivedFromVersion");
        db.Database.ExecuteSqlRaw("DROP INDEX IX_InformationObjects_Previous");
        db.Database.ExecuteSqlRaw("DROP INDEX IX_InformationObjects_Uuid");
        db.Database.ExecuteSqlRaw("PRAGMA user_version=7");

        var id = Guid.NewGuid();
        var did = signer.ServiceDid;
        var now = DateTimeOffset.UtcNow.AddDays(-1);
        var policy = PolicyDocument.Create(new Dictionary<string, bool> { [Rights.View] = true },
            did, new PolicyOrigin("author_default"), now);
        var content = new { kind = "document", title = "Пример", mediaType = "text/plain", text = "Текст" };
        var authors = new[] { new { did, role = SignatureRoles.Author, since = now, firstVersion = 1, origin = "signature" } };
        var payload = new { id, version = 1, type = ObjectTypes.Material, homeDid = did, content, policy, authors,
            links = Array.Empty<object>(), createdAt = now };
        var hash = CanonicalJson.Hash(CanonicalJson.Encode(JsonSerializer.SerializeToElement(payload, FoundationJson.Options)));
        var signature = signer.Sign(did, hash, SignatureRoles.Author, now);
        var body = JsonSerializer.Serialize(new
        {
            key = new { id, version = 1 }, payload.type, payload.homeDid, content, policy, authors,
            signatures = new[] { signature }, createdAt = now, updatedAt = now, payload.links, payloadHash = hash
        }, FoundationJson.Options);
        db.Database.ExecuteSql($"""
            INSERT INTO InformationObjects(ObjectId,Version,Type,HomeDid,Body,PayloadHash,CreatedAt,UpdatedAt)
            VALUES({id.ToString()},1,{payload.type},{did},{body},{hash},{now.ToString("O")},{now.ToString("O")})
            """);
        db.Upgrade();
        db.Upgrade();
        Assert.Equal(body, db.Database.SqlQueryRaw<string>("SELECT Body AS Value FROM InformationObjects").Single());
        var store = new FoundationStore(db);
        var service = new FoundationService(store, signer);
        var legacy = store.Find(new Address(id, 1))!;
        Assert.Null(legacy.KnownAt);
        Assert.Equal(hash, ObjectPayload.Hash(legacy));
        Assert.True(signer.Verify(ObjectPayload.Hash(legacy), Assert.Single(legacy.Signatures)));
        var original = service.GetObject(did, legacy.Key);
        var next = service.UpdateMaterial(did, legacy.Key, new UpdateMaterialInput(Text: "Изменено"), original.Etag);
        Assert.Equal(legacy.Key, next.Previous);
        Assert.True(next.Key.Version.IsUuid);
        var saved = store.Find(next.Key)!;
        Assert.NotNull(saved.KnownAt);
        Assert.Equal(next.KnownAt, saved.KnownAt);
        Assert.True(signer.Verify(ObjectPayload.Hash(saved), Assert.Single(saved.Signatures)));
        Assert.Equal(saved.PayloadHash, ObjectPayload.Hash(saved with { KnownAt = now }));
        Assert.Throws<FoundationException>(() => store.Append(saved with { Key = new Address(id, VersionId.New()) }));
        Assert.Equal(2, store.FindById(id).Length);
    }
}
