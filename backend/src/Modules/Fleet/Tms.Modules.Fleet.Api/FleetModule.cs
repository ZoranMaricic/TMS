using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Tms.Modules.Fleet.Application;
using Tms.Modules.Fleet.Infrastructure;
using Tms.Shared.Abstractions.Auth;
using Tms.Shared.Abstractions.Data;
using Tms.Shared.Abstractions.Modules;
using Tms.Shared.Infrastructure.Web;

namespace Tms.Modules.Fleet.Api;

public sealed class FleetModule : IModule
{
    public string Name => "fleet";

    public void Register(IServiceCollection services, IConfiguration configuration) => services.AddFleetInfrastructure();

    public void MapEndpoints(IEndpointRouteBuilder e)
    {
        var g = e.MapApiGroup("/api/fleet", "Fleet", Policies.Office);
        g.MapGet("/vehicles", async (FleetService s, CancellationToken ct) => TypedResults.Ok(await s.VehiclesAsync(ct))).WithName("listVehicles");
        g.MapGet("/vehicles/{id:guid}", async (Guid id, FleetService s, CancellationToken ct) => TypedResults.Ok(await s.GetVehicleAsync(id, ct))).WithName("getVehicle");
        g.MapPost("/vehicles", async (SaveVehicleRequest r, FleetService s, CancellationToken ct) => TypedResults.Ok(await s.SaveVehicleAsync(null, r, ct)))
            .WithName("createVehicle").RequireAuthorization(Policies.FleetWrite);
        g.MapPut("/vehicles/{id:guid}", async (Guid id, SaveVehicleRequest r, FleetService s, CancellationToken ct) => TypedResults.Ok(await s.SaveVehicleAsync(id, r, ct)))
            .WithName("updateVehicle").RequireAuthorization(Policies.FleetWrite);

        g.MapGet("/trailers", async (FleetService s, CancellationToken ct) => TypedResults.Ok(await s.TrailersAsync(ct))).WithName("listTrailers");
        g.MapPost("/trailers", async (SaveTrailerRequest r, FleetService s, CancellationToken ct) => TypedResults.Ok(await s.SaveTrailerAsync(null, r, ct)))
            .WithName("createTrailer").RequireAuthorization(Policies.FleetWrite);
        g.MapPut("/trailers/{id:guid}", async (Guid id, SaveTrailerRequest r, FleetService s, CancellationToken ct) => TypedResults.Ok(await s.SaveTrailerAsync(id, r, ct)))
            .WithName("updateTrailer").RequireAuthorization(Policies.FleetWrite);

        g.MapGet("/drivers", async (FleetService s, CancellationToken ct) => TypedResults.Ok(await s.DriversAsync(ct))).WithName("listDrivers");
        g.MapPost("/drivers", async (SaveDriverRequest r, FleetService s, CancellationToken ct) => TypedResults.Ok(await s.SaveDriverAsync(null, r, ct)))
            .WithName("createDriver").RequireAuthorization(Policies.FleetWrite);
        g.MapPut("/drivers/{id:guid}", async (Guid id, SaveDriverRequest r, FleetService s, CancellationToken ct) => TypedResults.Ok(await s.SaveDriverAsync(id, r, ct)))
            .WithName("updateDriver").RequireAuthorization(Policies.FleetWrite);

        g.MapGet("/schedule", async (DateOnly date, FleetService s, CancellationToken ct) => TypedResults.Ok(await s.ScheduleAsync(date, ct)))
            .WithName("getResourceSchedule").WithSummary("Resource calendar for a day (confirmed trips, services, absences)");
        g.MapGet("/reservations", async (DateTimeOffset? from, DateTimeOffset? to, Guid? resourceId, FleetService s, CancellationToken ct) =>
            TypedResults.Ok(await s.ReservationsAsync(from, to, resourceId, ct))).WithName("listReservations");
        g.MapGet("/expiring-documents", async (int? days, FleetService s, CancellationToken ct) => TypedResults.Ok(await s.ExpiringAsync(days ?? 30, ct)))
            .WithName("listExpiringDocuments").WithSummary("Inspections, registrations and licences expiring soon");

        g.MapGet("/services", async (DateTimeOffset? from, ReservationService s, CancellationToken ct) => TypedResults.Ok(await s.ServicesAsync(from, ct)))
            .WithName("listServices");
        g.MapPost("/services", async (CreateServiceRequest r, ReservationService s, IUnitOfWork uow, CancellationToken ct) =>
                TypedResults.Ok(await uow.ExecuteAsync(() => s.ScheduleServiceAsync(r, ct), ct)))
            .WithName("scheduleService").WithSummary("Schedule a service (blocks the vehicle; 409 if it is reserved)").RequireAuthorization(Policies.FleetWrite);
        g.MapDelete("/services/{id:guid}", async (Guid id, ReservationService s, IUnitOfWork uow, CancellationToken ct) =>
            {
                await uow.ExecuteAsync(() => s.CancelServiceAsync(id, ct), ct);
                return TypedResults.NoContent();
            }).WithName("cancelService").RequireAuthorization(Policies.FleetWrite);

        g.MapGet("/absences", async (DateTimeOffset? from, ReservationService s, CancellationToken ct) => TypedResults.Ok(await s.AbsencesAsync(from, ct)))
            .WithName("listAbsences");
        g.MapPost("/absences", async (CreateAbsenceRequest r, ReservationService s, IUnitOfWork uow, CancellationToken ct) =>
                TypedResults.Ok(await uow.ExecuteAsync(() => s.AddAbsenceAsync(r, ct), ct)))
            .WithName("addAbsence").RequireAuthorization(Policies.FleetWrite);
        g.MapDelete("/absences/{id:guid}", async (Guid id, ReservationService s, IUnitOfWork uow, CancellationToken ct) =>
            {
                await uow.ExecuteAsync(() => s.CancelAbsenceAsync(id, ct), ct);
                return TypedResults.NoContent();
            }).WithName("cancelAbsence").RequireAuthorization(Policies.FleetWrite);
    }
}
