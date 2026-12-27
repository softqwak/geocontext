using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace GeoContext.Rag.Tests;

/// <summary>Автоматическое определение DID, доверие в один клик и политика автодоверия.</summary>
public class AgentTrustTests
{
    private const string Cabinet = "https://app.geocontext.test";

    private sealed class Temp : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory().FullName;
        public void Dispose()
        {
            try { Directory.Delete(Path, true); } catch (IOException) { }
        }
    }

    private sealed class StubDiscovery : IAgentDiscovery
    {
        private readonly Dictionary<string, DiscoveredAgent> agents;
        public int Calls { get; private set; }

        public StubDiscovery(Dictionary<string, DiscoveredAgent>? agents = null)
        {
            this.agents = agents ?? [];
        }

        public Task<DiscoveredAgent?> DiscoverAsync(string origin, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult(agents.GetValueOrDefault(origin));
        }
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Dictionary<string, (HttpStatusCode Status, string Body)> responses;

        public StubHandler(Dictionary<string, (HttpStatusCode Status, string Body)> responses)
        {
            this.responses = responses;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            if (responses.TryGetValue(request.RequestUri!.AbsoluteUri, out var response))
            {
                return Task.FromResult(new HttpResponseMessage(response.Status)
                {
                    Content = new StringContent(response.Body, Encoding.UTF8, "application/json")
                });
            }
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }

    private sealed class TrustApp : IAsyncDisposable
    {
        public required WebApplication App { get; init; }
        public required HttpClient Client { get; init; }
        public required PublicAgentDirectory Directory { get; init; }
        public required Deployment Deployment { get; init; }
        public required StoragePaths Storage { get; init; }
        public required StubDiscovery Discovery { get; init; }
        public required string OwnerCookie { get; init; }

        public async Task<(HttpResponseMessage Response, string Body)> Send(HttpMethod method, string path,
            string? json = null, string? origin = null, string? cookie = null, string host = "app.geocontext.test")
        {
            using var request = new HttpRequestMessage(method, path);
            request.Headers.Host = host;
            if (origin != null) request.Headers.TryAddWithoutValidation("Origin", origin);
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
        }
    }

    private static string NewDid()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        return Viewer.Did(key);
    }

    private static ConfigurationManager Config(string ownerDid)
    {
        return new ConfigurationManager
        {
            ["DeploymentMode"] = "Public",
            ["AuthenticationMode"] = "ViewerV2",
            ["PublicOrigin"] = Cabinet,
            ["LandingOrigin"] = "https://geocontext.test",
            ["AllowedHosts"] = "app.geocontext.test;geocontext.test;localhost",
            ["PublicAgents:0:Name"] = "Владелец",
            ["PublicAgents:0:Url"] = "https://owner.test",
            ["PublicAgents:0:Did"] = ownerDid
        };
    }

    private static async Task<TrustApp> BuildApp(string folder, string ownerDid, StubDiscovery discovery,
        Func<string, string, bool>? replace = null)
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
        var signerKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var signer = new ViewerV2Signer(signerKey, Viewer.Did(signerKey));
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.Services.AddSingleton(deployment);
        builder.Services.AddSingleton(storage);
        builder.Services.AddSingleton(directory);
        builder.Services.AddSingleton<IAgentDiscovery>(discovery);
        builder.Services.AddSingleton(signer);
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
        builder.Services.AddSingleton<IObjectSignatureService>(new LocalSignatureService(ECDsa.Create()));
        builder.Services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = 429;
            o.AddPolicy("login", ctx => RateLimitPartition.GetFixedWindowLimiter("login",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 1000, Window = TimeSpan.FromMinutes(1) }));
        });
        var app = builder.Build();
        using (var scope = app.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<Store>().Upgrade();
            scope.ServiceProvider.GetRequiredService<AuditStore>().Database.EnsureCreated();
        }
        app.UseRateLimiter();
        app.MapViewer(deployment, signer, directory);
        app.MapAccount("session", directory);
        app.Urls.Add("http://127.0.0.1:0");
        await app.StartAsync();
        var token = Store.Token();
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<Store>();
            db.Tickets.Add(new Ticket(Store.Digest(token), ownerDid, long.MaxValue));
            db.SaveChanges();
        }
        var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
        {
            BaseAddress = new Uri(app.Urls.Single())
        };
        return new TrustApp
        {
            App = app, Client = client, Directory = directory, Deployment = deployment, Storage = storage,
            Discovery = discovery, OwnerCookie = "session=" + token
        };
    }

    private static int AuditCount(IServiceProvider services, AuditEvent code)
    {
        using var scope = services.CreateScope();
        var audit = scope.ServiceProvider.GetRequiredService<AuditStore>();
        var connection = audit.Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open) connection.Open();
        using var tableCommand = connection.CreateCommand();
        tableCommand.CommandText = "SELECT name FROM sqlite_master WHERE type='table' AND name NOT LIKE 'sqlite_%'";
        var table = (string)tableCommand.ExecuteScalar()!;
        using var countCommand = connection.CreateCommand();
        countCommand.CommandText = $"SELECT COUNT(*) FROM \"{table}\" WHERE Code = {(int)code}";
        return Convert.ToInt32(countCommand.ExecuteScalar());
    }

    /// <summary>DID берётся из кибервизитки, а при её отсутствии — из публичного списка агентов.</summary>
    [Fact]
    public async Task DiscoveryReadsCardAndFallsBackToList()
    {
        var did = NewDid();
        var handler = new StubHandler(new Dictionary<string, (HttpStatusCode, string)>
        {
            ["https://agent.test/api/agents/cybercard"] = (HttpStatusCode.OK,
                JsonSerializer.Serialize(new { did, principalName = "Агент из визитки" }))
        });
        var found = await new AgentDiscovery(handler).DiscoverAsync("https://agent.test");
        Assert.NotNull(found);
        Assert.Equal(did, found!.Did);
        Assert.Equal("Агент из визитки", found.Name);

        var listHandler = new StubHandler(new Dictionary<string, (HttpStatusCode, string)>
        {
            ["https://agent.test/api/agents"] = (HttpStatusCode.OK,
                JsonSerializer.Serialize(new
                {
                    items = new[]
                    {
                        new { did, name = "Агент из списка", agentUrl = "https://agent.test" }
                    }
                }))
        });
        var fromList = await new AgentDiscovery(listHandler).DiscoverAsync("https://agent.test");
        Assert.NotNull(fromList);
        Assert.Equal(did, fromList!.Did);
        Assert.Equal("Агент из списка", fromList.Name);

        var ambiguous = new StubHandler(new Dictionary<string, (HttpStatusCode, string)>
        {
            ["https://agent.test/api/agents"] = (HttpStatusCode.OK,
                JsonSerializer.Serialize(new
                {
                    items = new[]
                    {
                        new { did, name = "Чужой", agentUrl = "https://other.test" },
                        new { did = NewDid(), name = "Ещё чужой", agentUrl = "https://another.test" }
                    }
                }))
        });
        Assert.Null(await new AgentDiscovery(ambiguous).DiscoverAsync("https://agent.test"));

        var invalid = new StubHandler(new Dictionary<string, (HttpStatusCode, string)>
        {
            ["https://agent.test/api/agents/cybercard"] = (HttpStatusCode.OK,
                JsonSerializer.Serialize(new { did = "did:cybercore:bad" }))
        });
        Assert.Null(await new AgentDiscovery(invalid).DiscoverAsync("https://agent.test"));
    }

    /// <summary>Кибервизитка с аватаром больше 64 КБ читается, приоритет у полноразмерного аватара.</summary>
    [Fact]
    public async Task DiscoveryReadsAvatarFromLargeCybercard()
    {
        var did = NewDid();
        var full = "data:image/jpeg;base64," + new string('A', 100_000);
        var thumb = "data:image/png;base64,QUJD";
        var body = JsonSerializer.Serialize(new
        {
            did,
            principalName = "Агент с аватаром",
            humanLayer = new { avatarFull = full, avatarThumb = thumb },
            properties = new { avatarThumb = "data:image/png;base64,BBBB" }
        });
        Assert.True(body.Length > 64 * 1024);
        var handler = new StubHandler(new Dictionary<string, (HttpStatusCode, string)>
        {
            ["https://agent.test/api/agents/cybercard"] = (HttpStatusCode.OK, body)
        });
        var found = await new AgentDiscovery(handler).DiscoverAsync("https://agent.test");
        Assert.NotNull(found);
        Assert.Equal(full, found!.Avatar);

        var fallbackBody = JsonSerializer.Serialize(new
        {
            did,
            humanLayer = new { avatarFull = "data:image/svg+xml;base64,PHN2Zz4=", avatarThumb = thumb }
        });
        var fallbackHandler = new StubHandler(new Dictionary<string, (HttpStatusCode, string)>
        {
            ["https://agent.test/api/agents/cybercard"] = (HttpStatusCode.OK, fallbackBody)
        });
        var fallback = await new AgentDiscovery(fallbackHandler).DiscoverAsync("https://agent.test");
        Assert.NotNull(fallback);
        Assert.Equal(thumb, fallback!.Avatar);

        var unsafeBody = JsonSerializer.Serialize(new
        {
            did,
            humanLayer = new { avatarThumb = "data:image/svg+xml;base64,PHN2Zz4=" }
        });
        var unsafeHandler = new StubHandler(new Dictionary<string, (HttpStatusCode, string)>
        {
            ["https://agent.test/api/agents/cybercard"] = (HttpStatusCode.OK, unsafeBody)
        });
        var withoutAvatar = await new AgentDiscovery(unsafeHandler).DiscoverAsync("https://agent.test");
        Assert.NotNull(withoutAvatar);
        Assert.Null(withoutAvatar!.Avatar);
    }

    /// <summary>Кэш аватаров не запрашивает визитку повторно и запоминает недоступность агента.</summary>
    [Fact]
    public async Task AvatarCacheDeduplicatesAndCachesFailures()
    {
        var avatar = "data:image/png;base64,QUJD";
        var discovery = new StubDiscovery(new Dictionary<string, DiscoveredAgent>
        {
            ["https://agent.test"] = new(NewDid(), "Агент", Avatar: avatar)
        });
        var cache = new AgentAvatarCache(discovery);
        Assert.Equal(avatar, await cache.GetAsync("https://agent.test"));
        Assert.Equal(avatar, await cache.GetAsync("https://agent.test"));
        Assert.Equal(1, discovery.Calls);
        Assert.Null(await cache.GetAsync("https://missing.test"));
        Assert.Null(await cache.GetAsync("https://missing.test"));
        Assert.Equal(2, discovery.Calls);
        Assert.Null(await cache.GetAsync("http://insecure"));
        Assert.Equal(2, discovery.Calls);
    }

    /// <summary>Обнаружение DID не обращается к локальным и служебным сетевым адресам.</summary>
    [Fact]
    public void DiscoveryRejectsPrivateAndServiceAddresses()
    {
        foreach (var value in new[]
                 {
                     "127.0.0.1", "10.0.0.1", "172.16.0.1", "192.168.1.1", "169.254.169.254",
                     "100.64.0.1", "0.0.0.0", "224.0.0.1", "198.51.100.1", "203.0.113.1",
                     "::1", "fe80::1", "fc00::1", "2001:db8::1", "::ffff:127.0.0.1"
                 })
            Assert.False(AgentDiscovery.IsPublicAddress(IPAddress.Parse(value)), value);
        foreach (var value in new[]
                 {
                     "8.8.8.8", "172.32.0.1", "100.128.0.1", "192.51.100.1",
                     "2001:4860:4860::8888", "::ffff:8.8.8.8"
                 })
            Assert.True(AgentDiscovery.IsPublicAddress(IPAddress.Parse(value)), value);
    }

    /// <summary>Настройка автодоверия переживает перезапуск и не меняется при ошибке записи.</summary>
    [Fact]
    public void DirectoryPersistsAutoTrustAtomically()
    {
        using var folder = new Temp();
        var deployment = Deployment.Read(Config(NewDid()));
        var data = Path.Combine(folder.Path, "data");
        Directory.CreateDirectory(data);
        var storage = new StoragePaths(data, folder.Path, folder.Path);
        var directory = new PublicAgentDirectory(deployment, storage);
        Assert.False(directory.AutoTrust);
        Assert.True(directory.SetAutoTrust(true));
        Assert.True(directory.AutoTrust);
        Assert.True(new PublicAgentDirectory(deployment, storage).AutoTrust);

        var failReplace = true;
        var flaky = new PublicAgentDirectory(deployment, storage, (source, target) =>
        {
            if (failReplace) return false;
            File.Move(source, target, true);
            return true;
        });
        Assert.False(flaky.SetAutoTrust(false));
        Assert.True(flaky.AutoTrust);
        Assert.True(new PublicAgentDirectory(deployment, storage).AutoTrust);
        failReplace = false;
        Assert.True(flaky.SetAutoTrust(false));
        Assert.False(new PublicAgentDirectory(deployment, storage).AutoTrust);
    }

    /// <summary>Подтверждение заявки одной кнопкой: DID определяется автоматически и имя можно не вводить.</summary>
    [Fact]
    public async Task OneClickApprovalResolvesDidAutomatically()
    {
        using var folder = new Temp();
        var ownerDid = NewDid();
        var agentDid = NewDid();
        var discovery = new StubDiscovery(new Dictionary<string, DiscoveredAgent>
        {
            ["https://new-agent.test"] = new(agentDid, "Агент с хаба")
        });
        var app = await BuildApp(folder.Path, ownerDid, discovery);
        await using (app)
        {
            Assert.True(app.Directory.RecordRequest("https://new-agent.test"));
            var response = await app.Send(HttpMethod.Post, "/api/v2/agents",
                """{"url":"https://new-agent.test"}""", origin: Cabinet, cookie: app.OwnerCookie);
            Assert.Equal(HttpStatusCode.OK, response.Response.StatusCode);
            Assert.Equal(1, discovery.Calls);
            using var doc = JsonDocument.Parse(response.Body);
            Assert.False(doc.RootElement.GetProperty("autoTrust").GetBoolean());
            Assert.Empty(doc.RootElement.GetProperty("requests").EnumerateArray());
            var item = doc.RootElement.GetProperty("items").EnumerateArray()
                .Single(x => x.GetProperty("url").GetString() == "https://new-agent.test");
            Assert.Equal(agentDid, item.GetProperty("did").GetString());
            Assert.Equal("Агент с хаба", item.GetProperty("name").GetString());
            Assert.False(item.GetProperty("isOwner").GetBoolean());
            Assert.False(app.Directory.IsOwnerDid(agentDid));
            Assert.True(app.Directory.IsTrustedDid(agentDid));
            Assert.True(app.Directory.AllowsSession(agentDid));
            Assert.Equal(1, AuditCount(app.App.Services, AuditEvent.AgentTrusted));
        }
    }

    /// <summary>Если агент не отдал DID, заявка остаётся, а API отвечает понятной ошибкой.</summary>
    [Fact]
    public async Task ApprovalWithoutDiscoverableDidKeepsRequest()
    {
        using var folder = new Temp();
        var ownerDid = NewDid();
        var discovery = new StubDiscovery();
        var app = await BuildApp(folder.Path, ownerDid, discovery);
        await using (app)
        {
            Assert.True(app.Directory.RecordRequest("https://down-agent.test"));
            var response = await app.Send(HttpMethod.Post, "/api/v2/agents",
                """{"name":"Недоступный","url":"https://down-agent.test"}""", origin: Cabinet, cookie: app.OwnerCookie);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, response.Response.StatusCode);
            using var doc = JsonDocument.Parse(response.Body);
            Assert.Equal("did_unresolved", doc.RootElement.GetProperty("code").GetString());
            Assert.Single(app.Directory.Requests());
            Assert.Single(app.Directory.List());
            Assert.Equal(0, AuditCount(app.App.Services, AuditEvent.AgentTrusted));
        }
    }

    /// <summary>Включённое автодоверие подключает агента при входе, выключенное — снова создаёт заявку.</summary>
    [Fact]
    public async Task AutoTrustSettingControlsLoginAdmission()
    {
        using var folder = new Temp();
        var ownerDid = NewDid();
        var autoDid = NewDid();
        var discovery = new StubDiscovery(new Dictionary<string, DiscoveredAgent>
        {
            ["https://auto-agent.test"] = new(autoDid, "Автоагент")
        });
        var app = await BuildApp(folder.Path, ownerDid, discovery);
        await using (app)
        {
            var enabled = await app.Send(HttpMethod.Post, "/api/v2/agents/settings",
                """{"autoTrust":true}""", origin: Cabinet, cookie: app.OwnerCookie);
            Assert.Equal(HttpStatusCode.OK, enabled.Response.StatusCode);
            using (var doc = JsonDocument.Parse(enabled.Body))
                Assert.True(doc.RootElement.GetProperty("autoTrust").GetBoolean());
            Assert.True(new PublicAgentDirectory(app.Deployment, app.Storage).AutoTrust);
            Assert.Equal(1, AuditCount(app.App.Services, AuditEvent.AgentPolicyChanged));

            var login = await app.Send(HttpMethod.Post, "/auth/start",
                """{"agent":"https://auto-agent.test"}""", origin: Cabinet);
            Assert.Equal(HttpStatusCode.OK, login.Response.StatusCode);
            using (var doc = JsonDocument.Parse(login.Body))
                Assert.StartsWith("https://auto-agent.test/api/viewer/v2/request?req=",
                    doc.RootElement.GetProperty("url").GetString());
            Assert.False(app.Directory.IsOwnerDid(autoDid));
            Assert.True(app.Directory.IsTrustedDid(autoDid));
            Assert.True(app.Directory.AllowsSession(autoDid));
            Assert.DoesNotContain(app.Directory.LoginAgents(), agent => agent.Url == "https://auto-agent.test");
            Assert.Equal(1, discovery.Calls);
            Assert.Empty(app.Directory.Requests());
            Assert.Equal(1, AuditCount(app.App.Services, AuditEvent.AgentTrusted));

            var disabled = await app.Send(HttpMethod.Post, "/api/v2/agents/settings",
                """{"autoTrust":false}""", origin: Cabinet, cookie: app.OwnerCookie);
            Assert.Equal(HttpStatusCode.OK, disabled.Response.StatusCode);

            var rejected = await app.Send(HttpMethod.Post, "/auth/start",
                """{"agent":"https://another-agent.test"}""", origin: Cabinet);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, rejected.Response.StatusCode);
            Assert.Single(app.Directory.Requests());
            Assert.False(app.Directory.TryResolve("https://another-agent.test", out _));
        }
    }

    /// <summary>Доверенный агент получает свою сессию, но не права владельца узла.</summary>
    [Fact]
    public async Task TrustedAgentCanEnterButCannotManageNode()
    {
        using var folder = new Temp();
        var ownerDid = NewDid();
        var trustedDid = NewDid();
        var discovery = new StubDiscovery();
        var app = await BuildApp(folder.Path, ownerDid, discovery);
        await using (app)
        {
            Assert.Null(app.Directory.AddAgent("Доверенный", "https://trusted.test", trustedDid).Error);
            Assert.True(app.Directory.AllowsSession(trustedDid));
            Assert.False(app.Directory.IsOwnerDid(trustedDid));

            var trustedToken = Store.Token();
            using (var scope = app.App.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<Store>();
                db.Tickets.Add(new Ticket(Store.Digest(trustedToken), trustedDid, long.MaxValue));
                db.SaveChanges();
            }
            var trustedCookie = "session=" + trustedToken;
            Assert.Equal(HttpStatusCode.OK,
                (await app.Send(HttpMethod.Get, "/api/v2/me/stats?period=7d&timezone=UTC",
                    cookie: trustedCookie)).Response.StatusCode);
            foreach (var path in new[] { "/api/v2/node", "/api/v2/node/rag", "/api/v2/agents" })
            {
                var denied = await app.Send(HttpMethod.Get, path, cookie: trustedCookie);
                Assert.Equal(HttpStatusCode.Forbidden, denied.Response.StatusCode);
                using var problem = JsonDocument.Parse(denied.Body);
                Assert.Equal("owner_required", problem.RootElement.GetProperty("code").GetString());
            }
            Assert.Equal(HttpStatusCode.Forbidden, (await app.Send(HttpMethod.Post, "/api/v2/agents/settings",
                """{"autoTrust":true}""", origin: Cabinet, cookie: trustedCookie)).Response.StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await app.Send(HttpMethod.Post, "/api/v2/agents/remove",
                """{"url":"https://trusted.test"}""", origin: Cabinet, cookie: trustedCookie)).Response.StatusCode);

            Assert.Equal(HttpStatusCode.OK,
                (await app.Send(HttpMethod.Get, "/api/v2/node", cookie: app.OwnerCookie)).Response.StatusCode);
            Assert.Equal(HttpStatusCode.OK,
                (await app.Send(HttpMethod.Get, "/api/v2/agents", cookie: app.OwnerCookie)).Response.StatusCode);
        }
    }

    /// <summary>Явно распознанный legacy-агент входит по /1, но не получает прав владельца.</summary>
    [Fact]
    public async Task LegacyAgentV1CanEnterInPublicMode()
    {
        using var folder = new Temp();
        var ownerDid = NewDid();
        using var agentKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var agentDid = Viewer.Did(agentKey);
        var discovery = new StubDiscovery(new Dictionary<string, DiscoveredAgent>
        {
            ["https://legacy.test"] = new(agentDid, "Старый агент", LegacyV1: true)
        });
        var app = await BuildApp(folder.Path, ownerDid, discovery);
        await using (app)
        {
            var enabled = await app.Send(HttpMethod.Post, "/api/v2/agents/settings",
                """{"autoTrust":true}""", origin: Cabinet, cookie: app.OwnerCookie);
            Assert.Equal(HttpStatusCode.OK, enabled.Response.StatusCode);
            var start = await app.Send(HttpMethod.Post, "/auth/start",
                """{"agent":"https://legacy.test"}""", origin: Cabinet);
            Assert.Equal(HttpStatusCode.OK, start.Response.StatusCode);
            using var startDoc = JsonDocument.Parse(start.Body);
            var launch = new Uri(startDoc.RootElement.GetProperty("url").GetString()!);
            Assert.StartsWith("https://legacy.test/api/viewer/open?", launch.AbsoluteUri);
            var query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(launch.Query);
            Assert.Equal("60", query["ttlSeconds"].ToString());
            var callback = new Uri(query["url"].ToString());
            var state = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(callback.Query)["state"].ToString();
            Assert.Equal(64, state.Length);
            var attemptCookie = start.Response.Headers.GetValues("Set-Cookie")
                .Single(x => x.StartsWith("__Host-attempt=")).Split(';')[0];

            var signer = app.App.Services.GetRequiredService<ViewerV2Signer>();
            var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var payload = Encoding.UTF8.GetBytes(
                $"VIEWER-ASSERTION/1\naud={signer.Did}\nsubject={agentDid}\nexpires={now + 60}\nprincipalPresent=true\nprincipalType=person");
            var hash = Convert.ToHexStringLower(SHA256.HashData(payload));
            var nonce = Guid.NewGuid().ToString("N");
            var canonical = $"POST\n{Viewer.Path}\n{hash}\n{now}\n{nonce}";
            var signature = agentKey.SignData(Encoding.UTF8.GetBytes(canonical), HashAlgorithmName.SHA256,
                DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
            var assertion = JsonSerializer.Serialize(new
            {
                agentDid,
                timestamp = now,
                nonce,
                signature = Convert.ToBase64String(signature),
                payload = Convert.ToBase64String(payload)
            });
            var exchangeBody = "{\"state\":" + JsonSerializer.Serialize(state) + ",\"assertion\":" + assertion + "}";
            var parsedAssertion = JsonSerializer.Deserialize<Assertion>(assertion,
                new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
            Assert.NotNull(Viewer.Verify(parsedAssertion, signer.Did, now));
            Assert.Contains(app.Directory.List(), a => a.LegacyV1 && a.Did == agentDid);
            using (var scope = app.App.Services.CreateScope())
            {
                var storedAttempt = scope.ServiceProvider.GetRequiredService<Store>().AttemptsV2
                    .Single(x => x.Id == Store.Digest(state));
                Assert.Equal(agentDid, storedAttempt.ExpectedAgentDid);
                Assert.Equal(signer.Did, storedAttempt.ServiceDid);
                Assert.Equal("https://app.geocontext.test/auth/callback", storedAttempt.Callback);
                Assert.Equal(Viewer.Path, storedAttempt.ExchangePath);
                Assert.Equal("", storedAttempt.ChallengeHash);
                Assert.Equal("", storedAttempt.RequestHash);
            }
            var exchange = await app.Send(HttpMethod.Post, ViewerV2.ExchangePath, exchangeBody,
                origin: Cabinet, cookie: attemptCookie);
            Assert.Equal(HttpStatusCode.NoContent, exchange.Response.StatusCode);
            var sessionCookie = exchange.Response.Headers.GetValues("Set-Cookie")
                .Single(x => x.StartsWith("__Host-geo=") && !x.StartsWith("__Host-geo=;")).Split(';')[0];
            var accountCookie = "session=" + sessionCookie.Split('=', 2)[1];

            Assert.True(app.Directory.IsTrustedDid(agentDid));
            Assert.False(app.Directory.IsOwnerDid(agentDid));
            Assert.Contains(app.Directory.List(), a => a.LegacyV1 && a.Did == agentDid);
            Assert.Equal(HttpStatusCode.OK, (await app.Send(HttpMethod.Get,
                "/api/v2/me/stats?period=7d&timezone=UTC", cookie: accountCookie)).Response.StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await app.Send(HttpMethod.Get,
                "/api/v2/node", cookie: accountCookie)).Response.StatusCode);
        }
    }

    /// <summary>Проверка /2 отличает поддерживающий агент от старого legacy-агента.</summary>
    [Fact]
    public async Task DiscoveryDetectsLegacyProtocol()
    {
        var did = NewDid();
        var card = JsonSerializer.Serialize(new { did, principalName = "Агент" });
        var legacy = new StubHandler(new Dictionary<string, (HttpStatusCode, string)>
        {
            ["https://agent.test/api/agents/cybercard"] = (HttpStatusCode.OK, card),
            ["https://agent.test/api/viewer/v2/request?req="] = (HttpStatusCode.Unauthorized,
                """{"error":"Authorization header required"}""")
        });
        var old = await new AgentDiscovery(legacy).DiscoverAsync("https://agent.test");
        Assert.NotNull(old);
        Assert.True(old!.LegacyV1);

        var modern = new StubHandler(new Dictionary<string, (HttpStatusCode, string)>
        {
            ["https://agent.test/api/agents/cybercard"] = (HttpStatusCode.OK, card),
            ["https://agent.test/api/viewer/v2/request?req="] = (HttpStatusCode.BadRequest,
                """{"error":"invalid_json"}""")
        });
        var current = await new AgentDiscovery(modern).DiscoverAsync("https://agent.test");
        Assert.NotNull(current);
        Assert.False(current!.LegacyV1);
    }
}
