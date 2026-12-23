using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace GeoContext.Rag.Tests;

/// <summary>Регрессии доверия агентов кабинета и атомарности реестра.</summary>
public class PublicAgentRegressionTests
{
    private sealed class Temp : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory().FullName;
        public void Dispose()
        {
            try { Directory.Delete(Path, true); } catch (IOException) { }
        }
    }

    private sealed class AuditQuery
    {
        public static int Count(DbContext audit, AuditEvent code)
        {
            var connection = audit.Database.GetDbConnection();
            if (connection.State != System.Data.ConnectionState.Open) connection.Open();
            using var tableCommand = connection.CreateCommand();
            tableCommand.CommandText = "SELECT name FROM sqlite_master WHERE type='table' AND name NOT LIKE 'sqlite_%'";
            var table = (string)tableCommand.ExecuteScalar()!;
            using var countCommand = connection.CreateCommand();
            countCommand.CommandText = $"SELECT COUNT(*) FROM \"{table}\" WHERE Code = {(int)code}";
            return Convert.ToInt32(countCommand.ExecuteScalar());
        }
    }

    private static ConfigurationManager Config(string ownerDid)
    {
        return new ConfigurationManager
        {
            ["DeploymentMode"] = "Public",
            ["AuthenticationMode"] = "ViewerV2",
            ["PublicOrigin"] = "https://app.geocontext.test",
            ["LandingOrigin"] = "https://geocontext.test",
            ["AllowedHosts"] = "app.geocontext.test;geocontext.test;localhost",
            ["PublicAgents:0:Name"] = "Владелец",
            ["PublicAgents:0:Url"] = "https://owner.test",
            ["PublicAgents:0:Did"] = ownerDid
        };
    }

    private static string NewDid()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        return Viewer.Did(key);
    }

    private sealed class PublicApp : IAsyncDisposable
    {
        public required WebApplication App { get; init; }
        public required HttpClient Client { get; init; }
        public required PublicAgentDirectory Directory { get; init; }
        public required StoragePaths Storage { get; init; }
        public required Deployment Deployment { get; init; }
        public required ECDsa ServiceKey { get; init; }

        public async Task<(HttpResponseMessage Response, string Body)> Send(HttpMethod method, string path,
            string? cookie = null, string? json = null)
        {
            using var request = new HttpRequestMessage(method, path);
            if (cookie != null) request.Headers.TryAddWithoutValidation("Cookie", cookie);
            if (json != null)
            {
                request.Content = new StringContent(json, Encoding.UTF8);
                request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            }
            var response = await Client.SendAsync(request);
            return (response, await response.Content.ReadAsStringAsync());
        }

        public async ValueTask DisposeAsync()
        {
            await App.StopAsync();
            await App.DisposeAsync();
            Client.Dispose();
            ServiceKey.Dispose();
        }
    }

    private static async Task<PublicApp> BuildPublicApp(string folder, string ownerDid, Func<string, string, bool>? replace)
    {
        var data = Path.Combine(folder, "data");
        var keys = Path.Combine(folder, "keys");
        var audit = Path.Combine(folder, "audit");
        Directory.CreateDirectory(data);
        Directory.CreateDirectory(keys);
        Directory.CreateDirectory(audit);
        var storage = new StoragePaths(data, keys, audit);
        var deployment = Deployment.Read(Config(ownerDid));
        var directory = new PublicAgentDirectory(deployment, storage, replace);
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.Services.AddSingleton(deployment);
        builder.Services.AddSingleton(storage);
        builder.Services.AddSingleton(directory);
        builder.Services.AddDbContext<Store>(o => o.UseSqlite($"Data Source={Path.Combine(data, "geo.db")};Pooling=False"));
        builder.Services.AddDbContext<AuditStore>(o => o.UseSqlite($"Data Source={Path.Combine(audit, "events.db")};Pooling=False"));
        builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(keys));
        builder.Services.AddScoped<Journal>();
        builder.Services.AddSingleton(new RagSettings { Enabled = false, BaseUrl = "http://127.0.0.1:1" });
        builder.Services.AddSingleton<IRagClient>(sp => new HttpRagClient(sp.GetRequiredService<RagSettings>()));
        builder.Services.AddSingleton<IDocumentStorage>(new DocumentFileStorage(data));
        builder.Services.AddScoped<IResearchStore, ResearchStore>();
        builder.Services.AddSingleton<IObjectTypeCatalog>(_ => ObjectTypeCatalog.CreateDefault());
        builder.Services.AddScoped<IFoundationStore, FoundationStore>();
        builder.Services.AddScoped<IAccountSettingsStore, AccountSettingsStore>();
        builder.Services.AddScoped<ILlmKeyStore, ProtectedLlmKeyStore>();
        builder.Services.AddScoped<AccountService>();
        builder.Services.AddScoped<IdempotencyService>();
        builder.Services.AddScoped<FoundationService>();
        var serviceKey = ECDsa.Create();
        builder.Services.AddSingleton<IObjectSignatureService>(new LocalSignatureService(serviceKey));
        var app = builder.Build();
        using (var scope = app.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<Store>().Upgrade();
            scope.ServiceProvider.GetRequiredService<AuditStore>().Database.EnsureCreated();
        }
        app.MapAccount("session", directory);
        app.MapFoundation("session", directory);
        app.Urls.Add("http://127.0.0.1:0");
        await app.StartAsync();
        var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        return new PublicApp
        {
            App = app, Client = client, Directory = directory, Storage = storage,
            Deployment = deployment, ServiceKey = serviceKey
        };
    }

    /// <summary>Отзыв доверия у одного DID закрывает все его активные сессии, не затрагивая второй агент.</summary>
    [Fact]
    public async Task RevokedAgentSessionsLoseManagementAccess()
    {
        using var folder = new Temp();
        var ownerDid = NewDid();
        var app = await BuildPublicApp(folder.Path, ownerDid, null);
        await using (app)
        {
            var firstDid = NewDid();
            var secondDid = NewDid();
            Assert.Null(app.Directory.AddAgent("Первый", "https://first.test", firstDid).Error);
            Assert.Null(app.Directory.AddAgent("Второй", "https://second.test", secondDid).Error);
            var firstSessionA = Store.Token();
            var firstSessionB = Store.Token();
            var secondSession = Store.Token();
            using (var scope = app.App.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<Store>();
                db.Tickets.AddRange(
                    new Ticket(Store.Digest(firstSessionA), firstDid, long.MaxValue),
                    new Ticket(Store.Digest(firstSessionB), firstDid, long.MaxValue),
                    new Ticket(Store.Digest(secondSession), secondDid, long.MaxValue));
                db.SaveChanges();
            }
            var firstCookieA = "session=" + firstSessionA;
            var firstCookieB = "session=" + firstSessionB;
            var secondCookie = "session=" + secondSession;
            Assert.Equal(HttpStatusCode.OK, (await app.Send(HttpMethod.Get, "/api/v2/node", firstCookieA)).Response.StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await app.Send(HttpMethod.Get, "/api/v2/node", firstCookieB)).Response.StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await app.Send(HttpMethod.Get, "/api/v2/node", secondCookie)).Response.StatusCode);
            var before = await app.Send(HttpMethod.Get, "/api/v2/node/rag", secondCookie);
            using var beforeDoc = JsonDocument.Parse(before.Body);
            var versionBefore = beforeDoc.RootElement.GetProperty("version").GetInt32();

            var remove = await app.Send(HttpMethod.Post, "/api/v2/agents/remove", secondCookie,
                """{"url":"https://first.test"}""");
            Assert.Equal(HttpStatusCode.OK, remove.Response.StatusCode);

            foreach (var cookie in new[] { firstCookieA, firstCookieB })
            {
                var denied = await app.Send(HttpMethod.Get, "/api/v2/node", cookie);
                Assert.Equal(HttpStatusCode.Forbidden, denied.Response.StatusCode);
                using var problem = JsonDocument.Parse(denied.Body);
                Assert.Equal("forbidden", problem.RootElement.GetProperty("code").GetString());

                var mutation = await app.Send(HttpMethod.Put, "/api/v2/node/rag", cookie,
                    """{"version":1,"enabled":false,"searchMode":"semantic","topK":6,"threshold":0,"chunkSize":450,"chunkOverlap":54,"embeddingModel":"bge-m3","generationModel":"qwen3:4b","provider":"local","monthlyLimit":null,"onLimit":"block"}""");
                Assert.Equal(HttpStatusCode.Forbidden, mutation.Response.StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden, (await app.Send(HttpMethod.Get, "/api/v2/research", cookie)).Response.StatusCode);
            }
            Assert.Equal(HttpStatusCode.OK, (await app.Send(HttpMethod.Get, "/api/v2/research", secondCookie)).Response.StatusCode);
            var after = await app.Send(HttpMethod.Get, "/api/v2/node/rag", secondCookie);
            using var afterDoc = JsonDocument.Parse(after.Body);
            Assert.Equal(versionBefore, afterDoc.RootElement.GetProperty("version").GetInt32());
        }
    }

    /// <summary>Ошибка записи не меняет видимый список, а после восстановления переживает перезапуск.</summary>
    [Fact]
    public void DirectorySaveFailuresAreTransactional()
    {
        using var folder = new Temp();
        var ownerDid = NewDid();
        var deployment = Deployment.Read(Config(ownerDid));
        var data = Path.Combine(folder.Path, "data");
        Directory.CreateDirectory(data);
        var storage = new StoragePaths(data, folder.Path, folder.Path);
        var directory = new PublicAgentDirectory(deployment, storage);
        var addedDid = NewDid();
        var tempFile = Path.Combine(data, "public-agents.json.tmp");
        Directory.CreateDirectory(tempFile);
        var (agent, error) = directory.AddAgent("Новый", "https://new.test", addedDid);
        Assert.Null(agent);
        Assert.Equal("storage_error", error);
        Assert.Single(directory.List());
        Assert.Single(new PublicAgentDirectory(deployment, storage).List());
        Directory.Delete(tempFile);
        Assert.Null(directory.AddAgent("Новый", "https://new.test", addedDid).Error);
        Assert.Equal(2, new PublicAgentDirectory(deployment, storage).List().Count);

        var failReplace = true;
        var flaky = new PublicAgentDirectory(deployment, storage, (source, target) =>
        {
            if (failReplace) return false;
            File.Move(source, target, true);
            return true;
        });
        Assert.False(flaky.TryRemoveAgent("https://new.test", out var removeError));
        Assert.Equal("storage_error", removeError);
        Assert.Equal(2, flaky.List().Count);
        Assert.Equal(2, new PublicAgentDirectory(deployment, storage).List().Count);
        failReplace = false;
        Assert.True(flaky.TryRemoveAgent("https://new.test", out removeError));
        Assert.Null(removeError);
        Assert.Single(new PublicAgentDirectory(deployment, storage).List());
    }

    /// <summary>API возвращает ошибку без аудита успеха, а повтор после восстановления сохраняет реестр.</summary>
    [Fact]
    public async Task DirectoryApiFailureDoesNotAuditSuccess()
    {
        using var folder = new Temp();
        var ownerDid = NewDid();
        var failReplace = true;
        var app = await BuildPublicApp(folder.Path, ownerDid, (source, target) =>
        {
            if (failReplace) return false;
            File.Move(source, target, true);
            return true;
        });
        await using (app)
        {
            var session = Store.Token();
            using (var scope = app.App.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<Store>();
                db.Tickets.Add(new Ticket(Store.Digest(session), ownerDid, long.MaxValue));
                db.SaveChanges();
            }
            var cookie = "session=" + session;
            var newDid = NewDid();
            var addBody = JsonSerializer.Serialize(new { name = "Новый", url = "https://new.test", did = newDid });
            var failedAdd = await app.Send(HttpMethod.Post, "/api/v2/agents", cookie, addBody);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, failedAdd.Response.StatusCode);
            using (var scope = app.App.Services.CreateScope())
            {
                var audit = scope.ServiceProvider.GetRequiredService<AuditStore>();
                Assert.Equal(0, AuditQuery.Count(audit, AuditEvent.AgentTrusted));
            }
            Assert.Single(app.Directory.List());
            failReplace = false;
            var added = await app.Send(HttpMethod.Post, "/api/v2/agents", cookie, addBody);
            Assert.Equal(HttpStatusCode.OK, added.Response.StatusCode);
            Assert.Equal(2, app.Directory.List().Count);
            using (var scope = app.App.Services.CreateScope())
            {
                var audit = scope.ServiceProvider.GetRequiredService<AuditStore>();
                Assert.Equal(1, AuditQuery.Count(audit, AuditEvent.AgentTrusted));
            }

            failReplace = true;
            var failedRemove = await app.Send(HttpMethod.Post, "/api/v2/agents/remove", cookie,
                """{"url":"https://new.test"}""");
            Assert.Equal(HttpStatusCode.ServiceUnavailable, failedRemove.Response.StatusCode);
            Assert.Equal(2, app.Directory.List().Count);
            using (var scope = app.App.Services.CreateScope())
            {
                var audit = scope.ServiceProvider.GetRequiredService<AuditStore>();
                Assert.Equal(0, AuditQuery.Count(audit, AuditEvent.AgentRemoved));
            }
            failReplace = false;
            Assert.Equal(HttpStatusCode.OK, (await app.Send(HttpMethod.Post, "/api/v2/agents/remove", cookie,
                """{"url":"https://new.test"}""")).Response.StatusCode);
            Assert.Single(new PublicAgentDirectory(app.Deployment, app.Storage).List());
            using (var scope = app.App.Services.CreateScope())
            {
                var audit = scope.ServiceProvider.GetRequiredService<AuditStore>();
                Assert.Equal(1, AuditQuery.Count(audit, AuditEvent.AgentRemoved));
            }
        }
    }
}
