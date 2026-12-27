using System.Text.Json;
using GeoContext;
using Microsoft.AspNetCore.Http.Features;

internal static class FoundationEndpoints
{
    internal static void MapFoundation(this WebApplication app, string cookie, PublicAgentDirectory? directory = null)
    {
        var group = app.MapGroup("/api/v2");
        group.AddEndpointFilter(async (context, next) =>
        {
            var http = context.HttpContext;
            var size = http.Features.Get<IHttpMaxRequestBodySizeFeature>();
            if (size is { IsReadOnly: false }) size.MaxRequestBodySize = 16 * 1024;
            var db = http.RequestServices.GetRequiredService<Store>();
            var ticket = db.Read(http.Request.Cookies[cookie], DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            if (ticket == null)
                return Problem(http, 401, "unauthenticated", "Требуется сеанс агента.");
            if (directory != null && !directory.AllowsSession(ticket.Subject))
                return Problem(http, 403, "forbidden", "Доверие к агенту отозвано.");
            http.Items["user"] = ticket;
            try
            {
                return await next(context);
            }
            catch (FoundationException ex)
            {
                return ProblemFrom(http, ex);
            }
            catch (JsonException)
            {
                return Problem(http, 400, "invalid_request", "Некорректный JSON запроса.");
            }
            catch (BadHttpRequestException)
            {
                return Problem(http, 400, "invalid_request", "Некорректный запрос.");
            }
        });

        static Ticket Owner(HttpContext http) => (Ticket)http.Items["user"]!;

        static IResult Problem(HttpContext http, int status, string code, string detail,
            IReadOnlyDictionary<string, string>? fieldErrors = null) =>
            Results.Json(new
            {
                type = "urn:geocontext:problem:" + code,
                title = code,
                status,
                code,
                detail,
                correlationId = http.TraceIdentifier,
                fieldErrors
            }, statusCode: status, contentType: "application/problem+json");

        static IResult ProblemFrom(HttpContext http, FoundationException ex) =>
            Problem(http, ex.Status, ex.Code, ex.Message, ex.FieldErrors);

        static IResult Json(HttpContext http, ObjectView view, int status = 200, string? location = null)
        {
            http.Response.Headers.ETag = view.Etag;
            if (location != null) http.Response.Headers.Location = location;
            return Results.Json(view, statusCode: status);
        }

        static IResult DraftJson(HttpContext http, DraftView view, int status = 200, string? location = null)
        {
            http.Response.Headers.ETag = view.Etag;
            if (location != null) http.Response.Headers.Location = location;
            return Results.Json(view, statusCode: status);
        }

        static IResult Idempotent<T>(HttpContext http, FoundationService service, string operation, object? request,
            int status, Func<(T Value, string? Location)> action)
        {
            var key = http.Request.Headers["Idempotency-Key"].ToString();
            var result = service.Idempotency.Execute(Owner(http).Subject, operation, key, request, status, action);
            if (result.Replayed) http.Response.Headers["Idempotency-Replayed"] = "true";
            if (result.Location != null) http.Response.Headers.Location = result.Location;
            if (result.Value is ObjectView view) http.Response.Headers.ETag = view.Etag;
            return Results.Json(result.Value, statusCode: result.StatusCode);
        }

        static string IfMatch(HttpContext http) => http.Request.Headers.IfMatch.ToString();

        // Политика по умолчанию для будущих объектов.
        group.MapGet("/me/policy", (HttpContext http, FoundationService service) =>
        {
            var view = service.GetDefaultPolicy(Owner(http).Subject);
            http.Response.Headers.ETag = view.Etag;
            return Results.Json(view);
        });
        group.MapPut("/me/policy", (DefaultPolicyInput input, HttpContext http, FoundationService service) =>
        {
            var view = service.SetDefaultPolicy(Owner(http).Subject, input, IfMatch(http));
            http.Response.Headers.ETag = view.Etag;
            return Results.Json(view);
        });

        // Контрагенты.
        group.MapGet("/counterparties", (HttpContext http, FoundationService service, string? cursor, int? limit,
                bool? includeRevoked) =>
            Results.Json(service.ListCounterparties(Owner(http).Subject, includeRevoked ?? false, cursor,
                limit ?? 20)));
        group.MapPost("/counterparties", (CounterpartyInput input, HttpContext http, FoundationService service) =>
        {
            var view = service.AddCounterparty(Owner(http).Subject, input.Did);
            return Results.Json(view, statusCode: 201);
        });
        group.MapDelete("/counterparties/{did}", (string did, HttpContext http, FoundationService service) =>
            Results.Json(service.RevokeCounterparty(Owner(http).Subject, did)));

        // Выборки, поиск и окружение.
        group.MapGet("/research", (HttpContext http, FoundationService service, string? q, string? scope,
                string? cursor, int? limit) =>
            Results.Json(service.ListResearch(Owner(http).Subject, q, scope ?? "accessible", cursor, limit ?? 20)));
        group.MapGet("/templates", (HttpContext http, FoundationService service, string? q, string? scope,
                string? cursor, int? limit) =>
            Results.Json(service.ListTemplates(Owner(http).Subject, q, scope ?? "own", cursor, limit ?? 20)));
        group.MapGet("/search", (HttpContext http, FoundationService service, string? q, string? type,
                string? scope, string? cursor, int? limit) =>
            Results.Json(service.Search(Owner(http).Subject, q, type, scope ?? "accessible", cursor, limit ?? 20)));
        group.MapGet("/environment", (HttpContext http, FoundationService service, string? q, string? type,
                string? counterpartyDid, string? cursor, int? limit) =>
            Results.Json(service.Environment(Owner(http).Subject, q, type, counterpartyDid, cursor, limit ?? 20)));

        // Старт исследования.
        group.MapPost("/research/start", (StartResearchInput input, HttpContext http, FoundationService service) =>
            Idempotent(http, service, "research.start", input, 201, () =>
            {
                var result = service.StartResearch(Owner(http).Subject, input);
                return (result, $"/api/v2/research/{result.Research.Key.Id}/{result.Research.Key.Version}");
            }));

        // Материалы.
        group.MapPost("/materials/pdf", async (HttpContext http, FoundationService service, [Microsoft.AspNetCore.Mvc.FromServices] IDocumentStorage files, [Microsoft.AspNetCore.Mvc.FromServices] RagSettings settings) =>
        {
            var limit = Math.Min(settings.MaxUploadBytes, 25L * 1024 * 1024);
            var feature = http.Features.Get<IHttpMaxRequestBodySizeFeature>();
            if (feature is { IsReadOnly: false }) feature.MaxRequestBodySize = limit + 64 * 1024;
            if (!http.Request.HasFormContentType) return Results.StatusCode(415);
            try
            {
                var form = await http.Request.ReadFormAsync(http.RequestAborted);
                var file = form.Files.GetFile("file");
                if (file == null || file.Length == 0) return Results.UnprocessableEntity();
                if (file.Length > limit) return Results.StatusCode(413);
                var name = Path.GetFileName(file.FileName);
                PolicySpec? policy = form.TryGetValue("policy", out var value)
                    ? JsonSerializer.Deserialize<PolicySpec>(value.ToString(), JsonSerializerOptions.Web) : null;
                using var buffer = new MemoryStream();
                await file.CopyToAsync(buffer, http.RequestAborted);
                var bytes = buffer.ToArray();
                var sha = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes));
                return Idempotent(http, service, "material.pdf", new { name, sha, policy }, 201, () =>
                {
                    var view = service.CreatePdf(Owner(http).Subject, name, bytes, policy, files);
                    return (view, $"/api/v2/materials/{view.Key.Id}/{view.Key.Version}");
                });
            }
            catch (InvalidDataException) { return Results.UnprocessableEntity(); }
            catch (BadHttpRequestException ex) when (ex.StatusCode == 413) { return Results.StatusCode(413); }
        }).DisableAntiforgery();
        group.MapGet("/materials/{id:guid}/{version}/pdf", (Guid id, VersionId version, HttpContext http,
            FoundationService service, [Microsoft.AspNetCore.Mvc.FromServices] IDocumentStorage files) =>
        {
            var bytes = service.ReadPdf(Owner(http).Subject, new(id, version), files);
            http.Response.Headers.CacheControl = "private, no-store";
            return bytes == null ? Results.NotFound() : Results.File(bytes, "application/pdf", enableRangeProcessing: true);
        });
        group.MapPost("/materials", (MaterialInput input, HttpContext http, FoundationService service) =>
            Idempotent(http, service, "material.create", input, 201, () =>
            {
                var view = service.CreateMaterial(Owner(http).Subject, input);
                return (view, $"/api/v2/materials/{view.Key.Id}/{view.Key.Version}");
            }));
        group.MapGet("/materials/{id:guid}/{version}", (Guid id, VersionId version, HttpContext http,
                FoundationService service) =>
            Json(http, service.GetTyped(Owner(http).Subject, ObjectTypes.Material, new(id, version))));
        group.MapPut("/materials/{id:guid}/{version}", (Guid id, VersionId version, UpdateMaterialInput input,
                HttpContext http, FoundationService service) =>
            Json(http, service.UpdateMaterial(Owner(http).Subject, new(id, version), input, IfMatch(http))));

        // Исследования, вопросы и шаблоны.
        group.MapGet("/research/{id:guid}/{version}", (Guid id, VersionId version, HttpContext http,
                FoundationService service) =>
            Json(http, service.GetTyped(Owner(http).Subject, ObjectTypes.Research, new(id, version))));
        group.MapPut("/research/{id:guid}/{version}", (Guid id, VersionId version, UpdateResearchInput input,
                HttpContext http, FoundationService service) =>
            Json(http, service.UpdateResearch(Owner(http).Subject, new(id, version), input, IfMatch(http))));
        group.MapPost("/research/{id:guid}/{version}/questions", (Guid id, VersionId version, AddQuestionInput input,
                HttpContext http, FoundationService service) =>
            Idempotent(http, service, $"research.addQuestion:{id}/{version}", input, 201, () =>
            {
                var result = service.AddQuestionToResearch(Owner(http).Subject, new(id, version), input,
                    IfMatch(http));
                return (result, $"/api/v2/questions/{result.Question.Key.Id}/{result.Question.Key.Version}");
            }));
        group.MapPost("/research/{id:guid}/{version}/questions/link", (Guid id, VersionId version,
                LinkQuestionInput input, HttpContext http, FoundationService service) =>
            Json(http, service.LinkQuestionToResearch(Owner(http).Subject, new(id, version), input, IfMatch(http))));
        group.MapPost("/research/{id:guid}/{version}/templates", (Guid id, VersionId version, CreateTemplateInput input,
                HttpContext http, FoundationService service) =>
            Idempotent(http, service, $"template.create:{id}/{version}", input, 201, () =>
            {
                var view = service.CreateTemplateFromResearch(Owner(http).Subject, new(id, version), input);
                return (view, $"/api/v2/templates/{view.Key.Id}/{view.Key.Version}");
            }));

        group.MapGet("/questions/{id:guid}/{version}", (Guid id, VersionId version, HttpContext http,
                FoundationService service) =>
            Json(http, service.GetTyped(Owner(http).Subject, ObjectTypes.Question, new(id, version))));
        group.MapPut("/questions/{id:guid}/{version}", (Guid id, VersionId version, UpdateQuestionInput input,
                HttpContext http, FoundationService service) =>
            Json(http, service.UpdateQuestion(Owner(http).Subject, new(id, version), input, IfMatch(http))));
        group.MapPost("/questions/{id:guid}/{version}/materials", (Guid id, VersionId version,
                AttachMaterialInput input, HttpContext http, FoundationService service) =>
            Json(http, service.AttachMaterial(Owner(http).Subject, new(id, version), input, IfMatch(http))));
        group.MapPut("/questions/{id:guid}/{version}/materials/{materialId:guid}", (Guid id, VersionId version,
                Guid materialId, AttachMaterialInput input, HttpContext http, FoundationService service) =>
            Json(http, service.ReplaceMaterialBinding(Owner(http).Subject, new(id, version), materialId, input,
                IfMatch(http))));
        group.MapDelete("/questions/{id:guid}/{version}/materials/{materialId:guid}", (Guid id, VersionId version,
                Guid materialId, HttpContext http, FoundationService service) =>
            Json(http, service.DetachMaterial(Owner(http).Subject, new(id, version), materialId, IfMatch(http))));
        group.MapPost("/questions/{id:guid}/{version}/derive", (Guid id, VersionId version, DeriveQuestionInput input,
                HttpContext http, FoundationService service) =>
            Idempotent(http, service, $"question.derive:{id}/{version}", input, 201, () =>
            {
                var view = service.DeriveQuestion(Owner(http).Subject, new(id, version), input);
                return (view, $"/api/v2/questions/{view.Key.Id}/{view.Key.Version}");
            }));

        group.MapGet("/templates/{id:guid}/{version}", (Guid id, VersionId version, HttpContext http,
                FoundationService service) =>
            Json(http, service.GetTyped(Owner(http).Subject, ObjectTypes.Template, new(id, version))));
        group.MapPost("/objects/{id:guid}/{version}/coauthor", (Guid id, VersionId version, HttpContext http,
                FoundationService service) =>
            Json(http, service.CoauthorObject(Owner(http).Subject, new(id, version), IfMatch(http))));
        group.MapPost("/objects", (GenericObjectInput input, HttpContext http, FoundationService service) =>
            Idempotent(http, service, "object.create", input, 201, () =>
            {
                var view = service.CreateObject(Owner(http).Subject, input);
                return (view, $"/api/v2/objects/{view.Key.Id}/{view.Key.Version}");
            }));
        group.MapGet("/objects/{id:guid}/{version}", (Guid id, VersionId version, HttpContext http,
                FoundationService service) =>
            Json(http, service.GetObject(Owner(http).Subject, new(id, version))));

        // Черновики и первая подпись.
        group.MapPost("/drafts", (DraftInput input, HttpContext http, FoundationService service) =>
            Idempotent(http, service, "draft.create", input, 201, () =>
            {
                var view = service.CreateDraft(Owner(http).Subject, input);
                return (view, $"/api/v2/drafts/{view.Id}");
            }));
        group.MapGet("/drafts/{id:guid}", (Guid id, HttpContext http, FoundationService service) =>
            DraftJson(http, service.GetDraft(Owner(http).Subject, id)));
        group.MapPatch("/drafts/{id:guid}", (Guid id, UpdateDraftInput input, HttpContext http,
                FoundationService service) =>
            DraftJson(http, service.UpdateDraft(Owner(http).Subject, id, input, IfMatch(http))));
        group.MapPost("/drafts/{id:guid}/sign", (Guid id, HttpContext http, FoundationService service) =>
            Idempotent(http, service, $"draft.sign:{id}", null, 201, () =>
            {
                var view = service.SignDraft(Owner(http).Subject, id);
                return (view, $"/api/v2/objects/{view.Key.Id}/{view.Key.Version}");
            }));
        group.MapDelete("/drafts/{id:guid}", (Guid id, HttpContext http, FoundationService service) =>
        {
            service.DeleteDraft(Owner(http).Subject, id, IfMatch(http));
            return Results.NoContent();
        });

        // Запуск, история, расхождение и отчёт.
        group.MapPost("/research/{id:guid}/{version}/runs", (Guid id, VersionId version, HttpContext http,
                FoundationService service, CancellationToken ct) =>
            Idempotent(http, service, $"research.run:{id}/{version}", null, 201, () =>
            {
                var result = service.RunResearch(Owner(http).Subject, new(id, version), ct);
                return (result, $"/api/v2/runs/{result.Run.Key.Id}/{result.Run.Key.Version}");
            }));
        group.MapGet("/research/{id:guid}/runs", (Guid id, HttpContext http, FoundationService service,
                string? cursor, int? limit) =>
            Results.Json(service.ListRuns(Owner(http).Subject, id, cursor, limit ?? 20)));
        group.MapGet("/research/{id:guid}/divergence", (Guid id, HttpContext http, FoundationService service) =>
            Results.Json(service.GetDivergence(Owner(http).Subject, id)));
        group.MapGet("/runs/{id:guid}/{version}", (Guid id, VersionId version, HttpContext http,
                FoundationService service) =>
            Json(http, service.GetTyped(Owner(http).Subject, ObjectTypes.Run, new(id, version))));
        group.MapGet("/reports/{id:guid}/{version}", (Guid id, VersionId version, HttpContext http,
                FoundationService service) =>
        {
            var response = service.GetReport(Owner(http).Subject, new(id, version));
            http.Response.Headers.ETag = response.Report.Etag;
            return Results.Json(response);
        });

        // Утверждения как самостоятельные подписанные информационные объекты.
        group.MapGet("/statements", (HttpContext http, FoundationService service, string? q, string? scope,
                string? cursor, int? limit) =>
            Results.Json(service.ListStatements(Owner(http).Subject, q, scope ?? "accessible", cursor,
                limit ?? 20)));
        group.MapPost("/statements", (CreateStatementInput input, HttpContext http, FoundationService service) =>
            Idempotent(http, service, "statement.create", input, 201, () =>
            {
                var view = service.CreateStatement(Owner(http).Subject, input);
                return (view, $"/api/v2/statements/{view.Key.Id}/{view.Key.Version}");
            }));
        group.MapGet("/statements/{id:guid}/{version}", (Guid id, VersionId version, HttpContext http,
                FoundationService service) =>
            Json(http, service.GetTyped(Owner(http).Subject, ObjectTypes.Statement, new(id, version))));

        // Явное наполнение синтетического набора (обычно выполняется при первом чтении).
        group.MapPost("/demo/seed", (HttpContext http, FoundationService service) =>
            Results.Json(service.EnsureSyntheticData(Owner(http).Subject)));
    }
}
