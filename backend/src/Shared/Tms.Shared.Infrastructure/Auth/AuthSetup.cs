using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Tms.Shared.Abstractions.Auth;
using Tms.Shared.Abstractions.Tenancy;
using Tms.Shared.Infrastructure.Platform;

namespace Tms.Shared.Infrastructure.Auth;

public static class TmsClaims
{
    public const string Tenant = "tms:tenant";
    public const string DisplayName = "tms:name";
}

public static class AuthSetup
{
    public const string AntiforgeryHeader = "X-XSRF-TOKEN";
    public const string AntiforgeryCookieForJs = "XSRF-TOKEN";
    public const string DefaultScheme = "tms";

    public static IServiceCollection AddTmsAuth(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, HttpCurrentUser>();

        // Default "tms" policy scheme: /api/platform/* uses the platform admin cookie, everything else the company cookie.
        services.AddAuthentication(DefaultScheme)
            .AddPolicyScheme(DefaultScheme, "Company or platform", o => o.ForwardDefaultSelector = http =>
                Platform.PlatformAuth.IsPlatformPath(http) ? Platform.PlatformAuth.Scheme : CookieAuthenticationDefaults.AuthenticationScheme)
            .AddPlatformCookie(WriteProblem)
            .AddCookie(CookieAuthenticationDefaults.AuthenticationScheme, o =>
            {
                o.Cookie.Name = "tms_session";
                o.Cookie.HttpOnly = true;
                o.Cookie.SameSite = SameSiteMode.Lax;
                o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
                // Host-only cookie: no Domain, so it is bound to the tenant host.
                o.ExpireTimeSpan = TimeSpan.FromHours(12);
                o.SlidingExpiration = true;
                o.Events.OnRedirectToLogin = ctx => WriteProblem(ctx.HttpContext, 401, "unauthenticated", "Sign in first.");
                o.Events.OnRedirectToAccessDenied = ctx => WriteProblem(ctx.HttpContext, 403, "forbidden",
                    "You do not have the permission for this action.");
                o.Events.OnValidatePrincipal = async ctx =>
                {
                    var tenant = ctx.HttpContext.RequestServices.GetRequiredService<ITenantContext>();
                    var claim = ctx.Principal?.FindFirstValue(TmsClaims.Tenant);
                    if (!tenant.IsResolved || claim != tenant.TenantKey)
                    {
                        ctx.RejectPrincipal();
                        await ctx.HttpContext.SignOutAsyncSafe();
                    }
                };
            });

        services.AddAuthorization(o =>
        {
            // Company policies only accept the company cookie; the platform policy only the platform cookie.
            foreach (var (policy, roles) in Policies.RolesByPolicy)
                o.AddPolicy(policy, p => p.AddAuthenticationSchemes(CookieAuthenticationDefaults.AuthenticationScheme).RequireAuthenticatedUser().RequireRole(roles));
            o.AddPolicy(Platform.PlatformAuth.Policy, p => p.AddAuthenticationSchemes(Platform.PlatformAuth.Scheme)
                .RequireAuthenticatedUser().RequireClaim(Platform.PlatformAuth.AdminClaim, "true"));
        });

        services.AddAntiforgery(o =>
        {
            o.HeaderName = AntiforgeryHeader;
            o.Cookie.Name = "tms_af";
            o.Cookie.SameSite = SameSiteMode.Lax;
            o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        });
        return services;
    }

    private static Task SignOutAsyncSafe(this HttpContext ctx) =>
        Microsoft.AspNetCore.Authentication.AuthenticationHttpContextExtensions.SignOutAsync(ctx, CookieAuthenticationDefaults.AuthenticationScheme);

    internal static async Task WriteProblem(HttpContext http, int status, string code, string detail)
    {
        http.Response.StatusCode = status;
        var problems = http.RequestServices.GetRequiredService<IProblemDetailsService>();
        await problems.WriteAsync(new ProblemDetailsContext
        {
            HttpContext = http,
            ProblemDetails = new ProblemDetails
            {
                Status = status,
                Title = status == 401 ? "Unauthorized" : "Forbidden",
                Detail = detail,
                Extensions = { ["code"] = code },
            },
        });
    }

    /// <summary>Issues a fresh antiforgery token for the current principal and exposes it in a JS-readable cookie.</summary>
    public static string IssueAntiforgeryToken(HttpContext http)
    {
        var af = http.RequestServices.GetRequiredService<IAntiforgery>();
        var tokens = af.GetAndStoreTokens(http);
        http.Response.Cookies.Append(AntiforgeryCookieForJs, tokens.RequestToken!, new CookieOptions
        {
            HttpOnly = false,
            SameSite = SameSiteMode.Lax,
            Secure = http.Request.IsHttps,
            Path = "/",
        });
        return tokens.RequestToken!;
    }
}

/// <summary>Validates the antiforgery token (header X-XSRF-TOKEN) on unsafe /api requests.</summary>
public sealed class AntiforgeryValidationMiddleware(RequestDelegate next, IConfiguration configuration)
{
    private static readonly HashSet<string> Unsafe = ["POST", "PUT", "PATCH", "DELETE"];
    private readonly bool _enabled = configuration.GetValue("Security:Antiforgery:Enabled", true);

    public async Task InvokeAsync(HttpContext context, IAntiforgery antiforgery, IProblemDetailsService problems)
    {
        if (_enabled && Unsafe.Contains(context.Request.Method) && context.Request.Path.StartsWithSegments("/api"))
        {
            try
            {
                await antiforgery.ValidateRequestAsync(context);
            }
            catch (AntiforgeryValidationException)
            {
                context.Response.StatusCode = 400;
                await problems.WriteAsync(new ProblemDetailsContext
                {
                    HttpContext = context,
                    ProblemDetails = new ProblemDetails
                    {
                        Status = 400,
                        Title = "Bad request",
                        Detail = $"Send the token from GET {(Platform.PlatformAuth.IsPlatformPath(context) ? "/api/platform/auth/antiforgery" : "/api/auth/antiforgery")} in the {AuthSetup.AntiforgeryHeader} header.",
                        Extensions = { ["code"] = "antiforgery_invalid" },
                    },
                });
                return;
            }
        }
        await next(context);
    }
}

public sealed class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    private ClaimsPrincipal? Principal => accessor.HttpContext?.User;
    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated == true;
    public Guid Id => Guid.TryParse(Principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : Guid.Empty;
    public string Name => Principal?.FindFirstValue(TmsClaims.DisplayName) ?? (IsAuthenticated ? "?" : "system");
    public IReadOnlyList<string> Roles => Principal?.FindAll(ClaimTypes.Role).Select(c => c.Value).ToList() ?? [];
    public bool IsInRole(string role) => Principal?.IsInRole(role) == true;
}
