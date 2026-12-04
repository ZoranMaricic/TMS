using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;

namespace Tms.Shared.Infrastructure.Web;

public static class OpenApiSetup
{
    public static IServiceCollection AddTmsOpenApi(this IServiceCollection services)
    {
        services.AddOpenApi("v1", o =>
        {
            o.OpenApiVersion = OpenApiSpecVersion.OpenApi3_0;
            o.AddDocumentTransformer((doc, _, _) =>
            {
                doc.Info = new OpenApiInfo
                {
                    Title = "TMS API",
                    Version = "v1",
                    Description = """
                        TMS (transport management system) — modular monolith API.

                        * Tenant is resolved from the Host header (e.g. `localhost` = demo firm). Unknown host → 404.
                        * Auth: cookie session (`POST /api/auth/login`). Before any POST/PUT/PATCH/DELETE call
                          `GET /api/auth/antiforgery` and send the token in header `X-XSRF-TOKEN`
                          (also readable from cookie `XSRF-TOKEN`). Login/logout return a fresh token.
                        * Money is `{ "amount": "1240.00", "currency": "EUR" }` (decimal string). Times are UTC ISO-8601.
                        * Errors are RFC 7807 ProblemDetails with `code` and `requestId`.
                        * Optimistic concurrency: send `version` from the last read; stale version → 409 `concurrency_conflict`.
                        * `Idempotency-Key` header: replay-safe retries (required on driver writes).
                        """,
                };
                doc.Servers = [];
                return Task.CompletedTask;
            });
            o.AddSchemaTransformer((schema, _, _) =>
            {
                // Enums are serialized as camelCase strings; say so explicitly for client generators.
                if (schema.Enum is { Count: > 0 } && schema.Type is null) schema.Type = JsonSchemaType.String;
                return Task.CompletedTask;
            });
            o.AddOperationTransformer((operation, context, _) =>
            {
                var meta = context.Description.ActionDescriptor.EndpointMetadata.OfType<IdempotencyMetadata>().FirstOrDefault();
                if (meta is not null)
                {
                    operation.Parameters ??= [];
                    operation.Parameters.Add(new OpenApiParameter
                    {
                        Name = IdempotencyExtensions.HeaderName,
                        In = ParameterLocation.Header,
                        Required = meta.Required,
                        Description = "Client-generated unique key (UUID). Retries with the same key replay the first successful response.",
                        Schema = new OpenApiSchema { Type = JsonSchemaType.String },
                    });
                }
                return Task.CompletedTask;
            });
        });
        return services;
    }
}
