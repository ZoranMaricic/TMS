using System.Globalization;
using System.Text;
using Tms.Shared.Abstractions.Exceptions;
using Tms.Shared.Abstractions.Kernel;

namespace Tms.Modules.Finance.Application;

// ---------------- Banks ----------------
public sealed record StatementRefDto(string Number, DateOnly Date);
public sealed record BankAccountDto(Guid Id, string BankName, string Currency, string Number, bool IsMain, MoneyDto Balance, StatementRefDto? LastStatement,
    int OpenTransactions, uint Version);
public sealed record SaveBankAccountRequest(string BankName, string Currency, string Number, bool IsMain, string? OpeningBalance);
public sealed record StatementImportResult(Guid StatementId, string Number, DateOnly Date, string Format, int Lines, int SkippedDuplicates,
    int MatchedSuggestions, MoneyDto? ClosingBalance);
/// <summary>kind = invoice | cost | payroll; confidence = high | medium | low; reasons = codes (referenceMatches, amountEqualsOpen, partialPayment, partyMatches, amountMatches).</summary>
public sealed record MatchSuggestionDto(string Kind, Guid TargetId, string TargetNumber, string? PartyName, MoneyDto Amount, string Confidence,
    IReadOnlyList<string> Reasons, MoneyDto? RemainingAfter);
public sealed record MatchedRefDto(string Kind, Guid? TargetId, string? TargetNumber, string? CostTypeCode);
public sealed record BankTransactionDto(Guid Id, Guid AccountId, string AccountNumber, DateOnly Date, string? CounterpartyName, string? CounterpartyAccount,
    string? Reference, string? Description, MoneyDto Amount, string Status, MatchSuggestionDto? Suggestion, MatchedRefDto? Matched,
    DateTimeOffset? DecidedAt, string? DecidedBy, uint Version);
public sealed record BankKpisDto(int Open, int OpenIncoming, int OpenOutgoing, int WithSuggestion, int MatchedThisMonth, IReadOnlyList<MoneyDto> Balances,
    DateOnly? LastStatementDate);
public sealed record MatchInvoiceRequest(Guid InvoiceId);
public sealed record MatchCostRequest(Guid CostId);
public sealed record MatchPayrollRequest(Guid RunId);
public sealed record RecordBankCostRequest(string CostTypeCode, string? Description, Guid? OrderId, Guid? TripId);

// ---------------- Payroll ----------------
public sealed record PayrollTotalsDto(MoneyDto BasePay, MoneyDto PerDiemEur, MoneyDto PerDiemRsd, MoneyDto Overtime, MoneyDto Deductions, MoneyDto Total,
    int DaysAbroad, int Employees);
public sealed record PayrollRunListItemDto(Guid Id, string Number, string Period, string Status, DateOnly DueDate, PayrollTotalsDto Totals,
    DateTimeOffset? ApprovedAt, DateTimeOffset? PaidAt);
public sealed record PayrollLineDto(Guid Id, Guid DriverId, string DriverName, string? VehicleLabel, MoneyDto BasePay, bool BasePayMissing,
    int DaysAbroadComputed, int DaysAbroad, bool DaysAbroadOverridden, MoneyDto PerDiemEur, MoneyDto PerDiemRsd, MoneyDto Overtime, MoneyDto Deductions,
    string? DeductionNote, bool DeductionConfirmed, IReadOnlyList<string> OpenTrips, MoneyDto Total);
/// <summary>warnings: Msg with <c>params.blocking = "true"</c> when they stop approval.</summary>
public sealed record PayrollRunDto(Guid Id, string Number, string Period, string Status, DateOnly DueDate, DateTimeOffset? ApprovedAt, string? ApprovedBy,
    DateTimeOffset? PaidAt, MoneyDto PerDiemRate, string EurRsdRate, IReadOnlyList<PayrollLineDto> Lines, PayrollTotalsDto Totals,
    IReadOnlyList<MessageDto> Warnings, bool RatesConfirmed, bool CanApprove, uint Version);
public sealed record CreatePayrollRunRequest(string Period);
public sealed record UpdatePayrollLineRequest(int DaysAbroad, string Overtime, string Deductions, string? DeductionNote, bool DeductionConfirmed);
public sealed record PayrollSettingsDto(MoneyDto PerDiemAbroadEur, string EurRsdRate, bool ConfirmedByAccountant, string? ConfirmedBy, uint Version);
public sealed record SavePayrollSettingsRequest(string PerDiemAbroadEur, string EurRsdRate, bool ConfirmedByAccountant, uint? Version);
public sealed record PayrollEmployeeDto(Guid DriverId, string? DriverName, MoneyDto BasePay, string? BankAccount, uint Version);
public sealed record SavePayrollEmployeeRequest(MoneyDto BasePay, string? BankAccount);

// ---------------- VAT refund ----------------
public sealed record VatRefundListItemDto(Guid Id, string Number, string Country, DateOnly PeriodFrom, DateOnly PeriodTo, decimal VatRate, int Receipts,
    MoneyDto Gross, MoneyDto Vat, string Status, DateTimeOffset? SubmittedAt, DateTimeOffset? DecidedAt, DateOnly Deadline, int DaysToDeadline);
public sealed record VatRefundLineDto(Guid CardTransactionId, DateOnly Date, string Description, string? VehicleLabel, MoneyDto Gross, MoneyDto Vat,
    decimal VatRate, string Category, string Provider);
public sealed record VatRefundDetailDto(VatRefundListItemDto Request, IReadOnlyList<VatRefundLineDto> Lines, string? MissingNote, string? RejectionReason,
    MoneyDto? ApprovedVat, DateOnly? AppealDeadline, string? AppealNote, DateTimeOffset? PaidAt, int AvailableReceipts, uint Version);
public sealed record VatRefundKpisDto(MoneyDto InProgress, MoneyDto ApprovedUnpaid, MoneyDto RefundedThisYear, int Drafts, DateOnly? NextDeadline,
    int AvailableReceipts);
public sealed record CreateVatRefundRequest(string Country, DateOnly PeriodFrom, DateOnly PeriodTo, string? MissingNote);
public sealed record UpdateVatRefundRequest(string? MissingNote, uint Version);
public sealed record AddCardReceiptsRequest(IReadOnlyList<Guid>? Ids);
public sealed record VatRefundDecisionRequest(bool Approved, string? ApprovedVat, string? Reason);
public sealed record VatRefundAppealRequest(string Note);
public sealed record CardTransactionDto(Guid Id, string Provider, DateOnly Date, string Country, string Description, string Category, string? VehicleLabel,
    decimal? Liters, MoneyDto Gross, MoneyDto Vat, decimal VatRate, bool PlateOnReceipt, Guid? RefundRequestId);
public sealed record CardImportResult(int Imported, int SkippedDuplicates, IReadOnlyList<MessageDto> Errors);

// ---------------- Excise refund ----------------
public sealed record ExciseQuarterListItemDto(int Year, int Quarter, string Status, decimal Liters, int Receipts, MoneyDto Amount, DateOnly Deadline,
    DateTimeOffset? SubmittedAt, DateTimeOffset? PaidAt);
public sealed record ExciseVehicleDto(Guid? VehicleId, string Label, string? TypeDescription, string? Category, decimal Liters, int Receipts,
    decimal EligibleLiters, MoneyDto Amount, IReadOnlyList<MessageDto> Warnings);
public sealed record ExciseConditionDto(string Code, bool Ok);
public sealed record ExciseQuarterDto(int Year, int Quarter, string Status, MoneyDto Rate, bool RateConfirmed, IReadOnlyList<ExciseVehicleDto> Vehicles,
    decimal TotalLiters, int TotalReceipts, MoneyDto TotalAmount, IReadOnlyList<ExciseConditionDto> Conditions, DateOnly PeriodFrom, DateOnly PeriodTo,
    DateOnly Deadline, bool QuarterEnded, DateTimeOffset? SubmittedAt, DateTimeOffset? DecidedAt, MoneyDto? ApprovedAmount, DateTimeOffset? PaidAt,
    uint? Version);
public sealed record ConfirmExciseRequest(bool MileageRecords, bool SpecificationSigned);
public sealed record ExciseDecisionRequest(bool Approved, string? ApprovedAmount, string? Note);
public sealed record ExciseSettingsDto(MoneyDto RatePerLiter, bool ConfirmedByAccountant, string? ConfirmedBy, uint Version);
public sealed record SaveExciseSettingsRequest(MoneyDto RatePerLiter, bool ConfirmedByAccountant, uint? Version);

// ---------------- Contracts with other modules (local copies) ----------------
public sealed record FleetRosterRequest(bool IncludeInactive);
public sealed record FleetRosterVehicle(Guid Id, string Registration, string Kind, string? Make, string? Category, bool IsActive);
public sealed record FleetRosterDriver(Guid Id, string FullName, string ShortName, bool IsActive);
public sealed record FleetRosterResponse(IReadOnlyList<FleetRosterVehicle> Vehicles, IReadOnlyList<FleetRosterDriver> Drivers);
public sealed record DriverDaysAbroadRequest(DateOnly From, DateOnly To);
public sealed record DriverDaysAbroadItem(Guid DriverId, int DaysAbroad, IReadOnlyList<string> OpenTrips, string? VehicleLabel, int CompletedTrips);

/// <summary>A file produced for download.</summary>
public sealed record FileResult(byte[] Content, string ContentType, string FileName);

/// <summary>Minimal CSV reader/writer: header row, ',' or ';' delimiter (auto-detected), double-quoted fields, UTF-8 (BOM allowed).</summary>
public static class Csv
{
    public static List<Dictionary<string, string>> Read(string text)
    {
        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n').Where(l => l.Trim().Length > 0).ToList();
        if (lines.Count == 0) throw new ValidationException("csv_empty", "The file is empty.");
        var header = lines[0].TrimStart('﻿');
        var delimiter = header.Count(c => c == ';') > header.Count(c => c == ',') ? ';' : ',';
        var names = Split(header, delimiter).Select(n => n.Trim().ToLowerInvariant()).ToList();
        var rows = new List<Dictionary<string, string>>();
        foreach (var line in lines.Skip(1))
        {
            var f = Split(line, delimiter);
            var row = new Dictionary<string, string>();
            for (var i = 0; i < names.Count; i++) row[names[i]] = i < f.Count ? f[i].Trim() : "";
            rows.Add(row);
        }
        return rows;
    }

    private static List<string> Split(string line, char d)
    {
        var result = new List<string>();
        var sb = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; }
                else if (c == '"') quoted = false;
                else sb.Append(c);
            }
            else if (c == '"') quoted = true;
            else if (c == d) { result.Add(sb.ToString()); sb.Clear(); }
            else sb.Append(c);
        }
        result.Add(sb.ToString());
        return result;
    }

    /// <summary>"1234.56", "-1234.56", "1.234,56" and "1 234,56" are accepted.</summary>
    public static decimal? Decimal(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var v = s.Replace(" ", "").Replace(" ", "");
        if (v.Contains(',') && v.Contains('.'))
            v = v.LastIndexOf(',') > v.LastIndexOf('.') ? v.Replace(".", "").Replace(',', '.') : v.Replace(",", "");
        else if (v.Contains(',')) v = v.Replace(',', '.');
        return decimal.TryParse(v, NumberStyles.Number | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var d) ? d : null;
    }

    /// <summary>yyyy-MM-dd or dd.MM.yyyy (trailing dot allowed).</summary>
    public static DateOnly? Date(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var v = s.Trim().TrimEnd('.');
        string[] formats = ["yyyy-MM-dd", "dd.MM.yyyy", "d.M.yyyy", "dd/MM/yyyy"];
        return DateOnly.TryParseExact(v, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
    }

    public static string Field(object? value)
    {
        var s = value switch
        {
            null => "",
            decimal m => m.ToString("0.00", CultureInfo.InvariantCulture),
            DateOnly d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString() ?? "",
        };
        return s.IndexOfAny([';', '"', '\n']) >= 0 ? $"\"{s.Replace("\"", "\"\"")}\"" : s;
    }

    /// <summary>Semicolon-separated UTF-8 with BOM (opens directly in Excel with Serbian locale).</summary>
    public static byte[] Write(IEnumerable<string> header, IEnumerable<IEnumerable<object?>> rows)
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(';', header));
        foreach (var r in rows) sb.AppendLine(string.Join(';', r.Select(Field)));
        return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(sb.ToString())];
    }
}
