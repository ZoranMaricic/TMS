namespace Tms.Shared.Infrastructure.Seed;

/// <summary>
/// Demo data for the partner network, payroll, VAT and excise screens, shared by the module seeders
/// (Parties, Transport, Documents, Fleet, Finance). Everything is relative to <see cref="Today"/>.
/// </summary>
public static partial class Demo
{
    // ---- Carriers (Parties) ----
    public sealed record DemoLane(string From, string To, string FromCity, string ToCity, int Trips, decimal PriceMin, decimal PriceMax, string Currency);
    public sealed record DemoCarrier(Guid Id, string Name, string Country, string City, string Contact, string Phone, string Email, string Fleet,
        string Status, string? StatusNote, int OnTimePercent, int DocsPercent, DateOnly CmrValidUntil, DateOnly LicenceValidUntil, int Since,
        string TaxId, DemoLane[] Lanes);

    public static readonly Guid CarrierPetrovic = G(2101);
    public static readonly Guid CarrierDunav = G(2102);
    public static readonly Guid CarrierAdria = G(2103);
    public static readonly Guid CarrierRila = G(2104);
    public static readonly Guid CarrierVardar = G(2105);
    public static readonly Guid CarrierVukic = G(2106);
    public static readonly Guid CarrierSava = G(2107);
    public static readonly Guid CarrierTisa = G(2108);
    public static readonly Guid CarrierDrina = G(2109);

    /// <summary>Lanes and counts follow the design; history trips are generated from them.</summary>
    public static IReadOnlyList<DemoCarrier> Carriers => _carriers ??=
    [
        new(CarrierPetrovic, "Petrović Trans d.o.o.", "RS", "Smederevo", "Zoran Petrović", "+381 26 611 300", "dispo@petrovictrans.example", "12 tegljača · cerada",
            "approved", null, 96, 97, D(2027, 3, 31), D(2028, 6, 30), 2021, "105100201",
            [new("RS", "HU", "Smederevo", "Budimpešta", 14, 980, 1120, "EUR"), new("RS", "RO", "Smederevo", "Temišvar", 6, 720, 860, "EUR"),
             new("RS", "RS", "Smederevo", "Niš", 9, 21000, 26000, "RSD")]),
        new(CarrierDunav, "Dunav Cargo d.o.o.", "RS", "Subotica", "Zoran Ilić", "+381 24 555 010", "cargo@dunav.example", "8 tegljača · cerada, 2 hladnjače",
            "approved", null, 89, 84, D(2026, 12, 10), D(2027, 9, 30), 2022, "105100202",
            [new("RS", "AT", "Subotica", "Beč", 8, 1350, 1520, "EUR"), new("RS", "DE", "Subotica", "Minhen", 3, 2100, 2350, "EUR")]),
        new(CarrierAdria, "Adria Freight d.o.o.", "HR", "Zagreb", "Marina Kovač", "+385 1 640 2210", "dispo@adriafreight.example", "20 tegljača · cerada, mega",
            "approved", null, 91, 92, D(2027, 1, 15), D(2027, 11, 30), 2023, "HR12345678901",
            [new("RS", "HR", "Beograd", "Zagreb", 11, 640, 760, "EUR"), new("RS", "SI", "Beograd", "Ljubljana", 5, 880, 990, "EUR")]),
        new(CarrierRila, "Rila Logistics EOOD", "BG", "Plovdiv", "Petar Dimitrov", "+359 32 640 118", "ops@rila.example", "15 tegljača · cerada",
            "approved", null, 93, 95, D(2027, 5, 20), D(2027, 5, 20), 2022, "BG204512345",
            [new("RS", "BG", "Niš", "Sofija", 9, 690, 820, "EUR"), new("BG", "RS", "Plovdiv", "Beograd", 4, 610, 700, "EUR")]),
        new(CarrierVardar, "Vardar Trans DOOEL", "MK", "Skoplje", "Goran Stojanovski", "+389 2 3110 455", "vardar@vardartrans.example", "6 tegljača · cerada",
            "approved", null, 87, 78, D(2026, 12, 2), D(2027, 2, 28), 2024, "MK4030012345678",
            [new("RS", "MK", "Beograd", "Skoplje", 7, 540, 620, "EUR"), new("RS", "GR", "Beograd", "Solun", 2, 1180, 1260, "EUR")]),
        new(CarrierVukic, "Vukić Trans d.o.o.", "RS", "Čačak", "Nenad Vukić", "+381 32 340 221", "nenad@vukictrans.example", "4 tegljača · cerada",
            "approved", null, 95, 98, D(2027, 8, 31), D(2028, 1, 31), 2020, "105100206",
            [new("RS", "RS", "Čačak", "Beograd", 12, 18000, 22000, "RSD"), new("RS", "BA", "Čačak", "Sarajevo", 4, 480, 560, "EUR")]),
        new(CarrierSava, "Sava Trans Logistik d.o.o.", "RS", "Šabac", "Ivana Marković", "+381 15 300 812", "ivana@savatrans.example", "3 hladnjače",
            "pendingCheck", "Nedostaje potvrda o registraciji za ATP hladnjače.", 67, 67, D(2027, 4, 30), D(2027, 4, 30), 2026, "105100207",
            [new("RS", "ME", "Šabac", "Podgorica", 3, 820, 900, "EUR")]),
        new(CarrierTisa, "Tisa Kargo d.o.o.", "RS", "Novi Bečej", "Dejan Kiš", "+381 23 771 450", "dejan@tisakargo.example", "5 tegljača · cerada",
            "pendingCheck", "Čeka se potpisan okvirni ugovor o saradnji.", 0, 0, D(2027, 2, 14), D(2027, 10, 31), 2026, "105100208", []),
        new(CarrierDrina, "Drina Express d.o.o.", "BA", "Bijeljina", "Mladen Savić", "+387 55 210 330", "mladen@drinaexpress.example", "7 tegljača · cerada",
            "blocked", "Istekla CMR polisa i dva oštećenja tereta.", 80, 60, D(2026, 10, 31), D(2027, 3, 31), 2023, "BA4400123450001",
            [new("RS", "BA", "Beograd", "Bijeljina", 5, 420, 510, "EUR")]),
    ];
    private static IReadOnlyList<DemoCarrier>? _carriers;

    public sealed record DemoCarrierTrip(Guid TripId, string Number, Guid CarrierId, string CarrierName, DemoLane Lane, DateTimeOffset LoadFrom,
        DateTimeOffset LoadTo, DateTimeOffset DueFrom, DateTimeOffset DueTo, DateTimeOffset LoadedAt, DateTimeOffset DeliveredAt, bool OnTime,
        bool HasDocuments, decimal Price);

    /// <summary>Completed subcontracted trips of the last 90 days (no orders attached; numbers T-0101…).</summary>
    public static IReadOnlyList<DemoCarrierTrip> CarrierTrips => _carrierTrips ??= BuildCarrierTrips();
    private static IReadOnlyList<DemoCarrierTrip>? _carrierTrips;

    private static List<DemoCarrierTrip> BuildCarrierTrips()
    {
        var list = new List<DemoCarrierTrip>();
        var n = 0;
        foreach (var c in Carriers)
        {
            var total = c.Lanes.Sum(l => l.Trips);
            var late = (int)Math.Round(total * (100 - c.OnTimePercent) / 100m);
            var noDocs = (int)Math.Round(total * (100 - c.DocsPercent) / 100m);
            var i = 0;
            foreach (var lane in c.Lanes)
                for (var k = 0; k < lane.Trips; k++, i++)
                {
                    n++;
                    // Spread evenly over 3…88 days ago.
                    var daysAgo = 3 + i * 85 / Math.Max(total, 1);
                    var day = Today.AddDays(-daysAgo);
                    var transitDays = lane.From == lane.To ? 0 : lane.To is "DE" or "GR" ? 2 : 1;
                    var loadFrom = Local(day, 7); var loadTo = Local(day, 9);
                    var dueFrom = Local(day.AddDays(transitDays), 13); var dueTo = Local(day.AddDays(transitDays), 17);
                    var onTime = i >= late;            // the first `late` trips of the carrier are late
                    // Every (total / noDocs)-th trip of the carrier lacks its CMR/POD.
                    var every = noDocs == 0 ? int.MaxValue : Math.Max(total / noDocs, 1);
                    var hasDocs = !(noDocs > 0 && i % every == every - 1 && list.Count(t => t.CarrierId == c.Id && !t.HasDocuments) < noDocs);
                    var step = lane.Trips <= 1 ? 0m : (lane.PriceMax - lane.PriceMin) / (lane.Trips - 1);
                    var price = k == 0 ? lane.PriceMin : k == 1 ? lane.PriceMax : Math.Round((lane.PriceMin + step * ((k * 3) % lane.Trips)) / 10m) * 10m;
                    var delivered = onTime ? dueTo.AddHours(-2) : dueTo.AddHours(5);
                    list.Add(new DemoCarrierTrip(G(30000 + n), $"T-{100 + n:D4}", c.Id, c.Name, lane, loadFrom, loadTo, dueFrom, dueTo,
                        loadFrom.AddMinutes(40), delivered, onTime, hasDocs, price));
                }
        }
        return list;
    }

    private static readonly TimeZoneInfo BelgradeZone = TimeZoneInfo.FindSystemTimeZoneById(TimeZone);

    /// <summary>Local Belgrade time on a real date, as UTC.</summary>
    public static DateTimeOffset Local(DateOnly day, int hour, int minute = 0)
    {
        var local = day.ToDateTime(new TimeOnly(hour, minute));
        return new DateTimeOffset(local, BelgradeZone.GetUtcOffset(local)).ToUniversalTime();
    }

    // ---- Fleet used by payroll, VAT and excise ----
    public sealed record DemoVehicle(Guid Id, string Registration, string Make, string Kind, string Category, int Pallets, decimal Kg);
    public sealed record DemoDriver(Guid Id, string FullName, string ShortName, string Phone, Guid VehicleId, decimal BasePay, string BankAccount,
        int DaysAbroadLastMonth, decimal OvertimeLastMonth, decimal DeductionLastMonth, string? DeductionNote,
        int DaysAbroadPrevMonth, decimal OvertimePrevMonth);

    public static IReadOnlyList<DemoVehicle> PayrollVehicles => _vehicles ??=
    [
        new(G(3101), "NS-042-AT", "MAN TGX", "truck", "N3", 33, 24000), new(G(3102), "ČA-214-TR", "Scania R450", "truck", "N3", 33, 24000),
        new(G(3103), "KG-712-PR", "Volvo FH", "truck", "N3", 33, 24000), new(G(3104), "ŠA-330-KM", "Mercedes Actros", "truck", "N3", 33, 24000),
        new(G(3105), "BG-1452-MT", "DAF LF", "rigid", "N2", 15, 7500), new(G(3106), "BG-245-ML", "Iveco Eurocargo", "rigid", "N2", 18, 9000),
    ];
    private static IReadOnlyList<DemoVehicle>? _vehicles;

    public static IReadOnlyList<DemoDriver> PayrollDrivers => _drivers ??=
    [
        new(G(3201), "Saša Nikolić", "S. Nikolić", "+381 63 210 001", G(3101), 98000, "160-0000000201001-11", 14, 6200, 0, null, 16, 4800),
        new(G(3202), "Miroslav Lazić", "M. Lazić", "+381 63 210 002", G(3102), 98000, "160-0000000201002-22", 12, 0, 0, null, 13, 2200),
        new(G(3203), "Milan Petrović", "Mil. Petrović", "+381 63 210 003", G(3106), 86000, "160-0000000201003-33", 0, 9800, 0, null, 0, 7600),
        new(G(3204), "Marko Ilić", "M. Ilić", "+381 63 210 004", G(3105), 86000, "160-0000000201004-44", 2, 4100, 0, null, 3, 2900),
        new(G(3205), "Dragan Popović", "D. Popović", "+381 63 210 005", G(3103), 98000, "160-0000000201005-55", 15, 0, 12000,
            "Kazna za parkiranje, Beč", 17, 0),
        new(G(3206), "Miloš Jovanović", "M. Jovanović", "+381 63 210 006", G(3104), 102000, "160-0000000201006-66", 11, 3500, 0, null, 14, 1800),
    ];
    private static IReadOnlyList<DemoDriver>? _drivers;

    /// <summary>First day of the previous month (payroll draft) relative to <see cref="Today"/>.</summary>
    public static DateOnly LastMonth => new DateOnly(Today.Year, Today.Month, 1).AddMonths(-1);

    /// <summary>
    /// Own international trips of the payroll drivers in the previous month, each abroad for whole days, so that the computed
    /// days abroad equal the design values. (TripId, number, driver, vehicle, start day, days, country).
    /// </summary>
    public static IReadOnlyList<(Guid TripId, string Number, DemoDriver Driver, DemoVehicle Vehicle, DateOnly Start, int Days, string Country)> PayrollTrips =>
        _payrollTrips ??= BuildPayrollTrips();
    private static IReadOnlyList<(Guid, string, DemoDriver, DemoVehicle, DateOnly, int, string)>? _payrollTrips;

    private static List<(Guid, string, DemoDriver, DemoVehicle, DateOnly, int, string)> BuildPayrollTrips()
    {
        var list = new List<(Guid, string, DemoDriver, DemoVehicle, DateOnly, int, string)>();
        string[] countries = ["HU", "AT", "HR", "SI", "BG"];
        var n = 0;
        foreach (var d in PayrollDrivers)
        {
            var left = d.DaysAbroadLastMonth;
            var start = LastMonth.AddDays(1 + PayrollDrivers.ToList().IndexOf(d) % 2);
            var vehicle = PayrollVehicles.Single(v => v.Id == d.VehicleId);
            while (left > 0)
            {
                var days = Math.Min(left, 4);
                n++;
                list.Add((G(32000 + n), $"T-{300 + n:D4}", d, vehicle, start, days, countries[n % countries.Length]));
                left -= days;
                start = start.AddDays(days + 2);
            }
        }
        return list;
    }
}
