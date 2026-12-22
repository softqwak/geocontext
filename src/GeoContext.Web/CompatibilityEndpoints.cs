using System.Net;
using System.Text.Json;
using GeoContext;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;

internal static class CompatibilityEndpoints
{
    private const string SessionCookie = "__Host-geo";
    private const string AttemptCookie = "__Host-attempt";

    internal static void MapCompatibility(this WebApplication app, string did)
    {
        var deployment = app.Services.GetRequiredService<Deployment>();
        if (deployment.Public) return;

        static long Now() => DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        static CookieOptions Cookie(int seconds) => new()
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Lax,
            Path = "/",
            MaxAge = TimeSpan.FromSeconds(seconds)
        };

        app.MapGet("/api/v1/session", (HttpContext ctx, Store db) =>
        {
            if (db.Read(ctx.Request.Cookies[SessionCookie], Now()) is not Ticket ticket)
                return Results.Unauthorized();
            return Results.Ok(new
            {
                agent = new { id = ticket.Subject, name = ShortDid(ticket.Subject) },
                expiresAt = DateTimeOffset.FromUnixTimeSeconds(ticket.Expires).UtcDateTime.ToString("O"),
                capabilities = new
                {
                    viewNode = false,
                    manageNode = false,
                    manageRag = false,
                    manageKeys = false
                },
                demo = false
            });
        });
        app.MapDelete("/api/v1/session", (HttpContext ctx, Store db, Journal journal) =>
        {
            var ticket = db.Read(ctx.Request.Cookies[SessionCookie], Now());
            if (ticket != null && db.Tickets.Where(t => t.Id == ticket.Id).ExecuteDelete() == 1)
                journal.Write(ctx, AuditEvent.SignedOut, ticket.Subject);
            else journal.Write(ctx, AuditEvent.NoSession);
            ctx.Response.Cookies.Delete(SessionCookie, Cookie(0));
            ctx.Response.Cookies.Delete(AttemptCookie, Cookie(0));
            return Results.NoContent();
        });
        app.MapGet("/api/v1/session/agents", () => Results.Ok(new
        {
            items = deployment.Agents.Select(a => new { name = a.Name, url = a.Url }).ToArray()
        }));
        app.MapGet("/api/v1/session/login", (HttpContext ctx, Store db, Journal journal, string? agent) =>
        {
            if (string.IsNullOrWhiteSpace(agent))
                return Results.Content(LoginPage(deployment.Agents), "text/html; charset=utf-8");
            if (!Viewer.TryAgentOrigin(agent, out var origin))
                return Results.Content(LoginPage(deployment.Agents,
                    "Укажите HTTPS-адрес агента без пути и параметров.", agent),
                    "text/html; charset=utf-8", statusCode: 400);
            var state = Store.Token();
            var browser = Store.Token();
            if (!db.Begin(state, browser, Now())) return Results.StatusCode(429);
            ctx.Response.Cookies.Append(AttemptCookie, browser, Cookie(300));
            var callback = deployment.Origin + "/auth/callback?state=" + state;
            var url = QueryHelpers.AddQueryString(origin + "/api/viewer/open",
                new Dictionary<string, string?>
                {
                    ["aud"] = did,
                    ["url"] = callback,
                    ["path"] = Viewer.Path,
                    ["ttlSeconds"] = "60"
                });
            return Results.Redirect(url);
        });

        // Совместимость со старыми разделами библиотеки кабинета: материалы API v2
        // отдаются в форме контракта /api/v1.
        var materials = app.MapGroup("/api/v1/materials");
        materials.AddEndpointFilter(async (context, next) =>
        {
            var http = context.HttpContext;
            var db = http.RequestServices.GetRequiredService<Store>();
            var ticket = db.Read(http.Request.Cookies[SessionCookie], Now());
            if (ticket == null) return Results.Unauthorized();
            http.Items["user"] = ticket;
            return await next(context);
        });

        materials.MapGet("/", (HttpContext http, FoundationService service, string? cursor, int? limit) =>
        {
            var ticket = (Ticket)http.Items["user"]!;
            var page = service.Search(ticket.Subject, null, ObjectTypes.Material, "own", cursor, limit ?? 100);
            return Results.Ok(new
            {
                items = page.Items.Select(MaterialView).ToArray(),
                nextCursor = page.NextCursor
            });
        });
        materials.MapPost("/search", (HttpContext http, FoundationService service, JsonElement body) =>
        {
            var ticket = (Ticket)http.Items["user"]!;
            var query = body.TryGetProperty("query", out var q) && q.ValueKind == JsonValueKind.String ? q.GetString() : null;
            var cursor = body.TryGetProperty("cursor", out var c) && c.ValueKind == JsonValueKind.String ? c.GetString() : null;
            var page = service.Search(ticket.Subject, query, ObjectTypes.Material, "own", cursor, 100);
            return Results.Ok(new
            {
                items = page.Items.Select(view => new { material = MaterialView(view), excerpt = Excerpt(view) }).ToArray(),
                nextCursor = page.NextCursor
            });
        });
        materials.MapGet("/{id:guid}/versions", (Guid id, HttpContext http, FoundationService service,
            IFoundationStore store) =>
        {
            var ticket = (Ticket)http.Items["user"]!;
            var items = store.FindById(id)
                .Where(v => v.Type == ObjectTypes.Material)
                .OrderByDescending(v => v.Key.Version)
                .Select(v =>
                {
                    try { return MaterialView(service.GetTyped(ticket.Subject, ObjectTypes.Material, v.Key)); }
                    catch (FoundationException) { return null; }
                })
                .Where(item => item != null)
                .Take(100)
                .ToArray();
            return Results.Ok(new { items, nextCursor = (string?)null });
        });
        materials.MapGet("/{id:guid}/{version:int}", (Guid id, int version, HttpContext http, FoundationService service) =>
        {
            var ticket = (Ticket)http.Items["user"]!;
            return Results.Ok(MaterialView(service.GetTyped(ticket.Subject, ObjectTypes.Material, new Address(id, version))));
        });
        materials.MapGet("/{id:guid}/{version:int}/content", (Guid id, int version, HttpContext http,
            FoundationService service) =>
        {
            var ticket = (Ticket)http.Items["user"]!;
            var view = service.GetTyped(ticket.Subject, ObjectTypes.Material, new Address(id, version));
            var type = ContentString(view, "mediaType", "text/plain");
            if (view.Content.TryGetProperty("geoJson", out var geo) && geo.ValueKind != JsonValueKind.Null &&
                geo.ValueKind != JsonValueKind.Undefined)
                return Results.Text(geo.GetRawText(), "application/geo+json");
            return Results.Text(ContentString(view, "text", ""), type);
        });
        materials.MapPost("/", async (HttpContext http, FoundationService service) =>
        {
            var ticket = (Ticket)http.Items["user"]!;
            if (!http.Request.HasFormContentType) return Results.UnprocessableEntity();
            try
            {
                var form = await http.Request.ReadFormAsync(http.RequestAborted);
                var file = form.Files.GetFile("file") ?? form.Files.FirstOrDefault();
                if (file == null) return Results.UnprocessableEntity();
                if (file.Length > 25 * 1024 * 1024) return Results.StatusCode(413);
                var name = Path.GetFileName(file.FileName);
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
                return Results.Json(MaterialView(view), statusCode: 201);
            }
            catch (JsonException)
            {
                return Results.UnprocessableEntity();
            }
            catch (FoundationException ex)
            {
                return Results.Json(new { code = ex.Code, status = ex.Status, detail = ex.Message },
                    statusCode: ex.Status, contentType: "application/problem+json");
            }
        }).DisableAntiforgery();
    }

    private static string LoginPage(IReadOnlyList<LocalAgent> agents, string? error = null, string? entered = null)
    {
        var items = string.Join("", agents.Select(a =>
            $"<li><a class=\"agent\" href=\"/api/v1/session/login?agent={Uri.EscapeDataString(a.Url)}\">" +
            $"<span class=\"agent-text\"><span class=\"agent-name\">{WebUtility.HtmlEncode(a.Name)}</span>" +
            $"<span class=\"agent-url\">{WebUtility.HtmlEncode(a.Url)}</span></span>" +
            "<span class=\"agent-action\">Войти</span></a></li>"));
        var configured = agents.Count == 0 ? "" : $"<h2>Настроенные агенты</h2><ul>{items}</ul>";
        var alert = string.IsNullOrWhiteSpace(error) ? "" :
            $"<p class=\"error\" role=\"alert\">{WebUtility.HtmlEncode(error)}</p>";
        var value = entered is null ? "" : $" value=\"{WebUtility.HtmlEncode(entered)}\"";
        return $$"""
            <!doctype html>
            <html lang="ru">
            <head>
            <meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <title>Вход в Геоконтекст</title>
            <style>
            :root { color-scheme: light dark; font-family: "Segoe UI", system-ui, -apple-system, sans-serif; }
            * { box-sizing: border-box; }
            body { margin: 0; min-height: 100vh; display: grid; place-items: center; padding: 24px; background: #f3f5f5; color: #23332f; font-size: 14px; line-height: 1.45; }
            main { width: min(100%, 480px); padding: 28px; background: #fff; border: 1px solid #d7dede; border-radius: 10px; box-shadow: 0 6px 18px rgb(24 44 38 / 9%); }
            .brand { margin: 0 0 18px; color: #08694f; font-size: 13px; font-weight: 700; letter-spacing: .06em; text-transform: uppercase; }
            h1 { margin: 0 0 8px; font-size: 22px; line-height: 1.2; }
            h2 { margin: 20px 0 10px; font-size: 15px; }
            p { margin: 0 0 18px; color: #596964; }
            .error { padding: 10px 12px; border: 1px solid #c85d5d; border-radius: 8px; color: #8b2424; background: #fff1f1; }
            ul { list-style: none; margin: 0; padding: 0; display: grid; gap: 10px; }
            .agent { display: flex; align-items: center; justify-content: space-between; gap: 14px; padding: 13px 15px; border: 1px solid #d7dede; border-radius: 8px; background: #f6f8f8; color: inherit; text-decoration: none; transition: border-color .15s ease, background .15s ease; }
            .agent:hover, .agent:focus-visible { border-color: #08694f; background: #e7efec; outline: none; }
            .agent-text { display: grid; gap: 2px; min-width: 0; }
            .agent-name { font-size: 15px; font-weight: 600; }
            .agent-url { overflow-wrap: anywhere; color: #596964; font-size: 12px; }
            .agent-action { flex: none; padding: 6px 12px; border-radius: 6px; background: #08694f; color: #fff; font-weight: 600; }
            form { display: grid; gap: 10px; }
            label { font-weight: 600; }
            input { width: 100%; padding: 10px 12px; border: 1px solid #c6d2ce; border-radius: 8px; background: #fff; color: inherit; font: inherit; }
            button { padding: 10px 14px; border: 0; border-radius: 8px; background: #08694f; color: #fff; font: inherit; font-weight: 600; cursor: pointer; }
            .note { margin: 16px 0 0; font-size: 12px; }
            @media (prefers-color-scheme: dark) {
              body { background: #111816; color: #e2ece8; }
              main { background: #18211e; border-color: #2e3c37; box-shadow: 0 8px 24px rgb(0 0 0 / 35%); }
              .brand { color: #6cc5a6; }
              p, .agent-url { color: #98aaa4; }
              .agent { background: #151d1a; border-color: #2e3c37; }
              .agent:hover, .agent:focus-visible { background: #24342f; border-color: #6cc5a6; }
              .error { border-color: #b96b6b; color: #ffd6d6; background: #3a1f1f; }
              input { background: #111816; border-color: #2e3c37; color: #e2ece8; }
              button { background: #6cc5a6; color: #10241d; }
            }
            </style>
            </head>
            <body>
            <main>
            <div class="brand">Геоконтекст</div>
            <h1>Вход в кабинет</h1>
            {{alert}}
            {{configured}}
            <h2>Другой агент</h2>
            <p>Укажите ссылку на реального агента Cybercore, например https://имя.hub.cybercore-hub.ru/.</p>
            <form method="get" action="/api/v1/session/login">
            <label for="agent">Адрес агента</label>
            <input id="agent" name="agent" type="url" required autocomplete="url" placeholder="https://имя.hub.cybercore-hub.ru/"{{value}}>
            <button type="submit">Войти через агента</button>
            </form>
            <p class="note">Сессия выдаётся только после проверки подписи утверждения агента.</p>
            </main>
            </body>
            </html>
            """;
    }

    private static string ShortDid(string did) => did.Length <= 24 ? did : did[..16] + "…" + did[^4..];

    private static string ContentString(ObjectView view, string name, string fallback) =>
        view.Content.ValueKind == JsonValueKind.Object && view.Content.TryGetProperty(name, out var value) &&
        value.ValueKind == JsonValueKind.String ? value.GetString() ?? fallback : fallback;

    private static object MaterialView(ObjectView view)
    {
        var kind = ContentString(view, "kind", "document");
        return new
        {
            key = new { id = view.Key.Id, version = view.Key.Version },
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
