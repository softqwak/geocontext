using System.Text.Json;
using GeoContext;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.EntityFrameworkCore;

internal static class AccountEndpoints
{
    internal static void MapAccount(this WebApplication app, string cookie)
    {
        var group = app.MapGroup("/api/v2");
        group.AddEndpointFilter(async (context, next) =>
        {
            var http = context.HttpContext;
            var size = http.Features.Get<IHttpMaxRequestBodySizeFeature>();
            if (size is { IsReadOnly: false }) size.MaxRequestBodySize = 64 * 1024;
            var db = http.RequestServices.GetRequiredService<Store>();
            var ticket = db.Read(http.Request.Cookies[cookie], DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            if (ticket == null) return Problem(http, 401, "unauthenticated", "Требуется активный сеанс.");
            http.Items["user"] = ticket;
            try
            {
                return await next(context);
            }
            catch (FoundationException ex)
            {
                return Problem(http, ex.Status, ex.Code, ex.Message, ex.FieldErrors);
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
            IReadOnlyDictionary<string, string>? fieldErrors = null)
        {
            object? errors = fieldErrors?.ToDictionary(x => x.Key, x => new[] { x.Value });
            return Results.Json(new
            {
                type = "urn:geocontext:problem:" + code,
                title = code,
                status,
                code,
                detail,
                correlationId = http.TraceIdentifier,
                fieldErrors = errors
            }, statusCode: status, contentType: "application/problem+json");
        }

        static IResult NotConnected(string feature) =>
            Results.Json(new
            {
                type = "urn:geocontext:problem:not_connected",
                title = "not_connected",
                status = 503,
                code = "not_connected",
                detail = feature + " ещё не подключено к серверу.",
                fieldErrors = (object?)null
            }, statusCode: 503, contentType: "application/problem+json");

        group.MapGet("/me/stats", (HttpContext http, AccountService service, string? period, string? timezone) =>
            Results.Json(service.GetStats(Owner(http).Subject, period, timezone)));

        group.MapGet("/node", (HttpContext http, Store db, AccountService service, StoragePaths paths,
            RagSettings rag) =>
        {
            var now = DateTimeOffset.UtcNow;
            var databaseOk = false;
            try { databaseOk = db.Database.CanConnect(); }
            catch (Exception) { }
            var config = service.GetRagConfig();
            var usage = service.GetStats(Owner(http).Subject, "all", "UTC").Llm;
            var databaseBytes = FileSize(Path.Combine(paths.Data, "geo.db"));
            var libraryBytes = DirectorySize(Path.Combine(paths.Data, "documents"));
            var ragStatus = rag.Enabled ? "ok" : "degraded";
            var overall = !databaseOk ? "down" : rag.Enabled ? "ok" : "degraded";
            var services = new object[]
            {
                new { id = "api", role = "api", name = "API Геоконтекста", version = Journal.Version,
                    status = "ok", available = true },
                new { id = "database", role = "database", name = "База данных SQLite", version = (string?)null,
                    status = databaseOk ? "ok" : "down", available = databaseOk },
                new { id = "rag", role = "rag", name = "Сервис RAG", version = (string?)null,
                    status = ragStatus, available = rag.Enabled }
            };
            var dependencies = new object[]
            {
                new { from = "api", to = "database", kind = "sql" },
                new { from = "api", to = "rag", kind = "http" }
            };
            return Results.Json(new
            {
                checkedAt = now,
                staleAfterSeconds = 60,
                status = overall,
                node = new
                {
                    id = "geocontext-node",
                    name = string.IsNullOrWhiteSpace(Environment.MachineName) ? "Геоконтекст" : Environment.MachineName
                },
                services,
                dependencies,
                storage = new
                {
                    databaseBytes,
                    libraryBytes,
                    indexBytes = (long?)null,
                    measuredAt = now
                },
                llm = new
                {
                    provider = "local",
                    model = config.GenerationModel,
                    keyStatus = new
                    {
                        configured = false,
                        provider = (string?)null,
                        model = (string?)null,
                        updatedAt = (DateTimeOffset?)null
                    },
                    providers = new object[]
                    {
                        new { id = "local", name = "Локальная модель Ollama", kind = "local",
                            models = new[] { "bge-m3", "qwen3:4b", "qwen2.5:7b-instruct", "t-lite-it-2.1" } }
                    },
                    usage
                },
                sections = new
                {
                    monitoring = new { available = true, reason = (string?)null, writable = true },
                    rag = new { available = true, reason = (string?)null, writable = true },
                    keys = new { available = false, reason = "not_connected", writable = false },
                    operations = new { available = true, reason = (string?)null, writable = false },
                    links = new { available = false, reason = "not_connected", writable = false },
                    copies = new { available = false, reason = "not_connected", writable = false }
                }
            });
        });

        group.MapGet("/node/rag", (AccountService service) => Results.Json(service.GetRagConfig()));

        group.MapPut("/node/rag", (RagConfigUpdate input, HttpContext http, AccountService service) =>
            Results.Json(service.UpdateRagConfig(Owner(http).Subject, input)));

        group.MapPut("/node/llm/key", () => NotConnected("Подключение API-ключа"));
        group.MapDelete("/node/llm/key", () => NotConnected("Управление API-ключом"));

        group.MapGet("/node/operations", () => Results.Json(new
        {
            items = new object[]
            {
                new
                {
                    id = "reindex-library",
                    title = "Переиндексация библиотеки",
                    description = "Фоновая переиндексация библиотеки появится в следующем этапе.",
                    available = false,
                    blockedReason = "not_connected",
                    confirmationRequired = true,
                    destructive = false
                },
                new
                {
                    id = "create-backup",
                    title = "Создать копию",
                    description = "Резервное копирование узла появится после подключения хранилища копий.",
                    available = false,
                    blockedReason = "not_connected",
                    confirmationRequired = true,
                    destructive = false
                }
            }
        }));

        group.MapGet("/operations", () =>
            Results.Json(new { items = Array.Empty<object>(), nextCursor = (string?)null }));

        group.MapPost("/operations", () => NotConnected("Запуск операций"));
        group.MapGet("/operations/{id}", (string id) =>
            Results.Json(new
            {
                type = "urn:geocontext:problem:not_found",
                title = "not_found",
                status = 404,
                code = "not_found",
                detail = "Операция не найдена."
            }, statusCode: 404, contentType: "application/problem+json"));
    }

    private static long? FileSize(string path)
    {
        try { return File.Exists(path) ? new FileInfo(path).Length : 0; }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    private static long DirectorySize(string path)
    {
        try
        {
            if (!Directory.Exists(path)) return 0;
            return Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories)
                .Sum(file => new FileInfo(file).Length);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }
}
