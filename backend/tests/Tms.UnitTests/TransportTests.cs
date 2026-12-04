using Tms.Modules.Transport.Core.Domain;
using Tms.Shared.Abstractions.Exceptions;

namespace Tms.UnitTests;

public class TransportTests
{
    private static readonly DateTimeOffset Day = new(2026, 12, 2, 7, 0, 0, TimeSpan.Zero);
    private static Location L(string city) => new(null, null, city, "RS");

    private static LegSnapshot Leg(string order, int? pallets, decimal? mass, string from, string to, int hourFrom, int hourTo) =>
        new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), order, "L-1", pallets, mass, L(from), L(to),
            Day.AddHours(hourFrom), Day.AddHours(hourFrom + 1), Day.AddHours(hourTo), Day.AddHours(hourTo + 1));

    private static Trip NewTrip(int capacity = 13) => new()
    {
        Id = Guid.NewGuid(), Number = "T-0415", PlanDate = new DateOnly(2026, 12, 2), CarrierType = CarrierType.Own,
        VehicleId = Guid.NewGuid(), VehicleLabel = "BG-123-AA", DriverId = Guid.NewGuid(), DriverName = "M. Petrović",
        CapacityPallets = capacity, CapacityKg = 12000m,
    };

    /// <summary>Design scenario T-0415: A +8, B +6, C −6, D −8 with capacity 13 → segment B → C carries 14.</summary>
    private static Trip DesignTrip(decimal? massOf190 = 3600m)
    {
        var trip = NewTrip();
        var a = trip.AddStop(L("Beograd"), Day, Day.AddHours(2));
        var b = trip.AddStop(L("Pančevo"), Day.AddHours(1.5), Day.AddHours(2));
        var c = trip.AddStop(L("Niš"), Day.AddHours(5), Day.AddHours(7));
        var d = trip.AddStop(L("Niš"), Day.AddHours(7), Day.AddHours(9));
        trip.AddLoad(Leg("N-2026-0187", 8, 4800m, "Beograd", "Niš", 0, 7), a.Id, d.Id, Day);
        trip.AddLoad(Leg("N-2026-0190", 6, massOf190, "Pančevo", "Niš", 1, 5), b.Id, c.Id, Day);
        return trip;
    }

    [Fact]
    public void Segment_capacity_is_computed_per_segment_and_exceeded_on_B_to_C()
    {
        var trip = DesignTrip();
        var segments = trip.Segments();
        Assert.Equal([8, 14, 8], segments.Select(s => s.Pallets));
        Assert.Equal("B → C", segments[1].Label);

        var problems = trip.Validate([]);
        var cap = Assert.Single(problems, p => p.Code == "segment_capacity_exceeded");
        Assert.Equal("B → C", cap.Params["segment"]);
        Assert.Equal("14", cap.Params["load"]);
        Assert.Equal("13", cap.Params["limit"]);
        Assert.Equal("pallets", cap.Params["unit"]);
        Assert.Equal("B → C", cap.Segment);
    }

    [Fact]
    public void Dropping_goods_frees_capacity_for_the_next_segment()
    {
        var trip = NewTrip(capacity: 8);
        var a = trip.AddStop(L("Beograd"), Day, Day.AddHours(1));
        var b = trip.AddStop(L("Niš"), Day.AddHours(3), Day.AddHours(4));
        var c = trip.AddStop(L("Leskovac"), Day.AddHours(5), Day.AddHours(6));
        trip.AddLoad(Leg("N-1", 8, 100m, "Beograd", "Niš", 0, 3), a.Id, b.Id, Day);
        trip.AddLoad(Leg("N-2", 8, 100m, "Niš", "Leskovac", 3, 5), b.Id, c.Id, Day);
        Assert.Equal([8, 8], trip.Segments().Select(s => s.Pallets));
        Assert.DoesNotContain(trip.Validate([]), p => p.Code.StartsWith("segment_"));
    }

    [Fact]
    public void Unknown_mass_is_a_problem_not_zero()
    {
        var trip = DesignTrip(massOf190: null);
        var seg = trip.Segments()[1];
        Assert.True(seg.MassUnknown);
        Assert.Contains(trip.Validate([]), p => p.Code == "mass_unknown" && p.Params["order"] == "N-2026-0190");
    }

    [Fact]
    public void Resource_conflicts_from_fleet_block_confirmation_and_put_plan_into_conflict()
    {
        var trip = DesignTrip();
        var problems = trip.Validate([new ResourceConflict("vehicle", trip.VehicleId!.Value, "BG-123-AA", "service", null, Day.AddHours(1), Day.AddHours(5))]);
        var rc = Assert.Single(problems, p => p.Code == "resource_conflict");
        Assert.Equal("service", rc.Params["conflictKind"]);
        Assert.Equal("BG-123-AA", rc.Params["resource"]);
        Assert.False(trip.Confirm(problems, Day));
        Assert.Equal(TripPlanState.Conflict, trip.PlanState);
        Assert.Contains("resource_conflict", trip.ConflictCodes);
        Assert.Equal(0, trip.PlanVersion);
        Assert.All(trip.Loads, l => Assert.False(l.IsCurrent));
    }

    [Fact]
    public void Plan_state_machine_draft_validated_confirmed_and_new_version_after_change()
    {
        var trip = NewTrip();
        trip.AddLoad(Leg("N-1", 5, 1000m, "Beograd", "Niš", 0, 4), null, null, Day);
        Assert.Equal(TripPlanStage.Draft, trip.Stage);

        var problems = trip.Validate([]);
        Assert.Empty(problems);
        trip.ApplyValidation(problems);
        Assert.Equal(TripPlanStage.Validated, trip.Stage);

        Assert.True(trip.Confirm(problems, Day));
        Assert.Equal(TripPlanStage.Confirmed, trip.Stage);
        Assert.Equal(1, trip.PlanVersion);
        Assert.All(trip.Loads, l => Assert.True(l.IsCurrent));
        Assert.True(trip.DriverMustAcknowledge);

        trip.Acknowledge(1, Day);
        Assert.Equal(TripPlanStage.Acknowledged, trip.Stage);
        Assert.Throws<ConflictException>(() => trip.Confirm([], Day)); // already confirmed

        // Changing a seen plan makes a draft; confirming creates version 2 and the driver must acknowledge again.
        trip.AddStop(L("Kragujevac"), Day.AddHours(5), Day.AddHours(6));
        Assert.Equal(TripPlanStage.Draft, trip.Stage);
        Assert.True(trip.Confirm(trip.Validate([]), Day));
        Assert.Equal(2, trip.PlanVersion);
        Assert.True(trip.DriverMustAcknowledge);
        Assert.Throws<ConflictException>(() => trip.Acknowledge(1, Day));
    }

    [Fact]
    public void Stop_events_follow_order_complete_trip_and_are_naturally_idempotent()
    {
        var trip = NewTrip();
        var load = trip.AddLoad(Leg("N-1", 5, 1000m, "Beograd", "Niš", 0, 4), null, null, Day);
        Assert.Throws<ConflictException>(() => trip.RecordStopEvent(load.PickupStopId, StopEventType.Arrived, Day)); // not confirmed
        trip.Confirm(trip.Validate([]), Day);

        Assert.Throws<ConflictException>(() => trip.RecordStopEvent(load.PickupStopId, StopEventType.WorkDone, Day));
        Assert.Throws<ConflictException>(() => trip.RecordStopEvent(load.DropStopId, StopEventType.Arrived, Day)); // previous stop open

        trip.RecordStopEvent(load.PickupStopId, StopEventType.Arrived, Day);
        Assert.Equal(TripExecutionState.InProgress, trip.ExecutionState);
        Assert.True(trip.RecordStopEvent(load.PickupStopId, StopEventType.Arrived, Day.AddMinutes(5)).AlreadyRecorded);
        var picked = trip.RecordStopEvent(load.PickupStopId, StopEventType.WorkDone, Day.AddMinutes(30));
        Assert.Single(picked.PickedUp);
        Assert.Throws<ConflictException>(() => trip.RemoveLoad(load.Id)); // goods on board are never removed silently

        trip.RecordStopEvent(load.DropStopId, StopEventType.Arrived, Day.AddHours(4));
        var done = trip.RecordStopEvent(load.DropStopId, StopEventType.WorkDone, Day.AddHours(5));
        Assert.Single(done.Delivered);
        Assert.True(done.TripCompleted);
        Assert.Equal(TripExecutionState.Completed, trip.ExecutionState);
        Assert.NotNull(trip.Stop(load.PickupStopId).DepartedAt); // auto-departed on arrival at next stop
    }

    [Fact]
    public void Pickup_must_be_before_drop()
    {
        var trip = NewTrip();
        var a = trip.AddStop(L("Beograd"), Day, null);
        var b = trip.AddStop(L("Niš"), Day.AddHours(3), null);
        Assert.Throws<ValidationException>(() => trip.AddLoad(Leg("N-1", 1, 1m, "Niš", "Beograd", 0, 3), b.Id, a.Id, Day));
        trip.AddLoad(Leg("N-1", 1, 1m, "Beograd", "Niš", 0, 3), a.Id, b.Id, Day);
        Assert.Throws<ValidationException>(() => trip.ReorderStops([b.Id, a.Id]));
    }

    private static CargoLot NewLot(int? pallets = 12, decimal? mass = 7200m)
    {
        var lot = new CargoLot { Id = Guid.NewGuid(), OrderId = Guid.NewGuid(), Code = "L-1", Pallets = pallets, MassKg = mass, Ldm = 4.8m };
        lot.Legs.Add(new Leg { Id = Guid.NewGuid(), LotId = lot.Id, Seq = 1, From = L("Beograd"), To = L("Kragujevac") });
        return lot;
    }

    [Fact]
    public void Splitting_a_lot_preserves_quantity_and_known_mass()
    {
        var lot = NewLot();
        var created = lot.Split(4, null, "L-2");
        Assert.Equal(8, lot.Pallets);
        Assert.Equal(4, created.Pallets);
        Assert.Equal(7200m, lot.MassKg + created.MassKg);
        Assert.Equal(2400m, created.MassKg);
        Assert.Equal(4.8m, lot.Ldm + created.Ldm);
        Assert.Equal(lot.Id, created.ParentLotId);
        Assert.Equal(12, created.SplitFromPallets);
        Assert.Single(created.Legs);
        Assert.Equal("Kragujevac", created.Legs[0].To.City);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(12)]
    [InlineData(13)]
    public void Split_must_leave_goods_in_both_lots(int pallets) =>
        Assert.Throws<ValidationException>(() => NewLot().Split(pallets, null, "L-2"));

    [Fact]
    public void Planned_lot_cannot_be_split_and_unknown_mass_stays_unknown()
    {
        var planned = NewLot();
        planned.Legs[0].Status = LegStatus.Planned;
        Assert.Throws<ConflictException>(() => planned.Split(4, null, "L-2"));

        var unknown = NewLot(mass: null);
        var created = unknown.Split(2, null, "L-2");
        Assert.Null(created.MassKg);
        Assert.Null(unknown.MassKg);
        Assert.Throws<ValidationException>(() => NewLot(mass: null).Split(2, 100m, "L-2"));
    }

    [Fact]
    public void Transshipment_splits_a_leg_in_two()
    {
        var lot = NewLot();
        var second = lot.SplitLeg(lot.Legs[0].Id, L("Niš"));
        Assert.Equal(2, lot.Legs.Count);
        Assert.Equal("Niš", lot.Legs[0].To.City);
        Assert.Equal("Niš", second.From.City);
        Assert.Equal("Kragujevac", second.To.City);
        Assert.Equal(2, second.Seq);
    }
}
