using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tms.Modules.Transport.Application;
using Tms.Shared.Abstractions.Modules;
using Tms.Shared.Infrastructure.Data;
using Tms.Shared.Infrastructure.Messaging;
using Tms.Shared.Infrastructure.Tenancy;

namespace Tms.Modules.Transport.Infrastructure;

public static class TransportInfrastructure
{
    public static IServiceCollection AddTransportInfrastructure(this IServiceCollection services)
    {
        const string schema = TransportDbContext.SchemaName;
        services.AddModuleDbContext<TransportDbContext>(schema);
        services.AddScoped<ITransportDb>(sp => sp.GetRequiredService<TransportDbContext>());
        services.AddScoped<OrderService>();
        services.AddScoped<PlanningService>();
        services.AddScoped<ExecutionService>();
        services.AddScoped<TransportQueries>();
        services.AddScoped<ListService>();
        services.AddScoped<NetworkQueries>();
        services.AddModuleRequest<CarrierStatsRequest, IReadOnlyList<CarrierTripStat>>("transport/carriers/stats",
            (sp, r, ct) => sp.GetRequiredService<NetworkQueries>().CarrierStatsAsync(r, ct));
        services.AddModuleRequest<DriverDaysAbroadRequest, IReadOnlyList<DriverDaysAbroadItem>>("transport/drivers/days-abroad",
            (sp, r, ct) => sp.GetRequiredService<NetworkQueries>().DriverDaysAbroadAsync(r, ct));
        services.AddModuleRequest<AssignCarrierRequest, AssignCarrierResponse>("transport/trips/assign-carrier",
            (sp, r, ct) => sp.GetRequiredService<PlanningService>().AssignCarrierAsync(r, ct));
        services.AddModuleRequest<TripsInRangeRequest, IReadOnlyList<TripInRangeItem>>("transport/trips/in-range",
            (sp, r, ct) => sp.GetRequiredService<ListService>().TripsInRangeAsync(r.From, r.To, ct));
        services.AddScoped<ITenantSeeder, TransportSeeder>();

        services.AddEventHandler<DocumentReviewed, DocumentReviewedHandler>(schema);
        services.AddEventHandler<DocumentUploaded, DocumentUploadedHandler>(schema);
        services.AddEventHandler<InvoiceIssued, InvoiceIssuedHandler>(schema);

        services.AddModuleRequest<CreateOrderFromQuoteRequest, CreateOrderFromQuoteResponse>("transport/orders/create-from-quote",
            (sp, r, ct) => sp.GetRequiredService<OrderService>().CreateFromQuoteAsync(r, ct));
        services.AddModuleRequest<OrderBillingInfoRequest, OrderBillingInfoResponse>("transport/orders/billing-info",
            (sp, r, ct) => sp.GetRequiredService<TransportQueries>().BillingInfoAsync(r.OrderId, ct));
        services.AddModuleRequest<OrderLookupRequest, IReadOnlyList<OrderLookupItem>>("transport/orders/lookup",
            (sp, r, ct) => sp.GetRequiredService<TransportQueries>().LookupAsync(r.OrderIds, ct));
        services.AddModuleRequest<DeliveredOrdersRequest, DeliveredOrdersResponse>("transport/orders/delivered",
            (sp, r, ct) => sp.GetRequiredService<TransportQueries>().DeliveredAsync(r.Since, ct));
        services.AddModuleRequest<TripInfoRequest, TripInfoResponse>("transport/trips/info",
            (sp, r, ct) => sp.GetRequiredService<TransportQueries>().TripInfoAsync(r.TripId, ct));
        services.AddModuleRequest<DriverTripContextRequest, DriverTripContextResponse>("transport/trips/driver-context",
            (sp, r, ct) => sp.GetRequiredService<TransportQueries>().DriverContextAsync(r, ct));
        services.AddModuleRequest<WorkItemsRequest, WorkItemsResponse>("transport/reporting/work-items",
            (sp, r, ct) => sp.GetRequiredService<TransportQueries>().WorkItemsAsync(r.Today, ct));
        services.AddModuleRequest<ActiveOrdersRequest, ActiveOrdersResponse>("transport/reporting/order-flows",
            (sp, r, ct) => sp.GetRequiredService<TransportQueries>().OrderFlowsAsync(r, ct));
        services.AddModuleRequest<CancelOrderStepRequest, CancelOrderStepResponse>("transport/orders/cancel",
            (sp, r, ct) => sp.GetRequiredService<OrderService>().CancelAsync(r, sp.GetRequiredService<PlanningService>(), ct));
        services.AddModuleRequest<OrderLegsRequest, OrderLegsResponse>("transport/orders/legs",
            (sp, r, ct) => sp.GetRequiredService<TransportQueries>().OrderLegsAsync(r.OrderIds, ct));
        services.AddModuleRequest<SearchRequest, SearchResponse>("transport/search",
            (sp, r, ct) => sp.GetRequiredService<TransportQueries>().SearchAsync(r.Query, r.Limit, ct));
        services.AddModuleRequest<CodeUsageRequest, IReadOnlyList<CodeUsageItem>>("transport/catalog/usage", async (sp, r, ct) =>
        {
            var db = sp.GetRequiredService<TransportDbContext>();
            var codes = r.List switch
            {
                "goodsTypes" => await db.Lots.Where(l => l.GoodsTypeCode != null).Select(l => l.GoodsTypeCode!).ToListAsync(ct),
                "packaging" => await db.Lots.Where(l => l.PackagingCode != null).Select(l => l.PackagingCode!).ToListAsync(ct),
                "delayReasons" => await db.Trips.SelectMany(t => t.Stops).Where(s => s.DelayReasonCode != null).Select(s => s.DelayReasonCode!).ToListAsync(ct),
                _ => [],
            };
            return codes.GroupBy(c => c).Select(g => new CodeUsageItem(g.Key, g.Count())).ToList();
        });
        return services;
    }
}

public sealed record CodeUsageRequest(string List);
public sealed record CodeUsageItem(string Code, int Count);
