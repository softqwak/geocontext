using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GeoContext;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.EntityFrameworkCore;

internal static class AccountEndpoints
{
    internal static void MapAccount(this WebApplication app, string cookie, PublicAgentDirectory? directory = null)
    {
        var group = app.MapGroup("/api/v2");
        group.AddEndpointFilter(async (context, next) =>
        {
            var http = context.HttpContext;
            var size = http.Features.Get<IHttpMaxRequestBodySizeFeature>();
            if (size is { IsReadOnly: false }) size.MaxRequestBodySize = 16 * 1024;
            var db = http.RequestServices.GetRequiredService<Store>();
            var ticket = db.Read(http.Request.Cookies[cookie], DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            if (ticket == null) return Problem(http, 401, "unauthenticated", "Требуется активный сеанс.");
            if (directory != null && !directory.AllowsSession(ticket.Subject))
                return Problem(http, 403, "forbidden", "Доверие к агенту отозвано.");
            if (directory != null && OwnerOnlyPath(http.Request.Path) && !directory.IsOwnerDid(ticket.Subject))
                return Problem(http, 403, "owner_required", "Требуются права владельца узла.");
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

        static bool OwnerOnlyPath(PathString path) =>
            path.StartsWithSegments("/api/v2/node")
            || path.StartsWithSegments("/api/v2/agents")
            || path.StartsWithSegments("/api/v2/operations");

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

        group.MapGet("/node", async (HttpContext http, Store db, AccountService service, StoragePaths paths,
            RagSettings rag, IRagClient ragClient) =>
        {
            var now = DateTimeOffset.UtcNow;
            var databaseOk = false;
            try { databaseOk = db.Database.CanConnect(); }
            catch (Exception) { }
            var config = service.GetRagConfig();
            var keyStatus = service.GetLlmKeyStatus();
            var usage = service.GetStats(Owner(http).Subject, "all", "UTC").Llm;
            var databaseBytes = FileSize(Path.Combine(paths.Data, "geo.db"));
            var libraryBytes = DirectorySize(Path.Combine(paths.Data, "documents"));
            var health = rag.Enabled ? await ragClient.HealthAsync(http.RequestAborted) : null;
            var models = BuildModels(service, rag, health);
            var ragConfigured = rag.Enabled;
            var ragAvailable = ragConfigured && health != null;
            var minimal = IsMinimal(health);
            var modelsReady = ragConfigured && (minimal
                ? health?.Generation == true
                : health?.Embedding == true && health?.Reranker == true);
            var ragStatus = !ragConfigured ? "disabled"
                : !ragAvailable ? "down"
                : modelsReady ? "ok" : "degraded";
            var overall = !databaseOk ? "down"
                : !ragConfigured || !ragAvailable || !modelsReady ? "degraded" : "ok";
            var services = new object[]
            {
                new { id = "api", role = "api", name = "API Геоконтекста", version = Journal.Version,
                    status = "ok", available = true },
                new { id = "database", role = "database", name = "База данных SQLite", version = (string?)null,
                    status = databaseOk ? "ok" : "down", available = databaseOk },
                new { id = "rag", role = "rag", name = "Сервис RAG", version = (string?)null,
                    status = ragStatus, available = ragAvailable, configured = ragConfigured,
                    enabled = ragConfigured, modelsReady }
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
                models = models,
                storage = new
                {
                    databaseBytes,
                    libraryBytes,
                    indexBytes = (long?)null,
                    measuredAt = now
                },
                llm = new
                {
                    provider = keyStatus.Configured ? keyStatus.Provider : config.Provider,
                    model = keyStatus.Configured ? keyStatus.Model : config.GenerationModel,
                    keyStatus,
                    providers = service.GetLlmProviders(),
                    usage
                },
                sections = new
                {
                    monitoring = new { available = true, reason = (string?)null, writable = true },
                    rag = new { available = true, reason = (string?)null, writable = true },
                    keys = new { available = true, reason = (string?)null, writable = true },
                    operations = new { available = true, reason = (string?)null, writable = false },
                    links = new { available = false, reason = "not_connected", writable = false },
                    copies = new { available = false, reason = "not_connected", writable = false }
                }
            });
        });

        group.MapGet("/node/models", async (AccountService service, RagSettings rag, IRagClient ragClient,
            HttpContext http) =>
        {
            var health = rag.Enabled ? await ragClient.HealthAsync(http.RequestAborted) : null;
            return Results.Json(BuildModels(service, rag, health));
        });

        group.MapGet("/node/rag", (AccountService service) => Results.Json(service.GetRagConfig()));

        group.MapPut("/node/rag", (RagConfigUpdate input, HttpContext http, AccountService service) =>
            Results.Json(service.UpdateRagConfig(Owner(http).Subject, input)));

        group.MapPut("/node/llm/key", (LlmKeyUpdate input, HttpContext http, AccountService service,
            IdempotencyService idempotency, Journal journal) =>
        {
            var owner = Owner(http);
            var key = http.Request.Headers["Idempotency-Key"].ToString();
            var secretFingerprint = string.IsNullOrEmpty(input.ApiKey) ? "" :
                Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(input.ApiKey)));
            var safeRequest = new { provider = input.Provider, model = input.Model, fingerprint = secretFingerprint };
            var result = idempotency.Execute<AccountLlmKeyStatus>(owner.Subject, "llm.key.set", key, safeRequest, 200, () =>
            {
                var status = service.SetLlmKey(owner.Subject, input);
                journal.Write(http, AuditEvent.LlmKeySet, owner.Subject);
                return (status, (string?)null);
            });
            if (result.Replayed) http.Response.Headers["Idempotency-Replayed"] = "true";
            return Results.Json(result.Value, statusCode: result.StatusCode);
        });

        group.MapDelete("/node/llm/key", (HttpContext http, AccountService service, Journal journal) =>
        {
            var owner = Owner(http);
            service.DeleteLlmKey();
            journal.Write(http, AuditEvent.LlmKeyRemoved, owner.Subject);
            return Results.NoContent();
        });

        if (directory is not null)
        {
            object DirectoryState() => new
            {
                ownerDid = directory.OwnerDid,
                items = directory.List().Select(a => new
                {
                    name = a.Name,
                    url = a.Url,
                    did = a.Did,
                    source = a.Source,
                    addedAt = a.AddedAt,
                    isOwner = directory.IsOwnerDid(a.Did),
                    legacyV1 = a.LegacyV1
                }).ToArray(),
                requests = directory.Requests().Select(r => new
                {
                    url = r.Url,
                    attempts = r.Attempts,
                    firstSeenAt = r.FirstSeenAt,
                    lastSeenAt = r.LastSeenAt
                }).ToArray(),
                autoTrust = directory.AutoTrust
            };

            group.MapGet("/agents", () => Results.Json(DirectoryState()));

            group.MapPost("/agents", async (HttpContext http, AgentTrustInput input, Journal journal,
                PublicAgentDirectory agents) =>
            {
                var name = input.Name?.Trim() ?? string.Empty;
                if (name.Length > 200 || name.Any(char.IsControl))
                    return Problem(http, 422, "invalid_name", AgentErrorText("invalid_name"));
                if (!Viewer.TryAgentOrigin(input.Url?.Trim(), out var origin))
                    return Problem(http, 422, "invalid_agent", AgentErrorText("invalid_agent"));
                var did = input.Did?.Trim() ?? string.Empty;
                DiscoveredAgent? discovered = null;
                if (did.Length == 0)
                {
                    var discovery = http.RequestServices.GetService<IAgentDiscovery>() ?? AgentDiscovery.Default;
                    discovered = await discovery.DiscoverAsync(origin, http.RequestAborted);
                    if (discovered is null)
                        return Problem(http, 422, "did_unresolved", AgentErrorText("did_unresolved"));
                    did = discovered.Did;
                }
                if (name.Length == 0)
                    name = AgentDiscovery.DefaultAgentName(origin, discovered?.Name);
                var (agent, error) = agents.AddAgent(name, origin, did, discovered?.LegacyV1 ?? false);
                if (agent is null)
                {
                    if (error == "storage_error")
                        return Problem(http, 503, "unavailable", AgentErrorText(error));
                    var status = error switch
                    {
                        "agent_exists" or "did_exists" => 409,
                        _ => 422
                    };
                    return Problem(http, status, error ?? "invalid_agent", AgentErrorText(error));
                }
                journal.Write(http, AuditEvent.AgentTrusted, Owner(http).Subject);
                return Results.Json(DirectoryState());
            });

            group.MapPost("/agents/settings", (HttpContext http, AgentAutoTrustInput input, Journal journal,
                PublicAgentDirectory agents) =>
            {
                if (!agents.SetAutoTrust(input.AutoTrust))
                    return Problem(http, 503, "unavailable", AgentErrorText("storage_error"));
                journal.Write(http, AuditEvent.AgentPolicyChanged, Owner(http).Subject);
                return Results.Json(DirectoryState());
            });

            group.MapPost("/agents/remove", (HttpContext http, AgentUrlInput input, Journal journal,
                PublicAgentDirectory agents) =>
            {
                if (!agents.TryRemoveAgent(input.Url, out var removeError))
                {
                    if (removeError == "storage_error")
                        return Problem(http, 503, "unavailable", AgentErrorText(removeError));
                    return Problem(http, 404, "agent_not_found", "Агент не найден среди добавленных через кабинет.");
                }
                journal.Write(http, AuditEvent.AgentRemoved, Owner(http).Subject);
                return Results.Json(DirectoryState());
            });

            group.MapPost("/agents/requests/dismiss", (HttpContext http, AgentUrlInput input, PublicAgentDirectory agents) =>
            {
                agents.DismissRequest(input.Url);
                return Results.Json(DirectoryState());
            });
        }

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

    private static string AgentErrorText(string? code) => code switch
    {
        "invalid_name" => "Укажите имя агента длиной до 200 символов.",
        "invalid_agent" => "Укажите HTTPS-адрес агента без пути и параметров.",
        "invalid_did" => "Укажите корректный DID агента did:cybercore:...",
        "did_unresolved" => "Не удалось автоматически получить DID агента. Проверьте HTTPS-адрес и доступность агента.",
        "agent_exists" => "Агент с таким адресом уже подключён.",
        "did_exists" => "Агент с таким DID уже подключён.",
        "limit_reached" => "Достигнут предел дополнительных агентов.",
        "not_public" => "Подключение агентов доступно только в публичном кабинете.",
        "storage_error" => "Не удалось сохранить реестр агентов.",
        _ => "Не удалось добавить агента."
    };

    private static bool IsMinimal(RagHealthResult? health) =>
        string.Equals(health?.Mode, "minimal", StringComparison.OrdinalIgnoreCase);

    private static object BuildModels(AccountService service, RagSettings rag, RagHealthResult? health)
    {
        var config = service.GetRagConfig();
        var keyStatus = service.GetLlmKeyStatus();
        var minimal = IsMinimal(health);
        var generationReady = rag.Enabled && health?.Generation == true;
        var embeddingReady = rag.Enabled && !minimal && health?.Embedding == true;
        var rerankerReady = rag.Enabled && !minimal && health?.Reranker == true;
        var provider = keyStatus.Configured ? keyStatus.Provider : config.Provider;
        var model = keyStatus.Configured ? keyStatus.Model : config.GenerationModel;
        var status = !rag.Enabled ? "disabled"
            : minimal ? (generationReady ? "ok" : "down")
            : embeddingReady && rerankerReady ? "ok"
            : embeddingReady || rerankerReady ? "degraded" : "down";
        return new
        {
            checkedAt = DateTimeOffset.UtcNow,
            status,
            mode = minimal ? "minimal" : "full",
            embedding = new
            {
                role = "embedding",
                model = health?.EmbeddingModel.Model ?? config.EmbeddingModel,
                ready = embeddingReady,
                active = !minimal,
                dimensions = health?.EmbeddingModel.Dimensions,
                source = health?.EmbeddingModel.Source ?? "local"
            },
            reranker = new
            {
                role = "reranker",
                model = health?.RerankerModel.Model ?? "bge-reranker-v2-m3",
                ready = rerankerReady,
                active = !minimal,
                dimensions = (int?)null,
                source = health?.RerankerModel.Source ?? "local"
            },
            generation = new
            {
                provider,
                model,
                external = provider != "local",
                keyConfigured = keyStatus.Configured,
                ready = minimal ? generationReady : (bool?)null
            }
        };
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

internal sealed record AgentTrustInput(string? Name, string? Url, string? Did);
internal sealed record AgentAutoTrustInput(bool AutoTrust);
internal sealed record AgentUrlInput(string? Url);
