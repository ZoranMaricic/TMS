using Microsoft.EntityFrameworkCore;
using Tms.Modules.Transport.Application;
using Tms.Modules.Transport.Core.Domain;
using Tms.Shared.Infrastructure.Data;

namespace Tms.Modules.Transport.Infrastructure;

public sealed class TransportDbContext(DbContextOptions<TransportDbContext> options, TenantDbSession? session = null)
    : ModuleDbContext(options, session), ITransportDb
{
    public const string SchemaName = "transport";
    public override string Schema => SchemaName;

    public DbSet<Order> Orders => Set<Order>();
    public DbSet<CargoLot> Lots => Set<CargoLot>();
    public DbSet<Trip> Trips => Set<Trip>();
    public DbSet<TripLoad> TripLoads => Set<TripLoad>();
    public DbSet<TripPlanVersion> PlanVersions => Set<TripPlanVersion>();
    public DbSet<ActivityEntry> Activity => Set<ActivityEntry>();

    protected override void ConfigureConventions(ModelConfigurationBuilder b)
    {
        base.ConfigureConventions(b);
        b.Properties<OrderStatus>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<LegStatus>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<TripPlanState>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<TripExecutionState>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<CarrierType>().HaveConversion<string>().HaveMaxLength(20);
    }

    protected override void ConfigureModel(ModelBuilder b)
    {
        NumberSeriesRow.Configure(b);

        b.Entity<Order>(e =>
        {
            e.ToTable("orders");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.Number).IsUnique();
            e.HasIndex(x => x.QuoteId);
            e.Property(x => x.Number).HasMaxLength(30);
            e.Property(x => x.Currency).HasMaxLength(3);
            e.Property(x => x.Notes).HasMaxLength(4000);
            e.OwnsOne(x => x.Pickup, o => ConfigureOwnedLocation(o));
            e.OwnsOne(x => x.Delivery, o => ConfigureOwnedLocation(o));
            e.HasMany(x => x.SalesLines).WithOne().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Lots).WithOne().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Version).IsRowVersion();
            e.Ignore(x => x.SalesTotal);
            e.Ignore(x => x.Legs);
        });
        b.Entity<OrderSalesLine>(e =>
        {
            e.ToTable("order_sales_lines");
            e.HasKey(x => x.Id);
            e.Property(x => x.Quantity).HasPrecision(18, 3);
            e.Property(x => x.Currency).HasMaxLength(3);
        });
        b.Entity<CargoLot>(e =>
        {
            e.ToTable("cargo_lots");
            e.HasKey(x => x.Id);
            e.Property(x => x.MassKg).HasPrecision(18, 3);
            e.Property(x => x.Ldm).HasPrecision(18, 3);
            e.HasMany(x => x.Legs).WithOne().HasForeignKey(x => x.LotId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<Leg>(e =>
        {
            e.ToTable("legs");
            e.HasKey(x => x.Id);
            e.ComplexProperty(x => x.From);
            e.ComplexProperty(x => x.To);
            e.HasIndex(x => new { x.LotId, x.Seq });
            e.Property(x => x.DistanceKm).HasPrecision(10, 1);
        });
        b.Entity<Trip>(e =>
        {
            e.ToTable("trips");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.Number).IsUnique();
            e.HasIndex(x => x.PlanDate);
            e.Property(x => x.Number).HasMaxLength(30);
            e.Property(x => x.CapacityKg).HasPrecision(18, 3);
            e.Property(x => x.ConflictCodes).HasMaxLength(1000);
            e.HasMany(x => x.Stops).WithOne().HasForeignKey(x => x.TripId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Loads).WithOne().HasForeignKey(x => x.TripId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Version).IsRowVersion();
            e.Ignore(x => x.Stage);
            e.Ignore(x => x.DriverMustAcknowledge);
            e.Ignore(x => x.OrderedStops);
        });
        b.Entity<TripStop>(e =>
        {
            e.ToTable("trip_stops");
            e.HasKey(x => x.Id);
            e.ComplexProperty(x => x.Location);
            e.Ignore(x => x.NextEvent);
            e.Property(x => x.Instructions).HasMaxLength(2000);
        });
        b.Entity<TripLoad>(e =>
        {
            e.ToTable("trip_loads");
            e.HasKey(x => x.Id);
            e.Property(x => x.MassKg).HasPrecision(18, 3);
            // T11: at most one current assignment per leg.
            e.HasIndex(x => x.LegId).IsUnique().HasFilter("is_current").HasDatabaseName("ux_trip_loads_current_leg");
            e.HasIndex(x => new { x.TripId, x.LegId }).IsUnique();
            e.HasIndex(x => x.OrderId);
        });
        b.Entity<TripPlanVersion>(e =>
        {
            e.ToTable("trip_plan_versions");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.TripId, x.VersionNo }).IsUnique();
            e.Property(x => x.Snapshot).HasColumnType("jsonb");
        });
        b.Entity<ActivityEntry>(e =>
        {
            e.ToTable("activity_log");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.OrderId);
            e.HasIndex(x => x.TripId);
            e.Property(x => x.Code).HasMaxLength(100);
            e.Property(x => x.Params).HasColumnType("jsonb");
            e.Property(x => x.ActorKind).HasMaxLength(30);
        });
    }

    private static void ConfigureOwnedLocation<T>(Microsoft.EntityFrameworkCore.Metadata.Builders.OwnedNavigationBuilder<T, Location> o) where T : class
    {
        o.Property(x => x.City).HasMaxLength(200);
        o.Property(x => x.Country).HasMaxLength(2);
        o.Property(x => x.TimeZone).HasMaxLength(64);
    }

    public Task<long> NextNumberAsync(string series, int year, CancellationToken ct) => NumberSeries.NextAsync(this, series, year, ct);

    public async Task LockTripAsync(Guid tripId, CancellationToken ct)
    {
        EnlistInSharedTransaction();
        await Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM transport.trips WHERE id = {tripId} FOR UPDATE", ct);
    }

    public void SetOriginalVersion<T>(T entity, uint version) where T : class =>
        Entry(entity).Property("Version").OriginalValue = version;

    public void ClearChanges() => ChangeTracker.Clear();
}

public sealed class TransportDesignTimeFactory() : ModuleDesignTimeFactory<TransportDbContext>(TransportDbContext.SchemaName, o => new TransportDbContext(o));
