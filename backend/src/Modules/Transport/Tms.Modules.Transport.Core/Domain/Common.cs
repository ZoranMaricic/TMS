using Tms.Shared.Abstractions.Exceptions;
using Tms.Shared.Abstractions.Kernel;

namespace Tms.Modules.Transport.Core.Domain;

/// <summary>A place (owned value). City and country are required for a usable stop.</summary>
public sealed record Location(string? Name, string? Address, string City, string Country, string TimeZone = "Europe/Belgrade")
{
    public override string ToString() => City;

    public static Location Create(string? name, string? address, string? city, string? country, string? timeZone)
    {
        if (string.IsNullOrWhiteSpace(city)) throw new ValidationException("city_required", "City is required.");
        return new Location(name, address, city.Trim(), string.IsNullOrWhiteSpace(country) ? "RS" : country.Trim().ToUpperInvariant(),
            string.IsNullOrWhiteSpace(timeZone) ? "Europe/Belgrade" : timeZone);
    }
}

public sealed class ActivityEntry
{
    public Guid Id { get; set; }
    public Guid? OrderId { get; set; }
    public Guid? TripId { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
    public string ActorName { get; set; } = "";
    /// <summary>user | driver | dispatcherManual | system</summary>
    public string ActorKind { get; set; } = "user";
    /// <summary>Stable message code (e.g. plan_confirmed); the UI translates it.</summary>
    public string Code { get; set; } = "";
    /// <summary>Message parameters as a JSON object of strings.</summary>
    public string Params { get; set; } = "{}";
}
