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
            ALTER TABLE tenants ADD COLUMN IF NOT EXISTS deactivated_at timestamptz NULL;
            CREATE TABLE IF NOT EXISTS platform_admins (
                id uuid PRIMARY KEY,
                email text NOT NULL UNIQUE,
                display_name text NOT NULL,
                password_hash text NOT NULL,
                security_stamp text NOT NULL,
                failed_login_count integer NOT NULL DEFAULT 0,
                locked_until timestamptz NULL,
                last_login_at timestamptz NULL,
                created_at timestamptz NOT NULL DEFAULT now(),
                created_by text NULL
            );
            """, conn);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>Legacy rule of the key-based /platform API (scripts, e2e): lowercase letters, digits, '_' and '-', starts with a letter.</summary>
    public static void ValidateKey(string key)
    {
        if (string.IsNullOrWhiteSpace(key) || key.Length > 40 || !key.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '_' || c == '-') || !char.IsAsciiLetterLower(key[0]))
            throw new Tms.Shared.Abstractions.Exceptions.ValidationException("invalid_tenant_key",
                "The company key uses lowercase letters, digits, '-' and '_', starts with a letter (max 40).").P("key", key);
    }

    /// <summary>SQL identifier part for a key (database tms_{ident}, role tms_app_{ident}): '-' becomes '_'.</summary>
    public static string Ident(string key) => key.Replace('-', '_');

    public async Task<bool> DatabaseTakenAsync(string database, CancellationToken ct)
    {
        await using var conn = new NpgsqlConnection(PlatformConnectionString);
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand("SELECT 1 FROM tenants WHERE database_name = @d", conn);
        cmd.Parameters.AddWithValue("d", database);
        return await cmd.ExecuteScalarAsync(ct) is not null;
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
            cmd.Parameters.AddWithValue("role", $"tms_app_{Ident(key)}");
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
        foreach (var host in hosts) Invalidate(host);
        return await FindByKeyAsync(key, ct) ?? throw new InvalidOperationException($"Tenant '{key}' was not stored.");
    }

    public async Task<TenantInfo?> FindByHostAsync(string host, CancellationToken ct)
    {
        host = host.ToLowerInvariant();
        if (cache.TryGetValue("tenant-host:" + host, out TenantInfo? cached)) return cached;
        await using var conn = new NpgsqlConnection(PlatformConnectionString);
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand("""
            SELECT t.id, t.key, t.name, t.database_name, t.seed_demo, t.db_role, t.db_password, t.status FROM tenant_domains d
            JOIN tenants t ON t.id = d.tenant_id WHERE d.host = @host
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
        await using var cmd = new NpgsqlCommand("SELECT id, key, name, database_name, seed_demo, db_role, db_password, status FROM tenants WHERE status = 'active' ORDER BY key", conn);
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
        return new TenantInfo(r.GetGuid(0), r.GetString(1), r.GetString(2), db, runtime, r.GetBoolean(4), owner, role, r.GetString(7));
    }

    /// <summary>Drops the cached host → tenant lookup (after a status or host change).</summary>
    public void Invalidate(string host) => cache.Remove("tenant-host:" + host.ToLowerInvariant());

    public async Task<TenantInfo?> FindByKeyAsync(string key, CancellationToken ct)
    {
        await using var conn = new NpgsqlConnection(PlatformConnectionString);
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand("SELECT id, key, name, database_name, seed_demo, db_role, db_password, status FROM tenants WHERE key = @k", conn);
        cmd.Parameters.AddWithValue("k", key);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? Read(r) : null;
    }

    /// <summary>Every tenant (any status) with its hosts and lifecycle dates, for the platform admin.</summary>
    public async Task<IReadOnlyList<TenantRecord>> ListAllAsync(CancellationToken ct, string? key = null)
    {
        await using var conn = new NpgsqlConnection(PlatformConnectionString);
        await conn.OpenAsync(ct);
        var list = new List<(TenantInfo Info, DateTimeOffset Created, DateTimeOffset? Deactivated)>();
        await using (var cmd = new NpgsqlCommand($"""
            SELECT id, key, name, database_name, seed_demo, db_role, db_password, status, created_at, deactivated_at FROM tenants
            {(key is null ? "" : "WHERE key = @k")} ORDER BY key
            """, conn))
        {
            if (key is not null) cmd.Parameters.AddWithValue("k", key);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
                list.Add((Read(r), r.GetFieldValue<DateTimeOffset>(8), r.IsDBNull(9) ? null : r.GetFieldValue<DateTimeOffset>(9)));
        }
        var hosts = new List<(Guid TenantId, string Host)>();
        await using (var cmd = new NpgsqlCommand("SELECT tenant_id, host FROM tenant_domains ORDER BY host", conn))
        {
            await using var rd = await cmd.ExecuteReaderAsync(ct);
            while (await rd.ReadAsync(ct)) hosts.Add((rd.GetGuid(0), rd.GetString(1)));
        }
        return list.Select(t => new TenantRecord(t.Info, hosts.Where(h => h.TenantId == t.Info.Id).Select(h => h.Host).ToList(), t.Created, t.Deactivated)).ToList();
    }

    public async Task SetStatusAsync(string key, bool active, CancellationToken ct)
    {
        await using var conn = new NpgsqlConnection(PlatformConnectionString);
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(active
            ? "UPDATE tenants SET status = 'active', deactivated_at = NULL WHERE key = @k"
            : "UPDATE tenants SET status = 'deactivated', deactivated_at = COALESCE(deactivated_at, now()) WHERE key = @k", conn);
        cmd.Parameters.AddWithValue("k", key);
        await cmd.ExecuteNonQueryAsync(ct);
        foreach (var host in await HostsOfAsync(conn, key, ct)) Invalidate(host);
    }

    /// <summary>Renames the tenant and/or replaces its host list (null = unchanged) in one transaction.</summary>
    public async Task UpdateTenantAsync(string key, string? name, IReadOnlyList<string>? hosts, CancellationToken ct)
    {
        await using var conn = new NpgsqlConnection(PlatformConnectionString);
        await conn.OpenAsync(ct);
        var old = await HostsOfAsync(conn, key, ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        if (name is not null)
        {
            await using var cmd = new NpgsqlCommand("UPDATE tenants SET name = @n WHERE key = @k", conn, tx);
            cmd.Parameters.AddWithValue("n", name);
            cmd.Parameters.AddWithValue("k", key);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        if (hosts is not null)
        {
            await using (var del = new NpgsqlCommand("DELETE FROM tenant_domains WHERE tenant_id = (SELECT id FROM tenants WHERE key = @k)", conn, tx))
            {
                del.Parameters.AddWithValue("k", key);
                await del.ExecuteNonQueryAsync(ct);
            }
            foreach (var host in hosts)
            {
                await using var ins = new NpgsqlCommand("INSERT INTO tenant_domains (host, tenant_id) SELECT @h, id FROM tenants WHERE key = @k", conn, tx);
                ins.Parameters.AddWithValue("h", host);
                ins.Parameters.AddWithValue("k", key);
                await ins.ExecuteNonQueryAsync(ct);
            }
        }
        await tx.CommitAsync(ct);
        foreach (var host in old.Concat(hosts ?? [])) Invalidate(host);
    }

    private static async Task<IReadOnlyList<string>> HostsOfAsync(NpgsqlConnection conn, string key, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand("SELECT d.host FROM tenant_domains d JOIN tenants t ON t.id = d.tenant_id WHERE t.key = @k", conn);
        cmd.Parameters.AddWithValue("k", key);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var list = new List<string>();
        while (await r.ReadAsync(ct)) list.Add(r.GetString(0));
        return list;
    }

    /// <summary>The tenant that owns a host, if any (any status).</summary>
    public async Task<string?> HostOwnerAsync(string host, CancellationToken ct)
    {
        await using var conn = new NpgsqlConnection(PlatformConnectionString);
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand("SELECT t.key FROM tenant_domains d JOIN tenants t ON t.id = d.tenant_id WHERE d.host = @h", conn);
        cmd.Parameters.AddWithValue("h", host.ToLowerInvariant());
        return await cmd.ExecuteScalarAsync(ct) as string;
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
