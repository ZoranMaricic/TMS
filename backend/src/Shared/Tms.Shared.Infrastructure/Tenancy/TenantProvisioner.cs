using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using Tms.Shared.Abstractions.Exceptions;
using Tms.Shared.Abstractions.Modules;
using Tms.Shared.Infrastructure.Data;
using Tms.Shared.Infrastructure.Web;

namespace Tms.Shared.Infrastructure.Tenancy;

/// <summary>Seeds demo data for one module into a freshly migrated tenant DB. Runs in order; must be idempotent.</summary>
public interface ITenantSeeder
{
    int Order { get; }
    Task SeedAsync(IServiceProvider services, CancellationToken ct);
}

/// <summary>Reference data every tenant needs (e.g. default tax rules). Runs for every tenant; must be idempotent.</summary>
public interface ITenantInitializer
{
    int Order { get; }
    Task InitializeAsync(IServiceProvider services, CancellationToken ct);
}

public sealed record TenantAdminInput(string Email, string DisplayName, string Password);
public sealed record CreateTenantInput(string Key, string Name, IReadOnlyList<string> Hosts, TenantAdminInput Admin);

// Local copy of the Access contract access/users/bootstrap-admin.
internal sealed record BootstrapAdminRequest(string Email, string DisplayName, string Password);
internal sealed record BootstrapAdminResponse(Guid UserId);

/// <summary>
/// Creates the platform DB and tenant DBs, the per-tenant runtime role tms_app_&lt;key&gt; (DML only), applies every module's
/// migrations as the owner, grants the runtime role, runs initializers and (demo tenant) the seed.
/// </summary>
public sealed class TenantProvisioner(
    PlatformStore platform,
    IServiceScopeFactory scopes,
    IEnumerable<ModuleDbContextRegistration> modules,
    IOptions<TenancyOptions> options,
    TenantDataSources dataSources,
    ILogger<TenantProvisioner> logger)
{
    public async Task InitializeAsync(CancellationToken ct)
    {
        var o = options.Value;
        await platform.EnsurePlatformAsync(ct);
        await using (var bootstrap = scopes.CreateAsyncScope())
            await bootstrap.ServiceProvider.GetRequiredService<Platform.PlatformAdminStore>().EnsureBootstrapAdminAsync(ct);
        if (o.EnsureDemoTenant)
            await platform.UpsertTenantAsync(o.DemoTenantKey, o.DemoTenantName, o.DemoTenantDatabase, o.DemoTenantHosts, seedDemo: true, ct);
        if (!o.MigrateOnStartup) return;
        foreach (var tenant in await platform.ListActiveAsync(ct))
            await ProvisionAsync(tenant, ct);
    }

    /// <summary>Platform admin: register a new company (database, role, migrations, domains, first admin user).</summary>
    public async Task<TenantInfo> CreateTenantAsync(CreateTenantInput input, CancellationToken ct)
    {
        PlatformStore.ValidateKey(input.Key);
        if (string.IsNullOrWhiteSpace(input.Name)) throw new ValidationException("name_required", "Company name is required.");
        if (input.Hosts.Count == 0) throw new ValidationException("hosts_required", "At least one host name is required.");
        if (await platform.KeyTakenAsync(input.Key, ct) || await platform.DatabaseTakenAsync($"tms_{PlatformStore.Ident(input.Key)}", ct))
            throw new ConflictException("tenant_exists", $"Company '{input.Key}' already exists.").P("key", input.Key);
        foreach (var host in input.Hosts)
            if (await platform.HostTakenAsync(host, ct))
                throw new ConflictException("host_taken", $"Host '{host}' already belongs to a company.").P("host", host);

        var tenant = await platform.UpsertTenantAsync(input.Key, input.Name.Trim(), $"tms_{PlatformStore.Ident(input.Key)}", input.Hosts, seedDemo: false, ct);
        await ProvisionAsync(tenant, ct);

        await using var scope = scopes.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Set(tenant);
        await scope.ServiceProvider.GetRequiredService<IModuleClient>().SendAsync<BootstrapAdminResponse>("access/users/bootstrap-admin",
            new BootstrapAdminRequest(input.Admin.Email, input.Admin.DisplayName, input.Admin.Password), ct);
        return tenant;
    }

    private static readonly SemaphoreSlim ResetLock = new(1, 1);

    /// <summary>
    /// Development/test helper: drops the demo tenant database (terminating its connections), re-creates it, migrates and reseeds
    /// it with dates relative to today. Other tenants and the running API are untouched.
    /// </summary>
    public async Task<TenantInfo> ResetDemoAsync(CancellationToken ct)
    {
        var o = options.Value;
        if (!await ResetLock.WaitAsync(TimeSpan.FromMinutes(2), ct))
            throw new ConflictException("reset_in_progress", "A demo reset is already running.");
        try
        {
            await platform.EnsurePlatformAsync(ct);
            var tenant = await platform.UpsertTenantAsync(o.DemoTenantKey, o.DemoTenantName, o.DemoTenantDatabase, o.DemoTenantHosts, seedDemo: true, ct);
            await dataSources.ResetAsync(tenant.ConnectionString);
            await dataSources.ResetAsync(tenant.OwnerConnectionString);
            NpgsqlConnection.ClearAllPools();
            await using (var conn = new NpgsqlConnection(PlatformStore.WithDatabase(tenant.OwnerConnectionString, "postgres")))
            {
                await conn.OpenAsync(ct);
                await using var drop = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{tenant.DatabaseName}\" WITH (FORCE)", conn);
                await drop.ExecuteNonQueryAsync(ct);
            }
            Seed.Demo.Today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById(Seed.Demo.TimeZone)).DateTime);
            await ProvisionAsync(tenant, ct);
            logger.LogInformation("Demo tenant reset ({Database})", tenant.DatabaseName);
            return tenant;
        }
        finally { ResetLock.Release(); }
    }

    public async Task ProvisionAsync(TenantInfo tenant, CancellationToken ct)
    {
        logger.LogInformation("Provisioning tenant {Tenant} ({Database})", tenant.Key, tenant.DatabaseName);
        await platform.EnsureDatabaseAsync(tenant.DatabaseName, ct);
        if (tenant.DbRole is { } role) await EnsureRoleAsync(tenant, role, ct);

        await using (var conn = new NpgsqlConnection(tenant.OwnerConnectionString))
        {
            await conn.OpenAsync(ct);
            await using var cmd = new NpgsqlCommand("CREATE EXTENSION IF NOT EXISTS btree_gist;" + IdempotencyMiddleware.Schema, conn);
            await cmd.ExecuteNonQueryAsync(ct);
        }

        foreach (var module in modules)
        {
            await using var scope = scopes.CreateAsyncScope();
            var ctx = scope.ServiceProvider.GetRequiredService<TenantContext>();
            ctx.Set(tenant);
            ctx.UseOwnerConnection = true;
            var db = (DbContext)scope.ServiceProvider.GetRequiredService(module.ContextType);
            await db.Database.MigrateAsync(ct);
        }

        if (tenant.DbRole is { } r) await GrantAsync(tenant, r, ct);

        await using (var scope = scopes.CreateAsyncScope())
        {
            var ctx = scope.ServiceProvider.GetRequiredService<TenantContext>();
            ctx.Set(tenant);
            ctx.UseOwnerConnection = true;
            foreach (var init in scope.ServiceProvider.GetServices<ITenantInitializer>().OrderBy(s => s.Order))
                await init.InitializeAsync(scope.ServiceProvider, ct);
            if (tenant.SeedDemo)
                foreach (var seeder in scope.ServiceProvider.GetServices<ITenantSeeder>().OrderBy(s => s.Order))
                    await seeder.SeedAsync(scope.ServiceProvider, ct);
        }
    }

    private async Task EnsureRoleAsync(TenantInfo tenant, string role, CancellationToken ct)
    {
        var password = await platform.RolePasswordAsync(tenant.Key, ct) ?? throw new InvalidOperationException("Tenant role password missing.");
        if (!role.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '_')) throw new InvalidOperationException("Invalid role name.");
        await using var conn = new NpgsqlConnection(PlatformStore.WithDatabase(tenant.OwnerConnectionString, "postgres"));
        await conn.OpenAsync(ct);
        await using (var check = new NpgsqlCommand("SELECT 1 FROM pg_roles WHERE rolname = @r", conn))
        {
            check.Parameters.AddWithValue("r", role);
            var exists = await check.ExecuteScalarAsync(ct) is not null;
            // Password is hex (generated), safe to inline; CREATE/ALTER ROLE does not accept parameters.
            // ALTER only resets LOGIN and the password: on PostgreSQL 16+ a non-superuser owner (production runs as a
            // CREATEDB CREATEROLE role, not a superuser) may not even name the SUPERUSER attribute, and the role was
            // created without SUPERUSER/CREATEDB/CREATEROLE anyway.
            var sql = exists
                ? $"ALTER ROLE \"{role}\" WITH LOGIN PASSWORD '{password}'"
                : $"CREATE ROLE \"{role}\" WITH LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE PASSWORD '{password}'";
            await using var cmd = new NpgsqlCommand(sql, conn);
            try { await cmd.ExecuteNonQueryAsync(ct); }
            catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.DuplicateObject) { }
        }
        await using (var grant = new NpgsqlCommand($"REVOKE ALL ON DATABASE \"{tenant.DatabaseName}\" FROM PUBLIC; GRANT CONNECT ON DATABASE \"{tenant.DatabaseName}\" TO \"{role}\";", conn))
            await grant.ExecuteNonQueryAsync(ct);
    }

    /// <summary>Runtime role: USAGE on module schemas and DML on their tables (no DDL), also for tables created later by the owner.</summary>
    private async Task GrantAsync(TenantInfo tenant, string role, CancellationToken ct)
    {
        await using var conn = new NpgsqlConnection(tenant.OwnerConnectionString);
        await conn.OpenAsync(ct);
        var schemas = modules.Select(m => m.Schema).Append("infra").Distinct();
        var sql = string.Join("\n", schemas.Select(s => $"""
            GRANT USAGE ON SCHEMA "{s}" TO "{role}";
            GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA "{s}" TO "{role}";
            GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA "{s}" TO "{role}";
            ALTER DEFAULT PRIVILEGES IN SCHEMA "{s}" GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO "{role}";
            REVOKE CREATE ON SCHEMA "{s}" FROM "{role}";
            """));
        await using var cmd = new NpgsqlCommand(sql + $"\nREVOKE CREATE ON SCHEMA public FROM \"{role}\";", conn);
        await cmd.ExecuteNonQueryAsync(ct);
    }
}
