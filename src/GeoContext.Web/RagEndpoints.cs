using System.Text.Json;
using GeoContext;
using Microsoft.AspNetCore.Http.Features;

internal static class RagEndpoints
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    internal static void MapRag(this WebApplication app, string cookie, PublicAgentDirectory? directory = null)
    {
        var group = app.MapGroup("/api/rag");
        group.AddEndpointFilter(async (context, next) =>
        {
            var http = context.HttpContext;
            var size = http.Features.Get<IHttpMaxRequestBodySizeFeature>();
            if (size is { IsReadOnly: false }) size.MaxRequestBodySize = 64 * 1024;
            var db = http.RequestServices.GetRequiredService<Store>();
            var ticket = db.Read(http.Request.Cookies[cookie], DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            if (ticket == null) return Results.Unauthorized();
            if (directory != null && !directory.AllowsSession(ticket.Subject))
                return Results.Json(new
                {
                    type = "urn:geocontext:problem:forbidden",
                    title = "forbidden",
                    status = 403,
                    code = "forbidden",
                    detail = "Доверие к агенту отозвано.",
                    correlationId = http.TraceIdentifier
                }, statusCode: 403, contentType: "application/problem+json");
            http.Items["user"] = ticket;
            return await next(context);
        });
        static Ticket Owner(HttpContext http) => (Ticket)http.Items["user"]!;

        group.MapPost("/search", (RagSearchProposal proposal, HttpContext http, KnowledgeService service) =>
        {
            try { return Results.Ok(service.Search(Owner(http), proposal)); }
            catch (KnowledgeException e) { return Results.Json(new { error = e.Message }, statusCode: e.Status); }
        });

        group.MapPost("/document-runs", async (DocumentRunProposal request, HttpContext http, KnowledgeService service) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            try { return Results.Ok(await service.RunDocumentAsync(Owner(http), request, http.RequestAborted)); }
            catch (KnowledgeException e) { return Results.Json(new { error = e.Message }, statusCode: e.Status); }
        });

        group.MapGet("/runs/{id:guid}/{version:int}", (Guid id, int version, HttpContext http, KnowledgeService service) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            return service.GetReport(Owner(http), new Address(id, version)) is { } report
                ? Results.Ok(report) : Results.NotFound();
        });

        group.MapPost("/runs", async (RagRunProposal proposal, HttpContext http, KnowledgeService service) =>
        {
            http.Response.ContentType = "application/x-ndjson; charset=utf-8";
            http.Response.Headers.CacheControl = "no-store";
            async Task Emit(KnowledgeEvent item)
            {
                object payload = item.Type switch
                {
                    "sources" => new { type = "sources", sources = item.Sources },
                    "token" => new { type = "token", text = item.Text },
                    "done" => new { type = "done", run = item.Run, result = item.Result, citations = item.Citations },
                    _ => (object)new { type = "error", run = item.Run, code = item.Code, message = item.Message }
                };
                await http.Response.WriteAsync(JsonSerializer.Serialize(payload, Json) + "\n", http.RequestAborted);
                await http.Response.Body.FlushAsync(http.RequestAborted);
            }
            try
            {
                await service.RunAsync(Owner(http), proposal, Emit, http.RequestAborted);
            }
            catch (KnowledgeException e) when (!http.Response.HasStarted)
            {
                http.Response.ContentType = "application/json; charset=utf-8";
                http.Response.StatusCode = e.Status;
                await http.Response.WriteAsync(JsonSerializer.Serialize(new { error = e.Message }, Json));
            }
            catch (OperationCanceledException)
            {
                // Разрыв соединения уже обработан сервисом как сбой запуска без результата.
            }
        });
    }
}
