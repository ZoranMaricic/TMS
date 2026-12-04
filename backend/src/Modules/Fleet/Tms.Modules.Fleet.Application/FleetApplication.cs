using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tms.Modules.Fleet.Core;
using Tms.Shared.Abstractions.Exceptions;
using Tms.Shared.Abstractions.Kernel;

namespace Tms.Modules.Fleet.Application;

public interface IFleetDb
{
    DbSet<Vehicle> Vehicles { get; }
    DbSet<Trailer> Trailers { get; }
    DbSet<Driver> Drivers { get; }
    DbSet<Reservation> Reservations { get; }
    DbSet<ServiceEvent> Services { get; }
    DbSet<Absence> Absences { get; }
    Task<int> SaveChangesAsync(CancellationToken ct = default);
    void Publish(Tms.Shared.Abstractions.Messaging.IEvent @event);
    void SetOriginalVersion<T>(T entity, uint version) where T : class;
    /// <summary>Runs <paramref name="action"/> under a savepoint; DB exclusion violations become a ConflictException and are rolled back.</summary>
    Task RunGuardedAsync(Func<Task> action, Func<ConflictException> onExclusionViolation, CancellationToken ct);
}

// ---------------- Module contracts (served) ----------------
public sealed record FleetResourcesRequest(Guid? VehicleId, Guid? TrailerId, Guid? DriverId);
public sealed record FleetResourcesResponse(string? VehicleLabel, int? VehicleCapacityPallets, decimal? VehicleCapacityKg,
    string? TrailerLabel, int? TrailerCapacityPallets, decimal? TrailerCapacityKg, string? DriverName, bool VehicleFound, bool TrailerFound, bool DriverFound);
public sealed record FleetResourceRef(string ResourceType, Guid ResourceId, string Label);
public sealed record FleetAvailabilityRequest(Guid TripId, IReadOnlyList<FleetResourceRef> Resources, DateTimeOffset From, DateTimeOffset To);
public sealed record FleetConflictDto(string ResourceType, Guid ResourceId, string Label, string Kind, string? ConflictLabel, DateTimeOffset From, DateTimeOffset To);
public sealed record FleetAvailabilityResponse(IReadOnlyList<FleetConflictDto> Conflicts);
public sealed record FleetReserveRequest(Guid TripId, string TripNumber, IReadOnlyList<FleetResourceRef> Resources, DateTimeOffset From, DateTimeOffset To);
public sealed record FleetReleaseRequest(Guid TripId);
/// <summary>Services/absences changed: plans may have new resource conflicts (read models refresh).</summary>
public sealed record FleetScheduleChanged(string ResourceType, Guid ResourceId) : Tms.Shared.Abstractions.Messaging.IEvent;
public sealed record FleetDriverByUserRequest(Guid UserId);
public sealed record FleetDriverByUserResponse(Guid? DriverId);
public sealed record FleetWorkItemsRequest(DateOnly Today, int Days);
public sealed record FleetWorkItem(string Id, string Category, string Urgency, MessageDto Message, MessageDto? Due,
    DateTimeOffset? DueAt, string ActionKind, string TargetType, Guid TargetId, string? TargetNumber);
public sealed record FleetWorkItemsResponse(IReadOnlyList<FleetWorkItem> Items);

public sealed record SearchRequest(string Query, int Limit);
public sealed record SearchHit(string Type, Guid Id, string Title, string Subtitle);
public sealed record SearchResponse(IReadOnlyList<SearchHit> Hits);

// ---------------- API DTOs ----------------
public sealed record VehicleDto(Guid Id, string Registration, string Kind, string? Make, int? CapacityPallets, decimal? CapacityKg,
    DateOnly? TechnicalInspectionUntil, DateOnly? RegistrationUntil, bool IsActive, uint Version, string? Category = null);
/// <summary><c>category</c>: N1 | N2 | N3 (optional).</summary>
public sealed record SaveVehicleRequest(string Registration, string? Kind, string? Make, int? CapacityPallets, decimal? CapacityKg,
    DateOnly? TechnicalInspectionUntil, DateOnly? RegistrationUntil, bool? IsActive, uint? Version, string? Category = null);
public sealed record TrailerDto(Guid Id, string Code, string? Registration, int? CapacityPallets, decimal? CapacityKg,
    DateOnly? TechnicalInspectionUntil, bool IsActive, uint Version);
public sealed record SaveTrailerRequest(string Code, string? Registration, int? CapacityPallets, decimal? CapacityKg,
    DateOnly? TechnicalInspectionUntil, bool? IsActive, uint? Version);
public sealed record DriverDto(Guid Id, string FullName, string ShortName, string? Phone, Guid? UserId, DateOnly? LicenseUntil, bool IsActive, uint Version);
public sealed record SaveDriverRequest(string FullName, string? ShortName, string? Phone, Guid? UserId, DateOnly? LicenseUntil, bool? IsActive, uint? Version);
public sealed record ReservationDto(Guid Id, ResourceType ResourceType, Guid ResourceId, ReservationKind Kind, Guid SourceId, string Label,
    DateTimeOffset StartsAt, DateTimeOffset EndsAt, ReservationStatus Status);
public sealed record ServiceEventDto(Guid Id, ResourceType ResourceType, Guid ResourceId, string ResourceLabel, string Kind,
    DateTimeOffset StartsAt, DateTimeOffset EndsAt, string? Note, bool Cancelled);
public sealed record CreateServiceRequest(ResourceType ResourceType, Guid ResourceId, string? Kind, DateTimeOffset StartsAt, DateTimeOffset EndsAt, string? Note);
public sealed record AbsenceDto(Guid Id, Guid DriverId, string DriverName, DateTimeOffset StartsAt, DateTimeOffset EndsAt, string Reason, bool Cancelled);
public sealed record CreateAbsenceRequest(Guid DriverId, DateTimeOffset StartsAt, DateTimeOffset EndsAt, string Reason);
public sealed record ScheduleItemDto(Guid ReservationId, ReservationKind Kind, string Label, DateTimeOffset StartsAt, DateTimeOffset EndsAt, Guid SourceId);
public sealed record ResourceScheduleDto(ResourceType ResourceType, Guid ResourceId, string Label, int? CapacityPallets, decimal? CapacityKg,
    bool Busy, IReadOnlyList<ScheduleItemDto> Items);
public enum ExpiringDocumentKind { TechnicalInspection, Registration, DrivingLicence }
public sealed record ExpiringDocumentDto(ResourceType ResourceType, Guid ResourceId, string Label, ExpiringDocumentKind Document, DateOnly ValidUntil, int DaysLeft);

public sealed class FleetService(IFleetDb db, IClock clock)
{
    private static readonly TimeZoneInfo Belgrade = TimeZoneInfo.FindSystemTimeZoneById("Europe/Belgrade");

    public static VehicleDto ToDto(Vehicle v) => new(v.Id, v.Registration, v.Kind, v.Make, v.CapacityPallets, v.CapacityKg,
        v.TechnicalInspectionUntil, v.RegistrationUntil, v.IsActive, v.Version, v.Category);
    public static TrailerDto ToDto(Trailer t) => new(t.Id, t.Code, t.Registration, t.CapacityPallets, t.CapacityKg, t.TechnicalInspectionUntil, t.IsActive, t.Version);
    public static DriverDto ToDto(Driver d) => new(d.Id, d.FullName, d.ShortName, d.Phone, d.UserId, d.LicenseUntil, d.IsActive, d.Version);

    public async Task<IReadOnlyList<VehicleDto>> VehiclesAsync(CancellationToken ct) =>
        (await db.Vehicles.AsNoTracking().OrderBy(v => v.Registration).ToListAsync(ct)).Select(ToDto).ToList();
    public async Task<IReadOnlyList<TrailerDto>> TrailersAsync(CancellationToken ct) =>
        (await db.Trailers.AsNoTracking().OrderBy(v => v.Code).ToListAsync(ct)).Select(ToDto).ToList();
    public async Task<IReadOnlyList<DriverDto>> DriversAsync(CancellationToken ct) =>
        (await db.Drivers.AsNoTracking().OrderBy(v => v.FullName).ToListAsync(ct)).Select(ToDto).ToList();

    public async Task<VehicleDto> GetVehicleAsync(Guid id, CancellationToken ct) =>
        ToDto(await db.Vehicles.AsNoTracking().SingleOrDefaultAsync(v => v.Id == id, ct) ?? throw new NotFoundException("vehicle", id));

    public async Task<VehicleDto> SaveVehicleAsync(Guid? id, SaveVehicleRequest r, CancellationToken ct, Guid? newId = null)
    {
        if (string.IsNullOrWhiteSpace(r.Registration)) throw new ValidationException("registration_required", "Registration is required.");
        var reg = r.Registration.Trim().ToUpperInvariant();
        if (await db.Vehicles.AnyAsync(v => v.Registration == reg && v.Id != id, ct))
            throw new ConflictException("registration_taken", $"Vehicle {reg} already exists.").P("registration", reg);
        var v = id is null ? new Vehicle { Id = newId ?? Ids.New() } : await db.Vehicles.FindAsync([id.Value], ct) ?? throw new NotFoundException("vehicle", id);
        if (id is null) db.Vehicles.Add(v);
        else if (r.Version is { } ver) db.SetOriginalVersion(v, ver);
        v.Registration = reg; v.Kind = r.Kind ?? "truck"; v.Make = r.Make; v.CapacityPallets = r.CapacityPallets; v.CapacityKg = r.CapacityKg;
        v.TechnicalInspectionUntil = r.TechnicalInspectionUntil; v.RegistrationUntil = r.RegistrationUntil; v.IsActive = r.IsActive ?? true;
        if (r.Category is not null and not ("N1" or "N2" or "N3"))
            throw new ValidationException("invalid_vehicle_category", "Vehicle category is N1, N2 or N3.").P("category", r.Category);
        v.Category = r.Category;
        await db.SaveChangesAsync(ct);
        return ToDto(v);
    }

    public async Task<TrailerDto> SaveTrailerAsync(Guid? id, SaveTrailerRequest r, CancellationToken ct, Guid? newId = null)
    {
        if (string.IsNullOrWhiteSpace(r.Code)) throw new ValidationException("code_required", "Trailer code is required.");
        var t = id is null ? new Trailer { Id = newId ?? Ids.New() } : await db.Trailers.FindAsync([id.Value], ct) ?? throw new NotFoundException("trailer", id);
        if (id is null) db.Trailers.Add(t);
        else if (r.Version is { } ver) db.SetOriginalVersion(t, ver);
        t.Code = r.Code.Trim(); t.Registration = r.Registration; t.CapacityPallets = r.CapacityPallets; t.CapacityKg = r.CapacityKg;
        t.TechnicalInspectionUntil = r.TechnicalInspectionUntil; t.IsActive = r.IsActive ?? true;
        await db.SaveChangesAsync(ct);
        return ToDto(t);
    }

    public async Task<DriverDto> SaveDriverAsync(Guid? id, SaveDriverRequest r, CancellationToken ct, Guid? newId = null)
    {
        if (string.IsNullOrWhiteSpace(r.FullName)) throw new ValidationException("name_required", "Driver name is required.");
        if (r.UserId is { } uid && await db.Drivers.AnyAsync(d => d.UserId == uid && d.Id != id, ct))
            throw new ConflictException("user_linked", "That user account is already linked to another driver.");
        var d = id is null ? new Driver { Id = newId ?? Ids.New() } : await db.Drivers.FindAsync([id.Value], ct) ?? throw new NotFoundException("driver", id);
        if (id is null) db.Drivers.Add(d);
        else if (r.Version is { } ver) db.SetOriginalVersion(d, ver);
        d.FullName = r.FullName.Trim();
        d.ShortName = string.IsNullOrWhiteSpace(r.ShortName) ? ShortOf(d.FullName) : r.ShortName!;
        d.Phone = r.Phone; d.UserId = r.UserId; d.LicenseUntil = r.LicenseUntil; d.IsActive = r.IsActive ?? true;
        await db.SaveChangesAsync(ct);
        return ToDto(d);
    }

    private static string ShortOf(string full)
    {
        var parts = full.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length < 2 ? full : $"{parts[0][0]}. {string.Join(' ', parts.Skip(1))}";
    }

    public async Task<FleetResourcesResponse> ResourcesAsync(FleetResourcesRequest r, CancellationToken ct)
    {
        var v = r.VehicleId is { } vid ? await db.Vehicles.AsNoTracking().SingleOrDefaultAsync(x => x.Id == vid, ct) : null;
        var t = r.TrailerId is { } tid ? await db.Trailers.AsNoTracking().SingleOrDefaultAsync(x => x.Id == tid, ct) : null;
        var d = r.DriverId is { } did ? await db.Drivers.AsNoTracking().SingleOrDefaultAsync(x => x.Id == did, ct) : null;
        return new FleetResourcesResponse(v?.Registration, v?.CapacityPallets, v?.CapacityKg, t?.Code, t?.CapacityPallets, t?.CapacityKg,
            d?.ShortName, v is not null, t is not null, d is not null);
    }

    public async Task<FleetDriverByUserResponse> DriverByUserAsync(Guid userId, CancellationToken ct) =>
        new(await db.Drivers.Where(d => d.UserId == userId && d.IsActive).Select(d => (Guid?)d.Id).FirstOrDefaultAsync(ct));

    public async Task<IReadOnlyList<ReservationDto>> ReservationsAsync(DateTimeOffset? from, DateTimeOffset? to, Guid? resourceId, CancellationToken ct)
    {
        var q = db.Reservations.AsNoTracking().Where(r => r.Status == ReservationStatus.Confirmed);
        if (from is not null) q = q.Where(r => r.EndsAt > from);
        if (to is not null) q = q.Where(r => r.StartsAt < to);
        if (resourceId is not null) q = q.Where(r => r.ResourceId == resourceId);
        return await q.OrderBy(r => r.StartsAt).Take(1000)
            .Select(r => new ReservationDto(r.Id, r.ResourceType, r.ResourceId, r.Kind, r.SourceId, r.Label, r.StartsAt, r.EndsAt, r.Status)).ToListAsync(ct);
    }

    /// <summary>Resource calendar for one local day (06–20h view in the planner).</summary>
    public async Task<IReadOnlyList<ResourceScheduleDto>> ScheduleAsync(DateOnly date, CancellationToken ct)
    {
        var start = new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue), Belgrade.GetUtcOffset(date.ToDateTime(TimeOnly.MinValue))).ToUniversalTime();
        var end = start.AddDays(1);
        var res = await db.Reservations.AsNoTracking()
            .Where(r => r.Status == ReservationStatus.Confirmed && r.StartsAt < end && r.EndsAt > start).ToListAsync(ct);
        ScheduleItemDto Item(Reservation r) => new(r.Id, r.Kind, r.Label, r.StartsAt, r.EndsAt, r.SourceId);
        var list = new List<ResourceScheduleDto>();
        foreach (var v in await db.Vehicles.AsNoTracking().Where(v => v.IsActive).OrderBy(v => v.Registration).ToListAsync(ct))
        {
            var items = res.Where(r => r.ResourceId == v.Id).Select(Item).ToList();
            list.Add(new(ResourceType.Vehicle, v.Id, v.Registration, v.CapacityPallets, v.CapacityKg, items.Count > 0, items));
        }
        foreach (var t in await db.Trailers.AsNoTracking().Where(v => v.IsActive).OrderBy(v => v.Code).ToListAsync(ct))
        {
            var items = res.Where(r => r.ResourceId == t.Id).Select(Item).ToList();
            list.Add(new(ResourceType.Trailer, t.Id, t.Code, t.CapacityPallets, t.CapacityKg, items.Count > 0, items));
        }
        foreach (var d in await db.Drivers.AsNoTracking().Where(v => v.IsActive).OrderBy(v => v.FullName).ToListAsync(ct))
        {
            var items = res.Where(r => r.ResourceId == d.Id).Select(Item).ToList();
            list.Add(new(ResourceType.Driver, d.Id, d.ShortName, null, null, items.Count > 0, items));
        }
        return list;
    }

    public async Task<IReadOnlyList<ExpiringDocumentDto>> ExpiringAsync(int days, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.UtcNow, Belgrade).DateTime);
        var limit = today.AddDays(days);
        var list = new List<ExpiringDocumentDto>();
        foreach (var v in await db.Vehicles.AsNoTracking().Where(v => v.IsActive).ToListAsync(ct))
        {
            if (v.TechnicalInspectionUntil is { } ti && ti <= limit)
                list.Add(new(ResourceType.Vehicle, v.Id, v.Registration, ExpiringDocumentKind.TechnicalInspection, ti, ti.DayNumber - today.DayNumber));
            if (v.RegistrationUntil is { } ru && ru <= limit)
                list.Add(new(ResourceType.Vehicle, v.Id, v.Registration, ExpiringDocumentKind.Registration, ru, ru.DayNumber - today.DayNumber));
        }
        foreach (var t in await db.Trailers.AsNoTracking().Where(v => v.IsActive && v.TechnicalInspectionUntil != null && v.TechnicalInspectionUntil <= limit).ToListAsync(ct))
            list.Add(new(ResourceType.Trailer, t.Id, t.Code, ExpiringDocumentKind.TechnicalInspection, t.TechnicalInspectionUntil!.Value, t.TechnicalInspectionUntil!.Value.DayNumber - today.DayNumber));
        foreach (var d in await db.Drivers.AsNoTracking().Where(v => v.IsActive && v.LicenseUntil != null && v.LicenseUntil <= limit).ToListAsync(ct))
            list.Add(new(ResourceType.Driver, d.Id, d.ShortName, ExpiringDocumentKind.DrivingLicence, d.LicenseUntil!.Value, d.LicenseUntil!.Value.DayNumber - today.DayNumber));
        return list.OrderBy(x => x.ValidUntil).ToList();
    }

    public async Task<FleetWorkItemsResponse> WorkItemsAsync(int days, CancellationToken ct)
    {
        var items = (await ExpiringAsync(days, ct)).Select(e => new FleetWorkItem(
            $"doc-{e.ResourceId}-{e.Document}", "fleet", e.DaysLeft < 0 ? "urgent" : e.DaysLeft <= 3 ? "today" : "watch",
            MessageDto.Of(e.DaysLeft < 0 ? "resource_document_expired" : "resource_document_expiring",
                ("resourceType", e.ResourceType), ("resource", e.Label), ("document", e.Document), ("validUntil", e.ValidUntil), ("daysLeft", e.DaysLeft)),
            MessageDto.Of("due_valid_until", ("date", e.ValidUntil), ("daysLeft", e.DaysLeft)),
            new DateTimeOffset(e.ValidUntil.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero),
            e.ResourceType == ResourceType.Driver ? "open_driver" : "schedule_service",
            e.ResourceType.ToString().ToLowerInvariant(), e.ResourceId, e.Label)).ToList();
        return new FleetWorkItemsResponse(items);
    }
}

public sealed class ReservationService(IFleetDb db, IClock clock)
{
    private static ResourceType Parse(string type) => Enum.Parse<ResourceType>(type, ignoreCase: true);

    public async Task<FleetAvailabilityResponse> CheckAsync(FleetAvailabilityRequest req, CancellationToken ct)
    {
        var ids = req.Resources.Select(r => r.ResourceId).ToList();
        var existing = await db.Reservations.AsNoTracking()
            .Where(r => ids.Contains(r.ResourceId) && r.Status == ReservationStatus.Confirmed && r.StartsAt < req.To && r.EndsAt > req.From)
            .ToListAsync(ct);
        var conflicts = new List<FleetConflictDto>();
        foreach (var res in req.Resources)
        foreach (var c in ReservationPolicy.Conflicts(existing, res.ResourceId, req.From, req.To, req.TripId))
            conflicts.Add(new FleetConflictDto(res.ResourceType, res.ResourceId, res.Label, c.Kind.ToString().ToLowerInvariant(),
                c.Kind == ReservationKind.Trip ? c.Label : null, c.StartsAt, c.EndsAt));
        return new FleetAvailabilityResponse(conflicts);
    }

    /// <summary>Replaces the trip's confirmed reservations. Runs inside the caller's (Transport) transaction.</summary>
    public async Task ReserveAsync(FleetReserveRequest req, CancellationToken ct)
    {
        var ids = req.Resources.Select(r => r.ResourceId).ToList();
        var label = req.Resources.FirstOrDefault()?.Label ?? "Resurs";
        await db.RunGuardedAsync(async () =>
        {
            var old = await db.Reservations.Where(r => r.SourceId == req.TripId && r.Status == ReservationStatus.Confirmed).ToListAsync(ct);
            foreach (var r in old) r.Status = ReservationStatus.Released;
            await db.SaveChangesAsync(ct);

            var existing = await db.Reservations.AsNoTracking()
                .Where(r => ids.Contains(r.ResourceId) && r.Status == ReservationStatus.Confirmed && r.StartsAt < req.To && r.EndsAt > req.From)
                .ToListAsync(ct);
            foreach (var res in req.Resources)
            {
                label = res.Label;
                var candidate = Reservation.Create(Parse(res.ResourceType), res.ResourceId, ReservationKind.Trip, req.TripId, req.TripNumber,
                    req.From, req.To, clock.UtcNow);
                ReservationPolicy.EnsureNoOverlap(existing, candidate, res.Label);
                db.Reservations.Add(candidate);
            }
            await db.SaveChangesAsync(ct);
        }, () => ReservationPolicy.Overlap(Parse(req.Resources.First(r => r.Label == label).ResourceType), label, null), ct);
    }

    public async Task ReleaseAsync(Guid tripId, CancellationToken ct)
    {
        foreach (var r in await db.Reservations.Where(r => r.SourceId == tripId && r.Status == ReservationStatus.Confirmed).ToListAsync(ct))
            r.Status = ReservationStatus.Released;
        await db.SaveChangesAsync(ct);
    }

    private async Task<string> LabelAsync(ResourceType type, Guid id, CancellationToken ct) => type switch
    {
        ResourceType.Vehicle => (await db.Vehicles.FindAsync([id], ct))?.Registration ?? throw new NotFoundException("vehicle", id),
        ResourceType.Trailer => (await db.Trailers.FindAsync([id], ct))?.Code ?? throw new NotFoundException("trailer", id),
        _ => (await db.Drivers.FindAsync([id], ct))?.ShortName ?? throw new NotFoundException("driver", id),
    };

    public async Task<IReadOnlyList<ServiceEventDto>> ServicesAsync(DateTimeOffset? from, CancellationToken ct)
    {
        var list = await db.Services.AsNoTracking().Where(s => from == null || s.EndsAt > from).OrderBy(s => s.StartsAt).ToListAsync(ct);
        var result = new List<ServiceEventDto>();
        foreach (var s in list)
            result.Add(new(s.Id, s.ResourceType, s.ResourceId, await LabelAsync(s.ResourceType, s.ResourceId, ct), s.Kind, s.StartsAt, s.EndsAt, s.Note, s.Cancelled));
        return result;
    }

    public async Task<ServiceEventDto> ScheduleServiceAsync(CreateServiceRequest req, CancellationToken ct, Guid? id = null)
    {
        if (req.ResourceType == ResourceType.Driver) throw new ValidationException("invalid_resource", "A service is scheduled for a vehicle or a trailer.");
        var label = await LabelAsync(req.ResourceType, req.ResourceId, ct);
        var s = new ServiceEvent
        {
            Id = id ?? Ids.New(), ResourceType = req.ResourceType, ResourceId = req.ResourceId, Kind = req.Kind ?? "service",
            StartsAt = req.StartsAt.ToUniversalTime(), EndsAt = req.EndsAt.ToUniversalTime(), Note = req.Note,
        };
        var reservation = Reservation.Create(req.ResourceType, req.ResourceId, ReservationKind.Service, s.Id, s.Kind, s.StartsAt, s.EndsAt, clock.UtcNow);
        await db.RunGuardedAsync(async () =>
        {
            var existing = await db.Reservations.AsNoTracking()
                .Where(r => r.ResourceId == req.ResourceId && r.Status == ReservationStatus.Confirmed && r.StartsAt < s.EndsAt && r.EndsAt > s.StartsAt)
                .ToListAsync(ct);
            ReservationPolicy.EnsureNoOverlap(existing, reservation, label);
            db.Services.Add(s);
            db.Reservations.Add(reservation);
            db.Publish(new FleetScheduleChanged(MessageDto.Format(req.ResourceType), req.ResourceId));
            await db.SaveChangesAsync(ct);
        }, () => ReservationPolicy.Overlap(req.ResourceType, label, null), ct);
        return new(s.Id, s.ResourceType, s.ResourceId, label, s.Kind, s.StartsAt, s.EndsAt, s.Note, false);
    }

    public async Task CancelServiceAsync(Guid id, CancellationToken ct)
    {
        var s = await db.Services.FindAsync([id], ct) ?? throw new NotFoundException("service", id);
        s.Cancelled = true;
        db.Publish(new FleetScheduleChanged(MessageDto.Format(s.ResourceType), s.ResourceId));
        await ReleaseAsync(id, ct);
    }

    public async Task<IReadOnlyList<AbsenceDto>> AbsencesAsync(DateTimeOffset? from, CancellationToken ct) =>
        await db.Absences.AsNoTracking().Where(a => from == null || a.EndsAt > from)
            .Join(db.Drivers, a => a.DriverId, d => d.Id, (a, d) => new AbsenceDto(a.Id, a.DriverId, d.ShortName, a.StartsAt, a.EndsAt, a.Reason, a.Cancelled))
            .OrderBy(a => a.StartsAt).ToListAsync(ct);

    public async Task<AbsenceDto> AddAbsenceAsync(CreateAbsenceRequest req, CancellationToken ct, Guid? id = null)
    {
        var label = await LabelAsync(ResourceType.Driver, req.DriverId, ct);
        var a = new Absence { Id = id ?? Ids.New(), DriverId = req.DriverId, StartsAt = req.StartsAt.ToUniversalTime(), EndsAt = req.EndsAt.ToUniversalTime(), Reason = req.Reason };
        var reservation = Reservation.Create(ResourceType.Driver, req.DriverId, ReservationKind.Absence, a.Id, a.Reason, a.StartsAt, a.EndsAt, clock.UtcNow);
        await db.RunGuardedAsync(async () =>
        {
            var existing = await db.Reservations.AsNoTracking()
                .Where(r => r.ResourceId == req.DriverId && r.Status == ReservationStatus.Confirmed && r.StartsAt < a.EndsAt && r.EndsAt > a.StartsAt)
                .ToListAsync(ct);
            ReservationPolicy.EnsureNoOverlap(existing, reservation, label);
            db.Absences.Add(a);
            db.Reservations.Add(reservation);
            db.Publish(new FleetScheduleChanged("driver", req.DriverId));
            await db.SaveChangesAsync(ct);
        }, () => ReservationPolicy.Overlap(ResourceType.Driver, label, null), ct);
        return new(a.Id, a.DriverId, label, a.StartsAt, a.EndsAt, a.Reason, false);
    }

    public async Task CancelAbsenceAsync(Guid id, CancellationToken ct)
    {
        var a = await db.Absences.FindAsync([id], ct) ?? throw new NotFoundException("absence", id);
        a.Cancelled = true;
        db.Publish(new FleetScheduleChanged("driver", a.DriverId));
        await ReleaseAsync(id, ct);
    }
}

// ---- Served to Finance (payroll, VAT and excise refunds) ----
public sealed record FleetRosterRequest(bool IncludeInactive);
public sealed record FleetRosterVehicle(Guid Id, string Registration, string Kind, string? Make, string? Category, bool IsActive);
public sealed record FleetRosterDriver(Guid Id, string FullName, string ShortName, bool IsActive);
public sealed record FleetRosterResponse(IReadOnlyList<FleetRosterVehicle> Vehicles, IReadOnlyList<FleetRosterDriver> Drivers);
