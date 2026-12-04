using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tms.Modules.Access.Core.Data;
using Tms.Modules.Access.Core.Domain;
using Tms.Shared.Abstractions.Auth;
using Tms.Shared.Abstractions.Exceptions;
using Tms.Shared.Abstractions.Kernel;

namespace Tms.Modules.Access.Core.Services;

public enum ViewScreen { Orders, Trips }

public sealed record SavedViewDto(Guid Id, ViewScreen Screen, string Name, bool Shared, Guid OwnerUserId, string OwnerName, JsonElement State,
    DateTimeOffset UpdatedAt, uint Version);
public sealed record CreateSavedViewRequest(ViewScreen Screen, string Name, bool Shared, JsonElement State);
public sealed record UpdateSavedViewRequest(string Name, bool Shared, JsonElement State, uint Version);
public sealed record PreferenceDto(string Key, JsonElement Value);
public sealed record SavePreferenceRequest(JsonElement Value);
public sealed record AssignableUserDto(Guid Id, string DisplayName, IReadOnlyList<RoleDto> Roles, string? Team);

/// <summary>Per-user UI state: saved list views (optionally shared with the team) and preferences (opaque JSON from the UI).</summary>
public sealed class MeService(AccessDbContext db, ICurrentUser user, IClock clock)
{
    private const int MaxStateBytes = 64 * 1024;

    private static SavedViewDto ToDto(SavedView v) => new(v.Id, v.Screen, v.Name, v.Shared, v.OwnerUserId, v.OwnerName,
        JsonDocument.Parse(v.State).RootElement.Clone(), v.UpdatedAt, v.Version);

    private async Task<User> MeAsync(CancellationToken ct) => await db.Users.FindAsync([user.Id], ct) ?? throw new NotFoundException("user", user.Id);

    private static string Serialize(JsonElement state)
    {
        var json = state.ValueKind == JsonValueKind.Undefined ? "{}" : state.GetRawText();
        if (json.Length > MaxStateBytes) throw new ValidationException("state_too_large", "The saved state is larger than 64 KB.").P("maxKb", 64);
        return json;
    }

    public async Task<IReadOnlyList<SavedViewDto>> ViewsAsync(ViewScreen? screen, CancellationToken ct)
    {
        var me = await MeAsync(ct);
        var list = await db.SavedViews.AsNoTracking()
            .Where(v => (screen == null || v.Screen == screen) && (v.OwnerUserId == me.Id || (v.Shared && me.Team != null && v.Team == me.Team)))
            .OrderBy(v => v.Name).ToListAsync(ct);
        return list.Select(ToDto).ToList();
    }

    public async Task<SavedViewDto> CreateViewAsync(CreateSavedViewRequest req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Name)) throw new ValidationException("name_required", "A view needs a name.");
        var me = await MeAsync(ct);
        var v = new SavedView
        {
            Id = Ids.New(), OwnerUserId = me.Id, OwnerName = me.DisplayName, Team = me.Team, Screen = req.Screen, Name = req.Name.Trim(),
            Shared = req.Shared, State = Serialize(req.State), UpdatedAt = clock.UtcNow,
        };
        db.SavedViews.Add(v);
        await db.SaveChangesAsync(ct);
        return ToDto(v);
    }

    private async Task<SavedView> OwnViewAsync(Guid id, CancellationToken ct)
    {
        var v = await db.SavedViews.FindAsync([id], ct) ?? throw new NotFoundException("savedView", id);
        if (v.OwnerUserId != user.Id) throw new ForbiddenException("not_view_owner", "Only the owner can change or delete a view.");
        return v;
    }

    public async Task<SavedViewDto> UpdateViewAsync(Guid id, UpdateSavedViewRequest req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Name)) throw new ValidationException("name_required", "A view needs a name.");
        var v = await OwnViewAsync(id, ct);
        db.Entry(v).Property(x => x.Version).OriginalValue = req.Version;
        v.Name = req.Name.Trim(); v.Shared = req.Shared; v.State = Serialize(req.State); v.UpdatedAt = clock.UtcNow;
        v.Team = (await MeAsync(ct)).Team;
        await db.SaveChangesAsync(ct);
        return ToDto(v);
    }

    public async Task DeleteViewAsync(Guid id, CancellationToken ct)
    {
        db.SavedViews.Remove(await OwnViewAsync(id, ct));
        await db.SaveChangesAsync(ct);
    }

    private static void ValidateKey(string key)
    {
        if (key.Length is 0 or > 100 || !key.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_'))
            throw new ValidationException("invalid_preference_key", "A preference key uses letters, digits, dot, dash and underscore (max 100).").P("key", key);
    }

    public async Task<PreferenceDto> PreferenceAsync(string key, CancellationToken ct)
    {
        ValidateKey(key);
        var p = await db.Preferences.AsNoTracking().SingleOrDefaultAsync(x => x.UserId == user.Id && x.Key == key, ct)
                ?? throw new NotFoundException("preference", key);
        return new PreferenceDto(p.Key, JsonDocument.Parse(p.Value).RootElement.Clone());
    }

    public async Task<PreferenceDto> SavePreferenceAsync(string key, SavePreferenceRequest req, CancellationToken ct)
    {
        ValidateKey(key);
        var json = Serialize(req.Value);
        var p = await db.Preferences.SingleOrDefaultAsync(x => x.UserId == user.Id && x.Key == key, ct);
        if (p is null) db.Preferences.Add(p = new UserPreference { UserId = user.Id, Key = key });
        p.Value = json;
        p.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(ct);
        return new PreferenceDto(key, JsonDocument.Parse(json).RootElement.Clone());
    }

    /// <summary>Active office users who can own orders (picker for the bulk owner change).</summary>
    public async Task<IReadOnlyList<AssignableUserDto>> AssignableAsync(CancellationToken ct) =>
        (await db.Users.AsNoTracking().Where(u => u.IsActive).OrderBy(u => u.DisplayName).ToListAsync(ct))
        .Where(u => u.Roles.Any(r => Roles.Office.Contains(r)))
        .Select(u => new AssignableUserDto(u.Id, u.DisplayName, UserService.RoleDtos(u.Roles), u.Team)).ToList();
}
