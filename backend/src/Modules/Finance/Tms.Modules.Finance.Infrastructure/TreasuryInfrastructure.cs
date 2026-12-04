using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tms.Modules.Finance.Application;
using Tms.Modules.Finance.Core;
using Tms.Shared.Abstractions.Data;
using Tms.Shared.Infrastructure.Tenancy;
using static Tms.Shared.Infrastructure.Seed.Demo;

namespace Tms.Modules.Finance.Infrastructure;

internal static class TreasuryModel
{
    public static void Configure(ModelBuilder b)
    {
        b.Entity<FinanceSettings>(e =>
        {
            e.ToTable("settings");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.EurRsdRate).HasPrecision(18, 4);
            e.Property(x => x.Version).IsRowVersion();
        });
        b.Entity<BankAccount>(e =>
        {
            e.ToTable("bank_accounts");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.Number).IsUnique();
            e.Property(x => x.Currency).HasMaxLength(3);
            e.Property(x => x.Version).IsRowVersion();
        });
        b.Entity<BankStatement>(e =>
        {
            e.ToTable("bank_statements");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.AccountId);
            e.Property(x => x.Format).HasMaxLength(20);
        });
        b.Entity<BankTransaction>(e =>
        {
            e.ToTable("bank_transactions");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.AccountId, x.ExternalId }).IsUnique();
            e.HasIndex(x => x.Status);
            e.Property(x => x.Currency).HasMaxLength(3);
            e.Property(x => x.Status).HasMaxLength(20);
            e.Property(x => x.MatchedKind).HasMaxLength(20);
            e.Property(x => x.CostTypeCode).HasMaxLength(20);
            e.Property(x => x.ExternalId).HasMaxLength(100);
            e.Property(x => x.Version).IsRowVersion();
        });
        b.Entity<PayrollEmployee>(e =>
        {
            e.ToTable("payroll_employees");
            e.HasKey(x => x.DriverId);
            e.Property(x => x.DriverId).ValueGeneratedNever();
            e.Property(x => x.Version).IsRowVersion();
        });
        b.Entity<PayrollRun>(e =>
        {
            e.ToTable("payroll_runs");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.Period).IsUnique();
            e.Property(x => x.Period).HasMaxLength(7);
            e.Property(x => x.Status).HasMaxLength(20);
            e.Property(x => x.EurRsdRate).HasPrecision(18, 4);
            e.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.RunId).OnDelete(DeleteBehavior.Cascade);
            e.Ignore(x => x.Number);
            e.Ignore(x => x.Total);
            e.Property(x => x.Version).IsRowVersion();
        });
        b.Entity<PayrollLine>(e =>
        {
            e.ToTable("payroll_lines");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.RunId, x.DriverId }).IsUnique();
        });
        b.Entity<CardTransaction>(e =>
        {
            e.ToTable("card_transactions");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.ExternalId).IsUnique();
            e.HasIndex(x => new { x.Country, x.Date });
            e.HasIndex(x => x.RefundRequestId);
            e.Property(x => x.Country).HasMaxLength(2);
            e.Property(x => x.Category).HasMaxLength(20);
            e.Property(x => x.Currency).HasMaxLength(3);
            e.Property(x => x.Liters).HasPrecision(18, 2);
            e.Property(x => x.VatRate).HasPrecision(5, 2);
            e.Property(x => x.ExternalId).HasMaxLength(100);
        });
        b.Entity<VatRefundRequest>(e =>
        {
            e.ToTable("vat_refund_requests");
            e.HasKey(x => x.Id);
            e.Property(x => x.Country).HasMaxLength(2);
            e.Property(x => x.Status).HasMaxLength(20);
            e.Property(x => x.VatRate).HasPrecision(5, 2);
            e.Property(x => x.Version).IsRowVersion();
        });
        b.Entity<ExciseClaim>(e =>
        {
            e.ToTable("excise_claims");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.Year, x.Quarter }).IsUnique();
            e.Property(x => x.Status).HasMaxLength(20);
            e.Property(x => x.Rate).HasPrecision(18, 4);
            e.Property(x => x.Snapshot).HasColumnType("jsonb");
            e.Property(x => x.Version).IsRowVersion();
        });
    }
}

/// <summary>Demo banks, payroll (previous month draft, the month before paid), VAT refund requests and excise quarters, relative to the seeding day.</summary>
public sealed class TreasurySeeder : ITenantSeeder
{
    public int Order => 55;

    public static readonly Guid AccountRsd = Guid.Parse("01937a00-0000-7000-8000-000000004001");
    public static readonly Guid AccountEur = Guid.Parse("01937a00-0000-7000-8000-000000004002");

    public async Task SeedAsync(IServiceProvider services, CancellationToken ct)
    {
        var db = services.GetRequiredService<FinanceDbContext>();
        if (await db.BankAccounts.AnyAsync(ct)) return;
        await services.GetRequiredService<IUnitOfWork>().ExecuteAsync(async () =>
        {
            await SeedPayrollAsync(db, services.GetRequiredService<PayrollService>(), ct);
            SeedCards(db);
            SeedExciseClaims(db);
            await db.SaveChangesAsync(ct);
            SeedBanks(db);
            await db.SaveChangesAsync(ct);
            var y = PrevQuarter().From.Year;
            db.EnlistInSharedTransaction();
            await db.Database.ExecuteSqlRawAsync($"""
                INSERT INTO finance.number_series (series, year, next_value) VALUES ('PV-HU', {y}, 3), ('PV-HR', {y}, 2), ('PV-AT', {y}, 2), ('PV-SI', {y}, 2)
                ON CONFLICT (series, year) DO UPDATE SET next_value = EXCLUDED.next_value
                """, ct);
        }, ct);
    }

    // ---------------- Payroll ----------------
    private static async Task SeedPayrollAsync(FinanceDbContext db, PayrollService payroll, CancellationToken ct)
    {
        foreach (var d in PayrollDrivers) db.PayrollEmployees.Add(new PayrollEmployee { DriverId = d.Id, BasePay = d.BasePay, BankAccount = d.BankAccount });
        db.PayrollEmployees.Add(new PayrollEmployee { DriverId = DriverPetrovic, BasePay = 92000m, BankAccount = "160-0000000201007-77" });
        db.PayrollEmployees.Add(new PayrollEmployee { DriverId = DriverNikolic, BasePay = 90000m, BankAccount = "160-0000000201008-88" });
        await db.SaveChangesAsync(ct);
        var settings = await db.Settings.SingleAsync(ct);

        // Month before last: paid, values as approved then.
        var prev = LastMonth.AddMonths(-1);
        var october = new PayrollRun
        {
            Id = Guid.CreateVersion7(), Period = prev.ToString("yyyy-MM"), Status = "paid", DueDate = prev.AddMonths(1).AddDays(9),
            PerDiemAbroadEur = settings.PerDiemAbroadEur, EurRsdRate = settings.EurRsdRate, CreatedAt = Local(prev.AddMonths(1).AddDays(2), 9),
            ApprovedAt = Local(prev.AddMonths(1).AddDays(7), 14), ApprovedBy = "Jelena Ilić", PaidAt = Local(prev.AddMonths(1).AddDays(13), 10),
        };
        void Line(PayrollRun run, Guid driverId, string name, string? vehicle, decimal basePay, string account, int days, decimal overtime, decimal deduction,
            string? note, bool confirmed)
        {
            var l = new PayrollLine
            {
                Id = Guid.CreateVersion7(), RunId = run.Id, DriverId = driverId, DriverName = name, VehicleLabel = vehicle, BasePay = basePay, BankAccount = account,
                DaysAbroadComputed = days, DaysAbroad = days, Overtime = overtime, Deductions = deduction, DeductionNote = note, DeductionConfirmed = confirmed,
            };
            l.Recompute(run.PerDiemAbroadEur, run.EurRsdRate);
            run.Lines.Add(l);
        }
        foreach (var d in PayrollDrivers)
            Line(october, d.Id, d.FullName, PayrollVehicles.Single(v => v.Id == d.VehicleId).Registration, d.BasePay, d.BankAccount, d.DaysAbroadPrevMonth,
                d.OvertimePrevMonth, 0, null, true);
        Line(october, DriverPetrovic, "Miloš Petrović", "BG-123-AA", 92000m, "160-0000000201007-77", 6, 3200m, 0, null, true);
        Line(october, DriverNikolic, "Dragan Nikolić", "NS-456-BB", 90000m, "160-0000000201008-88", 4, 0, 0, null, true);
        db.PayrollRuns.Add(october);
        await db.SaveChangesAsync(ct);

        // Last month: draft computed from trips; overtime and one unconfirmed deduction entered by the accountant.
        var created = await payroll.CreateAsync(new CreatePayrollRunRequest(LastMonth.ToString("yyyy-MM")), ct);
        var run = await db.PayrollRuns.Include(r => r.Lines).SingleAsync(r => r.Id == created.Id, ct);
        foreach (var l in run.Lines)
        {
            var d = PayrollDrivers.SingleOrDefault(x => x.Id == l.DriverId);
            if (d is null) continue;
            l.Overtime = d.OvertimeLastMonth;
            l.VehicleLabel ??= PayrollVehicles.Single(v => v.Id == d.VehicleId).Registration;
            if (d.DeductionLastMonth > 0) { l.Deductions = d.DeductionLastMonth; l.DeductionNote = d.DeductionNote; l.DeductionConfirmed = false; }
            l.Recompute(run.PerDiemAbroadEur, run.EurRsdRate);
        }
        await db.SaveChangesAsync(ct);
    }

    // ---------------- Cards: VAT refund receipts and domestic fuel ----------------
    private static (DateOnly From, DateOnly To) PrevQuarter()
    {
        var q = (Today.Month - 1) / 3;              // 0-based current quarter
        var from = new DateOnly(Today.Year, q * 3 + 1, 1).AddMonths(-3);
        return (from, from.AddMonths(3).AddDays(-1));
    }

    private static (DateOnly From, DateOnly To) CurrentQuarter()
    {
        var from = new DateOnly(Today.Year, (Today.Month - 1) / 3 * 3 + 1, 1);
        return (from, from.AddMonths(3).AddDays(-1));
    }

    /// <summary>The first half-year that has fully ended before the previous quarter's end.</summary>
    private static (DateOnly From, DateOnly To) HalfYear()
    {
        var pq = PrevQuarter();
        var year = pq.From.Month >= 7 ? pq.From.Year : pq.From.Year - 1;
        return (new DateOnly(year, 1, 1), new DateOnly(year, 6, 30));
    }

    private static CardTransaction Card(DateOnly date, string provider, string country, string description, string category, string vehicle, decimal? liters,
        decimal gross, decimal rate, string currency, bool plate = true)
    {
        var t = new CardTransaction
        {
            Id = Guid.CreateVersion7(), Provider = provider, Date = date, Country = country, Description = description, Category = category, VehicleLabel = vehicle,
            Liters = liters, Gross = gross, VatRate = rate, Vat = rate > 0 ? decimal.Round(gross * rate / (100m + rate), 2) : 0m, Currency = currency,
            PlateOnReceipt = plate, ImportedAt = DateTimeOffset.UtcNow,
        };
        t.ExternalId = CardTransactionService.Hash(t);
        return t;
    }

    private static void SeedCards(FinanceDbContext db)
    {
        var pq = PrevQuarter();
        var h1 = HalfYear();
        DateOnly InQ(int designMonth, int day) => pq.From.AddMonths(designMonth - 7).AddDays(day - 1);
        DateOnly InH(int designMonth, int day) => h1.From.AddMonths(designMonth - 1).AddDays(day - 1);
        string Num(string cc, int n, DateOnly to) => $"PV-{to.Year % 100:D2}-{cc}{n}";

        VatRefundRequest Req(string cc, int n, (DateOnly From, DateOnly To) p, string status) => new()
        {
            Id = Guid.CreateVersion7(), Number = Num(cc, n, p.To), Country = cc, PeriodFrom = p.From, PeriodTo = p.To, VatRate = VatRefundService.Rates[cc],
            Status = status, Deadline = VatRefundService.DeadlineFor(p.To), CreatedAt = Local(p.To.AddDays(10), 9),
        };
        void Lines(VatRefundRequest r, params (DateOnly Date, string Provider, string Description, string Category, string Vehicle, decimal? Liters, decimal Gross)[] lines)
        {
            foreach (var l in lines)
            {
                var t = Card(l.Date, l.Provider, r.Country, l.Description, l.Category, l.Vehicle, l.Liters, l.Gross, r.VatRate, "EUR");
                t.RefundRequestId = r.Id;
                db.CardTransactions.Add(t);
            }
        }

        var hu2 = Req("HU", 2, pq, "draft");
        hu2.MissingNote = "Za račun servisa nedostaje original sa PIB-om firme.";
        Lines(hu2, (InQ(7, 8), "DKV", "Gorivo · Segedin", "fuel", "NS-042-AT", 380m, 612.40m), (InQ(7, 22), "HU-GO", "Putarina (HU-GO) · e-matrica", "toll", "KG-712-PR", null, 188.00m),
            (InQ(8, 5), "DKV", "Gorivo · Kečkemet", "fuel", "NS-042-AT", 432m, 701.90m), (InQ(8, 19), "DKV", "Gorivo · Budimpešta", "fuel", "ŠA-330-KM", 405m, 655.30m),
            (InQ(9, 9), "Servis Segedin", "Servis kočnica · Segedin", "service", "KG-712-PR", null, 940.00m),
            (InQ(9, 23), "HU-GO", "Putarina (HU-GO) · e-matrica", "toll", "NS-042-AT", null, 214.50m));
        var hr1 = Req("HR", 1, h1, "submitted");
        hr1.SubmittedAt = Local(D(2026, 8, 28), 11);
        Lines(hr1, (InH(2, 11), "DKV", "Gorivo · Županja", "fuel", "ČA-214-TR", 320m, 488.20m), (InH(3, 30), "ENC", "Putarina · ENC", "toll", "ČA-214-TR", null, 132.60m),
            (InH(5, 14), "DKV", "Gorivo · Lipovac", "fuel", "KG-712-PR", 350m, 534.90m), (InH(6, 2), "ENC", "Putarina · ENC", "toll", "KG-712-PR", null, 118.40m));
        var at1 = Req("AT", 1, h1, "approved");
        at1.SubmittedAt = Local(D(2026, 7, 15), 10); at1.DecidedAt = Local(D(2026, 10, 21), 12);
        Lines(at1, (InH(1, 19), "DKV", "Gorivo · Nickelsdorf", "fuel", "KG-712-PR", 430m, 702.00m), (InH(3, 4), "GO-Box", "Putarina · GO-Box", "toll", "KG-712-PR", null, 410.50m),
            (InH(4, 27), "DKV", "Gorivo · Beč", "fuel", "NS-042-AT", 400m, 655.00m), (InH(6, 16), "GO-Box", "Putarina · GO-Box", "toll", "NS-042-AT", null, 388.20m));
        at1.ApprovedVat = new[] { 702.00m, 410.50m, 655.00m, 388.20m }.Sum(g => decimal.Round(g * 20m / 120m, 2));
        var si1 = Req("SI", 1, h1, "paid");
        si1.SubmittedAt = Local(D(2026, 7, 10), 10); si1.DecidedAt = Local(D(2026, 9, 30), 12); si1.PaidAt = Local(D(2026, 10, 14), 9);
        Lines(si1, (InH(2, 25), "DKV", "Gorivo · Obrežje", "fuel", "ČA-214-TR", 330m, 512.00m), (InH(5, 7), "DarsGo", "Putarina · DarsGo", "toll", "ČA-214-TR", null, 296.40m));
        si1.ApprovedVat = new[] { 512.00m, 296.40m }.Sum(g => decimal.Round(g * 22m / 122m, 2));
        var hu1 = Req("HU", 1, h1, "rejected");
        hu1.SubmittedAt = Local(D(2026, 7, 2), 10); hu1.DecidedAt = Local(D(2026, 10, 8), 12);
        hu1.RejectionReason = "Račun za parking nije na ime firme.";
        hu1.AppealDeadline = DateOnly.FromDateTime(hu1.DecidedAt.Value.UtcDateTime).AddDays(VatRefundService.AppealDays);
        Lines(hu1, (InH(3, 12), "MOL", "Gorivo · Röszke", "fuel", "NS-042-AT", 365m, 590.00m), (InH(4, 18), "Parking", "Parking · Budimpešta", "parking", "NS-042-AT", null, 42.00m));
        db.VatRefunds.AddRange(hu2, hr1, at1, si1, hu1);

        // Receipts not yet in any request (HR, previous quarter) — "add receipts from cards" picks them up.
        db.CardTransactions.Add(Card(InQ(8, 12), "DKV", "HR", "Gorivo · Lipovac", "fuel", "ČA-214-TR", 310m, 501.20m, 25m, "EUR"));
        db.CardTransactions.Add(Card(InQ(9, 3), "ENC", "HR", "Putarina · ENC", "toll", "ČA-214-TR", null, 126.80m, 25m, "EUR"));

        // Domestic diesel of the current quarter (excise refund): litres and receipt counts per vehicle; some receipts lack the plate.
        var cq = CurrentQuarter();
        var last = Today.AddDays(-1) < cq.From ? cq.From : Today.AddDays(-1);
        var span = Math.Max(last.DayNumber - cq.From.DayNumber, 0);
        (string Vehicle, decimal Liters, int Receipts, int NoPlate)[] rows =
        [
            ("NS-042-AT", 7420m, 31, 0), ("ČA-214-TR", 6980m, 28, 2), ("KG-712-PR", 8105m, 33, 0), ("ŠA-330-KM", 7790m, 30, 0),
            ("BG-1452-MT", 2210m, 14, 0), ("BG-245-ML", 1880m, 12, 1),
        ];
        string[] stations = ["NIS Petrol · Beograd", "OMV · Novi Sad", "Lukoil · Niš", "NIS Petrol · Subotica", "MOL · Čačak"];
        foreach (var (vehicle, liters, receipts, noPlate) in rows)
        {
            var avg = decimal.Round(liters / receipts, 2);
            for (var i = 0; i < receipts; i++)
            {
                var l = i == receipts - 1 ? liters - avg * (receipts - 1) : avg;
                var day = cq.From.AddDays(span == 0 ? 0 : i * span / Math.Max(receipts - 1, 1));
                var station = stations[(i + vehicle.Length) % stations.Length];
                db.CardTransactions.Add(Card(day, station.Split(' ')[0], "RS", $"Evrodizel · {station}", "fuel", vehicle, l, decimal.Round(l * 205.9m, 2), 20m, "RSD",
                    plate: i >= noPlate));
            }
        }
    }

    // ---------------- Excise: previous quarter submitted, the one before paid ----------------
    private static void SeedExciseClaims(FinanceDbContext db)
    {
        var pq = PrevQuarter();
        var ppq = (From: pq.From.AddMonths(-3), To: pq.From.AddDays(-1));
        (string Reg, string Type, decimal Liters, int Receipts)[] q3 =
        [
            ("NS-042-AT", "Tegljač MAN TGX", 10230m, 41), ("ČA-214-TR", "Tegljač Scania R450", 9870m, 39), ("KG-712-PR", "Tegljač Volvo FH", 11420m, 44),
            ("ŠA-330-KM", "Tegljač Mercedes Actros", 10650m, 42), ("BG-1452-MT", "Solo DAF LF", 3120m, 19), ("BG-245-ML", "Solo Iveco Eurocargo", 2760m, 17),
        ];
        (string Reg, string Type, decimal Liters, int Receipts)[] q2 =
        [
            ("NS-042-AT", "Tegljač MAN TGX", 9980m, 40), ("ČA-214-TR", "Tegljač Scania R450", 10110m, 40), ("KG-712-PR", "Tegljač Volvo FH", 10890m, 43),
            ("ŠA-330-KM", "Tegljač Mercedes Actros", 9720m, 38), ("BG-1452-MT", "Solo DAF LF", 2980m, 18), ("BG-245-ML", "Solo Iveco Eurocargo", 2640m, 16),
        ];
        string Snapshot((string Reg, string Type, decimal Liters, int Receipts)[] rows, decimal rate) => JsonSerializer.Serialize(rows.Select(r =>
        {
            var v = PayrollVehicles.Single(x => x.Registration == r.Reg);
            return new
            {
                vehicleId = (Guid?)v.Id, label = r.Reg, typeDescription = r.Type, category = v.Category, liters = r.Liters, receipts = r.Receipts,
                eligibleLiters = r.Liters, amount = decimal.Round(r.Liters * rate, 2), warnings = Array.Empty<object>(),
            };
        }));
        decimal Total((string Reg, string Type, decimal Liters, int Receipts)[] rows, decimal rate) => rows.Sum(r => decimal.Round(r.Liters * rate, 2));
        db.ExciseClaims.Add(new ExciseClaim
        {
            Id = Guid.CreateVersion7(), Year = pq.From.Year, Quarter = (pq.From.Month - 1) / 3 + 1, Status = "submitted", Rate = 11.25m,
            MileageRecords = true, SpecificationSigned = true, SubmittedAt = Local(pq.To.AddDays(22), 10), Snapshot = Snapshot(q3, 11.25m),
        });
        db.ExciseClaims.Add(new ExciseClaim
        {
            Id = Guid.CreateVersion7(), Year = ppq.From.Year, Quarter = (ppq.From.Month - 1) / 3 + 1, Status = "paid", Rate = 11.10m,
            MileageRecords = true, SpecificationSigned = true, SubmittedAt = Local(ppq.To.AddDays(18), 10), DecidedAt = Local(ppq.To.AddDays(60), 12),
            ApprovedAmount = Total(q2, 11.10m), PaidAt = Local(ppq.To.AddDays(74), 9), Snapshot = Snapshot(q2, 11.10m),
        });
    }

    // ---------------- Banks ----------------
    private static void SeedBanks(FinanceDbContext db)
    {
        var day = Today.AddDays(-1);
        db.BankAccounts.Add(new BankAccount
        {
            Id = AccountRsd, BankName = "Banca Intesa", Currency = "RSD", Number = "160-0000000012345-67", IsMain = true, Balance = 4812430.55m,
            LastStatementNumber = "214", LastStatementDate = day, CreatedAt = Local(Today.AddDays(-400), 9),
        });
        db.BankAccounts.Add(new BankAccount
        {
            Id = AccountEur, BankName = "Banca Intesa", Currency = "EUR", Number = "RS35160000000123456789", IsMain = true, Balance = 86240.18m,
            LastStatementNumber = "98", LastStatementDate = day, CreatedAt = Local(Today.AddDays(-400), 9),
        });
        var sRsd = new BankStatement
        {
            Id = Guid.CreateVersion7(), AccountId = AccountRsd, Number = "214", Date = day, Format = "camt053", FileName = "izvod-214.xml", ClosingBalance = 4812430.55m,
            Lines = 4, ImportedAt = Local(Today, 8), ImportedBy = "Jelena Ilić",
        };
        var sEur = new BankStatement
        {
            Id = Guid.CreateVersion7(), AccountId = AccountEur, Number = "98", Date = day, Format = "camt053", FileName = "izvod-98.xml", ClosingBalance = 86240.18m,
            Lines = 4, ImportedAt = Local(Today, 8), ImportedBy = "Jelena Ilić",
        };
        db.BankStatements.AddRange(sRsd, sEur);
        var payrollRun = db.PayrollRuns.Local.Single(r => r.Status == "paid");
        var n = 0;
        BankTransaction Tx(BankStatement s, string currency, int daysAgo, string who, string? account, string? reference, decimal amount)
        {
            n++;
            var t = new BankTransaction
            {
                Id = Guid.CreateVersion7(), AccountId = s.AccountId, StatementId = s.Id, Date = Today.AddDays(-daysAgo), CounterpartyName = who,
                CounterpartyAccount = account, Reference = reference, Amount = amount, Currency = currency, ExternalId = $"DEMO-{n:D4}",
            };
            db.BankTransactions.Add(t);
            return t;
        }
        // EUR: two exact invoice payments, one partial without a reference, one carrier payment already booked.
        Tx(sEur, "EUR", 1, "Beta Trade d.o.o.", "RS35325000000011122233", "97 F-2026-0101", 900m);
        Tx(sEur, "EUR", 1, "Klijent Alfa d.o.o.", "RS35160000000044455566", "F-2026-0098 ostatak", 620m);
        Tx(sEur, "EUR", 2, "Gama Logistik d.o.o.", "RS35205000000077788899", "uplata po fakturi", 400m);
        var carrier = Tx(sEur, "EUR", 2, "Petrović Trans d.o.o.", "RS35160000000099911122", "UF-26-0388", -1050m);
        carrier.Status = "recordedAsCost"; carrier.MatchedKind = "cost"; carrier.CostTypeCode = "T04"; carrier.CostDescription = "Petrović Trans d.o.o. · UF-26-0388";
        carrier.DecidedAt = Local(Today, 9); carrier.DecidedBy = "Jelena Ilić";
        // RSD: fuel card bill (no invoice yet), unknown incoming payment, last month's salaries (matched with the payroll).
        Tx(sRsd, "RSD", 2, "NIS a.d. · kartica", "205-0000000000123-45", "zbirni obračun 11/1", -284120.40m);
        Tx(sRsd, "RSD", 3, "Šumadija Pak d.o.o.", "170-0000000033344-55", "97 0412-26", 96500m);
        var salaries = Tx(sRsd, "RSD", 4, "Plate · zbirni nalog", null, $"plata {payrollRun.Period[5..]}/{payrollRun.Period[..4]}", -payrollRun.Total);
        salaries.Status = "matched"; salaries.MatchedKind = "payroll"; salaries.MatchedId = payrollRun.Id; salaries.MatchedNumber = payrollRun.Number;
        salaries.DecidedAt = payrollRun.PaidAt; salaries.DecidedBy = "Jelena Ilić";
        Tx(sRsd, "RSD", 4, "Telekom Srbija a.d.", "160-0000000000555-66", "račun 11-2026", -18450m);
    }
}
