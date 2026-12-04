using Tms.Modules.Finance.Core;
using Tms.Shared.Abstractions.Exceptions;

namespace Tms.UnitTests;

public class FinanceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid Client = Guid.NewGuid();

    private static OrderBillingSnapshot Order(bool delivered = true, bool docs = true) =>
        new(Guid.NewGuid(), "N-2026-0184", Client, "Klijent Alfa d.o.o.", "EUR",
            [("Prevoz Beograd → Plovdiv, 12 paleta", 1200m), ("Pretovar u Nišu", 40m)], delivered, Now, docs, docs ? [] : ["pod"], []);

    private static Invoice Final(IReadOnlyList<AdvanceCandidate>? advances = null, bool finalized = false) =>
        FinalInvoicePolicy.Build(Order(), finalized, advances ?? [], Guid.NewGuid(), "F-2026-0104", new DateOnly(2026, 12, 1), 15, Now, "Jelena Ilić", Exempt);

    private static TaxRate Exempt => TaxCalculator.Defaults().Single(r => r.Kind == TaxKind.Exempt);
    private static TaxRate Standard => TaxCalculator.Defaults().Single(r => r.IsDomesticDefault);

    [Fact]
    public void Final_invoice_totals_and_advance_is_applied_once()
    {
        var advance = new AdvanceCandidate(Guid.NewGuid(), "AF-0031", 620m, AlreadyApplied: false);
        var invoice = Final([advance]);
        Assert.Equal(1240m, invoice.Total);
        Assert.Equal(620m, invoice.AppliedAdvances);
        Assert.Equal(620m, invoice.AmountDue);
        Assert.Equal(new DateOnly(2026, 12, 16), invoice.DueDate);

        var ex = Assert.Throws<ConflictException>(() => FinalInvoicePolicy.ApplyAdvance(invoice, advance, Now));
        Assert.Equal("advance_already_applied", ex.Code);
        Assert.Equal(620m, invoice.AmountDue);
    }

    [Fact]
    public void Advance_already_applied_on_another_invoice_is_rejected()
    {
        var ex = Assert.Throws<ConflictException>(() => Final([new AdvanceCandidate(Guid.NewGuid(), "AF-0031", 620m, AlreadyApplied: true)]));
        Assert.Equal("advance_already_applied", ex.Code);
    }

    [Fact]
    public void Unpaid_advance_is_not_deducted()
    {
        var invoice = Final([new AdvanceCandidate(Guid.NewGuid(), "AF-0032", 0m, false)]);
        Assert.Equal(1240m, invoice.AmountDue);
        Assert.Empty(invoice.AdvanceApplications);
    }

    [Fact]
    public void Only_one_final_invoice_per_order()
    {
        var ex = Assert.Throws<ConflictException>(() => Final(finalized: true));
        Assert.Equal("order_already_finalized", ex.Code);
        Assert.Contains(FinalInvoicePolicy.Preconditions(Order(), alreadyFinalized: true), p => p.Code == "not_finalized" && !p.Ok);
    }

    [Fact]
    public void Final_invoice_requires_delivery_and_accepted_documents()
    {
        var ex = Assert.Throws<ValidationException>(() =>
            FinalInvoicePolicy.Build(Order(docs: false), false, [], Guid.NewGuid(), "F", new DateOnly(2026, 12, 1), 15, Now, "x", Exempt));
        Assert.Equal("final_invoice_preconditions", ex.Code);
        Assert.Equal("pod", ex.Params["missingDocuments"]);
        Assert.Equal("documents", ex.Params["failed"]);
        Assert.Throws<ValidationException>(() =>
            FinalInvoicePolicy.Build(Order(delivered: false), false, [], Guid.NewGuid(), "F", new DateOnly(2026, 12, 1), 15, Now, "x", Exempt));
    }

    private static Payment Pay(decimal amount, string currency = "EUR", Guid? client = null) =>
        Payment.Create(Guid.NewGuid(), "U-0451", client ?? Client, "Klijent", new DateOnly(2026, 12, 3), amount, currency, null, Now);

    [Fact]
    public void Allocation_never_exceeds_the_open_amount_of_the_invoice()
    {
        var invoice = Final([new AdvanceCandidate(Guid.NewGuid(), "AF-0031", 620m, false)]); // open 620
        var p1 = Pay(400m);
        p1.Allocate(invoice, 400m, allocatedToInvoice: 0m, Now, "J");
        var p2 = Pay(500m);
        var ex = Assert.Throws<ConflictException>(() => p2.Allocate(invoice, 300m, allocatedToInvoice: 400m, Now, "J"));
        Assert.Equal("exceeds_open_amount", ex.Code);
        Assert.Equal("220.00", ex.Params["openAmount"]);

        p2.Allocate(invoice, 220m, allocatedToInvoice: 400m, Now, "J");
        Assert.Equal(0m, invoice.OpenAmount(620m));
        Assert.Equal(280m, p2.Unallocated); // the rest stays as free client credit
        Assert.Throws<ConflictException>(() => p2.Allocate(invoice, 0.01m, allocatedToInvoice: 620m, Now, "J"));
    }

    [Fact]
    public void Allocation_never_exceeds_what_is_left_on_the_payment()
    {
        var invoice = Final();
        var p = Pay(100m);
        p.Allocate(invoice, 60m, 0m, Now, "J");
        var ex = Assert.Throws<ConflictException>(() => p.Allocate(invoice, 50m, 60m, Now, "J"));
        Assert.Equal("exceeds_payment", ex.Code);
        Assert.Equal(40m, p.Unallocated);
    }

    [Fact]
    public void Allocation_rules_currency_client_proforma_and_amount()
    {
        var invoice = Final();
        Assert.Equal("currency_mismatch", Assert.Throws<ValidationException>(() => Pay(100m, "RSD").Allocate(invoice, 10m, 0m, Now, "J")).Code);
        Assert.Equal("client_mismatch", Assert.Throws<ValidationException>(() => Pay(100m, client: Guid.NewGuid()).Allocate(invoice, 10m, 0m, Now, "J")).Code);
        Assert.Throws<ValidationException>(() => Pay(100m).Allocate(invoice, 0m, 0m, Now, "J"));
        Assert.Throws<ValidationException>(() => Pay(100m).Allocate(invoice, 10.001m, 0m, Now, "J"));
        var proforma = new Invoice { Id = Guid.NewGuid(), Number = "PF-0044", Kind = InvoiceKind.Proforma, ClientId = Client, Currency = "EUR", Total = 620m };
        Assert.Equal(0m, proforma.AmountDue);
        Assert.Equal("proforma_not_payable", Assert.Throws<ValidationException>(() => Pay(100m).Allocate(proforma, 10m, 0m, Now, "J")).Code);
        Assert.Throws<ValidationException>(() => Pay(0m));
    }

    [Fact]
    public void Incoming_invoice_changes_basis_and_needs_a_reason_when_amount_differs()
    {
        var cost = new Cost { Id = Guid.NewGuid(), Amount = 720m, Basis = CostBasis.Contracted, Currency = "EUR" };
        Assert.Throws<ValidationException>(() => cost.LinkIncomingInvoice("UF-77", 750m, null));
        Assert.Equal(CostBasis.Contracted, cost.Basis);
        cost.LinkIncomingInvoice("UF-77", 750m, "putarina");
        Assert.Equal(CostBasis.Actual, cost.Basis);
        Assert.Equal(750m, cost.Amount);
        Assert.Equal(720m, cost.OriginalAmount);
        Assert.Equal("putarina", cost.AdjustmentReason);
    }

    [Fact]
    public void Closed_settlement_is_immutable_and_later_changes_go_to_a_corrective_version()
    {
        var s = new TripSettlement { Id = Guid.NewGuid(), TripId = Guid.NewGuid(), TripNumber = "T-0412", Status = SettlementStatus.Open };
        s.Recalculate(900m, 720m);
        Assert.Equal(180m, s.Contribution);
        s.Close(Now, "J");
        Assert.Throws<ConflictException>(() => s.Recalculate(900m, 750m));
        var corrective = s.Corrective(Now);
        Assert.Equal(2, corrective.VersionNo);
        corrective.Recalculate(900m, 750m);
        Assert.Equal(150m, corrective.Contribution);
    }

    [Fact]
    public void Domestic_final_invoice_adds_20_percent_vat_per_line_and_the_advance_is_deducted_gross()
    {
        var advance = new AdvanceCandidate(Guid.NewGuid(), "AF-0031", 744m, false); // 620 net + 20 % paid
        var invoice = FinalInvoicePolicy.Build(Order(), false, [advance], Guid.NewGuid(), "F", new DateOnly(2026, 12, 1), 15, Now, "x", Standard);
        Assert.Equal(1240m, invoice.NetTotal);
        Assert.Equal(248m, invoice.TaxTotal);
        Assert.Equal(1488m, invoice.Total);
        Assert.Equal(744m, invoice.AmountDue);
        Assert.All(invoice.Lines, l => Assert.Equal("vat_standard", l.TaxRateCode));
        Assert.Equal(240m, invoice.Lines[0].TaxAmount);
        Assert.Equal(8m, invoice.Lines[1].TaxAmount);
    }

    [Fact]
    public void International_transport_is_exempt_with_a_legal_basis_code()
    {
        var rate = TaxCalculator.Resolve(TaxCalculator.Defaults(), international: true, overrideCode: null);
        Assert.Equal(TaxKind.Exempt, rate.Kind);
        Assert.Equal("rs_vat_act_art_24_1_7", rate.LegalBasisCode);
        var invoice = Final();
        Assert.Equal(0m, invoice.TaxTotal);
        Assert.Equal(1240m, invoice.Total);
        Assert.All(invoice.Lines, l => Assert.Equal("rs_vat_act_art_24_1_7", l.LegalBasisCode));
    }

    [Fact]
    public void Tax_rate_resolution_override_and_validation()
    {
        var rates = TaxCalculator.Defaults();
        Assert.Equal("vat_standard", TaxCalculator.Resolve(rates, false, null).Code);
        Assert.Equal("vat_reduced", TaxCalculator.Resolve(rates, false, "vat_reduced").Code);
        Assert.Equal("tax_rate_not_found", Assert.Throws<ValidationException>(() => TaxCalculator.Resolve(rates, false, "nope")).Code);
        Assert.Equal(1.67m, TaxCalculator.Apply(8.33m, rates.Single(r => r.Code == "vat_standard")).Tax); // 1.666 → 1.67

        var badExempt = new TaxRate { Code = "exempt_x", Kind = TaxKind.Exempt, Percent = 0 };
        Assert.Equal("exemption_requires_legal_basis", Assert.Throws<ValidationException>(badExempt.Validate).Code);
        var zeroStandard = new TaxRate { Code = "vat_zero", Kind = TaxKind.Standard, Percent = 0 };
        Assert.Equal("invalid_tax_percent", Assert.Throws<ValidationException>(zeroStandard.Validate).Code);
        Assert.Equal("tax_rate_not_configured", Assert.Throws<ValidationException>(() => TaxCalculator.Resolve([], true, null)).Code);
    }
}
