using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Tms.Modules.Access.Core.Data;
using Tms.Modules.Access.Core.Services;
using Tms.Shared.Abstractions.Auth;
using Tms.Shared.Abstractions.Exceptions;
using Tms.Shared.Abstractions.Modules;
using Tms.Shared.Abstractions.Tenancy;
using Tms.Shared.Infrastructure.Auth;
using Tms.Shared.Infrastructure.Data;
using Tms.Shared.Infrastructure.Tenancy;
using Tms.Shared.Infrastructure.Web;

namespace Tms.Modules.Access.Api;

public sealed record LoginRequest(string Email, string Password);
public sealed record TenantDto(string Key, string Name);
public sealed record MeResponse(Guid Id, string Email, string DisplayName, IReadOnlyList<RoleDto> Roles,
    IReadOnlyList<string> Permissions, string? Team, TenantDto Tenant, Guid? DriverId);
public sealed record LoginResponse(MeResponse User, string AntiforgeryToken);
public sealed record AntiforgeryResponse(string Token, string HeaderName);

public sealed record BootstrapAdminRequest(string Email, string DisplayName, string Password);
public sealed record BootstrapAdminResponse(Guid UserId);
public sealed record UserLookupRequest(IReadOnlyList<Guid> UserIds);
public sealed record UserLookupItem(Guid Id, string DisplayName, bool IsActive, IReadOnlyList<string> Roles, string? Team);
public sealed record UsersByRolesRequest(IReadOnlyList<string> Roles);
public sealed record UserTeamRequest(Guid UserId);
public sealed record UserTeamResponse(string? Team);

// Local contract copy of fleet/drivers/by-user
internal sealed record DriverByUserRequest(Guid UserId);
internal sealed record DriverByUserResponse(Guid? DriverId);

public sealed class AccessModule : IModule
{
    public string Name => "access";

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<AccessDbContext>(AccessDbContext.SchemaName);
        services.AddScoped<UserService>();
        services.AddScoped<MeService>();
        services.AddModuleRequest<UserLookupRequest, IReadOnlyList<UserLookupItem>>("access/users/lookup", async (sp, r, ct) =>
        {
            var db = sp.GetRequiredService<AccessDbContext>();
            var users = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ToListAsync(
                db.Users.Where(u => r.UserIds.Contains(u.Id)), ct);
            return users.Select(u => new UserLookupItem(u.Id, u.DisplayName, u.IsActive, u.Roles, u.Team)).ToList();
        });
        services.AddModuleRequest<UsersByRolesRequest, IReadOnlyList<Guid>>("access/users/by-roles", async (sp, r, ct) =>
        {
            var db = sp.GetRequiredService<AccessDbContext>();
            var users = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ToListAsync(db.Users.Where(u => u.IsActive), ct);
            return users.Where(u => u.Roles.Any(r.Roles.Contains)).Select(u => u.Id).ToList();
        });
        services.AddScoped<ITenantSeeder, AccessSeeder>();
        services.AddModuleRequest<BootstrapAdminRequest, BootstrapAdminResponse>("access/users/bootstrap-admin",
            async (sp, r, ct) => new BootstrapAdminResponse((await sp.GetRequiredService<UserService>()
                .CreateAsync(new CreateUserRequest(r.Email, r.DisplayName, r.Password, [Roles.Manager], null), ct)).Id));
        services.AddModuleRequest<UserTeamRequest, UserTeamResponse>("access/users/team",
            async (sp, r, ct) => new UserTeamResponse((await sp.GetRequiredService<UserService>().GetAsync(r.UserId, ct)).Team));
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        var auth = endpoints.MapApiGroup("/api/auth", "Auth");

        auth.MapGet("/antiforgery", (HttpContext http) =>
                TypedResults.Ok(new AntiforgeryResponse(AuthSetup.IssueAntiforgeryToken(http), AuthSetup.AntiforgeryHeader)))
            .WithName("getAntiforgeryToken").WithSummary("Issue an antiforgery token (send it as X-XSRF-TOKEN on writes)").AllowAnonymous();

        auth.MapPost("/login", async Task<Results<Ok<LoginResponse>, UnauthorizedHttpResult>> (
                LoginRequest req, HttpContext http, UserService users, ITenantContext tenant, IModuleClient modules, CancellationToken ct) =>
            {
                var user = await users.VerifyAsync(req.Email ?? "", req.Password ?? "", ct)
                           ?? throw new LoginFailed();
                var claims = new List<Claim>
                {
                    new(ClaimTypes.NameIdentifier, user.Id.ToString()),
                    new(ClaimTypes.Email, user.Email),
                    new(TmsClaims.DisplayName, user.DisplayName),
                    new(TmsClaims.Tenant, tenant.TenantKey),
                };
                claims.AddRange(user.Roles.Select(r => new Claim(ClaimTypes.Role, r)));
                var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));
                await http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, principal);
                http.User = principal;
                var token = AuthSetup.IssueAntiforgeryToken(http);
                var me = await BuildMe(user.Id, users, tenant, modules, ct);
                return TypedResults.Ok(new LoginResponse(me, token));
            })
            .WithName("login").WithSummary("Sign in with e-mail and password (sets the session cookie). Rate-limited per client; locks the account after repeated failures")
            .AllowAnonymous().RequireRateLimiting("login").ProducesProblem(423).ProducesProblem(429);

        auth.MapPost("/logout", async (HttpContext http) =>
            {
                await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                http.User = new ClaimsPrincipal(new ClaimsIdentity());
                return TypedResults.Ok(new AntiforgeryResponse(AuthSetup.IssueAntiforgeryToken(http), AuthSetup.AntiforgeryHeader));
            })
            .WithName("logout").WithSummary("Sign out").AllowAnonymous();

        auth.MapGet("/me", async (ICurrentUser current, UserService users, ITenantContext tenant, IModuleClient modules, CancellationToken ct) =>
                TypedResults.Ok(await BuildMe(current.Id, users, tenant, modules, ct)))
            .WithName("getMe").WithSummary("Current user, roles and permissions").RequireAuthorization();

        var roles = endpoints.MapApiGroup("/api/roles", "Users", Policies.Office);
        roles.MapGet("/", () => TypedResults.Ok(UserService.RoleDtos(Roles.All)))
            .WithName("listRoles");

        var assignable = endpoints.MapApiGroup("/api/users/assignable", "Users", Policies.Office);
        assignable.MapGet("/", async (MeService s, CancellationToken ct) => TypedResults.Ok(await s.AssignableAsync(ct)))
            .WithName("listAssignableUsers").WithSummary("Active office users that can own orders (owner picker)");

        var me = endpoints.MapApiGroup("/api/me", "Me", Policies.Office);
        me.MapGet("/views", async (ViewScreen? screen, MeService s, CancellationToken ct) => TypedResults.Ok(await s.ViewsAsync(screen, ct)))
            .WithName("listSavedViews").WithSummary("My saved list views plus views shared by my team");
        me.MapPost("/views", async (CreateSavedViewRequest r, MeService s, CancellationToken ct) =>
            {
                var v = await s.CreateViewAsync(r, ct);
                return TypedResults.Created($"/api/me/views/{v.Id}", v);
            }).WithName("createSavedView");
        me.MapPut("/views/{id:guid}", async (Guid id, UpdateSavedViewRequest r, MeService s, CancellationToken ct) => TypedResults.Ok(await s.UpdateViewAsync(id, r, ct)))
            .WithName("updateSavedView").WithSummary("Owner only");
        me.MapDelete("/views/{id:guid}", async (Guid id, MeService s, CancellationToken ct) => { await s.DeleteViewAsync(id, ct); return TypedResults.NoContent(); })
            .WithName("deleteSavedView").WithSummary("Owner only");
        me.MapGet("/preferences/{key}", async (string key, MeService s, CancellationToken ct) => TypedResults.Ok(await s.PreferenceAsync(key, ct)))
            .WithName("getPreference").WithSummary("A UI preference (404 when unset)");
        me.MapPut("/preferences/{key}", async (string key, SavePreferenceRequest r, MeService s, CancellationToken ct) => TypedResults.Ok(await s.SavePreferenceAsync(key, r, ct)))
            .WithName("savePreference");

        var usersGroup = endpoints.MapApiGroup("/api/users", "Users", Policies.UsersManage);
        usersGroup.MapGet("/", async (UserService users, CancellationToken ct) => TypedResults.Ok(await users.ListAsync(ct)))
            .WithName("listUsers");
        usersGroup.MapPost("/", async (CreateUserRequest req, UserService users, CancellationToken ct) =>
            {
                var u = await users.CreateAsync(req, ct);
                return TypedResults.Created($"/api/users/{u.Id}", u);
            })
            .WithName("createUser");
        usersGroup.MapPut("/{id:guid}", async (Guid id, UpdateUserRequest req, UserService users, CancellationToken ct) =>
                TypedResults.Ok(await users.UpdateAsync(id, req, ct)))
            .WithName("updateUser");
        usersGroup.MapPost("/{id:guid}/password", async (Guid id, SetPasswordRequest req, UserService users, CancellationToken ct) =>
            {
                await users.SetPasswordAsync(id, req.Password, ct);
                return TypedResults.NoContent();
            })
            .WithName("setUserPassword");
    }

    private static async Task<MeResponse> BuildMe(Guid userId, UserService users, ITenantContext tenant, IModuleClient modules, CancellationToken ct)
    {
        var user = await users.GetAsync(userId, ct);
        Guid? driverId = null;
        if (user.Roles.Contains(Roles.Driver))
            driverId = (await modules.SendAsync<DriverByUserResponse>("fleet/drivers/by-user", new DriverByUserRequest(user.Id), ct)).DriverId;
        return new MeResponse(user.Id, user.Email, user.DisplayName, UserService.RoleDtos(user.Roles),
            Policies.ForRoles(user.Roles), user.Team, new TenantDto(tenant.TenantKey, tenant.TenantName), driverId);
    }

    private sealed class LoginFailed() : TmsException("invalid_credentials", "Wrong e-mail or password.", 401);
}
