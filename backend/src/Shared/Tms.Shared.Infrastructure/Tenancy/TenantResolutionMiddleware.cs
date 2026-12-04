using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Tms.Shared.Infrastructure.Tenancy;

/// <summary>Resolves the tenant from the Host header (tenant_domains). Unknown host = 404. Never from the request body or a header.</summary>
public sealed class TenantResolutionMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, PlatformStore platform, TenantContext tenantContext, IProblemDetailsService problems)
    {
        if (!context.Request.Path.StartsWithSegments("/api"))
        {
            await next(context);
            return;
        }

        var tenant = await platform.FindByHostAsync(context.Request.Host.Host, context.RequestAborted);
        if (tenant is null)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            await problems.WriteAsync(new ProblemDetailsContext
            {
                HttpContext = context,
                ProblemDetails = new ProblemDetails
                {
                    Status = 404,
                    Title = "Not found",
                    Detail = "This host does not belong to any company.",
                    Extensions = { ["code"] = "unknown_tenant" },
                },
            });
            return;
        }

        tenantContext.Set(tenant);
        await next(context);
    }
}
