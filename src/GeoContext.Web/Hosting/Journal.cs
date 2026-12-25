using System.Diagnostics;
using System.Reflection;
using GeoContext;

internal sealed class Journal(AuditStore audit, ILogger<Journal> logger)
{
    internal static readonly string Version = typeof(Viewer).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];

    internal void Write(HttpContext ctx, AuditEvent code, string? subject = null)
    {
        var trace = ctx.TraceIdentifier;
        audit.Record(code, trace, subject);
        logger.LogInformation(new EventId((int)code, code.ToString()),
            "{Action} {CorrelationId} {Version}", code, trace, Version);
    }

    internal void WriteSystem(AuditEvent code)
    {
        var trace = Guid.NewGuid().ToString("N");
        audit.Record(code, trace, null);
        logger.LogInformation(new EventId((int)code, code.ToString()),
            "{Action} {CorrelationId} {Version}", code, trace, Version);
    }

    internal static async Task Observe(HttpContext ctx, RequestDelegate next)
    {
        var log = ctx.RequestServices.GetRequiredService<ILogger<Journal>>();
        var started = Stopwatch.GetTimestamp();
        // Входящие заголовки трассировки не используются как идентификаторы журнала.
        ctx.TraceIdentifier = Guid.NewGuid().ToString("N");
        ctx.Response.Headers["X-Correlation-ID"] = ctx.TraceIdentifier;
        try
        {
            await next(ctx);
            if (ctx.Response.StatusCode is 400 or 413 or 415)
                ctx.RequestServices.GetRequiredService<Journal>().Write(ctx, AuditEvent.BadRequest);
        }
        catch (OperationCanceledException) when (ctx.RequestAborted.IsCancellationRequested)
        {
            ctx.Abort();
        }
        catch (Exception ex)
        {
            // Сообщение исключения может содержать URL, SQL или фрагменты запроса.
            log.LogError(1500, "Failure {ErrorType} {CorrelationId} {Version}",
                ex.GetType().Name, ctx.TraceIdentifier, Version);
            if (ctx.Response.HasStarted) { ctx.Abort(); return; }
            ctx.Response.Clear();
            ctx.Response.StatusCode = 500;
            ctx.Response.Headers.CacheControl = "no-store";
            await ctx.Response.WriteAsJsonAsync(new { error = "Ошибка сервиса", correlationId = ctx.TraceIdentifier });
        }
        finally
        {
            if (ctx.Request.Path != "/health")
                log.LogInformation(1002, "Request {Status} {DurationMs} {CorrelationId} {Version}",
                    ctx.Response.StatusCode, Stopwatch.GetElapsedTime(started).TotalMilliseconds, ctx.TraceIdentifier, Version);
        }
    }
}
