using System.Text;
using System.Text.Json;
using GeoContext;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;

internal static class ViewerEndpoints
{
    internal const string SessionCookie = "__Host-geo";
    internal const string AttemptCookie = "__Host-attempt";

    private static long Now() => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    internal static CookieOptions Cookie(int seconds) => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Lax,
        Path = "/",
        MaxAge = TimeSpan.FromSeconds(seconds)
    };

    internal static void UseViewer(this WebApplication app, Deployment deployment)
    {
        app.Use(async (ctx, next) =>
        {
            ctx.Response.Headers.CacheControl = "no-store";
            ctx.Response.Headers["Referrer-Policy"] = "no-referrer";
            ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
            ctx.Response.Headers["X-Frame-Options"] = "DENY";
            ctx.Response.Headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=()";
            var currentHost = ctx.Request.Host.Host;
            var landingHostForPolicy = deployment.Public
                ? (deployment.ViewerV2 ? HostOf(deployment.LandingOrigin) : HostOf(deployment.Origin))
                : null;
            var showcaseHost = deployment.Public &&
                string.Equals(currentHost, landingHostForPolicy, StringComparison.OrdinalIgnoreCase);
            ctx.Response.Headers.ContentSecurityPolicy = showcaseHost
                ? "default-src 'none'; style-src 'unsafe-inline'; img-src data:; frame-ancestors 'none'; base-uri 'none'; form-action 'self'"
                : "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'; object-src 'none'";

            var path = ctx.Request.Path.Value ?? "/";
            var method = ctx.Request.Method;
            var modifying = HttpMethods.IsPost(method) || HttpMethods.IsDelete(method) ||
                            HttpMethods.IsPut(method) || HttpMethods.IsPatch(method);

            if (deployment.Public)
            {
                var host = ctx.Request.Host.Host;
                var landing = HostOf(deployment.LandingOrigin);
                var cabinet = HostOf(deployment.Origin);
                if (HttpMethods.IsGet(method) && path == "/health" &&
                    string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase))
                {
                    // Внутренняя проверка контейнера Docker; наружу localhost не публикуется.
                }
                else if (deployment.ViewerV2)
                {
                    if (string.Equals(host, landing, StringComparison.OrdinalIgnoreCase))
                    {
                        if (!(HttpMethods.IsGet(method) || HttpMethods.IsHead(method)) || path != "/")
                        {
                            ctx.Response.StatusCode = 404;
                            return;
                        }
                    }
                    else if (string.Equals(host, cabinet, StringComparison.OrdinalIgnoreCase))
                    {
                        if (modifying && !IsSameOrigin(ctx, deployment))
                        {
                            ctx.RequestServices.GetRequiredService<Journal>().Write(ctx, AuditEvent.WrongOrigin);
                            ctx.Response.StatusCode = 403;
                            return;
                        }
                        if (!IsPubliclyAllowed(method, path, deployment))
                        {
                            if (path.StartsWith("/api/", StringComparison.Ordinal) || path == "/api")
                            {
                                var db = ctx.RequestServices.GetRequiredService<Store>();
                                if (db.Read(ctx.Request.Cookies[SessionCookie], Now()) is null)
                                {
                                    ctx.RequestServices.GetRequiredService<Journal>().Write(ctx, AuditEvent.NoSession);
                                    ctx.Response.StatusCode = 401;
                                    return;
                                }
                            }
                            else
                            {
                                ctx.Response.StatusCode = 404;
                                return;
                            }
                        }
                    }
                    else
                    {
                        ctx.Response.StatusCode = 404;
                        return;
                    }
                }
                else
                {
                    if (!string.Equals(host, HostOf(deployment.Origin), StringComparison.OrdinalIgnoreCase) ||
                        !(HttpMethods.IsGet(method) || HttpMethods.IsHead(method)) || path != "/")
                    {
                        ctx.Response.StatusCode = 404;
                        return;
                    }
                }
            }

            if (modifying && !IsSameOrigin(ctx, deployment))
            {
                ctx.RequestServices.GetRequiredService<Journal>().Write(ctx, AuditEvent.WrongOrigin);
                ctx.Response.StatusCode = 403;
                return;
            }
            await next();
        });
    }

    // Safari (особенно iOS) при Referrer-Policy: no-referrer и fetch mode: same-origin
    // присылает Origin: null у same-origin POST (например, обмен утверждения /2).
    // Явный чужой Origin отклоняем; отсутствие Origin или "null" проверяем по
    // Fetch Metadata/Referer, а для не-браузерных клиентов без этих заголовков
    // полагаемся на SameSite=Lax cookie попытки входа и подписанный state.
    private static bool IsSameOrigin(HttpContext ctx, Deployment deployment)
    {
        var origin = ctx.Request.Headers.Origin.ToString();
        var opaque = string.Equals(origin, "null", StringComparison.OrdinalIgnoreCase);
        if (origin.Length > 0 && !opaque)
            return string.Equals(origin, deployment.Origin, StringComparison.OrdinalIgnoreCase);
        var fetchSite = ctx.Request.Headers["Sec-Fetch-Site"].ToString();
        if (fetchSite.Length > 0)
            return string.Equals(fetchSite, "same-origin", StringComparison.OrdinalIgnoreCase);
        var referer = ctx.Request.Headers.Referer.ToString();
        if (referer.Length > 0)
            return Uri.TryCreate(referer, UriKind.Absolute, out var uri) &&
                   string.Equals(uri.GetLeftPart(UriPartial.Authority), deployment.Origin,
                       StringComparison.OrdinalIgnoreCase);
        return true;
    }

    private static bool IsPubliclyAllowed(string method, string path, Deployment deployment) =>
        HttpMethods.IsGet(method) && path == "/health"
        || HttpMethods.IsGet(method) && path == "/api/v1/session/login" && deployment.ViewerV2
        || HttpMethods.IsGet(method) && path == "/api/v1/session/agents" && deployment.ViewerV2
        || HttpMethods.IsGet(method) && path == "/api/v1/session/agents/avatars" && deployment.ViewerV2
        || HttpMethods.IsPost(method) && path == "/auth/start" && deployment.ViewerV2
        || HttpMethods.IsPost(method) && path == ViewerV2.ExchangePath && deployment.ViewerV2
        || HttpMethods.IsPost(method) && path == "/api/auth/logout"
        || HttpMethods.IsDelete(method) && path == "/api/v1/session"
        || IsEmbeddedUiRequest(method, path);

    private static bool IsEmbeddedUiRequest(string method, string path)
    {
        if (HttpMethods.IsGet(method) || HttpMethods.IsHead(method))
            return path is "/" or "/auth/login" or "/auth/callback" or "/ui.css" or "/ui.js"
                       or "/search" or "/documents" or "/workspace" or "/history" or "/settings"
                   || path.StartsWith("/research/", StringComparison.Ordinal)
                   || path.StartsWith("/runs/", StringComparison.Ordinal)
                   || path.StartsWith("/reports/", StringComparison.Ordinal)
                   || path.StartsWith("/documents/", StringComparison.Ordinal)
                   || path.StartsWith("/materials/", StringComparison.Ordinal)
                   || path.StartsWith("/results/", StringComparison.Ordinal);
        return HttpMethods.IsPost(method) &&
            path is "/ask" or "/documents" or "/auth/logout";
    }

    private static string HostOf(string origin) => new Uri(origin).Host;

    internal static void MapViewer(this WebApplication app, Deployment deployment, ViewerV2Signer signer,
        PublicAgentDirectory directory, bool embeddedUi = false)
    {
        var did = signer.Did;
        app.MapGet("/health", (Store db, AuditStore audit) =>
            db.Database.CanConnect() && audit.Database.CanConnect() ? Results.Ok() : Results.StatusCode(503));

        if (deployment.Public)
        {
            if (!embeddedUi)
            {
                if (!deployment.ViewerV2)
                {
                    app.MapMethods("/", ["GET", "HEAD"], () => Results.Content(PublicPage.Html(did), "text/html; charset=utf-8"))
                        .RequireHost(HostOf(deployment.Origin));
                    return;
                }
                app.MapMethods("/", ["GET", "HEAD"], () =>
                        Results.Content(PublicPage.Html(did), "text/html; charset=utf-8"))
                    .RequireHost(HostOf(deployment.LandingOrigin));
            }
            else if (!deployment.ViewerV2) return;
        }

        var start = app.MapPost("/auth/start", async (Start input, HttpContext ctx, Store db, Journal journal) =>
            await StartLogin(ctx, input.Agent, db, journal, deployment, signer, asPage: false, directory));
        var exchange = app.MapPost(ViewerV2.ExchangePath, (HttpContext ctx, Store db, Journal journal) =>
            deployment.ViewerV2
                ? ExchangeV2(ctx, db, journal, deployment, directory, did)
                : ExchangeLegacy(ctx, db, journal, did));
        if (deployment.Public)
        {
            start.RequireRateLimiting("login");
            exchange.RequireRateLimiting("login");
        }

        app.MapGet("/api/auth/me", (HttpContext ctx, Store db, Journal journal) =>
        {
            if (db.Read(ctx.Request.Cookies[SessionCookie], Now()) is Ticket t)
                return Results.Ok(new { t.Subject, name = directory.FindName(t.Subject), t.Expires, serviceDid = did });
            journal.Write(ctx, AuditEvent.NoSession);
            return Results.Unauthorized();
        });
        app.MapGet("/api/auth/history", (HttpContext ctx, Store db, AuditStore audit, Journal journal) =>
        {
            if (db.Read(ctx.Request.Cookies[SessionCookie], Now()) is Ticket owner)
                return Results.Ok(audit.History(owner));
            journal.Write(ctx, AuditEvent.NoSession);
            return Results.Unauthorized();
        });
        app.MapPost("/api/auth/logout", Logout);
    }

    internal static IResult Logout(HttpContext ctx, Store db, Journal journal)
    {
        var ticket = db.Read(ctx.Request.Cookies[SessionCookie], Now());
        if (ticket != null && db.Tickets.Where(t => t.Id == ticket.Id).ExecuteDelete() == 1)
            journal.Write(ctx, AuditEvent.SignedOut, ticket.Subject);
        else journal.Write(ctx, AuditEvent.NoSession);
        ctx.Response.Cookies.Delete(SessionCookie, Cookie(0));
        ctx.Response.Cookies.Delete(AttemptCookie, Cookie(0));
        return Results.NoContent();
    }

    internal static async Task<IResult> StartLogin(HttpContext ctx, string? agent, Store db, Journal journal,
        Deployment deployment, ViewerV2Signer signer, bool asPage, PublicAgentDirectory? directory = null)
    {
        var agents = directory?.LoginAgents() ?? deployment.Agents;
        if (!Viewer.TryAgentOrigin(agent, out var origin))
        {
            journal.Write(ctx, AuditEvent.InvalidAgent);
            return asPage
                ? Results.Content(LoginPage.Html(agents,
                    "Укажите HTTPS-адрес агента без пути и параметров.", agent), "text/html; charset=utf-8", statusCode: 400)
                : Problem(ctx, 422, "invalid_agent", "Укажите HTTPS-адрес агента без пути и параметров.");
        }
        if (deployment.ViewerV2)
        {
            AgentHint? configured = null;
            if (directory is null)
            {
                configured = deployment.Agents.SingleOrDefault(a =>
                    string.Equals(a.Url, origin, StringComparison.OrdinalIgnoreCase));
            }
            else if (directory.TryResolve(origin, out var resolved))
            {
                configured = resolved;
            }
            if (configured is null && directory is not null && directory.AutoTrust)
            {
                var discovery = ctx.RequestServices.GetService<IAgentDiscovery>() ?? AgentDiscovery.Default;
                var discovered = await discovery.DiscoverAsync(origin, ctx.RequestAborted);
                if (discovered is not null)
                {
                    var name = AgentDiscovery.DefaultAgentName(origin, discovered.Name);
                    var (added, _) = directory.AddAgent(name, origin, discovered.Did, discovered.LegacyV1);
                    if (added is not null)
                    {
                        journal.Write(ctx, AuditEvent.AgentTrusted);
                        configured = new AgentHint(added.Name, added.Url, added.Did, added.LegacyV1);
                    }
                    else if (directory.TryResolve(origin, out var existing))
                    {
                        configured = existing;
                    }
                }
            }
            if (configured is null)
            {
                var isNew = directory?.RecordRequest(origin) ?? false;
                journal.Write(ctx, isNew ? AuditEvent.AgentRequested : AuditEvent.InvalidAgent);
                const string message = "Этот агент не подключён к узлу. Заявка на подключение отправлена владельцу узла — подтвердите агента в личном кабинете.";
                return asPage
                    ? Results.Content(LoginPage.Html(agents, message, agent),
                        "text/html; charset=utf-8", statusCode: 400)
                    : Problem(ctx, 422, "unknown_agent", message);
            }
            var now = Now();
            var callback = deployment.Origin + "/auth/callback";
            if (configured.LegacyV1)
            {
                var legacyV1State = Store.Token();
                var legacyV1Browser = Store.Token();
                if (!db.BeginLegacyV2(legacyV1State, legacyV1Browser, configured.Url, configured.Did,
                        signer.Did, callback, Viewer.Path, now))
                {
                    journal.Write(ctx, AuditEvent.RateLimited);
                    return Problem(ctx, 429, "too_many_attempts", "Слишком много попыток входа. Повторите позже.");
                }
                ctx.Response.Cookies.Append(AttemptCookie, legacyV1Browser, Cookie(300));
                var legacyV1Callback = callback + "?state=" + legacyV1State;
                var legacyV1Url = QueryHelpers.AddQueryString(origin + "/api/viewer/open",
                    new Dictionary<string, string?>
                    {
                        ["aud"] = signer.Did,
                        ["url"] = legacyV1Callback,
                        ["path"] = Viewer.Path,
                        ["ttlSeconds"] = "60"
                    });
                journal.Write(ctx, AuditEvent.LoginStarted);
                return asPage ? Results.Redirect(legacyV1Url) : Results.Ok(new { url = legacyV1Url });
            }
            var state = ViewerV2.NewState();
            var challenge = ViewerV2.NewState();
            var browser = Store.Token();
            var nonce = Guid.NewGuid().ToString("N");
            var expires = now + ViewerV2.MaxRequestTtlSeconds;
            var exchangePath = ViewerV2.ExchangePath;
            var (url, requestHash) = signer.CreateLaunch(origin, configured.Did, callback, state, challenge,
                exchangePath, now, nonce, expires);
            var attempt = new LoginAttemptV2(Store.Digest(state), Store.Digest(browser), configured.Url,
                configured.Did, signer.Did, callback, exchangePath, Store.Digest(challenge), requestHash,
                expires, now + ViewerV2.MaxRequestTtlSeconds);
            if (!db.BeginV2(attempt, now))
            {
                journal.Write(ctx, AuditEvent.RateLimited);
                return Problem(ctx, 429, "too_many_attempts", "Слишком много попыток входа. Повторите позже.");
            }
            ctx.Response.Cookies.Append(AttemptCookie, browser, Cookie(ViewerV2.MaxRequestTtlSeconds));
            journal.Write(ctx, AuditEvent.LoginStarted);
            return asPage ? Results.Redirect(url) : Results.Ok(new { url });
        }

        var legacyState = Store.Token();
        var legacyBrowser = Store.Token();
        if (!db.Begin(legacyState, legacyBrowser, Now()))
        {
            journal.Write(ctx, AuditEvent.RateLimited);
            return Problem(ctx, 429, "too_many_attempts", "Слишком много попыток входа. Повторите позже.");
        }
        ctx.Response.Cookies.Append(AttemptCookie, legacyBrowser, Cookie(300));
        var legacyCallback = deployment.Origin + "/auth/callback?state=" + legacyState;
        var legacyUrl = QueryHelpers.AddQueryString(origin + "/api/viewer/open",
            new Dictionary<string, string?>
            {
                ["aud"] = signer.Did,
                ["url"] = legacyCallback,
                ["path"] = Viewer.Path,
                ["ttlSeconds"] = "60"
            });
        journal.Write(ctx, AuditEvent.LoginStarted);
        return asPage ? Results.Redirect(legacyUrl) : Results.Ok(new { url = legacyUrl });
    }

    internal static async Task<IResult> ExchangeLegacy(HttpContext ctx, Store db, Journal journal, string did)
    {
        var input = await ReadJsonBody<Exchange>(ctx);
        if (input?.Assertion is null)
            return Results.BadRequest();
        var now = Now();
        if (Viewer.Verify(input.Assertion, did, now) is not Verified proof)
        {
            journal.Write(ctx, AuditEvent.InvalidAssertion);
            return Results.Unauthorized();
        }
        var token = input.State?.Length == 64 && ctx.Request.Cookies[AttemptCookie] is string browser
            ? db.Exchange(input.State, browser, proof, now) : null;
        if (token == null)
        {
            var replay = db.Nonces.AsNoTracking().Any(x => x.Id == proof.Subject + ":" + proof.Nonce);
            journal.Write(ctx, replay ? AuditEvent.Replay : AuditEvent.InvalidState, proof.Subject);
            return Results.Unauthorized();
        }
        journal.Write(ctx, AuditEvent.SignedIn, proof.Subject);
        ctx.Response.Cookies.Delete(AttemptCookie, Cookie(0));
        ctx.Response.Cookies.Append(SessionCookie, token, Cookie(1800));
        return Results.NoContent();
    }

    private static async Task<IResult> ExchangeV2(HttpContext ctx, Store db, Journal journal, Deployment deployment,
        PublicAgentDirectory directory, string serviceDid)
    {
        using var body = await ReadBody(ctx);
        if (body is null || body.RootElement.ValueKind != JsonValueKind.Object)
            return Results.BadRequest();
        var root = body.RootElement;
        if (!root.TryGetProperty("state", out var stateElement) || stateElement.ValueKind != JsonValueKind.String ||
            !root.TryGetProperty("assertion", out var assertionElement) || assertionElement.ValueKind != JsonValueKind.Object)
            return Results.BadRequest();
        var state = stateElement.GetString();
        var assertionBytes = Encoding.UTF8.GetBytes(assertionElement.GetRawText());
        if (assertionBytes.Length > ViewerV2.MaxEnvelopeBytes)
        {
            journal.Write(ctx, AuditEvent.InvalidAssertion);
            return Results.Unauthorized();
        }
        var now = Now();
        if (IsLegacyAssertion(assertionElement, out var legacyAssertion))
        {
            var callback = deployment.Origin + "/auth/callback";
            if (Viewer.Verify(legacyAssertion!, serviceDid, now) is not Verified legacyProof ||
                !directory.AllowsSession(legacyProof.Subject) || !directory.IsLegacyV1(legacyProof.Subject))
            {
                journal.Write(ctx, AuditEvent.InvalidAssertion);
                return Results.Unauthorized();
            }
            var legacyBrowser = ctx.Request.Cookies[AttemptCookie];
            var legacyToken = db.ExchangeLegacyV2(state, legacyBrowser, legacyProof, serviceDid,
                callback, Viewer.Path, now, deployment.SessionTtlSeconds);
            if (legacyToken is null)
            {
                var replay = db.Nonces.AsNoTracking().Any(x => x.Id == legacyProof.Subject + ":" + legacyProof.Nonce);
                journal.Write(ctx, replay ? AuditEvent.Replay : AuditEvent.InvalidState, legacyProof.Subject);
                return Results.Unauthorized();
            }
            journal.Write(ctx, AuditEvent.SignedIn, legacyProof.Subject);
            ctx.Response.Cookies.Delete(AttemptCookie, Cookie(0));
            ctx.Response.Cookies.Append(SessionCookie, legacyToken, Cookie(deployment.SessionTtlSeconds));
            return Results.NoContent();
        }
        if (!ViewerV2.IsValidStateOrChallenge(state))
        {
            journal.Write(ctx, AuditEvent.InvalidState);
            return Results.Unauthorized();
        }
        var attempt = db.FindAttemptV2(state, now);
        if (attempt is null)
        {
            var replay = IsKnownNonce(db, assertionElement);
            journal.Write(ctx, replay ? AuditEvent.Replay : AuditEvent.InvalidState);
            return Results.Unauthorized();
        }
        var browser = ctx.Request.Cookies[AttemptCookie];
        if (browser is null || attempt.BrowserHash != Store.Digest(browser))
        {
            journal.Write(ctx, AuditEvent.InvalidState);
            return Results.Unauthorized();
        }
        if (!ViewerV2.TryVerifyAssertion(assertionBytes, attempt, state!, now,
                ViewerV2.DefaultClockSkewSeconds, ViewerV2.MaxAssertionTtlSeconds, out var proof, out var error) ||
            proof is null)
        {
            journal.Write(ctx, error == "unsupported_version" ? AuditEvent.UnsupportedProtocol : AuditEvent.InvalidAssertion);
            return Results.Unauthorized();
        }
        if (!directory.AllowsSession(proof.Subject) || proof.ServiceDid != attempt.ServiceDid ||
            proof.Callback != attempt.Callback || proof.ExchangePath != attempt.ExchangePath)
        {
            journal.Write(ctx, AuditEvent.InvalidAssertion);
            return Results.Unauthorized();
        }
        var token = db.ExchangeV2(state, browser, proof, now, deployment.SessionTtlSeconds);
        if (token is null)
        {
            var replay = db.Nonces.AsNoTracking().Any(x => x.Id == proof.AgentDid + ":" + proof.Nonce);
            journal.Write(ctx, replay ? AuditEvent.Replay : AuditEvent.InvalidState, proof.Subject);
            return Results.Unauthorized();
        }
        journal.Write(ctx, AuditEvent.SignedIn, proof.Subject);
        ctx.Response.Cookies.Delete(AttemptCookie, Cookie(0));
        ctx.Response.Cookies.Append(SessionCookie, token, Cookie(deployment.SessionTtlSeconds));
        return Results.NoContent();
    }

    private static bool IsLegacyAssertion(JsonElement assertion, out Assertion? parsed)
    {
        parsed = null;
        try
        {
            if (!assertion.TryGetProperty("payload", out var payload) || payload.ValueKind != JsonValueKind.String)
                return false;
            var bytes = Convert.FromBase64String(payload.GetString() ?? string.Empty);
            if (!Encoding.UTF8.GetString(bytes).StartsWith("VIEWER-ASSERTION/1", StringComparison.Ordinal))
                return false;
            parsed = JsonSerializer.Deserialize<Assertion>(assertion.GetRawText(),
                new JsonSerializerOptions(JsonSerializerDefaults.Web));
            return parsed is not null;
        }
        catch (Exception ex) when (ex is FormatException or JsonException)
        {
            return false;
        }
    }

    private static bool IsKnownNonce(Store db, JsonElement assertion)
    {
        try
        {
            if (!assertion.TryGetProperty("agentDid", out var did) || did.ValueKind != JsonValueKind.String ||
                !assertion.TryGetProperty("nonce", out var nonce) || nonce.ValueKind != JsonValueKind.String)
                return false;
            var id = did.GetString() + ":" + nonce.GetString();
            return db.Nonces.AsNoTracking().Any(x => x.Id == id);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            return false;
        }
    }

    private static async Task<T?> ReadJsonBody<T>(HttpContext ctx) where T : class
    {
        try
        {
            return await JsonSerializer.DeserializeAsync<T>(ctx.Request.Body,
                new JsonSerializerOptions(JsonSerializerDefaults.Web), ctx.RequestAborted);
        }
        catch (Exception ex) when (ex is JsonException or BadHttpRequestException or IOException)
        {
            return null;
        }
    }

    private static async Task<JsonDocument?> ReadBody(HttpContext ctx)
    {
        try
        {
            return await JsonDocument.ParseAsync(ctx.Request.Body, new JsonDocumentOptions
            {
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow
            }, ctx.RequestAborted);
        }
        catch (Exception ex) when (ex is JsonException or BadHttpRequestException or IOException)
        {
            return null;
        }
    }

    internal static IResult Problem(HttpContext http, int status, string code, string detail) =>
        Results.Json(new
        {
            type = "urn:geocontext:problem:" + code,
            title = code,
            status,
            code,
            detail,
            correlationId = http.TraceIdentifier
        }, statusCode: status, contentType: "application/problem+json");
}

record Start(string Agent);
record Exchange(string State, Assertion Assertion);
