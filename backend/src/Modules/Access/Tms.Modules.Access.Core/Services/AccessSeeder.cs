using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Tms.Modules.Access.Core.Data;
using Tms.Shared.Infrastructure.Tenancy;

namespace Tms.Modules.Access.Core.Services;

/// <summary>Demo users come from seed/demo-users.json (the only place demo credentials live).</summary>
public sealed class AccessSeeder(IConfiguration configuration, ILogger<AccessSeeder> logger) : ITenantSeeder
{
    public int Order => 10;

    private sealed record DemoUser(Guid Id, string Email, string DisplayName, string Password, string[] Roles, string? Team);

    public async Task SeedAsync(IServiceProvider services, CancellationToken ct)
    {
        var db = services.GetRequiredService<AccessDbContext>();
        if (await db.Users.AnyAsync(ct)) return;
        var path = FindSeedFile(configuration["Seed:DemoUsersFile"]);
        if (path is null)
        {
            logger.LogWarning("Demo users file not found (Seed:DemoUsersFile); no demo users created.");
            return;
        }
        var users = JsonSerializer.Deserialize<DemoUser[]>(await File.ReadAllTextAsync(path, ct), new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        var svc = services.GetRequiredService<UserService>();
        foreach (var u in users)
            await svc.CreateAsync(new CreateUserRequest(u.Email, u.DisplayName, u.Password, u.Roles, u.Team), ct, u.Id);
        logger.LogInformation("Seeded {Count} demo users from {Path}", users.Length, path);
    }

    private static string? FindSeedFile(string? configured)
    {
        if (!string.IsNullOrEmpty(configured) && File.Exists(configured)) return configured;
        foreach (var start in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
        {
            var dir = new DirectoryInfo(start);
            while (dir is not null)
            {
                var candidate = Path.Combine(dir.FullName, "seed", "demo-users.json");
                if (File.Exists(candidate)) return candidate;
                dir = dir.Parent;
            }
        }
        return null;
    }
}
