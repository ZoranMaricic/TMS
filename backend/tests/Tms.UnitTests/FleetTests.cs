using Tms.Modules.Fleet.Core;
using Tms.Shared.Abstractions.Exceptions;

namespace Tms.UnitTests;

public class FleetTests
{
    private static readonly Guid Vehicle = Guid.NewGuid();
    private static readonly DateTimeOffset D = new(2026, 12, 2, 0, 0, 0, TimeSpan.Zero);
    private static Reservation R(int from, int to, ReservationKind kind = ReservationKind.Trip, Guid? source = null, Guid? resource = null) =>
        Reservation.Create(ResourceType.Vehicle, resource ?? Vehicle, kind, source ?? Guid.NewGuid(), "T-0409", D.AddHours(from), D.AddHours(to), D);

    [Theory]
    [InlineData(8, 12, 11, 13, true)]
    [InlineData(8, 12, 12, 14, false)] // [) — touching ends do not overlap
    [InlineData(8, 12, 6, 8, false)]
    [InlineData(8, 12, 9, 10, true)]
    [InlineData(8, 12, 7, 13, true)]
    public void Reservations_are_half_open_intervals(int a, int b, int c, int d, bool overlaps) =>
        Assert.Equal(overlaps, R(a, b).Overlaps(D.AddHours(c), D.AddHours(d)));

    [Fact]
    public void Overlapping_confirmed_reservation_of_same_resource_is_rejected()
    {
        var service = R(8, 12, ReservationKind.Service);
        var ex = Assert.Throws<ConflictException>(() => ReservationPolicy.EnsureNoOverlap([service], R(8, 14), "Vozilo BG-123-AA"));
        Assert.Equal("reservation_overlap", ex.Code);
        Assert.Equal("service", ex.Params["conflictKind"]);
        Assert.Equal("Vozilo BG-123-AA", ex.Params["resource"]);
    }

    [Fact]
    public void Other_resources_released_reservations_and_the_same_trip_do_not_conflict()
    {
        var trip = Guid.NewGuid();
        var other = R(8, 12, resource: Guid.NewGuid());
        var released = R(8, 12);
        released.Status = ReservationStatus.Released;
        var sameTrip = R(8, 12, source: trip);
        ReservationPolicy.EnsureNoOverlap([other, released, sameTrip], R(9, 11, source: trip), "Vozilo");
        Assert.Empty(ReservationPolicy.Conflicts([other, released, sameTrip], Vehicle, D.AddHours(9), D.AddHours(11), trip));
    }

    [Fact]
    public void Reservation_period_must_be_positive()
    {
        Assert.Throws<ValidationException>(() => R(12, 12));
        Assert.Throws<ValidationException>(() => R(12, 8));
    }
}
