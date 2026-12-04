using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Tms.Shared.Infrastructure.Platform;

namespace Tms.Shared.Infrastructure.Tenancy;

/// <summary>
/// Resolves the tenant from the Host header (tenant_domains). Unknown host = 404, deactivated company = 403. Never from the
/// request body or a header. /api/platform/* is not a tenant API: it is served only on Platform:AdminHosts (404 elsewhere).
/// </summary>
public sealed class TenantResolutionMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, PlatformStore platform, TenantContext tenantContext, IProblemDetailsService problems,
        IOptions<PlatformOptions> platformOptions)
    {
        if (!context.Request.Path.StartsWithSegments("/api"))
        {
            await next(context);
            return;
        }

        if (PlatformAuth.IsPlatformPath(context))
        {
            if (platformOptions.Value.IsAdminHost(context.Request.Host.Host)) await next(context);
            else await WriteAsync(context, problems, 404, "Not found", "The platform admin API is not served on this host.", "not_found",
                new Dictionary<string, string> { ["entity"] = "route" });
            return;
        }

        var tenant = await platform.FindByHostAsync(context.Request.Host.Host, context.RequestAborted);
        if (tenant is null)
        {
            await WriteAsync(context, problems, 404, "Not found", "This host does not belong to any company.", "unknown_tenant", []);
            return;
        }
        if (!tenant.IsActive)
        {
            await WriteAsync(context, problems, 403, "Forbidden", $"The company {tenant.Name} is deactivated.", "tenant_deactivated",
                new Dictionary<string, string> { ["tenant"] = tenant.Name });
            return;
        }

        tenantContext.Set(tenant);
        await next(context);
    }

    private static async Task WriteAsync(HttpContext context, IProblemDetailsService problems, int status, string title, string detail, string code,
        Dictionary<string, string> parameters)
    {
        context.Response.StatusCode = status;
        await problems.WriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            ProblemDetails = new ProblemDetails
            {
                Status = status, Title = title, Detail = detail,
                Extensions = { ["code"] = code, ["params"] = parameters },
            },
        });
    }
}
