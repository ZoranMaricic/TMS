using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tms.Modules.Finance.Core;
using Tms.Shared.Abstractions.Auth;
using Tms.Shared.Abstractions.Exceptions;
using Tms.Shared.Abstractions.Kernel;
using Tms.Shared.Abstractions.Modules;

namespace Tms.Modules.Finance.Application;

/// <summary>
/// Monthly driver payroll: base pay + per diems for days abroad (from completed own trips) + overtime − deductions.
/// Rates come from <see cref="FinanceSettings"/> and must be confirmed by the accountant before approval.
/// </summary>
public sealed class PayrollService(IFinanceDb db, IModuleClient modules, ICurrentUser user, IClock clock)
{
    private static string S(decimal d) => InvoiceService.S(d);
    private static MoneyDto Rsd(decimal d) => MoneyDto.From(d, "RSD");

    public async Task<FinanceSettings> SettingsAsync(CancellationToken ct)
    {
        var s = await db.Settings.SingleOrDefaultAsync(ct);
        if (s is not null) return s;
        s = new FinanceSettings();
        db.Settings.Add(s);
        await db.SaveChangesAsync(ct);
        return s;
    }

    public async Task<PayrollSettingsDto> GetSettingsAsync(CancellationToken ct)
    {
        var s = await SettingsAsync(ct);
        return new PayrollSettingsDto(MoneyDto.From(s.PerDiemAbroadEur, "EUR"), s.EurRsdRate.ToString("0.0000", CultureInfo.InvariantCulture),
            s.PayrollRatesConfirmed, s.PayrollRatesConfirmedBy, s.Version);
    }

    public async Task<PayrollSettingsDto> SaveSettingsAsync(SavePayrollSettingsRequest req, CancellationToken ct)
    {
        var s = await SettingsAsync(ct);
        if (req.Version is { } v) db.SetOriginalVersion(s, v);
        var perDiem = Csv.Decimal(req.PerDiemAbroadEur);
        var rate = Csv.Decimal(req.EurRsdRate);
        if (perDiem is null or < 0) throw new ValidationException("invalid_amount", "Enter the per diem in EUR.").P("amount", req.PerDiemAbroadEur);
        if (rate is null or <= 0) throw new ValidationException("invalid_rate", "Enter the EUR/RSD rate.").P("rate", req.EurRsdRate);
        s.PerDiemAbroadEur = perDiem.Value; s.EurRsdRate = rate.Value;
        s.PayrollRatesConfirmed = req.ConfirmedByAccountant; s.PayrollRatesConfirmedBy = req.ConfirmedByAccountant ? user.Name : null;
        await db.SaveChangesAsync(ct);
        return await GetSettingsAsync(ct);
    }

    public async Task<PayrollEmployeeDto> GetEmployeeAsync(Guid driverId, CancellationToken ct)
    {
        var roster = await modules.SendAsync<FleetRosterResponse>("fleet/roster", new FleetRosterRequest(true), ct);
        var driver = roster.Drivers.SingleOrDefault(d => d.Id == driverId) ?? throw new NotFoundException("driver", driverId);
        var e = await db.PayrollEmployees.AsNoTracking().SingleOrDefaultAsync(x => x.DriverId == driverId, ct);
        return new PayrollEmployeeDto(driverId, driver.FullName, Rsd(e?.BasePay ?? 0), e?.BankAccount, e?.Version ?? 0);
    }

    public async Task<PayrollEmployeeDto> SaveEmployeeAsync(Guid driverId, SavePayrollEmployeeRequest req, CancellationToken ct)
    {
        var roster = await modules.SendAsync<FleetRosterResponse>("fleet/roster", new FleetRosterRequest(true), ct);
        if (roster.Drivers.All(d => d.Id != driverId)) throw new NotFoundException("driver", driverId);
        var money = req.BasePay.ToMoney();
        if (money.Currency != "RSD") throw new ValidationException("currency_mismatch", "Base pay is in RSD.").P("currency", money.Currency).P("otherCurrency", "RSD");
        if (money.Amount < 0) throw new ValidationException("invalid_amount", "Base pay cannot be negative.");
        var e = await db.PayrollEmployees.SingleOrDefaultAsync(x => x.DriverId == driverId, ct);
        if (e is null) { e = new PayrollEmployee { DriverId = driverId }; db.PayrollEmployees.Add(e); }
        e.BasePay = money.Amount; e.BankAccount = req.BankAccount;
        await db.SaveChangesAsync(ct);
        return await GetEmployeeAsync(driverId, ct);
    }

    private static (DateOnly From, DateOnly To) Range(string period)
    {
        if (!DateOnly.TryParseExact(period + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var from))
            throw new ValidationException("invalid_period", "Period is YYYY-MM.").P("period", period);
        return (from, from.AddMonths(1).AddDays(-1));
    }

    private static PayrollTotalsDto Totals(IReadOnlyCollection<PayrollLine> lines) => new(Rsd(lines.Sum(l => l.BasePay)),
        MoneyDto.From(lines.Sum(l => l.PerDiemEur), "EUR"), Rsd(lines.Sum(l => l.PerDiemRsd)), Rsd(lines.Sum(l => l.Overtime)),
        Rsd(lines.Sum(l => l.Deductions)), Rsd(lines.Sum(l => l.Total)), lines.Sum(l => l.DaysAbroad), lines.Count);

    private static PayrollLineDto ToDto(PayrollLine l) => new(l.Id, l.DriverId, l.DriverName, l.VehicleLabel, Rsd(l.BasePay), l.BasePayMissing,
        l.DaysAbroadComputed, l.DaysAbroad, l.DaysAbroadOverridden, MoneyDto.From(l.PerDiemEur, "EUR"), Rsd(l.PerDiemRsd), Rsd(l.Overtime),
        Rsd(l.Deductions), l.DeductionNote, l.DeductionConfirmed, l.OpenTrips, Rsd(l.Total));

    /// <summary>Warnings; blocking ones stop approval (params.blocking = "true").</summary>
    public static List<MessageDto> Warnings(PayrollRun run, FinanceSettings settings)
    {
        var w = new List<MessageDto>();
        if (run.Status != "draft") return w;
        if (!settings.PayrollRatesConfirmed)
            w.Add(MessageDto.Of("payroll_rates_unconfirmed", ("perDiem", MessageDto.Money(settings.PerDiemAbroadEur)), ("rate", settings.EurRsdRate), ("blocking", true)));
        foreach (var l in run.Lines.OrderBy(l => l.DriverName))
        {
            if (l.BasePayMissing) w.Add(MessageDto.Of("payroll_base_pay_missing", ("driver", l.DriverName), ("blocking", true)));
            if (l.Deductions > 0 && !l.DeductionConfirmed)
                w.Add(MessageDto.Of("payroll_deduction_unconfirmed", ("driver", l.DriverName), ("amount", MessageDto.Money(l.Deductions)), ("note", l.DeductionNote),
                    ("blocking", true)));
            if (l.OpenTrips.Count > 0)
                w.Add(MessageDto.Of("payroll_open_trips", ("driver", l.DriverName), ("trips", l.OpenTrips), ("blocking", false)));
            if (l.DaysAbroadOverridden && l.DaysAbroad != l.DaysAbroadComputed)
                w.Add(MessageDto.Of("payroll_days_adjusted", ("driver", l.DriverName), ("computed", l.DaysAbroadComputed), ("days", l.DaysAbroad), ("blocking", false)));
        }
        return w;
    }

    private async Task<PayrollRun> LoadAsync(Guid id, CancellationToken ct) =>
        await db.PayrollRuns.Include(r => r.Lines).SingleOrDefaultAsync(r => r.Id == id, ct) ?? throw new NotFoundException("payrollRun", id);

    public async Task<PayrollRunDto> GetAsync(Guid id, CancellationToken ct)
    {
        var run = await LoadAsync(id, ct);
        var settings = await SettingsAsync(ct);
        var warnings = Warnings(run, settings);
        return new PayrollRunDto(run.Id, run.Number, run.Period, run.Status, run.DueDate, run.ApprovedAt, run.ApprovedBy, run.PaidAt,
            MoneyDto.From(run.PerDiemAbroadEur, "EUR"), run.EurRsdRate.ToString("0.0000", CultureInfo.InvariantCulture),
            run.Lines.OrderBy(l => l.DriverName).Select(ToDto).ToList(), Totals(run.Lines), warnings, settings.PayrollRatesConfirmed,
            run.Status == "draft" && warnings.All(x => x.Params.GetValueOrDefault("blocking") != "true"), run.Version);
    }

    public async Task<IReadOnlyList<PayrollRunListItemDto>> ListAsync(CancellationToken ct) =>
        (await db.PayrollRuns.AsNoTracking().Include(r => r.Lines).OrderByDescending(r => r.Period).ToListAsync(ct))
        .Select(r => new PayrollRunListItemDto(r.Id, r.Number, r.Period, r.Status, r.DueDate, Totals(r.Lines), r.ApprovedAt, r.PaidAt)).ToList();

    public async Task<PayrollRunDto> CreateAsync(CreatePayrollRunRequest req, CancellationToken ct)
    {
        var (from, _) = Range(req.Period);
        var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        if (from > today) throw new ValidationException("payroll_period_in_future", "The period has not started yet.").P("period", req.Period);
        if (await db.PayrollRuns.AnyAsync(r => r.Period == req.Period, ct))
            throw new ConflictException("payroll_exists", $"Payroll for {req.Period} already exists.").P("period", req.Period);
        var settings = await SettingsAsync(ct);
        var run = new PayrollRun
        {
            Id = Ids.New(), Period = req.Period, DueDate = from.AddMonths(1).AddDays(9), CreatedAt = clock.UtcNow,
            PerDiemAbroadEur = settings.PerDiemAbroadEur, EurRsdRate = settings.EurRsdRate,
        };
        db.PayrollRuns.Add(run);
        await FillAsync(run, settings, ct);
        await db.SaveChangesAsync(ct);
        return await GetAsync(run.Id, ct);
    }

    /// <summary>(Re)computes the lines from Fleet drivers, payroll employees and Transport trips; manual values are kept.</summary>
    private async Task FillAsync(PayrollRun run, FinanceSettings settings, CancellationToken ct)
    {
        var (from, to) = Range(run.Period);
        var roster = await modules.SendAsync<FleetRosterResponse>("fleet/roster", new FleetRosterRequest(false), ct);
        var days = (await modules.SendAsync<IReadOnlyList<DriverDaysAbroadItem>>("transport/drivers/days-abroad", new DriverDaysAbroadRequest(from, to), ct))
            .ToDictionary(d => d.DriverId);
        var employees = await db.PayrollEmployees.AsNoTracking().ToDictionaryAsync(e => e.DriverId, ct);
        run.PerDiemAbroadEur = settings.PerDiemAbroadEur; run.EurRsdRate = settings.EurRsdRate;
        foreach (var d in roster.Drivers)
        {
            var line = run.Lines.SingleOrDefault(l => l.DriverId == d.Id);
            if (line is null)
            {
                line = new PayrollLine { Id = Ids.New(), RunId = run.Id, DriverId = d.Id };
                run.Lines.Add(line);
                db.PayrollLines.Add(line);
            }
            var info = days.GetValueOrDefault(d.Id);
            var e = employees.GetValueOrDefault(d.Id);
            line.DriverName = d.FullName; line.VehicleLabel = info?.VehicleLabel ?? line.VehicleLabel;
            line.BasePay = e?.BasePay ?? 0; line.BasePayMissing = e is null || e.BasePay <= 0; line.BankAccount = e?.BankAccount;
            line.DaysAbroadComputed = info?.DaysAbroad ?? 0;
            if (!line.DaysAbroadOverridden) line.DaysAbroad = line.DaysAbroadComputed;
            line.OpenTrips = info?.OpenTrips.ToList() ?? [];
            line.Recompute(settings.PerDiemAbroadEur, settings.EurRsdRate);
        }
    }

    private static void EnsureDraft(PayrollRun run)
    {
        if (run.Status != "draft") throw new ConflictException("payroll_not_draft", $"Payroll {run.Period} is {run.Status}.").P("period", run.Period).P("status", run.Status);
    }

    public async Task<PayrollRunDto> RecalculateAsync(Guid id, CancellationToken ct)
    {
        var run = await LoadAsync(id, ct);
        EnsureDraft(run);
        await FillAsync(run, await SettingsAsync(ct), ct);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<PayrollRunDto> UpdateLineAsync(Guid id, Guid lineId, UpdatePayrollLineRequest req, CancellationToken ct)
    {
        var run = await LoadAsync(id, ct);
        EnsureDraft(run);
        var line = run.Lines.SingleOrDefault(l => l.Id == lineId) ?? throw new NotFoundException("payrollLine", lineId);
        var overtime = Csv.Decimal(req.Overtime) ?? throw new ValidationException("invalid_amount", "Invalid overtime amount.").P("amount", req.Overtime);
        var deductions = Csv.Decimal(req.Deductions) ?? throw new ValidationException("invalid_amount", "Invalid deduction amount.").P("amount", req.Deductions);
        var (from, to) = Range(run.Period);
        if (req.DaysAbroad < 0 || req.DaysAbroad > to.Day) throw new ValidationException("invalid_days", "Days abroad are out of range.").P("days", req.DaysAbroad);
        if (overtime < 0 || deductions < 0) throw new ValidationException("invalid_amount", "Amounts cannot be negative.");
        if (deductions > 0 && string.IsNullOrWhiteSpace(req.DeductionNote)) throw new ValidationException("reason_required", "Enter the reason for the deduction.");
        line.DaysAbroad = req.DaysAbroad; line.DaysAbroadOverridden = req.DaysAbroad != line.DaysAbroadComputed;
        line.Overtime = overtime; line.Deductions = deductions; line.DeductionNote = deductions > 0 ? req.DeductionNote : null;
        line.DeductionConfirmed = deductions == 0 || req.DeductionConfirmed;
        line.Recompute(run.PerDiemAbroadEur, run.EurRsdRate);
        _ = from;
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<PayrollRunDto> ApproveAsync(Guid id, CancellationToken ct)
    {
        var run = await LoadAsync(id, ct);
        EnsureDraft(run);
        var blocking = Warnings(run, await SettingsAsync(ct)).Where(w => w.Params.GetValueOrDefault("blocking") == "true").ToList();
        if (blocking.Count > 0)
            throw new ValidationException("payroll_has_blocking_warnings", "Resolve the warnings before approving.")
                .P("warnings", blocking.Select(b => b.Code).Distinct()).With("warnings", blocking);
        run.Status = "approved"; run.ApprovedAt = clock.UtcNow; run.ApprovedBy = user.Name;
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<PayrollRunDto> MarkPaidAsync(Guid id, CancellationToken ct)
    {
        var run = await LoadAsync(id, ct);
        if (run.Status != "approved") throw new ConflictException("payroll_not_approved", "Approve the payroll first.").P("period", run.Period);
        run.Status = "paid"; run.PaidAt = clock.UtcNow;
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    /// <summary>CSV for the accountant (one row per driver, amounts in RSD; per diems also in EUR).</summary>
    public async Task<FileResult> ExportAsync(Guid id, CancellationToken ct)
    {
        var run = await LoadAsync(id, ct);
        var content = Csv.Write(
            ["period", "driver", "vehicle", "basePay", "daysAbroad", "perDiemEur", "perDiemRsd", "eurRsdRate", "overtime", "deductions", "deductionNote", "total", "bankAccount"],
            run.Lines.OrderBy(l => l.DriverName).Select(l => new object?[]
            {
                run.Period, l.DriverName, l.VehicleLabel, l.BasePay, l.DaysAbroad, l.PerDiemEur, l.PerDiemRsd, run.EurRsdRate.ToString("0.0000", CultureInfo.InvariantCulture),
                l.Overtime, l.Deductions, l.DeductionNote, l.Total, l.BankAccount,
            }));
        return new FileResult(content, "text/csv; charset=utf-8", $"payroll-{run.Period}.csv");
    }

    /// <summary>
    /// Bulk payment order (CSV, one order per driver): payer account (main RSD account), recipient, recipient account, amount,
    /// payment code 240 (salaries), purpose, reference model 97 with the period. Import it into e-banking as a group order.
    /// </summary>
    public async Task<FileResult> PaymentOrderAsync(Guid id, CancellationToken ct)
    {
        var run = await LoadAsync(id, ct);
        if (run.Status == "draft") throw new ConflictException("payroll_not_approved", "Approve the payroll first.").P("period", run.Period);
        var payer = await db.BankAccounts.AsNoTracking().Where(a => a.Currency == "RSD").OrderByDescending(a => a.IsMain).FirstOrDefaultAsync(ct)
                    ?? throw new ValidationException("bank_account_missing", "Add the company's RSD bank account first.");
        var missing = run.Lines.Where(l => l.Total > 0 && string.IsNullOrWhiteSpace(l.BankAccount)).Select(l => l.DriverName).ToList();
        if (missing.Count > 0) throw new ValidationException("payroll_bank_account_missing", "Some drivers have no bank account.").P("drivers", missing);
        var content = Csv.Write(["payerAccount", "recipient", "recipientAccount", "amount", "currency", "paymentCode", "purpose", "referenceModel", "reference", "date"],
            run.Lines.Where(l => l.Total > 0).OrderBy(l => l.DriverName).Select(l => new object?[]
            {
                payer.Number, l.DriverName, l.BankAccount, l.Total, "RSD", "240", $"Zarada {run.Period[5..]}/{run.Period[..4]}", "97",
                $"{run.Period.Replace("-", "")}", run.DueDate,
            }));
        return new FileResult(content, "text/csv; charset=utf-8", $"payment-order-{run.Period}.csv");
    }
}
