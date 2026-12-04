using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using Tms.Shared.Abstractions.Exceptions;
using Tms.Shared.Infrastructure.Auth;
using Tms.Shared.Infrastructure.Tenancy;

namespace Tms.Shared.Infrastructure.Platform;

public sealed record PlatformLoginRequest(string? Email, string? Password);
public sealed record PlatformMeDto(Guid Id, string Email, string DisplayName, DateTimeOffset? LastLoginAt, string? TenantHostSuffix, bool DemoResetEnabled);
public sealed record PlatformLoginResponse(PlatformMeDto Admin, string AntiforgeryToken);
public sealed record PlatformAntiforgeryResponse(string Token, string HeaderName);

/// <summary>
/// Platform admin API for the admin app (/api/platform/*): served only on Platform:AdminHosts, outside tenant resolution,
/// authenticated by the platform cookie. The script-facing key-based /platform/* endpoints live in <see cref="PlatformEndpoints"/>.
/// </summary>
public static class PlatformAdminEndpoints
{
    public static void MapPlatformAdminEndpoints(this IEndpointRouteBuilder app)
    {
        var auth = app.MapGroup("/api/platform/auth").WithTags("Platform admin")
            .ProducesProblem(400).ProducesProblem(401).ProducesProblem(404).ProducesProblem(422);

        auth.MapGet("/antiforgery", (HttpContext http) =>
                TypedResults.Ok(new PlatformAntiforgeryResponse(AuthSetup.IssueAntiforgeryToken(http), AuthSetup.AntiforgeryHeader)))
            .WithName("getPlatformAntiforgeryToken").WithSummary("Issue an antiforgery token for the admin app (send it as X-XSRF-TOKEN on writes)")
            .AllowAnonymous();

        auth.MapPost("/login", async (PlatformLoginRequest req, HttpContext http, PlatformAdminStore admins, IOptions<PlatformOptions> options, CancellationToken ct) =>
            {
                var admin = await admins.VerifyAsync(req.Email ?? "", req.Password ?? "", ct) ?? throw new PlatformLoginFailed();
                var principal = PlatformAuth.Principal(admin);
                await http.SignInAsync(PlatformAuth.Scheme, principal);
                http.User = principal;
                return TypedResults.Ok(new PlatformLoginResponse(Me(admin, options.Value), AuthSetup.IssueAntiforgeryToken(http)));
            })
            .WithName("platformLogin")
            .WithSummary("Platform admin sign-in (sets the tms_platform cookie). Rate-limited per client; locks the account after repeated failures")
            .AllowAnonymous().RequireRateLimiting("login").ProducesProblem(423).ProducesProblem(429);

        auth.MapPost("/logout", async (HttpContext http) =>
            {
                await http.SignOutAsync(PlatformAuth.Scheme);
                http.User = new ClaimsPrincipal(new ClaimsIdentity());
                return TypedResults.Ok(new PlatformAntiforgeryResponse(AuthSetup.IssueAntiforgeryToken(http), AuthSetup.AntiforgeryHeader));
            })
            .WithName("platformLogout").WithSummary("Platform admin sign-out").AllowAnonymous();

        auth.MapGet("/me", async (HttpContext http, PlatformAdminStore admins, IOptions<PlatformOptions> options, CancellationToken ct) =>
                TypedResults.Ok(Me(await CurrentAsync(http, admins, ct), options.Value)))
            .WithName("getPlatformMe").WithSummary("The signed-in platform admin and platform settings the admin app needs")
            .RequireAuthorization(PlatformAuth.Policy);

        auth.MapPost("/password", async (ChangePlatformPasswordRequest req, HttpContext http, PlatformAdminStore admins, CancellationToken ct) =>
            {
                var admin = await admins.ChangePasswordAsync((await CurrentAsync(http, admins, ct)).Id, req, ct);
                // New security stamp: other sessions are signed out; this one gets a fresh cookie.
                await http.SignInAsync(PlatformAuth.Scheme, PlatformAuth.Principal(admin));
                return TypedResults.NoContent();
            })
            .WithName("changePlatformPassword").WithSummary("Change your own password (signs out your other sessions)")
            .RequireAuthorization(PlatformAuth.Policy);

        var tenants = app.MapGroup("/api/platform/tenants").WithTags("Platform admin").RequireAuthorization(PlatformAuth.Policy)
            .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409).ProducesProblem(422);
        tenants.MapGet("/", async (PlatformTenantService s, CancellationToken ct) => TypedResults.Ok(await s.ListAsync(ct)))
            .WithName("listPlatformAdminTenants").WithSummary("All companies with hosts, status and user counts");
        tenants.MapGet("/{key}", async (string key, PlatformTenantService s, CancellationToken ct) => TypedResults.Ok(await s.GetAsync(key, ct)))
            .WithName("getPlatformAdminTenant");
        tenants.MapPost("/", async (CreateTenantByAdminRequest req, PlatformTenantService s, CancellationToken ct) =>
            {
                var t = await s.CreateAsync(req, ct);
                return TypedResults.Created($"/api/platform/tenants/{t.Key}", t);
            })
            .WithName("createPlatformAdminTenant")
            .WithSummary("Create a company: database, runtime role, migrations, hosts (default {key}.{suffix} and {key}-driver.{suffix}) and its first admin (role manager)");
        tenants.MapPatch("/{key}", async (string key, UpdateTenantRequest req, PlatformTenantService s, CancellationToken ct) =>
                TypedResults.Ok(await s.UpdateAsync(key, req, ct)))
            .WithName("updatePlatformAdminTenant").WithSummary("Rename a company and/or replace its host list (omitted fields stay unchanged)");
        tenants.MapPost("/{key}/deactivate", async (string key, PlatformTenantService s, CancellationToken ct) =>
                TypedResults.Ok(await s.SetActiveAsync(key, false, ct)))
            .WithName("deactivatePlatformAdminTenant")
            .WithSummary("Deactivate a company: its hosts answer 403 tenant_deactivated and nobody can sign in; data is kept (idempotent)");
        tenants.MapPost("/{key}/activate", async (string key, PlatformTenantService s, CancellationToken ct) =>
                TypedResults.Ok(await s.SetActiveAsync(key, true, ct)))
            .WithName("activatePlatformAdminTenant").WithSummary("Activate a company again (applies pending migrations first; idempotent)");

        var admins = app.MapGroup("/api/platform/admins").WithTags("Platform admin").RequireAuthorization(PlatformAuth.Policy)
            .ProducesProblem(400).ProducesProblem(401).ProducesProblem(404).ProducesProblem(409).ProducesProblem(422);
        admins.MapGet("/", async (PlatformAdminStore s, CancellationToken ct) => TypedResults.Ok(await s.ListAsync(ct)))
            .WithName("listPlatformAdmins");
        admins.MapPost("/", async (CreatePlatformAdminRequest req, HttpContext http, PlatformAdminStore s, CancellationToken ct) =>
            {
                var a = await s.CreateAsync(req, http.User.FindFirstValue(ClaimTypes.Email), ct);
                return TypedResults.Created($"/api/platform/admins/{a.Id}", a);
            })
            .WithName("createPlatformAdmin");

        app.MapPost("/api/platform/demo/reset", async (TenantProvisioner provisioner, IOptions<PlatformOptions> options, CancellationToken ct) =>
            {
                if (!options.Value.AllowDemoReset) throw new NotFoundException("demoReset", "disabled");
                var watch = System.Diagnostics.Stopwatch.StartNew();
                var tenant = await provisioner.ResetDemoAsync(ct);
                return TypedResults.Ok(new DemoResetResponse(tenant.Key, tenant.DatabaseName, Seed.Demo.Today, DateTimeOffset.UtcNow, watch.ElapsedMilliseconds));
            })
            .WithTags("Platform admin").WithName("platformAdminResetDemo")
            .WithSummary("Drop, migrate and reseed the demo company (404 unless Platform:AllowDemoReset)")
            .RequireAuthorization(PlatformAuth.Policy).ProducesProblem(401).ProducesProblem(404).ProducesProblem(409);

        // Caddy on-demand TLS "ask" endpoint: internal only (Caddy never routes /platform/* publicly), no auth, cheap (cached lookups).
        app.MapGet("/platform/tls/allowed", async Task<Results<Ok<TlsAllowedResponse>, NotFound>> (string? domain, PlatformTenantService s, CancellationToken ct) =>
                await s.TlsAllowedAsync(domain, ct) ? TypedResults.Ok(new TlsAllowedResponse(true)) : TypedResults.NotFound())
            .WithTags("Platform").WithName("tlsAllowed")
            .WithSummary("Caddy on-demand TLS ask: 200 for an admin host, a demo host or a host of an active company; 404 otherwise")
            .AllowAnonymous();
    }

    private static async Task<PlatformAdmin> CurrentAsync(HttpContext http, PlatformAdminStore admins, CancellationToken ct)
    {
        var id = Guid.Parse(http.User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        return await admins.FindAsync(id, ct) ?? throw new NotFoundException("platformAdmin", id);
    }

    private static PlatformMeDto Me(PlatformAdmin a, PlatformOptions o) =>
        new(a.Id, a.Email, a.DisplayName, a.LastLoginAt, string.IsNullOrWhiteSpace(o.TenantHostSuffix) ? null : o.TenantHostSuffix.Trim('.'), o.AllowDemoReset);

    private sealed class PlatformLoginFailed() : TmsException("invalid_credentials", "Wrong e-mail or password.", 401);
}
