using Tms.Modules.Transport.Core.Domain;
using Tms.Shared.Abstractions.Kernel;

namespace Tms.Modules.Transport.Application;

internal static class Mapping
{
    public static LocationDto Dto(this Location l) => LocationDto.From(l)!;

    public static OrderListItemDto ToListItem(this Order o) => new(o.Id, o.Number, o.Status, o.ClientId, o.ClientName, o.Route(),
        o.Lots.Sum(l => l.Pallets ?? 0), o.Lots.Count > 0 && o.Lots.All(l => l.MassKg is not null) ? o.Lots.Sum(l => l.MassKg!.Value) : null,
        o.Team, o.PickupFrom, o.DeliveryTo, MoneyDto.From(o.SalesTotal, o.Currency), o.CreatedAt, o.Version, o.OwnerUserId, o.OwnerName);

    public static LotDto ToDto(this CargoLot lot, IReadOnlyDictionary<Guid, (Guid TripId, string Number, bool Current)> legTrips) =>
        new(lot.Id, lot.Code, lot.Description, lot.Pallets, lot.MassKg, lot.Ldm, lot.Adr, lot.ParentLotId, lot.SplitFromPallets,
            lot.Legs.OrderBy(l => l.Seq).Select(l =>
            {
                var t = legTrips.TryGetValue(l.Id, out var x) ? x : default;
                return new LegDto(l.Id, l.Seq, l.From.Dto(), l.To.Dto(), l.Status, l.ReadyFrom, l.ReadyTo, l.DueFrom, l.DueTo, l.DeliveredAt,
                    t.TripId == Guid.Empty ? null : t.TripId, t.Number, t.Current, l.DistanceKm);
            }).ToList(), lot.GoodsTypeCode, lot.PackagingCode);

    public static TripListItemDto ToListItem(this Trip t)
    {
        var period = t.PlannedPeriod();
        var stops = t.OrderedStops;
        var route = stops.Count == 0 ? "—" : string.Join(" → ", stops.Select(s => s.Location.City).Aggregate(new List<string>(),
            (acc, c) => { if (acc.Count == 0 || acc[^1] != c) acc.Add(c); return acc; }));
        var segs = t.Segments();
        return new TripListItemDto(t.Id, t.Number, t.PlanDate, t.CarrierType, t.VehicleLabel, t.TrailerLabel, t.DriverName,
            t.SubcontractorName, t.CapacityPallets, t.CapacityKg, t.PlanState, t.ExecutionState, t.Stage, t.PlanVersion,
            t.DriverAckVersion, t.DriverMustAcknowledge, t.Stops.Count, route, segs.Count == 0 ? 0 : segs.Max(s => s.Pallets),
            period?.From, period?.To, t.Eta, Codes(t.ConflictCodes), t.Version,
            t.Loads.Select(l => l.OrderNumber).Distinct().OrderBy(n => n).ToList(), null, null, Now(t), Next(t));
    }

    /// <summary>Where the trip is now: trip_now_not_started | trip_now_at_stop {place, stopKind} | trip_now_driving {to, from} | trip_now_completed {at}.</summary>
    public static MessageDto Now(Trip t)
    {
        var stops = t.OrderedStops;
        if (t.ExecutionState == TripExecutionState.Completed) return MessageDto.Of("trip_now_completed", ("at", t.CompletedAt));
        var atStop = stops.LastOrDefault(s => s.ArrivedAt is not null && s.DepartedAt is null);
        if (atStop is not null) return MessageDto.Of("trip_now_at_stop", ("place", atStop.Location.City), ("stopKind", StopKind(t, atStop)), ("since", atStop.ArrivedAt));
        var departed = stops.LastOrDefault(s => s.DepartedAt is not null);
        if (departed is not null)
        {
            var next = stops.FirstOrDefault(s => s.Seq > departed.Seq && s.ArrivedAt is null);
            return MessageDto.Of("trip_now_driving", ("from", departed.Location.City), ("to", next?.Location.City), ("since", departed.DepartedAt));
        }
        return MessageDto.Of("trip_now_not_started");
    }

    /// <summary>Next stop: trip_next_stop {place, stopKind, windowFrom?, windowTo?, plannedArrival?, eta?}; null when nothing is left.</summary>
    public static MessageDto? Next(Trip t)
    {
        if (t.ExecutionState == TripExecutionState.Completed) return null;
        var next = t.OrderedStops.FirstOrDefault(s => s.ArrivedAt is null);
        if (next is null) return null;
        var isLast = t.OrderedStops.Last().Id == next.Id;
        return MessageDto.Of("trip_next_stop", ("place", next.Location.City), ("stopKind", StopKind(t, next)), ("windowFrom", next.WindowFrom),
            ("windowTo", next.WindowTo), ("plannedArrival", next.PlannedArrival), ("eta", isLast ? t.Eta : null));
    }

    public static PlanProblemDto ToDto(this PlanProblem p) => new(p.Code, p.Params, p.StopId, p.Segment, p.ResourceType, p.ResourceId);

    public static IReadOnlyList<string> Codes(string? joined) =>
        string.IsNullOrEmpty(joined) ? [] : joined.Split(',', StringSplitOptions.RemoveEmptyEntries);

    public static TripDetailDto ToDetail(this Trip t, IReadOnlyList<PlanProblem> problems)
    {
        var period = t.PlannedPeriod();
        var stops = t.OrderedStops.Select(s => new TripStopDto(s.Id, s.Seq, Trip.StopLabel(s.Seq), s.Location.Dto(), s.PlannedArrival,
            s.PlannedDeparture, s.WindowFrom, s.WindowTo, s.Instructions, s.ContactName, s.ContactPhone, s.ArrivedAt, s.WorkDoneAt,
            s.DepartedAt, s.NextEvent,
            t.Loads.Where(l => l.PickupStopId == s.Id).Select(l => new StopActionDto(l.Id, l.OrderId, l.OrderNumber, l.LotCode, "pickup", l.Pallets, l.MassKg))
                .Concat(t.Loads.Where(l => l.DropStopId == s.Id).Select(l => new StopActionDto(l.Id, l.OrderId, l.OrderNumber, l.LotCode, "drop", l.Pallets, l.MassKg)))
                .ToList())).ToList();
        var loads = t.Loads.Select(l => new TripLoadDto(l.Id, l.LegId, l.LotId, l.OrderId, l.OrderNumber, l.LotCode, l.Pallets, l.MassKg,
            l.PickupStopId, l.DropStopId, l.IsCurrent)).ToList();
        var segments = t.Segments().Select(s => new SegmentDto(s.Label, s.FromStopId, s.ToStopId, s.Pallets, s.MassKg, s.MassUnknown,
            t.CapacityPallets, t.CapacityKg,
            (t.CapacityPallets is { } cp && s.Pallets > cp) || (t.CapacityKg is { } ck && !s.MassUnknown && s.MassKg > ck))).ToList();
        return new TripDetailDto(t.Id, t.Number, t.PlanDate, t.CarrierType, t.VehicleId, t.VehicleLabel, t.TrailerId, t.TrailerLabel,
            t.DriverId, t.DriverName, t.SubcontractorId, t.SubcontractorName, t.SubcontractorConfirmed, t.CapacityPallets, t.CapacityKg,
            t.PlanState, t.ExecutionState, t.Stage, t.PlanVersion, t.DriverAckVersion, t.DriverMustAcknowledge, Codes(t.ConflictCodes),
            t.LastChangeReason, t.ConfirmedAt, t.CompletedAt, period?.From, period?.To, t.Eta, stops, loads, segments,
            problems.Select(p => p.ToDto()).ToList(), t.Version);
    }

    public static string StopKind(Trip t, TripStop s)
    {
        var pick = t.Loads.Any(l => l.PickupStopId == s.Id);
        var drop = t.Loads.Any(l => l.DropStopId == s.Id);
        return pick && drop ? "transshipment" : pick ? "loading" : drop ? "unloading" : "other";
    }
}
