using System.Net;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Unicode;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.WebEncoders;
using Xunit;

namespace GeoContext.Rag.Tests;

/// <summary>Проверки встроенного Razor-интерфейса: обзор, форма вопроса, прямые ссылки и права.</summary>
public class EmbeddedUiTests
{
    private const string Origin = "https://geocontext.localhost";
    private const string Quote = "Охранная зона составляет 50 метров.";

    private sealed class Temp : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory().FullName;
        public void Dispose()
        {
            try { Directory.Delete(Path, true); } catch (IOException) { }
        }
    }

    private sealed class UiRagClient : IRagClient
    {
        public bool Unavailable { get; set; }
        public string AnswerPrefix { get; set; } = "Первый ответ";

        public async IAsyncEnumerable<RagEvent> QueryAsync(RagScopeRequest scope, string question, string mode,
            int topK, [EnumeratorCancellation] CancellationToken ct = default)
        {
            if (Unavailable) throw new RagClientException("Сервис RAG недоступен", 503);
            var address = scope.AllowedDocs.First();
            var slash = address.LastIndexOf('/');
            var docId = address[..slash];
            var version = int.Parse(address[(slash + 1)..]);
            var doc = new RagDocRef(docId, version);
            var source = new RagSource("chunk-1", doc, "doc.txt", "Документ", "", null, 1.0) { Text = Quote };
            yield return new RagEvent("sources", Sources: [source]);
            yield return new RagEvent("token", Text: "…");
            var answer = AnswerPrefix + " [1]";
            yield return new RagEvent("done", Answer: new RagAnswer(answer,
                [new RagCitation(1, "chunk-1", doc, "doc.txt", "Документ", "", null, 1.0)],
                mode, "fake-v1", "v1", "v1", "fake"));
            await Task.CompletedTask;
        }

        public Task<RagIngestResult> IngestAsync(RagScopeRequest scope, RagDocumentMeta doc, string relativePath,
            CancellationToken ct = default) => Task.FromResult(new RagIngestResult("job-1", "queued"));

        public Task<RagJobState?> GetJobAsync(RagScopeRequest scope, string jobId, CancellationToken ct = default) =>
            Task.FromResult<RagJobState?>(null);

        public Task<int> DeleteDocumentAsync(RagScopeRequest scope, string docId, int version,
            CancellationToken ct = default) => Task.FromResult(0);

        public Task<RagSearchResult> SearchAsync(RagScopeRequest scope, string query, int topK, bool rerank,
            CancellationToken ct = default) => throw new NotSupportedException();
    }

    private sealed class UiApp : IAsyncDisposable
    {
        public required WebApplication App { get; init; }
        public required HttpClient Client { get; init; }
        public required string OwnerDid { get; init; }
        public required UiRagClient Rag { get; init; }
        public required Temp Folder { get; init; }
        public required ECDsa ServiceKey { get; init; }
        public required ECDsa SignerKey { get; init; }

        public async Task<(HttpResponseMessage Response, string Body)> Send(HttpMethod method, string path,
            HttpContent? content = null)
        {
            using var request = new HttpRequestMessage(method, path) { Content = content };
            var response = await Client.SendAsync(request);
            return (response, await response.Content.ReadAsStringAsync());
        }

        public async ValueTask DisposeAsync()
        {
            await App.StopAsync();
            await App.DisposeAsync();
            Client.Dispose();
            ServiceKey.Dispose();
            SignerKey.Dispose();
            Folder.Dispose();
        }
    }

    private static async Task<UiApp> Build(bool ragEnabled = true, bool publicMode = false)
    {
        var folder = new Temp();
        var data = Path.Combine(folder.Path, "data");
        var keys = Path.Combine(folder.Path, "keys");
        var audit = Path.Combine(folder.Path, "audit");
        Directory.CreateDirectory(data);
        Directory.CreateDirectory(keys);
        Directory.CreateDirectory(audit);
        Deployment deployment;
        if (publicMode)
        {
            string agentDid;
            using (var key = ECDsa.Create(ECCurve.NamedCurves.nistP256))
                agentDid = Viewer.Did(key);
            deployment = Deployment.Read(new ConfigurationManager
            {
                ["DeploymentMode"] = "Public",
                ["AuthenticationMode"] = "ViewerV2",
                ["PublicOrigin"] = "https://app.geocontext.test",
                ["LandingOrigin"] = "https://geocontext.test",
                ["AllowedHosts"] = "app.geocontext.test;geocontext.test;localhost",
                ["PublicAgents:0:Name"] = "Агент",
                ["PublicAgents:0:Url"] = "https://agent.test",
                ["PublicAgents:0:Did"] = agentDid
            });
        }
        else
        {
            deployment = new Deployment(false, AuthenticationKind.LocalTest, Origin, Origin, [], 1800);
        }
        var storage = new StoragePaths(data, keys, audit);
        var rag = new UiRagClient();
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.Services.AddSingleton(deployment);
        builder.Services.AddSingleton(storage);
        builder.Services.AddSingleton<PublicAgentDirectory>();
        builder.Services.AddSingleton(new RagSettings { Enabled = ragEnabled, BaseUrl = "http://127.0.0.1:1" });
        builder.Services.AddSingleton<IRagClient>(rag);
        builder.Services.AddSingleton<IDocumentStorage>(new DocumentFileStorage(data));
        builder.Services.AddDbContext<Store>(o => o.UseSqlite($"Data Source={Path.Combine(data, "geo.db")};Pooling=False"));
        builder.Services.AddDbContext<AuditStore>(o => o.UseSqlite($"Data Source={Path.Combine(audit, "events.db")};Pooling=False"));
        builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(keys));
        builder.Services.AddScoped<Journal>();
        builder.Services.AddScoped<IResearchStore, ResearchStore>();
        builder.Services.AddScoped<IFoundationStore, FoundationStore>();
        builder.Services.AddScoped<IAccountSettingsStore, AccountSettingsStore>();
        builder.Services.AddScoped<ILlmKeyStore, ProtectedLlmKeyStore>();
        builder.Services.AddScoped<IDocumentIndexStore, DocumentIndexStore>();
        builder.Services.AddSingleton<IObjectTypeCatalog>(_ => ObjectTypeCatalog.CreateDefault());
        builder.Services.AddSingleton<DeterministicResearchRunner>();
        builder.Services.AddScoped<IResearchRunner>(sp => sp.GetRequiredService<DeterministicResearchRunner>());
        builder.Services.AddScoped<ISyntheticDatasetSeeder>(sp => new SyntheticDatasetSeeder(
            sp.GetRequiredService<IFoundationStore>(),
            sp.GetRequiredService<IObjectSignatureService>(),
            sp.GetRequiredService<IObjectTypeCatalog>(),
            sp.GetRequiredService<DeterministicResearchRunner>()));
        builder.Services.AddScoped<IdempotencyService>();
        builder.Services.AddScoped<AccountService>();
        builder.Services.AddScoped<FoundationService>();
        builder.Services.AddScoped<KnowledgeService>();
        var keyPath = Path.Combine(keys, "service.pk8");
        var serviceKey = Store.LoadServiceKey(keyPath);
        var signerKey = Store.LoadServiceKey(keyPath);
        var serviceDid = Viewer.Did(serviceKey);
        builder.Services.AddSingleton<IObjectSignatureService>(new LocalSignatureService(serviceKey));
        builder.Services.AddSingleton(new ViewerV2Signer(signerKey, serviceDid));
        builder.Services.Configure<WebEncoderOptions>(options =>
            options.TextEncoderSettings = new TextEncoderSettings(UnicodeRanges.All));
        builder.Services.AddRazorPages(options =>
        {
            options.Conventions.ConfigureFilter(new IgnoreAntiforgeryTokenAttribute());
            options.Conventions.AddPageRoute("/ResearchList", "workspace");
            options.Conventions.AddPageRoute("/RunDetail", "results/{id:guid}/{version:int}");
        }).AddApplicationPart(typeof(ViewerEndpoints).Assembly);
        var app = builder.Build();
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<Store>();
            db.Upgrade();
            scope.ServiceProvider.GetRequiredService<AuditStore>().Database.EnsureCreated();
        }
        var ownerDid = "did:test:ui-owner";
        var token = Store.Token();
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<Store>();
            db.Tickets.Add(new Ticket(Store.Digest(token), ownerDid, long.MaxValue));
            db.SaveChanges();
        }
        var directory = app.Services.GetRequiredService<PublicAgentDirectory>();
        app.UseViewer(deployment);
        app.UseStaticFiles();
        app.UseRouting();
        app.MapViewer(deployment, app.Services.GetRequiredService<ViewerV2Signer>(), directory, embeddedUi: true);
        app.MapFoundation(ViewerEndpoints.SessionCookie, directory);
        app.MapCompatibility(deployment, app.Services.GetRequiredService<ViewerV2Signer>(), directory);
        app.MapDocuments(ViewerEndpoints.SessionCookie, deployment, directory);
        app.MapRag(ViewerEndpoints.SessionCookie, directory);
        app.MapAccount(ViewerEndpoints.SessionCookie, directory);
        app.MapEmbeddedUiAssets();
        app.MapRazorPages();
        app.Urls.Add("http://127.0.0.1:0");
        await app.StartAsync();
        var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
        {
            BaseAddress = new Uri(app.Urls.Single())
        };
        client.DefaultRequestHeaders.Add("Cookie", ViewerEndpoints.SessionCookie + "=" + token);
        client.DefaultRequestHeaders.TryAddWithoutValidation("Origin", Origin);
        return new UiApp
        {
            App = app, Client = client, OwnerDid = ownerDid, Rag = rag, Folder = folder,
            ServiceKey = serviceKey, SignerKey = signerKey
        };
    }

    private static Address AddIndexedDocument(UiApp app, string text = Quote)
    {
        using var scope = app.App.Services.CreateScope();
        var knowledge = scope.ServiceProvider.GetRequiredService<KnowledgeService>();
        var index = scope.ServiceProvider.GetRequiredService<IDocumentIndexStore>();
        var ticket = new Ticket("s", app.OwnerDid, long.MaxValue);
        var view = knowledge.Upload(ticket, "A.txt", "text/plain", Encoding.UTF8.GetBytes(text));
        index.Save(app.OwnerDid, new DocumentIndexState(view.Revision.Key, "indexed", "job-1", "v1", null,
            DateTimeOffset.UtcNow));
        return view.Revision.Key;
    }

    private static (ObjectView Material, ObjectView Research, ObjectView Report) AddResearch(UiApp app)
    {
        using var scope = app.App.Services.CreateScope();
        var foundation = scope.ServiceProvider.GetRequiredService<FoundationService>();
        var material = foundation.CreateMaterial(app.OwnerDid,
            new MaterialInput("document", "Регламент", "text/plain", Quote));
        var started = foundation.StartResearch(app.OwnerDid,
            new StartResearchInput("empty", "Проверка охранной зоны", FirstQuestionText: "Что запрещено?"));
        var question = started.Question!;
        question = foundation.AttachMaterial(app.OwnerDid, question.Key, new AttachMaterialInput(material.Key),
            question.Etag);
        var research = foundation.UpdateResearch(app.OwnerDid, started.Research.Key,
            new UpdateResearchInput(Questions: [question.Key]), started.Research.Etag);
        var outcome = foundation.RunResearch(app.OwnerDid, research.Key, CancellationToken.None);
        return (material, research, outcome.Report!);
    }

    private static int ObjectCount(UiApp app)
    {
        using var scope = app.App.Services.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<IFoundationStore>();
        return store.ReadObjects().Length;
    }

    private static int RevisionCount(UiApp app, string did)
    {
        using var scope = app.App.Services.CreateScope();
        var research = scope.ServiceProvider.GetRequiredService<IResearchStore>();
        return research.Read(did).Length;
    }

    /// <summary>Форма вопроса создаёт результат по явной команде, старая ссылка остаётся неизменной при повторе.</summary>
    [Fact]
    public async Task QuickQuestionFormOpensResultAndKeepsOldLinks()
    {
        var app = await Build();
        await using (app)
        {
            var document = AddIndexedDocument(app);
            var page = await app.Send(HttpMethod.Get, "/");
            Assert.Equal(HttpStatusCode.OK, page.Response.StatusCode);
            Assert.Contains("<html", page.Body, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Геоконтекст", page.Body);
            Assert.Contains("action=\"/ask\"", page.Body);
            Assert.Contains("action=\"/search\"", page.Body);
            var css = await app.Send(HttpMethod.Get, "/ui.css");
            Assert.Equal(HttpStatusCode.OK, css.Response.StatusCode);
            Assert.Contains(".card", css.Body);
            var js = await app.Send(HttpMethod.Get, "/ui.js");
            Assert.Equal(HttpStatusCode.OK, js.Response.StatusCode);
            Assert.Contains("/api/geocontext/viewer/session", js.Body);

            var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["document"] = $"{document.Id}:{document.Version}",
                ["question"] = "Что запрещено внутри зоны A?",
                ["mode"] = "fast",
                ["topK"] = "4"
            });
            var submitted = await app.Send(HttpMethod.Post, "/ask", form);
            Assert.Equal(HttpStatusCode.Found, submitted.Response.StatusCode);
            var location = submitted.Response.Headers.Location!.ToString();
            var firstRun = new System.Text.RegularExpressions.Regex(@"/runs/([0-9a-f-]+)/(\d+)").Match(location);
            Assert.True(firstRun.Success, location);
            var result = await app.Send(HttpMethod.Get, location);
            Assert.Equal(HttpStatusCode.OK, result.Response.StatusCode);
            Assert.Contains("Что запрещено внутри зоны A?", result.Body);
            Assert.Contains("mode", result.Body);
            Assert.Contains("fast", result.Body);
            Assert.Contains("fake-v1", result.Body);
            Assert.Contains(Quote, result.Body);
            var sourceLink = $"/documents/{document.Id}/{document.Version}";
            Assert.Contains(sourceLink, result.Body);
            var sourcePage = await app.Send(HttpMethod.Get, sourceLink);
            Assert.Equal(HttpStatusCode.OK, sourcePage.Response.StatusCode);
            Assert.Contains("A.txt", sourcePage.Body);
            var original = await app.Send(HttpMethod.Get, $"/api/documents/{document.Id}/{document.Version}/content");
            Assert.Equal(HttpStatusCode.OK, original.Response.StatusCode);
            Assert.Equal(Quote, original.Body);

            app.Rag.AnswerPrefix = "Второй ответ";
            var rerun = await app.Send(HttpMethod.Post, "/ask", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["document"] = $"{document.Id}:{document.Version}",
                ["question"] = "Что запрещено внутри зоны A?",
                ["mode"] = "fast",
                ["topK"] = "4"
            }));
            Assert.Equal(HttpStatusCode.Found, rerun.Response.StatusCode);
            var secondLocation = rerun.Response.Headers.Location!.ToString();
            Assert.NotEqual(location, secondLocation);
            var oldResult = await app.Send(HttpMethod.Get, location);
            Assert.Equal(HttpStatusCode.OK, oldResult.Response.StatusCode);
            Assert.Contains("Первый ответ [1]", oldResult.Body);
            Assert.DoesNotContain("Второй ответ [1]", oldResult.Body);
            var newResult = await app.Send(HttpMethod.Get, secondLocation);
            Assert.Equal(HttpStatusCode.OK, newResult.Response.StatusCode);
            Assert.Contains("Второй ответ [1]", newResult.Body);
        }
    }

    /// <summary>При недоступном RAG форма сообщает об ошибке, а сохранённые результаты остаются доступны.</summary>
    [Fact]
    public async Task RagFailureKeepsSavedResultsAccessible()
    {
        var app = await Build();
        await using (app)
        {
            var document = AddIndexedDocument(app);
            var success = await app.Send(HttpMethod.Post, "/ask", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["document"] = $"{document.Id}:{document.Version}",
                ["question"] = "Первый вопрос",
                ["mode"] = "fast",
                ["topK"] = "4"
            }));
            Assert.Equal(HttpStatusCode.Found, success.Response.StatusCode);
            var firstLocation = success.Response.Headers.Location!.ToString();

            app.Rag.Unavailable = true;
            var failed = await app.Send(HttpMethod.Post, "/ask", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["document"] = $"{document.Id}:{document.Version}",
                ["question"] = "Второй вопрос",
                ["mode"] = "fast",
                ["topK"] = "4"
            }));
            Assert.Equal(HttpStatusCode.OK, failed.Response.StatusCode);
            Assert.Contains("RAG недоступен", failed.Body);
            Assert.Contains(firstLocation, failed.Body);
            var saved = await app.Send(HttpMethod.Get, firstLocation);
            Assert.Equal(HttpStatusCode.OK, saved.Response.StatusCode);
            Assert.Contains("Первый ответ [1]", saved.Body);
        }
    }

    /// <summary>Отключённый RAG честно сообщает о недоступности, а локальные исследования читаются без агента.</summary>
    [Fact]
    public async Task DisabledRagStillAllowsLocalResearchBrowsing()
    {
        var app = await Build(ragEnabled: false);
        await using (app)
        {
            var (material, research, report) = AddResearch(app);
            var home = await app.Send(HttpMethod.Get, "/");
            Assert.Equal(HttpStatusCode.OK, home.Response.StatusCode);
            Assert.Contains("отключён", home.Body);

            var list = await app.Send(HttpMethod.Get, "/research");
            Assert.Equal(HttpStatusCode.OK, list.Response.StatusCode);
            Assert.Contains("Проверка охранной зоны", list.Body);

            var api = await app.Send(HttpMethod.Get, $"/api/v2/research/{research.Key.Id}/{research.Key.Version}");
            Assert.Equal(HttpStatusCode.OK, api.Response.StatusCode);
            using var json = System.Text.Json.JsonDocument.Parse(api.Body);
            var view = json.RootElement;
            var key = view.GetProperty("key");
            Assert.Equal(research.Key.Version.Uuid, key.GetProperty("versionId").GetGuid());
            Assert.False(key.TryGetProperty("version", out _));
            Assert.Equal(research.KnownAt, view.GetProperty("knownAt").GetDateTimeOffset());
            var questionKey = Assert.Single(view.GetProperty("content").GetProperty("questions").EnumerateArray());
            Assert.True(questionKey.GetProperty("versionId").TryGetGuid(out _));
            Assert.False(questionKey.TryGetProperty("version", out _));

            var researchPage = await app.Send(HttpMethod.Get, $"/research/{research.Key.Id}/{research.Key.Version}");
            Assert.Equal(HttpStatusCode.OK, researchPage.Response.StatusCode);
            Assert.Contains("Проверка охранной зоны", researchPage.Body);
            Assert.Contains("Что запрещено?", researchPage.Body);
            Assert.Contains($"/materials/{material.Key.Id}/{material.Key.Version}", researchPage.Body);

            var reportPage = await app.Send(HttpMethod.Get, $"/reports/{report.Key.Id}/{report.Key.Version}");
            Assert.Equal(HttpStatusCode.OK, reportPage.Response.StatusCode);
            Assert.Contains("Вывод по вопросам", reportPage.Body);
            Assert.Contains("Что запрещено?", reportPage.Body);
            Assert.Contains(Quote, reportPage.Body);
            Assert.Contains("Параметры запуска", reportPage.Body);
            Assert.Contains($"/materials/{material.Key.Id}/{material.Key.Version}", reportPage.Body);

            var materialPage = await app.Send(HttpMethod.Get, $"/materials/{material.Key.Id}/{material.Key.Version}");
            Assert.Equal(HttpStatusCode.OK, materialPage.Response.StatusCode);
            Assert.Contains(Quote, materialPage.Body);

            var form = await app.Send(HttpMethod.Post, "/ask", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["documentId"] = Guid.NewGuid().ToString(),
                ["documentVersion"] = "1",
                ["question"] = "Любой вопрос"
            }));
            Assert.Equal(HttpStatusCode.ServiceUnavailable, form.Response.StatusCode);
            Assert.Contains("отключён", form.Body);
        }
    }

    /// <summary>Ввод текста и просмотр через интерфейс не создают серверных версий.</summary>
    [Fact]
    public async Task UiTextInputAndBrowsingDoNotCreateVersions()
    {
        var app = await Build();
        await using (app)
        {
            AddIndexedDocument(app);
            var (_, research, _) = AddResearch(app);
            var objectsBefore = ObjectCount(app);
            var revisionsBefore = RevisionCount(app, app.OwnerDid);
            foreach (var path in new[]
                     {
                         "/", "/research", "/search?q=" + Uri.EscapeDataString("Охранная"),
                         $"/research/{research.Key.Id}/{research.Key.Version}"
                     })
            {
                var response = await app.Send(HttpMethod.Get, path);
                Assert.Equal(HttpStatusCode.OK, response.Response.StatusCode);
                Assert.Contains("<html", response.Body, StringComparison.OrdinalIgnoreCase);
            }
            Assert.Equal(objectsBefore, ObjectCount(app));
            Assert.Equal(revisionsBefore, RevisionCount(app, app.OwnerDid));
        }
    }

    /// <summary>Публичный хост витрины остаётся самостоятельной страницей, а хост кабинета отдаёт встроенный интерфейс.</summary>
    [Fact]
    public async Task PublicLandingAndCabinetRootsKeepTheirRoles()
    {
        var app = await Build(publicMode: true);
        await using (app)
        {
            using var landingRequest = new HttpRequestMessage(HttpMethod.Get, "/");
            landingRequest.Headers.Host = "geocontext.test";
            var landing = await app.Client.SendAsync(landingRequest);
            var landingBody = await landing.Content.ReadAsStringAsync();
            Assert.Equal(HttpStatusCode.OK, landing.StatusCode);
            Assert.Contains("id=\"features\"", landingBody);
            Assert.Contains(":root:has(.btn-cabinet:active)", landingBody);
            Assert.DoesNotContain("<script", landingBody, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("default-src 'none'", string.Join("; ", landing.Headers.GetValues("Content-Security-Policy")));

            using var cabinetRequest = new HttpRequestMessage(HttpMethod.Get, "/");
            cabinetRequest.Headers.Host = "app.geocontext.test";
            var cabinet = await app.Client.SendAsync(cabinetRequest);
            var cabinetBody = await cabinet.Content.ReadAsStringAsync();
            Assert.Equal(HttpStatusCode.OK, cabinet.StatusCode);
            Assert.Contains("/ui.css", cabinetBody);
            Assert.Contains("Геоконтекст", cabinetBody);

            using var loginRequest = new HttpRequestMessage(HttpMethod.Get, "/login");
            loginRequest.Headers.Host = "app.geocontext.test";
            Assert.Equal(HttpStatusCode.NotFound, (await app.Client.SendAsync(loginRequest)).StatusCode);
        }
    }

    /// <summary>RAG-источник по прямой ссылке доступен владельцу и закрыт для чужой сессии.</summary>
    [Fact]
    public async Task ResultLinksRespectSessionRights()
    {
        var app = await Build();
        await using (app)
        {
            var document = AddIndexedDocument(app);
            var submitted = await app.Send(HttpMethod.Post, "/ask", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["document"] = $"{document.Id}:{document.Version}",
                ["question"] = "Можно ли строить?",
                ["mode"] = "fast",
                ["topK"] = "4"
            }));
            var location = submitted.Response.Headers.Location!.ToString();
            using var anonymous = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
            {
                BaseAddress = app.Client.BaseAddress
            };
            var anonymousResult = await anonymous.GetAsync(location);
            Assert.Equal(HttpStatusCode.Found, anonymousResult.StatusCode);
            Assert.Equal("/auth/login", anonymousResult.Headers.Location?.ToString());

            var strangerToken = Store.Token();
            using (var scope = app.App.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<Store>();
                db.Tickets.Add(new Ticket(Store.Digest(strangerToken), "did:test:stranger", long.MaxValue));
                db.SaveChanges();
            }
            using var stranger = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
            {
                BaseAddress = app.Client.BaseAddress
            };
            stranger.DefaultRequestHeaders.Add("Cookie", ViewerEndpoints.SessionCookie + "=" + strangerToken);
            Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync(location)).StatusCode);
        }
    }
}
