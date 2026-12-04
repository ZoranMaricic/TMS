using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Tms.Shared.Infrastructure.Tenancy;

/// <summary>Central registry (tms_platform): tenants and the host names that map to them.</summary>
public sealed class PlatformStore(IOptions<TenancyOptions> options, IMemoryCache cache)
{
    private readonly TenancyOptions _o = options.Value;

    public string PlatformConnectionString => WithDatabase(_o.AdminConnectionString, _o.PlatformDatabase);

    public string TenantConnectionString(string database) => WithDatabase(_o.TenantConnectionTemplate, database);

    public static string WithDatabase(string cs, string database) =>
        new NpgsqlConnectionStringBuilder(cs) { Database = database }.ConnectionString;

    public async Task EnsureDatabaseAsync(string database, CancellationToken ct)
    {
        await using var conn = new NpgsqlConnection(WithDatabase(_o.AdminConnectionString, "postgres"));
        await conn.OpenAsync(ct);
        await using var check = new NpgsqlCommand("SELECT 1 FROM pg_database WHERE datname = @n", conn);
        check.Parameters.AddWithValue("n", database);
        if (await check.ExecuteScalarAsync(ct) is not null) return;
        // Identifier is validated: only [a-z0-9_].
        if (!database.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '_'))
            throw new InvalidOperationException($"Invalid database name '{database}'.");
        await using var create = new NpgsqlCommand($"CREATE DATABASE \"{database}\"", conn);
        try { await create.ExecuteNonQueryAsync(ct); }
        catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.DuplicateDatabase) { }
    }

    public async Task EnsurePlatformAsync(CancellationToken ct)
    {
        await EnsureDatabaseAsync(_o.PlatformDatabase, ct);
        await using var conn = new NpgsqlConnection(PlatformConnectionString);
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand("""
            CREATE TABLE IF NOT EXISTS tenants (
                id uuid PRIMARY KEY,
                key text NOT NULL UNIQUE,
                name text NOT NULL,
                database_name text NOT NULL UNIQUE,
                status text NOT NULL DEFAULT 'active',
                seed_demo boolean NOT NULL DEFAULT false,
                created_at timestamptz NOT NULL DEFAULT now()
            );
            CREATE TABLE IF NOT EXISTS tenant_domains (
                host text PRIMARY KEY,
                tenant_id uuid NOT NULL REFERENCES tenants(id) ON DELETE CASCADE
            );
            ALTER TABLE tenants ADD COLUMN IF NOT EXISTS db_role text NULL;
            ALTER TABLE tenants ADD COLUMN IF NOT EXISTS db_password text NULL;
            """, conn);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public static void ValidateKey(string key)
    {
        if (string.IsNullOrWhiteSpace(key) || key.Length > 40 || !key.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '_') || !char.IsAsciiLetterLower(key[0]))
            throw new Tms.Shared.Abstractions.Exceptions.ValidationException("invalid_tenant_key",
                "The company key uses lowercase letters, digits and underscores, starts with a letter (max 40).").P("key", key);
    }

    public async Task<bool> HostTakenAsync(string host, CancellationToken ct)
    {
        await using var conn = new NpgsqlConnection(PlatformConnectionString);
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand("SELECT 1 FROM tenant_domains WHERE host = @h", conn);
        cmd.Parameters.AddWithValue("h", host.ToLowerInvariant());
        return await cmd.ExecuteScalarAsync(ct) is not null;
    }

    public async Task<bool> KeyTakenAsync(string key, CancellationToken ct)
    {
        await using var conn = new NpgsqlConnection(PlatformConnectionString);
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand("SELECT 1 FROM tenants WHERE key = @k", conn);
        cmd.Parameters.AddWithValue("k", key);
        return await cmd.ExecuteScalarAsync(ct) is not null;
    }

    public async Task<TenantInfo> UpsertTenantAsync(string key, string name, string database, IEnumerable<string> hosts, bool seedDemo, CancellationToken ct)
    {
        ValidateKey(key);
        await using var conn = new NpgsqlConnection(PlatformConnectionString);
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        await using (var cmd = new NpgsqlCommand("""
            INSERT INTO tenants (id, key, name, database_name, seed_demo, db_role, db_password) VALUES (@id, @key, @name, @db, @seed, @role, @pwd)
            ON CONFLICT (key) DO UPDATE SET name = EXCLUDED.name,
                db_role = COALESCE(tenants.db_role, EXCLUDED.db_role), db_password = COALESCE(tenants.db_password, EXCLUDED.db_password)
            """, conn, tx))
        {
            cmd.Parameters.AddWithValue("role", $"tms_app_{key}");
            cmd.Parameters.AddWithValue("pwd", Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(24)).ToLowerInvariant());
            cmd.Parameters.AddWithValue("id", Guid.CreateVersion7());
            cmd.Parameters.AddWithValue("key", key);
            cmd.Parameters.AddWithValue("name", name);
            cmd.Parameters.AddWithValue("db", database);
            cmd.Parameters.AddWithValue("seed", seedDemo);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        foreach (var host in hosts)
        {
            await using var cmd = new NpgsqlCommand("""
                INSERT INTO tenant_domains (host, tenant_id) SELECT @host, id FROM tenants WHERE key = @key
                ON CONFLICT (host) DO NOTHING
                """, conn, tx);
            cmd.Parameters.AddWithValue("host", host.ToLowerInvariant());
            cmd.Parameters.AddWithValue("key", key);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        await tx.CommitAsync(ct);
        return (await ListActiveAsync(ct)).Single(t => t.Key == key);
    }

    public async Task<TenantInfo?> FindByHostAsync(string host, CancellationToken ct)
    {
        host = host.ToLowerInvariant();
        if (cache.TryGetValue("tenant-host:" + host, out TenantInfo? cached)) return cached;
        await using var conn = new NpgsqlConnection(PlatformConnectionString);
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand("""
            SELECT t.id, t.key, t.name, t.database_name, t.seed_demo, t.db_role, t.db_password FROM tenant_domains d
            JOIN tenants t ON t.id = d.tenant_id WHERE d.host = @host AND t.status = 'active'
            """, conn);
        cmd.Parameters.AddWithValue("host", host);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        TenantInfo? tenant = null;
        if (await r.ReadAsync(ct)) tenant = Read(r);
        cache.Set("tenant-host:" + host, tenant, TimeSpan.FromSeconds(tenant is null ? 5 : 60));
        return tenant;
    }

    public async Task<IReadOnlyList<TenantInfo>> ListActiveAsync(CancellationToken ct)
    {
        await using var conn = new NpgsqlConnection(PlatformConnectionString);
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand("SELECT id, key, name, database_name, seed_demo, db_role, db_password FROM tenants WHERE status = 'active' ORDER BY key", conn);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var list = new List<TenantInfo>();
        while (await r.ReadAsync(ct)) list.Add(Read(r));
        return list;
    }

    public async Task<IReadOnlyList<(TenantInfo Tenant, IReadOnlyList<string> Hosts)>> ListWithHostsAsync(CancellationToken ct)
    {
        var tenants = await ListActiveAsync(ct);
        await using var conn = new NpgsqlConnection(PlatformConnectionString);
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand("SELECT tenant_id, host FROM tenant_domains ORDER BY host", conn);
        await using var rd = await cmd.ExecuteReaderAsync(ct);
        var hosts = new List<(Guid, string)>();
        while (await rd.ReadAsync(ct)) hosts.Add((rd.GetGuid(0), rd.GetString(1)));
        return tenants.Select(t => (t, (IReadOnlyList<string>)hosts.Where(h => h.Item1 == t.Id).Select(h => h.Item2).ToList())).ToList();
    }

    private TenantInfo Read(NpgsqlDataReader r)
    {
        var db = r.GetString(3);
        var owner = TenantConnectionString(db);
        var role = r.IsDBNull(5) ? null : r.GetString(5);
        var runtime = role is not null && !r.IsDBNull(6) && _o.UseRestrictedRole
            ? new NpgsqlConnectionStringBuilder(owner) { Username = role, Password = r.GetString(6) }.ConnectionString
            : owner;
        return new TenantInfo(r.GetGuid(0), r.GetString(1), r.GetString(2), db, runtime, r.GetBoolean(4), owner, role);
    }

    /// <summary>Password of the tenant's runtime role (used by provisioning to create/realign the role).</summary>
    public async Task<string?> RolePasswordAsync(string key, CancellationToken ct)
    {
        await using var conn = new NpgsqlConnection(PlatformConnectionString);
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand("SELECT db_password FROM tenants WHERE key = @k", conn);
        cmd.Parameters.AddWithValue("k", key);
        return await cmd.ExecuteScalarAsync(ct) as string;
    }
}
