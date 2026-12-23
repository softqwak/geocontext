using GeoContext;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.RateLimiting;

internal static class DocumentEndpoints
{
    internal static void MapDocuments(this WebApplication app, string cookie, Deployment deployment,
        PublicAgentDirectory? directory = null)
    {
        var group = app.MapGroup("/api/documents");
        group.AddEndpointFilter(async (context, next) =>
        {
            var http = context.HttpContext;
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

        group.MapGet("/", (HttpContext http, KnowledgeService service) => Results.Ok(service.ListDocuments(Owner(http))));

        group.MapGet("/{id:guid}/{version:int}", (Guid id, int version, HttpContext http, KnowledgeService service) =>
            service.GetDocument(Owner(http), new Address(id, version)) is { } view ? Results.Ok(view) : Results.NotFound());

        group.MapGet("/{id:guid}/{version:int}/content", (Guid id, int version, HttpContext http, KnowledgeService service) =>
        {
            var view = service.GetDocument(Owner(http), new Address(id, version));
            if (view?.Revision.Document == null) return Results.NotFound();
            var bytes = service.ReadOriginal(Owner(http), view.Revision.Key);
            return bytes == null
                ? Results.NotFound()
                : Results.File(bytes, view.Revision.Document.Mime, view.Revision.Text);
        });

        var upload = group.MapPost("/", async (HttpContext http, KnowledgeService service, RagSettings settings) =>
        {
            var sizeFeature = http.Features.Get<IHttpMaxRequestBodySizeFeature>();
            if (sizeFeature is { IsReadOnly: false })
                sizeFeature.MaxRequestBodySize = 26L * 1024 * 1024;
            if (!http.Request.HasFormContentType) return Results.UnprocessableEntity(new { error = "Ожидается multipart/form-data" });
            try
            {
                var form = await http.Request.ReadFormAsync(http.RequestAborted);
                var file = form.Files.GetFile("file") ?? form.Files.FirstOrDefault();
                if (file == null) return Results.UnprocessableEntity(new { error = "Не передан файл" });
                if (file.Length > settings.MaxUploadBytes)
                    return Results.Json(new { error = "Файл превышает допустимый размер" }, statusCode: 413);
                using var buffer = new MemoryStream();
                await file.CopyToAsync(buffer, http.RequestAborted);
                Address? previous = null;
                if (form.TryGetValue("previous", out var raw) && !string.IsNullOrWhiteSpace(raw) &&
                    System.Text.Json.JsonSerializer.Deserialize<Address?>(raw.ToString(),
                        new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)) is { } address)
                    previous = address;
                else if (form.TryGetValue("previousId", out var pid) && Guid.TryParse(pid, out var parsedId) &&
                         form.TryGetValue("previousVersion", out var pver) && int.TryParse(pver, out var parsedVersion))
                    previous = new Address(parsedId, parsedVersion);
                var view = service.Upload(Owner(http), file.FileName, file.ContentType, buffer.ToArray(), previous);
                return Results.Json(view, statusCode: StatusCodes.Status202Accepted);
            }
            catch (KnowledgeException e)
            {
                return Results.Json(new { error = e.Message }, statusCode: e.Status);
            }
            catch (ResearchException e)
            {
                return Results.UnprocessableEntity(new { error = e.Message });
            }
            catch (InvalidDataException)
            {
                return Results.UnprocessableEntity(new { error = "Некорректная форма загрузки" });
            }
            catch (BadHttpRequestException)
            {
                return Results.Json(new { error = "Файл превышает допустимый размер" }, statusCode: 413);
            }
        }).DisableAntiforgery();
        if (deployment.Public) upload.RequireRateLimiting("upload");

        group.MapPost("/{id:guid}/{version:int}/index", (Guid id, int version, HttpContext http, KnowledgeService service) =>
        {
            try { return Results.Ok(service.Reindex(Owner(http), new Address(id, version))); }
            catch (KnowledgeException e) { return Results.Json(new { error = e.Message }, statusCode: e.Status); }
        });

        group.MapDelete("/{id:guid}/{version:int}/index", (Guid id, int version, HttpContext http, KnowledgeService service) =>
        {
            try { return Results.Ok(service.Exclude(Owner(http), new Address(id, version))); }
            catch (KnowledgeException e) { return Results.Json(new { error = e.Message }, statusCode: e.Status); }
        });
    }
}
