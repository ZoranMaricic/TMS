using Microsoft.EntityFrameworkCore;
using Tms.Modules.Transport.Core.Domain;
using Tms.Shared.Abstractions.Messaging;

namespace Tms.Modules.Transport.Application;

/// <summary>Persistence port of the Transport module (implemented by TransportDbContext).</summary>
public interface ITransportDb
{
    DbSet<Order> Orders { get; }
    DbSet<CargoLot> Lots { get; }
    DbSet<Trip> Trips { get; }
    DbSet<TripLoad> TripLoads { get; }
    DbSet<TripPlanVersion> PlanVersions { get; }
    DbSet<ActivityEntry> Activity { get; }
    void Publish(IEvent @event);
    Task<int> SaveChangesAsync(CancellationToken ct = default);
    Task<long> NextNumberAsync(string series, int year, CancellationToken ct);
    /// <summary>SELECT ... FOR UPDATE on the trip row (inside the shared transaction).</summary>
    Task LockTripAsync(Guid tripId, CancellationToken ct);
    void SetOriginalVersion<T>(T entity, uint version) where T : class;
    void ClearChanges();
}
