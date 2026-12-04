using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Tms.Modules.Transport.Application;
using Tms.Modules.Transport.Core.Domain;
using Tms.Modules.Transport.Infrastructure;
using Tms.Shared.Abstractions.Auth;
using Tms.Shared.Abstractions.Exceptions;
using Tms.Shared.Abstractions.Modules;
using Tms.Shared.Infrastructure.Web;

namespace Tms.Modules.Transport.Api;

public sealed class TransportModule : IModule
{
    public string Name => "transport";

    public void Register(IServiceCollection services, IConfiguration configuration) => services.AddTransportInfrastructure();

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        MapOrders(endpoints);
        MapTrips(endpoints);
        MapDriver(endpoints);
    }

    private static void MapOrders(IEndpointRouteBuilder e)
    {
        var g = e.MapApiGroup("/api/orders", "Orders", Policies.Office);
        g.MapGet("/", async (OrderStatus? status, string? search, string? team, Guid? clientId, Guid? ownerUserId, ToCashState? toCashState,
                TransportMode? transportMode, Realization? realization, InvoicingState? invoicing, PaymentState? payment, OrderDateField? dateField,
                DateOnly? from, DateOnly? to, bool? hasProblem, int? page, int? pageSize, ListService s, HttpContext http, CancellationToken ct) =>
            {
                var result = await s.OrdersAsync(new ListOrdersQuery(status, search, team, clientId, ownerUserId, toCashState, transportMode, realization,
                    invoicing, payment, dateField, from, to, hasProblem, page, pageSize), ct);
                http.Response.Headers["X-Total-Count"] = result.Total.ToString(System.Globalization.CultureInfo.InvariantCulture);
                return TypedResults.Ok(result.Items);
            }).WithName("listOrders")
            .WithSummary("List orders with process, documents, billing and problem state; paged (page, pageSize ≤ 200, default 50), total in the X-Total-Count header");
        g.MapPost("/bulk/owner", async (BulkOwnerRequest req, OrderService s, CancellationToken ct) => TypedResults.Ok(await s.BulkOwnerAsync(req, ct)))
            .WithName("bulkChangeOrderOwner").WithSummary("Change the owner of several orders (owner must be an active office user)")
            .RequireAuthorization(Policies.OrdersAssign);
        g.MapPost("/", async (CreateOrderRequest req, OrderService s, CancellationToken ct) =>
            {
                var o = await s.CreateAsync(req, ct);
                return TypedResults.Created($"/api/orders/{o.Id}", o);
            }).WithName("createOrder").WithSummary("Create a draft order directly (no quote); an empty body creates a blank draft").RequireAuthorization(Policies.SalesWrite).WithIdempotency();
        g.MapGet("/by-number/{number}", async (string number, OrderService s, CancellationToken ct) => TypedResults.Ok(await s.GetByNumberAsync(number, ct)))
            .WithName("getOrderByNumber").WithSummary("Order detail by number (e.g. N-2026-0184)");
        g.MapGet("/{id:guid}", async (Guid id, OrderService s, CancellationToken ct) => TypedResults.Ok(await s.GetAsync(id, ct)))
            .WithName("getOrder").WithSummary("Order detail with lots, legs and trips");
        g.MapPut("/{id:guid}", async (Guid id, UpdateOrderRequest req, OrderService s, CancellationToken ct) => TypedResults.Ok(await s.UpdateAsync(id, req, ct)))
            .WithName("updateOrder").WithSummary("Update a draft order").RequireAuthorization(Policies.SalesWrite);
        g.MapGet("/{id:guid}/readiness", async (Guid id, OrderService s, CancellationToken ct) => TypedResults.Ok(await s.ReadinessAsync(id, ct)))
            .WithName("getOrderReadiness").WithSummary("Checklist for handing the order over to operations");
        g.MapPost("/{id:guid}/handover", async (Guid id, OrderService s, CancellationToken ct) => TypedResults.Ok(await s.HandOverAsync(id, ct)))
            .WithName("handOverOrder").WithSummary("Hand the order over to operations (creates legs; lots appear in the planner)")
            .RequireAuthorization(Policies.SalesWrite).WithIdempotency();
        g.MapGet("/{id:guid}/history", async (Guid id, OrderService s, CancellationToken ct) => TypedResults.Ok(await s.HistoryAsync(id, ct)))
            .WithName("getOrderHistory").WithSummary("Operational events and changes (side panel)");
        g.MapPost("/{id:guid}/lots", async (Guid id, LotInput req, OrderService s, CancellationToken ct) => TypedResults.Ok(await s.AddLotAsync(id, req, ct)))
            .WithName("addOrderLot").WithSummary("Add a shipment / cargo lot").RequireAuthorization(Policies.OrdersWrite);

        var lots = e.MapApiGroup("/api/lots", "Orders", Policies.Office);
        lots.MapPut("/{id:guid}", async (Guid id, UpdateLotRequest req, OrderService s, CancellationToken ct) => TypedResults.Ok(await s.UpdateLotAsync(id, req, ct)))
            .WithName("updateLot").WithSummary("Update cargo of a lot (unknown mass stays null, never 0)").RequireAuthorization(Policies.OrdersWrite);
        lots.MapDelete("/{id:guid}", async (Guid id, OrderService s, CancellationToken ct) => { await s.DeleteLotAsync(id, ct); return TypedResults.NoContent(); })
            .WithName("deleteLot").WithSummary("Remove a lot from a draft order").RequireAuthorization(Policies.OrdersWrite);
        lots.MapPost("/{id:guid}/split", async (Guid id, SplitLotRequest req, OrderService s, CancellationToken ct) => TypedResults.Ok(await s.SplitLotAsync(id, req, ct)))
            .WithName("splitLot").WithSummary("Split pallets off a lot into a new lot").RequireAuthorization(Policies.DispatchWrite);

        var legs = e.MapApiGroup("/api/legs", "Planning", Policies.Office);
        legs.MapPost("/{id:guid}/split", async (Guid id, SplitLegRequest req, OrderService s, CancellationToken ct) => TypedResults.Ok(await s.SplitLegAsync(id, req, ct)))
            .WithName("splitLeg").WithSummary("Add a transshipment point: split a leg into two").RequireAuthorization(Policies.DispatchWrite);

        legs.MapPut("/{id:guid}", async (Guid id, UpdateLegRequest req, OrderService s, CancellationToken ct) => TypedResults.Ok(await s.UpdateLegAsync(id, req, ct)))
            .WithName("updateLeg").WithSummary("Set the road distance of a leg (used by the pallet-km revenue rule)").RequireAuthorization(Policies.OrdersWrite);

        var planning = e.MapApiGroup("/api/planning", "Planning", Policies.Office);
        planning.MapGet("/legs", async (DateOnly? until, PlanningService s, CancellationToken ct) => TypedResults.Ok(await s.PlanningLegsAsync(until, ct)))
            .WithName("listPlanningLegs").WithSummary("Goods to plan: legs without a confirmed trip (planner column 1)");
    }

    private static void MapTrips(IEndpointRouteBuilder e)
    {
        var g = e.MapApiGroup("/api/trips", "Trips", Policies.Office);
        g.MapGet("/", async (DateOnly? date, DateOnly? from, DateOnly? to, TripPlanState? state, bool? active, CarrierType? carrierType, bool? hasProblem,
                ListService s, CancellationToken ct) => TypedResults.Ok(await s.TripsAsync(date, from, to, state, active, carrierType, hasProblem, ct)))
            .WithName("listTrips").WithSummary("List trips with order numbers, current position (now/next) and the most urgent problem");
        g.MapPost("/", async (CreateTripRequest req, PlanningService s, CancellationToken ct) =>
            {
                var t = await s.CreateTripAsync(req, ct);
                return TypedResults.Created($"/api/trips/{t.Id}", t);
            }).WithName("createTrip").WithSummary("Create a draft trip").RequireAuthorization(Policies.DispatchWrite).WithIdempotency();
        g.MapGet("/by-number/{number}", async (string number, PlanningService s, CancellationToken ct) => TypedResults.Ok(await s.GetTripByNumberAsync(number, ct)))
            .WithName("getTripByNumber").WithSummary("Trip by number (e.g. T-0412)");
        g.MapGet("/{id:guid}", async (Guid id, PlanningService s, CancellationToken ct) => TypedResults.Ok(await s.GetTripAsync(id, ct)))
            .WithName("getTrip").WithSummary("Trip with stops, loads, capacity per segment and live plan problems");
        g.MapPut("/{id:guid}", async (Guid id, UpdateTripRequest req, PlanningService s, CancellationToken ct) => TypedResults.Ok(await s.UpdateTripAsync(id, req, ct)))
            .WithName("updateTrip").WithSummary("Change resources / carrier (plan returns to draft)").RequireAuthorization(Policies.DispatchWrite);
        g.MapDelete("/{id:guid}", async (Guid id, PlanningService s, CancellationToken ct) => { await s.DeleteTripAsync(id, ct); return TypedResults.NoContent(); })
            .WithName("deleteTrip").WithSummary("Delete a never-confirmed draft trip").RequireAuthorization(Policies.DispatchWrite);
        g.MapPost("/{id:guid}/loads", async (Guid id, AssignLegRequest req, PlanningService s, CancellationToken ct) => TypedResults.Ok(await s.AssignLegAsync(id, req, ct)))
            .WithName("assignLegToTrip").WithSummary("Assign a leg to the trip (stops are created when not given)").RequireAuthorization(Policies.DispatchWrite);
        g.MapDelete("/{id:guid}/loads/{loadId:guid}", async (Guid id, Guid loadId, PlanningService s, CancellationToken ct) => TypedResults.Ok(await s.RemoveLoadAsync(id, loadId, ct)))
            .WithName("removeTripLoad").WithSummary("Take a leg off the trip").RequireAuthorization(Policies.DispatchWrite);
        g.MapPut("/{id:guid}/stops/order", async (Guid id, ReorderStopsRequest req, PlanningService s, CancellationToken ct) => TypedResults.Ok(await s.ReorderStopsAsync(id, req, ct)))
            .WithName("reorderTripStops").WithSummary("Change the order of stops").RequireAuthorization(Policies.DispatchWrite);
        g.MapPut("/{id:guid}/stops/{stopId:guid}", async (Guid id, Guid stopId, UpdateStopRequest req, PlanningService s, CancellationToken ct) => TypedResults.Ok(await s.UpdateStopAsync(id, stopId, req, ct)))
            .WithName("updateTripStop").WithSummary("Change stop times, instructions and contact").RequireAuthorization(Policies.DispatchWrite);
        g.MapPost("/{id:guid}/plan/validate", async (Guid id, PlanningService s, CancellationToken ct) => TypedResults.Ok(await s.ValidateAsync(id, ct)))
            .WithName("validateTripPlan").WithSummary("draft → validated: check the plan and list problems").RequireAuthorization(Policies.DispatchWrite);
        g.MapPost("/{id:guid}/plan/confirm", async (Guid id, ConfirmPlanRequest req, PlanningService s, CancellationToken ct) =>
            {
                var outcome = await s.ConfirmAsync(id, req, ct);
                if (!outcome.Confirmed)
                    throw new ConflictException("plan_conflict", $"The plan was not confirmed: {outcome.Problems.Count} problem(s) to resolve.")
                        .P("count", outcome.Problems.Count)
                        .With("problems", outcome.Problems.Select(p => new PlanProblemDto(p.Code, p.Params, p.StopId, p.Segment, p.ResourceType, p.ResourceId)).ToList())
                        .With("tripVersion", outcome.Trip.Version);
                return TypedResults.Ok(new ConfirmPlanResponse(outcome.Trip.Stage, outcome.Trip.PlanVersion, outcome.Trip));
            })
            .WithName("confirmTripPlan")
            .WithSummary("validated → confirmed (reserves goods and resources in one transaction) or 409 plan_conflict with `problems`")
            .RequireAuthorization(Policies.DispatchWrite).WithIdempotency();
        g.MapGet("/{id:guid}/plan/versions", async (Guid id, PlanningService s, CancellationToken ct) => TypedResults.Ok(await s.VersionsAsync(id, ct)))
            .WithName("listTripPlanVersions").WithSummary("Confirmed plan versions");
        g.MapPost("/{id:guid}/stops/{stopId:guid}/events", async (Guid id, Guid stopId, StopEventRequest req, ExecutionService s, CancellationToken ct) =>
                TypedResults.Ok(await s.RecordStopEventAsync(id, stopId, req, null, ct)))
            .WithName("recordTripStopEvent").WithSummary("Record a stop event manually (dispatcher)").RequireAuthorization(Policies.DispatchWrite).WithIdempotency();
    }

    private static void MapDriver(IEndpointRouteBuilder e)
    {
        var g = e.MapApiGroup("/api/driver/trips", "Driver", Policies.Driver);
        g.MapGet("/", async (ExecutionService s, CancellationToken ct) => TypedResults.Ok(await s.DriverTripsAsync(ct)))
            .WithName("listMyTrips").WithSummary("My trips: current, upcoming and the last 7 days");
        g.MapGet("/{id:guid}", async (Guid id, ExecutionService s, CancellationToken ct) => TypedResults.Ok(await s.DriverTripAsync(id, ct)))
            .WithName("getMyTrip").WithSummary("Trip timeline for the driver (no prices)");
        g.MapPost("/{id:guid}/acknowledge", async (Guid id, AcknowledgePlanRequest req, ExecutionService s, CancellationToken ct) =>
                TypedResults.Ok(await s.AcknowledgeAsync(id, req.PlanVersion, ct)))
            .WithName("acknowledgeMyTripPlan").WithSummary("Acknowledge the current plan version (driver has seen it)").WithIdempotency(required: true);
        g.MapPost("/{id:guid}/stops/{stopId:guid}/events", async (Guid id, Guid stopId, StopEventRequest req, ExecutionService s, CancellationToken ct) =>
            {
                var driverId = await s.CurrentDriverIdAsync(ct);
                return TypedResults.Ok(await s.RecordStopEventAsync(id, stopId, req, driverId, ct));
            })
            .WithName("recordMyStopEvent").WithSummary("Report arrival / work done (loading or unloading) / departure").WithIdempotency(required: true);
    }
}
