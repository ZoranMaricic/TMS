using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tms.Shared.Abstractions.Auth;
using Tms.Shared.Abstractions.Exceptions;
using Tms.Shared.Abstractions.Kernel;
using Tms.Shared.Abstractions.Messaging;
using Tms.Shared.Abstractions.Modules;

namespace Tms.Modules.Reporting.Core;

public enum NotificationCategory { Plan, Documents, Money, Fleet, Sales }

public sealed class NotificationRow
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string Code { get; set; } = "";
    public string Params { get; set; } = "{}";
    public NotificationCategory Category { get; set; }
    public WorkUrgency Urgency { get; set; }
    public DateTimeOffset At { get; set; }
    public bool Read { get; set; }
    public string? TargetType { get; set; }
    public Guid? TargetId { get; set; }
    public string? TargetNumber { get; set; }
    /// <summary>De-duplication key per user (an event delivered twice, or the same overdue invoice seen again).</summary>
    public string SourceKey { get; set; } = "";
}

public sealed record NotificationTargetDto(string Type, Guid? Id, string? Number);
public sealed record NotificationDto(Guid Id, MessageDto Message, NotificationCategory Category, WorkUrgency Urgency, DateTimeOffset At, bool Read,
    NotificationTargetDto? Target);
public sealed record NotificationsResponse(int Unread, IReadOnlyList<NotificationDto> Items);

internal sealed record UsersByRolesRequest(IReadOnlyList<string> Roles);
internal sealed record OrderLookupRequest(IReadOnlyList<Guid> OrderIds);
internal sealed record OrderLookupItem(Guid OrderId, string Number, string Route, Guid ClientId, string ClientName, string Status, Guid? OwnerUserId = null);

/// <summary>Per-user notifications raised from integration events (and newly overdue invoices).</summary>
public sealed class NotificationService(ReportingDbContext db, IModuleClient modules, ICurrentUser user, IClock clock)
{
    public async Task<IReadOnlyList<Guid>> RecipientsAsync(IReadOnlyList<string> roles, IReadOnlyList<Guid> orderIds, CancellationToken ct)
    {
        var ids = roles.Count == 0 ? [] : (await modules.SendAsync<IReadOnlyList<Guid>>("access/users/by-roles", new UsersByRolesRequest(roles), ct)).ToList();
        if (orderIds.Count > 0)
            ids.AddRange((await modules.SendAsync<IReadOnlyList<OrderLookupItem>>("transport/orders/lookup", new OrderLookupRequest(orderIds), ct))
                .Where(o => o.OwnerUserId is not null).Select(o => o.OwnerUserId!.Value));
        return ids.Distinct().ToList();
    }

    public async Task<string?> OrderNumberAsync(Guid? orderId, CancellationToken ct) => orderId is null ? null
        : (await modules.SendAsync<IReadOnlyList<OrderLookupItem>>("transport/orders/lookup", new OrderLookupRequest([orderId.Value]), ct)).SingleOrDefault()?.Number;

    public async Task NotifyAsync(IReadOnlyList<Guid> recipients, string sourceKey, string code, NotificationCategory category, WorkUrgency urgency,
        NotificationTargetDto? target, CancellationToken ct, params (string, object?)[] parameters)
    {
        if (recipients.Count == 0) return;
        var existing = await db.Notifications.Where(n => n.SourceKey == sourceKey && recipients.Contains(n.UserId)).Select(n => n.UserId).ToListAsync(ct);
        var json = JsonSerializer.Serialize(MessageDto.P(parameters));
        foreach (var userId in recipients.Except(existing))
            db.Notifications.Add(new NotificationRow
            {
                Id = Ids.New(), UserId = userId, SourceKey = sourceKey, Code = code, Params = json, Category = category, Urgency = urgency,
                At = clock.UtcNow, TargetType = target?.Type, TargetId = target?.Id, TargetNumber = target?.Number,
            });
        await db.SaveChangesAsync(ct);
    }

    public async Task<NotificationsResponse> FeedAsync(bool unreadOnly, int? limit, CancellationToken ct)
    {
        var mine = db.Notifications.AsNoTracking().Where(n => n.UserId == user.Id);
        var unread = await mine.CountAsync(n => !n.Read, ct);
        var rows = await mine.Where(n => !unreadOnly || !n.Read).OrderByDescending(n => n.At).Take(Math.Clamp(limit ?? 50, 1, 200)).ToListAsync(ct);
        return new NotificationsResponse(unread, rows.Select(n => new NotificationDto(n.Id,
            new MessageDto(n.Code, JsonSerializer.Deserialize<Dictionary<string, string>>(n.Params) ?? []), n.Category, n.Urgency, n.At, n.Read,
            n.TargetType is null ? null : new NotificationTargetDto(n.TargetType, n.TargetId, n.TargetNumber))).ToList());
    }

    public async Task MarkReadAsync(Guid id, CancellationToken ct)
    {
        var n = await db.Notifications.SingleOrDefaultAsync(x => x.Id == id && x.UserId == user.Id, ct) ?? throw new NotFoundException("notification", id);
        n.Read = true;
        await db.SaveChangesAsync(ct);
    }

    public async Task<int> MarkAllReadAsync(CancellationToken ct) =>
        await db.Notifications.Where(n => n.UserId == user.Id && !n.Read).ExecuteUpdateAsync(s => s.SetProperty(n => n.Read, true), ct);
}

// Local event copies (others are in Projections.cs).
public sealed record TripPlanRejected(Guid TripId, string Number, IReadOnlyList<string> Problems, IReadOnlyList<Guid> OrderIds) : IEvent;
public sealed record TripPlanAcknowledged(Guid TripId, string Number, int PlanVersion, string? DriverName, IReadOnlyList<Guid> OrderIds) : IEvent;

/// <summary>Who gets what: dispatchers for plan matters, reviewers for documents, accountants for money; order owners for their orders.</summary>
public sealed class NotificationHandlers(NotificationService n) :
    IEventHandler<TripPlanConfirmed>, IEventHandler<TripPlanRejected>, IEventHandler<TripPlanAcknowledged>, IEventHandler<DocumentUploaded>,
    IEventHandler<PaymentAllocated>, IEventHandler<OrderCancelled>
{
    public async Task HandleAsync(TripPlanConfirmed e, CancellationToken ct) =>
        await n.NotifyAsync(await n.RecipientsAsync([], e.OrderIds, ct), $"plan-confirmed-{e.TripId}-{e.PlanVersion}", "notify_plan_confirmed",
            NotificationCategory.Plan, WorkUrgency.Watch, new("trip", e.TripId, e.Number), ct, ("trip", e.Number), ("version", e.PlanVersion));

    public async Task HandleAsync(TripPlanRejected e, CancellationToken ct) =>
        await n.NotifyAsync(await n.RecipientsAsync([Roles.Dispatcher], e.OrderIds, ct), $"plan-rejected-{e.TripId}-{string.Join(',', e.Problems)}",
            "notify_plan_rejected", NotificationCategory.Plan, WorkUrgency.Today, new("trip", e.TripId, e.Number), ct, ("trip", e.Number), ("problems", e.Problems));

    public async Task HandleAsync(TripPlanAcknowledged e, CancellationToken ct) =>
        await n.NotifyAsync(await n.RecipientsAsync([Roles.Dispatcher], e.OrderIds, ct), $"plan-ack-{e.TripId}-{e.PlanVersion}", "notify_driver_acknowledged",
            NotificationCategory.Plan, WorkUrgency.Watch, new("trip", e.TripId, e.Number), ct, ("trip", e.Number), ("driver", e.DriverName), ("version", e.PlanVersion));

    public async Task HandleAsync(DocumentUploaded e, CancellationToken ct)
    {
        var number = await n.OrderNumberAsync(e.OrderId, ct);
        await n.NotifyAsync(await n.RecipientsAsync([Roles.Dispatcher, Roles.Accountant], e.OrderId is { } o ? [o] : [], ct), $"doc-{e.DocumentId}",
            "notify_document_submitted", NotificationCategory.Documents, WorkUrgency.Today,
            e.OrderId is { } oid ? new("order", oid, number) : new("document", e.DocumentId, null), ct,
            ("kind", e.Kind), ("order", number), ("uploadedBy", e.UploadedBy), ("via", e.UploadedVia));
    }

    public async Task HandleAsync(PaymentAllocated e, CancellationToken ct) =>
        await n.NotifyAsync(await n.RecipientsAsync([Roles.Accountant], e.OrderIds, ct), $"payment-{e.PaymentId}-{e.InvoiceId}-{e.AllocatedAt.UtcTicks}",
            "notify_payment_received", NotificationCategory.Money, WorkUrgency.Watch, new("invoice", e.InvoiceId, e.InvoiceNumber), ct,
            ("payment", e.PaymentNumber), ("invoice", e.InvoiceNumber), ("amount", e.Amount), ("currency", e.Currency));

    public async Task HandleAsync(OrderCancelled e, CancellationToken ct) =>
        await n.NotifyAsync(await n.RecipientsAsync([Roles.Dispatcher], [e.OrderId], ct), $"order-cancelled-{e.OrderId}", "notify_order_cancelled",
            NotificationCategory.Sales, WorkUrgency.Today, new("order", e.OrderId, e.Number), ct, ("order", e.Number), ("reason", e.Reason));
}
