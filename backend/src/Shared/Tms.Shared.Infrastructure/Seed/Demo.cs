namespace Tms.Shared.Infrastructure.Seed;

/// <summary>
/// Stable IDs and times shared by the per-module demo seeders (each module seeds only its own tables).
/// Dates follow the design screens (1 Dec 2026 = "today"), shifted to the seeding date.
/// </summary>
public static partial class Demo
{
    private static Guid G(int n) => Guid.Parse($"01937a00-0000-7000-8000-{n:D12}");

    // Access users
    public static readonly Guid UserAna = G(101);        // dispatcher
    public static readonly Guid UserStefan = G(102);     // sales
    public static readonly Guid UserJelena = G(103);     // accountant
    public static readonly Guid UserMarko = G(104);      // fleet
    public static readonly Guid UserMilan = G(105);      // manager
    public static readonly Guid UserMilos = G(106);      // driver M. Petrović
    public static readonly Guid UserDragan = G(107);     // driver D. Nikolić

    // Parties
    public static readonly Guid ClientAlfa = G(201);
    public static readonly Guid ClientBeta = G(202);
    public static readonly Guid CarrierDelta = G(203);
    public static readonly Guid ClientGama = G(204);

    // Fleet
    public static readonly Guid VehicleBg123 = G(301);
    public static readonly Guid VehicleNs456 = G(302);
    public static readonly Guid TrailerP07 = G(303);
    public static readonly Guid DriverPetrovic = G(304);
    public static readonly Guid DriverNikolic = G(305);

    // Sales
    public static readonly Guid Inquiry0093 = G(401);
    public static readonly Guid Quote0211 = G(402);

    // Transport orders
    public static readonly Guid Order0184 = G(501);
    public static readonly Guid Order0187 = G(502);
    public static readonly Guid Order0190 = G(503);
    public static readonly Guid Order0191 = G(504);
    public static readonly Guid Order0179 = G(505);
    public static readonly Guid Order0160 = G(506);
    public static readonly Guid Order0165 = G(507);
    public static readonly Guid Order0170 = G(508);

    // Legs (documents are required per leg)
    public static readonly Guid Leg0184A = G(551);
    public static readonly Guid Leg0184B = G(552);
    public static readonly Guid Leg0179 = G(553);
    public static readonly Guid Leg0160 = G(554);
    public static readonly Guid Leg0165 = G(555);
    public static readonly Guid Leg0170 = G(556);

    // Trips
    public static readonly Guid Trip0410 = G(601);
    public static readonly Guid Trip0412 = G(602);
    public static readonly Guid Trip0415 = G(603);
    public static readonly Guid Trip0409 = G(604);
    public static readonly Guid Trip0398 = G(605);
    /// <summary>Subcontracted trip still waiting for a carrier (partner offers can be sent for it).</summary>
    public static readonly Guid Trip0416 = G(606);

    public const string Currency = "EUR";
    public const string TimeZone = "Europe/Belgrade";
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById(TimeZone);

    /// <summary>The day the design screens show ("today" in the mockups).</summary>
    public static readonly DateOnly DesignToday = new(2026, 12, 1);

    /// <summary>
    /// Anchor for the demo data: the local date at seeding time. All demo dates are shifted by (Today − DesignToday),
    /// so relative labels ("3 days overdue", "loading tomorrow") stay true whenever the database is seeded.
    /// </summary>
    public static DateOnly Today { get; set; } = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, Zone).DateTime);

    public static int Year => Today.Year;

    /// <summary>A design-calendar date shifted to the anchor.</summary>
    public static DateOnly D(int year, int month, int day) => Today.AddDays(new DateOnly(year, month, day).DayNumber - DesignToday.DayNumber);

    /// <summary>Local Belgrade time on a design-calendar day of 2026, shifted to the anchor, as UTC.</summary>
    public static DateTimeOffset At(int month, int day, int hour, int minute = 0)
    {
        var local = D(2026, month, day).ToDateTime(new TimeOnly(0, 0)).AddHours(hour).AddMinutes(minute);
        return new DateTimeOffset(local, Zone.GetUtcOffset(local)).ToUniversalTime();
    }
}
