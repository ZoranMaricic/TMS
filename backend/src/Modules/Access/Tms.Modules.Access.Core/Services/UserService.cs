using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Tms.Modules.Access.Core.Data;
using Tms.Modules.Access.Core.Domain;
using Tms.Shared.Abstractions.Auth;
using Tms.Shared.Abstractions.Exceptions;
using Tms.Shared.Abstractions.Kernel;

namespace Tms.Modules.Access.Core.Services;

public sealed record RoleDto(string Code, string Name);
public sealed record UserDto(Guid Id, string Email, string DisplayName, IReadOnlyList<RoleDto> Roles, string? Team, bool IsActive, DateTimeOffset? LastLoginAt, uint Version);
public sealed record CreateUserRequest(string Email, string DisplayName, string Password, IReadOnlyList<string> Roles, string? Team);
public sealed record UpdateUserRequest(string DisplayName, IReadOnlyList<string> Roles, string? Team, bool IsActive, uint Version);
public sealed record SetPasswordRequest(string Password);

public sealed class UserService(AccessDbContext db, IClock clock, IConfiguration configuration)
{
    private static readonly PasswordHasher<User> Hasher = new();

    public static IReadOnlyList<RoleDto> RoleDtos(IEnumerable<string> roles) =>
        roles.Select(r => new RoleDto(r, Roles.DisplayNames.GetValueOrDefault(r, r))).ToList();

    public static UserDto ToDto(User u) => new(u.Id, u.Email, u.DisplayName, RoleDtos(u.Roles), u.Team, u.IsActive, u.LastLoginAt, u.Version);

    public async Task<User?> VerifyAsync(string email, string password, CancellationToken ct)
    {
        var user = await db.Users.SingleOrDefaultAsync(u => u.Email == email.Trim().ToLowerInvariant(), ct);
        if (user is null || !user.IsActive) return null;
        var now = clock.UtcNow;
        if (user.LockedUntil is { } until && until > now)
            throw new AccountLockedException(until);
        var result = Hasher.VerifyHashedPassword(user, user.PasswordHash, password);
        if (result == PasswordVerificationResult.Failed)
        {
            // Lockout after repeated failures (Security:Lockout:MaxFailedAttempts within the lockout window).
            user.FailedLoginCount++;
            if (user.FailedLoginCount >= configuration.GetValue("Security:Lockout:MaxFailedAttempts", 5))
            {
                user.LockedUntil = now.AddMinutes(configuration.GetValue("Security:Lockout:Minutes", 15));
                user.FailedLoginCount = 0;
            }
            await db.SaveChangesAsync(ct);
            return null;
        }
        user.FailedLoginCount = 0;
        user.LockedUntil = null;
        user.LastLoginAt = now;
        if (result == PasswordVerificationResult.SuccessRehashNeeded) user.PasswordHash = Hasher.HashPassword(user, password);
        await db.SaveChangesAsync(ct);
        return user;
    }

    public async Task<User> GetAsync(Guid id, CancellationToken ct) =>
        await db.Users.FindAsync([id], ct) ?? throw new NotFoundException("user", id);

    public async Task<IReadOnlyList<UserDto>> ListAsync(CancellationToken ct) =>
        (await db.Users.AsNoTracking().OrderBy(u => u.DisplayName).ToListAsync(ct)).Select(ToDto).ToList();

    public async Task<UserDto> CreateAsync(CreateUserRequest req, CancellationToken ct, Guid? id = null)
    {
        ValidateRoles(req.Roles);
        ValidatePassword(req.Password);
        if (string.IsNullOrWhiteSpace(req.Email) || !req.Email.Contains('@'))
            throw new ValidationException("invalid_email", "Enter a valid e-mail address.");
        var email = req.Email.Trim().ToLowerInvariant();
        if (await db.Users.AnyAsync(u => u.Email == email, ct))
            throw new ConflictException("email_taken", $"A user with e-mail {email} already exists.").P("email", email);
        var user = new User
        {
            Id = id ?? Ids.New(),
            Email = email,
            DisplayName = req.DisplayName.Trim(),
            Roles = req.Roles.Distinct().ToList(),
            Team = req.Team,
            CreatedAt = clock.UtcNow,
        };
        user.PasswordHash = Hasher.HashPassword(user, req.Password);
        db.Users.Add(user);
        await db.SaveChangesAsync(ct);
        return ToDto(user);
    }

    public async Task<UserDto> UpdateAsync(Guid id, UpdateUserRequest req, CancellationToken ct)
    {
        ValidateRoles(req.Roles);
        var user = await GetAsync(id, ct);
        db.Entry(user).Property(u => u.Version).OriginalValue = req.Version;
        user.DisplayName = req.DisplayName.Trim();
        user.Roles = req.Roles.Distinct().ToList();
        user.Team = req.Team;
        user.IsActive = req.IsActive;
        await db.SaveChangesAsync(ct);
        return ToDto(user);
    }

    public async Task SetPasswordAsync(Guid id, string password, CancellationToken ct)
    {
        ValidatePassword(password);
        var user = await GetAsync(id, ct);
        user.PasswordHash = Hasher.HashPassword(user, password);
        user.LockedUntil = null;
        user.FailedLoginCount = 0;
        await db.SaveChangesAsync(ct);
    }

    private static void ValidateRoles(IReadOnlyList<string> roles)
    {
        if (roles.Count == 0) throw new ValidationException("roles_required", "A user needs at least one role.");
        var unknown = roles.Where(r => !Roles.All.Contains(r)).ToList();
        if (unknown.Count > 0) throw new ValidationException("unknown_role", $"Unknown role: {string.Join(", ", unknown)}.").P("roles", unknown);
        if (roles.Contains(Roles.Driver) && roles.Count > 1)
            throw new ValidationException("driver_role_exclusive", "A driver cannot also have office roles.");
    }

    private static void ValidatePassword(string password)
    {
        if (string.IsNullOrEmpty(password) || password.Length < 8)
            throw new ValidationException("weak_password", "The password must have at least 8 characters.").P("minLength", 8);
    }
}

/// <summary>423: too many failed sign-ins; params: lockedUntil.</summary>
public sealed class AccountLockedException : TmsException
{
    public AccountLockedException(DateTimeOffset until)
        : base("account_locked", "The account is temporarily locked after repeated failed sign-ins.", 423) => P("lockedUntil", until);
}
