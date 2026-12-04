using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tms.Shared.Abstractions.Messaging;
using Tms.Shared.Infrastructure.Messaging;

namespace Tms.Shared.Infrastructure.Data;

/// <summary>
/// Base for every module DbContext: own schema, outbox/inbox tables, and enlistment in the shared tenant transaction.
/// </summary>
public abstract class ModuleDbContext(DbContextOptions options, TenantDbSession? session) : DbContext(options)
{
    public abstract string Schema { get; }

    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
    public DbSet<InboxMessage> InboxMessages => Set<InboxMessage>();

    protected sealed override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.Entity<OutboxMessage>(b =>
        {
            b.ToTable("outbox_messages");
            b.HasKey(x => x.Id);
            b.Property(x => x.Name).HasMaxLength(200);
            b.Property(x => x.Payload).HasColumnType("jsonb");
            b.HasIndex(x => x.OccurredAt).HasFilter("processed_at IS NULL");
        });
        modelBuilder.Entity<InboxMessage>(b =>
        {
            b.ToTable("inbox_messages");
            b.HasKey(x => new { x.MessageId, x.Handler });
            b.Property(x => x.Handler).HasMaxLength(300);
        });
        ConfigureModel(modelBuilder);

        // Keys are UUIDv7 generated in code (Guid.CreateVersion7). Never let EF treat a set key as "already exists",
        // otherwise a new child added to a tracked aggregate is saved as UPDATE instead of INSERT.
        foreach (var entity in modelBuilder.Model.GetEntityTypes())
        foreach (var key in entity.GetKeys().Where(k => k.IsPrimaryKey()))
        foreach (var property in key.Properties.Where(p => p.ClrType == typeof(Guid)))
            property.ValueGenerated = Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.Never;
    }

    protected abstract void ConfigureModel(ModelBuilder modelBuilder);

    protected override void ConfigureConventions(ModelConfigurationBuilder b)
    {
        b.Properties<decimal>().HavePrecision(18, 2);
        b.Properties<string>().HaveMaxLength(500);
    }

    /// <summary>Adds an integration event to this module's outbox; saved atomically with the business change.</summary>
    public void Publish(IEvent @event) =>
        OutboxMessages.Add(new OutboxMessage
        {
            Id = Guid.CreateVersion7(),
            Name = @event.GetType().Name,
            Payload = JsonSerializer.Serialize(@event, @event.GetType(), ModuleJson.Options),
            OccurredAt = DateTimeOffset.UtcNow,
        });

    public void EnlistInSharedTransaction() => session?.Enlist(this);

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        EnlistInSharedTransaction();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        EnlistInSharedTransaction();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }
}
