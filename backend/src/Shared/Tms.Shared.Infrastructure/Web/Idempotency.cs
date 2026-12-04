using System.Security.Cryptography;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Npgsql;
using Tms.Shared.Abstractions.Auth;
using Tms.Shared.Infrastructure.Data;
using Tms.Shared.Abstractions.Tenancy;

namespace Tms.Shared.Infrastructure.Web;

/// <summary>Endpoint metadata: Idempotency-Key is required (driver writes) or optional.</summary>
public sealed record IdempotencyMetadata(bool Required);

public static class IdempotencyExtensions
{
    public const string HeaderName = "Idempotency-Key";

    public static TBuilder WithIdempotency<TBuilder>(this TBuilder builder, bool required = false) where TBuilder : IEndpointConventionBuilder =>
        builder.WithMetadata(new IdempotencyMetadata(required));
}

/// <summary>
/// Idempotency-Key support: infra.idempotency_requests(actor_id, key, request_hash, status_code, response...).
/// Same key + same request = stored response replayed (header Idempotent-Replayed: true).
/// Same key + different request = 422. Concurrent duplicate = 409. Only 2xx responses are stored; failures can be retried.
/// </summary>
public sealed class IdempotencyMiddleware(RequestDelegate next)
{
    private static readonly HashSet<string> Unsafe = ["POST", "PUT", "PATCH", "DELETE"];

    public async Task InvokeAsync(HttpContext context, ITenantContext tenant, TenantDataSources dataSources, ICurrentUser user, IProblemDetailsService problems)
    {
        var meta = context.GetEndpoint()?.Metadata.GetMetadata<IdempotencyMetadata>();
        var key = context.Request.Headers[IdempotencyExtensions.HeaderName].ToString();
        if (!Unsafe.Contains(context.Request.Method) || !tenant.IsResolved || meta is null)
        {
            await next(context);
            return;
        }
        if (string.IsNullOrWhiteSpace(key))
        {
            if (meta.Required)
            {
                await WriteProblem(context, problems, 400, "idempotency_key_required", "The Idempotency-Key header is required for this action.");
                return;
            }
            await next(context);
            return;
        }
        if (key.Length > 200)
        {
            await WriteProblem(context, problems, 400, "idempotency_key_invalid", "Idempotency-Key is too long (max 200 characters).");
            return;
        }

        context.Request.EnableBuffering();
        string hash;
        using (var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
        {
            sha.AppendData(System.Text.Encoding.UTF8.GetBytes($"{context.Request.Method} {context.Request.Path}{context.Request.QueryString}\n"));
            var buffer = new byte[81920];
            int read;
            while ((read = await context.Request.Body.ReadAsync(buffer, context.RequestAborted)) > 0) sha.AppendData(buffer, 0, read);
            hash = Convert.ToHexString(sha.GetHashAndReset());
            context.Request.Body.Position = 0;
        }

        var actor = user.IsAuthenticated ? user.Id : Guid.Empty;
        var ds = dataSources.Get(tenant.ConnectionString);

        await using (var conn = await ds.OpenConnectionAsync(context.RequestAborted))
        {
            await using var ins = new NpgsqlCommand("""
                INSERT INTO infra.idempotency_requests (actor_id, key, request_hash, created_at)
                VALUES (@a, @k, @h, now()) ON CONFLICT (actor_id, key) DO NOTHING
                """, conn);
            ins.Parameters.AddWithValue("a", actor);
            ins.Parameters.AddWithValue("k", key);
            ins.Parameters.AddWithValue("h", hash);
            if (await ins.ExecuteNonQueryAsync(context.RequestAborted) == 0)
            {
                await using var sel = new NpgsqlCommand("""
                    SELECT request_hash, status_code, content_type, response_body, created_at
                    FROM infra.idempotency_requests WHERE actor_id = @a AND key = @k
                    """, conn);
                sel.Parameters.AddWithValue("a", actor);
                sel.Parameters.AddWithValue("k", key);
                await using var r = await sel.ExecuteReaderAsync(context.RequestAborted);
                if (await r.ReadAsync(context.RequestAborted))
                {
                    if (r.GetString(0) != hash)
                    {
                        await r.DisposeAsync();
                        await WriteProblem(context, problems, 422, "idempotency_key_reused",
                            "The same Idempotency-Key was already used for a different request.");
                        return;
                    }
                    if (r.IsDBNull(1))
                    {
                        await r.DisposeAsync();
                        await WriteProblem(context, problems, 409, "request_in_progress",
                            "The same request is being processed. Check the result in a few seconds.");
                        return;
                    }
                    context.Response.StatusCode = r.GetInt32(1);
                    if (!r.IsDBNull(2)) context.Response.ContentType = r.GetString(2);
                    context.Response.Headers["Idempotent-Replayed"] = "true";
                    if (!r.IsDBNull(3))
                    {
                        var body = (byte[])r[3];
                        await context.Response.Body.WriteAsync(body, context.RequestAborted);
                    }
                    return;
                }
            }
        }

        var original = context.Response.Body;
        await using var capture = new MemoryStream();
        context.Response.Body = capture;
        var success = false;
        try
        {
            await next(context);
            success = context.Response.StatusCode is >= 200 and < 300;
        }
        finally
        {
            context.Response.Body = original;
            await using var conn = await ds.OpenConnectionAsync(CancellationToken.None);
            if (success)
            {
                await using var upd = new NpgsqlCommand("""
                    UPDATE infra.idempotency_requests SET status_code = @s, content_type = @c, response_body = @b, completed_at = now()
                    WHERE actor_id = @a AND key = @k
                    """, conn);
                upd.Parameters.AddWithValue("s", context.Response.StatusCode);
                upd.Parameters.AddWithValue("c", (object?)context.Response.ContentType ?? DBNull.Value);
                upd.Parameters.AddWithValue("b", capture.ToArray());
                upd.Parameters.AddWithValue("a", actor);
                upd.Parameters.AddWithValue("k", key);
                await upd.ExecuteNonQueryAsync(CancellationToken.None);
            }
            else
            {
                await using var del = new NpgsqlCommand("DELETE FROM infra.idempotency_requests WHERE actor_id = @a AND key = @k", conn);
                del.Parameters.AddWithValue("a", actor);
                del.Parameters.AddWithValue("k", key);
                await del.ExecuteNonQueryAsync(CancellationToken.None);
            }
        }
        capture.Position = 0;
        await capture.CopyToAsync(original, context.RequestAborted);
    }

    private static async Task WriteProblem(HttpContext context, IProblemDetailsService problems, int status, string code, string detail)
    {
        context.Response.StatusCode = status;
        await problems.WriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            ProblemDetails = new ProblemDetails
            {
                Status = status,
                Title = status == 409 ? "Conflict" : status == 422 ? "Business rule violated" : "Bad request",
                Detail = detail,
                Extensions = { ["code"] = code },
            },
        });
    }

    public const string Schema = """
        CREATE SCHEMA IF NOT EXISTS infra;
        CREATE TABLE IF NOT EXISTS infra.idempotency_requests (
            actor_id uuid NOT NULL,
            key text NOT NULL,
            request_hash text NOT NULL,
            status_code int NULL,
            content_type text NULL,
            response_body bytea NULL,
            created_at timestamptz NOT NULL,
            completed_at timestamptz NULL,
            PRIMARY KEY (actor_id, key)
        );
        """;
}
