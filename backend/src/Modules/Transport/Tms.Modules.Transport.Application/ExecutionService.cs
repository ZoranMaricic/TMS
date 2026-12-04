using Microsoft.EntityFrameworkCore;
using Tms.Modules.Transport.Core.Domain;
using Tms.Shared.Abstractions.Auth;
using Tms.Shared.Abstractions.Data;
using Tms.Shared.Abstractions.Exceptions;
using Tms.Shared.Abstractions.Kernel;
using Tms.Shared.Abstractions.Modules;

namespace Tms.Modules.Transport.Application;

public sealed class ExecutionService(ITransportDb db, IModuleClient modules, ICurrentUser user, IClock clock, IUnitOfWork uow,
    OrderService orders, PlanningService planning)
{
    public async Task<Guid> CurrentDriverIdAsync(CancellationToken ct)
    {
        var res = await modules.SendAsync<FleetDriverByUserResponse>("fleet/drivers/by-user", new FleetDriverByUserRequest(user.Id), ct);
        return res.DriverId ?? throw new ForbiddenException("driver_not_linked", "Your account is not linked to a driver in the fleet.");
    }

    public static void EnsureDriverTrip(Trip trip, Guid driverId)
    {
        if (trip.DriverId != driverId) throw new NotFoundException("trip", trip.Id);
    }

    /// <summary>Stop event from the driver app (driverId set) or recorded manually by a dispatcher.</summary>
    public async Task<StopEventResponse> RecordStopEventAsync(Guid tripId, Guid stopId, StopEventRequest req, Guid? driverId, CancellationToken ct)
    {
        return await uow.ExecuteAsync(async () =>
        {
            await db.LockTripAsync(tripId, ct);
            var trip = await planning.LoadTripAsync(tripId, ct);
            if (driverId is { } d) EnsureDriverTrip(trip, d);
            var now = clock.UtcNow;
            var at = req.OccurredAt is { } o && o <= now ? o.ToUniversalTime() : now;
            var outcome = trip.RecordStopEvent(stopId, req.Type, at);
            var stop = trip.Stop(stopId);
            if (!string.IsNullOrWhiteSpace(req.DelayReasonCode) && req.DelayReasonCode != stop.DelayReasonCode)
            {
                await CatalogCheck.EnsureOfferedAsync(modules, "delayReasons", req.DelayReasonCode, ct);
                stop.DelayReasonCode = req.DelayReasonCode;
            }
            if (!outcome.AlreadyRecorded)
            {
                var actor = driverId is null ? user.Name : trip.DriverName ?? user.Name;
                var actorKind = driverId is null ? "dispatcherManual" : "driver";
                var code = req.Type switch
                {
                    StopEventType.Arrived => "stop_arrived",
                    StopEventType.WorkDone => "stop_work_done",
                    _ => "stop_departed",
                };
                var stopKind = Mapping.StopKind(trip, stop);
                var orderIds = trip.Loads.Where(l => l.PickupStopId == stopId || l.DropStopId == stopId).Select(l => l.OrderId).Distinct().ToList();
                foreach (var orderId in orderIds)
                {
                    var order = await orders.LoadAsync(orderId, ct);
                    foreach (var load in outcome.PickedUp.Where(l => l.OrderId == orderId))
                        order.ApplyLegProgress(load.LegId, LegStatus.InTransit, at);
                    var deliveredNow = false;
                    foreach (var load in outcome.Delivered.Where(l => l.OrderId == orderId))
                        deliveredNow |= order.ApplyLegProgress(load.LegId, LegStatus.Delivered, at);
                    var legSeq = trip.Loads.Where(l => l.OrderId == orderId && (l.PickupStopId == stopId || l.DropStopId == stopId))
                        .Select(l => order.Legs.Single(g => g.Id == l.LegId).Seq).FirstOrDefault();
                    orders.Log(orderId, trip.Id, code, MessageDto.P(("stopKind", stopKind), ("city", stop.Location.City), ("leg", legSeq),
                        ("trip", trip.Number), ("note", req.Note)), actor, actorKind, at);
                    if (deliveredNow)
                    {
                        orders.Log(orderId, trip.Id, "order_delivered", MessageDto.P(("order", order.Number)), actor, actorKind, at);
                        db.Publish(new OrderDelivered(order.Id, order.Number, at));
                    }
                }
                db.Publish(new OrderFlowChanged(orderIds, trip.Id));
                if (outcome.TripCompleted)
                {
                    var allOrders = trip.Loads.Select(l => l.OrderId).Distinct().ToList();
                    orders.Log(null, trip.Id, "trip_completed", MessageDto.P(("trip", trip.Number)), actor, actorKind, at);
                    db.Publish(new TripCompleted(trip.Id, trip.Number, allOrders, at, trip.CarrierType.ToString().ToLowerInvariant(),
                        trip.SubcontractorId, trip.SubcontractorName));
                }
                await db.SaveChangesAsync(ct);
            }
            return new StopEventResponse(trip.Id, stopId, req.Type, outcome.AlreadyRecorded,
                req.Type switch { StopEventType.Arrived => stop.ArrivedAt!.Value, StopEventType.WorkDone => stop.WorkDoneAt!.Value, _ => stop.DepartedAt!.Value },
                stop.NextEvent, trip.ExecutionState);
        }, ct);
    }

    public async Task<DriverTripDetailDto> AcknowledgeAsync(Guid tripId, int version, CancellationToken ct)
    {
        var driverId = await CurrentDriverIdAsync(ct);
        var trip = await planning.LoadTripAsync(tripId, ct);
        EnsureDriverTrip(trip, driverId);
        if (trip.DriverAckVersion != version || version != trip.PlanVersion)
        {
            trip.Acknowledge(version, clock.UtcNow);
            orders.Log(null, trip.Id, "plan_acknowledged", MessageDto.P(("trip", trip.Number), ("version", version), ("driver", trip.DriverName)), actorKind: "driver");
            db.Publish(new TripPlanAcknowledged(trip.Id, trip.Number, version, trip.DriverName, trip.Loads.Select(l => l.OrderId).Distinct().ToList()));
            await db.SaveChangesAsync(ct);
        }
        return await DriverTripAsync(tripId, ct);
    }

    // ---------------- Driver queries ----------------

    public async Task<DriverTripsResponse> DriverTripsAsync(CancellationToken ct)
    {
        var driverId = await CurrentDriverIdAsync(ct);
        var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        var trips = await planning.Trips.AsNoTracking().AsSplitQuery()
            .Where(t => t.DriverId == driverId && t.PlanVersion > 0 && t.PlanDate >= today.AddDays(-7))
            .OrderBy(t => t.PlanDate).ThenBy(t => t.Number).ToListAsync(ct);
        var open = trips.Where(t => t.ExecutionState != TripExecutionState.Completed).ToList();
        var current = open.FirstOrDefault(t => t.ExecutionState == TripExecutionState.InProgress)
                      ?? open.FirstOrDefault(t => t.PlanDate <= today);
        return new DriverTripsResponse(
            current is null ? null : Card(current),
            open.Where(t => t != current).Select(Card).ToList(),
            trips.Where(t => t.ExecutionState == TripExecutionState.Completed).OrderByDescending(t => t.CompletedAt).Select(Card).ToList());
    }

    private static DriverTripCardDto Card(Trip t)
    {
        var stops = t.OrderedStops.ToList();
        var next = stops.FirstOrDefault(s => s.NextEvent is not null && s.WorkDoneAt is null) ?? stops.FirstOrDefault(s => s.NextEvent is not null);
        var idx = next is null ? stops.Count : stops.IndexOf(next) + 1;
        var onBoard = t.Loads.Where(l => t.Stop(l.PickupStopId).WorkDoneAt is not null && t.Stop(l.DropStopId).WorkDoneAt is null).Sum(l => l.Pallets ?? 0);
        var route = string.Join(" → ", stops.Select(s => s.Location.City).Distinct());
        return new DriverTripCardDto(t.Id, t.Number, t.PlanDate, t.VehicleLabel, t.Stage,
            next is null ? null : new DriverNextStopDto(next.Id, next.Seq, Mapping.StopKind(t, next), next.Location.City, next.Location.Name, next.WindowFrom, next.WindowTo),
            idx, stops.Count, onBoard, t.DriverMustAcknowledge, t.PlanVersion, t.DriverAckVersion,
            t.DriverMustAcknowledge ? t.LastChangeReason : null, route, t.CompletedAt);
    }

    public async Task<DriverTripDetailDto> DriverTripAsync(Guid tripId, CancellationToken ct)
    {
        var driverId = await CurrentDriverIdAsync(ct);
        var t = await planning.Trips.AsNoTracking().AsSplitQuery().SingleOrDefaultAsync(x => x.Id == tripId, ct) ?? throw new NotFoundException("trip", tripId);
        EnsureDriverTrip(t, driverId);
        if (t.PlanVersion == 0) throw new NotFoundException("trip", tripId);

        // Hand-over at a transshipment stop: the trip that carries the next leg of the lot.
        var lotIds = t.Loads.Select(l => l.LotId).Distinct().ToList();
        var lots = await db.Lots.AsNoTracking().Include(l => l.Legs).Where(l => lotIds.Contains(l.Id)).ToListAsync(ct);
        var nextLegIds = new Dictionary<Guid, Guid>();
        foreach (var load in t.Loads)
        {
            var lot = lots.Single(l => l.Id == load.LotId);
            var leg = lot.Legs.Single(g => g.Id == load.LegId);
            var next = lot.Legs.FirstOrDefault(g => g.Seq == leg.Seq + 1);
            if (next is not null) nextLegIds[load.Id] = next.Id;
        }
        var nextTrips = await db.TripLoads.AsNoTracking().Where(l => nextLegIds.Values.Contains(l.LegId))
            .Join(db.Trips, l => l.TripId, tr => tr.Id, (l, tr) => new { l.LegId, tr.Number }).ToListAsync(ct);

        var stops = t.OrderedStops;
        var current = stops.FirstOrDefault(s => s.NextEvent is not null);
        return new DriverTripDetailDto(t.Id, t.Number, t.PlanDate, t.VehicleLabel, t.TrailerLabel, t.Stage, t.PlanVersion,
            t.DriverAckVersion, t.DriverMustAcknowledge, t.DriverMustAcknowledge ? t.LastChangeReason : null,
            stops.Select(s => new DriverStopDto(s.Id, s.Seq, Mapping.StopKind(t, s), s.Location.Dto(), s.WindowFrom, s.WindowTo,
                s.PlannedArrival, s.ContactName, s.ContactPhone, s.Instructions,
                t.Loads.Where(l => l.PickupStopId == s.Id).Select(l => new DriverGoodsDto(l.OrderNumber, l.LotCode, l.Pallets, l.MassKg, "load", null))
                    .Concat(t.Loads.Where(l => l.DropStopId == s.Id).Select(l =>
                    {
                        var nt = nextLegIds.TryGetValue(l.Id, out var nl) ? nextTrips.FirstOrDefault(x => x.LegId == nl)?.Number : null;
                        return new DriverGoodsDto(l.OrderNumber, l.LotCode, l.Pallets, l.MassKg, "unload", nt);
                    })).ToList(),
                s.ArrivedAt, s.WorkDoneAt, s.DepartedAt, s.NextEvent, current?.Id == s.Id)).ToList());
    }
}
