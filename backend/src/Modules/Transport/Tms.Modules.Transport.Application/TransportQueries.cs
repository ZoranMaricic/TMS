using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tms.Modules.Transport.Core.Domain;
using Tms.Shared.Abstractions.Kernel;
using Tms.Shared.Abstractions.Exceptions;
using Tms.Shared.Abstractions.Kernel;

namespace Tms.Modules.Transport.Application;

/// <summary>Read contracts served to other modules (Finance, Documents, Reporting).</summary>
public sealed class TransportQueries(ITransportDb db, PlanningService planning, IClock clock)
{
    private static readonly TimeZoneInfo Belgrade = TimeZoneInfo.FindSystemTimeZoneById("Europe/Belgrade");
    private static DateTimeOffset Local(DateTimeOffset t) => TimeZoneInfo.ConvertTime(t, Belgrade);
    private static string Hm(DateTimeOffset t) => Local(t).ToString("HH:mm", CultureInfo.InvariantCulture);
    private static string Dm(DateTimeOffset t) => Local(t).ToString("d.M.", CultureInfo.InvariantCulture);

    public async Task<OrderBillingInfoResponse> BillingInfoAsync(Guid orderId, CancellationToken ct)
    {
        var o = await db.Orders.AsNoTracking().AsSplitQuery().Include(x => x.SalesLines).Include(x => x.Lots).ThenInclude(l => l.Legs)
            .SingleOrDefaultAsync(x => x.Id == orderId, ct) ?? throw new NotFoundException("order", orderId);
        var currentLoads = await db.TripLoads.AsNoTracking().Where(l => l.OrderId == orderId && l.IsCurrent).ToListAsync(ct);
        var tripIds = currentLoads.Select(l => l.TripId).Distinct().ToList();
        var trips = await db.Trips.AsNoTracking().Where(t => tripIds.Contains(t.Id)).ToListAsync(ct);
        var legs = o.Legs.ToDictionary(l => l.Id);
        decimal? PalletKm(Guid tripId)
        {
            decimal sum = 0;
            foreach (var load in currentLoads.Where(l => l.TripId == tripId))
            {
                if (load.Pallets is not { } p || !legs.TryGetValue(load.LegId, out var leg) || leg.DistanceKm is not { } km) return null;
                sum += p * km;
            }
            return sum;
        }
        return new OrderBillingInfoResponse(o.Id, o.Number, o.Status.ToString().ToLowerInvariant(), o.ClientId, o.ClientName, o.Currency,
            o.SalesLines.OrderBy(l => l.Sort).Select(l => new SalesLineContract(l.Description, l.Quantity, l.Unit, l.Amount, l.Currency)).ToList(),
            o.DeliveredAt is not null, o.DeliveredAt, o.Route(),
            trips.Select(t => new TripRefContract(t.Id, t.Number, t.CarrierType.ToString().ToLowerInvariant(), t.SubcontractorId,
                t.SubcontractorName, t.ExecutionState == TripExecutionState.Completed, PalletKm(t.Id))).ToList(), o.ClientReference, IsInternational(o));
    }

    /// <summary>A route is international when any place is outside the company's country (RS) or places are in different countries.</summary>
    public static bool IsInternational(Order o)
    {
        var countries = o.Legs.SelectMany(l => new[] { l.From.Country, l.To.Country })
            .Concat(new[] { o.Pickup?.Country, o.Delivery?.Country }.Where(c => c is not null).Select(c => c!))
            .Distinct().ToList();
        return countries.Count > 1 || countries.Any(c => c != "RS");
    }

    public async Task<TripInfoResponse> TripInfoAsync(Guid tripId, CancellationToken ct)
    {
        var t = await planning.Trips.AsNoTracking().SingleOrDefaultAsync(x => x.Id == tripId, ct) ?? throw new NotFoundException("trip", tripId);
        var orderIds = t.Loads.Select(l => l.OrderId).Distinct().ToList();
        return new TripInfoResponse(t.Id, t.Number, t.CarrierType.ToString().ToLowerInvariant(), t.SubcontractorId, t.SubcontractorName,
            t.DriverId, t.VehicleLabel, orderIds, t.Loads.Select(l => l.OrderNumber).Distinct().ToList(), t.ToListItem().Route,
            t.ExecutionState == TripExecutionState.Completed, t.CompletedAt);
    }

    public async Task<DriverTripContextResponse> DriverContextAsync(DriverTripContextRequest req, CancellationToken ct)
    {
        var t = await planning.Trips.AsNoTracking().SingleOrDefaultAsync(x => x.Id == req.TripId, ct) ?? throw new NotFoundException("trip", req.TripId);
        ExecutionService.EnsureDriverTrip(t, req.DriverId);
        Guid? orderId = null;
        if (req.StopId is { } sid)
        {
            t.Stop(sid);
            var ids = t.Loads.Where(l => l.PickupStopId == sid || l.DropStopId == sid).Select(l => l.OrderId).Distinct().ToList();
            if (ids.Count == 1) orderId = ids[0];
        }
        var all = t.Loads.Select(l => l.OrderId).Distinct().ToList();
        if (orderId is null && all.Count == 1) orderId = all[0];
        var loads = t.Loads.Where(l => orderId is null || l.OrderId == orderId).ToList();
        return new DriverTripContextResponse(t.Id, t.Number, orderId, all,
            loads.Where(l => l.PickupStopId == req.StopId).Select(l => l.LegId).ToList(),
            loads.Where(l => l.DropStopId == req.StopId).Select(l => l.LegId).ToList(),
            loads.Select(l => l.LegId).ToList());
    }

    public async Task<OrderLegsResponse> OrderLegsAsync(IReadOnlyList<Guid> orderIds, CancellationToken ct)
    {
        var orders = await db.Orders.AsNoTracking().AsSplitQuery().Include(o => o.Lots).ThenInclude(l => l.Legs)
            .Where(o => orderIds.Contains(o.Id)).ToListAsync(ct);
        var legIds = orders.SelectMany(o => o.Legs).Select(l => l.Id).ToList();
        var loads = await db.TripLoads.AsNoTracking().Where(l => legIds.Contains(l.LegId)).Select(l => new { l.LegId, l.TripId }).ToListAsync(ct);
        return new OrderLegsResponse(orders.SelectMany(o => o.Lots.SelectMany(lot => lot.Legs.OrderBy(g => g.Seq).Select(g =>
            new OrderLegContract(o.Id, o.Number, g.Id, lot.Code, g.Seq, g.Status == LegStatus.Delivered, g.DeliveredAt,
                loads.Where(x => x.LegId == g.Id).Select(x => x.TripId).Distinct().ToList())))).ToList());
    }

    public async Task<IReadOnlyList<OrderLookupItem>> LookupAsync(IReadOnlyList<Guid> ids, CancellationToken ct)
    {
        var list = await db.Orders.AsNoTracking().AsSplitQuery().Include(o => o.Lots).ThenInclude(l => l.Legs)
            .Where(o => ids.Contains(o.Id)).ToListAsync(ct);
        return list.Select(o => new OrderLookupItem(o.Id, o.Number, o.Route(), o.ClientId, o.ClientName, o.Status.ToString().ToLowerInvariant(), o.OwnerUserId)).ToList();
    }

    public async Task<DeliveredOrdersResponse> DeliveredAsync(DateTimeOffset since, CancellationToken ct)
    {
        var list = await db.Orders.AsNoTracking().AsSplitQuery().Include(o => o.Lots).ThenInclude(l => l.Legs)
            .Where(o => o.Status != OrderStatus.Cancelled && o.DeliveredAt != null && o.DeliveredAt >= since)
            .ToListAsync(ct);
        return new DeliveredOrdersResponse(list.Select(o => new DeliveredOrderContract(o.Id, o.Number,
            o.DeliveredAt ?? o.Legs.Where(l => l.DeliveredAt != null).Max(l => l.DeliveredAt!.Value),
            o.Legs.Where(l => l.DeliveredAt != null).Select(l => l.Seq).Distinct().OrderBy(x => x).ToList())).ToList());
    }

    public async Task<SearchResponse> SearchAsync(string q, int limit, CancellationToken ct)
    {
        var like = $"%{q}%";
        var orders = await db.Orders.AsNoTracking()
            .Where(o => EF.Functions.ILike(o.Number, like) || EF.Functions.ILike(o.ClientName, like) || (o.ClientReference != null && EF.Functions.ILike(o.ClientReference, like)))
            .OrderByDescending(o => o.Number).Take(limit)
            .Select(o => new SearchHit("order", o.Id, o.Number, o.ClientName + (o.ClientReference != null ? " · " + o.ClientReference : ""))).ToListAsync(ct);
        var trips = await db.Trips.AsNoTracking()
            .Where(t => EF.Functions.ILike(t.Number, like) || (t.VehicleLabel != null && EF.Functions.ILike(t.VehicleLabel, like))
                        || (t.SubcontractorName != null && EF.Functions.ILike(t.SubcontractorName, like)))
            .OrderByDescending(t => t.PlanDate).Take(limit)
            .Select(t => new SearchHit("trip", t.Id, t.Number, (t.VehicleLabel ?? t.SubcontractorName ?? "") + " · " + t.PlanDate.ToString())).ToListAsync(ct);
        return new SearchResponse([.. orders, .. trips]);
    }

    // ---------------- Reporting: work overview ("needs action") items ----------------

    public async Task<WorkItemsResponse> WorkItemsAsync(DateOnly today, CancellationToken ct)
    {
        var items = new List<WorkItemContract>();
        var now = clock.UtcNow;

        var trips = await planning.Trips.AsNoTracking().AsSplitQuery()
            .Where(t => t.ExecutionState != TripExecutionState.Completed && t.PlanDate >= today.AddDays(-1)).ToListAsync(ct);
        var conflicts = 0;
        foreach (var t in trips.Where(t => t.PlanState != TripPlanState.Confirmed && t.Loads.Count > 0))
        {
            var problems = await planning.ProblemsAsync(t, ct);
            if (problems.Count == 0 && t.PlanState != TripPlanState.Conflict) continue;
            conflicts++;
            var urgency = t.PlanDate <= today.AddDays(1) ? "urgent" : "today";
            var period = t.PlannedPeriod();
            var due = period is { } p ? MessageDto.Of("due_loading_at", ("at", p.From)) : null;
            foreach (var cap in problems.Where(x => x.Code is "segment_capacity_exceeded" or "segment_mass_exceeded"))
            {
                var parameters = new Dictionary<string, string>(cap.Params) { ["trip"] = t.Number, ["afterStop"] = cap.Segment![..1] };
                items.Add(new($"trip-{t.Id}-{cap.Code}-{cap.Segment}", "plan", urgency, new MessageDto(cap.Code, parameters), due, period?.From,
                    "open_plan", "trip", t.Id, t.Number, t.Loads.Select(l => l.OrderId).Distinct().ToList()));
            }
            foreach (var rc in problems.Where(x => x.Code == "resource_conflict"))
            {
                var parameters = new Dictionary<string, string>(rc.Params) { ["trip"] = t.Number, ["planState"] = MessageDto.Format(t.PlanState) };
                items.Add(new($"trip-{t.Id}-res-{rc.ResourceId}", "plan", urgency, new MessageDto("resource_conflict", parameters),
                    t.ConfirmedAt is null ? MessageDto.Of("due_confirm_before_loading") : null, period?.From,
                    rc.ResourceType == "driver" ? "replace_driver" : "replace_vehicle", "trip", t.Id, t.Number, t.Loads.Select(l => l.OrderId).Distinct().ToList()));
            }
            var rest = problems.Where(x => x.Code is not ("segment_capacity_exceeded" or "segment_mass_exceeded" or "resource_conflict")).ToList();
            if (rest.Count > 0 || (problems.Count == 0 && t.PlanState == TripPlanState.Conflict))
                items.Add(new($"trip-{t.Id}-other", "plan", t.PlanState == TripPlanState.Conflict ? "urgent" : "today",
                    t.PlanState == TripPlanState.Conflict
                        ? MessageDto.Of("trip_plan_conflict", ("trip", t.Number), ("problems", Mapping.Codes(t.ConflictCodes)))
                        : MessageDto.Of("trip_plan_problems", ("trip", t.Number), ("count", rest.Count), ("problems", rest.Select(r => r.Code).Distinct()),
                            ("order", rest.Select(r => r.Params.GetValueOrDefault("order")).FirstOrDefault(o => o is not null))),
                    due, period?.From, "open_plan", "trip", t.Id, t.Number, t.Loads.Select(l => l.OrderId).Distinct().ToList()));
        }

        // Unplanned goods
        var legs = await planning.PlanningLegsAsync(null, ct);
        var tomorrow = today.AddDays(1);
        var loadingTomorrow = 0;
        foreach (var leg in legs.GroupBy(l => l.LotId).Select(g => g.OrderBy(x => x.LegSeq).First()))
        {
            var ready = leg.ReadyFrom is { } rf ? DateOnly.FromDateTime(Local(rf).DateTime) : (DateOnly?)null;
            if (ready == tomorrow) loadingTomorrow++;
            var urgency = ready is null || ready <= tomorrow ? "today" : "watch";
            items.Add(new($"leg-{leg.LegId}", "plan", urgency,
                MessageDto.Of("goods_awaiting_planning", ("order", leg.OrderNumber), ("lot", leg.LotCode), ("pallets", leg.Pallets),
                    ("from", leg.From.City), ("to", leg.To.City)),
                leg.ReadyFrom is { } f ? MessageDto.Of("due_loading_window", ("from", f), ("to", leg.ReadyTo)) : MessageDto.Of("due_loading_not_scheduled"),
                leg.ReadyFrom, "plan", "order", leg.OrderId, leg.OrderNumber, [leg.OrderId]));
        }

        // Driver has not acknowledged the changed plan
        var ackMissing = 0;
        foreach (var t in trips.Where(t => t.DriverMustAcknowledge && t.PlanState == TripPlanState.Confirmed))
        {
            ackMissing++;
            items.Add(new($"ack-{t.Id}", "plan", "today",
                MessageDto.Of("driver_plan_not_acknowledged", ("trip", t.Number), ("driver", t.DriverName), ("seenVersion", t.DriverAckVersion),
                    ("currentVersion", t.PlanVersion)),
                t.ConfirmedAt is { } c ? MessageDto.Of("due_changed_at", ("at", c), ("minutesAgo", (int)(now - c).TotalMinutes)) : null,
                t.ConfirmedAt, "call_driver", "trip", t.Id, t.Number, t.Loads.Select(l => l.OrderId).Distinct().ToList()));
        }

        var lots = legs.Select(l => l.LotId).Distinct().Count();
        return new WorkItemsResponse(items, new TransportCounters(lots, loadingTomorrow, conflicts, ackMissing));
    }

    // ---------------- Reporting: flow bar (plan · execution) ----------------

    public async Task<ActiveOrdersResponse> OrderFlowsAsync(ActiveOrdersRequest req, CancellationToken ct)
    {
        var q = db.Orders.AsNoTracking().AsSplitQuery().Include(o => o.Lots).ThenInclude(l => l.Legs).AsQueryable();
        if (req.OrderIds is { Count: > 0 } ids) q = q.Where(o => ids.Contains(o.Id));
        else
        {
            q = q.Where(o => o.Status == OrderStatus.Active || (req.IncludeCompleted && o.Status == OrderStatus.Completed));
            if (!string.IsNullOrWhiteSpace(req.Team)) q = q.Where(o => o.Team == req.Team);
        }
        var orders = await q.OrderByDescending(o => o.Number).Take(200).ToListAsync(ct);
        var orderIds = orders.Select(o => o.Id).ToList();
        var loads = await db.TripLoads.AsNoTracking().Where(l => orderIds.Contains(l.OrderId)).ToListAsync(ct);
        var tripIds = loads.Select(l => l.TripId).Distinct().ToList();
        var trips = (await planning.Trips.AsNoTracking().AsSplitQuery().Where(t => tripIds.Contains(t.Id)).ToListAsync(ct)).ToDictionary(t => t.Id);

        var result = new List<OrderFlowContract>();
        foreach (var o in orders)
        {
            var legs = o.Legs.ToList();
            var orderLoads = loads.Where(l => l.OrderId == o.Id).ToList();
            var orderTrips = orderLoads.Select(l => trips[l.TripId]).Distinct().ToList();
            var planned = legs.Count(l => l.Status != LegStatus.Unplanned);
            var delivered = legs.Count(l => l.Status == LegStatus.Delivered);
            var inTransit = legs.Count(l => l.Status == LegStatus.InTransit);
            var problem = orderTrips.Any(t => t.PlanState == TripPlanState.Conflict ||
                (t.PlanState != TripPlanState.Confirmed && t.ExecutionState != TripExecutionState.Completed && t.Validate([]).Count > 0));
            var onDraftOnly = orderLoads.Any(l => !l.IsCurrent);
            var maxVersion = orderTrips.Where(t => t.PlanVersion > 0).Select(t => (int?)t.PlanVersion).Max();

            string planState;
            MessageDto plan;
            if (problem)
            {
                planState = "problem";
                plan = orderTrips.Any(t => t.PlanState == TripPlanState.Conflict) ? MessageDto.Of("plan_conflict") : MessageDto.Of("plan_draft_unreserved");
            }
            else if (legs.Count > 0 && planned == legs.Count) { planState = "done"; plan = MessageDto.Of("plan_confirmed", ("version", maxVersion)); }
            else if (planned > 0) { planState = "in_progress"; plan = MessageDto.Of("plan_partial", ("planned", planned), ("total", legs.Count)); }
            else if (onDraftOnly) { planState = "in_progress"; plan = MessageDto.Of("plan_draft_unreserved"); }
            else { planState = "not_started"; plan = MessageDto.Of(o.Status == OrderStatus.Draft ? "order_draft" : "plan_not_started"); }

            string execState;
            MessageDto exec;
            if (legs.Count > 0 && delivered == legs.Count) { execState = "done"; exec = MessageDto.Of("execution_delivered", ("at", o.DeliveredAt)); }
            else if (inTransit > 0 || delivered > 0)
            {
                execState = "in_progress";
                var current = legs.Where(l => l.Status == LegStatus.InTransit).Select(l => l.Seq).DefaultIfEmpty(delivered + 1).Min();
                var perLot = o.Lots.Count == 0 ? legs.Count : o.Lots.Max(l => l.Legs.Count);
                exec = MessageDto.Of("execution_in_transit", ("leg", current), ("legs", perLot));
            }
            else { execState = "not_started"; exec = MessageDto.Of("execution_not_started"); }

            result.Add(new OrderFlowContract(o.Id, o.Number, o.Route(), o.ClientName, o.Status.ToString().ToLowerInvariant(),
                planState, plan, execState, exec, legs.Count, delivered, planned, o.DeliveredAt, orderTrips.Count, maxVersion,
                o.Lots.Sum(l => l.Pallets ?? 0), o.Lots.All(l => l.MassKg is not null) ? o.Lots.Sum(l => l.MassKg) : null, o.Team));
        }
        return new ActiveOrdersResponse(result);
    }
}
