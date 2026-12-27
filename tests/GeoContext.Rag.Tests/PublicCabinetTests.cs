using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace GeoContext.Rag.Tests;

/// <summary>Публичный режим: конфигурация, маршруты, вход и обмен VIEWER-ASSERTION/2.</summary>
public class PublicCabinetTests
{
    private const string ServicePrivateKey =
        "MIGHAgEAMBMGByqGSM49AgEGCCqGSM49AwEHBG0wawIBAQQgMViuBnP2ohg98nbuzO+ed/OZxmhFiEJ2o2y4NlcCAu6hRANCAATR3qOm4HzEX0AX3sdN4qnoR8Qqevj7x32vjsStkR+/nrucRZ2K3t+Aoxvr7pyc59sUxfX9ji8B6bPWp7dDr88a";
    private const string AgentPrivateKey =
        "MIGHAgEAMBMGByqGSM49AgEGCCqGSM49AwEHBG0wawIBAQQgcY6r5fpaiGS/7na/u9YY3Ulf2L5ie++bDAtp+4fdMCGhRANCAARjQEkjHTb0UPHI6o3Ges7r+7ZbKZfYpuU7EfcvzU0W3QDbWRWDL/jax+4XcLqCWTAZ4WwJKOMfmDSU7t+ldHmO";
    private const string ServiceDid =
        "did:cybercore:MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAE0d6jpuB8xF9AF97HTeKp6EfEKnr4-8d9r47ErZEfv567nEWdit7fgKMb6-6cnOfbFMX1_Y4vAemz1qe3Q6_PGg";
    private const string AgentDid =
        "did:cybercore:MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEY0BJIx029FDxyOqNxnrO6_u2WymX2KblOxH3L81NFt0A21kVgy_42sfuF3C6glkwGeFsCSjjH5g0lO7fpXR5jg";
    private const string Cabinet = "https://app.geocontext.test";
    private const string Landing = "https://geocontext.test";
    private const string AgentOrigin = "https://agent.test";
    private const string Callback = Cabinet + "/auth/callback";
    private const string ExchangePath = "/api/geocontext/viewer/session";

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
        public const string Avatar = "data:image/png;base64,QUJD";
        public int Calls { get; private set; }

        public Task<DiscoveredAgent?> DiscoverAsync(string origin, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult(origin == AgentOrigin
                ? new DiscoveredAgent(AgentDid, "Агент", Avatar: Avatar)
                : null);
        }
    }

    private static ConfigurationManager Config(bool viewerV2 = true)
    {
        var config = new ConfigurationManager
        {
            ["DeploymentMode"] = "Public",
            ["AuthenticationMode"] = viewerV2 ? "ViewerV2" : "Disabled",
            ["PublicOrigin"] = Cabinet,
            ["LandingOrigin"] = Landing,
            ["AllowedHosts"] = "app.geocontext.test;geocontext.test;localhost",
            ["PublicAgents:0:Name"] = "Агент",
            ["PublicAgents:0:Url"] = AgentOrigin,
            ["PublicAgents:0:Did"] = AgentDid
        };
        return config;
    }

    /// <summary>Конфигурация отклоняет небезопасные сочетания, а не деградирует до /1 или Disabled.</summary>
    [Fact]
    public void DeploymentValidationIsStrict()
    {
        var deployment = Deployment.Read(Config());
        Assert.True(deployment.ViewerV2);
        Assert.Equal(Cabinet, deployment.Origin);
        Assert.Equal(Landing, deployment.LandingOrigin);
        Assert.Equal(1800, deployment.SessionTtlSeconds);
        Assert.True(deployment.IsOwnerDid(AgentDid));

        var withTrusted = Config();
        withTrusted["PublicAgents:1:Name"] = "Доверенный";
        withTrusted["PublicAgents:1:Url"] = "https://trusted.test";
        withTrusted["PublicAgents:1:Did"] = ServiceDid;
        var separated = Deployment.Read(withTrusted);
        Assert.True(separated.IsOwnerDid(AgentDid));
        Assert.False(separated.IsOwnerDid(ServiceDid));

        foreach (var mutate in new Action<ConfigurationManager>[]
        {
            c => c["AuthenticationMode"] = "LocalTest",
            c => c["AuthenticationMode"] = "Disabled",
            c => c["AuthenticationMode"] = "",
            c => c["PublicOrigin"] = "http://app.geocontext.test",
            c => c["PublicOrigin"] = "https://app.geocontext.test/",
            c => c["LandingOrigin"] = Cabinet,
            c => c["AllowedHosts"] = "app.geocontext.test;localhost",
            c => c["ASPNETCORE_FORWARDEDHEADERS_ENABLED"] = "true",
            c => c["SessionTtlSeconds"] = "1",
            c => c["OwnerDid"] = "did:cybercore:bad",
            c => c["OwnerDid"] = ServiceDid,
            c => c["PublicAgents:0:Url"] = "http://agent.test",
            c => c["PublicAgents:0:Url"] = "https://agent.test/path",
            c => c["PublicAgents:0:Did"] = "did:cybercore:bad",
            c => c["PublicAgents:0:Name"] = ""
        })
        {
            var bad = Config();
            mutate(bad);
            Assert.Throws<InvalidOperationException>(() => Deployment.Read(bad));
        }
        var empty = Config();
        empty["PublicAgents:0:Name"] = null;
        empty["PublicAgents:0:Url"] = null;
        empty["PublicAgents:0:Did"] = null;
        Assert.Throws<InvalidOperationException>(() => Deployment.Read(empty));
    }

    /// <summary>Заявка неизвестного агента сохраняется, а добавленный через кабинет агент переживает перезапуск.</summary>
    [Fact]
    public void PublicAgentDirectoryKeepsRequestsAndDynamicAgents()
    {
        using var folder = new Temp();
        var deployment = Deployment.Read(Config());
        var data = Path.Combine(folder.Path, "data");
        Directory.CreateDirectory(data);
        var storage = new StoragePaths(data, folder.Path, folder.Path);
        var directory = new PublicAgentDirectory(deployment, storage);

        Assert.Single(directory.List());
        Assert.Equal("Агент", directory.FindName(AgentDid));
        Assert.Null(directory.FindName("did:cybercore:unknown"));
        Assert.True(directory.RecordRequest("https://new.test"));
        Assert.False(directory.RecordRequest("https://new.test"));
        var request = Assert.Single(directory.Requests());
        Assert.Equal(2, request.Attempts);

        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var did = Viewer.Did(key);
        Assert.Equal("invalid_did", directory.AddAgent("Новый", "https://new.test", "did:cybercore:bad").Error);
        var (agent, error) = directory.AddAgent("Новый", "https://new.test", did);
        Assert.Null(error);
        Assert.NotNull(agent);
        Assert.Equal("Новый", directory.FindName(did));
        Assert.Empty(directory.Requests());
        Assert.False(directory.IsOwnerDid(did));
        Assert.True(directory.IsTrustedDid(did));
        Assert.True(directory.AllowsSession(did));
        Assert.True(directory.TryResolve("https://new.test", out var resolved));
        Assert.Equal(did, resolved.Did);
        Assert.Equal("did_exists", directory.AddAgent("Другой", "https://other.test", did).Error);
        Assert.False(directory.RemoveAgent(AgentOrigin));

        var reloaded = new PublicAgentDirectory(deployment, storage);
        Assert.Equal(2, reloaded.List().Count);
        Assert.False(reloaded.IsOwnerDid(did));
        Assert.True(reloaded.AllowsSession(did));
        Assert.True(reloaded.RemoveAgent("https://new.test"));
        Assert.False(reloaded.AllowsSession(did));
        Assert.Single(new PublicAgentDirectory(deployment, storage).List());
    }

    /// <summary>Полный сценарий входа /2, отказы и доступ к API кабинета.</summary>
    [Fact]
    public async Task PublicCabinetFlowAndNegativeCases()
    {
        using var folder = new Temp();
        var deployment = Deployment.Read(Config());
        using var serviceKey = ECDsa.Create();
        serviceKey.ImportPkcs8PrivateKey(Convert.FromBase64String(ServicePrivateKey), out _);
        using var agentKey = ECDsa.Create();
        agentKey.ImportPkcs8PrivateKey(Convert.FromBase64String(AgentPrivateKey), out _);
        Assert.Equal(ServiceDid, Viewer.Did(serviceKey));
        Assert.Equal(AgentDid, Viewer.Did(agentKey));
        var discovery = new StubDiscovery();

        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.Configuration["AllowedHosts"] = "app.geocontext.test;geocontext.test;localhost";
        var data = Path.Combine(folder.Path, "data");
        var keys = Path.Combine(folder.Path, "keys");
        var auditDir = Path.Combine(folder.Path, "audit");
        Directory.CreateDirectory(data);
        Directory.CreateDirectory(keys);
        Directory.CreateDirectory(auditDir);
        var storage = new StoragePaths(data, keys, auditDir);
        builder.Services.AddSingleton(deployment);
        builder.Services.AddSingleton(storage);
        builder.Services.AddSingleton<IAgentDiscovery>(discovery);
        builder.Services.AddSingleton(sp => new AgentAvatarCache(sp.GetRequiredService<IAgentDiscovery>()));
        builder.Services.AddSingleton<PublicAgentDirectory>();
        builder.Services.AddDbContext<Store>(o => o.UseSqlite($"Data Source={Path.Combine(data, "geo.db")};Pooling=False"));
        builder.Services.AddDbContext<AuditStore>(o => o.UseSqlite($"Data Source={Path.Combine(auditDir, "events.db")};Pooling=False"));
        builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(keys));
        builder.Services.AddScoped<Journal>();
        builder.Services.AddSingleton(new RagSettings { Enabled = false, BaseUrl = "http://127.0.0.1:1" });
        builder.Services.AddSingleton<IRagClient>(sp => new HttpRagClient(sp.GetRequiredService<RagSettings>()));
        builder.Services.AddSingleton<IDocumentStorage>(new DocumentFileStorage(data));
        builder.Services.AddScoped<IResearchStore, ResearchStore>();
        builder.Services.AddSingleton<IObjectTypeCatalog>(_ => ObjectTypeCatalog.CreateDefault());
        builder.Services.AddSingleton<DeterministicResearchRunner>();
        builder.Services.AddScoped<IResearchRunner, RagResearchRunner>();
        builder.Services.AddScoped<IFoundationStore, FoundationStore>();
        builder.Services.AddScoped<IAccountSettingsStore, AccountSettingsStore>();
        builder.Services.AddScoped<ILlmKeyStore, ProtectedLlmKeyStore>();
        builder.Services.AddScoped<AccountService>();
        builder.Services.AddScoped<IdempotencyService>();
        builder.Services.AddScoped<ISyntheticDatasetSeeder>(services => new SyntheticDatasetSeeder(
            services.GetRequiredService<IFoundationStore>(),
            services.GetRequiredService<IObjectSignatureService>(),
            services.GetRequiredService<IObjectTypeCatalog>(),
            services.GetRequiredService<DeterministicResearchRunner>()));
        builder.Services.AddScoped<FoundationService>();
        builder.Services.AddScoped<IDocumentIndexStore, DocumentIndexStore>();
        builder.Services.AddScoped<KnowledgeService>();
        builder.Services.AddSingleton<IObjectSignatureService>(new LocalSignatureService(Store.LoadServiceKey(Path.Combine(keys, "service-did.pk8"))));
        var signerKey = ECDsa.Create();
        signerKey.ImportPkcs8PrivateKey(Convert.FromBase64String(ServicePrivateKey), out _);
        var signer = new ViewerV2Signer(signerKey, ServiceDid);
        builder.Services.AddSingleton(signer);
        builder.Services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = 429;
            o.AddPolicy("login", ctx => RateLimitPartition.GetFixedWindowLimiter("login",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 1000, Window = TimeSpan.FromMinutes(1) }));
            o.AddPolicy("upload", ctx => RateLimitPartition.GetFixedWindowLimiter("upload",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 1000, Window = TimeSpan.FromMinutes(1) }));
        });
        await using var app = builder.Build();
        using (var scope = app.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<Store>().Upgrade();
            scope.ServiceProvider.GetRequiredService<AuditStore>().Database.EnsureCreated();
        }
        app.Use(Journal.Observe);
        app.UseViewer(deployment);
        app.UseRouting();
        app.UseRateLimiter();
        var directory = app.Services.GetRequiredService<PublicAgentDirectory>();
        app.MapViewer(deployment, signer, directory);
        app.MapFoundation("__Host-geo");
        app.MapCompatibility(deployment, signer, directory);
        app.MapDocuments("__Host-geo", deployment);
        app.MapRag("__Host-geo");
        app.MapAccount("__Host-geo", directory);
        app.Urls.Add("http://127.0.0.1:0");
        await app.StartAsync();
        using var handler = new HttpClientHandler { UseCookies = false, AllowAutoRedirect = false };
        using var client = new HttpClient(handler) { BaseAddress = new Uri(app.Urls.Single()) };

        async Task<(HttpResponseMessage Response, string Body)> Send(HttpMethod method, string path, string host,
            string? origin = null, string? cookie = null, string? json = null, string? fetchSite = null)
        {
            using var request = new HttpRequestMessage(method, path);
            request.Headers.Host = host;
            if (origin != null) request.Headers.TryAddWithoutValidation("Origin", origin);
            if (fetchSite != null) request.Headers.TryAddWithoutValidation("Sec-Fetch-Site", fetchSite);
            if (cookie != null) request.Headers.TryAddWithoutValidation("Cookie", cookie);
            if (json != null)
            {
                request.Content = new StringContent(json, Encoding.UTF8);
                request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            }
            var response = await client.SendAsync(request);
            var body = await response.Content.ReadAsStringAsync();
            return (response, body);
        }

        var landingPage = await Send(HttpMethod.Get, "/", "geocontext.test");
        Assert.Equal(HttpStatusCode.OK, landingPage.Response.StatusCode);
        Assert.Contains(ServiceDid, landingPage.Body);
        Assert.Contains("id=\"features\"", landingPage.Body);
        Assert.Contains("https://app.geocontext.ru/", landingPage.Body);
        Assert.Contains(":root:has(.btn-cabinet:active)", landingPage.Body);
        Assert.DoesNotContain("<script", landingPage.Body, StringComparison.OrdinalIgnoreCase);
        var landingCsp = string.Join("; ", landingPage.Response.Headers.GetValues("Content-Security-Policy"));
        Assert.Contains("default-src 'none'", landingCsp);
        Assert.Contains("style-src 'unsafe-inline'", landingCsp);
        Assert.Contains("img-src data:", landingCsp);
        Assert.DoesNotContain("script-src", landingCsp);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Get, "/health", "geocontext.test")).Response.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Get, "/api/auth/me", "geocontext.test")).Response.StatusCode);
        var health = await Send(HttpMethod.Get, "/health", "app.geocontext.test");
        Assert.Equal(HttpStatusCode.OK, health.Response.StatusCode);
        Assert.Equal("", health.Body);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, "/api/v1/session", "app.geocontext.test")).Response.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, "/api/v2/node", "app.geocontext.test")).Response.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, "/api/documents/", "app.geocontext.test")).Response.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, "/api/account/unknown", "app.geocontext.test")).Response.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Get, "/login", "app.geocontext.test")).Response.StatusCode);
        var agents = await Send(HttpMethod.Get, "/api/v1/session/agents", "app.geocontext.test");
        Assert.Equal(HttpStatusCode.OK, agents.Response.StatusCode);
        Assert.DoesNotContain("https://agent.test", agents.Body);
        Assert.DoesNotContain("did:cybercore", agents.Body);
        using (var agentsDoc = JsonDocument.Parse(agents.Body))
            Assert.Equal(0, agentsDoc.RootElement.GetProperty("items").GetArrayLength());
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await Send(HttpMethod.Get, "/api/v1/session/avatar", "app.geocontext.test")).Response.StatusCode);
        var agentAvatars = await Send(HttpMethod.Get, "/api/v1/session/agents/avatars", "app.geocontext.test");
        Assert.Equal(HttpStatusCode.OK, agentAvatars.Response.StatusCode);
        using (var avatarDoc = JsonDocument.Parse(agentAvatars.Body))
        {
            var items = avatarDoc.RootElement.GetProperty("items");
            Assert.Equal(0, items.GetArrayLength());
        }
        Assert.Equal(0, discovery.Calls);
        var badAgent = await Send(HttpMethod.Get, "/api/v1/session/login?agent=" + Uri.EscapeDataString("https://unknown.test"),
            "app.geocontext.test");
        Assert.Equal(HttpStatusCode.BadRequest, badAgent.Response.StatusCode);
        Assert.Contains("не подключён", badAgent.Body);
        Assert.Single(directory.Requests());
        Assert.Equal("https://unknown.test", directory.Requests()[0].Url);
        var wrongOrigin = await Send(HttpMethod.Post, "/auth/start", "app.geocontext.test", "https://evil.test",
            json: """{"agent":"https://agent.test"}""");
        Assert.Equal(HttpStatusCode.Forbidden, wrongOrigin.Response.StatusCode);

        async Task<(string State, string AttemptCookie, string RequestPayloadText, byte[] RequestPayload,
            string RequestCallback, string RequestExchange, long RequestExpires)> Login()
        {
            var response = await Send(HttpMethod.Get, "/api/v1/session/login?agent=" + Uri.EscapeDataString(AgentOrigin + "/"),
                "app.geocontext.test");
            Assert.Equal(HttpStatusCode.Redirect, response.Response.StatusCode);
            var location = response.Response.Headers.Location!.ToString();
            Assert.StartsWith(AgentOrigin + "/api/viewer/v2/request?req=", location);
            var req = location[(AgentOrigin + "/api/viewer/v2/request?req=").Length..];
            Assert.True(ViewerV2.TryDecodeBase64Url(req, out var envelopeBytes));
            using var doc = JsonDocument.Parse(envelopeBytes);
            var payloadBase64 = doc.RootElement.GetProperty("payload").GetString()!;
            var payload = Convert.FromBase64String(payloadBase64);
            var payloadText = Encoding.UTF8.GetString(payload);
            var lines = payloadText.Split('\n');
            Assert.Equal("VIEWER-REQUEST/2", lines[0]);
            Assert.Equal("purpose=viewer-launch-request/2", lines[1]);
            Assert.Equal("serviceDid=" + ServiceDid, lines[2]);
            Assert.Equal("agentDid=" + AgentDid, lines[3]);
            Assert.Equal("callback=" + Callback, lines[4]);
            Assert.Equal("exchangePath=" + ExchangePath, lines[7]);
            var canonical = ViewerV2.BuildLaunchSignatureCanonical(payload,
                doc.RootElement.GetProperty("timestamp").GetInt64(),
                doc.RootElement.GetProperty("nonce").GetString()!);
            Assert.True(Viewer.VerifyDetached(ServiceDid, Encoding.UTF8.GetBytes(canonical),
                doc.RootElement.GetProperty("signature").GetString()!));
            var setCookie = response.Response.Headers.GetValues("Set-Cookie").Single(x => x.StartsWith("__Host-attempt="));
            Assert.Contains("secure", setCookie, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("httponly", setCookie, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("samesite=lax", setCookie, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("path=/", setCookie, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("domain=", setCookie, StringComparison.OrdinalIgnoreCase);
            var cookie = setCookie.Split(';')[0];
            var state = lines[5]["state=".Length..];
            return (state, cookie, payloadText, payload, Callback, ExchangePath,
                long.Parse(lines[8]["expires=".Length..]));
        }

        string AssertionJson(string state, byte[] requestPayload, long requestExpires, string callback = Callback,
            string challenge = "", string? signedBy = null, long? timestampOverride = null)
        {
            var lines = Encoding.UTF8.GetString(requestPayload).Split('\n');
            var challengeValue = string.IsNullOrEmpty(challenge) ? lines[6]["challenge=".Length..] : challenge;
            var now = timestampOverride ?? DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var key = signedBy == null ? agentKey : serviceKey;
            var signedDid = signedBy ?? AgentDid;
            var nonce = Guid.NewGuid().ToString("N");
            var payload = ViewerV2.BuildAssertionPayload(ServiceDid, signedDid,
                callback, state, challengeValue, ExchangePath, ViewerV2.Sha256Hex(requestPayload),
                requestExpires, now + 60);
            var canonical = ViewerV2.BuildAssertionSignatureCanonical(payload, ExchangePath, now, nonce);
            var signature = key.SignData(Encoding.UTF8.GetBytes(canonical), HashAlgorithmName.SHA256,
                DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
            return JsonSerializer.Serialize(new
            {
                version = 2,
                agentDid = signedDid,
                timestamp = now,
                nonce,
                signature = Convert.ToBase64String(signature),
                payload = Convert.ToBase64String(payload)
            });
        }

        string ExchangeBody(string state, string assertionJson) =>
            "{\"state\":" + JsonSerializer.Serialize(state) + ",\"assertion\":" + assertionJson + "}";

        // Успешный вход по /2.
        var login = await Login();
        var assertion = AssertionJson(login.State, login.RequestPayload, login.RequestExpires);
        var exchange = await Send(HttpMethod.Post, ExchangePath, "app.geocontext.test", Cabinet, login.AttemptCookie,
            ExchangeBody(login.State, assertion));
        Assert.Equal(HttpStatusCode.NoContent, exchange.Response.StatusCode);
        var setCookies = exchange.Response.Headers.GetValues("Set-Cookie").ToArray();
        Assert.Contains(setCookies, x => x.StartsWith("__Host-attempt=;"));
        var sessionCookie = setCookies.Single(x => x.StartsWith("__Host-geo=") && !x.StartsWith("__Host-geo=;"));
        Assert.Contains("secure", sessionCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", sessionCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=lax", sessionCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("max-age=1800", sessionCookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("domain=", sessionCookie, StringComparison.OrdinalIgnoreCase);
        var session = sessionCookie.Split(';')[0];

        var replay = await Send(HttpMethod.Post, ExchangePath, "app.geocontext.test", Cabinet, login.AttemptCookie,
            ExchangeBody(login.State, assertion));
        Assert.Equal(HttpStatusCode.Unauthorized, replay.Response.StatusCode);

        // iOS Safari: same-origin POST обмена /2 с Origin: null (Referrer-Policy: no-referrer)
        // и с Sec-Fetch-Site: same-origin должен проходить.
        var safariLogin = await Login();
        var safariAssertion = AssertionJson(safariLogin.State, safariLogin.RequestPayload, safariLogin.RequestExpires);
        var safariExchange = await Send(HttpMethod.Post, ExchangePath, "app.geocontext.test", origin: "null",
            cookie: safariLogin.AttemptCookie, json: ExchangeBody(safariLogin.State, safariAssertion),
            fetchSite: "same-origin");
        Assert.Equal(HttpStatusCode.NoContent, safariExchange.Response.StatusCode);
        Assert.Contains(safariExchange.Response.Headers.GetValues("Set-Cookie"),
            x => x.StartsWith("__Host-geo=") && !x.StartsWith("__Host-geo=;"));

        var nullCrossSite = await Send(HttpMethod.Post, "/auth/start", "app.geocontext.test", origin: "null",
            json: """{"agent":"https://agent.test"}""", fetchSite: "cross-site");
        Assert.Equal(HttpStatusCode.Forbidden, nullCrossSite.Response.StatusCode);
        var absentOrigin = await Send(HttpMethod.Post, "/auth/start", "app.geocontext.test", origin: null,
            json: """{"agent":"https://agent.test"}""");
        Assert.Equal(HttpStatusCode.OK, absentOrigin.Response.StatusCode);

        var me = await Send(HttpMethod.Get, "/api/v1/session", "app.geocontext.test", cookie: session);
        Assert.Equal(HttpStatusCode.OK, me.Response.StatusCode);
        using (var meDoc = JsonDocument.Parse(me.Body))
        {
            Assert.Equal(AgentDid, meDoc.RootElement.GetProperty("agent").GetProperty("id").GetString());
            Assert.Equal("Агент", meDoc.RootElement.GetProperty("agent").GetProperty("name").GetString());
            Assert.True(meDoc.RootElement.GetProperty("capabilities").GetProperty("manageKeys").GetBoolean());
            var expires = DateTime.Parse(meDoc.RootElement.GetProperty("expiresAt").GetString()!,
                null, System.Globalization.DateTimeStyles.RoundtripKind);
            Assert.InRange((expires.ToUniversalTime() - DateTime.UtcNow).TotalMinutes, 29, 31);
        }
        var sessionAvatar = await Send(HttpMethod.Get, "/api/v1/session/avatar", "app.geocontext.test", cookie: session);
        Assert.Equal(HttpStatusCode.OK, sessionAvatar.Response.StatusCode);
        using (var avatarDoc = JsonDocument.Parse(sessionAvatar.Body))
            Assert.Equal(StubDiscovery.Avatar, avatarDoc.RootElement.GetProperty("avatar").GetString());
        Assert.Equal(1, discovery.Calls);
        var materials = await Send(HttpMethod.Get, "/api/v1/materials/", "app.geocontext.test", cookie: session);
        Assert.Equal(HttpStatusCode.OK, materials.Response.StatusCode);
        Assert.Contains("\"items\":[", materials.Body);
        Assert.Contains("\"nextCursor\":", materials.Body);
        var node = await Send(HttpMethod.Get, "/api/v2/node", "app.geocontext.test", cookie: session);
        Assert.Equal(HttpStatusCode.OK, node.Response.StatusCode);
        using (var uploadForm = new MultipartFormDataContent())
        {
            uploadForm.Add(new StringContent("Текст материала", Encoding.UTF8, "text/plain"), "file", "note.txt");
            using var uploadRequest = new HttpRequestMessage(HttpMethod.Post, "/api/v1/materials/");
            uploadRequest.Headers.Host = "app.geocontext.test";
            uploadRequest.Headers.TryAddWithoutValidation("Origin", Cabinet);
            uploadRequest.Headers.TryAddWithoutValidation("Cookie", session);
            uploadRequest.Content = uploadForm;
            var uploadResponse = await client.SendAsync(uploadRequest);
            var uploadBody = await uploadResponse.Content.ReadAsStringAsync();
            Assert.True(uploadResponse.StatusCode == HttpStatusCode.Created, uploadBody);
        }
        Assert.Equal(HttpStatusCode.NoContent, (await Send(HttpMethod.Delete, "/api/v1/session", "app.geocontext.test",
            Cabinet, session)).Response.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, "/api/v1/session", "app.geocontext.test",
            cookie: session)).Response.StatusCode);

        // Отклонение /1 в публичном режиме.
        var v1Login = await Login();
        var legacyPayload = Encoding.UTF8.GetBytes($"VIEWER-ASSERTION/1\naud={ServiceDid}\nsubject={AgentDid}\nexpires={DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 60}\nprincipalPresent=true\nprincipalType=person");
        var legacyHash = ViewerV2.Sha256Hex(legacyPayload);
        var legacyNow = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var legacySig = agentKey.SignData(Encoding.UTF8.GetBytes($"POST\n{ExchangePath}\n{legacyHash}\n{legacyNow}\nfedcba9876543210fedcba9876543210"),
            HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        var legacyAssertion = JsonSerializer.Serialize(new
        {
            agentDid = AgentDid, timestamp = legacyNow, nonce = "fedcba9876543210fedcba9876543210",
            signature = Convert.ToBase64String(legacySig), payload = Convert.ToBase64String(legacyPayload)
        });
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Post, ExchangePath, "app.geocontext.test",
            Cabinet, v1Login.AttemptCookie, ExchangeBody(v1Login.State, legacyAssertion))).Response.StatusCode);

        // Чужой callback, чужой DID, чужой браузер, просроченная попытка и параллельный обмен.
        var wrongCallback = await Login();
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Post, ExchangePath, "app.geocontext.test",
            Cabinet, wrongCallback.AttemptCookie,
            ExchangeBody(wrongCallback.State, AssertionJson(wrongCallback.State, wrongCallback.RequestPayload,
                wrongCallback.RequestExpires, "https://evil.test/auth/callback")))).Response.StatusCode);
        var wrongDid = await Login();
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Post, ExchangePath, "app.geocontext.test",
            Cabinet, wrongDid.AttemptCookie,
            ExchangeBody(wrongDid.State, AssertionJson(wrongDid.State, wrongDid.RequestPayload,
                wrongDid.RequestExpires, signedBy: ServiceDid)))).Response.StatusCode);
        var wrongBrowser = await Login();
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Post, ExchangePath, "app.geocontext.test",
            Cabinet, "__Host-attempt=other",
            ExchangeBody(wrongBrowser.State, AssertionJson(wrongBrowser.State, wrongBrowser.RequestPayload,
                wrongBrowser.RequestExpires)))).Response.StatusCode);

        var expired = await Login();
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<Store>();
            db.AttemptsV2.ExecuteUpdate(s => s.SetProperty(x => x.Expires, DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 1));
        }
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Post, ExchangePath, "app.geocontext.test",
            Cabinet, expired.AttemptCookie,
            ExchangeBody(expired.State, AssertionJson(expired.State, expired.RequestPayload,
                expired.RequestExpires)))).Response.StatusCode);

        var parallel = await Login();
        var parallelAssertion = AssertionJson(parallel.State, parallel.RequestPayload, parallel.RequestExpires);
        var parallelBody = ExchangeBody(parallel.State, parallelAssertion);
        var results = await Task.WhenAll(
            Send(HttpMethod.Post, ExchangePath, "app.geocontext.test", Cabinet, parallel.AttemptCookie, parallelBody),
            Send(HttpMethod.Post, ExchangePath, "app.geocontext.test", Cabinet, parallel.AttemptCookie, parallelBody));
        Assert.Equal(1, results.Count(r => r.Response.StatusCode == HttpStatusCode.NoContent));
        Assert.Equal(1, results.Count(r => r.Response.StatusCode == HttpStatusCode.Unauthorized));

        // Выход через /api/auth/logout отзывает отдельную сессию.
        var logoutLogin = await Login();
        var logoutExchange = await Send(HttpMethod.Post, ExchangePath, "app.geocontext.test", Cabinet,
            logoutLogin.AttemptCookie, ExchangeBody(logoutLogin.State,
                AssertionJson(logoutLogin.State, logoutLogin.RequestPayload, logoutLogin.RequestExpires)));
        Assert.Equal(HttpStatusCode.NoContent, logoutExchange.Response.StatusCode);
        var logoutCookie = logoutExchange.Response.Headers.GetValues("Set-Cookie")
            .Single(x => x.StartsWith("__Host-geo=") && !x.StartsWith("__Host-geo=;")).Split(';')[0];
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Get, "/api/auth/me", "app.geocontext.test",
            cookie: logoutCookie)).Response.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Send(HttpMethod.Post, "/api/auth/logout", "app.geocontext.test",
            Cabinet, logoutCookie)).Response.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, "/api/auth/me", "app.geocontext.test",
            cookie: logoutCookie)).Response.StatusCode);
        await app.StopAsync();
    }
}
