using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using Tms.Shared.Abstractions.Data;
using Tms.Shared.Abstractions.Messaging;
using Tms.Shared.Infrastructure.Data;
using Tms.Shared.Infrastructure.Tenancy;

namespace Tms.Shared.Infrastructure.Messaging;

/// <summary>
/// Reads unprocessed outbox messages of every module in one tenant DB and delivers them to subscribers.
/// Each handler runs in its own scope and transaction together with its inbox row, so redelivery has no double effect.
/// </summary>
public sealed class OutboxProcessor(
    IServiceScopeFactory scopes,
    IEnumerable<ModuleDbContextRegistration> modules,
    IEnumerable<EventHandlerRegistration> handlers,
    ILogger<OutboxProcessor> logger)
{
    private const int MaxAttempts = 10;

    public async Task<int> ProcessTenantAsync(TenantInfo tenant, CancellationToken ct)
    {
        var processed = 0;
        foreach (var schema in modules.Select(m => m.Schema).Distinct())
        {
            List<(Guid Id, string Name, string Payload)> batch;
            await using (var scope = scopes.CreateAsyncScope())
            {
                scope.ServiceProvider.GetRequiredService<TenantContext>().Set(tenant);
                var session = scope.ServiceProvider.GetRequiredService<TenantDbSession>();
                await session.OpenAsync(ct);
                await using var cmd = new NpgsqlCommand($"""
                    SELECT id, name, payload::text FROM "{schema}".outbox_messages
                    WHERE processed_at IS NULL AND attempts < {MaxAttempts}
                    ORDER BY occurred_at, id LIMIT 100
                    """, session.Connection);
                batch = [];
                await using var r = await cmd.ExecuteReaderAsync(ct);
                while (await r.ReadAsync(ct)) batch.Add((r.GetGuid(0), r.GetString(1), r.GetString(2)));
            }

            foreach (var msg in batch)
            {
                string? error = null;
                foreach (var h in handlers.Where(h => h.EventName == msg.Name))
                {
                    try { await DeliverAsync(tenant, msg.Id, msg.Payload, h, ct); }
                    catch (Exception e)
                    {
                        error = e.Message;
                        logger.LogError(e, "Outbox delivery failed: {Event} {MessageId} -> {Handler}", msg.Name, msg.Id, h.HandlerName);
                    }
                }
                await MarkAsync(tenant, schema, msg.Id, error, ct);
                processed++;
            }
        }
        return processed;
    }

    private async Task DeliverAsync(TenantInfo tenant, Guid messageId, string payload, EventHandlerRegistration h, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        sp.GetRequiredService<TenantContext>().Set(tenant);
        var session = sp.GetRequiredService<TenantDbSession>();
        var uow = sp.GetRequiredService<IUnitOfWork>();
        await uow.ExecuteAsync(async () =>
        {
            await using var ins = new NpgsqlCommand($"""
                INSERT INTO "{h.Schema}".inbox_messages (message_id, handler, processed_at) VALUES (@id, @h, now())
                ON CONFLICT DO NOTHING
                """, session.Connection);
            ins.Parameters.AddWithValue("id", messageId);
            ins.Parameters.AddWithValue("h", h.HandlerName);
            if (await ins.ExecuteNonQueryAsync(ct) == 0) return; // already handled

            var @event = JsonSerializer.Deserialize(payload, h.EventType, ModuleJson.Options)!;
            var handler = sp.GetRequiredService(h.HandlerType);
            var method = typeof(IEventHandler<>).MakeGenericType(h.EventType).GetMethod("HandleAsync")!;
            await (Task)method.Invoke(handler, [@event, ct])!;
        }, ct);
    }

    private async Task MarkAsync(TenantInfo tenant, string schema, Guid id, string? error, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Set(tenant);
        var session = scope.ServiceProvider.GetRequiredService<TenantDbSession>();
        await session.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(error is null
            ? $"UPDATE \"{schema}\".outbox_messages SET processed_at = now(), attempts = attempts + 1, last_error = NULL WHERE id = @id"
            : $"UPDATE \"{schema}\".outbox_messages SET attempts = attempts + 1, last_error = @e WHERE id = @id", session.Connection);
        cmd.Parameters.AddWithValue("id", id);
        if (error is not null) cmd.Parameters.AddWithValue("e", error.Length > 500 ? error[..500] : error);
        await cmd.ExecuteNonQueryAsync(ct);
    }
}

/// <summary>Hosted dispatcher: polls every tenant DB, sets the tenant context, clears it before the next tenant.</summary>
public sealed class OutboxDispatcher(OutboxProcessor processor, PlatformStore platform, ILogger<OutboxDispatcher> logger) : BackgroundService
{
    public static TimeSpan Interval { get; set; } = TimeSpan.FromSeconds(2);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                foreach (var tenant in await platform.ListActiveAsync(stoppingToken))
                    await processor.ProcessTenantAsync(tenant, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception e) { logger.LogWarning(e, "Outbox dispatcher cycle failed"); }
            try { await Task.Delay(Interval, stoppingToken); } catch (OperationCanceledException) { break; }
        }
    }
}
