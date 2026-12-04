using System.Text.Json;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Tms.Shared.Abstractions.Data;
using Tms.Shared.Abstractions.Kernel;
using Tms.Shared.Abstractions.Modules;
using Tms.Shared.Abstractions.Tenancy;
using Tms.Shared.Infrastructure.Auth;
using Tms.Shared.Infrastructure.Data;
using Tms.Shared.Infrastructure.Messaging;
using Tms.Shared.Infrastructure.Modules;
using Tms.Shared.Infrastructure.Tenancy;
using Tms.Shared.Infrastructure.Web;

namespace Tms.Shared.Infrastructure;

public static class InfrastructureExtensions
{
    public static IServiceCollection AddTmsInfrastructure(this IServiceCollection services, IConfiguration configuration, bool runBackgroundWorkers)
    {
        services.Configure<TenancyOptions>(configuration.GetSection("Tenancy"));
        services.Configure<Platform.PlatformOptions>(configuration.GetSection("Platform"));
        services.AddSingleton<Platform.PlatformAdminStore>();
        services.AddSingleton<Platform.PlatformTenantService>();
        services.AddMemoryCache();
        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton<PlatformStore>();
        services.AddSingleton<TenantDataSources>();
        services.AddScoped<TenantContext>();
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<TenantContext>());
        services.AddScoped<TenantDbSession>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddSingleton<ModuleRegistry>();
        services.AddScoped<IModuleClient, ModuleClient>();
        services.AddSingleton<TenantProvisioner>();
        services.AddSingleton<OutboxProcessor>();
        if (runBackgroundWorkers) services.AddHostedService<OutboxDispatcher>();

        services.Configure<Microsoft.AspNetCore.Http.Json.JsonOptions>(o =>
        {
            o.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;
            o.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
            o.SerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.Never;
        });

        services.AddProblemDetails(o => o.CustomizeProblemDetails = TmsExceptionHandler.Customize);
        services.AddExceptionHandler<TmsExceptionHandler>();
        services.AddTmsAuth(configuration);
        services.AddTmsOpenApi();

        // Login throttling per host + client IP (Security:LoginRateLimit:PermitPerMinute).
        var permit = configuration.GetValue("Security:LoginRateLimit:PermitPerMinute", 10);
        services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.AddPolicy("login", http => RateLimitPartition.GetFixedWindowLimiter(
                $"{http.Request.Host.Host}|{http.Connection.RemoteIpAddress}",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = permit, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
            o.OnRejected = async (ctx, ct) =>
            {
                var retry = ctx.Lease.TryGetMetadata(MetadataName.RetryAfter, out var r) ? (int)r.TotalSeconds : 60;
                ctx.HttpContext.Response.Headers.RetryAfter = retry.ToString(System.Globalization.CultureInfo.InvariantCulture);
                var problems = ctx.HttpContext.RequestServices.GetRequiredService<IProblemDetailsService>();
                await problems.WriteAsync(new ProblemDetailsContext
                {
                    HttpContext = ctx.HttpContext,
                    ProblemDetails = new ProblemDetails
                    {
                        Status = 429, Title = "Too many requests", Detail = "Too many sign-in attempts. Try again later.",
                        Extensions = { ["code"] = "too_many_requests", ["params"] = new Dictionary<string, string> { ["retryAfterSeconds"] = retry.ToString(System.Globalization.CultureInfo.InvariantCulture) } },
                    },
                });
            };
        });
        return services;
    }

    /// <summary>Order: errors → request id → routing → tenant → authN → authZ → antiforgery → idempotency.</summary>
    public static WebApplication UseTmsInfrastructure(this WebApplication app, string corsPolicy)
    {
        app.UseExceptionHandler();
        app.UseStatusCodePages();
        app.UseMiddleware<RequestIdMiddleware>();
        app.UseRouting();
        app.UseMiddleware<EnumQueryNormalizationMiddleware>();
        app.UseCors(corsPolicy);
        app.UseRateLimiter();
        app.UseMiddleware<TenantResolutionMiddleware>();
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseMiddleware<AntiforgeryValidationMiddleware>();
        app.UseMiddleware<IdempotencyMiddleware>();
        return app;
    }
}
