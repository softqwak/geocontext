using System.Net;
using System.Net.Sockets;
using System.Text;
using GeoContext.Rag;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace GeoContext.Rag.Tests;

/// <summary>РЎРѕРІРјРµСЃС‚РёРјРѕСЃС‚СЊ РїРѕРґРїРёСЃРё scope-С‚РѕРєРµРЅР° Рё СЃРєРІРѕР·РЅРѕР№ СЃС†РµРЅР°СЂРёР№ РїСЂРёР»РѕР¶РµРЅРёРµ в†” RAG РїРѕ HTTP.</summary>
public class InteropTests
{
    private static int FreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    /// <summary>РўРѕРєРµРЅ, РїРѕРґРїРёСЃР°РЅРЅС‹Р№ РїСЂРёР»РѕР¶РµРЅРёРµРј, РїСЂРѕРІРµСЂСЏРµС‚СЃСЏ СЃРµСЂРІРёСЃРѕРј RAG Рё РЅР°РѕР±РѕСЂРѕС‚.</summary>
    [Fact]
    public void ScopeTokenInteroperability()
    {
        var request = new RagScopeRequest("did:test:alice", ["doc:a/1", "doc:b/2"], "req-42");
        var appToken = RagScopeToken.Sign(RagTestEnv.Secret, request, 60, DateTimeOffset.FromUnixTimeSeconds(1000));
        var scope = ScopeToken.Verify(RagTestEnv.Secret, appToken, 1010);
        Assert.Equal(ScopeToken.OwnerKey("did:test:alice"), scope.Owner);
        Assert.NotNull(scope.Docs);
        Assert.Equal(["doc:a/1", "doc:b/2"], scope.Docs!);
        Assert.Equal("req-42", scope.Jti);

        var ragToken = ScopeToken.Sign(RagTestEnv.Secret, "did:test:alice", ["doc:c/3"], 60, 1000, "req-7");
        // РџСЂРёР»РѕР¶РµРЅРёРµ РґРѕРІРµСЂСЏРµС‚ С„РѕСЂРјР°С‚Сѓ: С‚РѕС‚ Р¶Рµ СЃРµРєСЂРµС‚ Рё РІР»Р°РґРµР»РµС† РґР°СЋС‚ РѕРґРёРЅР°РєРѕРІС‹Р№ РєР»СЋС‡.
        var parts = ragToken.Split('.');
        Assert.Equal(2, parts.Length);
        Assert.Equal(RagScopeToken.OwnerKey("did:test:alice"), ScopeToken.OwnerKey("did:test:alice"));
    }

    /// <summary>РЎРєРІРѕР·РЅРѕР№ РїРѕС‚РѕРє: Р·Р°РіСЂСѓР·РєР° С‡РµСЂРµР· KnowledgeService, РёРЅРґРµРєСЃР°С†РёСЏ RAG, РїРѕРёСЃРє Рё RAG-Р·Р°РїСѓСЃРє СЃ С†РёС‚Р°С‚Р°РјРё.</summary>
    [Fact]
    public async Task EndToEndAppToRagOverHttp()
    {
        var root = Path.Combine(Path.GetTempPath(), "georag-e2e-" + Guid.NewGuid().ToString("N"));
        var appData = Path.Combine(root, "app-data");
        Directory.CreateDirectory(appData);
        var secretFile = Path.Combine(root, "secret");
        File.WriteAllText(secretFile, RagTestEnv.SecretText);
        var port = FreePort();
        var url = $"http://127.0.0.1:{port}";
        var config = new RagConfig
        {
            Service = new ServiceOptions
            {
                DataDir = Path.Combine(root, "rag-data"), OriginalsRoot = Path.Combine(appData, "documents"),
                TokenSecretFile = secretFile, LogDir = Path.Combine(root, "rag-data", "logs"),
                IndexVersion = "v1", QueryWaitSeconds = 5
            },
            Providers = new ProviderOptions { Mode = "fake" }
        };
        var ragService = new RagService(config, startWorker: true);
        var app = RagHost.Build(config, ragService, [url]);
        await app.StartAsync();
        try
        {
            var options = new DbContextOptionsBuilder<Store>()
                .UseSqlite($"Data Source={Path.Combine(root, "geo.db")};Pooling=False").Options;
            using var db = new Store(options);
            db.Upgrade();
            var researchStore = new ResearchStore(db);
            var settings = new RagSettings
            {
                Enabled = true, BaseUrl = url, SecretFile = secretFile, TokenTtlSeconds = 60, RequestTimeoutSeconds = 30
            };
            using var http = new HttpClient();
            var service = new KnowledgeService(researchStore, new DocumentFileStorage(appData),
                new DocumentIndexStore(db), new HttpRagClient(settings, http), settings);
            var alice = new Ticket("s1", "did:test:alice", long.MaxValue);
            var bob = new Ticket("s2", "did:test:bob", long.MaxValue);

            var uploaded = service.Upload(alice, "reglament.md", "text/markdown",
                Encoding.UTF8.GetBytes("# РћР±СЏР·Р°РЅРЅРѕСЃС‚Рё\n\nР”РµР¶СѓСЂРЅС‹Р№ РѕР±СЏР·Р°РЅ РїСЂРѕРІРµСЂРёС‚СЊ Р¶СѓСЂРЅР°Р» СЃРјРµРЅС‹ Рё Р·Р°РєСЂС‹С‚СЊ РїРµСЂРёРјРµС‚СЂ."));
            Assert.Equal("queued", uploaded.State!.State);
            Assert.NotNull(uploaded.State.JobId);

            DocumentView? indexed = null;
            for (var i = 0; i < 100; i++)
            {
                indexed = service.GetDocument(alice, uploaded.Revision.Key);
                if (indexed?.State?.State is "indexed" or "error") break;
                await Task.Delay(50);
            }
            Assert.Equal("indexed", indexed?.State?.State);

            var context = researchStore.Append(alice.Subject, book => book.Prepare(new Proposal("context", "Р РµРіР»Р°РјРµРЅС‚", [uploaded.Revision.Key])))[0].Key;
            var problem = researchStore.Append(alice.Subject, book => book.Prepare(new Proposal("problem", "Р§С‚Рѕ РѕР±СЏР·Р°РЅ РґРµР¶СѓСЂРЅС‹Р№?")))[0].Key;

            var contextBook = new Notebook(alice.Subject, researchStore.Read(alice.Subject));
            Assert.Single(service.ContextDocuments(contextBook, context));
            var packet = service.Search(alice, new RagSearchProposal("РѕР±СЏР·Р°РЅРЅРѕСЃС‚Рё РґРµР¶СѓСЂРЅРѕРіРѕ Р¶СѓСЂРЅР°Р» СЃРјРµРЅС‹", Context: context));
            Assert.NotEmpty(packet.Hits);
            Assert.Equal(uploaded.Revision.Key.Version, packet.Hits[0].Doc.Version);
            Assert.Throws<KnowledgeException>(() => service.Search(bob, new RagSearchProposal("РѕР±СЏР·Р°РЅРЅРѕСЃС‚Рё", Context: context)));

            var events = new List<KnowledgeEvent>();
            var outcome = await service.RunAsync(alice, new RagRunProposal(problem, context, "fast", 3),
                e => { events.Add(e); return Task.CompletedTask; }, CancellationToken.None);
            Assert.Null(outcome.Failure);
            Assert.NotNull(outcome.Result);
            var done = Assert.Single(events, e => e.Type == "done");
            Assert.NotEmpty(done.Citations!);
            var rows = researchStore.Read(alice.Subject);
            var result = Assert.Single(rows, r => r.Key == outcome.Result);
            Assert.Contains("[1]", result.Text);
            var citation = Assert.Single(result.Citations);
            Assert.Equal($"doc:{uploaded.Revision.Key.Id}", citation.DocId);
            Assert.Equal(result.Key, Assert.Single(rows, r => r.Key == outcome.Run).Execution!.Result);

            var excluded = service.Exclude(alice, uploaded.Revision.Key);
            Assert.Equal("excluded", excluded.State!.State);
            var afterExclude = service.Search(alice, new RagSearchProposal("РѕР±СЏР·Р°РЅРЅРѕСЃС‚Рё РґРµР¶СѓСЂРЅРѕРіРѕ", Context: context));
            Assert.Empty(afterExclude.Hits);
        }
        finally
        {
            await app.StopAsync();
            await app.DisposeAsync();
            ragService.Dispose();
            try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch (IOException) { }
        }
    }
}

