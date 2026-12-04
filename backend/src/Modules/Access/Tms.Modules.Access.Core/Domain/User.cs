using Tms.Modules.Access.Core.Services;

namespace Tms.Modules.Access.Core.Domain;

public sealed class SavedView
{
    public Guid Id { get; set; }
    public Guid OwnerUserId { get; set; }
    public string OwnerName { get; set; } = "";
    /// <summary>Owner's team at save time: shared views are visible to this team.</summary>
    public string? Team { get; set; }
    public ViewScreen Screen { get; set; }
    public string Name { get; set; } = "";
    public bool Shared { get; set; }
    public string State { get; set; } = "{}";
    public DateTimeOffset UpdatedAt { get; set; }
    public uint Version { get; set; }
}

public sealed class UserPreference
{
    public Guid UserId { get; set; }
    public string Key { get; set; } = "";
    public string Value { get; set; } = "{}";
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class User
{
    public Guid Id { get; set; }
    public string Email { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public List<string> Roles { get; set; } = [];
    public string? Team { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? LastLoginAt { get; set; }
    public int FailedLoginCount { get; set; }
    public DateTimeOffset? LockedUntil { get; set; }
    public uint Version { get; set; }
}
