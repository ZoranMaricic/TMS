using Microsoft.EntityFrameworkCore;
using Tms.Modules.Access.Core.Domain;
using Tms.Shared.Infrastructure.Data;

namespace Tms.Modules.Access.Core.Data;

public sealed class AccessDbContext(DbContextOptions<AccessDbContext> options, TenantDbSession? session = null)
    : ModuleDbContext(options, session)
{
    public const string SchemaName = "access";
    public override string Schema => SchemaName;

    public DbSet<User> Users => Set<User>();
    public DbSet<SavedView> SavedViews => Set<SavedView>();
    public DbSet<UserPreference> Preferences => Set<UserPreference>();

    protected override void ConfigureConventions(ModelConfigurationBuilder b)
    {
        base.ConfigureConventions(b);
        b.Properties<Services.ViewScreen>().HaveConversion<string>().HaveMaxLength(20);
    }

    protected override void ConfigureModel(ModelBuilder b)
    {
        b.Entity<User>(e =>
        {
            e.ToTable("users");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.Email).IsUnique();
            e.Property(x => x.Email).HasMaxLength(200);
            e.Property(x => x.PasswordHash).HasMaxLength(1000);
            e.Property(x => x.Roles).HasColumnType("text[]");
            e.Property(x => x.Version).IsRowVersion();
        });
        b.Entity<SavedView>(e =>
        {
            e.ToTable("saved_views");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.OwnerUserId, x.Screen });
            e.HasIndex(x => new { x.Team, x.Shared });
            e.Property(x => x.State).HasColumnType("jsonb");
            e.Property(x => x.Version).IsRowVersion();
        });
        b.Entity<UserPreference>(e =>
        {
            e.ToTable("user_preferences");
            e.HasKey(x => new { x.UserId, x.Key });
            e.Property(x => x.Key).HasMaxLength(100);
            e.Property(x => x.Value).HasColumnType("jsonb");
        });
    }
}

public sealed class AccessDesignTimeFactory() : ModuleDesignTimeFactory<AccessDbContext>(AccessDbContext.SchemaName, o => new AccessDbContext(o));
