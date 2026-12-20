using GeoContext;
using Microsoft.EntityFrameworkCore;

internal static class ViewerEndpoints
{
    internal static void MapViewer(this WebApplication app, string did, Deployment deployment)
    {
        const string session = "__Host-geo";
        const string attempt = "__Host-attempt";
        static long Now() => DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        static CookieOptions Cookie(int seconds) => new()
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Lax,
            Path = "/",
            MaxAge = TimeSpan.FromSeconds(seconds)
        };
        if (deployment.Public) app.UseRateLimiter();
        app.Use(async (ctx, next) =>
        {
            ctx.Response.Headers.CacheControl = "no-store";
            ctx.Response.Headers["Referrer-Policy"] = "no-referrer";
            ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
            ctx.Response.Headers.ContentSecurityPolicy = "default-src 'self'; frame-ancestors 'none'; base-uri 'none'; object-src 'none'";
            if (deployment.Public)
            {
                if (!HttpMethods.IsGet(ctx.Request.Method) && !HttpMethods.IsHead(ctx.Request.Method) ||
                    ctx.Request.Path.Value is not ("/" or "/site.css" or "/health") ||
                    ctx.Request.Path != "/health" && "https://" + ctx.Request.Host != deployment.Origin)
                {
                    ctx.Response.StatusCode = 404;
                    return;
                }
                ctx.Items["public"] = true;
                ctx.Items["did"] = did;
            }
            if ((HttpMethods.IsPost(ctx.Request.Method) || HttpMethods.IsDelete(ctx.Request.Method) ||
                 HttpMethods.IsPut(ctx.Request.Method) || HttpMethods.IsPatch(ctx.Request.Method)) &&
                ctx.Request.Headers.Origin.ToString() != deployment.Origin)
            {
                ctx.RequestServices.GetRequiredService<Journal>().Write(ctx, AuditEvent.WrongOrigin);
                ctx.Response.StatusCode = 403;
                return;
            }
            await next();
        });
        app.UseStaticFiles();
        app.UseRouting();
        app.MapGet("/health", (Store db, AuditStore audit) => db.Database.CanConnect() && audit.Database.CanConnect() ? Results.Ok() : Results.StatusCode(503));
        if (deployment.Public)
        {
            app.MapRazorPages();
            return;
        }
        app.Use(async (ctx, next) =>
        {
            if (ctx.GetEndpoint()?.Metadata.GetMetadata<Microsoft.AspNetCore.Mvc.RazorPages.PageActionDescriptor>() is { } page)
            {
                var user = ctx.RequestServices.GetRequiredService<Store>().Read(ctx.Request.Cookies[session], Now());
                if (page.ViewEnginePath is "/Workspace" or "/Settings" or "/History" && user == null)
                {
                    ctx.RequestServices.GetRequiredService<Journal>().Write(ctx, AuditEvent.NoSession);
                    ctx.Response.Redirect("/auth/login");
                    return;
                }
                if (page.ViewEnginePath == "/Login" && user != null) { ctx.Response.Redirect("/workspace"); return; }
                ctx.Items["user"] = user;
                ctx.Items["did"] = did;
            }
            await next();
        });
        app.MapResearch(session);
        app.MapGet("/", () => Results.Redirect("/auth/login"));
        app.MapPost("/auth/start", (Start input, HttpContext ctx, Store db, Journal journal) =>
        {
            if (!Uri.TryCreate(input.Agent, UriKind.Absolute, out var uri) || uri.Scheme != "https" ||
                uri.UserInfo != "" || uri.PathAndQuery != "/" || uri.Fragment != "" || uri.IsUnc)
            { journal.Write(ctx, AuditEvent.InvalidAgent); return Results.UnprocessableEntity(); }
            var state = Store.Token();
            var browser = Store.Token();
            if (!db.Begin(state, browser, Now())) return Results.StatusCode(429);
            ctx.Response.Cookies.Append(attempt, browser, Cookie(300));
            var callback = deployment.Origin + "/auth/callback?state=" + state;
            var url = Microsoft.AspNetCore.WebUtilities.QueryHelpers.AddQueryString(
                uri.GetLeftPart(UriPartial.Authority) + "/api/viewer/open", new Dictionary<string, string?>
                {
                    ["aud"] = did,
                    ["url"] = callback,
                    ["path"] = Viewer.Path,
                    ["ttlSeconds"] = "60"
                });
            return Results.Ok(new { url });
        });
        app.MapPost(Viewer.Path, (Exchange input, HttpContext ctx, Store db, Journal journal) =>
        {
            var now = Now();
            if (input.Assertion is null || Viewer.Verify(input.Assertion, did, now) is not Verified proof)
            {
                journal.Write(ctx, AuditEvent.InvalidAssertion);
                return Results.Unauthorized();
            }
            var token = input.State?.Length == 64 && ctx.Request.Cookies[attempt] is string browser
                ? db.Exchange(input.State, browser, proof, now) : null;
            if (token == null)
            {
                var replay = db.Nonces.AsNoTracking().Any(x => x.Id == proof.Subject + ":" + proof.Nonce);
                journal.Write(ctx, replay ? AuditEvent.Replay : AuditEvent.InvalidState, proof.Subject);
                return Results.Unauthorized();
            }
            journal.Write(ctx, AuditEvent.SignedIn, proof.Subject);
            ctx.Response.Cookies.Delete(attempt, Cookie(0));
            ctx.Response.Cookies.Append(session, token, Cookie(1800));
            return Results.NoContent();
        });
        app.MapGet("/api/auth/me", (HttpContext ctx, Store db, Journal journal) =>
        {
            if (db.Read(ctx.Request.Cookies[session], Now()) is Ticket t)
                return Results.Ok(new { t.Subject, t.Expires, serviceDid = did });
            journal.Write(ctx, AuditEvent.NoSession);
            return Results.Unauthorized();
        });
        app.MapGet("/api/auth/history", (HttpContext ctx, Store db, AuditStore audit, Journal journal) =>
        {
            if (db.Read(ctx.Request.Cookies[session], Now()) is Ticket owner)
                return Results.Ok(audit.History(owner));
            journal.Write(ctx, AuditEvent.NoSession);
            return Results.Unauthorized();
        });
        app.MapPost("/api/auth/logout", (HttpContext ctx, Store db, Journal journal) =>
        {
            var ticket = db.Read(ctx.Request.Cookies[session], Now());
            if (ticket != null && db.Tickets.Where(t => t.Id == ticket.Id).ExecuteDelete() == 1)
                journal.Write(ctx, AuditEvent.SignedOut, ticket.Subject);
            else journal.Write(ctx, AuditEvent.NoSession);
            ctx.Response.Cookies.Delete(session, Cookie(0));
            ctx.Response.Cookies.Delete(attempt, Cookie(0));
            return Results.NoContent();
        });
        app.MapRazorPages();
    }
}

record Start(string Agent);
record Exchange(string State, Assertion Assertion);
