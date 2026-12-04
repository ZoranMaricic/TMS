namespace Tms.Modules.Finance.Core;

// ============================================================================
// Treasury and accounting add-ons: banks, payroll, foreign VAT refund, excise refund.
// Defaults that the accountant must confirm carry a "confirmed" flag that starts false.
// ============================================================================

/// <summary>Company-level rates (one row). Defaults are placeholders until the accountant confirms them.</summary>
public sealed class FinanceSettings
{
    public int Id { get; set; } = 1;
    /// <summary>Per diem for a day abroad, in EUR (default 45; accountant must confirm).</summary>
    public decimal PerDiemAbroadEur { get; set; } = 45m;
    /// <summary>EUR → RSD rate used to pay per diems in dinars (default NBS middle rate; accountant must confirm).</summary>
    public decimal EurRsdRate { get; set; } = 117.152m;
    public bool PayrollRatesConfirmed { get; set; }
    public string? PayrollRatesConfirmedBy { get; set; }
    /// <summary>Excise refund per litre of diesel, RSD (default 11.25; accountant must confirm).</summary>
    public decimal ExciseRatePerLiter { get; set; } = 11.25m;
    public bool ExciseRateConfirmed { get; set; }
    public string? ExciseRateConfirmedBy { get; set; }
    public uint Version { get; set; }
}

// ---------------- Banks ----------------
public sealed class BankAccount
{
    public Guid Id { get; set; }
    public string BankName { get; set; } = "";
    public string Currency { get; set; } = "RSD";
    public string Number { get; set; } = "";
    public bool IsMain { get; set; }
    public decimal Balance { get; set; }
    public string? LastStatementNumber { get; set; }
    public DateOnly? LastStatementDate { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public uint Version { get; set; }
}

public sealed class BankStatement
{
    public Guid Id { get; set; }
    public Guid AccountId { get; set; }
    public string Number { get; set; } = "";
    public DateOnly Date { get; set; }
    /// <summary>csv | camt053</summary>
    public string Format { get; set; } = "csv";
    public string? FileName { get; set; }
    public decimal? OpeningBalance { get; set; }
    public decimal? ClosingBalance { get; set; }
    public int Lines { get; set; }
    public int SkippedDuplicates { get; set; }
    public DateTimeOffset ImportedAt { get; set; }
    public string ImportedBy { get; set; } = "";
}

public sealed class BankTransaction
{
    public Guid Id { get; set; }
    public Guid AccountId { get; set; }
    public Guid? StatementId { get; set; }
    public DateOnly Date { get; set; }
    public string? CounterpartyName { get; set; }
    public string? CounterpartyAccount { get; set; }
    public string? Reference { get; set; }
    public string? Description { get; set; }
    /// <summary>Signed: incoming &gt; 0, outgoing &lt; 0.</summary>
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "RSD";
    /// <summary>Bank reference or a hash of the line; a line is imported once per account.</summary>
    public string ExternalId { get; set; } = "";
    /// <summary>open | matched | recordedAsCost</summary>
    public string Status { get; set; } = "open";
    /// <summary>invoice | cost | payroll (when matched).</summary>
    public string? MatchedKind { get; set; }
    public Guid? MatchedId { get; set; }
    public string? MatchedNumber { get; set; }
    public Guid? PaymentId { get; set; }
    /// <summary>Code list costTypes when recorded as a cost.</summary>
    public string? CostTypeCode { get; set; }
    public string? CostDescription { get; set; }
    public Guid? CostId { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public string? DecidedBy { get; set; }
    public uint Version { get; set; }
}

// ---------------- Payroll ----------------
public sealed class PayrollEmployee
{
    /// <summary>Fleet driver id.</summary>
    public Guid DriverId { get; set; }
    public decimal BasePay { get; set; }
    public string? BankAccount { get; set; }
    public uint Version { get; set; }
}

public sealed class PayrollRun
{
    public Guid Id { get; set; }
    /// <summary>yyyy-MM</summary>
    public string Period { get; set; } = "";
    /// <summary>draft | approved | paid</summary>
    public string Status { get; set; } = "draft";
    public DateOnly DueDate { get; set; }
    public decimal PerDiemAbroadEur { get; set; }
    public decimal EurRsdRate { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ApprovedAt { get; set; }
    public string? ApprovedBy { get; set; }
    public DateTimeOffset? PaidAt { get; set; }
    public List<PayrollLine> Lines { get; set; } = [];
    public uint Version { get; set; }

    public string Number => $"PL-{Period[2..4]}-{Period[5..]}";
    public decimal Total => Lines.Sum(l => l.Total);
}

public sealed class PayrollLine
{
    public Guid Id { get; set; }
    public Guid RunId { get; set; }
    public Guid DriverId { get; set; }
    public string DriverName { get; set; } = "";
    public string? VehicleLabel { get; set; }
    public string? BankAccount { get; set; }
    public decimal BasePay { get; set; }
    public bool BasePayMissing { get; set; }
    public int DaysAbroadComputed { get; set; }
    public int DaysAbroad { get; set; }
    public bool DaysAbroadOverridden { get; set; }
    public decimal PerDiemEur { get; set; }
    public decimal PerDiemRsd { get; set; }
    public decimal Overtime { get; set; }
    public decimal Deductions { get; set; }
    public string? DeductionNote { get; set; }
    public bool DeductionConfirmed { get; set; } = true;
    public List<string> OpenTrips { get; set; } = [];
    public decimal Total { get; set; }

    public void Recompute(decimal perDiemEur, decimal rate)
    {
        PerDiemEur = DaysAbroad * perDiemEur;
        PerDiemRsd = decimal.Round(PerDiemEur * rate, 2);
        Total = BasePay + PerDiemRsd + Overtime - Deductions;
    }
}

// ---------------- Fuel / toll cards, VAT and excise refunds ----------------
public sealed class CardTransaction
{
    public Guid Id { get; set; }
    public string Provider { get; set; } = "";
    public DateOnly Date { get; set; }
    public string Country { get; set; } = "RS";
    public string Description { get; set; } = "";
    /// <summary>fuel | toll | service | parking | other</summary>
    public string Category { get; set; } = "fuel";
    public string? VehicleLabel { get; set; }
    public decimal? Liters { get; set; }
    public decimal Gross { get; set; }
    public decimal Vat { get; set; }
    public decimal VatRate { get; set; }
    public string Currency { get; set; } = "EUR";
    /// <summary>The receipt shows the vehicle plate (an excise refund condition).</summary>
    public bool PlateOnReceipt { get; set; } = true;
    public Guid? RefundRequestId { get; set; }
    public string ExternalId { get; set; } = "";
    public DateTimeOffset ImportedAt { get; set; }
}

public sealed class VatRefundRequest
{
    public Guid Id { get; set; }
    public string Number { get; set; } = "";
    public string Country { get; set; } = "";
    public DateOnly PeriodFrom { get; set; }
    public DateOnly PeriodTo { get; set; }
    public decimal VatRate { get; set; }
    /// <summary>draft | submitted | approved | rejected | appeal | paid</summary>
    public string Status { get; set; } = "draft";
    public DateOnly Deadline { get; set; }
    public string Currency { get; set; } = "EUR";
    public DateTimeOffset? SubmittedAt { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public DateTimeOffset? PaidAt { get; set; }
    public decimal? ApprovedVat { get; set; }
    public string? MissingNote { get; set; }
    public string? RejectionReason { get; set; }
    public DateOnly? AppealDeadline { get; set; }
    public string? AppealNote { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public uint Version { get; set; }
}

public sealed class ExciseClaim
{
    public Guid Id { get; set; }
    public int Year { get; set; }
    public int Quarter { get; set; }
    /// <summary>open | submitted | approved | paid</summary>
    public string Status { get; set; } = "open";
    public decimal Rate { get; set; }
    public bool MileageRecords { get; set; }
    public bool SpecificationSigned { get; set; }
    public DateTimeOffset? SubmittedAt { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public decimal? ApprovedAmount { get; set; }
    public string? DecisionNote { get; set; }
    public DateTimeOffset? PaidAt { get; set; }
    /// <summary>Per-vehicle rows frozen at submission (JSON); null while open.</summary>
    public string? Snapshot { get; set; }
    public uint Version { get; set; }
}
