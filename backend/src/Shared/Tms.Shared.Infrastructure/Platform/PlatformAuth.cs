using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Tms.Shared.Infrastructure.Platform;

/// <summary>
/// Platform admin authentication: its own cookie scheme, used only for /api/platform/* (selected by path in the default
/// policy scheme). Company cookies are never read there, and this cookie is never read by company APIs.
/// </summary>
public static class PlatformAuth
{
    public const string Scheme = "platform";
    public const string Cookie = "tms_platform";
    public const string Policy = "platform.admin";
    public const string AdminClaim = "tms:platform-admin";
    public const string StampClaim = "tms:stamp";
    public const string PathPrefix = "/api/platform";

    public static bool IsPlatformPath(HttpContext http) => http.Request.Path.StartsWithSegments(PathPrefix);

    public static AuthenticationBuilder AddPlatformCookie(this AuthenticationBuilder auth, Func<HttpContext, int, string, string, Task> writeProblem) =>
        auth.AddCookie(Scheme, o =>
        {
            o.Cookie.Name = Cookie;
            o.Cookie.HttpOnly = true;
            o.Cookie.SameSite = SameSiteMode.Strict;
            o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
            o.Cookie.Path = "/";
            o.ExpireTimeSpan = TimeSpan.FromHours(12);
            o.SlidingExpiration = true;
            o.Events.OnRedirectToLogin = ctx => writeProblem(ctx.HttpContext, 401, "unauthenticated", "Sign in first.");
            o.Events.OnRedirectToAccessDenied = ctx => writeProblem(ctx.HttpContext, 403, "forbidden", "You do not have the permission for this action.");
            // The admin must still exist and the session must predate no password change (security stamp).
            o.Events.OnValidatePrincipal = async ctx =>
            {
                var idText = ctx.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
                var stamp = ctx.Principal?.FindFirstValue(StampClaim);
                var ok = ctx.Principal?.HasClaim(AdminClaim, "true") == true && Guid.TryParse(idText, out var id) &&
                         await ctx.HttpContext.RequestServices.GetRequiredService<PlatformAdminStore>().FindAsync(id, ctx.HttpContext.RequestAborted) is { } admin &&
                         admin.SecurityStamp == stamp;
                if (!ok)
                {
                    ctx.RejectPrincipal();
                    await ctx.HttpContext.SignOutAsync(Scheme);
                }
            };
        });

    public static ClaimsPrincipal Principal(PlatformAdmin admin) => new(new ClaimsIdentity(
    [
        new Claim(ClaimTypes.NameIdentifier, admin.Id.ToString()),
        new Claim(ClaimTypes.Email, admin.Email),
        new Claim(Auth.TmsClaims.DisplayName, admin.DisplayName),
        new Claim(AdminClaim, "true"),
        new Claim(StampClaim, admin.SecurityStamp),
    ], Scheme));
}
