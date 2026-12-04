using System.Diagnostics;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;
using Tms.Shared.Abstractions.Exceptions;

namespace Tms.Shared.Infrastructure.Web;

/// <summary>Maps exceptions to RFC 7807 ProblemDetails; every problem carries requestId, code and params (English detail).</summary>
public sealed class TmsExceptionHandler(IProblemDetailsService problems, ILogger<TmsExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext http, Exception exception, CancellationToken ct)
    {
        var problem = Map(exception);
        if (problem.Status >= 500) logger.LogError(exception, "Unhandled error");
        else logger.LogInformation("Request failed: {Status} {Code} {Message}", problem.Status, problem.Extensions["code"], exception.Message);
        http.Response.StatusCode = problem.Status ?? 500;
        return await problems.TryWriteAsync(new ProblemDetailsContext { HttpContext = http, ProblemDetails = problem, Exception = exception });
    }

    public static ProblemDetails Map(Exception exception)
    {
        switch (exception)
        {
            case ValidationException v:
            {
                var p = Problem(422, "Business rule violated", v.Message, v.Code, v.Extensions, v.Params);
                if (v.Errors.Count > 0) p.Extensions["errors"] = v.Errors;
                return p;
            }
            case TmsException t:
                return Problem(t.StatusCode, t.StatusCode switch
                {
                    401 => "Unauthorized",
                    423 => "Locked",
                    404 => "Not found",
                    409 => "Conflict",
                    403 => "Forbidden",
                    _ => "Error",
                }, t.Message, t.Code, t.Extensions, t.Params);
            case DbUpdateConcurrencyException:
                return Problem(409, "Conflict",
                    "The record was changed by someone else in the meantime. Reload and compare.", "concurrency_conflict");
            case DbUpdateException { InnerException: PostgresException pg }:
                return MapPostgres(pg);
            case PostgresException pg:
                return MapPostgres(pg);
            case BadHttpRequestException bad:
                return Problem(bad.StatusCode, "Bad request", bad.Message, "bad_request");
            case System.Text.Json.JsonException json:
                return Problem(400, "Invalid JSON", json.Message, "invalid_json");
            default:
                return Problem(500, "Server error", "An unexpected error occurred. Send the request ID to support.", "server_error");
        }
    }

    private static ProblemDetails MapPostgres(PostgresException pg) => pg.SqlState switch
    {
        PostgresErrorCodes.ExclusionViolation => Problem(409, "Conflict",
            "The resource is already reserved for that period.", "reservation_overlap",
            new Dictionary<string, object?> { ["constraint"] = pg.ConstraintName }),
        PostgresErrorCodes.UniqueViolation => Problem(409, "Conflict",
            "A record with the same key already exists.", "duplicate",
            new Dictionary<string, object?> { ["constraint"] = pg.ConstraintName }),
        PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected => Problem(409, "Conflict",
            "Concurrent change. Try again.", "concurrency_conflict"),
        PostgresErrorCodes.ForeignKeyViolation => Problem(422, "Business rule violated",
            "A related record does not exist.", "foreign_key", new Dictionary<string, object?> { ["constraint"] = pg.ConstraintName }),
        _ => Problem(500, "Server error", "Database error.", "database_error"),
    };

    private static ProblemDetails Problem(int status, string title, string detail, string code, IDictionary<string, object?>? ext = null,
        IReadOnlyDictionary<string, string>? parameters = null)
    {
        var p = new ProblemDetails { Status = status, Title = title, Detail = detail };
        p.Extensions["code"] = code;
        p.Extensions["params"] = parameters ?? new Dictionary<string, string>();
        if (ext is not null)
            foreach (var (k, v) in ext) p.Extensions[k] = v;
        return p;
    }

    /// <summary>ProblemDetails customization: requestId + traceId on every problem response.</summary>
    public static void Customize(ProblemDetailsContext ctx)
    {
        ctx.ProblemDetails.Extensions["requestId"] = ctx.HttpContext.TraceIdentifier;
        ctx.ProblemDetails.Extensions["traceId"] = Activity.Current?.Id ?? ctx.HttpContext.TraceIdentifier;
        ctx.ProblemDetails.Instance ??= ctx.HttpContext.Request.Path;
        if (!ctx.ProblemDetails.Extensions.ContainsKey("params"))
            ctx.ProblemDetails.Extensions["params"] = new Dictionary<string, string>();
        if (!ctx.ProblemDetails.Extensions.ContainsKey("code"))
            ctx.ProblemDetails.Extensions["code"] = ctx.ProblemDetails.Status switch
            {
                400 => "bad_request",
                401 => "unauthenticated",
                403 => "forbidden",
                404 => "not_found",
                405 => "method_not_allowed",
                _ => "error",
            };
    }
}

/// <summary>Echoes the request id as X-Request-Id on every response; marks /api responses as not cacheable.</summary>
public sealed class RequestIdMiddleware(RequestDelegate next)
{
    public Task InvokeAsync(HttpContext context)
    {
        context.Response.OnStarting(() =>
        {
            context.Response.Headers["X-Request-Id"] = context.TraceIdentifier;
            // API data is per user and changes constantly: never let browsers or proxies cache it.
            if (context.Request.Path.StartsWithSegments("/api") && !context.Response.Headers.ContainsKey("Cache-Control"))
                context.Response.Headers.CacheControl = "no-store";
            return Task.CompletedTask;
        });
        return next(context);
    }
}
