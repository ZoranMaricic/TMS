using Tms.Shared.Abstractions.Exceptions;
using Tms.Shared.Abstractions.Kernel;

namespace Tms.Modules.Transport.Core.Domain;

public enum TripPlanState { Draft, Validated, Conflict, Confirmed }
public enum TripExecutionState { NotStarted, InProgress, Completed }
public enum CarrierType { Own, Subcontracted }
public enum StopEventType { Arrived, WorkDone, Departed }

/// <summary>What the UI shows as one state (statechart): draft → validated → confirmed/conflict → acknowledged by driver → in execution → completed.</summary>
public enum TripPlanStage { Draft, Validated, Conflict, Confirmed, Acknowledged, InExecution, Completed }

/// <summary>Why a plan cannot be confirmed: stable code + params for the UI, plus what it points at.</summary>
public sealed record PlanProblem(string Code, IReadOnlyDictionary<string, string> Params, Guid? StopId = null, string? Segment = null,
    string? ResourceType = null, Guid? ResourceId = null);

public sealed record SegmentLoad(int Index, Guid FromStopId, Guid ToStopId, string Label, int Pallets, decimal MassKg,
    bool MassUnknown, bool PalletsUnknown);

/// <summary>Fleet says the resource is busy: <paramref name="ConflictKind"/> = trip | service | absence; ConflictLabel = the other trip number.</summary>
public sealed record ResourceConflict(string ResourceType, Guid ResourceId, string Label, string ConflictKind, string? ConflictLabel,
    DateTimeOffset From, DateTimeOffset To);

public sealed record StopEventOutcome(bool AlreadyRecorded, IReadOnlyList<TripLoad> PickedUp, IReadOnlyList<TripLoad> Delivered, bool TripCompleted);

public sealed class Trip
{
    public Guid Id { get; set; }
    public string Number { get; set; } = "";
    public DateOnly PlanDate { get; set; }
    public CarrierType CarrierType { get; set; }
    public Guid? VehicleId { get; set; }
    public string? VehicleLabel { get; set; }
    public Guid? TrailerId { get; set; }
    public string? TrailerLabel { get; set; }
    public Guid? DriverId { get; set; }
    public string? DriverName { get; set; }
    public Guid? SubcontractorId { get; set; }
    public string? SubcontractorName { get; set; }
    public bool SubcontractorConfirmed { get; set; }
    public int? CapacityPallets { get; set; }
    public decimal? CapacityKg { get; set; }
    public TripPlanState PlanState { get; set; }
    public TripExecutionState ExecutionState { get; set; }
    /// <summary>Last confirmed plan version (0 = never confirmed).</summary>
    public int PlanVersion { get; set; }
    public int? DriverAckVersion { get; set; }
    public DateTimeOffset? DriverAckAt { get; set; }
    /// <summary>Codes of the problems that put the plan into conflict (comma-separated).</summary>
    public string? ConflictCodes { get; set; }
    public string? LastChangeReason { get; set; }
    public DateTimeOffset? ConfirmedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public DateTimeOffset? Eta { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public uint Version { get; set; }

    public List<TripStop> Stops { get; set; } = [];
    public List<TripLoad> Loads { get; set; } = [];

    public IReadOnlyList<TripStop> OrderedStops => Stops.OrderBy(s => s.Seq).ToList();

    public TripPlanStage Stage => ExecutionState switch
    {
        TripExecutionState.Completed => TripPlanStage.Completed,
        TripExecutionState.InProgress when PlanState == TripPlanState.Confirmed => TripPlanStage.InExecution,
        _ => PlanState switch
        {
            TripPlanState.Confirmed when DriverAckVersion == PlanVersion && CarrierType == CarrierType.Own => TripPlanStage.Acknowledged,
            TripPlanState.Confirmed => TripPlanStage.Confirmed,
            TripPlanState.Validated => TripPlanStage.Validated,
            TripPlanState.Conflict => TripPlanStage.Conflict,
            _ => TripPlanStage.Draft,
        },
    };

    public bool DriverMustAcknowledge =>
        CarrierType == CarrierType.Own && DriverId is not null && PlanVersion > 0 &&
        ExecutionState != TripExecutionState.Completed && (DriverAckVersion ?? 0) < PlanVersion;

    public (DateTimeOffset From, DateTimeOffset To)? PlannedPeriod()
    {
        var times = Stops.SelectMany(s => new[] { s.PlannedArrival, s.WindowFrom, s.WindowTo, s.PlannedDeparture })
            .Where(t => t is not null).Select(t => t!.Value).ToList();
        if (times.Count == 0) return null;
        var from = times.Min();
        var to = times.Max();
        if (to <= from) to = from.AddHours(1);
        return (from, to);
    }

    private void EnsureEditable()
    {
        if (ExecutionState == TripExecutionState.Completed)
            throw new ConflictException("trip_completed", $"Trip {Number} is completed; its plan can no longer change.").P("trip", Number);
    }

    /// <summary>Any change of a validated/confirmed plan makes it a draft again; confirmation will create a new version.</summary>
    public void MarkModified(string? reason = null)
    {
        EnsureEditable();
        if (PlanState != TripPlanState.Draft) PlanState = TripPlanState.Draft;
        ConflictCodes = null;
        if (reason is not null) LastChangeReason = reason;
    }

    public void SetResources(CarrierType type, Guid? vehicleId, string? vehicleLabel, Guid? trailerId, string? trailerLabel,
        Guid? driverId, string? driverName, Guid? subcontractorId, string? subcontractorName, int? capacityPallets, decimal? capacityKg)
    {
        if (ExecutionState != TripExecutionState.NotStarted &&
            (vehicleId != VehicleId || driverId != DriverId || subcontractorId != SubcontractorId))
            throw new ConflictException("trip_in_execution", "Resources of a trip in execution cannot be changed.").P("trip", Number);
        if (type == CarrierType.Own) { subcontractorId = null; subcontractorName = null; }
        else { vehicleId = null; vehicleLabel = null; driverId = null; driverName = null; trailerId = null; trailerLabel = null; }
        CarrierType = type;
        VehicleId = vehicleId; VehicleLabel = vehicleLabel; TrailerId = trailerId; TrailerLabel = trailerLabel;
        DriverId = driverId; DriverName = driverName; SubcontractorId = subcontractorId; SubcontractorName = subcontractorName;
        CapacityPallets = capacityPallets; CapacityKg = capacityKg;
        MarkModified();
    }

    public TripStop AddStop(Location location, DateTimeOffset? windowFrom, DateTimeOffset? windowTo, int? atSeq = null)
    {
        EnsureEditable();
        var seq = atSeq ?? (Stops.Count == 0 ? 1 : Stops.Max(s => s.Seq) + 1);
        foreach (var s in Stops.Where(s => s.Seq >= seq)) s.Seq++;
        var stop = new TripStop
        {
            Id = Guid.CreateVersion7(), TripId = Id, Seq = seq, Location = location,
            WindowFrom = windowFrom, WindowTo = windowTo, PlannedArrival = windowFrom,
        };
        Stops.Add(stop);
        MarkModified();
        return stop;
    }

    /// <summary>Assignment: put a leg on this trip between a pickup and a drop stop (new stops are appended when not given).</summary>
    public TripLoad AddLoad(LegSnapshot leg, Guid? pickupStopId, Guid? dropStopId, DateTimeOffset now)
    {
        EnsureEditable();
        if (Loads.Any(l => l.LegId == leg.LegId))
            throw new ConflictException("leg_already_on_trip", $"The leg is already on trip {Number}.").P("trip", Number);
        var pickup = pickupStopId is { } p ? Stop(p) : AddStop(leg.From with { }, leg.ReadyFrom, leg.ReadyTo);
        var drop = dropStopId is { } d ? Stop(d) : AddStop(leg.To with { }, leg.DueFrom, leg.DueTo);
        if (pickup.Seq >= drop.Seq)
            throw new ValidationException("stop_order_invalid", "Pickup must come before drop.").P("order", leg.OrderNumber);
        if (pickup.DepartedAt is not null)
            throw new ConflictException("stop_passed", "The vehicle has already left that stop.");
        var load = new TripLoad
        {
            Id = Guid.CreateVersion7(), TripId = Id, LegId = leg.LegId, LotId = leg.LotId, OrderId = leg.OrderId,
            OrderNumber = leg.OrderNumber, LotCode = leg.LotCode, Pallets = leg.Pallets, MassKg = leg.MassKg,
            PickupStopId = pickup.Id, DropStopId = drop.Id, AssignedAt = now,
        };
        Loads.Add(load);
        MarkModified();
        return load;
    }

    public TripLoad RemoveLoad(Guid loadId)
    {
        EnsureEditable();
        var load = Loads.SingleOrDefault(l => l.Id == loadId) ?? throw new NotFoundException("load", loadId);
        if (Stop(load.PickupStopId).WorkDoneAt is not null)
            throw new ConflictException("load_picked_up", "The goods are already loaded; the leg cannot be removed from a trip in execution.").P("order", load.OrderNumber);
        Loads.Remove(load);
        foreach (var stop in Stops.ToList())
            if (stop.ArrivedAt is null && !Loads.Any(l => l.PickupStopId == stop.Id || l.DropStopId == stop.Id))
                Stops.Remove(stop);
        Renumber();
        MarkModified();
        return load;
    }

    public void ReorderStops(IReadOnlyList<Guid> stopIds)
    {
        EnsureEditable();
        if (stopIds.Count != Stops.Count || stopIds.Distinct().Count() != Stops.Count || stopIds.Any(id => Stops.All(s => s.Id != id)))
            throw new ValidationException("invalid_stop_list", "Send every stop of the trip exactly once.");
        var visited = OrderedStops.Where(s => s.ArrivedAt is not null).Select(s => s.Id).ToList();
        if (!stopIds.Take(visited.Count).SequenceEqual(visited))
            throw new ConflictException("stop_passed", "Stops that were already visited stay at the beginning.");
        for (var i = 0; i < stopIds.Count; i++) Stop(stopIds[i]).Seq = i + 1;
        foreach (var load in Loads)
            if (Stop(load.PickupStopId).Seq >= Stop(load.DropStopId).Seq)
                throw new ValidationException("stop_order_invalid", $"Pickup of {load.OrderNumber} must come before its drop.").P("order", load.OrderNumber);
        MarkModified();
    }

    public TripStop Stop(Guid stopId) => Stops.SingleOrDefault(s => s.Id == stopId) ?? throw new NotFoundException("stop", stopId);

    private void Renumber()
    {
        var i = 1;
        foreach (var s in Stops.OrderBy(s => s.Seq)) s.Seq = i++;
    }

    public static string StopLabel(int seq) => seq <= 26 ? ((char)('A' + seq - 1)).ToString() : seq.ToString();

    /// <summary>Load on each segment between consecutive stops (pallets and kg on board after leaving stop i).</summary>
    public IReadOnlyList<SegmentLoad> Segments()
    {
        var stops = OrderedStops;
        var result = new List<SegmentLoad>();
        for (var i = 0; i < stops.Count - 1; i++)
        {
            var seq = stops[i].Seq;
            var onBoard = Loads.Where(l => Stop(l.PickupStopId).Seq <= seq && Stop(l.DropStopId).Seq > seq).ToList();
            result.Add(new SegmentLoad(i, stops[i].Id, stops[i + 1].Id, $"{StopLabel(i + 1)} → {StopLabel(i + 2)}",
                onBoard.Sum(l => l.Pallets ?? 0), onBoard.Sum(l => l.MassKg ?? 0),
                onBoard.Any(l => l.MassKg is null), onBoard.Any(l => l.Pallets is null)));
        }
        return result;
    }

    /// <summary>All reasons the plan cannot be confirmed. Resource conflicts come from Fleet.</summary>
    public IReadOnlyList<PlanProblem> Validate(IEnumerable<ResourceConflict> resourceConflicts)
    {
        var problems = new List<PlanProblem>();
        var none = MessageDto.P();
        if (Loads.Count == 0) problems.Add(new("empty_plan", none));
        if (CarrierType == CarrierType.Own)
        {
            if (VehicleId is null) problems.Add(new("vehicle_missing", none, ResourceType: "vehicle"));
            if (DriverId is null) problems.Add(new("driver_missing", none, ResourceType: "driver"));
        }
        else if (SubcontractorId is null)
            problems.Add(new("carrier_missing", none, ResourceType: "carrier"));

        foreach (var seg in Segments())
        {
            if (CapacityPallets is { } cap && seg.Pallets > cap)
                problems.Add(new("segment_capacity_exceeded", MessageDto.P(("segment", seg.Label), ("load", seg.Pallets), ("limit", cap), ("unit", "pallets")),
                    seg.FromStopId, seg.Label));
            if (CapacityKg is { } kg && !seg.MassUnknown && seg.MassKg > kg)
                problems.Add(new("segment_mass_exceeded", MessageDto.P(("segment", seg.Label), ("load", seg.MassKg), ("limit", kg), ("unit", "kg")),
                    seg.FromStopId, seg.Label));
        }
        foreach (var load in Loads.Where(l => l.MassKg is null))
            problems.Add(new("mass_unknown", MessageDto.P(("order", load.OrderNumber), ("lot", load.LotCode))));
        foreach (var load in Loads.Where(l => l.Pallets is null))
            problems.Add(new("pallets_unknown", MessageDto.P(("order", load.OrderNumber), ("lot", load.LotCode))));
        foreach (var load in Loads.Where(l => Stop(l.PickupStopId).Seq >= Stop(l.DropStopId).Seq))
            problems.Add(new("stop_order_invalid", MessageDto.P(("order", load.OrderNumber)), load.PickupStopId));
        if (Loads.Count > 0 && PlannedPeriod() is null)
            problems.Add(new("times_missing", none));
        foreach (var c in resourceConflicts)
            problems.Add(new("resource_conflict", MessageDto.P(("resourceType", c.ResourceType), ("resource", c.Label), ("conflictKind", c.ConflictKind),
                ("conflictTrip", c.ConflictLabel), ("from", c.From), ("to", c.To)), ResourceType: c.ResourceType, ResourceId: c.ResourceId));
        return problems;
    }

    /// <summary>draft → validated (no problems) or stays draft.</summary>
    public void ApplyValidation(IReadOnlyList<PlanProblem> problems)
    {
        if (PlanState == TripPlanState.Confirmed) return;
        PlanState = problems.Count == 0 ? TripPlanState.Validated : TripPlanState.Draft;
    }

    /// <summary>validated → confirmed (new version, loads become current) or → conflict.</summary>
    public bool Confirm(IReadOnlyList<PlanProblem> problems, DateTimeOffset now)
    {
        EnsureEditable();
        if (PlanState == TripPlanState.Confirmed)
            throw new ConflictException("already_confirmed", $"The plan of trip {Number} is already confirmed (version {PlanVersion}).").P("trip", Number).P("version", PlanVersion);
        if (problems.Count > 0)
        {
            PlanState = TripPlanState.Conflict;
            ConflictCodes = string.Join(",", problems.Select(p => p.Code).Distinct());
            return false;
        }
        PlanState = TripPlanState.Confirmed;
        PlanVersion++;
        ConfirmedAt = now;
        ConflictCodes = null;
        foreach (var l in Loads) l.IsCurrent = true;
        return true;
    }

    public void MarkConflict(string code)
    {
        PlanState = TripPlanState.Conflict;
        ConflictCodes = code;
    }

    public void Acknowledge(int version, DateTimeOffset now)
    {
        if (PlanState != TripPlanState.Confirmed || PlanVersion == 0)
            throw new ConflictException("plan_not_confirmed", "The plan is not confirmed yet; there is nothing to acknowledge.").P("trip", Number);
        if (version != PlanVersion)
            throw new ConflictException("plan_version_outdated", $"The current plan version is {PlanVersion}. Reload the trip.").P("currentVersion", PlanVersion)
                .With("currentVersion", PlanVersion);
        DriverAckVersion = version;
        DriverAckAt = now;
    }

    /// <summary>Operational event at a stop. Order per stop: arrived → work done (loading/unloading) → departed; stops in sequence.</summary>
    public StopEventOutcome RecordStopEvent(Guid stopId, StopEventType type, DateTimeOffset at)
    {
        if (PlanVersion == 0)
            throw new ConflictException("plan_not_confirmed", "The trip plan is not confirmed; events cannot be recorded on a draft.").P("trip", Number);
        if (ExecutionState == TripExecutionState.Completed && type != StopEventType.Departed)
            throw new ConflictException("trip_completed", $"Trip {Number} is completed.").P("trip", Number);
        var stop = Stop(stopId);
        var current = type switch
        {
            StopEventType.Arrived => stop.ArrivedAt,
            StopEventType.WorkDone => stop.WorkDoneAt,
            _ => stop.DepartedAt,
        };
        if (current is not null) return new StopEventOutcome(true, [], [], false);

        var previous = OrderedStops.Where(s => s.Seq < stop.Seq).ToList();
        switch (type)
        {
            case StopEventType.Arrived:
                if (previous.Any(s => s.WorkDoneAt is null))
                    throw new ConflictException("previous_stop_open", "The previous stop is not finished.");
                foreach (var p in previous.Where(p => p.DepartedAt is null)) p.DepartedAt = at;
                stop.ArrivedAt = at;
                break;
            case StopEventType.WorkDone:
                if (stop.ArrivedAt is null)
                    throw new ConflictException("not_arrived", "Report arrival at the stop first.");
                stop.WorkDoneAt = at;
                break;
            case StopEventType.Departed:
                if (stop.WorkDoneAt is null)
                    throw new ConflictException("work_not_done", "Report finished loading or unloading first.");
                stop.DepartedAt = at;
                break;
        }

        if (ExecutionState == TripExecutionState.NotStarted) ExecutionState = TripExecutionState.InProgress;

        IReadOnlyList<TripLoad> picked = [], delivered = [];
        if (type == StopEventType.WorkDone)
        {
            picked = Loads.Where(l => l.PickupStopId == stop.Id).ToList();
            delivered = Loads.Where(l => l.DropStopId == stop.Id).ToList();
        }
        var completed = false;
        if (ExecutionState != TripExecutionState.Completed && Stops.All(s => s.WorkDoneAt is not null))
        {
            ExecutionState = TripExecutionState.Completed;
            CompletedAt = at;
            completed = true;
        }
        return new StopEventOutcome(false, picked, delivered, completed);
    }
}

public sealed record LegSnapshot(Guid LegId, Guid LotId, Guid OrderId, string OrderNumber, string LotCode, int? Pallets, decimal? MassKg,
    Location From, Location To, DateTimeOffset? ReadyFrom, DateTimeOffset? ReadyTo, DateTimeOffset? DueFrom, DateTimeOffset? DueTo);

public sealed class TripStop
{
    public Guid Id { get; set; }
    public Guid TripId { get; set; }
    public int Seq { get; set; }
    public Location Location { get; set; } = null!;
    public DateTimeOffset? PlannedArrival { get; set; }
    public DateTimeOffset? PlannedDeparture { get; set; }
    public DateTimeOffset? WindowFrom { get; set; }
    public DateTimeOffset? WindowTo { get; set; }
    public string? Instructions { get; set; }
    public string? ContactName { get; set; }
    public string? ContactPhone { get; set; }
    public DateTimeOffset? ArrivedAt { get; set; }
    public DateTimeOffset? WorkDoneAt { get; set; }
    public DateTimeOffset? DepartedAt { get; set; }
    /// <summary>Code list delayReasons, set with a stop event when the stop was late.</summary>
    public string? DelayReasonCode { get; set; }

    public StopEventType? NextEvent => ArrivedAt is null ? StopEventType.Arrived
        : WorkDoneAt is null ? StopEventType.WorkDone
        : DepartedAt is null ? StopEventType.Departed : null;
}

/// <summary>Assignment of a leg to a trip. At most one current load per leg (partial unique index).</summary>
public sealed class TripLoad
{
    public Guid Id { get; set; }
    public Guid TripId { get; set; }
    public Guid LegId { get; set; }
    public Guid LotId { get; set; }
    public Guid OrderId { get; set; }
    public string OrderNumber { get; set; } = "";
    public string LotCode { get; set; } = "";
    public int? Pallets { get; set; }
    public decimal? MassKg { get; set; }
    public Guid PickupStopId { get; set; }
    public Guid DropStopId { get; set; }
    public bool IsCurrent { get; set; }
    public DateTimeOffset AssignedAt { get; set; }
}

public sealed class TripPlanVersion
{
    public Guid Id { get; set; }
    public Guid TripId { get; set; }
    public int VersionNo { get; set; }
    public DateTimeOffset ConfirmedAt { get; set; }
    public string ConfirmedBy { get; set; } = "";
    public string? Reason { get; set; }
    public string Snapshot { get; set; } = "{}";
}
