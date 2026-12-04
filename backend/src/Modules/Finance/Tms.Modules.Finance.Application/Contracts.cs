using Microsoft.EntityFrameworkCore;
using Tms.Modules.Finance.Core;
using Tms.Shared.Abstractions.Kernel;
using Tms.Shared.Abstractions.Messaging;

namespace Tms.Modules.Finance.Application;

public interface IFinanceDb
{
    DbSet<Invoice> Invoices { get; }
    DbSet<OrderFinalization> Finalizations { get; }
    DbSet<AdvanceApplication> AdvanceApplications { get; }
    DbSet<Payment> Payments { get; }
    DbSet<PaymentAllocation> Allocations { get; }
    DbSet<Cost> Costs { get; }
    DbSet<RevenueAllocation> RevenueAllocations { get; }
    DbSet<TripSettlement> Settlements { get; }
    DbSet<IssuerProfile> Issuer { get; }
    DbSet<TaxRate> TaxRates { get; }
    DbSet<FinanceSettings> Settings { get; }
    DbSet<BankAccount> BankAccounts { get; }
    DbSet<BankStatement> BankStatements { get; }
    DbSet<BankTransaction> BankTransactions { get; }
    DbSet<PayrollEmployee> PayrollEmployees { get; }
    DbSet<PayrollRun> PayrollRuns { get; }
    DbSet<PayrollLine> PayrollLines { get; }
    DbSet<CardTransaction> CardTransactions { get; }
    DbSet<VatRefundRequest> VatRefunds { get; }
    DbSet<ExciseClaim> ExciseClaims { get; }
    void Publish(IEvent @event);
    Task<int> SaveChangesAsync(CancellationToken ct = default);
    Task<long> NextNumberAsync(string series, int year, CancellationToken ct);
    Task<long> PeekNumberAsync(string series, int year, CancellationToken ct);
    Task LockAsync(string table, Guid id, CancellationToken ct);
    Task LockOrderAsync(Guid orderId, CancellationToken ct);
    void SetOriginalVersion<T>(T entity, uint version) where T : class;
}

// ---------- events ----------
public sealed record InvoiceIssued(Guid InvoiceId, string Number, string Kind, IReadOnlyList<Guid> OrderIds, string IssuedBy,
    DateTimeOffset IssuedAt, string Total, string Currency) : IEvent;
public sealed record PaymentAllocated(Guid PaymentId, string PaymentNumber, Guid InvoiceId, string InvoiceNumber, string Amount, string Currency,
    DateTimeOffset AllocatedAt, IReadOnlyList<Guid> OrderIds) : IEvent;

// ---------- served to Reporting: results ----------
public sealed record TripAmountsRequest(IReadOnlyList<Guid> TripIds);
public sealed record TripAmountItem(Guid TripId, string Revenue, string Cost, bool CostIsActual, bool SettlementClosed, string Currency);
public sealed record ReceivablesRequest(DateOnly Today);
public sealed record ReceivablesResponse(string Open, string Overdue, int OpenInvoices, string Currency);

// ---------- served to the OrderToCash saga ----------
public sealed record OrderCancelCheckRequest(Guid OrderId);
public sealed record OrderCancelCheckResponse(bool CanCancel, string? FinalInvoiceNumber);
public sealed record CancelOrderFinanceRequest(Guid OrderId);
/// <summary>cancelledInvoices: unpaid/paid advance and proforma invoices voided; releasedPayments: money moved back to the client's free credit.</summary>
public sealed record CancelOrderFinanceResponse(IReadOnlyList<string> CancelledInvoices, string ReleasedPayments, string CostsIncurred, string Currency);
public sealed record TripCompleted(Guid TripId, string Number, IReadOnlyList<Guid> OrderIds, DateTimeOffset CompletedAt,
    string CarrierType, Guid? SubcontractorId, string? SubcontractorName) : IEvent;

// ---------- local copies of other modules' contracts ----------
public sealed record OrderBillingInfoRequest(Guid OrderId);
public sealed record OrderBillingInfoResponse(Guid OrderId, string Number, string Status, Guid ClientId, string ClientName, string Currency,
    IReadOnlyList<SalesLineContract> SalesLines, bool Delivered, DateTimeOffset? DeliveredAt, string Route,
    IReadOnlyList<TripRefContract> Trips, string? ClientReference, bool International);
public sealed record SalesLineContract(string Description, decimal Quantity, string Unit, decimal Amount, string Currency);
public sealed record TripRefContract(Guid TripId, string Number, string CarrierType, Guid? SubcontractorId, string? SubcontractorName, bool Completed,
    decimal? PalletKm = null);
public sealed record TripInfoRequest(Guid TripId);
public sealed record TripInfoResponse(Guid TripId, string Number, string CarrierType, Guid? SubcontractorId, string? SubcontractorName,
    Guid? DriverId, string? VehicleLabel, IReadOnlyList<Guid> OrderIds, IReadOnlyList<string> OrderNumbers, string Route,
    bool Completed, DateTimeOffset? CompletedAt);
public sealed record DocumentsOrderStatusRequest(IReadOnlyList<Guid> OrderIds);
public sealed record LegDocumentsStatus(Guid LegId, int Seq, string LotCode, bool Delivered, IReadOnlyList<string> Accepted, IReadOnlyList<string> Pending,
    IReadOnlyList<string> Rejected, IReadOnlyList<string> Missing);
public sealed record DocumentsOrderStatus(Guid OrderId, int RequiredCount, int AcceptedCount, IReadOnlyList<string> Pending,
    IReadOnlyList<string> Rejected, IReadOnlyList<string> Missing, IReadOnlyList<int> MissingLegs, bool Complete, IReadOnlyList<LegDocumentsStatus> Legs);
public sealed record DocumentsOrderStatusResponse(IReadOnlyList<DocumentsOrderStatus> Items);
public sealed record PartyLookupRequest(Guid Id);
public sealed record PartyLookupResponse(Guid Id, string Name, string? TaxId, string? Address, string? City, string Country, bool IsBlocked,
    IReadOnlyList<string> Kinds, int PaymentTermsDays);

// ---------- served to Reporting ----------
public sealed record FinanceWorkItemsRequest(DateOnly Today);
public sealed record FinanceWorkItem(string Id, string Category, string Urgency, MessageDto Message, MessageDto? Due,
    DateTimeOffset? DueAt, string ActionKind, string TargetType, Guid TargetId, string? TargetNumber, IReadOnlyList<Guid>? OrderIds = null);
public sealed record FinanceCounters(int OverdueInvoices, string OverdueAmount, string Currency);
public sealed record FinanceWorkItemsResponse(IReadOnlyList<FinanceWorkItem> Items, FinanceCounters Counters);
public sealed record OrderBillingStatesRequest(IReadOnlyList<Guid> OrderIds, DateOnly Today);
/// <summary>payment: null (nothing invoiced yet) | notDue | partiallyPaid | paid | overdue.</summary>
public sealed record OrderBillingState(Guid OrderId, string State, MessageDto Message, string Received, string SalesTotal, string Currency, bool FinalIssued,
    bool Closed, string? Payment = null);
public sealed record OrderBillingStatesResponse(IReadOnlyList<OrderBillingState> Items);

public sealed record SearchRequest(string Query, int Limit);
public sealed record SearchHit(string Type, Guid Id, string Title, string Subtitle);
public sealed record SearchResponse(IReadOnlyList<SearchHit> Hits);

// ---------- served to Documents: invoice print data (PDF) ----------
public sealed record InvoicePrintRequest(Guid InvoiceId);
public sealed record PrintPartyBlock(string Name, string? Address, string? TaxId, string? RegistrationNumber, string? BankAccount);
public sealed record PrintLine(string OrderNumber, string? Description, string? Code, IReadOnlyDictionary<string, string> Params, string Net,
    string TaxRateCode, string TaxKind, string TaxPercent, string TaxAmount, string? LegalBasisCode);
public sealed record PrintTax(string TaxRateCode, string TaxKind, string Percent, string? LegalBasisCode, string Net, string Tax);
public sealed record PrintAdvance(string Number, string Amount);
public sealed record InvoicePrintData(Guid InvoiceId, string Number, string Kind, string Currency, DateOnly IssueDate, DateOnly? SupplyDate, DateOnly? DueDate,
    PrintPartyBlock Issuer, PrintPartyBlock Client, IReadOnlyList<PrintLine> Lines, IReadOnlyList<PrintTax> TaxBreakdown, string Net, string Tax,
    string Total, IReadOnlyList<PrintAdvance> Advances, string AmountDue, string DefaultLanguage, string? Note);

// ---------- API DTOs ----------
public sealed record IssuerProfileDto(string Name, string? Address, string? TaxId, string? RegistrationNumber, string? BankAccount, string DocumentLanguage);
/// <summary>Either <c>description</c> (user text) or <c>code</c> + <c>params</c> (generated line, translated by the UI).</summary>
public sealed record InvoiceLineDto(Guid OrderId, string OrderNumber, string? Description, string? Code, IReadOnlyDictionary<string, string> Params,
    MoneyDto Amount, string TaxRateCode, TaxKind TaxKind, decimal TaxPercent, MoneyDto TaxAmount, string? LegalBasisCode);
/// <summary>Tax per rate (net, tax) — the legal-basis code of an exemption is translated by the UI.</summary>
public sealed record TaxBreakdownDto(string TaxRateCode, TaxKind Kind, decimal Percent, string? LegalBasisCode, MoneyDto Net, MoneyDto Tax);
public sealed record TaxRateDto(string Code, TaxKind Kind, decimal Percent, string? LegalBasisCode, bool AppliesToInternationalTransport,
    bool IsDomesticDefault, bool IsActive, uint Version);
public sealed record SaveTaxRateRequest(string Code, TaxKind Kind, decimal Percent, string? LegalBasisCode, bool AppliesToInternationalTransport,
    bool IsDomesticDefault, bool IsActive, uint? Version);
public sealed record AdvanceApplicationDto(Guid AdvanceInvoiceId, string AdvanceInvoiceNumber, MoneyDto Amount, DateTimeOffset AppliedAt);
public sealed record InvoiceSummaryDto(Guid Id, string Number, InvoiceKind Kind, InvoiceStatus Status, Guid ClientId, string ClientName,
    IReadOnlyList<string> OrderNumbers, DateOnly IssueDate, DateOnly? DueDate, MoneyDto Total, MoneyDto Paid, MoneyDto Open, bool Overdue);
public sealed record InvoiceDetailDto(Guid Id, string Number, InvoiceKind Kind, InvoiceStatus Status,
    string IssuerName, string? IssuerAddress, string? IssuerTaxId, Guid ClientId, string ClientName, string? ClientAddress, string? ClientTaxId,
    string Currency, DateOnly IssueDate, DateOnly? SupplyDate, DateOnly? DueDate, IReadOnlyList<InvoiceLineDto> Lines, MoneyDto NetTotal,
    IReadOnlyList<TaxBreakdownDto> TaxBreakdown, MoneyDto TaxTotal, MoneyDto Total, IReadOnlyList<AdvanceApplicationDto> AdvancesApplied, MoneyDto AmountDue,
    MoneyDto Paid, MoneyDto Open, DateTimeOffset IssuedAt, string IssuedBy, string? Note, bool Overdue);
/// <summary><c>taxRateCode</c> overrides the automatic choice (international exemption vs domestic default).</summary>
public sealed record IssueFinalInvoiceRequest(Guid OrderId, DateOnly? IssueDate, string? TaxRateCode = null);
/// <summary><c>amount</c> is the net amount; tax is added by the rate.</summary>
public sealed record IssueAdvanceInvoiceRequest(Guid OrderId, string Amount, DateOnly? IssueDate, int? DueDays, string? Note, string? TaxRateCode = null);
public sealed record FinalInvoicePreviewDto(Guid OrderId, string OrderNumber, string IssuerName, string? IssuerAddress, string? IssuerTaxId,
    Guid ClientId, string ClientName, string? ClientAddress, string? ClientTaxId, string Currency, DateOnly SupplyDate,
    IReadOnlyList<InvoiceLineDto> Lines, MoneyDto NetTotal, IReadOnlyList<TaxBreakdownDto> TaxBreakdown, MoneyDto TaxTotal, MoneyDto Total,
    IReadOnlyList<AdvanceApplicationDto> Advances,
    MoneyDto AmountDue, IReadOnlyList<Precondition> Preconditions, bool CanIssue, string NextNumber, Guid? ExistingFinalInvoiceId);

public sealed record PaymentDto(Guid Id, string Number, Guid ClientId, string ClientName, DateOnly ReceivedOn, MoneyDto Amount, MoneyDto Allocated,
    MoneyDto Unallocated, string? Reference, IReadOnlyList<PaymentAllocationDto> Allocations, uint Version);
public sealed record PaymentAllocationDto(Guid Id, Guid InvoiceId, string InvoiceNumber, MoneyDto Amount, DateTimeOffset AllocatedAt, string AllocatedBy);
public sealed record CreatePaymentRequest(Guid ClientId, DateOnly ReceivedOn, MoneyDto Amount, string? Reference);
public sealed record AllocatePaymentRequest(Guid InvoiceId, string Amount);
/// <summary>kind = advance (moved from the advance invoice <c>reference</c>) | payment (<c>reference</c> = payment number).</summary>
public sealed record InvoicePaymentRowDto(string Kind, string Reference, DateOnly Date, MoneyDto Applied, MoneyDto Remaining, Guid? PaymentId, Guid? SourceInvoiceId);
public sealed record InvoicePaymentsDto(Guid InvoiceId, string Number, MoneyDto Total, IReadOnlyList<InvoicePaymentRowDto> Rows, MoneyDto Received,
    MoneyDto Open, MoneyDto ClientFreeCredit);

public sealed record CostDto(Guid Id, Guid OrderId, string OrderNumber, Guid? TripId, string? TripNumber, string Description, Guid? SupplierId,
    string? SupplierName, CostBasis Basis, MoneyDto Amount, string? IncomingInvoiceNumber, Guid? IncomingDocumentId, MoneyDto? OriginalAmount, string? AdjustmentReason,
    DateTimeOffset CreatedAt, uint Version, string? CostTypeCode = null);
public sealed record SaveCostRequest(Guid OrderId, Guid? TripId, string Description, Guid? SupplierId, CostBasis Basis, MoneyDto Amount, uint? Version,
    string? CostTypeCode = null);
public sealed record LinkIncomingInvoiceRequest(string InvoiceNumber, string Amount, string? Reason, Guid? DocumentId, string? Currency = null);
/// <summary>
/// File-drop flow on a trip settlement: send the uploaded document (uploadDocument kind=incomingInvoice) and, now or later,
/// the supplier invoice number, amount and currency. <c>costId</c> is needed only when the trip has several open costs.
/// </summary>
public sealed record SettlementIncomingInvoiceRequest(Guid? CostId, Guid? DocumentId, string? InvoiceNumber, string? Amount, string? Currency,
    string? Reason, Guid? SupplierId);
public sealed record RevenueAllocationDto(Guid? TripId, string? TripNumber, MoneyDto Amount);
public sealed record SetRevenueAllocationsRequest(IReadOnlyList<RevenueAllocationInput> Allocations);
public sealed record RevenueAllocationInput(Guid? TripId, string Amount);
/// <summary>equalPerTrip | proportionalToCost | palletKm. <c>directAmount</c> stays on the order (e.g. transshipment fee); apply=false only previews.</summary>
public enum RevenueAllocationRule { EqualPerTrip, ProportionalToCost, PalletKm }
public sealed record ComputeRevenueAllocationRequest(RevenueAllocationRule Rule, string? DirectAmount, bool Apply);

/// <summary>Sales split: by trip (tripNumber; null = directly on the order) or, before any split, by sales line (description).</summary>
public sealed record AmountBreakdownDto(Guid? TripId, string? TripNumber, string? Description, MoneyDto Amount, CostBasis Basis);
public sealed record OrderFinanceDto(Guid OrderId, string OrderNumber, string Currency,
    MoneyDto SalesTotal, IReadOnlyList<AmountBreakdownDto> SalesBreakdown,
    MoneyDto CostsTotal, MoneyDto CostsEstimate, MoneyDto CostsContracted, MoneyDto CostsActual, IReadOnlyList<CostDto> Costs,
    MoneyDto Contribution, MoneyDto ContributionIncludesEstimate,
    IReadOnlyList<InvoiceSummaryDto> Invoices, MoneyDto Received, MoneyDto Open, bool FinalInvoiceIssued, Guid? FinalInvoiceId);

public sealed record SettlementCostRowDto(Guid CostId, string Description, CostBasis Basis, MoneyDto CostAmount, MoneyDto? OnThisTrip);
public sealed record SettlementRevenuePartDto(Guid OrderId, string OrderNumber, MoneyDto OrderTotal, IReadOnlyList<RevenueAllocationDto> Allocations);
public sealed record SettlementDto(Guid Id, Guid TripId, string TripNumber, int VersionNo, SettlementStatus Status, string Currency,
    string? Route, string CarrierType, string? CarrierName, IReadOnlyList<string> OrderNumbers, MoneyDto Revenue,
    IReadOnlyList<SettlementRevenuePartDto> RevenueParts, MoneyDto CostBasis, IReadOnlyList<CostBasis> CostBases, bool AwaitingIncomingInvoice,
    MoneyDto Contribution, IReadOnlyList<SettlementCostRowDto> Costs, MoneyDto CostsOnTrip, MoneyDto UnallocatedRemainder,
    DateTimeOffset? OperationallyCompletedAt, DateTimeOffset? ClosedAt, string? ClosedBy, bool OrderReadyForInvoicing, uint Version);
public sealed record SettlementSummaryDto(Guid Id, Guid TripId, string TripNumber, int VersionNo, SettlementStatus Status, MoneyDto Revenue,
    MoneyDto CostBasis, MoneyDto Contribution, DateTimeOffset? OperationallyCompletedAt);
