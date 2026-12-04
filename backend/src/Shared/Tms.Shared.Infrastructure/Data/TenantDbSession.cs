using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using Tms.Shared.Abstractions.Tenancy;

namespace Tms.Shared.Infrastructure.Data;

/// <summary>One NpgsqlDataSource per tenant database (connection pool per tenant).</summary>
public sealed class TenantDataSources : IAsyncDisposable
{
    private readonly ConcurrentDictionary<string, NpgsqlDataSource> _sources = new();

    public NpgsqlDataSource Get(string connectionString) =>
        _sources.GetOrAdd(connectionString, cs => new NpgsqlDataSourceBuilder(cs).Build());

    /// <summary>Drops the pool of one tenant database (after the database was dropped and re-created).</summary>
    public async Task ResetAsync(string connectionString)
    {
        if (_sources.TryRemove(connectionString, out var source)) await source.DisposeAsync();
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var s in _sources.Values) await s.DisposeAsync();
    }
}

/// <summary>
/// Scoped: a single connection to the tenant database shared by every module DbContext,
/// plus the optional shared transaction opened by <see cref="UnitOfWork"/>.
/// </summary>
public sealed class TenantDbSession(Tms.Shared.Infrastructure.Tenancy.TenantContext tenant, TenantDataSources dataSources) : IAsyncDisposable
{
    private NpgsqlConnection? _connection;
    private readonly List<DbContext> _enlisted = [];

    public NpgsqlConnection Connection =>
        _connection ??= dataSources.Get(tenant.ConnectionString).CreateConnection();

    public NpgsqlTransaction? Transaction { get; private set; }

    public async Task OpenAsync(CancellationToken ct)
    {
        if (Connection.State != System.Data.ConnectionState.Open) await Connection.OpenAsync(ct);
    }

    public async Task BeginAsync(CancellationToken ct)
    {
        await OpenAsync(ct);
        Transaction = await Connection.BeginTransactionAsync(ct);
    }

    public void Enlist(DbContext context)
    {
        if (Transaction is null) return;
        if (context.Database.CurrentTransaction?.GetDbTransaction() == Transaction) return;
        context.Database.UseTransaction(Transaction);
        _enlisted.Add(context);
    }

    public async Task CommitAsync(CancellationToken ct)
    {
        if (Transaction is null) return;
        await Transaction.CommitAsync(ct);
        await EndAsync();
    }

    public async Task RollbackAsync()
    {
        if (Transaction is null) return;
        try { await Transaction.RollbackAsync(); } catch (InvalidOperationException) { }
        await EndAsync();
    }

    private async Task EndAsync()
    {
        foreach (var ctx in _enlisted)
        {
            try { ctx.Database.UseTransaction(null); } catch (ObjectDisposedException) { }
        }
        _enlisted.Clear();
        if (Transaction is not null) await Transaction.DisposeAsync();
        Transaction = null;
    }

    public async ValueTask DisposeAsync()
    {
        if (Transaction is not null) await RollbackAsync();
        if (_connection is not null) await _connection.DisposeAsync();
    }
}
