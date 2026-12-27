using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace GeoContext.Rag.Tests;

/// <summary>Регрессии совместимого API v1: история материалов и доменные статусы ошибок.</summary>
public class CompatibilityIssuesTests
{
    private sealed class Temp : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory().FullName;
        public void Dispose()
        {
            try { Directory.Delete(Path, true); } catch (IOException) { }
        }
    }

    private sealed class CompatibilityApp : IAsyncDisposable
    {
        public required WebApplication App { get; init; }
        public required HttpClient Client { get; init; }
        public required string Cookie { get; init; }
        public required ECDsa ServiceKey { get; init; }
        public required ECDsa SignerKey { get; init; }

        public async ValueTask DisposeAsync()
        {
            await App.StopAsync();
            await App.DisposeAsync();
            Client.Dispose();
            ServiceKey.Dispose();
            SignerKey.Dispose();
        }
    }

    private static async Task<CompatibilityApp> Build(string folder, string ownerDid, string ownerCookieToken)
    {
        var data = Path.Combine(folder, "data");
        var keys = Path.Combine(folder, "keys");
        var audit = Path.Combine(folder, "audit");
        Directory.CreateDirectory(data);
        Directory.CreateDirectory(keys);
        Directory.CreateDirectory(audit);
        var deployment = new Deployment(false, AuthenticationKind.LocalTest,
            "https://geocontext.localhost", "https://geocontext.localhost", [], 1800);
        var storage = new StoragePaths(data, keys, audit);
        var directory = new PublicAgentDirectory(deployment, storage);
        var serviceKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var signerKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var signer = new ViewerV2Signer(signerKey, Viewer.Did(signerKey));
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.Services.AddSingleton(deployment);
        builder.Services.AddSingleton(storage);
        builder.Services.AddSingleton(directory);
        builder.Services.AddSingleton(signer);
        builder.Services.AddSingleton<IObjectSignatureService>(new LocalSignatureService(serviceKey));
        builder.Services.AddSingleton<IObjectTypeCatalog>(_ => ObjectTypeCatalog.CreateDefault());
        builder.Services.AddSingleton(new RagSettings { Enabled = false, BaseUrl = "http://127.0.0.1:1" });
        builder.Services.AddSingleton<IRagClient>(sp => new HttpRagClient(sp.GetRequiredService<RagSettings>()));
        builder.Services.AddSingleton<IDocumentStorage>(new DocumentFileStorage(data));
        builder.Services.AddDbContext<Store>(o => o.UseSqlite($"Data Source={Path.Combine(data, "geo.db")};Pooling=False"));
        builder.Services.AddDbContext<AuditStore>(o => o.UseSqlite($"Data Source={Path.Combine(audit, "events.db")};Pooling=False"));
        builder.Services.AddScoped<Journal>();
        builder.Services.AddScoped<IResearchStore, ResearchStore>();
        builder.Services.AddScoped<IFoundationStore, FoundationStore>();
        builder.Services.AddScoped<FoundationService>();
        var app = builder.Build();
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<Store>();
            db.Upgrade();
            scope.ServiceProvider.GetRequiredService<AuditStore>().Database.EnsureCreated();
            db.Tickets.Add(new Ticket(Store.Digest(ownerCookieToken), ownerDid, long.MaxValue));
            db.SaveChanges();
        }
        app.MapFoundation(ViewerEndpoints.SessionCookie, directory);
        app.MapCompatibility(deployment, signer, directory);
        app.Urls.Add("http://127.0.0.1:0");
        await app.StartAsync();
        var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        client.DefaultRequestHeaders.Add("Cookie", "__Host-geo=" + ownerCookieToken);
        return new CompatibilityApp
        {
            App = app, Client = client, Cookie = "__Host-geo=" + ownerCookieToken,
            ServiceKey = serviceKey, SignerKey = signerKey
        };
    }

    /// <summary>Проверяет извлечение текста, сохранение номеров страниц и возврат точного оригинала.</summary>
    [Fact]
    public async Task PdfUploadPreservesOriginalAndPhysicalPageNumbers()
    {
        using var folder = new Temp();
        var builder = new UglyToad.PdfPig.Writer.PdfDocumentBuilder();
        var font = builder.AddStandard14Font(UglyToad.PdfPig.Fonts.Standard14Fonts.Standard14Font.Helvetica);
        builder.AddPage(300, 400).AddText("First page", 12, new UglyToad.PdfPig.Core.PdfPoint(20, 200), font);
        builder.AddPage(300, 400);
        builder.AddPage(300, 400).AddText("Last page", 12, new UglyToad.PdfPig.Core.PdfPoint(20, 200), font);
        var bytes = builder.Build();
        var path = Path.Combine(folder.Path, "test.pdf");
        await File.WriteAllBytesAsync(path, bytes);
        var pages = Extractor.Extract(new FileInfo(path));
        Assert.Equal([1, 3], pages.Select(page => page.Page!.Value).ToArray());
        Assert.Contains("Last page", pages[1].Text);

        await using var app = await Build(folder.Path, "did:test:alice", Store.Token());
        using var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(bytes), "file", "test.pdf");
        var upload = await app.Client.PostAsync("/api/v1/materials/", form);
        Assert.Equal(HttpStatusCode.Created, upload.StatusCode);
        using var material = JsonDocument.Parse(await upload.Content.ReadAsStringAsync());
        var id = material.RootElement.GetProperty("key").GetProperty("id").GetGuid();
        var url = $"/api/v1/materials/{id}/1/content";
        Assert.Equal(bytes, await app.Client.GetByteArrayAsync(url));
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(0, 3);
        using var partial = await app.Client.SendAsync(request);
        Assert.Equal(HttpStatusCode.PartialContent, partial.StatusCode);
        Assert.Equal(bytes[..4], await partial.Content.ReadAsByteArrayAsync());
        app.Client.DefaultRequestHeaders.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        using var v2 = await app.Client.PostAsync("/api/v2/materials/pdf", form);
        Assert.Equal(HttpStatusCode.Created, v2.StatusCode);
        using var signed = JsonDocument.Parse(await v2.Content.ReadAsStringAsync());
        Assert.Contains("Last page", signed.RootElement.GetProperty("content").GetProperty("text").GetString());
        var originalUrl = v2.Headers.Location + "/pdf";
        Assert.Equal(bytes, await app.Client.GetByteArrayAsync(originalUrl));
        using var replay = await app.Client.PostAsync("/api/v2/materials/pdf", form);
        Assert.Equal(v2.Headers.Location, replay.Headers.Location);
        app.Client.DefaultRequestHeaders.Remove("Cookie");
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.Client.GetAsync(originalUrl)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.Client.GetAsync(url)).StatusCode);
    }

    private static ObjectView CreateVersions(FoundationService service, string actor, string title, int versions)
    {
        var current = service.CreateMaterial(actor, new MaterialInput("document", title, "text/plain", title + " v1"));
        for (var version = 2; version <= versions; version++)
            current = service.UpdateMaterial(actor, current.Key, new UpdateMaterialInput(Text: $"{title} v{version}"),
                current.Etag);
        return current;
    }

    private static int[] ReadVersions(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.GetProperty("items").EnumerateArray()
            .Select(item => item.GetProperty("key").GetProperty("version").GetInt32()).ToArray();
    }

    private static string? ReadNextCursor(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.GetProperty("nextCursor").ValueKind == JsonValueKind.Null
            ? null : doc.RootElement.GetProperty("nextCursor").GetString();
    }

    /// <summary>101 доступная версия читается двумя страницами, а 100 версий не дают лишней страницы.</summary>
    [Fact]
    public async Task MaterialHistoryPaginatesInDescendingOrder()
    {
        using var folder = new Temp();
        var token = Store.Token();
        var app = await Build(folder.Path, "did:test:alice", token);
        await using (app)
        {
            Guid longId;
            Guid exactId;
            using (var scope = app.App.Services.CreateScope())
            {
                var service = scope.ServiceProvider.GetRequiredService<FoundationService>();
                longId = CreateVersions(service, "did:test:alice", "Длинная история", 101).Key.Id;
                exactId = CreateVersions(service, "did:test:alice", "Ровно сто", 100).Key.Id;
            }
            var first = await app.Client.GetAsync($"/api/v1/materials/{longId}/versions");
            Assert.Equal(HttpStatusCode.OK, first.StatusCode);
            var firstBody = await first.Content.ReadAsStringAsync();
            var firstVersions = ReadVersions(firstBody);
            Assert.Equal(Enumerable.Range(2, 100).Reverse().ToArray(), firstVersions);
            var cursor = ReadNextCursor(firstBody);
            Assert.False(string.IsNullOrWhiteSpace(cursor));

            var second = await app.Client.GetAsync(
                $"/api/v1/materials/{longId}/versions?cursor={Uri.EscapeDataString(cursor!)}");
            Assert.Equal(HttpStatusCode.OK, second.StatusCode);
            var secondBody = await second.Content.ReadAsStringAsync();
            Assert.Equal([1], ReadVersions(secondBody));
            Assert.Null(ReadNextCursor(secondBody));
            var all = firstVersions.Concat(ReadVersions(secondBody)).ToArray();
            Assert.Equal(Enumerable.Range(1, 101).Reverse().ToArray(), all);
            Assert.Equal(all.Length, all.Distinct().Count());

            var exact = await app.Client.GetAsync($"/api/v1/materials/{exactId}/versions");
            Assert.Equal(HttpStatusCode.OK, exact.StatusCode);
            var exactBody = await exact.Content.ReadAsStringAsync();
            Assert.Equal(Enumerable.Range(1, 100).Reverse().ToArray(), ReadVersions(exactBody));
            Assert.Null(ReadNextCursor(exactBody));

            var invalid = await app.Client.GetAsync($"/api/v1/materials/{longId}/versions?cursor=not-a-cursor");
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        }
    }

    /// <summary>Отсутствующая и недоступная версии дают одинаковый 404, а своя версия читается целиком.</summary>
    [Fact]
    public async Task MaterialReadPreservesDomainNotFound()
    {
        using var folder = new Temp();
        var token = Store.Token();
        var app = await Build(folder.Path, "did:test:alice", token);
        await using (app)
        {
            ObjectView own;
            ObjectView hidden;
            using (var scope = app.App.Services.CreateScope())
            {
                var service = scope.ServiceProvider.GetRequiredService<FoundationService>();
                own = service.CreateMaterial("did:test:alice",
                    new MaterialInput("document", "Свой документ", "text/plain", "Открытый текст"));
                hidden = service.CreateMaterial("did:test:bob",
                    new MaterialInput("document", "Секрет", "text/plain", "секретное содержимое"));
            }
            var ownVersion = await app.Client.GetAsync($"/api/v1/materials/{own.Key.Id}/{own.Key.Version}");
            Assert.Equal(HttpStatusCode.OK, ownVersion.StatusCode);
            var ownContent = await app.Client.GetAsync(
                $"/api/v1/materials/{own.Key.Id}/{own.Key.Version}/content");
            Assert.Equal(HttpStatusCode.OK, ownContent.StatusCode);
            Assert.Equal("Открытый текст", await ownContent.Content.ReadAsStringAsync());

            var missing = await app.Client.GetAsync($"/api/v1/materials/{Guid.NewGuid()}/1");
            var missingContent = await app.Client.GetAsync($"/api/v1/materials/{Guid.NewGuid()}/1/content");
            var hiddenVersion = await app.Client.GetAsync(
                $"/api/v1/materials/{hidden.Key.Id}/{hidden.Key.Version}");
            var hiddenContent = await app.Client.GetAsync(
                $"/api/v1/materials/{hidden.Key.Id}/{hidden.Key.Version}/content");
            foreach (var response in new[] { missing, missingContent, hiddenVersion, hiddenContent })
            {
                Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
                Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
                var body = await response.Content.ReadAsStringAsync();
                using var problem = JsonDocument.Parse(body);
                Assert.Equal("not_found", problem.RootElement.GetProperty("code").GetString());
                Assert.Equal(404, problem.RootElement.GetProperty("status").GetInt32());
                Assert.DoesNotContain("секретное содержимое", body);
            }
            using var missingProblem = JsonDocument.Parse(await missing.Content.ReadAsStringAsync());
            using var hiddenProblem = JsonDocument.Parse(await hiddenVersion.Content.ReadAsStringAsync());
            Assert.Equal(missingProblem.RootElement.GetProperty("detail").GetString(),
                hiddenProblem.RootElement.GetProperty("detail").GetString());
        }
    }
}
