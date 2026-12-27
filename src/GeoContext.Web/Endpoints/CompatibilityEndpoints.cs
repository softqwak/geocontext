using System.Net;
using System.Text.Json;
using GeoContext;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;

internal static class CompatibilityEndpoints
{
    internal static void MapCompatibility(this WebApplication app, Deployment deployment, ViewerV2Signer signer,
        PublicAgentDirectory directory)
    {
        static long Now() => DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var did = signer.Did;

        app.MapGet("/api/v1/session", (HttpContext ctx, Store db) =>
        {
            if (db.Read(ctx.Request.Cookies[ViewerEndpoints.SessionCookie], Now()) is not Ticket ticket)
                return Results.Unauthorized();
            var owner = !deployment.Public || directory.IsOwnerDid(ticket.Subject);
            return Results.Ok(new
            {
                agent = new { id = ticket.Subject, name = directory.FindName(ticket.Subject) ?? ShortDid(ticket.Subject) },
                expiresAt = DateTimeOffset.FromUnixTimeSeconds(ticket.Expires).UtcDateTime.ToString("O"),
                capabilities = new
                {
                    viewNode = owner,
                    manageNode = owner,
                    manageRag = owner,
                    manageKeys = owner
                },
                demo = false
            });
        });
        app.MapDelete("/api/v1/session", (HttpContext ctx, Store db, Journal journal) =>
            ViewerEndpoints.Logout(ctx, db, journal));
        app.MapGet("/api/v1/session/avatar", async (HttpContext ctx, Store db, CancellationToken cancellationToken) =>
        {
            if (db.Read(ctx.Request.Cookies[ViewerEndpoints.SessionCookie], Now()) is not Ticket ticket)
                return Results.Unauthorized();
            if (!directory.AllowsSession(ticket.Subject))
                return Results.Json(new
                {
                    type = "urn:geocontext:problem:forbidden",
                    title = "forbidden",
                    status = 403,
                    code = "forbidden",
                    detail = "Доверие к агенту отозвано."
                }, statusCode: 403, contentType: "application/problem+json");
            var origin = directory.FindUrl(ticket.Subject);
            var avatar = origin is null
                ? null
                : await AvatarAsync(ctx, origin, cancellationToken);
            return Results.Ok(new { avatar });
        });
        app.MapGet("/api/v1/session/agents", () => Results.Ok(new
        {
            items = directory.LoginAgents().Select(a => new { name = a.Name, url = a.Url }).ToArray()
        }));
        app.MapGet("/api/v1/session/agents/avatars", async (HttpContext ctx, CancellationToken cancellationToken) =>
        {
            var agents = directory.LoginAgents();
            var cache = ctx.RequestServices.GetService<AgentAvatarCache>();
            var discovery = ctx.RequestServices.GetService<IAgentDiscovery>() ?? AgentDiscovery.Default;
            var avatars = cache is not null
                ? await cache.GetManyAsync(agents.Select(a => a.Url), cancellationToken)
                : await Task.WhenAll(agents.Select(async a =>
                    (await discovery.DiscoverAsync(a.Url, cancellationToken))?.Avatar));
            return Results.Ok(new
            {
                items = agents.Select((a, index) => new { url = a.Url, avatar = avatars[index] }).ToArray()
            });
        });
        var login = app.MapGet("/api/v1/session/login", async (HttpContext ctx, Store db, Journal journal, string? agent) =>
        {
            if (string.IsNullOrWhiteSpace(agent))
                return Results.Content(LoginPage.Html(directory.LoginAgents()), "text/html; charset=utf-8");
            return await ViewerEndpoints.StartLogin(ctx, agent, db, journal, deployment, signer, asPage: true, directory);
        });
        if (deployment.Public) login.RequireRateLimiting("login");

        // Совместимость с разделами библиотеки кабинета: материалы API v2
        // отдаются в форме контракта /api/v1.
        var materials = app.MapGroup("/api/v1/materials");
        materials.AddEndpointFilter(async (context, next) =>
        {
            var http = context.HttpContext;
            var db = http.RequestServices.GetRequiredService<Store>();
            var ticket = db.Read(http.Request.Cookies[ViewerEndpoints.SessionCookie], Now());
            if (ticket == null) return Results.Unauthorized();
            if (!directory.AllowsSession(ticket.Subject))
                return Problem(http, 403, "forbidden", "Доверие к агенту отозвано.");
            http.Items["user"] = ticket;
            try
            {
                return await next(context);
            }
            catch (FoundationException ex)
            {
                return Problem(http, ex.Status, ex.Code, ex.Message, ex.FieldErrors);
            }
        });

        materials.MapGet("/", (HttpContext http, FoundationService service, IFoundationStore store, string? cursor, int? limit) =>
        {
            var ticket = (Ticket)http.Items["user"]!;
            var page = service.Search(ticket.Subject, null, ObjectTypes.Material, "own", cursor, limit ?? 100);
            return Results.Ok(new
            {
                items = page.Items.Select(v => MaterialView(v, Number(store, v.Key))).ToArray(),
                nextCursor = page.NextCursor
            });
        });
        materials.MapPost("/search", (HttpContext http, FoundationService service, IFoundationStore store, JsonElement body) =>
        {
            var ticket = (Ticket)http.Items["user"]!;
            var query = body.TryGetProperty("query", out var q) && q.ValueKind == JsonValueKind.String ? q.GetString() : null;
            var cursor = body.TryGetProperty("cursor", out var c) && c.ValueKind == JsonValueKind.String ? c.GetString() : null;
            var page = service.Search(ticket.Subject, query, ObjectTypes.Material, "own", cursor, 100);
            return Results.Ok(new
            {
                items = page.Items.Select(view => new { material = MaterialView(view, Number(store, view.Key)), excerpt = Excerpt(view) }).ToArray(),
                nextCursor = page.NextCursor
            });
        });
        materials.MapGet("/{id:guid}/versions", (Guid id, HttpContext http, FoundationService service,
            IFoundationStore store, string? cursor, int? limit) =>
        {
            var ticket = (Ticket)http.Items["user"]!;
            var offset = DecodeCursor(cursor);
            var take = limit is null or <= 0 ? 100 : Math.Min(limit.Value, 100);
            var accessible = new List<object>();
            var history = store.FindById(id);
            for (var index = history.Length - 1; index >= 0; index--)
            {
                try { accessible.Add(MaterialView(service.GetTyped(ticket.Subject, ObjectTypes.Material, history[index].Key), index + 1)); }
                catch (FoundationException) { }
            }
            var page = accessible.Skip(offset).Take(take).ToArray();
            var next = offset + page.Length < accessible.Count ? EncodeCursor(offset + page.Length) : null;
            return Results.Ok(new { items = page, nextCursor = next });
        });
        materials.MapGet("/{id:guid}/{version}", (Guid id, VersionId version, HttpContext http, FoundationService service, IFoundationStore store) =>
        {
            var ticket = (Ticket)http.Items["user"]!;
            var key = Resolve(store, id, version);
            return Results.Ok(MaterialView(service.GetTyped(ticket.Subject, ObjectTypes.Material, key), Number(store, key)));
        });
        materials.MapGet("/{id:guid}/{version}/content", (Guid id, VersionId version, HttpContext http,
            FoundationService service, IFoundationStore store, IDocumentStorage files) =>
        {
            var ticket = (Ticket)http.Items["user"]!;
            var view = service.GetTyped(ticket.Subject, ObjectTypes.Material, Resolve(store, id, version));
            var type = ContentString(view, "mediaType", "text/plain");
            if (type == "application/pdf")
            {
                var bytes = service.ReadPdf(ticket.Subject, view.Key, files);
                http.Response.Headers.CacheControl = "private, no-store";
                return bytes == null ? Results.NotFound() : Results.File(bytes, type, enableRangeProcessing: true);
            }
            if (view.Content.TryGetProperty("geoJson", out var geo) && geo.ValueKind != JsonValueKind.Null &&
                geo.ValueKind != JsonValueKind.Undefined)
                return Results.Text(geo.GetRawText(), "application/geo+json");
            return Results.Text(ContentString(view, "text", ""), type);
        });
        var upload = materials.MapPost("/", async (HttpContext http, FoundationService service, RagSettings settings, IDocumentStorage files) =>
        {
            var ticket = (Ticket)http.Items["user"]!;
            var sizeFeature = http.Features.Get<IHttpMaxRequestBodySizeFeature>();
            if (sizeFeature is { IsReadOnly: false })
                sizeFeature.MaxRequestBodySize = 26L * 1024 * 1024;
            if (!http.Request.HasFormContentType) return Results.UnprocessableEntity();
            try
            {
                var form = await http.Request.ReadFormAsync(http.RequestAborted);
                var file = form.Files.GetFile("file") ?? form.Files.FirstOrDefault();
                if (file == null) return Results.UnprocessableEntity();
                if (file.Length > Math.Min(settings.MaxUploadBytes, 25 * 1024 * 1024))
                    return Results.StatusCode(413);
                var name = Path.GetFileName(file.FileName);
                if (name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) || file.ContentType == "application/pdf")
                {
                    using var buffer = new MemoryStream();
                    await file.CopyToAsync(buffer, http.RequestAborted);
                    var pdf = service.CreatePdf(ticket.Subject, name, buffer.ToArray(), null, files);
                    return Results.Json(MaterialView(pdf, 1), statusCode: 201);
                }
                var geo = name.EndsWith(".geojson", StringComparison.OrdinalIgnoreCase);
                JsonElement? geoJson = null;
                string? text = null;
                if (geo)
                {
                    await using var stream = file.OpenReadStream();
                    using var document = await JsonDocument.ParseAsync(stream, cancellationToken: http.RequestAborted);
                    if (document.RootElement.ValueKind != JsonValueKind.Object) return Results.UnprocessableEntity();
                    geoJson = document.RootElement.Clone();
                }
                else
                {
                    using var reader = new StreamReader(file.OpenReadStream());
                    text = await reader.ReadToEndAsync(http.RequestAborted);
                }
                var media = string.IsNullOrWhiteSpace(file.ContentType)
                    ? (geo ? "application/geo+json" : "text/plain") : file.ContentType;
                var view = service.CreateMaterial(ticket.Subject, new MaterialInput(
                    geo ? "geojson" : "document", name, media, text, geoJson));
                return Results.Json(MaterialView(view, 1), statusCode: 201);
            }
            catch (JsonException)
            {
                return Results.UnprocessableEntity();
            }
            catch (BadHttpRequestException)
            {
                return Results.StatusCode(413);
            }
            catch (InvalidDataException)
            {
                return Results.UnprocessableEntity();
            }
            catch (FoundationException ex)
            {
                return Results.Json(new { code = ex.Code, status = ex.Status, detail = ex.Message },
                    statusCode: ex.Status, contentType: "application/problem+json");
            }
        }).DisableAntiforgery();
        if (deployment.Public) upload.RequireRateLimiting("upload");
    }

    private static async Task<string?> AvatarAsync(HttpContext ctx, string origin, CancellationToken cancellationToken)
    {
        var cache = ctx.RequestServices.GetService<AgentAvatarCache>();
        if (cache is not null) return await cache.GetAsync(origin, cancellationToken);
        var discovery = ctx.RequestServices.GetService<IAgentDiscovery>() ?? AgentDiscovery.Default;
        return (await discovery.DiscoverAsync(origin, cancellationToken))?.Avatar;
    }

    private static string ShortDid(string did) => did.Length <= 24 ? did : did[..16] + "…" + did[^4..];

    private static string EncodeCursor(int offset)
    {
        if (offset <= 0) return "";
        var raw = JsonSerializer.SerializeToUtf8Bytes(new { o = offset });
        return Convert.ToBase64String(raw).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    private static int DecodeCursor(string? cursor)
    {
        if (string.IsNullOrWhiteSpace(cursor)) return 0;
        try
        {
            var raw = cursor.Replace('-', '+').Replace('_', '/');
            var bytes = Convert.FromBase64String(raw.PadRight((raw.Length + 3) / 4 * 4, '='));
            using var doc = JsonDocument.Parse(bytes);
            var offset = doc.RootElement.GetProperty("o").GetInt32();
            if (offset < 0) throw new FormatException();
            return offset;
        }
        catch (Exception)
        {
            throw FoundationException.BadRequest("Некорректный курсор.");
        }
    }

    private static IResult Problem(HttpContext http, int status, string code, string detail,
        IReadOnlyDictionary<string, string>? fieldErrors = null) =>
        Results.Json(new
        {
            type = "urn:geocontext:problem:" + code,
            title = code,
            status,
            code,
            detail,
            correlationId = http.TraceIdentifier,
            fieldErrors = fieldErrors?.ToDictionary(x => x.Key, x => new[] { x.Value })
        }, statusCode: status, contentType: "application/problem+json");

    private static string ContentString(ObjectView view, string name, string fallback) =>
        view.Content.ValueKind == JsonValueKind.Object && view.Content.TryGetProperty(name, out var value) &&
        value.ValueKind == JsonValueKind.String ? value.GetString() ?? fallback : fallback;

    // В v1 номер обозначает позицию в неизменяемой локальной истории материала.
    private static int Number(IFoundationStore store, Address key) =>
        Array.FindIndex(store.FindById(key.Id), v => v.Key == key) + 1;

    private static Address Resolve(IFoundationStore store, Guid id, VersionId version)
    {
        if (version.IsUuid) return new Address(id, version);
        var history = store.FindById(id);
        if (!version.IsValid || version.LegacyNumber > history.Length) throw FoundationException.NotFound();
        return history[version.LegacyNumber - 1].Key;
    }

    private static object MaterialView(ObjectView view, int number)
    {
        var kind = ContentString(view, "kind", "document");
        return new
        {
            key = new { id = view.Key.Id, version = number },
            name = ContentString(view, "title", view.Key.Id.ToString()),
            createdAt = view.CreatedAt,
            kind,
            mediaType = ContentString(view, "mediaType",
                kind == "geojson" ? "application/geo+json" : "text/plain"),
            indexStatus = kind == "geojson" ? "excluded" : "indexed"
        };
    }

    private static string Excerpt(ObjectView view)
    {
        var text = ContentString(view, "text", "");
        if (string.IsNullOrWhiteSpace(text))
        {
            var title = ContentString(view, "title", "");
            return title.Length <= 160 ? title : title[..160] + "…";
        }
        var compact = text.Trim().Replace("\r", " ").Replace("\n", " ");
        return compact.Length <= 160 ? compact : compact[..160] + "…";
    }
}
