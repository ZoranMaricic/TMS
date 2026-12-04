using Tms.Shared.Abstractions.Exceptions;

namespace Tms.Modules.Fleet.Core;

public enum ResourceType { Vehicle, Trailer, Driver }
public enum ReservationKind { Trip, Service, Absence }
public enum ReservationStatus { Confirmed, Released }

public sealed class Vehicle
{
    public Guid Id { get; set; }
    public string Registration { get; set; } = "";
    public string Kind { get; set; } = "truck";
    public string? Make { get; set; }
    /// <summary>EU vehicle category N1 | N2 | N3 (excise refund applies to N2/N3).</summary>
    public string? Category { get; set; }
    public int? CapacityPallets { get; set; }
    public decimal? CapacityKg { get; set; }
    public DateOnly? TechnicalInspectionUntil { get; set; }
    public DateOnly? RegistrationUntil { get; set; }
    public bool IsActive { get; set; } = true;
    public uint Version { get; set; }
}

public sealed class Trailer
{
    public Guid Id { get; set; }
    public string Code { get; set; } = "";
    public string? Registration { get; set; }
    public int? CapacityPallets { get; set; }
    public decimal? CapacityKg { get; set; }
    public DateOnly? TechnicalInspectionUntil { get; set; }
    public bool IsActive { get; set; } = true;
    public uint Version { get; set; }
}

public sealed class Driver
{
    public Guid Id { get; set; }
    public string FullName { get; set; } = "";
    public string ShortName { get; set; } = "";
    public string? Phone { get; set; }
    public Guid? UserId { get; set; }
    public DateOnly? LicenseUntil { get; set; }
    public bool IsActive { get; set; } = true;
    public uint Version { get; set; }
}

public sealed class ServiceEvent
{
    public Guid Id { get; set; }
    public ResourceType ResourceType { get; set; }
    public Guid ResourceId { get; set; }
    public string Kind { get; set; } = "service";
    public DateTimeOffset StartsAt { get; set; }
    public DateTimeOffset EndsAt { get; set; }
    public string? Note { get; set; }
    public bool Cancelled { get; set; }
}

public sealed class Absence
{
    public Guid Id { get; set; }
    public Guid DriverId { get; set; }
    public DateTimeOffset StartsAt { get; set; }
    public DateTimeOffset EndsAt { get; set; }
    public string Reason { get; set; } = "";
    public bool Cancelled { get; set; }
}

/// <summary>
/// One booked interval [StartsAt, EndsAt) of one resource. Only confirmed reservations block; the database enforces it with
/// EXCLUDE USING gist (resource_id WITH =, period WITH &&) WHERE (status = 'confirmed').
/// </summary>
public sealed class Reservation
{
    public Guid Id { get; set; }
    public ResourceType ResourceType { get; set; }
    public Guid ResourceId { get; set; }
    public ReservationKind Kind { get; set; }
    public Guid SourceId { get; set; }
    public string Label { get; set; } = "";
    public DateTimeOffset StartsAt { get; set; }
    public DateTimeOffset EndsAt { get; set; }
    public ReservationStatus Status { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public static Reservation Create(ResourceType type, Guid resourceId, ReservationKind kind, Guid sourceId, string label,
        DateTimeOffset startsAt, DateTimeOffset endsAt, DateTimeOffset now)
    {
        if (endsAt <= startsAt)
            throw new ValidationException("invalid_period", "The end of the period must be after its start.");
        return new Reservation
        {
            Id = Guid.CreateVersion7(), ResourceType = type, ResourceId = resourceId, Kind = kind, SourceId = sourceId, Label = label,
            StartsAt = startsAt.ToUniversalTime(), EndsAt = endsAt.ToUniversalTime(), Status = ReservationStatus.Confirmed, CreatedAt = now,
        };
    }

    /// <summary>Half-open intervals [a, b) and [c, d) overlap when a &lt; d and c &lt; b (touching ends do not overlap).</summary>
    public bool Overlaps(DateTimeOffset start, DateTimeOffset end) => StartsAt < end && start < EndsAt;
}

public static class ReservationPolicy
{
    public static IReadOnlyList<Reservation> Conflicts(IEnumerable<Reservation> existing, Guid resourceId,
        DateTimeOffset start, DateTimeOffset end, Guid? ignoreSourceId = null) =>
        existing.Where(r => r.Status == ReservationStatus.Confirmed && r.ResourceId == resourceId &&
                            (ignoreSourceId is null || r.SourceId != ignoreSourceId) && r.Overlaps(start, end))
            .OrderBy(r => r.StartsAt).ToList();

    public static void EnsureNoOverlap(IEnumerable<Reservation> existing, Reservation candidate, string resourceLabel)
    {
        var c = Conflicts(existing, candidate.ResourceId, candidate.StartsAt, candidate.EndsAt, candidate.SourceId).FirstOrDefault();
        if (c is not null)
            throw Overlap(candidate.ResourceType, resourceLabel, c);
    }

    /// <summary>409 reservation_overlap with params: resourceType, resource, conflictKind (trip|service|absence), conflictTrip, from, to.</summary>
    public static ConflictException Overlap(ResourceType type, string resourceLabel, Reservation? conflict)
    {
        var e = new ConflictException("reservation_overlap",
            conflict is null ? $"{resourceLabel} is already reserved for that period."
                             : $"{resourceLabel} is busy ({conflict.Kind.ToString().ToLowerInvariant()} {conflict.StartsAt:O} – {conflict.EndsAt:O}).");
        e.P("resourceType", type).P("resource", resourceLabel);
        if (conflict is not null)
            e.P("conflictKind", conflict.Kind).P("conflictTrip", conflict.Kind == ReservationKind.Trip ? conflict.Label : null)
             .P("from", conflict.StartsAt).P("to", conflict.EndsAt);
        return e;
    }
}
