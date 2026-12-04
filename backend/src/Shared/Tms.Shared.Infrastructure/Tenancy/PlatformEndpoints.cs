using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;

namespace Tms.Shared.Infrastructure.Tenancy;

public sealed record PlatformTenantDto(Guid Id, string Key, string Name, string DatabaseName, string? DbRole, IReadOnlyList<string> Hosts);
public sealed record CreatePlatformTenantRequest(string Key, string Name, IReadOnlyList<string> Hosts, TenantAdminInput Admin);
public sealed record DemoResetResponse(string Key, string DatabaseName, DateOnly DemoToday, DateTimeOffset ResetAt, long DurationMs);

/// <summary>
/// Platform administration (outside any tenant): /platform/tenants, protected by the X-Platform-Key header (Platform:AdminKey).
/// Disabled (404) when no key is configured.
/// </summary>
public static class PlatformEndpoints
{
    public const string KeyHeader = "X-Platform-Key";

    public static void MapPlatformEndpoints(this IEndpointRouteBuilder app, IConfiguration configuration)
    {
        Platform.PlatformAdminEndpoints.MapPlatformAdminEndpoints(app);

        var g = app.MapGroup("/platform/tenants").WithTags("Platform")
            .ProducesProblem(400).ProducesProblem(401).ProducesProblem(404).ProducesProblem(409).ProducesProblem(422)
            .AddEndpointFilter(async (ctx, next) =>
            {
                var key = configuration["Platform:AdminKey"];
                if (string.IsNullOrEmpty(key)) return Results.Problem(statusCode: 404, title: "Not found", detail: "Platform API is disabled.",
                    extensions: new Dictionary<string, object?> { ["code"] = "not_found", ["params"] = new Dictionary<string, string>() });
                var given = ctx.HttpContext.Request.Headers[KeyHeader].ToString();
                if (!System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
                        System.Text.Encoding.UTF8.GetBytes(given), System.Text.Encoding.UTF8.GetBytes(key)))
                    return Results.Problem(statusCode: 401, title: "Unauthorized", detail: $"Send the platform key in {KeyHeader}.",
                        extensions: new Dictionary<string, object?> { ["code"] = "platform_key_invalid", ["params"] = new Dictionary<string, string>() });
                return await next(ctx);
            });

        g.MapGet("/", async (PlatformStore store, CancellationToken ct) =>
                TypedResults.Ok((await store.ListWithHostsAsync(ct)).Select(t =>
                    new PlatformTenantDto(t.Tenant.Id, t.Tenant.Key, t.Tenant.Name, t.Tenant.DatabaseName, t.Tenant.DbRole, t.Hosts)).ToList()))
            .WithName("listPlatformTenants").WithSummary("List companies (platform admin)");

        g.MapPost("/", async (CreatePlatformTenantRequest req, TenantProvisioner provisioner, CancellationToken ct) =>
            {
                var t = await provisioner.CreateTenantAsync(new CreateTenantInput(req.Key, req.Name, req.Hosts, req.Admin), ct);
                return TypedResults.Created($"/platform/tenants/{t.Key}",
                    new PlatformTenantDto(t.Id, t.Key, t.Name, t.DatabaseName, t.DbRole, req.Hosts.Select(h => h.ToLowerInvariant()).ToList()));
            })
            .WithName("createPlatformTenant")
            .WithSummary("Create a company: database, runtime role, migrations, domains and the first admin user (role manager)");

        // Development/test only (Platform:AllowDemoReset): drop + migrate + reseed the demo company without restarting the API.
        app.MapPost("/platform/demo/reset", async (TenantProvisioner provisioner, CancellationToken ct) =>
            {
                if (!configuration.GetValue("Platform:AllowDemoReset", false))
                    return Results.Problem(statusCode: 404, title: "Not found", detail: "Demo reset is disabled (Platform:AllowDemoReset).",
                        extensions: new Dictionary<string, object?> { ["code"] = "not_found", ["params"] = new Dictionary<string, string>() });
                var watch = System.Diagnostics.Stopwatch.StartNew();
                var tenant = await provisioner.ResetDemoAsync(ct);
                return Results.Ok(new DemoResetResponse(tenant.Key, tenant.DatabaseName, Seed.Demo.Today, DateTimeOffset.UtcNow, watch.ElapsedMilliseconds));
            })
            .WithTags("Platform").WithName("resetDemoTenant")
            .WithSummary("Development/test only: drop, migrate and reseed the demo company (header X-Platform-Key; enabled by Platform:AllowDemoReset)")
            .Produces<DemoResetResponse>().ProducesProblem(401).ProducesProblem(404).ProducesProblem(409)
            .AddEndpointFilter(async (ctx, next) =>
            {
                var key = configuration["Platform:AdminKey"];
                var given = ctx.HttpContext.Request.Headers[KeyHeader].ToString();
                if (string.IsNullOrEmpty(key) || !System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
                        System.Text.Encoding.UTF8.GetBytes(given), System.Text.Encoding.UTF8.GetBytes(key)))
                    return Results.Problem(statusCode: 401, title: "Unauthorized", detail: $"Send the platform key in {KeyHeader}.",
                        extensions: new Dictionary<string, object?> { ["code"] = "platform_key_invalid", ["params"] = new Dictionary<string, string>() });
                return await next(ctx);
            });
    }
}
