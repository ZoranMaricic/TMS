namespace Tms.Shared.Infrastructure.Tenancy;

public sealed class TenancyOptions
{
    /// <summary>Admin connection string to the server (used to create databases). Database part is ignored.</summary>
    public string AdminConnectionString { get; set; } = "Host=localhost;Port=5432;Username=tms;Password=tms;Database=postgres";
    /// <summary>Name of the central platform database (tenant registry, domains).</summary>
    public string PlatformDatabase { get; set; } = "tms_platform";
    /// <summary>Template for tenant connection strings; the Database part is replaced per tenant.</summary>
    public string TenantConnectionTemplate { get; set; } = "Host=localhost;Port=5432;Username=tms;Password=tms";
    /// <summary>Create the demo tenant (host localhost) on startup when it does not exist.</summary>
    public bool EnsureDemoTenant { get; set; } = true;
    public string DemoTenantKey { get; set; } = "demo";
    public string DemoTenantName { get; set; } = "Primer firma d.o.o.";
    public string DemoTenantDatabase { get; set; } = "tms_demo";
    public string[] DemoTenantHosts { get; set; } = ["localhost", "127.0.0.1", "firma.tms.example"];
    /// <summary>Runtime connections use the per-tenant role tms_app_&lt;key&gt; (DML only); migrations use the owner.</summary>
    public bool UseRestrictedRole { get; set; } = true;
    /// <summary>Run migrations for every tenant on startup.</summary>
    public bool MigrateOnStartup { get; set; } = true;
}
