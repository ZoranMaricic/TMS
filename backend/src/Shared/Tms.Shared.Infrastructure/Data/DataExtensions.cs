using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Tms.Shared.Infrastructure.Data;

/// <summary>Known module DbContexts (used for migrations and for the outbox dispatcher).</summary>
public sealed record ModuleDbContextRegistration(string Schema, Type ContextType);

public static class DataExtensions
{
    public static IServiceCollection AddModuleDbContext<TContext>(this IServiceCollection services, string schema)
        where TContext : ModuleDbContext
    {
        services.AddDbContext<TContext>((sp, options) =>
        {
            var session = sp.GetRequiredService<TenantDbSession>();
            Configure(options, session.Connection, schema);
        });
        services.AddSingleton(new ModuleDbContextRegistration(schema, typeof(TContext)));
        return services;
    }

    public static DbContextOptionsBuilder Configure(DbContextOptionsBuilder options, NpgsqlConnection? connection, string schema, string? connectionString = null)
    {
        void NpgsqlOpts(Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure.NpgsqlDbContextOptionsBuilder o) =>
            o.MigrationsHistoryTable("__ef_migrations_history", schema);
        if (connection is not null) options.UseNpgsql(connection, NpgsqlOpts);
        else options.UseNpgsql(connectionString, NpgsqlOpts);
        options.UseSnakeCaseNamingConvention();
        return options;
    }

    /// <summary>Design-time factory helper for `dotnet ef migrations add`.</summary>
    public static DbContextOptions<TContext> DesignTimeOptions<TContext>(string schema) where TContext : DbContext
    {
        var cs = Environment.GetEnvironmentVariable("TMS_DESIGN_CONNECTION")
                 ?? "Host=localhost;Port=5432;Database=tms_design;Username=tms;Password=tms";
        var b = new DbContextOptionsBuilder<TContext>();
        Configure(b, null, schema, cs);
        return b.Options;
    }
}

/// <summary>Base design-time factory so each module only declares the schema.</summary>
public abstract class ModuleDesignTimeFactory<TContext>(string schema, Func<DbContextOptions<TContext>, TContext> create)
    : IDesignTimeDbContextFactory<TContext> where TContext : DbContext
{
    public TContext CreateDbContext(string[] args) => create(DataExtensions.DesignTimeOptions<TContext>(schema));
}
