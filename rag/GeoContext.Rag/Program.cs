using System.Text.Json;
using System.Text.Json.Serialization;
using GeoContext.Rag;

var configPath = Environment.GetEnvironmentVariable("RAG_CONFIG");
for (var i = 0; i < args.Length; i++)
    if (args[i] == "--config" && i + 1 < args.Length) configPath = args[i + 1];
var config = RagConfig.Load(configPath);
var app = RagHost.Build(config);
app.Run();

/// <summary>Входные DTO HTTP-контракта /v1.</summary>
public sealed class IngestRequest
{
    /// <summary>Scope-токен.</summary>
    public string? Scope { get; set; }
    /// <summary>Метаданные документа.</summary>
    public DocMeta Doc { get; set; } = new();
    /// <summary>Относительный путь внутри тома оригиналов.</summary>
    public string Path { get; set; } = "";
}

/// <summary>Запрос поиска.</summary>
public sealed class SearchRequestDto
{
    /// <summary>Scope-токен.</summary>
    public string? Scope { get; set; }
    /// <summary>Запрос.</summary>
    public string Query { get; set; } = "";
    /// <summary>Фильтры метаданных.</summary>
    public SearchFilters? Filters { get; set; }
    /// <summary>Число фрагментов.</summary>
    public int TopK { get; set; } = 6;
    /// <summary>Использовать реранкер.</summary>
    public bool Rerank { get; set; } = true;
    /// <summary>Режим.</summary>
    public string Mode { get; set; } = "fast";
}

/// <summary>Запрос генерации.</summary>
public sealed class QueryRequestDto
{
    /// <summary>Scope-токен.</summary>
    public string? Scope { get; set; }
    /// <summary>Вопрос.</summary>
    public string Question { get; set; } = "";
    /// <summary>Режим.</summary>
    public string Mode { get; set; } = "fast";
    /// <summary>Число фрагментов.</summary>
    public int TopK { get; set; } = 6;
    /// <summary>Фильтры.</summary>
    public SearchFilters? Filters { get; set; }
    /// <summary>Потоковый ответ NDJSON.</summary>
    public bool Stream { get; set; }
    /// <summary>Явный поставщик, модель и ключ генерации для запроса.</summary>
    public LlmRequestDto? Llm { get; set; }
}

/// <summary>Явно переданный источник для генерации.</summary>
public sealed class GenerateSourceDto
{
    /// <summary>Адрес версии в scope-токене.</summary>
    public string Address { get; set; } = "";
    /// <summary>Идентификатор документа.</summary>
    public string DocId { get; set; } = "";
    /// <summary>Версия документа.</summary>
    public int Version { get; set; } = 1;
    /// <summary>Имя источника.</summary>
    public string Source { get; set; } = "";
    /// <summary>Заголовок.</summary>
    public string Title { get; set; } = "";
    /// <summary>Раздел.</summary>
    public string Section { get; set; } = "";
    /// <summary>Страница.</summary>
    public int? Page { get; set; }
    /// <summary>Текст фрагмента.</summary>
    public string Text { get; set; } = "";
}

/// <summary>Запрос генерации по явно переданным источникам.</summary>
public sealed class GenerateRequestDto
{
    /// <summary>Scope-токен.</summary>
    public string? Scope { get; set; }
    /// <summary>Вопрос.</summary>
    public string Question { get; set; } = "";
    /// <summary>Режим.</summary>
    public string Mode { get; set; } = "fast";
    /// <summary>Источники генерации.</summary>
    public List<GenerateSourceDto> Sources { get; set; } = [];
    /// <summary>Явный поставщик, модель и ключ генерации для запроса.</summary>
    public LlmRequestDto? Llm { get; set; }
}

/// <summary>Параметры внешнего или локального поставщика генерации.</summary>
public sealed class LlmRequestDto
{
    /// <summary>Идентификатор поставщика: local или openai.</summary>
    public string? Provider { get; set; }
    /// <summary>Модель генерации.</summary>
    public string? Model { get; set; }
    /// <summary>API-ключ внешнего поставщика; не журналируется.</summary>
    public string? ApiKey { get; set; }
}

/// <summary>Сборка HTTP-приложения сервиса RAG.</summary>
public static class RagHost
{
    /// <summary>Сериализация контракта в snake_case.</summary>
    public static readonly JsonSerializerOptions ContractJson = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DictionaryKeyPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never
    };

    /// <summary>Создаёт приложение с эндпоинтами /v1.</summary>
    public static WebApplication Build(RagConfig config, RagService? service = null, string[]? urls = null)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.ConfigureKestrel(k => k.Limits.MaxRequestBodySize = 1024 * 1024);
        if (urls != null) builder.WebHost.UseUrls(urls);
        else builder.WebHost.UseUrls($"http://{config.Service.Host}:{config.Service.Port}");
        builder.Logging.ClearProviders();
        builder.Services.ConfigureHttpJsonOptions(o =>
        {
            o.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower;
            o.SerializerOptions.DictionaryKeyPolicy = JsonNamingPolicy.SnakeCaseLower;
        });
        var rag = service ?? new RagService(config, startWorker: true);
        builder.Services.AddSingleton(rag);
        var app = builder.Build();

        app.Use(async (ctx, next) =>
        {
            try { await next(); }
            catch (RagException e) when (!ctx.Response.HasStarted)
            {
                ctx.Response.StatusCode = e.Status;
                ctx.Response.ContentType = "application/json; charset=utf-8";
                var requestId = ctx.Request.Headers["X-Request-ID"].FirstOrDefault() ?? Guid.NewGuid().ToString("N");
                await ctx.Response.WriteAsync(JsonSerializer.Serialize(new
                {
                    error = new { code = e.Code, message = e.Message, request_id = requestId }
                }, ContractJson));
            }
            catch (Exception) when (!ctx.Response.HasStarted)
            {
                ctx.Response.StatusCode = 500;
                ctx.Response.ContentType = "application/json; charset=utf-8";
                var requestId = ctx.Request.Headers["X-Request-ID"].FirstOrDefault() ?? Guid.NewGuid().ToString("N");
                await ctx.Response.WriteAsync(JsonSerializer.Serialize(new
                {
                    error = new { code = "internal_error", message = "Внутренняя ошибка сервиса", request_id = requestId }
                }, ContractJson));
            }
        });

        static string? Bearer(HttpContext ctx)
        {
            var header = ctx.Request.Headers.Authorization.FirstOrDefault() ?? "";
            return header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? header[7..].Trim() : null;
        }

        app.MapGet("/v1/health", (RagService svc) => Results.Json(svc.Health(), ContractJson));

        app.MapPost("/v1/ingest", (IngestRequest request, RagService svc) =>
        {
            var scope = svc.CheckScope(request.Scope ?? throw new RagException("unauthorized", "Не передан scope-токен", 401));
            var result = svc.EnqueueIngest(scope, request.Doc, request.Path);
            return Results.Json(result, ContractJson, statusCode: 202);
        });

        app.MapGet("/v1/jobs/{jobId}", (string jobId, HttpContext ctx, RagService svc) =>
        {
            var scope = svc.CheckScope(Bearer(ctx) ?? throw new RagException("unauthorized", "Не передан scope-токен", 401));
            return Results.Json(svc.GetJob(scope, jobId), ContractJson);
        });

        app.MapDelete("/v1/documents/{docId}/{version:int}", (string docId, int version, HttpContext ctx, RagService svc) =>
        {
            var scope = svc.CheckScope(Bearer(ctx) ?? throw new RagException("unauthorized", "Не передан scope-токен", 401));
            return Results.Json(svc.DeleteDocument(scope, docId, version), ContractJson);
        });

        app.MapPost("/v1/search", (SearchRequestDto request, RagService svc) =>
        {
            var scope = svc.CheckScope(request.Scope ?? throw new RagException("unauthorized", "Не передан scope-токен", 401));
            return Results.Json(svc.Search(scope, request.Query, request.TopK, request.Filters, request.Rerank, request.Mode),
                ContractJson);
        });

        app.MapPost("/v1/generate", (GenerateRequestDto request, RagService svc) =>
        {
            var scope = svc.CheckScope(request.Scope ?? throw new RagException("unauthorized", "Не передан scope-токен", 401));
            var generation = request.Llm == null ? null :
                new RagGenerationOptions(request.Llm.Provider, request.Llm.Model, request.Llm.ApiKey);
            var sources = request.Sources.Select((source, index) => new SourceMeta
            {
                ChunkId = "source-" + (index + 1),
                Doc = new HitDoc { Id = source.DocId, Version = source.Version, Address = source.Address },
                Source = source.Source, Title = source.Title, Section = source.Section, Page = source.Page,
                Text = source.Text
            }).ToList();
            return Results.Json(svc.Generate(scope, request.Question, request.Mode, sources, generation), ContractJson);
        });

        app.MapPost("/v1/query", async (QueryRequestDto request, HttpContext ctx, RagService svc) =>
        {
            var scope = svc.CheckScope(request.Scope ?? throw new RagException("unauthorized", "Не передан scope-токен", 401));
            var generation = request.Llm == null ? null :
                new RagGenerationOptions(request.Llm.Provider, request.Llm.Model, request.Llm.ApiKey);
            if (!request.Stream)
            {
                var done = svc.Query(scope, request.Question, request.Mode, request.TopK, request.Filters, generation);
                await ctx.Response.WriteAsJsonAsync(done, ContractJson);
                return;
            }
            ctx.Response.ContentType = "application/x-ndjson; charset=utf-8";
            ctx.Response.Headers.CacheControl = "no-store";
            ctx.Response.Headers["X-Accel-Buffering"] = "no";
            foreach (var item in svc.StreamQuery(scope, request.Question, request.Mode, request.TopK, request.Filters, generation))
            {
                object payload = item.Type switch
                {
                    "sources" => new { type = "sources", sources = item.Sources },
                    "token" => new { type = "token", text = item.Text },
                    "done" => new
                    {
                        type = "done", answer = item.Done!.Answer, citations = item.Done.Citations, mode = item.Done.Mode,
                        provider = item.Done.Provider, model = item.Done.Model, index_version = item.Done.IndexVersion,
                        prompt_version = item.Done.PromptVersion, usage = item.Done.Usage, latency_ms = item.Done.LatencyMs
                    },
                    _ => (object)new { type = "error", code = item.Code, message = item.Message }
                };
                await ctx.Response.WriteAsync(JsonSerializer.Serialize(payload, ContractJson) + "\n", ctx.RequestAborted);
                await ctx.Response.Body.FlushAsync(ctx.RequestAborted);
            }
        });

        return app;
    }
}
