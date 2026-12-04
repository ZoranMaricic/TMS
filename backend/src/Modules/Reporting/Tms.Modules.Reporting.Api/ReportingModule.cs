using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Tms.Modules.Reporting.Core;
using Tms.Shared.Abstractions.Auth;
using Tms.Shared.Abstractions.Modules;
using Tms.Shared.Infrastructure.Data;
using Tms.Shared.Infrastructure.Messaging;
using Tms.Shared.Infrastructure.Tenancy;
using Tms.Shared.Infrastructure.Web;

namespace Tms.Modules.Reporting.Api;

public sealed class ReportingModule : IModule
{
    public string Name => "reporting";

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        const string schema = ReportingDbContext.SchemaName;
        services.AddModuleDbContext<ReportingDbContext>(schema);
        services.AddScoped<ReportingComposer>();
        services.AddScoped<ReportingProjector>();
        services.AddScoped<ReportingService>();
        services.AddScoped<ProblemLookup>();
        services.AddScoped<ResultsService>();
        services.AddScoped<NotificationService>();
        services.AddScoped<NotificationHandlers>();
        services.AddModuleRequest<ProblemsRequest, IReadOnlyList<ProblemItem>>("reporting/orders/problems",
            (sp, r, ct) => sp.GetRequiredService<ProblemLookup>().ForOrdersAsync(r.Ids, ct));
        services.AddModuleRequest<ProblemsRequest, IReadOnlyList<ProblemItem>>("reporting/trips/problems",
            (sp, r, ct) => sp.GetRequiredService<ProblemLookup>().ForTripsAsync(r.Ids, ct));
        services.AddEventHandler<TripPlanConfirmed, NotificationHandlers>(schema);
        services.AddEventHandler<TripPlanRejected, NotificationHandlers>(schema);
        services.AddEventHandler<TripPlanAcknowledged, NotificationHandlers>(schema);
        services.AddEventHandler<DocumentUploaded, NotificationHandlers>(schema);
        services.AddEventHandler<PaymentAllocated, NotificationHandlers>(schema);
        services.AddEventHandler<OrderCancelled, NotificationHandlers>(schema);
        services.AddScoped<ITenantSeeder, ReportingSeeder>();
        if (configuration.GetValue("Reporting:BackgroundRefresh", true)) services.AddHostedService<ReportingRefresher>();
        services.AddEventHandler<OrderHandedOver, ReportingEventHandlers>(schema);
        services.AddEventHandler<OrderFlowChanged, ReportingEventHandlers>(schema);
        services.AddEventHandler<TripPlanConfirmed, ReportingEventHandlers>(schema);
        services.AddEventHandler<OrderDelivered, ReportingEventHandlers>(schema);
        services.AddEventHandler<TripCompleted, ReportingEventHandlers>(schema);
        services.AddEventHandler<OrderCancelled, ReportingEventHandlers>(schema);
        services.AddEventHandler<DocumentUploaded, ReportingEventHandlers>(schema);
        services.AddEventHandler<DocumentReviewed, ReportingEventHandlers>(schema);
        services.AddEventHandler<InvoiceIssued, ReportingEventHandlers>(schema);
        services.AddEventHandler<PaymentAllocated, ReportingEventHandlers>(schema);
        services.AddEventHandler<FleetScheduleChanged, ReportingEventHandlers>(schema);
    }

    public void MapEndpoints(IEndpointRouteBuilder e)
    {
        var w = e.MapApiGroup("/api/work-overview", "Reporting", Policies.Office);
        w.MapGet("/", async (WorkCategory? category, ReportingService s, CancellationToken ct) => TypedResults.Ok(await s.WorkOverviewAsync(category, ct)))
            .WithName("getWorkOverview").WithSummary("Work overview: the needs-action inbox (urgency urgent/today/watch, one action each) + KPI counters");

        var search = e.MapApiGroup("/api/search", "Reporting", Policies.Office);
        search.MapGet("/", async (string q, ReportingService s, CancellationToken ct) => TypedResults.Ok(await s.SearchAsync(q, ct)))
            .WithName("search").WithSummary("Ctrl+K search: orders, trips, vehicles, drivers, partners, invoices (grouped by type)");

        var r = e.MapApiGroup("/api/reporting", "Reporting", Policies.Office);
        r.MapGet("/weekly-results", async (DateOnly from, DateOnly to, ResultsService s, CancellationToken ct) => TypedResults.Ok(await s.WeeklyAsync(from, to, ct)))
            .WithName("getWeeklyResults")
            .WithSummary("Revenue (allocated to trips) and cost per trip start week (Mon–Sun); costIsActual = every cost of the week's trips is actual")
            .RequireAuthorization(Policies.FinanceRead);
        r.MapGet("/month-summary", async (string? month, ResultsService s, CancellationToken ct) => TypedResults.Ok(await s.MonthAsync(month, ct)))
            .WithName("getMonthSummary").WithSummary("Month (YYYY-MM, default current): revenue, expected result, margin, closed settlements; receivables are as of today")
            .RequireAuthorization(Policies.FinanceRead);

        var n = e.MapApiGroup("/api/me/notifications", "Me", Policies.Office);
        n.MapGet("/", async (bool? unreadOnly, int? limit, NotificationService s, CancellationToken ct) => TypedResults.Ok(await s.FeedAsync(unreadOnly ?? false, limit, ct)))
            .WithName("listNotifications").WithSummary("My notifications (newest first, limit ≤ 200) and the unread count");
        n.MapPost("/{id:guid}/read", async (Guid id, NotificationService s, CancellationToken ct) => { await s.MarkReadAsync(id, ct); return TypedResults.NoContent(); })
            .WithName("markNotificationRead");
        n.MapPost("/read-all", async (NotificationService s, CancellationToken ct) => { await s.MarkAllReadAsync(ct); return TypedResults.NoContent(); })
            .WithName("markAllNotificationsRead");
        r.MapGet("/kpis", async (ReportingService s, CancellationToken ct) => TypedResults.Ok(await s.KpisAsync(ct)))
            .WithName("getKpis").WithSummary("KPI counters (goods to plan, plan conflicts, missing documents, overdue invoices)");
        r.MapGet("/my-orders", async (string? scope, ReportingService s, CancellationToken ct) => TypedResults.Ok(await s.OrderFlowsAsync(scope ?? "team", ct)))
            .WithName("listMyActiveOrders").WithSummary("My active orders with the 4-segment flow bar (scope = team | all)");
        r.MapGet("/orders/{orderId:guid}/flow", async (Guid orderId, ReportingService s, CancellationToken ct) => TypedResults.Ok(await s.OrderFlowAsync(orderId, ct)))
            .WithName("getOrderFlow").WithSummary("Flow bar of one order: plan · execution · documents · billing");
    }
}
