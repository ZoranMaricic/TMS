using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Tms.Modules.Fleet.Application;
using Tms.Modules.Fleet.Core;
using Tms.Shared.Abstractions.Data;
using Tms.Shared.Abstractions.Exceptions;
using Tms.Shared.Abstractions.Modules;
using Tms.Shared.Infrastructure.Data;
using Tms.Shared.Infrastructure.Tenancy;
using static Tms.Shared.Infrastructure.Seed.Demo;

namespace Tms.Modules.Fleet.Infrastructure;

public sealed class FleetDbContext(DbContextOptions<FleetDbContext> options, TenantDbSession? session = null)
    : ModuleDbContext(options, session), IFleetDb
{
    public const string SchemaName = "fleet";
    public override string Schema => SchemaName;

    public DbSet<Vehicle> Vehicles => Set<Vehicle>();
    public DbSet<Trailer> Trailers => Set<Trailer>();
    public DbSet<Driver> Drivers => Set<Driver>();
    public DbSet<Reservation> Reservations => Set<Reservation>();
    public DbSet<ServiceEvent> Services => Set<ServiceEvent>();
    public DbSet<Absence> Absences => Set<Absence>();

    protected override void ConfigureConventions(ModelConfigurationBuilder b)
    {
        base.ConfigureConventions(b);
        b.Properties<ResourceType>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<ReservationKind>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<ReservationStatus>().HaveConversion<string>().HaveMaxLength(20);
    }

    protected override void ConfigureModel(ModelBuilder b)
    {
        b.Entity<Vehicle>(e =>
        {
            e.ToTable("vehicles");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.Registration).IsUnique();
            e.Property(x => x.CapacityKg).HasPrecision(18, 3);
            e.Property(x => x.Version).IsRowVersion();
        });
        b.Entity<Trailer>(e =>
        {
            e.ToTable("trailers");
            e.HasKey(x => x.Id);
            e.Property(x => x.CapacityKg).HasPrecision(18, 3);
            e.Property(x => x.Version).IsRowVersion();
        });
        b.Entity<Driver>(e =>
        {
            e.ToTable("drivers");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.UserId).IsUnique().HasFilter("user_id IS NOT NULL");
            e.Property(x => x.Version).IsRowVersion();
        });
        b.Entity<Reservation>(e =>
        {
            // The generated column `period tstzrange` and EXCLUDE constraint are added in the migration (raw SQL).
            e.ToTable("reservations", t => t.HasCheckConstraint("ck_reservations_period", "ends_at > starts_at"));
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.SourceId);
            e.HasIndex(x => new { x.ResourceId, x.StartsAt });
        });
        b.Entity<ServiceEvent>(e => { e.ToTable("services"); e.HasKey(x => x.Id); });
        b.Entity<Absence>(e => { e.ToTable("absences"); e.HasKey(x => x.Id); });
    }

    public void SetOriginalVersion<T>(T entity, uint version) where T : class => Entry(entity).Property("Version").OriginalValue = version;

    public async Task RunGuardedAsync(Func<Task> action, Func<ConflictException> onExclusionViolation, CancellationToken ct)
    {
        EnlistInSharedTransaction();
        var tx = Database.CurrentTransaction
                 ?? throw new InvalidOperationException("Fleet reservations must run inside the shared tenant transaction (IUnitOfWork).");
        var savepoint = "fleet_" + Guid.NewGuid().ToString("N")[..8];
        await tx.CreateSavepointAsync(savepoint, ct);
        try
        {
            await action();
            await tx.ReleaseSavepointAsync(savepoint, ct);
        }
        catch (Exception e) when (e is ConflictException || IsExclusionViolation(e))
        {
            await tx.RollbackToSavepointAsync(savepoint, ct);
            ChangeTracker.Clear();
            if (e is ConflictException) throw;
            throw onExclusionViolation();
        }
    }

    private static bool IsExclusionViolation(Exception e) =>
        (e as PostgresException ?? e.InnerException as PostgresException)?.SqlState == PostgresErrorCodes.ExclusionViolation;
}

public sealed class FleetDesignTimeFactory() : ModuleDesignTimeFactory<FleetDbContext>(FleetDbContext.SchemaName, o => new FleetDbContext(o));

public sealed class FleetSeeder : ITenantSeeder
{
    public int Order => 30;

    public async Task SeedAsync(IServiceProvider services, CancellationToken ct)
    {
        var db = services.GetRequiredService<FleetDbContext>();
        if (await db.Vehicles.AnyAsync(ct)) return;
        var fleet = services.GetRequiredService<FleetService>();
        var reservations = services.GetRequiredService<ReservationService>();
        await services.GetRequiredService<IUnitOfWork>().ExecuteAsync(async () =>
        {
            await fleet.SaveVehicleAsync(null, new SaveVehicleRequest("BG-123-AA", "truck", "MAN TGX", 13, 12000m,
                D(2026, 12, 10), D(2027, 3, 15), true, null, "N3"), ct, VehicleBg123);
            await fleet.SaveVehicleAsync(null, new SaveVehicleRequest("NS-456-BB", "truck", "Volvo FH", 18, 15000m,
                D(2027, 5, 1), D(2027, 5, 1), true, null, "N3"), ct, VehicleNs456);
            await fleet.SaveTrailerAsync(null, new SaveTrailerRequest("P-07", "BG-1234-PP", 13, 24000m, D(2027, 2, 1), true, null), ct, TrailerP07);
            await fleet.SaveDriverAsync(null, new SaveDriverRequest("Miloš Petrović", "M. Petrović", "+381 64 111 2233", UserMilos,
                new DateOnly(2029, 6, 1), true, null), ct, DriverPetrovic);
            await fleet.SaveDriverAsync(null, new SaveDriverRequest("Dragan Nikolić", "D. Nikolić", "+381 64 444 5566", UserDragan,
                new DateOnly(2028, 1, 1), true, null), ct, DriverNikolic);
            // Payroll / excise demo fleet.
            foreach (var v in PayrollVehicles)
                await fleet.SaveVehicleAsync(null, new SaveVehicleRequest(v.Registration, v.Kind, v.Make, v.Pallets, v.Kg, D(2027, 4, 1), D(2027, 4, 1), true, null,
                    v.Category), ct, v.Id);
            foreach (var d in PayrollDrivers)
                await fleet.SaveDriverAsync(null, new SaveDriverRequest(d.FullName, d.ShortName, d.Phone, null, new DateOnly(2029, 1, 1), true, null), ct, d.Id);

            await reservations.ScheduleServiceAsync(new CreateServiceRequest(ResourceType.Vehicle, VehicleBg123, "Redovan servis",
                At(12, 2, 8), At(12, 2, 12), "Zamena ulja i kočionih pločica"), ct);
            await reservations.AddAbsenceAsync(new CreateAbsenceRequest(DriverNikolic, At(12, 2, 0), At(12, 3, 0), "Slobodan dan"), ct);
            // Confirmed plan of T-0409 (16:00–21:00 on 2 Dec): vehicle + driver.
            await reservations.ReserveAsync(new FleetReserveRequest(Trip0409, "T-0409",
            [
                new FleetResourceRef("vehicle", VehicleNs456, "NS-456-BB"),
                new FleetResourceRef("driver", DriverPetrovic, "M. Petrović"),
            ], At(12, 2, 16), At(12, 2, 21)), ct);
        }, ct);
    }
}

public static class FleetInfrastructure
{
    public static IServiceCollection AddFleetInfrastructure(this IServiceCollection services)
    {
        services.AddModuleDbContext<FleetDbContext>(FleetDbContext.SchemaName);
        services.AddScoped<IFleetDb>(sp => sp.GetRequiredService<FleetDbContext>());
        services.AddScoped<FleetService>();
        services.AddScoped<ReservationService>();
        services.AddScoped<ITenantSeeder, FleetSeeder>();

        services.AddModuleRequest<FleetRosterRequest, FleetRosterResponse>("fleet/roster", async (sp, r, ct) =>
        {
            var db = sp.GetRequiredService<FleetDbContext>();
            var vehicles = await db.Vehicles.AsNoTracking().Where(v => r.IncludeInactive || v.IsActive).OrderBy(v => v.Registration)
                .Select(v => new FleetRosterVehicle(v.Id, v.Registration, v.Kind, v.Make, v.Category, v.IsActive)).ToListAsync(ct);
            var drivers = await db.Drivers.AsNoTracking().Where(d => r.IncludeInactive || d.IsActive).OrderBy(d => d.FullName)
                .Select(d => new FleetRosterDriver(d.Id, d.FullName, d.ShortName, d.IsActive)).ToListAsync(ct);
            return new FleetRosterResponse(vehicles, drivers);
        });
        services.AddModuleRequest<FleetResourcesRequest, FleetResourcesResponse>("fleet/resources/get",
            (sp, r, ct) => sp.GetRequiredService<FleetService>().ResourcesAsync(r, ct));
        services.AddModuleRequest<FleetDriverByUserRequest, FleetDriverByUserResponse>("fleet/drivers/by-user",
            (sp, r, ct) => sp.GetRequiredService<FleetService>().DriverByUserAsync(r.UserId, ct));
        services.AddModuleRequest<FleetAvailabilityRequest, FleetAvailabilityResponse>("fleet/availability/check",
            (sp, r, ct) => sp.GetRequiredService<ReservationService>().CheckAsync(r, ct));
        services.AddModuleRequest<FleetReserveRequest, bool>("fleet/reservations/reserve",
            async (sp, r, ct) => { await sp.GetRequiredService<ReservationService>().ReserveAsync(r, ct); return true; });
        services.AddModuleRequest<FleetReleaseRequest, bool>("fleet/reservations/release",
            async (sp, r, ct) => { await sp.GetRequiredService<ReservationService>().ReleaseAsync(r.TripId, ct); return true; });
        services.AddModuleRequest<SearchRequest, SearchResponse>("fleet/search", async (sp, r, ct) =>
        {
            var db = sp.GetRequiredService<FleetDbContext>();
            var like = $"%{r.Query}%";
            var vehicles = await db.Vehicles.AsNoTracking().Where(v => EF.Functions.ILike(v.Registration, like)).Take(r.Limit)
                .Select(v => new SearchHit("vehicle", v.Id, v.Registration, v.Make ?? "")).ToListAsync(ct);
            var drivers = await db.Drivers.AsNoTracking().Where(d => EF.Functions.ILike(d.FullName, like)).Take(r.Limit)
                .Select(d => new SearchHit("driver", d.Id, d.FullName, d.Phone ?? "")).ToListAsync(ct);
            return new SearchResponse([.. vehicles, .. drivers]);
        });
        services.AddModuleRequest<FleetWorkItemsRequest, FleetWorkItemsResponse>("fleet/reporting/work-items",
            (sp, r, ct) => sp.GetRequiredService<FleetService>().WorkItemsAsync(r.Days, ct));
        return services;
    }
}
