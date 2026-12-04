using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Tms.Shared.Abstractions.Auth;
using Tms.Shared.Abstractions.Data;
using Tms.Shared.Abstractions.Exceptions;
using Tms.Shared.Abstractions.Kernel;
using Tms.Shared.Abstractions.Messaging;
using Tms.Shared.Abstractions.Modules;
using Tms.Shared.Infrastructure.Data;
using Tms.Shared.Infrastructure.Messaging;
using Tms.Shared.Infrastructure.Web;

namespace Tms.Modules.Saga;

/// <summary>Order-to-cash process state (one per order).</summary>
public enum OrderToCashState { Started, Planned, Delivered, Documented, Invoiced, Paid, Cancelled, CancellationFailed }

public sealed class OrderToCashProcess
{
    public Guid OrderId { get; set; }
    public string OrderNumber { get; set; } = "";
    public OrderToCashState State { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public string? CancellationReason { get; set; }
    /// <summary>JSON array of SagaStep (what happened, in order, including compensations).</summary>
    public string Steps { get; set; } = "[]";
    public uint Version { get; set; }

    private static readonly OrderToCashState[] Forward =
        [OrderToCashState.Started, OrderToCashState.Planned, OrderToCashState.Delivered, OrderToCashState.Documented, OrderToCashState.Invoiced, OrderToCashState.Paid];

    /// <summary>Moves forward only (events can arrive out of order); a cancelled process never moves again.</summary>
    public bool Advance(OrderToCashState to, DateTimeOffset now)
    {
        if (State is OrderToCashState.Cancelled) return false;
        if (Array.IndexOf(Forward, to) <= Array.IndexOf(Forward, State)) return false;
        State = to;
        UpdatedAt = now;
        if (to == OrderToCashState.Paid) CompletedAt = now;
        return true;
    }

    public List<SagaStep> StepList() => JsonSerializer.Deserialize<List<SagaStep>>(Steps) ?? [];
    public void Record(SagaStep step)
    {
        var list = StepList();
        list.Add(step);
        Steps = JsonSerializer.Serialize(list);
    }
}

/// <summary>status = done | compensated | failed. Params are for the UI (code + params).</summary>
public sealed record SagaStep(string Code, string Status, DateTimeOffset At, IReadOnlyDictionary<string, string> Params);

public sealed class SagaDbContext(DbContextOptions<SagaDbContext> options, TenantDbSession? session = null) : ModuleDbContext(options, session)
{
    public const string SchemaName = "saga";
    public override string Schema => SchemaName;
    public DbSet<OrderToCashProcess> Processes => Set<OrderToCashProcess>();

    protected override void ConfigureConventions(ModelConfigurationBuilder b)
    {
        base.ConfigureConventions(b);
        b.Properties<OrderToCashState>().HaveConversion<string>().HaveMaxLength(30);
    }

    protected override void ConfigureModel(ModelBuilder b) => b.Entity<OrderToCashProcess>(e =>
    {
        e.ToTable("order_to_cash");
        e.HasKey(x => x.OrderId);
        e.Property(x => x.Steps).HasColumnType("jsonb");
        e.Property(x => x.Version).IsRowVersion();
    });
}

public sealed class SagaDesignTimeFactory() : ModuleDesignTimeFactory<SagaDbContext>(SagaDbContext.SchemaName, o => new SagaDbContext(o));

// ---------- local copies of events and contracts ----------
public sealed record OrderHandedOver(Guid OrderId, string Number, Guid ClientId) : IEvent;
public sealed record TripPlanConfirmed(Guid TripId, string Number, int PlanVersion, IReadOnlyList<Guid> OrderIds) : IEvent;
public sealed record OrderDelivered(Guid OrderId, string Number, DateTimeOffset DeliveredAt) : IEvent;
public sealed record DocumentReviewed(Guid DocumentId, Guid? OrderId, Guid? TripId, string Kind, bool Accepted, string ReviewedBy,
    DateTimeOffset ReviewedAt, string? Reason) : IEvent;
public sealed record InvoiceIssued(Guid InvoiceId, string Number, string Kind, IReadOnlyList<Guid> OrderIds, string IssuedBy,
    DateTimeOffset IssuedAt, string Total, string Currency) : IEvent;
public sealed record PaymentAllocated(Guid PaymentId, string PaymentNumber, Guid InvoiceId, string InvoiceNumber, string Amount, string Currency,
    DateTimeOffset AllocatedAt, IReadOnlyList<Guid> OrderIds) : IEvent;

internal sealed record DocumentsOrderStatusRequest(IReadOnlyList<Guid> OrderIds);
internal sealed record DocumentsOrderStatus(Guid OrderId, int RequiredCount, int AcceptedCount, bool Complete);
internal sealed record DocumentsOrderStatusResponse(IReadOnlyList<DocumentsOrderStatus> Items);
internal sealed record OrderBillingStatesRequest(IReadOnlyList<Guid> OrderIds, DateOnly Today);
internal sealed record OrderBillingState(Guid OrderId, string State, bool FinalIssued, bool Closed);
internal sealed record OrderBillingStatesResponse(IReadOnlyList<OrderBillingState> Items);
internal sealed record OrderLookupRequest(IReadOnlyList<Guid> OrderIds);
internal sealed record OrderLookupItem(Guid OrderId, string Number, string Route, Guid ClientId, string ClientName, string Status);
internal sealed record OrderCancelCheckRequest(Guid OrderId);
internal sealed record OrderCancelCheckResponse(bool CanCancel, string? FinalInvoiceNumber);
internal sealed record CancelOrderStepRequest(Guid OrderId, string? Reason);
internal sealed record CancelOrderStepResponse(Guid OrderId, string Number, string PreviousStatus, int RemovedLegs, int LegsInTransit, int DeliveredLegs,
    IReadOnlyList<string> ChangedTrips, IReadOnlyList<string> ReleasedTrips);
internal sealed record CancelOrderFinanceRequest(Guid OrderId);
internal sealed record CancelOrderFinanceResponse(IReadOnlyList<string> CancelledInvoices, string ReleasedPayments, string CostsIncurred, string Currency);

public sealed record OrderProcessStatesRequest(IReadOnlyList<Guid> OrderIds);
public sealed record OrderProcessStateItem(Guid OrderId, string State);

// ---------- API ----------
public sealed record CancelOrderRequest(string? Reason);
public sealed record OrderProcessDto(Guid OrderId, string OrderNumber, OrderToCashState State, DateTimeOffset StartedAt, DateTimeOffset UpdatedAt,
    DateTimeOffset? CompletedAt, string? CancellationReason, IReadOnlyList<SagaStep> Steps);

/// <summary>
/// OrderToCash saga. Tracks each order from hand-over to payment (fed by events through the inbox) and orchestrates
/// cancellation of a started job (O13): check finance → transport removes not-yet-loaded legs and releases resources →
/// finance voids advances and frees payments. All steps run on the tenant's shared transaction, so a failing step
/// compensates the earlier ones (rollback); the failure is then recorded as CancellationFailed with the error code.
/// </summary>
public sealed class OrderToCashSaga(SagaDbContext db, IModuleClient modules, IUnitOfWork uow, IClock clock, ILogger<OrderToCashSaga> logger)
{
    private static DateOnly Today(DateTimeOffset now) => DateOnly.FromDateTime(now.UtcDateTime);

    private async Task<OrderToCashProcess> GetOrStartAsync(Guid orderId, string? number, CancellationToken ct)
    {
        var p = await db.Processes.FindAsync([orderId], ct);
        if (p is not null) return p;
        number ??= (await modules.SendAsync<IReadOnlyList<OrderLookupItem>>("transport/orders/lookup", new OrderLookupRequest([orderId]), ct))
            .SingleOrDefault()?.Number ?? throw new NotFoundException("order", orderId);
        var now = clock.UtcNow;
        p = new OrderToCashProcess { OrderId = orderId, OrderNumber = number, State = OrderToCashState.Started, StartedAt = now, UpdatedAt = now };
        db.Processes.Add(p);
        return p;
    }

    public async Task OnEventAsync(Guid orderId, string? number, OrderToCashState reached, string code, CancellationToken ct, params (string, object?)[] parameters)
    {
        var p = await GetOrStartAsync(orderId, number, ct);
        if (p.Advance(reached, clock.UtcNow))
            p.Record(new SagaStep(code, "done", clock.UtcNow, MessageDto.P(parameters)));
        await db.SaveChangesAsync(ct);
    }

    public async Task OnDocumentReviewedAsync(Guid orderId, CancellationToken ct)
    {
        var status = (await modules.SendAsync<DocumentsOrderStatusResponse>("documents/orders/status", new DocumentsOrderStatusRequest([orderId]), ct)).Items.Single();
        if (status.Complete) await OnEventAsync(orderId, null, OrderToCashState.Documented, "documents_complete", ct, ("accepted", status.AcceptedCount));
    }

    public async Task OnPaymentAsync(IReadOnlyList<Guid> orderIds, CancellationToken ct)
    {
        var states = await modules.SendAsync<OrderBillingStatesResponse>("finance/reporting/order-billing", new OrderBillingStatesRequest(orderIds, Today(clock.UtcNow)), ct);
        foreach (var s in states.Items.Where(s => s.Closed))
            await OnEventAsync(s.OrderId, null, OrderToCashState.Paid, "order_paid", ct);
    }

    public async Task<OrderProcessDto> GetAsync(Guid orderId, CancellationToken ct)
    {
        var p = await db.Processes.AsNoTracking().SingleOrDefaultAsync(x => x.OrderId == orderId, ct) ?? throw new NotFoundException("orderProcess", orderId);
        return ToDto(p);
    }

    private static OrderProcessDto ToDto(OrderToCashProcess p) =>
        new(p.OrderId, p.OrderNumber, p.State, p.StartedAt, p.UpdatedAt, p.CompletedAt, p.CancellationReason, p.StepList());

    /// <summary>O13: cancel an order that may already be planned, under way or partly paid.</summary>
    public async Task<OrderProcessDto> CancelAsync(Guid orderId, string? reason, CancellationToken ct)
    {
        try
        {
            await uow.ExecuteAsync(async () =>
            {
                var p = await GetOrStartAsync(orderId, null, ct);
                if (p.State == OrderToCashState.Cancelled)
                    throw new ConflictException("order_cancelled", $"Order {p.OrderNumber} is already cancelled.").P("order", p.OrderNumber);
                var now = clock.UtcNow;

                var check = await modules.SendAsync<OrderCancelCheckResponse>("finance/orders/cancel-check", new OrderCancelCheckRequest(orderId), ct);
                if (!check.CanCancel)
                    throw new ConflictException("order_already_invoiced", $"Order {p.OrderNumber} is on final invoice {check.FinalInvoiceNumber}; cancel it with a credit note.")
                        .P("order", p.OrderNumber).P("invoice", check.FinalInvoiceNumber);
                p.Record(new SagaStep("cancel_requested", "done", now, MessageDto.P(("reason", reason), ("fromState", p.State))));

                var t = await modules.SendAsync<CancelOrderStepResponse>("transport/orders/cancel", new CancelOrderStepRequest(orderId, reason), ct);
                p.Record(new SagaStep("transport_released", "done", clock.UtcNow, MessageDto.P(("removedLegs", t.RemovedLegs), ("legsInTransit", t.LegsInTransit),
                    ("deliveredLegs", t.DeliveredLegs), ("changedTrips", t.ChangedTrips), ("releasedTrips", t.ReleasedTrips))));

                var f = await modules.SendAsync<CancelOrderFinanceResponse>("finance/orders/cancel", new CancelOrderFinanceRequest(orderId), ct);
                p.Record(new SagaStep("finance_compensated", "done", clock.UtcNow, MessageDto.P(("cancelledInvoices", f.CancelledInvoices),
                    ("releasedPayments", f.ReleasedPayments), ("costsIncurred", f.CostsIncurred), ("currency", f.Currency))));

                p.State = OrderToCashState.Cancelled;
                p.CancellationReason = reason;
                p.UpdatedAt = clock.UtcNow;
                p.CompletedAt = p.UpdatedAt;
                await db.SaveChangesAsync(ct);
            }, ct);
        }
        catch (TmsException e) when (e.Code is not ("order_cancelled" or "order_already_invoiced" or "not_found"))
        {
            // The shared transaction rolled back every step (compensation); record the failed attempt.
            logger.LogWarning("Order cancellation failed: {Code}", e.Code);
            db.ChangeTracker.Clear();
            await uow.ExecuteAsync(async () =>
            {
                var p = await GetOrStartAsync(orderId, null, ct);
                var previous = p.State;
                p.State = OrderToCashState.CancellationFailed;
                p.Record(new SagaStep("cancel_compensated", "compensated", clock.UtcNow, MessageDto.P(("error", e.Code), ("restoredState", previous))));
                await db.SaveChangesAsync(ct);
            }, ct);
            throw;
        }
        return await GetAsync(orderId, ct);
    }
}

public sealed class SagaHandlers(OrderToCashSaga saga) :
    IEventHandler<OrderHandedOver>, IEventHandler<TripPlanConfirmed>, IEventHandler<OrderDelivered>, IEventHandler<DocumentReviewed>,
    IEventHandler<InvoiceIssued>, IEventHandler<PaymentAllocated>
{
    public Task HandleAsync(OrderHandedOver e, CancellationToken ct) => saga.OnEventAsync(e.OrderId, e.Number, OrderToCashState.Started, "order_handed_over", ct);

    public async Task HandleAsync(TripPlanConfirmed e, CancellationToken ct)
    {
        foreach (var orderId in e.OrderIds)
            await saga.OnEventAsync(orderId, null, OrderToCashState.Planned, "plan_confirmed", ct, ("trip", e.Number), ("version", e.PlanVersion));
    }

    public Task HandleAsync(OrderDelivered e, CancellationToken ct) =>
        saga.OnEventAsync(e.OrderId, e.Number, OrderToCashState.Delivered, "order_delivered", ct, ("at", e.DeliveredAt));

    public Task HandleAsync(DocumentReviewed e, CancellationToken ct) =>
        e.Accepted && e.OrderId is { } id ? saga.OnDocumentReviewedAsync(id, ct) : Task.CompletedTask;

    public async Task HandleAsync(InvoiceIssued e, CancellationToken ct)
    {
        if (e.Kind != "final") return;
        foreach (var orderId in e.OrderIds)
            await saga.OnEventAsync(orderId, null, OrderToCashState.Invoiced, "invoice_issued", ct, ("invoice", e.Number), ("total", e.Total), ("currency", e.Currency));
    }

    public Task HandleAsync(PaymentAllocated e, CancellationToken ct) => saga.OnPaymentAsync(e.OrderIds, ct);
}

/// <summary>Demo tenant: the processes of the seeded orders, in the state their data shows.</summary>
public sealed class SagaSeeder : Tms.Shared.Infrastructure.Tenancy.ITenantSeeder
{
    public int Order => 80;

    public async Task SeedAsync(IServiceProvider services, CancellationToken ct)
    {
        var db = services.GetRequiredService<SagaDbContext>();
        if (await db.Processes.AnyAsync(ct)) return;
        void P(Guid id, string number, OrderToCashState state, DateTimeOffset started)
        {
            var p = new OrderToCashProcess { OrderId = id, OrderNumber = number, State = OrderToCashState.Started, StartedAt = started, UpdatedAt = started };
            p.Record(new SagaStep("order_handed_over", "done", started, MessageDto.P()));
            if (state != OrderToCashState.Started)
            {
                p.Advance(state, started.AddDays(1));
                p.Record(new SagaStep(state switch
                {
                    OrderToCashState.Planned => "plan_confirmed",
                    OrderToCashState.Delivered => "order_delivered",
                    _ => "invoice_issued",
                }, "done", started.AddDays(1), MessageDto.P()));
            }
            db.Processes.Add(p);
        }
        P(Tms.Shared.Infrastructure.Seed.Demo.Order0184, "N-2026-0184", OrderToCashState.Planned, Tms.Shared.Infrastructure.Seed.Demo.At(11, 24, 11, 30));
        P(Tms.Shared.Infrastructure.Seed.Demo.Order0187, "N-2026-0187", OrderToCashState.Started, Tms.Shared.Infrastructure.Seed.Demo.At(11, 28, 9, 30));
        P(Tms.Shared.Infrastructure.Seed.Demo.Order0190, "N-2026-0190", OrderToCashState.Started, Tms.Shared.Infrastructure.Seed.Demo.At(11, 30, 13, 30));
        P(Tms.Shared.Infrastructure.Seed.Demo.Order0191, "N-2026-0191", OrderToCashState.Planned, Tms.Shared.Infrastructure.Seed.Demo.At(11, 30, 15, 30));
        P(Tms.Shared.Infrastructure.Seed.Demo.Order0179, "N-2026-0179", OrderToCashState.Delivered, Tms.Shared.Infrastructure.Seed.Demo.At(11, 21, 10, 30));
        P(Tms.Shared.Infrastructure.Seed.Demo.Order0160, "N-2026-0160", OrderToCashState.Invoiced, Tms.Shared.Infrastructure.Seed.Demo.At(10, 22, 10));
        P(Tms.Shared.Infrastructure.Seed.Demo.Order0165, "N-2026-0165", OrderToCashState.Invoiced, Tms.Shared.Infrastructure.Seed.Demo.At(10, 23, 10));
        P(Tms.Shared.Infrastructure.Seed.Demo.Order0170, "N-2026-0170", OrderToCashState.Invoiced, Tms.Shared.Infrastructure.Seed.Demo.At(10, 24, 10));
        await db.SaveChangesAsync(ct);
    }
}

public sealed class SagaModule : IModule
{
    public string Name => "saga";

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        const string schema = SagaDbContext.SchemaName;
        services.AddModuleDbContext<SagaDbContext>(schema);
        services.AddScoped<OrderToCashSaga>();
        services.AddScoped<SagaHandlers>();
        services.AddModuleRequest<OrderProcessStatesRequest, IReadOnlyList<OrderProcessStateItem>>("saga/orders/states", async (sp, r, ct) =>
            (await sp.GetRequiredService<SagaDbContext>().Processes.AsNoTracking().Where(p => r.OrderIds.Contains(p.OrderId))
                .Select(p => new { p.OrderId, p.State }).ToListAsync(ct))
            .Select(p => new OrderProcessStateItem(p.OrderId, MessageDto.Format(p.State))).ToList());
        services.AddScoped<Tms.Shared.Infrastructure.Tenancy.ITenantSeeder, SagaSeeder>();
        services.AddEventHandler<OrderHandedOver, SagaHandlers>(schema);
        services.AddEventHandler<TripPlanConfirmed, SagaHandlers>(schema);
        services.AddEventHandler<OrderDelivered, SagaHandlers>(schema);
        services.AddEventHandler<DocumentReviewed, SagaHandlers>(schema);
        services.AddEventHandler<InvoiceIssued, SagaHandlers>(schema);
        services.AddEventHandler<PaymentAllocated, SagaHandlers>(schema);
    }

    public void MapEndpoints(IEndpointRouteBuilder e)
    {
        var g = e.MapApiGroup("/api/orders", "Orders", Policies.Office);
        g.MapPost("/{id:guid}/cancel", async (Guid id, CancelOrderRequest req, OrderToCashSaga saga, CancellationToken ct) =>
                TypedResults.Ok(await saga.CancelAsync(id, req.Reason, ct)))
            .WithName("cancelOrder")
            .WithSummary("Cancel an order, also a started one (O13): legs not yet loaded leave their trips, resources are released, advances voided (409 when on a final invoice)")
            .RequireAuthorization(Policies.OrdersWrite).WithIdempotency();
        g.MapGet("/{id:guid}/process", async (Guid id, OrderToCashSaga saga, CancellationToken ct) => TypedResults.Ok(await saga.GetAsync(id, ct)))
            .WithName("getOrderProcess").WithSummary("Order-to-cash process state and its steps (code + params)");
    }
}
