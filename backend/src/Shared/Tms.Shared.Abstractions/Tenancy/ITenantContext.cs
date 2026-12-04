namespace Tms.Shared.Abstractions.Tenancy;

public interface ITenantContext
{
    bool IsResolved { get; }
    Guid TenantId { get; }
    string TenantKey { get; }
    string TenantName { get; }
    string ConnectionString { get; }
}
