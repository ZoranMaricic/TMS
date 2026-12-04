using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using Npgsql;
using Tms.Shared.Abstractions.Exceptions;
using Tms.Shared.Infrastructure.Tenancy;

namespace Tms.Shared.Infrastructure.Platform;

public sealed record PlatformTenantDto(string Key, string Name, IReadOnlyList<string> Hosts, string Status, DateTimeOffset CreatedAt,
    DateTimeOffset? DeactivatedAt, string DatabaseName, bool IsDemo, int? UserCount, int? ActiveUserCount);
public sealed record PlatformTenantAdminInput(string Email, string DisplayName, string Password);
public sealed record CreateTenantByAdminRequest(string Key, string Name, IReadOnlyList<string>? Hosts, PlatformTenantAdminInput Admin);
public sealed record UpdateTenantRequest(string? Name, IReadOnlyList<string>? Hosts);
public sealed record TlsAllowedResponse(bool Allowed);

/// <summary>Company (tenant) administration for platform admins: list, create, rename, hosts, (de)activate; TLS ask decisions.</summary>
public sealed partial class PlatformTenantService(PlatformStore platform, TenantProvisioner provisioner, IOptions<PlatformOptions> options,
    IOptions<TenancyOptions> tenancy)
{
    /// <summary>Keys that would collide with platform or app host names.</summary>
    public static readonly IReadOnlySet<string> ReservedKeys = new HashSet<string> { "admin", "app", "driver", "www", "api", "mail", "ftp" };

    [GeneratedRegex("^[a-z0-9](?:[a-z0-9-]{0,28}[a-z0-9])$")]
    private static partial Regex KeyPattern();

    [GeneratedRegex(@"^(?=.{1,253}$)([a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?)(\.[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?)*$")]
    private static partial Regex HostPattern();

    public static void ValidateKey(string? key)
    {
        if (key is null || !KeyPattern().IsMatch(key))
            throw new ValidationException("invalid_tenant_key",
                "The company key has 2–30 lowercase letters, digits or '-', and starts and ends with a letter or digit.").P("key", key ?? "");
        if (ReservedKeys.Contains(key) || key.EndsWith("-driver", StringComparison.Ordinal))
            throw new ValidationException("tenant_key_reserved", $"The company key '{key}' is reserved.").P("key", key);
    }

    public async Task<IReadOnlyList<PlatformTenantDto>> ListAsync(CancellationToken ct)
    {
        var records = await platform.ListAllAsync(ct);
        var dtos = new List<PlatformTenantDto>();
        foreach (var r in records) dtos.Add(await ToDtoAsync(r, ct));
        return dtos;
    }

    public async Task<PlatformTenantDto> GetAsync(string key, CancellationToken ct) => await ToDtoAsync(await RecordAsync(key, ct), ct);

    private async Task<TenantRecord> RecordAsync(string key, CancellationToken ct) =>
        (await platform.ListAllAsync(ct, key)).SingleOrDefault() ?? throw new NotFoundException("tenant", key);

    public async Task<PlatformTenantDto> CreateAsync(CreateTenantByAdminRequest req, CancellationToken ct)
    {
        ValidateKey(req.Key);
        if (string.IsNullOrWhiteSpace(req.Name)) throw new ValidationException("name_required", "Company name is required.");
        if (req.Admin is null) throw new ValidationException("invalid_email", "Enter a valid e-mail address.");
        if (string.IsNullOrWhiteSpace(req.Admin.Email) || !req.Admin.Email.Contains('@'))
            throw new ValidationException("invalid_email", "Enter a valid e-mail address.");
        PlatformAdminStore.ValidatePassword(req.Admin.Password);
        var hosts = req.Hosts is { Count: > 0 } ? NormalizeHosts(req.Hosts) : DefaultHosts(req.Key);
        await EnsureHostsFreeAsync(hosts, req.Key, ct);

        await provisioner.CreateTenantAsync(new CreateTenantInput(req.Key, req.Name.Trim(), hosts,
            new TenantAdminInput(req.Admin.Email, string.IsNullOrWhiteSpace(req.Admin.DisplayName) ? req.Admin.Email : req.Admin.DisplayName, req.Admin.Password)), ct);
        return await GetAsync(req.Key, ct);
    }

    public async Task<PlatformTenantDto> UpdateAsync(string key, UpdateTenantRequest req, CancellationToken ct)
    {
        await RecordAsync(key, ct);
        if (req.Name is not null && string.IsNullOrWhiteSpace(req.Name)) throw new ValidationException("name_required", "Company name is required.");
        IReadOnlyList<string>? hosts = null;
        if (req.Hosts is not null)
        {
            if (req.Hosts.Count == 0) throw new ValidationException("hosts_required", "At least one host name is required.");
            hosts = NormalizeHosts(req.Hosts);
            await EnsureHostsFreeAsync(hosts, key, ct);
        }
        await platform.UpdateTenantAsync(key, req.Name?.Trim(), hosts, ct);
        return await GetAsync(key, ct);
    }

    public async Task<PlatformTenantDto> SetActiveAsync(string key, bool active, CancellationToken ct)
    {
        var record = await RecordAsync(key, ct);
        if (active && !record.Info.IsActive)
            await provisioner.ProvisionAsync(record.Info, ct); // catch up on migrations missed while it was off
        if (active != record.Info.IsActive) await platform.SetStatusAsync(key, active, ct);
        return await GetAsync(key, ct);
    }

    /// <summary>Caddy on-demand TLS: an admin host, a demo host or a host of an active company.</summary>
    public async Task<bool> TlsAllowedAsync(string? domain, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(domain)) return false;
        var host = domain.Trim().TrimEnd('.').ToLowerInvariant();
        if (options.Value.IsAdminHost(host)) return true;
        if (tenancy.Value.EnsureDemoTenant && tenancy.Value.DemoTenantHosts.Any(h => string.Equals(h, host, StringComparison.OrdinalIgnoreCase))) return true;
        return await platform.FindByHostAsync(host, ct) is { IsActive: true };
    }

    private IReadOnlyList<string> DefaultHosts(string key)
    {
        var suffix = options.Value.TenantHostSuffix.Trim().Trim('.').ToLowerInvariant();
        if (suffix.Length == 0) throw new ValidationException("hosts_required", "At least one host name is required.");
        return [$"{key}.{suffix}", $"{key}-driver.{suffix}"];
    }

    private static IReadOnlyList<string> NormalizeHosts(IEnumerable<string> hosts)
    {
        var list = new List<string>();
        foreach (var raw in hosts)
        {
            var host = (raw ?? "").Trim().TrimEnd('.').ToLowerInvariant();
            if (!HostPattern().IsMatch(host)) throw new ValidationException("invalid_host", $"'{raw}' is not a valid host name.").P("host", raw ?? "");
            if (!list.Contains(host)) list.Add(host);
        }
        return list;
    }

    private async Task EnsureHostsFreeAsync(IReadOnlyList<string> hosts, string key, CancellationToken ct)
    {
        foreach (var host in hosts)
        {
            if (options.Value.IsAdminHost(host))
                throw new ConflictException("host_taken", $"Host '{host}' is the platform admin host.").P("host", host);
            var owner = await platform.HostOwnerAsync(host, ct);
            if (owner is not null && owner != key)
                throw new ConflictException("host_taken", $"Host '{host}' already belongs to a company.").P("host", host);
        }
    }

    private async Task<PlatformTenantDto> ToDtoAsync(TenantRecord r, CancellationToken ct)
    {
        var (total, active) = await UserCountsAsync(r.Info, ct);
        return new PlatformTenantDto(r.Info.Key, r.Info.Name, r.Hosts, r.Info.Status, r.CreatedAt, r.DeactivatedAt, r.Info.DatabaseName,
            r.Info.SeedDemo, total, active);
    }

    private static async Task<(int?, int?)> UserCountsAsync(TenantInfo tenant, CancellationToken ct)
    {
        try
        {
            await using var conn = new NpgsqlConnection(tenant.OwnerConnectionString);
            await conn.OpenAsync(ct);
            await using var cmd = new NpgsqlCommand("SELECT count(*)::int, (count(*) FILTER (WHERE is_active))::int FROM access.users", conn);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            await r.ReadAsync(ct);
            return (r.GetInt32(0), r.GetInt32(1));
        }
        catch (Exception e) when (e is NpgsqlException or InvalidOperationException)
        {
            return (null, null);
        }
    }
}
