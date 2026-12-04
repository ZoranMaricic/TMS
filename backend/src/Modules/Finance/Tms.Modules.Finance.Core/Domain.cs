using Tms.Shared.Abstractions.Exceptions;
using Tms.Shared.Abstractions.Kernel;

namespace Tms.Modules.Finance.Core;

public enum InvoiceKind { Proforma, Advance, Final }
public enum InvoiceStatus { Issued, Cancelled }
public enum CostBasis { Estimate, Contracted, Actual }
public enum SettlementStatus { Open, Closed }

public sealed class Invoice
{
    public Guid Id { get; set; }
    public string Number { get; set; } = "";
    public InvoiceKind Kind { get; set; }
    public InvoiceStatus Status { get; set; }
    public Guid ClientId { get; set; }
    public string ClientName { get; set; } = "";
    public string? ClientAddress { get; set; }
    public string? ClientTaxId { get; set; }
    public string IssuerName { get; set; } = "";
    public string? IssuerAddress { get; set; }
    public string? IssuerTaxId { get; set; }
    public string Currency { get; set; } = "EUR";
    public DateOnly IssueDate { get; set; }
    public DateOnly? SupplyDate { get; set; }
    public DateOnly? DueDate { get; set; }
    public decimal NetTotal { get; set; }
    public decimal TaxTotal { get; set; }
    public decimal Total { get; set; }
    public DateTimeOffset IssuedAt { get; set; }
    public string IssuedBy { get; set; } = "";
    public string? Note { get; set; }
    public uint Version { get; set; }
    public List<InvoiceLine> Lines { get; set; } = [];
    public List<AdvanceApplication> AdvanceApplications { get; set; } = [];

    public decimal AppliedAdvances => AdvanceApplications.Sum(a => a.Amount);

    public void RecalculateTotals()
    {
        NetTotal = Lines.Sum(l => l.Amount);
        TaxTotal = Lines.Sum(l => l.TaxAmount);
        Total = NetTotal + TaxTotal;
    }
    /// <summary>Amount the client still has to pay against this document before payment allocations.</summary>
    public decimal AmountDue => Kind == InvoiceKind.Proforma ? 0m : Total - AppliedAdvances;

    /// <summary>Open = due − payments allocated to this invoice. Proforma never carries a receivable.</summary>
    public decimal OpenAmount(decimal allocatedToThis) => Status == InvoiceStatus.Cancelled ? 0m : AmountDue - allocatedToThis;
}

public sealed class InvoiceLine
{
    public Guid Id { get; set; }
    public Guid InvoiceId { get; set; }
    public Guid OrderId { get; set; }
    public string OrderNumber { get; set; } = "";
    public int Sort { get; set; }
    /// <summary>User-entered text (from the order's sales lines); empty when the line is generated (see <see cref="Code"/>).</summary>
    public string Description { get; set; } = "";
    /// <summary>Generated line: advance_for_order | proforma_for_order (UI translates; params in <see cref="Params"/>).</summary>
    public string? Code { get; set; }
    public string Params { get; set; } = "{}";
    /// <summary>Net amount of the line.</summary>
    public decimal Amount { get; set; }
    public string TaxRateCode { get; set; } = "";
    public TaxKind TaxKind { get; set; }
    public decimal TaxPercent { get; set; }
    public decimal TaxAmount { get; set; }
    public string? LegalBasisCode { get; set; }

    public void ApplyTax(TaxRate rate)
    {
        TaxRateCode = rate.Code; TaxKind = rate.Kind; TaxPercent = rate.Percent; LegalBasisCode = rate.LegalBasisCode;
        TaxAmount = TaxCalculator.Apply(Amount, rate).Tax;
    }
}

/// <summary>The paid part of an advance invoice moved onto the final invoice. Unique per advance invoice: applied once.</summary>
public sealed class AdvanceApplication
{
    public Guid Id { get; set; }
    public Guid FinalInvoiceId { get; set; }
    public Guid AdvanceInvoiceId { get; set; }
    public string AdvanceInvoiceNumber { get; set; } = "";
    public decimal Amount { get; set; }
    public DateTimeOffset AppliedAt { get; set; }
}

/// <summary>T19: at most one final invoice per order (primary key = order_id).</summary>
public sealed class OrderFinalization
{
    public Guid OrderId { get; set; }
    public Guid InvoiceId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class Payment
{
    public Guid Id { get; set; }
    public string Number { get; set; } = "";
    public Guid ClientId { get; set; }
    public string ClientName { get; set; } = "";
    public DateOnly ReceivedOn { get; set; }
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "EUR";
    public string? Reference { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public uint Version { get; set; }
    public List<PaymentAllocation> Allocations { get; set; } = [];

    public decimal Allocated => Allocations.Sum(a => a.Amount);
    public decimal Unallocated => Amount - Allocated;

    public static Payment Create(Guid id, string number, Guid clientId, string clientName, DateOnly receivedOn, decimal amount, string currency,
        string? reference, DateTimeOffset now)
    {
        if (amount <= 0) throw new ValidationException("invalid_amount", "The payment amount must be greater than 0.");
        return new Payment
        {
            Id = id, Number = number, ClientId = clientId, ClientName = clientName, ReceivedOn = receivedOn, Amount = amount,
            Currency = currency, Reference = reference, CreatedAt = now,
        };
    }

    /// <summary>
    /// T21: an allocation never exceeds what is left on the payment nor what is open on the invoice; same currency, same client.
    /// <paramref name="allocatedToInvoice"/> = everything already allocated to the invoice (from all payments).
    /// </summary>
    public PaymentAllocation Allocate(Invoice invoice, decimal amount, decimal allocatedToInvoice, DateTimeOffset now, string by)
    {
        if (amount <= 0) throw new ValidationException("invalid_amount", "The allocated amount must be greater than 0.");
        if (decimal.Round(amount, 2) != amount) throw new ValidationException("invalid_amount", "The amount may have at most 2 decimal places.");
        if (invoice.Kind == InvoiceKind.Proforma)
            throw new ValidationException("proforma_not_payable", $"{invoice.Number} is a proforma invoice; allocate payments to an advance or final invoice.")
                .P("invoice", invoice.Number);
        if (invoice.Status != InvoiceStatus.Issued) throw new ConflictException("invoice_not_issued", $"Invoice {invoice.Number} is not issued.").P("invoice", invoice.Number);
        if (invoice.Currency != Currency)
            throw new ValidationException("currency_mismatch", $"The payment is in {Currency}, the invoice in {invoice.Currency}.")
                .P("currency", Currency).P("invoiceCurrency", invoice.Currency);
        if (invoice.ClientId != ClientId)
            throw new ValidationException("client_mismatch", "The payment and the invoice belong to different clients.");
        if (amount > Unallocated)
            throw new ConflictException("exceeds_payment", $"Only {MessageDto.Money(Unallocated)} {Currency} is left on payment {Number}.")
                .P("payment", Number).P("unallocated", MessageDto.Money(Unallocated)).P("currency", Currency);
        var open = invoice.OpenAmount(allocatedToInvoice);
        if (amount > open)
            throw new ConflictException("exceeds_open_amount", $"Only {MessageDto.Money(open)} {invoice.Currency} is open on invoice {invoice.Number}.")
                .P("invoice", invoice.Number).P("openAmount", MessageDto.Money(open)).P("currency", invoice.Currency);
        var a = new PaymentAllocation
        {
            Id = Guid.CreateVersion7(), PaymentId = Id, InvoiceId = invoice.Id, Amount = amount, AllocatedAt = now, AllocatedBy = by,
        };
        Allocations.Add(a);
        return a;
    }
}

public sealed class PaymentAllocation
{
    public Guid Id { get; set; }
    public Guid PaymentId { get; set; }
    public Guid InvoiceId { get; set; }
    public decimal Amount { get; set; }
    public DateTimeOffset AllocatedAt { get; set; }
    public string AllocatedBy { get; set; } = "";
}

public sealed record OrderBillingSnapshot(Guid OrderId, string Number, Guid ClientId, string ClientName, string Currency,
    IReadOnlyList<(string Description, decimal Amount)> SalesLines, bool Delivered, DateTimeOffset? DeliveredAt, bool DocumentsAccepted,
    IReadOnlyList<string> DocumentsMissing, IReadOnlyList<string> DocumentsPending, IReadOnlyList<int>? DocumentsMissingLegs = null);

public sealed record AdvanceCandidate(Guid InvoiceId, string Number, decimal Paid, bool AlreadyApplied);

public sealed record Precondition(string Code, bool Ok, IReadOnlyDictionary<string, string> Params);

/// <summary>Builds the final invoice for one order: preconditions, lines, advances applied exactly once.</summary>
public static class FinalInvoicePolicy
{
    public static IReadOnlyList<Precondition> Preconditions(OrderBillingSnapshot order, bool alreadyFinalized) =>
    [
        new("delivered", order.Delivered, MessageDto.P(("deliveredAt", order.DeliveredAt))),
        new("documents", order.DocumentsAccepted, MessageDto.P(("missing", order.DocumentsMissing), ("pending", order.DocumentsPending),
            ("legs", order.DocumentsMissingLegs?.Select(x => x.ToString())))),
        new("not_finalized", !alreadyFinalized, MessageDto.P(("order", order.Number))),
        new("sales_lines", order.SalesLines.Count > 0, MessageDto.P(("count", order.SalesLines.Count))),
    ];

    public static Invoice Build(OrderBillingSnapshot order, bool alreadyFinalized, IReadOnlyList<AdvanceCandidate> advances,
        Guid invoiceId, string number, DateOnly issueDate, int paymentTermsDays, DateTimeOffset now, string by, TaxRate taxRate)
    {
        var failed = Preconditions(order, alreadyFinalized).Where(p => !p.Ok).ToList();
        if (alreadyFinalized)
            throw new ConflictException("order_already_finalized", $"Order {order.Number} is already on a final invoice.").P("order", order.Number);
        if (failed.Count > 0)
            throw new ValidationException("final_invoice_preconditions", "Final invoice preconditions are not met: " + string.Join(", ", failed.Select(f => f.Code)) + ".")
                .P("failed", failed.Select(f => f.Code)).P("missingDocuments", order.DocumentsMissing)
                .With("preconditions", Preconditions(order, alreadyFinalized));

        var invoice = new Invoice
        {
            Id = invoiceId, Number = number, Kind = InvoiceKind.Final, Status = InvoiceStatus.Issued, ClientId = order.ClientId,
            ClientName = order.ClientName, Currency = order.Currency, IssueDate = issueDate,
            SupplyDate = order.DeliveredAt is { } d ? DateOnly.FromDateTime(d.UtcDateTime) : issueDate,
            DueDate = issueDate.AddDays(paymentTermsDays), IssuedAt = now, IssuedBy = by,
        };
        var sort = 1;
        foreach (var (description, amount) in order.SalesLines)
            invoice.Lines.Add(new InvoiceLine { Id = Guid.CreateVersion7(), InvoiceId = invoiceId, OrderId = order.OrderId, OrderNumber = order.Number, Sort = sort++, Description = description, Amount = amount });
        foreach (var line in invoice.Lines) line.ApplyTax(taxRate);
        invoice.RecalculateTotals();
        foreach (var adv in advances.Where(a => a.Paid > 0))
            ApplyAdvance(invoice, adv, now);
        return invoice;
    }

    /// <summary>The same money moves from the advance invoice to the final one; it is never deducted twice.</summary>
    public static void ApplyAdvance(Invoice final, AdvanceCandidate advance, DateTimeOffset now)
    {
        if (final.Kind != InvoiceKind.Final) throw new ValidationException("not_final", "An advance can only be applied to a final invoice.");
        if (advance.AlreadyApplied || final.AdvanceApplications.Any(a => a.AdvanceInvoiceId == advance.InvoiceId))
            throw new ConflictException("advance_already_applied", $"Advance {advance.Number} has already been applied.").P("invoice", advance.Number);
        if (final.AppliedAdvances + advance.Paid > final.Total)
            throw new ValidationException("advance_exceeds_total", "Applied advances cannot exceed the invoice total.");
        final.AdvanceApplications.Add(new AdvanceApplication
        {
            Id = Guid.CreateVersion7(), FinalInvoiceId = final.Id, AdvanceInvoiceId = advance.InvoiceId, AdvanceInvoiceNumber = advance.Number,
            Amount = advance.Paid, AppliedAt = now,
        });
    }
}

public sealed class Cost
{
    public Guid Id { get; set; }
    public Guid OrderId { get; set; }
    public string OrderNumber { get; set; } = "";
    public Guid? TripId { get; set; }
    public string? TripNumber { get; set; }
    public string Description { get; set; } = "";
    /// <summary>Code list costTypes (optional).</summary>
    public string? CostTypeCode { get; set; }
    public Guid? SupplierId { get; set; }
    public string? SupplierName { get; set; }
    public CostBasis Basis { get; set; }
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "EUR";
    public string? IncomingInvoiceNumber { get; set; }
    /// <summary>The uploaded supplier invoice file (Documents module), possibly before its fields are filled in.</summary>
    public Guid? IncomingDocumentId { get; set; }
    /// <summary>Amount before reconciliation with the supplier invoice (null when it matched).</summary>
    public decimal? OriginalAmount { get; set; }
    public string? AdjustmentReason { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public uint Version { get; set; }

    /// <summary>Linking the supplier invoice turns the basis into Actual; it never adds a second cost.</summary>
    public void LinkIncomingInvoice(string invoiceNumber, decimal amount, string? reason)
    {
        if (string.IsNullOrWhiteSpace(invoiceNumber)) throw new ValidationException("invoice_number_required", "Enter the supplier invoice number.");
        if (amount != Amount)
        {
            if (string.IsNullOrWhiteSpace(reason))
                throw new ValidationException("reason_required", $"The invoice amount ({MessageDto.Money(amount)}) differs from the cost ({MessageDto.Money(Amount)}); enter a reason.")
                    .P("invoiceAmount", MessageDto.Money(amount)).P("costAmount", MessageDto.Money(Amount));
            OriginalAmount = Amount;
            AdjustmentReason = reason;
            Amount = amount;
        }
        IncomingInvoiceNumber = invoiceNumber;
        Basis = CostBasis.Actual;
    }
}

/// <summary>How an order's sales are attributed to its trips (TripId null = directly on the order).</summary>
public sealed class RevenueAllocation
{
    public Guid Id { get; set; }
    public Guid OrderId { get; set; }
    public Guid? TripId { get; set; }
    public string? TripNumber { get; set; }
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "EUR";
}

/// <summary>Trip settlement. A closed settlement is immutable; later costs go to a corrective version.</summary>
public sealed class TripSettlement
{
    public Guid Id { get; set; }
    public Guid TripId { get; set; }
    public string TripNumber { get; set; } = "";
    public int VersionNo { get; set; } = 1;
    public SettlementStatus Status { get; set; }
    public string Currency { get; set; } = "EUR";
    public decimal Revenue { get; set; }
    public decimal CostBasisTotal { get; set; }
    public decimal Contribution { get; set; }
    public string? Route { get; set; }
    /// <summary>own | subcontracted</summary>
    public string CarrierType { get; set; } = "own";
    /// <summary>Vehicle registration (own) or subcontractor name.</summary>
    public string? CarrierName { get; set; }
    public List<Guid> OrderIds { get; set; } = [];
    public DateTimeOffset? OperationallyCompletedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ClosedAt { get; set; }
    public string? ClosedBy { get; set; }
    public uint Version { get; set; }

    public void Recalculate(decimal revenue, decimal costs)
    {
        if (Status == SettlementStatus.Closed) throw new ConflictException("settlement_closed", $"Settlement {TripNumber} v{VersionNo} is closed.").P("trip", TripNumber).P("version", VersionNo);
        Revenue = revenue; CostBasisTotal = costs; Contribution = revenue - costs;
    }

    public void Close(DateTimeOffset now, string by)
    {
        if (Status == SettlementStatus.Closed) throw new ConflictException("settlement_closed", "The settlement is already closed.").P("trip", TripNumber).P("version", VersionNo);
        Status = SettlementStatus.Closed; ClosedAt = now; ClosedBy = by;
    }

    public TripSettlement Corrective(DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(), TripId = TripId, TripNumber = TripNumber, VersionNo = VersionNo + 1, Status = SettlementStatus.Open,
        Currency = Currency, Route = Route, CarrierType = CarrierType, CarrierName = CarrierName, OrderIds = [.. OrderIds],
        OperationallyCompletedAt = OperationallyCompletedAt, CreatedAt = now,
    };
}

public sealed class IssuerProfile
{
    public int Id { get; set; } = 1;
    public string Name { get; set; } = "";
    public string? Address { get; set; }
    public string? TaxId { get; set; }
    public string? RegistrationNumber { get; set; }
    public string? BankAccount { get; set; }
    /// <summary>Default language of printed documents (invoice PDFs): sr | en.</summary>
    public string DocumentLanguage { get; set; } = "sr";
}
