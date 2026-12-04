using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tms.Modules.Transport.Core.Domain;
using Tms.Shared.Abstractions.Data;
using Tms.Shared.Infrastructure.Data;
using Tms.Shared.Infrastructure.Seed;
using Tms.Shared.Infrastructure.Tenancy;
using static Tms.Shared.Infrastructure.Seed.Demo;

namespace Tms.Modules.Transport.Infrastructure;

/// <summary>Demo orders and trips matching the design screens (state as of 1 Dec 2026, ~10:00).</summary>
public sealed class TransportSeeder : ITenantSeeder
{
    public int Order => 40;

    private static readonly Location Beograd = new("Skladište Primer", "Autoput za Zagreb 18", "Beograd", "RS");
    private static readonly Location Nis = new("Skladište Niš", "Bulevar 12. februar 80", "Niš", "RS");
    private static readonly Location Plovdiv = new("Plovdiv logistički centar", "ul. Kukush 2", "Plovdiv", "BG", "Europe/Sofia");
    private static readonly Location Pancevo = new("Gama Logistik", "Industrijska zona bb", "Pančevo", "RS");
    private static readonly Location Kragujevac = new("Distributivni centar", "Kneza Miloša 101", "Kragujevac", "RS");
    private static readonly Location NoviSad = new("Beta Trade magacin", "Futoška 5", "Novi Sad", "RS");
    private static readonly Location Sofija = new("Sofia Cargo Park", "bul. Botevgradsko shose 12", "Sofija", "BG", "Europe/Sofia");

    private const string Team = "Dispečing Beograd";

    public async Task SeedAsync(IServiceProvider services, CancellationToken ct)
    {
        var db = services.GetRequiredService<TransportDbContext>();
        if (await db.Orders.AnyAsync(ct)) return;
        var uow = services.GetRequiredService<IUnitOfWork>();
        await uow.ExecuteAsync(async () =>
        {
            // -------- Orders --------
            var o184 = NewOrder(Order0184, "N-2026-0184", ClientAlfa, "Klijent Alfa d.o.o.", "PO-77812", Beograd, At(11, 30, 8), At(11, 30, 10),
                Plovdiv, At(12, 1, 16), At(12, 1, 20), At(11, 24, 11), UserStefan, "Stefan Jovanović");
            o184.QuoteId = Quote0211; o184.QuoteNumber = "P-0211"; o184.QuoteVersion = 2;
            o184.Notes = "Moguć pretovar u Nišu.";
            Line(o184, "Prevoz Beograd → Plovdiv, 12 paleta", 12, "pallet", 1200m, true);
            Line(o184, "Pretovar u Nišu", 1, "pcs", 40m, true);
            var l184 = Lot(o184, "L-1", "Paletizovana roba (prehrambeni proizvodi)", 12, 7200m);
            var leg184a = LegOf(l184, Leg0184A, 1, Beograd, Nis, At(11, 30, 8), At(11, 30, 10), At(11, 30, 14), At(11, 30, 16));
            var leg184b = LegOf(l184, Leg0184B, 2, Nis, Plovdiv, At(12, 1, 7), At(12, 1, 9), At(12, 1, 16), At(12, 1, 20));
            leg184a.DistanceKm = 240m; leg184b.DistanceKm = 330m;
            leg184a.Status = LegStatus.Delivered; leg184a.DeliveredAt = At(11, 30, 15, 40);
            leg184b.Status = LegStatus.InTransit;

            var o187 = NewOrder(Order0187, "N-2026-0187", ClientGama, "Gama Logistik d.o.o.", "GL-5521", Beograd, At(12, 2, 8), At(12, 2, 10),
                Nis, At(12, 2, 14), At(12, 2, 16), At(11, 28, 9), UserStefan, "Stefan Jovanović");
            Line(o187, "Prevoz Beograd → Niš, 8 paleta", 8, "pallet", 450m, false);
            var l187 = Lot(o187, "L-1", "Građevinski materijal na paletama", 8, 4800m);
            var leg187 = LegOf(l187, Guid.CreateVersion7(), 1, Beograd, Nis, At(12, 2, 8), At(12, 2, 10), At(12, 2, 14), At(12, 2, 16));

            var o190 = NewOrder(Order0190, "N-2026-0190", ClientGama, "Gama Logistik d.o.o.", null, Pancevo, At(12, 2, 9), At(12, 2, 10),
                Nis, At(12, 2, 12), At(12, 2, 14), At(11, 30, 13), UserStefan, "Stefan Jovanović");
            Line(o190, "Prevoz Pančevo → Niš, 6 paleta", 6, "pallet", 380m, false);
            var l190 = Lot(o190, "L-1", "Ambalaža", 6, null);
            var leg190 = LegOf(l190, Guid.CreateVersion7(), 1, Pancevo, Nis, At(12, 2, 9), At(12, 2, 10), At(12, 2, 12), At(12, 2, 14));

            var o191 = NewOrder(Order0191, "N-2026-0191", ClientBeta, "Beta Trade d.o.o.", "BT-2026-311", Beograd, At(12, 2, 16), At(12, 2, 17),
                Kragujevac, At(12, 2, 19), At(12, 2, 21), At(11, 30, 15), UserStefan, "Stefan Jovanović");
            Line(o191, "Prevoz Beograd → Kragujevac, 12 paleta", 12, "pallet", 520m, false);
            var l191a = Lot(o191, "L-1", "Kućni aparati", 8, 4800m);
            l191a.SplitFromPallets = 12;
            var leg191a = LegOf(l191a, Guid.CreateVersion7(), 1, Beograd, Kragujevac, At(12, 2, 16), At(12, 2, 17), At(12, 2, 19), At(12, 2, 21));
            leg191a.Status = LegStatus.Planned;
            var l191b = Lot(o191, "L-2", "Kućni aparati", 4, 2400m);
            l191b.ParentLotId = l191a.Id; l191b.SplitFromPallets = 12;
            LegOf(l191b, Guid.CreateVersion7(), 1, Beograd, Kragujevac, At(12, 3, 8), At(12, 3, 10), At(12, 3, 12), At(12, 3, 14));

            var o179 = NewOrder(Order0179, "N-2026-0179", ClientBeta, "Beta Trade d.o.o.", "BT-2026-298", NoviSad, At(11, 27, 8), At(11, 27, 10),
                Sofija, At(11, 28, 12), At(11, 28, 16), At(11, 21, 10), UserStefan, "Stefan Jovanović");
            Line(o179, "Prevoz Novi Sad → Sofija, 10 paleta", 10, "pallet", 1100m, false);
            var l179 = Lot(o179, "L-1", "Tekstil", 10, 6000m);
            var leg179 = LegOf(l179, Leg0179, 1, NoviSad, Sofija, At(11, 27, 8), At(11, 27, 10), At(11, 28, 12), At(11, 28, 16));
            leg179.Status = LegStatus.Delivered; leg179.DeliveredAt = At(11, 28, 14); o179.DeliveredAt = At(11, 28, 14);

            foreach (var (id, number, client, clientName, amount, day, legId) in new[]
                     {
                         (Order0160, "N-2026-0160", ClientAlfa, "Klijent Alfa d.o.o.", 1240m, 27, Leg0160),
                         (Order0165, "N-2026-0165", ClientBeta, "Beta Trade d.o.o.", 900m, 28, Leg0165),
                         (Order0170, "N-2026-0170", ClientGama, "Gama Logistik d.o.o.", 620m, 29, Leg0170),
                     })
            {
                var o = NewOrder(id, number, client, clientName, null, Beograd, At(10, day, 8), At(10, day, 10), Nis, At(10, day, 14),
                    At(10, day, 16), At(10, day - 5, 10), UserStefan, "Stefan Jovanović");
                o.Status = OrderStatus.Completed;
                Line(o, "Prevoz Beograd → Niš", 1, "pcs", amount, false);
                var lot = Lot(o, "L-1", "Roba na paletama", 10, 5000m);
                var leg = LegOf(lot, legId, 1, Beograd, Nis, At(10, day, 8), At(10, day, 10), At(10, day, 14), At(10, day, 16));
                leg.Status = LegStatus.Delivered; leg.DeliveredAt = At(10, day, 15); o.DeliveredAt = At(10, day, 15);
                db.Orders.Add(o);
            }
            db.Orders.AddRange(o184, o187, o190, o191, o179);

            // -------- Trips --------
            var t398 = NewTrip(Trip0398, "T-0398", D(2026, 11, 27), CarrierType.Own);
            Own(t398, VehicleBg123, "BG-123-AA", DriverPetrovic, "M. Petrović", 13, 12000m);
            var s398a = Stop(t398, 1, NoviSad, At(11, 27, 8), At(11, 27, 10));
            var s398b = Stop(t398, 2, Sofija, At(11, 28, 12), At(11, 28, 16));
            Done(s398a, At(11, 27, 8), At(11, 27, 9), At(11, 27, 9, 10));
            Done(s398b, At(11, 28, 12, 30), At(11, 28, 14), At(11, 28, 14, 20));
            LoadOf(t398, leg179, l179, o179, s398a, s398b, true);
            Confirmed(t398, 1, 1, At(11, 26, 15)); t398.ExecutionState = TripExecutionState.Completed; t398.CompletedAt = At(11, 28, 14);

            var t410 = NewTrip(Trip0410, "T-0410", D(2026, 11, 30), CarrierType.Own);
            Own(t410, VehicleBg123, "BG-123-AA", DriverPetrovic, "M. Petrović", 13, 12000m);
            var s410a = Stop(t410, 1, Beograd, At(11, 30, 8), At(11, 30, 10));
            var s410b = Stop(t410, 2, Nis, At(11, 30, 14), At(11, 30, 16));
            s410b.Instructions = "Prijaviti se na portirnici. Palete ostaviti u zoni pretovara, ne razdvajati.";
            s410b.ContactName = "Dragan (magacin)"; s410b.ContactPhone = "+381 18 400 401";
            Done(s410a, At(11, 30, 7, 50), At(11, 30, 8, 10), At(11, 30, 8, 20));
            Done(s410b, At(11, 30, 15, 10), At(11, 30, 15, 40), At(11, 30, 15, 55));
            LoadOf(t410, leg184a, l184, o184, s410a, s410b, true);
            Confirmed(t410, 2, 2, At(11, 29, 10)); t410.ExecutionState = TripExecutionState.Completed; t410.CompletedAt = At(11, 30, 15, 40);

            var t412 = NewTrip(Trip0412, "T-0412", D(2026, 12, 1), CarrierType.Subcontracted);
            t412.SubcontractorId = CarrierDelta; t412.SubcontractorName = "Prevoznik Delta d.o.o."; t412.SubcontractorConfirmed = true;
            t412.CapacityPallets = 33; t412.CapacityKg = 24000m;
            var s412a = Stop(t412, 1, Nis, At(12, 1, 7), At(12, 1, 9));
            var s412b = Stop(t412, 2, Plovdiv, At(12, 1, 16), At(12, 1, 20));
            s412a.ArrivedAt = At(12, 1, 7, 30); s412a.WorkDoneAt = At(12, 1, 7, 55); s412a.DepartedAt = At(12, 1, 8, 5);
            LoadOf(t412, leg184b, l184, o184, s412a, s412b, true);
            Confirmed(t412, 4, null, At(11, 29, 16));
            t412.LastChangeReason = "zamena prevoznika";
            t412.ExecutionState = TripExecutionState.InProgress; t412.Eta = At(12, 1, 18, 30);

            var t415 = NewTrip(Trip0415, "T-0415", D(2026, 12, 2), CarrierType.Own);
            Own(t415, VehicleBg123, "BG-123-AA", DriverPetrovic, "M. Petrović", 13, 12000m);
            var s415a = Stop(t415, 1, Beograd, At(12, 2, 8), At(12, 2, 10)); s415a.PlannedArrival = At(12, 2, 8);
            var s415b = Stop(t415, 2, Pancevo, At(12, 2, 9, 30), At(12, 2, 10)); s415b.PlannedArrival = At(12, 2, 9, 30);
            var s415c = Stop(t415, 3, Nis, At(12, 2, 12), At(12, 2, 14)); s415c.PlannedArrival = At(12, 2, 13);
            var s415d = Stop(t415, 4, Nis, At(12, 2, 14), At(12, 2, 16)); s415d.PlannedArrival = At(12, 2, 14);
            LoadOf(t415, leg187, l187, o187, s415a, s415d, false);
            LoadOf(t415, leg190, l190, o190, s415b, s415c, false);
            t415.PlanState = TripPlanState.Draft;

            var t409 = NewTrip(Trip0409, "T-0409", D(2026, 12, 2), CarrierType.Own);
            Own(t409, VehicleNs456, "NS-456-BB", DriverPetrovic, "M. Petrović", 18, 15000m);
            var s409a = Stop(t409, 1, Beograd, At(12, 2, 16), At(12, 2, 17));
            var s409b = Stop(t409, 2, Kragujevac, At(12, 2, 19), At(12, 2, 21));
            LoadOf(t409, leg191a, l191a, o191, s409a, s409b, true);
            Confirmed(t409, 4, 3, At(12, 1, 9, 20));
            t409.LastChangeReason = "Promenjeno vreme utovara u Beogradu (16:00–17:00)";

            // Subcontracted, no carrier yet: dispatch is collecting partner offers for it.
            var t416 = NewTrip(Trip0416, "T-0416", D(2026, 12, 9), CarrierType.Subcontracted);
            t416.CapacityPallets = 33; t416.CapacityKg = 24000m;
            Stop(t416, 1, Beograd, At(12, 9, 7), At(12, 9, 9));
            Stop(t416, 2, Sofija, At(12, 10, 10), At(12, 10, 14));
            t416.PlanState = TripPlanState.Draft;

            db.Trips.AddRange(t398, t410, t412, t415, t409, t416);
            SeedNetworkTrips(db);

            foreach (var (trip, versions) in new[] { (t398, 1), (t410, 2), (t412, 4), (t409, 4) })
                for (var v = 1; v <= versions; v++)
                    db.PlanVersions.Add(new TripPlanVersion
                    {
                        Id = Guid.CreateVersion7(), TripId = trip.Id, VersionNo = v, ConfirmedBy = "Ana Marković",
                        ConfirmedAt = (trip.ConfirmedAt ?? At(11, 29, 10)).AddHours(v - versions),
                        Reason = v == versions ? trip.LastChangeReason : v == 1 ? "Prvi plan" : "Izmena plana", Snapshot = "{}",
                    });

            // -------- History (order side panel) --------
            Log(db, Order0184, null, At(11, 24, 11, 30), "Stefan Jovanović", "user", "order_handed_over", ("order", "N-2026-0184"));
            Log(db, Order0184, Trip0412, At(11, 29, 16), "Ana Marković", "user", "plan_confirmed", ("trip", "T-0412"), ("version", 4), ("reason", "zamena prevoznika"));
            Log(db, Order0184, Trip0410, At(11, 30, 15, 40), "M. Petrović", "driver", "stop_work_done",
                ("stopKind", "unloading"), ("city", "Niš"), ("leg", 1), ("trip", "T-0410"));
            Log(db, Order0184, Trip0412, At(12, 1, 7, 55), "Ana Marković", "dispatcherManual", "stop_work_done",
                ("stopKind", "loading"), ("city", "Niš"), ("leg", 2), ("trip", "T-0412"));
            Log(db, Order0179, Trip0398, At(11, 28, 14), "M. Petrović", "driver", "order_delivered", ("order", "N-2026-0179"));
            Log(db, Order0191, Trip0409, At(12, 1, 9, 20), "Ana Marković", "user", "plan_confirmed", ("trip", "T-0409"), ("version", 4));

            await db.SaveChangesAsync(ct);
            db.EnlistInSharedTransaction();
            await db.Database.ExecuteSqlRawAsync($"""
                INSERT INTO transport.number_series (series, year, next_value) VALUES ('N', {Year}, 192), ('T', 0, 417)
                ON CONFLICT (series, year) DO UPDATE SET next_value = EXCLUDED.next_value
                """, ct);
        }, ct);
    }

    private static readonly Dictionary<string, string> CountryOf = new()
    {
        ["Budimpešta"] = "HU", ["Temišvar"] = "RO", ["Beč"] = "AT", ["Minhen"] = "DE", ["Zagreb"] = "HR", ["Ljubljana"] = "SI", ["Sofija"] = "BG",
        ["Skoplje"] = "MK", ["Solun"] = "GR", ["Sarajevo"] = "BA", ["Bijeljina"] = "BA", ["Podgorica"] = "ME", ["Plovdiv"] = "BG",
    };

    /// <summary>
    /// History for the partner network (completed subcontracted trips, no goods attached) and own international trips of the payroll
    /// drivers in the previous month (their days abroad feed the payroll draft).
    /// </summary>
    private static void SeedNetworkTrips(TransportDbContext db)
    {
        foreach (var h in CarrierTrips)
        {
            var t = new Trip
            {
                Id = h.TripId, Number = h.Number, PlanDate = DateOnly.FromDateTime(h.LoadFrom.UtcDateTime), CarrierType = CarrierType.Subcontracted,
                SubcontractorId = h.CarrierId, SubcontractorName = h.CarrierName, SubcontractorConfirmed = true, CapacityPallets = 33, CapacityKg = 24000m,
                CreatedAt = h.LoadFrom.AddDays(-3),
            };
            var a = Stop(t, 1, new Location("Utovar", null, h.Lane.FromCity, h.Lane.From), h.LoadFrom, h.LoadTo);
            var b = Stop(t, 2, new Location("Istovar", null, h.Lane.ToCity, h.Lane.To), h.DueFrom, h.DueTo);
            Done(a, h.LoadedAt.AddMinutes(-20), h.LoadedAt, h.LoadedAt.AddMinutes(10));
            Done(b, h.DeliveredAt.AddMinutes(-50), h.DeliveredAt, h.DeliveredAt.AddMinutes(10));
            Confirmed(t, 1, null, h.LoadFrom.AddDays(-1));
            t.ExecutionState = TripExecutionState.Completed; t.CompletedAt = h.DeliveredAt.AddMinutes(10);
            db.Trips.Add(t);
        }
        foreach (var (tripId, number, driver, vehicle, start, days, country) in PayrollTrips)
        {
            var city = country switch { "HU" => "Budimpešta", "AT" => "Beč", "HR" => "Zagreb", "SI" => "Ljubljana", _ => "Sofija" };
            var t = new Trip
            {
                Id = tripId, Number = number, PlanDate = start, CarrierType = CarrierType.Own, VehicleId = vehicle.Id, VehicleLabel = vehicle.Registration,
                DriverId = driver.Id, DriverName = driver.ShortName, CapacityPallets = vehicle.Pallets, CapacityKg = vehicle.Kg, CreatedAt = Local(start.AddDays(-3), 9),
            };
            var dep = Local(start, 6);
            var abroadArr = Local(start, 16);
            var back = Local(start.AddDays(days - 1), 20);
            var s1 = Stop(t, 1, Beograd, dep.AddHours(-1), dep);
            var s2 = Stop(t, 2, new Location("Istovar", null, city, country), abroadArr, abroadArr.AddHours(3));
            var s3 = Stop(t, 3, Beograd, back.AddHours(-2), back);
            Done(s1, dep.AddHours(-1), dep.AddMinutes(-15), dep);
            Done(s2, abroadArr, abroadArr.AddHours(1), days == 1 ? abroadArr.AddHours(2) : Local(start.AddDays(days - 1), 8));
            Done(s3, back.AddMinutes(-30), back.AddMinutes(-10), back);
            Confirmed(t, 1, 1, Local(start.AddDays(-1), 15));
            t.ExecutionState = TripExecutionState.Completed; t.CompletedAt = back;
            db.Trips.Add(t);
        }
    }

    private static Order NewOrder(Guid id, string number, Guid clientId, string clientName, string? reference, Location pickup,
        DateTimeOffset pf, DateTimeOffset pt, Location delivery, DateTimeOffset df, DateTimeOffset dt, DateTimeOffset created, Guid by, string byName) =>
        new()
        {
            Id = id, Number = number, Status = OrderStatus.Active, ClientId = clientId, ClientName = clientName, ClientReference = reference,
            Team = Team, Currency = Currency, Pickup = pickup with { }, PickupFrom = pf, PickupTo = pt, Delivery = delivery with { },
            DeliveryFrom = df, DeliveryTo = dt, CreatedById = by, CreatedByName = byName, CreatedAt = created, HandedOverAt = created.AddMinutes(30),
            OwnerUserId = UserAna, OwnerName = "Ana Marković",
        };

    private static void Line(Order o, string text, decimal qty, string unit, decimal amount, bool locked) =>
        o.SalesLines.Add(new OrderSalesLine
        {
            Id = Guid.CreateVersion7(), OrderId = o.Id, Sort = o.SalesLines.Count + 1, Description = text, Quantity = qty, Unit = unit,
            Amount = amount, Currency = Currency, LockedFromQuote = locked,
        });

    private static CargoLot Lot(Order o, string code, string description, int? pallets, decimal? mass)
    {
        var lot = new CargoLot { Id = Guid.CreateVersion7(), OrderId = o.Id, Code = code, Description = description, Pallets = pallets, MassKg = mass };
        o.Lots.Add(lot);
        return lot;
    }

    private static Leg LegOf(CargoLot lot, Guid id, int seq, Location origin, Location dest, DateTimeOffset rf, DateTimeOffset rt, DateTimeOffset df, DateTimeOffset dt)
    {
        var leg = new Leg
        {
            Id = id, LotId = lot.Id, Seq = seq, From = origin with { }, To = dest with { },
            ReadyFrom = rf, ReadyTo = rt, DueFrom = df, DueTo = dt,
        };
        lot.Legs.Add(leg);
        return leg;
    }

    private static Trip NewTrip(Guid id, string number, DateOnly date, CarrierType type) =>
        new() { Id = id, Number = number, PlanDate = date, CarrierType = type, CreatedAt = At(11, 25, 9) };

    private static void Own(Trip t, Guid vehicleId, string vehicle, Guid driverId, string driver, int capPal, decimal capKg)
    {
        t.VehicleId = vehicleId; t.VehicleLabel = vehicle; t.DriverId = driverId; t.DriverName = driver;
        t.CapacityPallets = capPal; t.CapacityKg = capKg;
    }

    private static TripStop Stop(Trip t, int seq, Location loc, DateTimeOffset wf, DateTimeOffset wt)
    {
        var s = new TripStop { Id = Guid.CreateVersion7(), TripId = t.Id, Seq = seq, Location = loc with { }, WindowFrom = wf, WindowTo = wt, PlannedArrival = wf };
        t.Stops.Add(s);
        return s;
    }

    private static void Done(TripStop s, DateTimeOffset arrived, DateTimeOffset done, DateTimeOffset departed)
    {
        s.ArrivedAt = arrived; s.WorkDoneAt = done; s.DepartedAt = departed;
    }

    private static void LoadOf(Trip t, Leg leg, CargoLot lot, Order o, TripStop pickup, TripStop drop, bool current) =>
        t.Loads.Add(new TripLoad
        {
            Id = Guid.CreateVersion7(), TripId = t.Id, LegId = leg.Id, LotId = lot.Id, OrderId = o.Id, OrderNumber = o.Number, LotCode = lot.Code,
            Pallets = lot.Pallets, MassKg = lot.MassKg, PickupStopId = pickup.Id, DropStopId = drop.Id, IsCurrent = current, AssignedAt = At(11, 28, 10),
        });

    private static void Confirmed(Trip t, int version, int? ack, DateTimeOffset at)
    {
        t.PlanState = TripPlanState.Confirmed; t.PlanVersion = version; t.DriverAckVersion = ack; t.ConfirmedAt = at;
        if (ack is not null) t.DriverAckAt = at.AddMinutes(20);
    }

    private static void Log(TransportDbContext db, Guid orderId, Guid? tripId, DateTimeOffset at, string actor, string actorKind, string code,
        params (string, object?)[] parameters) =>
        db.Activity.Add(new ActivityEntry
        {
            Id = Guid.CreateVersion7(), OrderId = orderId, TripId = tripId, OccurredAt = at, RecordedAt = at.AddMinutes(1),
            ActorName = actor, ActorKind = actorKind, Code = code,
            Params = System.Text.Json.JsonSerializer.Serialize(Tms.Shared.Abstractions.Kernel.MessageDto.P(parameters)),
        });
}
