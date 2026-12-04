using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using Tms.Shared.Abstractions.Exceptions;
using Tms.Shared.Abstractions.Kernel;
using Tms.Shared.Infrastructure.Tenancy;

namespace Tms.Shared.Infrastructure.Platform;

/// <summary>Platform administration settings (section "Platform").</summary>
public sealed class PlatformOptions
{
    /// <summary>Key for the script-facing /platform/* endpoints (X-Platform-Key). Empty = disabled.</summary>
    public string AdminKey { get; set; } = "";
    public bool AllowDemoReset { get; set; }
    /// <summary>Hosts that serve /api/platform/* (the admin app). Empty = the admin API is disabled everywhere.</summary>
    public string[] AdminHosts { get; set; } = [];
    /// <summary>Default tenant hosts are {key}.{suffix} and {key}-driver.{suffix}. Empty = hosts must be given.</summary>
    public string TenantHostSuffix { get; set; } = "";
    public BootstrapAdminOptions BootstrapAdmin { get; set; } = new();

    public bool IsAdminHost(string host) => AdminHosts.Any(h => string.Equals(h, host, StringComparison.OrdinalIgnoreCase));
}

public sealed class BootstrapAdminOptions
{
    public string Email { get; set; } = "";
    public string Password { get; set; } = "";
    public string DisplayName { get; set; } = "Platform admin";
}

public sealed class PlatformAdmin
{
    public Guid Id { get; init; }
    public string Email { get; init; } = "";
    public string DisplayName { get; init; } = "";
    public string PasswordHash { get; set; } = "";
    public string SecurityStamp { get; set; } = "";
    public int FailedLoginCount { get; set; }
    public DateTimeOffset? LockedUntil { get; set; }
    public DateTimeOffset? LastLoginAt { get; set; }
    public DateTimeOffset CreatedAt { get; init; }
}

public sealed record PlatformAdminDto(Guid Id, string Email, string DisplayName, DateTimeOffset CreatedAt, DateTimeOffset? LastLoginAt, DateTimeOffset? LockedUntil);
public sealed record CreatePlatformAdminRequest(string Email, string DisplayName, string Password);
public sealed record ChangePlatformPasswordRequest(string CurrentPassword, string NewPassword);

/// <summary>Platform admins (tms_platform.platform_admins): separate from company users, same hasher, password rule and lockout.</summary>
public sealed class PlatformAdminStore(PlatformStore platform, IClock clock, IConfiguration configuration, IOptions<PlatformOptions> options,
    ILogger<PlatformAdminStore> logger)
{
    private static readonly PasswordHasher<PlatformAdmin> Hasher = new();
    private const string Columns = "id, email, display_name, password_hash, security_stamp, failed_login_count, locked_until, last_login_at, created_at";

    public static PlatformAdminDto ToDto(PlatformAdmin a) => new(a.Id, a.Email, a.DisplayName, a.CreatedAt, a.LastLoginAt, a.LockedUntil);

    private NpgsqlConnection Connection() => new(platform.PlatformConnectionString);

    /// <summary>Creates Platform:BootstrapAdmin when it is configured and no platform admin exists yet. Logs the e-mail only.</summary>
    public async Task EnsureBootstrapAdminAsync(CancellationToken ct)
    {
        var b = options.Value.BootstrapAdmin;
        if (string.IsNullOrWhiteSpace(b.Email) || string.IsNullOrEmpty(b.Password)) return;
        await using var conn = Connection();
        await conn.OpenAsync(ct);
        await using (var any = new NpgsqlCommand("SELECT 1 FROM platform_admins LIMIT 1", conn))
            if (await any.ExecuteScalarAsync(ct) is not null) return;
        await CreateAsync(new CreatePlatformAdminRequest(b.Email, string.IsNullOrWhiteSpace(b.DisplayName) ? "Platform admin" : b.DisplayName, b.Password), "bootstrap", ct);
        logger.LogInformation("Bootstrap platform admin created: {Email}", b.Email.Trim().ToLowerInvariant());
    }

    public async Task<PlatformAdmin?> FindAsync(Guid id, CancellationToken ct) => await QuerySingleAsync("id = @v", id, ct);

    private async Task<PlatformAdmin?> FindByEmailAsync(string email, CancellationToken ct) =>
        await QuerySingleAsync("email = @v", email.Trim().ToLowerInvariant(), ct);

    private async Task<PlatformAdmin?> QuerySingleAsync(string where, object value, CancellationToken ct)
    {
        await using var conn = Connection();
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand($"SELECT {Columns} FROM platform_admins WHERE {where}", conn);
        cmd.Parameters.AddWithValue("v", value);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? Read(r) : null;
    }

    public async Task<IReadOnlyList<PlatformAdminDto>> ListAsync(CancellationToken ct)
    {
        await using var conn = Connection();
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand($"SELECT {Columns} FROM platform_admins ORDER BY display_name, email", conn);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var list = new List<PlatformAdminDto>();
        while (await r.ReadAsync(ct)) list.Add(ToDto(Read(r)));
        return list;
    }

    public async Task<PlatformAdminDto> CreateAsync(CreatePlatformAdminRequest req, string? createdBy, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Email) || !req.Email.Contains('@'))
            throw new ValidationException("invalid_email", "Enter a valid e-mail address.");
        if (string.IsNullOrWhiteSpace(req.DisplayName)) throw new ValidationException("name_required", "Name is required.");
        ValidatePassword(req.Password);
        var admin = new PlatformAdmin
        {
            Id = Ids.New(), Email = req.Email.Trim().ToLowerInvariant(), DisplayName = req.DisplayName.Trim(),
            SecurityStamp = NewStamp(), CreatedAt = clock.UtcNow,
        };
        admin.PasswordHash = Hasher.HashPassword(admin, req.Password);
        await using var conn = Connection();
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand("""
            INSERT INTO platform_admins (id, email, display_name, password_hash, security_stamp, created_at, created_by)
            VALUES (@id, @email, @name, @hash, @stamp, @at, @by)
            """, conn);
        cmd.Parameters.AddWithValue("id", admin.Id);
        cmd.Parameters.AddWithValue("email", admin.Email);
        cmd.Parameters.AddWithValue("name", admin.DisplayName);
        cmd.Parameters.AddWithValue("hash", admin.PasswordHash);
        cmd.Parameters.AddWithValue("stamp", admin.SecurityStamp);
        cmd.Parameters.AddWithValue("at", admin.CreatedAt);
        cmd.Parameters.AddWithValue("by", (object?)createdBy ?? DBNull.Value);
        try { await cmd.ExecuteNonQueryAsync(ct); }
        catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            throw new ConflictException("email_taken", $"A platform admin with e-mail {admin.Email} already exists.").P("email", admin.Email);
        }
        return ToDto(admin);
    }

    /// <summary>Checks the password with lockout (Security:Lockout:*). Null = wrong e-mail or password.</summary>
    public async Task<PlatformAdmin?> VerifyAsync(string email, string password, CancellationToken ct)
    {
        var admin = await FindByEmailAsync(email ?? "", ct);
        if (admin is null) return null;
        var now = clock.UtcNow;
        if (admin.LockedUntil is { } until && until > now)
            throw new PlatformAccountLockedException(until);
        var result = Hasher.VerifyHashedPassword(admin, admin.PasswordHash, password ?? "");
        if (result == PasswordVerificationResult.Failed)
        {
            admin.FailedLoginCount++;
            if (admin.FailedLoginCount >= configuration.GetValue("Security:Lockout:MaxFailedAttempts", 5))
            {
                admin.LockedUntil = now.AddMinutes(configuration.GetValue("Security:Lockout:Minutes", 15));
                admin.FailedLoginCount = 0;
            }
            await SaveLoginStateAsync(admin, ct);
            return null;
        }
        admin.FailedLoginCount = 0;
        admin.LockedUntil = null;
        admin.LastLoginAt = now;
        if (result == PasswordVerificationResult.SuccessRehashNeeded) admin.PasswordHash = Hasher.HashPassword(admin, password!);
        await SaveLoginStateAsync(admin, ct);
        return admin;
    }

    /// <summary>Changes the admin's own password and rotates the security stamp (other sessions are signed out).</summary>
    public async Task<PlatformAdmin> ChangePasswordAsync(Guid id, ChangePlatformPasswordRequest req, CancellationToken ct)
    {
        var admin = await FindAsync(id, ct) ?? throw new NotFoundException("platformAdmin", id);
        if (Hasher.VerifyHashedPassword(admin, admin.PasswordHash, req.CurrentPassword ?? "") == PasswordVerificationResult.Failed)
            throw new ValidationException("current_password_invalid", "The current password is wrong.");
        ValidatePassword(req.NewPassword);
        admin.PasswordHash = Hasher.HashPassword(admin, req.NewPassword);
        admin.SecurityStamp = NewStamp();
        await using var conn = Connection();
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand("UPDATE platform_admins SET password_hash = @h, security_stamp = @s WHERE id = @id", conn);
        cmd.Parameters.AddWithValue("h", admin.PasswordHash);
        cmd.Parameters.AddWithValue("s", admin.SecurityStamp);
        cmd.Parameters.AddWithValue("id", admin.Id);
        await cmd.ExecuteNonQueryAsync(ct);
        return admin;
    }

    private async Task SaveLoginStateAsync(PlatformAdmin a, CancellationToken ct)
    {
        await using var conn = Connection();
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand("""
            UPDATE platform_admins SET failed_login_count = @f, locked_until = @l, last_login_at = @last, password_hash = @h WHERE id = @id
            """, conn);
        cmd.Parameters.AddWithValue("f", a.FailedLoginCount);
        cmd.Parameters.AddWithValue("l", (object?)a.LockedUntil ?? DBNull.Value);
        cmd.Parameters.AddWithValue("last", (object?)a.LastLoginAt ?? DBNull.Value);
        cmd.Parameters.AddWithValue("h", a.PasswordHash);
        cmd.Parameters.AddWithValue("id", a.Id);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public static void ValidatePassword(string? password)
    {
        if (string.IsNullOrEmpty(password) || password.Length < 8)
            throw new ValidationException("weak_password", "The password must have at least 8 characters.").P("minLength", 8);
    }

    private static string NewStamp() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();

    private static PlatformAdmin Read(NpgsqlDataReader r) => new()
    {
        Id = r.GetGuid(0), Email = r.GetString(1), DisplayName = r.GetString(2), PasswordHash = r.GetString(3), SecurityStamp = r.GetString(4),
        FailedLoginCount = r.GetInt32(5),
        LockedUntil = r.IsDBNull(6) ? null : r.GetFieldValue<DateTimeOffset>(6),
        LastLoginAt = r.IsDBNull(7) ? null : r.GetFieldValue<DateTimeOffset>(7),
        CreatedAt = r.GetFieldValue<DateTimeOffset>(8),
    };
}

public sealed class PlatformAccountLockedException : TmsException
{
    public PlatformAccountLockedException(DateTimeOffset until)
        : base("account_locked", "The account is temporarily locked after repeated failed sign-ins.", 423) => P("lockedUntil", until);
}
