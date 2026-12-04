using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tms.Modules.Finance.Core;
using Tms.Shared.Abstractions.Auth;
using Tms.Shared.Abstractions.Exceptions;
using Tms.Shared.Abstractions.Kernel;
using Tms.Shared.Abstractions.Modules;

namespace Tms.Modules.Finance.Application;

/// <summary>Fuel/toll card transactions (DKV, NIS, OMV … CSV exports): the source of VAT refund receipts and excise refund litres.</summary>
public sealed class CardTransactionService(IFinanceDb db, IClock clock)
{
    public static readonly string[] Categories = ["fuel", "toll", "service", "parking", "other"];

    public static CardTransactionDto ToDto(CardTransaction t) => new(t.Id, t.Provider, t.Date, t.Country, t.Description, t.Category, t.VehicleLabel,
        t.Liters, MoneyDto.From(t.Gross, t.Currency), MoneyDto.From(t.Vat, t.Currency), t.VatRate, t.PlateOnReceipt, t.RefundRequestId);

    public async Task<IReadOnlyList<CardTransactionDto>> ListAsync(string? country, DateOnly? from, DateOnly? to, bool? unassigned, CancellationToken ct)
    {
        var q = db.CardTransactions.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(country)) q = q.Where(t => t.Country == country.ToUpper());
        if (from is not null) q = q.Where(t => t.Date >= from);
        if (to is not null) q = q.Where(t => t.Date <= to);
        if (unassigned == true) q = q.Where(t => t.RefundRequestId == null);
        return (await q.OrderByDescending(t => t.Date).Take(2000).ToListAsync(ct)).Select(ToDto).ToList();
    }

    /// <summary>
    /// CSV columns: date, provider, country, description, category (fuel|toll|service|parking|other), vehicle, liters, gross, vat, vatRate,
    /// currency, plateOnReceipt (true/false, 1/0, da/ne). Rows already imported are skipped.
    /// </summary>
    public async Task<CardImportResult> ImportAsync(byte[] content, CancellationToken ct)
    {
        var rows = Csv.Read(Encoding.UTF8.GetString(content));
        var errors = new List<MessageDto>();
        var parsed = new List<CardTransaction>();
        var rowNo = 1;
        foreach (var r in rows)
        {
            rowNo++;
            string? Get(string k) => r.TryGetValue(k.ToLowerInvariant(), out var v) && v.Length > 0 ? v : null;
            var date = Csv.Date(Get("date"));
            var gross = Csv.Decimal(Get("gross"));
            var country = Get("country")?.ToUpperInvariant();
            var category = (Get("category") ?? "other").ToLowerInvariant();
            if (date is null) { errors.Add(MessageDto.Of("csv_invalid_value", ("row", rowNo), ("column", "date"))); continue; }
            if (gross is null) { errors.Add(MessageDto.Of("csv_invalid_value", ("row", rowNo), ("column", "gross"))); continue; }
            if (country is not { Length: 2 }) { errors.Add(MessageDto.Of("csv_invalid_value", ("row", rowNo), ("column", "country"))); continue; }
            if (!Categories.Contains(category)) { errors.Add(MessageDto.Of("csv_invalid_value", ("row", rowNo), ("column", "category"))); continue; }
            var rate = Csv.Decimal(Get("vatRate")) ?? 0m;
            var vat = Csv.Decimal(Get("vat")) ?? (rate > 0 ? decimal.Round(gross.Value * rate / (100m + rate), 2) : 0m);
            var plate = (Get("plateOnReceipt") ?? "true").ToLowerInvariant() is "true" or "1" or "da" or "yes";
            var t = new CardTransaction
            {
                Id = Ids.New(), Provider = Get("provider") ?? "", Date = date.Value, Country = country, Description = Get("description") ?? "", Category = category,
                VehicleLabel = Get("vehicle")?.ToUpperInvariant(), Liters = Csv.Decimal(Get("liters")), Gross = gross.Value, Vat = vat, VatRate = rate,
                Currency = (Get("currency") ?? "EUR").ToUpperInvariant(), PlateOnReceipt = plate, ImportedAt = clock.UtcNow,
            };
            t.ExternalId = Hash(t);
            parsed.Add(t);
        }
        if (parsed.Count == 0 && errors.Count > 0)
            throw new ValidationException("csv_no_valid_rows", "No row could be imported.").With("errors", errors);
        var ids = parsed.Select(p => p.ExternalId).ToList();
        var existing = (await db.CardTransactions.Where(t => ids.Contains(t.ExternalId)).Select(t => t.ExternalId).ToListAsync(ct)).ToHashSet();
        var skipped = 0;
        foreach (var t in parsed)
        {
            if (!existing.Add(t.ExternalId)) { skipped++; continue; }
            db.CardTransactions.Add(t);
        }
        await db.SaveChangesAsync(ct);
        return new CardImportResult(parsed.Count - skipped, skipped, errors);
    }

    public static string Hash(CardTransaction t) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('|', t.Provider, t.Date.ToString("yyyy-MM-dd"),
        t.Country, t.Description, t.VehicleLabel, t.Liters?.ToString(CultureInfo.InvariantCulture), t.Gross.ToString("0.00", CultureInfo.InvariantCulture)))))[..32];
}

/// <summary>
/// Foreign VAT refund (13th directive procedure for a non-EU company): one request per country and period, with fuel/toll/service receipts.
/// Deadline: 30 June of the year after the period. A rejected request can be appealed within 60 days.
/// </summary>
public sealed class VatRefundService(IFinanceDb db, IClock clock, Tms.Shared.Abstractions.Data.IUnitOfWork uow)
{
    /// <summary>Standard VAT rates of the EU countries a request can be made in.</summary>
    public static readonly IReadOnlyDictionary<string, decimal> Rates = new Dictionary<string, decimal>
    {
        ["AT"] = 20, ["BE"] = 21, ["BG"] = 20, ["CZ"] = 21, ["DE"] = 19, ["FR"] = 20, ["GR"] = 24, ["HR"] = 25, ["HU"] = 27, ["IT"] = 22,
        ["NL"] = 21, ["PL"] = 23, ["RO"] = 21, ["SI"] = 22, ["SK"] = 23,
    };
    public const int AppealDays = 60;

    private DateOnly Today => DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
    public static DateOnly DeadlineFor(DateOnly periodTo) => new(periodTo.Year + 1, 6, 30);

    private VatRefundListItemDto Item(VatRefundRequest r, IReadOnlyCollection<CardTransaction> lines) => new(r.Id, r.Number, r.Country, r.PeriodFrom, r.PeriodTo,
        r.VatRate, lines.Count, MoneyDto.From(lines.Sum(l => l.Gross), r.Currency), MoneyDto.From(lines.Sum(l => l.Vat), r.Currency), r.Status,
        r.SubmittedAt, r.DecidedAt, r.Deadline, r.Deadline.DayNumber - Today.DayNumber);

    public async Task<IReadOnlyList<VatRefundListItemDto>> ListAsync(string? status, CancellationToken ct)
    {
        var list = await db.VatRefunds.AsNoTracking().Where(r => status == null || r.Status == status).OrderByDescending(r => r.PeriodTo).ThenBy(r => r.Country)
            .ToListAsync(ct);
        var ids = list.Select(r => r.Id).ToList();
        var lines = await db.CardTransactions.AsNoTracking().Where(t => t.RefundRequestId != null && ids.Contains(t.RefundRequestId.Value)).ToListAsync(ct);
        return list.Select(r => Item(r, lines.Where(l => l.RefundRequestId == r.Id).ToList())).ToList();
    }

    private Task<int> AvailableAsync(VatRefundRequest r, CancellationToken ct) => db.CardTransactions.CountAsync(t =>
        t.RefundRequestId == null && t.Country == r.Country && t.Date >= r.PeriodFrom && t.Date <= r.PeriodTo && t.Vat > 0, ct);

    public async Task<VatRefundDetailDto> GetAsync(Guid id, CancellationToken ct)
    {
        var r = await db.VatRefunds.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("vatRefund", id);
        var lines = await db.CardTransactions.AsNoTracking().Where(t => t.RefundRequestId == id).OrderBy(t => t.Date).ToListAsync(ct);
        return new VatRefundDetailDto(Item(r, lines), lines.Select(l => new VatRefundLineDto(l.Id, l.Date, l.Description, l.VehicleLabel,
                MoneyDto.From(l.Gross, l.Currency), MoneyDto.From(l.Vat, l.Currency), l.VatRate, l.Category, l.Provider)).ToList(),
            r.MissingNote, r.RejectionReason, r.ApprovedVat is { } a ? MoneyDto.From(a, r.Currency) : null, r.AppealDeadline, r.AppealNote, r.PaidAt,
            r.Status == "draft" ? await AvailableAsync(r, ct) : 0, r.Version);
    }

    public async Task<VatRefundKpisDto> KpisAsync(CancellationToken ct)
    {
        var all = await ListAsync(null, ct);
        decimal Sum(IEnumerable<VatRefundListItemDto> x) => x.Sum(i => decimal.Parse(i.Vat.Amount, CultureInfo.InvariantCulture));
        var full = await db.VatRefunds.AsNoTracking().ToListAsync(ct);
        var refunded = full.Where(r => r.Status == "paid" && r.PaidAt?.Year == Today.Year).Sum(r => r.ApprovedVat ?? 0);
        var approved = full.Where(r => r.Status == "approved").Sum(r => r.ApprovedVat ?? 0);
        var available = await db.CardTransactions.CountAsync(t => t.RefundRequestId == null && t.Country != "RS" && t.Vat > 0, ct);
        return new VatRefundKpisDto(MoneyDto.From(Sum(all.Where(i => i.Status is "draft" or "submitted" or "appeal")), "EUR"), MoneyDto.From(approved, "EUR"),
            MoneyDto.From(refunded, "EUR"), all.Count(i => i.Status == "draft"),
            all.Where(i => i.Status == "draft" && i.Deadline >= Today).Select(i => (DateOnly?)i.Deadline).Min(), available);
    }

    public async Task<VatRefundDetailDto> CreateAsync(CreateVatRefundRequest req, CancellationToken ct, Guid? id = null)
    {
        var country = (req.Country ?? "").ToUpperInvariant();
        if (!Rates.TryGetValue(country, out var rate))
            throw new ValidationException("vat_refund_country_unsupported", $"VAT refunds are not supported for {country}.").P("country", country);
        if (req.PeriodTo < req.PeriodFrom) throw new ValidationException("invalid_period", "The period ends before it starts.");
        if (req.PeriodFrom.Year != req.PeriodTo.Year) throw new ValidationException("vat_refund_period_crosses_year", "A request covers one calendar year.");
        if (req.PeriodTo >= Today) throw new ValidationException("vat_refund_period_not_ended", "Request a refund after the period has ended.").P("periodTo", req.PeriodTo);
        var deadline = DeadlineFor(req.PeriodTo);
        if (deadline < Today) throw new ValidationException("vat_refund_deadline_passed", "The deadline for this period has passed.").P("deadline", deadline);
        if (await db.VatRefunds.AnyAsync(r => r.Country == country && r.PeriodFrom <= req.PeriodTo && r.PeriodTo >= req.PeriodFrom && r.Status != "rejected", ct))
            throw new ConflictException("vat_refund_overlaps", "A request for this country already covers part of the period.").P("country", country);
        var newId = await uow.ExecuteAsync(async () =>
        {
            var seq = await db.NextNumberAsync($"PV-{country}", req.PeriodTo.Year, ct);
            var r = new VatRefundRequest
            {
                Id = id ?? Ids.New(), Number = $"PV-{req.PeriodTo.Year % 100:D2}-{country}{seq}", Country = country, PeriodFrom = req.PeriodFrom,
                PeriodTo = req.PeriodTo, VatRate = rate, Deadline = deadline, MissingNote = req.MissingNote, CreatedAt = clock.UtcNow,
            };
            db.VatRefunds.Add(r);
            await db.SaveChangesAsync(ct);
            return r.Id;
        }, ct);
        return await GetAsync(newId, ct);
    }

    private async Task<VatRefundRequest> LoadAsync(Guid id, CancellationToken ct) =>
        await db.VatRefunds.SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("vatRefund", id);

    private static void Expect(VatRefundRequest r, params string[] states)
    {
        if (!states.Contains(r.Status))
            throw new ConflictException("vat_refund_wrong_status", $"Request {r.Number} is {r.Status}.").P("number", r.Number).P("status", r.Status)
                .P("expected", states);
    }

    public async Task<VatRefundDetailDto> UpdateAsync(Guid id, UpdateVatRefundRequest req, CancellationToken ct)
    {
        var r = await LoadAsync(id, ct);
        db.SetOriginalVersion(r, req.Version);
        r.MissingNote = string.IsNullOrWhiteSpace(req.MissingNote) ? null : req.MissingNote;
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<VatRefundDetailDto> AddReceiptsAsync(Guid id, AddCardReceiptsRequest req, CancellationToken ct)
    {
        var r = await LoadAsync(id, ct);
        Expect(r, "draft");
        var q = db.CardTransactions.Where(t => t.RefundRequestId == null && t.Country == r.Country && t.Date >= r.PeriodFrom && t.Date <= r.PeriodTo && t.Vat > 0);
        if (req.Ids is { Count: > 0 } ids)
        {
            var chosen = await db.CardTransactions.Where(t => ids.Contains(t.Id)).ToListAsync(ct);
            var bad = chosen.FirstOrDefault(t => t.RefundRequestId != null || t.Country != r.Country || t.Date < r.PeriodFrom || t.Date > r.PeriodTo);
            if (bad is not null || chosen.Count != ids.Count)
                throw new ValidationException("vat_refund_receipt_not_eligible", "A receipt is outside the country/period or already in a request.")
                    .P("receipt", bad?.Description);
            foreach (var t in chosen) t.RefundRequestId = id;
        }
        else foreach (var t in await q.ToListAsync(ct)) t.RefundRequestId = id;
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<VatRefundDetailDto> RemoveLineAsync(Guid id, Guid cardTransactionId, CancellationToken ct)
    {
        var r = await LoadAsync(id, ct);
        Expect(r, "draft");
        var t = await db.CardTransactions.SingleOrDefaultAsync(x => x.Id == cardTransactionId && x.RefundRequestId == id, ct)
                ?? throw new NotFoundException("cardTransaction", cardTransactionId);
        t.RefundRequestId = null;
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<VatRefundDetailDto> SubmitAsync(Guid id, CancellationToken ct)
    {
        var r = await LoadAsync(id, ct);
        Expect(r, "draft");
        if (!await db.CardTransactions.AnyAsync(t => t.RefundRequestId == id, ct)) throw new ValidationException("vat_refund_empty", "Add receipts first.");
        if (r.Deadline < Today) throw new ValidationException("vat_refund_deadline_passed", "The deadline has passed.").P("deadline", r.Deadline);
        r.Status = "submitted"; r.SubmittedAt = clock.UtcNow;
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<VatRefundDetailDto> DecisionAsync(Guid id, VatRefundDecisionRequest req, CancellationToken ct)
    {
        var r = await LoadAsync(id, ct);
        Expect(r, "submitted", "appeal");
        var vat = await db.CardTransactions.Where(t => t.RefundRequestId == id).SumAsync(t => t.Vat, ct);
        r.DecidedAt = clock.UtcNow;
        if (req.Approved)
        {
            var approved = req.ApprovedVat is null ? vat : Csv.Decimal(req.ApprovedVat) ?? throw new ValidationException("invalid_amount", "Invalid amount.").P("amount", req.ApprovedVat);
            if (approved <= 0 || approved > vat)
                throw new ValidationException("invalid_amount", "The approved VAT must be between 0 and the requested VAT.").P("amount", MessageDto.Money(approved))
                    .P("max", MessageDto.Money(vat));
            r.Status = "approved"; r.ApprovedVat = approved; r.RejectionReason = approved < vat ? req.Reason : null; r.AppealDeadline = null;
        }
        else
        {
            if (string.IsNullOrWhiteSpace(req.Reason)) throw new ValidationException("reason_required", "Enter the reason for the rejection.");
            r.Status = "rejected"; r.RejectionReason = req.Reason; r.ApprovedVat = null;
            r.AppealDeadline = DateOnly.FromDateTime(r.DecidedAt.Value.UtcDateTime).AddDays(AppealDays);
        }
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<VatRefundDetailDto> AppealAsync(Guid id, VatRefundAppealRequest req, CancellationToken ct)
    {
        var r = await LoadAsync(id, ct);
        Expect(r, "rejected");
        if (string.IsNullOrWhiteSpace(req.Note)) throw new ValidationException("reason_required", "Describe the appeal.");
        if (r.AppealDeadline is { } d && d < Today) throw new ConflictException("appeal_deadline_passed", "The appeal deadline has passed.").P("deadline", d);
        r.Status = "appeal"; r.AppealNote = req.Note;
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<VatRefundDetailDto> MarkPaidAsync(Guid id, CancellationToken ct)
    {
        var r = await LoadAsync(id, ct);
        Expect(r, "approved");
        r.Status = "paid"; r.PaidAt = clock.UtcNow;
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }
}

/// <summary>
/// Quarterly excise refund for diesel used by N2/N3 vehicles: litres from domestic fuel-card receipts that show the plate × the rate.
/// Submitted after the quarter ends, by the end of the following month. Conditions are checked before submission.
/// </summary>
public sealed class ExciseService(IFinanceDb db, IModuleClient modules, ICurrentUser user, IClock clock)
{
    private DateOnly Today => DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
    public static readonly string[] ConditionCodes = ["receiptsWithPlate", "vehiclesN2N3", "mileageRecords", "specificationSigned"];

    public static (DateOnly From, DateOnly To) Range(int year, int quarter)
    {
        if (quarter is < 1 or > 4) throw new ValidationException("invalid_quarter", "Quarter is 1–4.").P("quarter", quarter);
        var from = new DateOnly(year, (quarter - 1) * 3 + 1, 1);
        return (from, from.AddMonths(3).AddDays(-1));
    }

    public static DateOnly DeadlineFor(int year, int quarter) => Range(year, quarter).To.AddDays(1).AddMonths(1).AddDays(-1);

    private sealed record Row(Guid? VehicleId, string Label, string? TypeDescription, string? Category, decimal Liters, int Receipts, decimal EligibleLiters,
        decimal Amount, List<MessageDto> Warnings);

    private async Task<List<Row>> ComputeAsync(int year, int quarter, decimal rate, CancellationToken ct)
    {
        var (from, to) = Range(year, quarter);
        var receipts = await db.CardTransactions.AsNoTracking()
            .Where(t => t.Country == "RS" && t.Category == "fuel" && t.Liters != null && t.Date >= from && t.Date <= to).ToListAsync(ct);
        var roster = await modules.SendAsync<FleetRosterResponse>("fleet/roster", new FleetRosterRequest(true), ct);
        var vehicles = roster.Vehicles.ToDictionary(v => v.Registration.ToUpperInvariant());
        return receipts.GroupBy(r => r.VehicleLabel ?? "").OrderBy(g => g.Key).Select(g =>
        {
            var v = vehicles.GetValueOrDefault(g.Key.ToUpperInvariant());
            var warnings = new List<MessageDto>();
            var noPlate = g.Count(r => !r.PlateOnReceipt);
            if (noPlate > 0) warnings.Add(MessageDto.Of("excise_receipts_without_plate", ("count", noPlate)));
            var eligibleVehicle = v?.Category is "N2" or "N3";
            if (v is null) warnings.Add(MessageDto.Of("excise_vehicle_unknown", ("vehicle", g.Key)));
            else if (!eligibleVehicle) warnings.Add(MessageDto.Of("excise_vehicle_not_eligible", ("vehicle", g.Key), ("category", v.Category ?? "")));
            var liters = g.Sum(r => r.Liters!.Value);
            var eligible = eligibleVehicle ? g.Where(r => r.PlateOnReceipt).Sum(r => r.Liters!.Value) : 0m;
            var type = v is null ? null : $"{(v.Kind == "truck" ? "Tegljač" : "Solo")} {v.Make}".Trim();
            return new Row(v?.Id, g.Key, type, v?.Category, liters, g.Count(), eligible, decimal.Round(eligible * rate, 2), warnings);
        }).ToList();
    }

    private async Task<FinanceSettings> SettingsAsync(CancellationToken ct) =>
        await db.Settings.SingleOrDefaultAsync(ct) ?? throw new InvalidOperationException("Finance settings are missing.");

    public async Task<ExciseSettingsDto> GetSettingsAsync(CancellationToken ct)
    {
        var s = await SettingsAsync(ct);
        return new ExciseSettingsDto(MoneyDto.From(s.ExciseRatePerLiter, "RSD"), s.ExciseRateConfirmed, s.ExciseRateConfirmedBy, s.Version);
    }

    public async Task<ExciseSettingsDto> SaveSettingsAsync(SaveExciseSettingsRequest req, CancellationToken ct)
    {
        var s = await SettingsAsync(ct);
        if (req.Version is { } v) db.SetOriginalVersion(s, v);
        var money = req.RatePerLiter.ToMoney();
        if (money.Currency != "RSD") throw new ValidationException("currency_mismatch", "The rate is in RSD.").P("currency", money.Currency).P("otherCurrency", "RSD");
        if (money.Amount <= 0) throw new ValidationException("invalid_amount", "The rate must be greater than zero.");
        s.ExciseRatePerLiter = money.Amount; s.ExciseRateConfirmed = req.ConfirmedByAccountant; s.ExciseRateConfirmedBy = req.ConfirmedByAccountant ? user.Name : null;
        await db.SaveChangesAsync(ct);
        return await GetSettingsAsync(ct);
    }

    private static List<Row> FromSnapshot(string json) =>
        JsonSerializer.Deserialize<List<Row>>(json, JsonSerializerOptions.Web) ?? [];

    public async Task<ExciseQuarterDto> GetAsync(int year, int quarter, CancellationToken ct)
    {
        var (from, to) = Range(year, quarter);
        var claim = await db.ExciseClaims.AsNoTracking().SingleOrDefaultAsync(c => c.Year == year && c.Quarter == quarter, ct);
        var settings = await SettingsAsync(ct);
        var rate = claim is { Status: not "open" } ? claim.Rate : settings.ExciseRatePerLiter;
        var rows = claim?.Snapshot is { } snap ? FromSnapshot(snap) : await ComputeAsync(year, quarter, rate, ct);
        var conditions = new List<ExciseConditionDto>
        {
            new("receiptsWithPlate", rows.All(r => r.Warnings.All(w => w.Code != "excise_receipts_without_plate"))),
            new("vehiclesN2N3", rows.All(r => r.Category is "N2" or "N3")),
            new("mileageRecords", claim?.MileageRecords == true),
            new("specificationSigned", claim?.SpecificationSigned == true),
        };
        return new ExciseQuarterDto(year, quarter, claim?.Status ?? "open", MoneyDto.From(rate, "RSD"), claim is { Status: not "open" } || settings.ExciseRateConfirmed,
            rows.Select(r => new ExciseVehicleDto(r.VehicleId, r.Label, r.TypeDescription, r.Category, r.Liters, r.Receipts, r.EligibleLiters,
                MoneyDto.From(r.Amount, "RSD"), r.Warnings)).ToList(),
            rows.Sum(r => r.Liters), rows.Sum(r => r.Receipts), MoneyDto.From(rows.Sum(r => r.Amount), "RSD"), conditions, from, to,
            DeadlineFor(year, quarter), Today > to, claim?.SubmittedAt, claim?.DecidedAt,
            claim?.ApprovedAmount is { } a ? MoneyDto.From(a, "RSD") : null, claim?.PaidAt, claim?.Version);
    }

    public async Task<IReadOnlyList<ExciseQuarterListItemDto>> ListAsync(int? year, CancellationToken ct)
    {
        var y = year ?? Today.Year;
        var result = new List<ExciseQuarterListItemDto>();
        for (var q = 4; q >= 1; q--)
        {
            if (Range(y, q).From > Today) continue;
            var d = await GetAsync(y, q, ct);
            result.Add(new ExciseQuarterListItemDto(y, q, d.Status, d.TotalLiters, d.TotalReceipts, d.ApprovedAmount ?? d.TotalAmount, d.Deadline, d.SubmittedAt, d.PaidAt));
        }
        return result;
    }

    private async Task<ExciseClaim> ClaimAsync(int year, int quarter, CancellationToken ct)
    {
        Range(year, quarter);
        var c = await db.ExciseClaims.SingleOrDefaultAsync(x => x.Year == year && x.Quarter == quarter, ct);
        if (c is not null) return c;
        c = new ExciseClaim { Id = Ids.New(), Year = year, Quarter = quarter, Rate = (await SettingsAsync(ct)).ExciseRatePerLiter };
        db.ExciseClaims.Add(c);
        return c;
    }

    private static void Expect(ExciseClaim c, string status)
    {
        if (c.Status != status)
            throw new ConflictException("excise_wrong_status", $"Q{c.Quarter} {c.Year} is {c.Status}.").P("quarter", c.Quarter).P("year", c.Year).P("status", c.Status);
    }

    public async Task<ExciseQuarterDto> ConfirmAsync(int year, int quarter, ConfirmExciseRequest req, CancellationToken ct)
    {
        var c = await ClaimAsync(year, quarter, ct);
        Expect(c, "open");
        c.MileageRecords = req.MileageRecords; c.SpecificationSigned = req.SpecificationSigned;
        await db.SaveChangesAsync(ct);
        return await GetAsync(year, quarter, ct);
    }

    public async Task<ExciseQuarterDto> SubmitAsync(int year, int quarter, CancellationToken ct)
    {
        var c = await ClaimAsync(year, quarter, ct);
        Expect(c, "open");
        var (_, to) = Range(year, quarter);
        if (Today <= to) throw new ConflictException("excise_quarter_not_ended", "Submit after the quarter has ended.").P("periodTo", to);
        var settings = await SettingsAsync(ct);
        if (!settings.ExciseRateConfirmed) throw new ValidationException("excise_rate_unconfirmed", "The accountant must confirm the excise rate first.")
            .P("rate", MessageDto.Money(settings.ExciseRatePerLiter));
        var view = await GetAsync(year, quarter, ct);
        var failed = view.Conditions.Where(x => !x.Ok).Select(x => x.Code).ToList();
        if (failed.Count > 0) throw new ValidationException("excise_conditions_not_met", "Some conditions are not met.").P("failed", failed);
        var rows = await ComputeAsync(year, quarter, settings.ExciseRatePerLiter, ct);
        if (rows.Count == 0) throw new ValidationException("excise_no_receipts", "There are no fuel receipts in the quarter.");
        c.Rate = settings.ExciseRatePerLiter; c.Snapshot = JsonSerializer.Serialize(rows, JsonSerializerOptions.Web);
        c.Status = "submitted"; c.SubmittedAt = clock.UtcNow;
        await db.SaveChangesAsync(ct);
        return await GetAsync(year, quarter, ct);
    }

    public async Task<ExciseQuarterDto> DecisionAsync(int year, int quarter, ExciseDecisionRequest req, CancellationToken ct)
    {
        var c = await ClaimAsync(year, quarter, ct);
        Expect(c, "submitted");
        var total = FromSnapshot(c.Snapshot!).Sum(r => r.Amount);
        if (!req.Approved)
        {
            if (string.IsNullOrWhiteSpace(req.Note)) throw new ValidationException("reason_required", "Enter the reason.");
            // Rejected: back to open so it can be corrected and submitted again.
            c.Status = "open"; c.Snapshot = null; c.SubmittedAt = null; c.DecisionNote = req.Note; c.DecidedAt = clock.UtcNow;
        }
        else
        {
            var amount = req.ApprovedAmount is null ? total : Csv.Decimal(req.ApprovedAmount) ?? throw new ValidationException("invalid_amount", "Invalid amount.");
            if (amount <= 0 || amount > total) throw new ValidationException("invalid_amount", "The approved amount must be between 0 and the requested amount.")
                .P("amount", MessageDto.Money(amount)).P("max", MessageDto.Money(total));
            c.Status = "approved"; c.ApprovedAmount = amount; c.DecisionNote = req.Note; c.DecidedAt = clock.UtcNow;
        }
        await db.SaveChangesAsync(ct);
        return await GetAsync(year, quarter, ct);
    }

    public async Task<ExciseQuarterDto> MarkPaidAsync(int year, int quarter, CancellationToken ct)
    {
        var c = await ClaimAsync(year, quarter, ct);
        Expect(c, "approved");
        c.Status = "paid"; c.PaidAt = clock.UtcNow;
        await db.SaveChangesAsync(ct);
        return await GetAsync(year, quarter, ct);
    }

    /// <summary>Receipt specification (CSV) attached to the request: every domestic fuel receipt of the quarter.</summary>
    public async Task<FileResult> SpecificationAsync(int year, int quarter, CancellationToken ct)
    {
        var (from, to) = Range(year, quarter);
        var receipts = await db.CardTransactions.AsNoTracking()
            .Where(t => t.Country == "RS" && t.Category == "fuel" && t.Liters != null && t.Date >= from && t.Date <= to)
            .OrderBy(t => t.VehicleLabel).ThenBy(t => t.Date).ToListAsync(ct);
        var content = Csv.Write(["vehicle", "date", "provider", "description", "liters", "gross", "currency", "plateOnReceipt"],
            receipts.Select(r => new object?[] { r.VehicleLabel, r.Date, r.Provider, r.Description, r.Liters, r.Gross, r.Currency, r.PlateOnReceipt ? "da" : "ne" }));
        return new FileResult(content, "text/csv; charset=utf-8", $"excise-specification-{year}-Q{quarter}.csv");
    }
}
