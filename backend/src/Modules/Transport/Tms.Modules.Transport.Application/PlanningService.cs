using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tms.Modules.Transport.Core.Domain;
using Tms.Shared.Abstractions.Auth;
using Tms.Shared.Abstractions.Data;
using Tms.Shared.Abstractions.Exceptions;
using Tms.Shared.Abstractions.Kernel;
using Tms.Shared.Abstractions.Modules;

namespace Tms.Modules.Transport.Application;

public sealed record ConfirmOutcome(bool Confirmed, TripDetailDto Trip, IReadOnlyList<PlanProblem> Problems);

public sealed class PlanningService(ITransportDb db, IModuleClient modules, ICurrentUser user, IClock clock, IUnitOfWork uow, OrderService orders)
{
    internal IQueryable<Trip> Trips => db.Trips.Include(t => t.Stops).Include(t => t.Loads);

    public async Task<Trip> LoadTripAsync(Guid id, CancellationToken ct) =>
        await Trips.SingleOrDefaultAsync(t => t.Id == id, ct) ?? throw new NotFoundException("trip", id);

    // ---------------- Queries ----------------

    public async Task<IReadOnlyList<PlanningLegDto>> PlanningLegsAsync(DateOnly? until, CancellationToken ct)
    {
        var active = await db.Orders.AsNoTracking().AsSplitQuery().Include(o => o.Lots).ThenInclude(l => l.Legs)
            .Where(o => o.Status == OrderStatus.Active && o.Lots.Any(l => l.Legs.Any(g => g.Status == LegStatus.Unplanned)))
            .ToListAsync(ct);
        var legIds = active.SelectMany(o => o.Legs).Where(l => l.Status == LegStatus.Unplanned).Select(l => l.Id).ToList();
        var drafts = await db.TripLoads.AsNoTracking().Where(l => legIds.Contains(l.LegId) && !l.IsCurrent)
            .Join(db.Trips, l => l.TripId, t => t.Id, (l, t) => new { l.LegId, t.Id, t.Number }).ToListAsync(ct);
        var draftByLeg = drafts.GroupBy(d => d.LegId).ToDictionary(g => g.Key, g => g.First());

        var result = new List<PlanningLegDto>();
        foreach (var o in active)
        foreach (var lot in o.Lots)
        foreach (var leg in lot.Legs.Where(l => l.Status == LegStatus.Unplanned))
        {
            if (until is { } u && leg.ReadyFrom is { } rf && DateOnly.FromDateTime(rf.UtcDateTime) > u) continue;
            var warnings = new List<string>();
            if (lot.MassKg is null) warnings.Add("mass_unknown");
            if (lot.Pallets is null) warnings.Add("pallets_unknown");
            var d = draftByLeg.GetValueOrDefault(leg.Id);
            result.Add(new PlanningLegDto(leg.Id, leg.Seq, lot.Legs.Count, lot.Id, lot.Code, o.Id, o.Number, o.ClientName,
                leg.From.Dto(), leg.To.Dto(), lot.Pallets, lot.MassKg, lot.Ldm, lot.Adr, leg.ReadyFrom, leg.ReadyTo, leg.DueFrom, leg.DueTo,
                lot.SplitFromPallets, d?.Id, d?.Number, warnings));
        }
        return result.OrderBy(r => r.ReadyFrom ?? DateTimeOffset.MaxValue).ThenBy(r => r.OrderNumber).ToList();
    }

    public async Task<IReadOnlyList<TripListItemDto>> ListTripsAsync(DateOnly? date, DateOnly? from, DateOnly? to, TripPlanState? state, bool? active, CancellationToken ct)
    {
        var q = Trips.AsNoTracking().AsSplitQuery();
        if (date is not null) q = q.Where(t => t.PlanDate == date);
        if (from is not null) q = q.Where(t => t.PlanDate >= from);
        if (to is not null) q = q.Where(t => t.PlanDate <= to);
        if (state is not null) q = q.Where(t => t.PlanState == state);
        if (active == true) q = q.Where(t => t.ExecutionState != TripExecutionState.Completed);
        var list = await q.OrderBy(t => t.PlanDate).ThenBy(t => t.Number).Take(300).ToListAsync(ct);
        return list.Select(t => t.ToListItem()).ToList();
    }

    public async Task<TripDetailDto> GetTripAsync(Guid id, CancellationToken ct)
    {
        var trip = await Trips.AsNoTracking().AsSplitQuery().SingleOrDefaultAsync(t => t.Id == id, ct) ?? throw new NotFoundException("trip", id);
        return trip.ToDetail(await ProblemsAsync(trip, ct));
    }

    public async Task<TripDetailDto> GetTripByNumberAsync(string number, CancellationToken ct)
    {
        var id = await db.Trips.Where(t => t.Number == number).Select(t => (Guid?)t.Id).SingleOrDefaultAsync(ct) ?? throw new NotFoundException("trip", number);
        return await GetTripAsync(id, ct);
    }

    public async Task<IReadOnlyList<PlanVersionDto>> VersionsAsync(Guid tripId, CancellationToken ct) =>
        await db.PlanVersions.AsNoTracking().Where(v => v.TripId == tripId).OrderByDescending(v => v.VersionNo)
            .Select(v => new PlanVersionDto(v.VersionNo, v.ConfirmedAt, v.ConfirmedBy, v.Reason)).ToListAsync(ct);

    /// <summary>Live problems: domain rules + Fleet availability (drafts never block resources).</summary>
    public async Task<IReadOnlyList<PlanProblem>> ProblemsAsync(Trip trip, CancellationToken ct)
    {
        if (trip.PlanState == TripPlanState.Confirmed || trip.ExecutionState == TripExecutionState.Completed) return [];
        return trip.Validate(await ResourceConflictsAsync(trip, ct));
    }

    /// <summary>Read models (Reporting) refresh the orders on this trip.</summary>
    private void Changed(Trip trip, params Guid[] extraOrders) =>
        db.Publish(new OrderFlowChanged(trip.Loads.Select(l => l.OrderId).Concat(extraOrders).Distinct().ToList(), trip.Id));

    private static List<FleetResourceRef> Resources(Trip t)
    {
        var list = new List<FleetResourceRef>();
        if (t.CarrierType != CarrierType.Own) return list;
        if (t.VehicleId is { } v) list.Add(new("vehicle", v, t.VehicleLabel ?? ""));
        if (t.TrailerId is { } tr) list.Add(new("trailer", tr, t.TrailerLabel ?? ""));
        if (t.DriverId is { } d) list.Add(new("driver", d, t.DriverName ?? ""));
        return list;
    }

    private async Task<IReadOnlyList<ResourceConflict>> ResourceConflictsAsync(Trip trip, CancellationToken ct)
    {
        var resources = Resources(trip);
        if (resources.Count == 0 || trip.PlannedPeriod() is not { } period) return [];
        var res = await modules.SendAsync<FleetAvailabilityResponse>("fleet/availability/check",
            new FleetAvailabilityRequest(trip.Id, resources, period.From, period.To), ct);
        return res.Conflicts.Select(c => new ResourceConflict(c.ResourceType, c.ResourceId, c.Label, c.Kind, c.ConflictLabel, c.From, c.To)).ToList();
    }

    // ---------------- Commands ----------------

    public async Task<TripDetailDto> CreateTripAsync(CreateTripRequest req, CancellationToken ct)
    {
        var id = await uow.ExecuteAsync(async () =>
        {
            var trip = new Trip
            {
                Id = Ids.New(), Number = $"T-{await db.NextNumberAsync("T", 0, ct):D4}", PlanDate = req.PlanDate,
                PlanState = TripPlanState.Draft, CreatedAt = clock.UtcNow,
            };
            await ApplyResourcesAsync(trip, req.CarrierType, req.VehicleId, req.TrailerId, req.DriverId, req.SubcontractorId,
                req.CapacityPallets, req.CapacityKg, ct);
            db.Trips.Add(trip);
            orders.Log(null, trip.Id, "trip_created", MessageDto.P(("trip", trip.Number)));
            await db.SaveChangesAsync(ct);
            return trip.Id;
        }, ct);
        return await GetTripAsync(id, ct);
    }

    public async Task<TripDetailDto> UpdateTripAsync(Guid id, UpdateTripRequest req, CancellationToken ct)
    {
        var trip = await LoadTripAsync(id, ct);
        db.SetOriginalVersion(trip, req.Version);
        await ApplyResourcesAsync(trip, req.CarrierType, req.VehicleId, req.TrailerId, req.DriverId, req.SubcontractorId,
            req.CapacityPallets, req.CapacityKg, ct);
        if (req.SubcontractorConfirmed is { } sc) trip.SubcontractorConfirmed = sc;
        trip.MarkModified(req.Reason);
        Changed(trip);
        await db.SaveChangesAsync(ct);
        return await GetTripAsync(id, ct);
    }

    /// <summary>A partner accepted the trip offer: the trip becomes subcontracted to it (confirmed by the carrier).</summary>
    public async Task<AssignCarrierResponse> AssignCarrierAsync(AssignCarrierRequest req, CancellationToken ct)
    {
        var trip = await LoadTripAsync(req.TripId, ct);
        await ApplyResourcesAsync(trip, CarrierType.Subcontracted, null, null, null, req.CarrierId, trip.CapacityPallets, trip.CapacityKg, ct);
        trip.SubcontractorConfirmed = true;
        orders.Log(null, trip.Id, "trip_carrier_assigned", MessageDto.P(("trip", trip.Number), ("carrier", trip.SubcontractorName)));
        Changed(trip);
        await db.SaveChangesAsync(ct);
        return new AssignCarrierResponse(trip.Id, trip.Number);
    }

    public async Task DeleteTripAsync(Guid id, CancellationToken ct)
    {
        var trip = await LoadTripAsync(id, ct);
        if (trip.PlanVersion > 0 || trip.ExecutionState != TripExecutionState.NotStarted)
            throw new ConflictException("trip_confirmed", "The trip has been confirmed at least once; change its plan instead of deleting it.").P("trip", trip.Number);
        db.Trips.Remove(trip);
        await db.SaveChangesAsync(ct);
    }

    private async Task ApplyResourcesAsync(Trip trip, CarrierType type, Guid? vehicleId, Guid? trailerId, Guid? driverId,
        Guid? subcontractorId, int? capacityPallets, decimal? capacityKg, CancellationToken ct)
    {
        string? vehicleLabel = null, trailerLabel = null, driverName = null, subName = null;
        if (type == CarrierType.Own)
        {
            var r = await modules.SendAsync<FleetResourcesResponse>("fleet/resources/get", new FleetResourcesRequest(vehicleId, trailerId, driverId), ct);
            if (vehicleId is not null && !r.VehicleFound) throw new ValidationException("vehicle_not_found", "The vehicle does not exist.");
            if (trailerId is not null && !r.TrailerFound) throw new ValidationException("trailer_not_found", "The trailer does not exist.");
            if (driverId is not null && !r.DriverFound) throw new ValidationException("driver_not_found", "The driver does not exist.");
            vehicleLabel = r.VehicleLabel; trailerLabel = r.TrailerLabel; driverName = r.DriverName;
            capacityPallets ??= trailerId is not null ? r.TrailerCapacityPallets : r.VehicleCapacityPallets;
            capacityKg ??= trailerId is not null ? r.TrailerCapacityKg : r.VehicleCapacityKg;
        }
        else if (subcontractorId is { } sid)
        {
            var p = await modules.SendAsync<PartyLookupResponse?>("parties/get", new PartyLookupRequest(sid), ct)
                    ?? throw new ValidationException("carrier_not_found", "The carrier does not exist.");
            if (!p.Kinds.Contains("carrier")) throw new ValidationException("not_a_carrier", $"{p.Name} is not a carrier.").P("party", p.Name);
            if (p.IsBlocked) throw new ValidationException("carrier_blocked", $"Carrier {p.Name} is blocked.").P("party", p.Name);
            // Only approved partners can get new trips (an existing assignment stays editable).
            if (sid != trip.SubcontractorId && p.CarrierStatus is not null and not "approved")
                throw new ValidationException("carrier_not_approved", $"{p.Name} is not an approved partner.").P("party", p.Name).P("status", p.CarrierStatus);
            subName = p.Name;
        }
        trip.SetResources(type, vehicleId, vehicleLabel, trailerId, trailerLabel, driverId, driverName, subcontractorId, subName,
            capacityPallets, capacityKg);
    }

    public async Task<TripDetailDto> AssignLegAsync(Guid tripId, AssignLegRequest req, CancellationToken ct)
    {
        await uow.ExecuteAsync(async () =>
        {
            await db.LockTripAsync(tripId, ct);
            var trip = await LoadTripAsync(tripId, ct);
            var order = await db.Orders.Include(o => o.Lots).ThenInclude(l => l.Legs)
                            .SingleOrDefaultAsync(o => o.Lots.Any(l => l.Legs.Any(g => g.Id == req.LegId)), ct)
                        ?? throw new NotFoundException("leg", req.LegId);
            if (order.Status != OrderStatus.Active)
                throw new ConflictException("order_not_active", $"Order {order.Number} has not been handed over to operations.").P("order", order.Number);
            var lot = order.Lots.Single(l => l.Legs.Any(g => g.Id == req.LegId));
            var leg = lot.Legs.Single(g => g.Id == req.LegId);
            if (leg.Status != LegStatus.Unplanned)
                throw new ConflictException("leg_planned", "The leg is already planned on a confirmed trip.");
            var other = await db.TripLoads.Where(l => l.LegId == leg.Id && l.TripId != tripId)
                .Join(db.Trips, l => l.TripId, t => t.Id, (l, t) => t.Number).FirstOrDefaultAsync(ct);
            if (other is not null)
                throw new ConflictException("leg_on_other_trip", $"The leg is already on trip {other}. Remove it there first.").P("trip", other);
            var snapshot = new LegSnapshot(leg.Id, lot.Id, order.Id, order.Number, lot.Code, lot.Pallets, lot.MassKg, leg.From, leg.To,
                leg.ReadyFrom, leg.ReadyTo, leg.DueFrom, leg.DueTo);
            trip.AddLoad(snapshot, req.PickupStopId, req.DropStopId, clock.UtcNow);
            Changed(trip);
            await db.SaveChangesAsync(ct);
        }, ct);
        return await GetTripAsync(tripId, ct);
    }

    public async Task<TripDetailDto> RemoveLoadAsync(Guid tripId, Guid loadId, CancellationToken ct)
    {
        await uow.ExecuteAsync(async () =>
        {
            await db.LockTripAsync(tripId, ct);
            var trip = await LoadTripAsync(tripId, ct);
            var load = trip.RemoveLoad(loadId);
            if (load.IsCurrent)
            {
                var order = await orders.LoadAsync(load.OrderId, ct);
                var leg = order.Legs.Single(l => l.Id == load.LegId);
                leg.Status = LegStatus.Unplanned;
                orders.Log(order.Id, trip.Id, "load_removed", MessageDto.P(("leg", leg.Seq), ("trip", trip.Number)));
            }
            Changed(trip, load.OrderId);
            await db.SaveChangesAsync(ct);
        }, ct);
        return await GetTripAsync(tripId, ct);
    }

    public async Task<TripDetailDto> ReorderStopsAsync(Guid tripId, ReorderStopsRequest req, CancellationToken ct)
    {
        var trip = await LoadTripAsync(tripId, ct);
        trip.ReorderStops(req.StopIds);
        if (req.Reason is not null) trip.LastChangeReason = req.Reason;
        Changed(trip);
        await db.SaveChangesAsync(ct);
        return await GetTripAsync(tripId, ct);
    }

    public async Task<TripDetailDto> UpdateStopAsync(Guid tripId, Guid stopId, UpdateStopRequest req, CancellationToken ct)
    {
        var trip = await LoadTripAsync(tripId, ct);
        var stop = trip.Stop(stopId);
        var timesChanged = stop.PlannedArrival != req.PlannedArrival || stop.PlannedDeparture != req.PlannedDeparture
                           || stop.WindowFrom != req.WindowFrom || stop.WindowTo != req.WindowTo;
        stop.PlannedArrival = req.PlannedArrival; stop.PlannedDeparture = req.PlannedDeparture;
        stop.WindowFrom = req.WindowFrom; stop.WindowTo = req.WindowTo;
        stop.Instructions = req.Instructions; stop.ContactName = req.ContactName; stop.ContactPhone = req.ContactPhone;
        if (timesChanged) trip.MarkModified();
        Changed(trip);
        await db.SaveChangesAsync(ct);
        return await GetTripAsync(tripId, ct);
    }

    public async Task<ValidatePlanResponse> ValidateAsync(Guid tripId, CancellationToken ct)
    {
        var trip = await LoadTripAsync(tripId, ct);
        await RefreshLoadSnapshotsAsync(trip, ct);
        var problems = await ProblemsAsync(trip, ct);
        trip.ApplyValidation(problems);
        Changed(trip);
        await db.SaveChangesAsync(ct);
        var detail = trip.ToDetail(problems);
        return new ValidatePlanResponse(trip.Stage, detail.Problems, detail);
    }

    /// <summary>
    /// Plan confirmation (T12, T13): in ONE transaction — lock trip, re-validate, reserve resources in Fleet (EXCLUDE constraint),
    /// make loads current (partial unique index), bump plan version, snapshot. On a rule/resource conflict the trip
    /// is saved as conflict and the caller gets the problems (→ 409).
    /// </summary>
    public async Task<ConfirmOutcome> ConfirmAsync(Guid tripId, ConfirmPlanRequest req, CancellationToken ct)
    {
        var outcome = await uow.ExecuteAsync(async () =>
        {
            await db.LockTripAsync(tripId, ct);
            var trip = await LoadTripAsync(tripId, ct);
            if (trip.Version != req.Version)
                throw new ConflictException("concurrency_conflict",
                    $"The plan of trip {trip.Number} was changed in the meantime. Reload and compare.").P("trip", trip.Number).P("currentVersion", trip.Version)
                    .With("currentVersion", trip.Version);
            await RefreshLoadSnapshotsAsync(trip, ct);
            var problems = (await ProblemsAsync(trip, ct)).ToList();

            var legIds = trip.Loads.Select(l => l.LegId).ToList();
            var taken = await db.TripLoads.Where(l => legIds.Contains(l.LegId) && l.IsCurrent && l.TripId != trip.Id)
                .Join(db.Trips, l => l.TripId, t => t.Id, (l, t) => new { l.OrderNumber, l.LotCode, t.Number }).ToListAsync(ct);
            problems.AddRange(taken.Select(t => new PlanProblem("leg_taken", MessageDto.P(("order", t.OrderNumber), ("lot", t.LotCode), ("trip", t.Number)))));

            if (problems.Count == 0 && trip.CarrierType == CarrierType.Own && trip.PlannedPeriod() is { } period)
            {
                try
                {
                    await modules.SendAsync("fleet/reservations/reserve",
                        new FleetReserveRequest(trip.Id, trip.Number, Resources(trip), period.From, period.To), ct);
                }
                catch (ConflictException e)
                {
                    problems.Add(new PlanProblem("resource_conflict", e.Params, ResourceType: e.Params.GetValueOrDefault("resourceType")));
                }
            }

            var now = clock.UtcNow;
            if (!trip.Confirm(problems, now))
            {
                orders.Log(null, trip.Id, "plan_conflict", MessageDto.P(("trip", trip.Number), ("problems", trip.ConflictCodes)));
                db.Publish(new TripPlanRejected(trip.Id, trip.Number, problems.Select(p => p.Code).Distinct().ToList(),
                    trip.Loads.Select(l => l.OrderId).Distinct().ToList()));
                Changed(trip);
                await db.SaveChangesAsync(ct);
                return new ConfirmOutcome(false, trip.ToDetail(problems), problems);
            }

            var orderIds = trip.Loads.Select(l => l.OrderId).Distinct().ToList();
            foreach (var orderId in orderIds)
            {
                var order = await orders.LoadAsync(orderId, ct);
                foreach (var load in trip.Loads.Where(l => l.OrderId == orderId))
                {
                    var leg = order.Legs.Single(l => l.Id == load.LegId);
                    if (leg.Status == LegStatus.Unplanned) leg.Status = LegStatus.Planned;
                }
                orders.Log(orderId, trip.Id, "plan_confirmed", MessageDto.P(("trip", trip.Number), ("version", trip.PlanVersion), ("reason", req.Reason)));
            }
            db.PlanVersions.Add(new TripPlanVersion
            {
                Id = Ids.New(), TripId = trip.Id, VersionNo = trip.PlanVersion, ConfirmedAt = now, ConfirmedBy = user.Name,
                Reason = req.Reason ?? trip.LastChangeReason,
                Snapshot = JsonSerializer.Serialize(trip.ToDetail([]), new JsonSerializerOptions(JsonSerializerDefaults.Web)),
            });
            trip.LastChangeReason = req.Reason ?? trip.LastChangeReason;
            db.Publish(new TripPlanConfirmed(trip.Id, trip.Number, trip.PlanVersion, orderIds));
            await db.SaveChangesAsync(ct);
            return new ConfirmOutcome(true, trip.ToDetail([]), []);
        }, ct);
        return outcome.Confirmed ? outcome with { Trip = await GetTripAsync(tripId, ct) } : outcome;
    }

    private async Task RefreshLoadSnapshotsAsync(Trip trip, CancellationToken ct)
    {
        var lotIds = trip.Loads.Select(l => l.LotId).Distinct().ToList();
        var lots = await db.Lots.AsNoTracking().Where(l => lotIds.Contains(l.Id)).ToDictionaryAsync(l => l.Id, ct);
        foreach (var load in trip.Loads)
            if (lots.TryGetValue(load.LotId, out var lot)) { load.Pallets = lot.Pallets; load.MassKg = lot.MassKg; }
    }
}
