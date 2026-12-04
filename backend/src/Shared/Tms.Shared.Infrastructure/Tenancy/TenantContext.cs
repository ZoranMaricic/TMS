using Tms.Shared.Abstractions.Tenancy;

namespace Tms.Shared.Infrastructure.Tenancy;

/// <param name="ConnectionString">Runtime connection (restricted role tms_app_&lt;tenant&gt;: DML only).</param>
/// <param name="OwnerConnectionString">Owner connection used for migrations and provisioning (DDL).</param>
public sealed record TenantInfo(Guid Id, string Key, string Name, string DatabaseName, string ConnectionString, bool SeedDemo,
    string OwnerConnectionString, string? DbRole, string Status = "active")
{
    public bool IsActive => Status == "active";
}

/// <summary>A tenant with its hosts and lifecycle dates (platform admin views).</summary>
public sealed record TenantRecord(TenantInfo Info, IReadOnlyList<string> Hosts, DateTimeOffset CreatedAt, DateTimeOffset? DeactivatedAt);

/// <summary>Scoped tenant context, set by the host middleware or by background workers before touching a tenant DB.</summary>
public sealed class TenantContext : ITenantContext
{
    private TenantInfo? _tenant;

    public bool IsResolved => _tenant is not null;
    public TenantInfo Tenant => _tenant ?? throw new InvalidOperationException("Tenant is not resolved for this scope.");
    public Guid TenantId => Tenant.Id;
    public string TenantKey => Tenant.Key;
    public string TenantName => Tenant.Name;
    public string ConnectionString => UseOwnerConnection ? Tenant.OwnerConnectionString : Tenant.ConnectionString;

    /// <summary>Set by provisioning only: DbContexts in this scope connect as the database owner (migrations, grants, seed).</summary>
    public bool UseOwnerConnection { get; set; }

    public void Set(TenantInfo tenant)
    {
        if (_tenant is not null && _tenant.Id != tenant.Id)
            throw new InvalidOperationException("Tenant context cannot be switched within a scope.");
        _tenant = tenant;
    }
}
