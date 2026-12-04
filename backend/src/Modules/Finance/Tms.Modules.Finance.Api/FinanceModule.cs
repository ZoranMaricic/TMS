using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Tms.Modules.Finance.Application;
using Tms.Modules.Finance.Core;
using Tms.Modules.Finance.Infrastructure;
using Tms.Shared.Abstractions.Auth;
using Tms.Shared.Abstractions.Modules;
using Tms.Shared.Infrastructure.Web;

namespace Tms.Modules.Finance.Api;

public sealed record CloseSettlementRequest(uint? Version);

public sealed class FinanceModule : IModule
{
    public string Name => "finance";

    public void Register(IServiceCollection services, IConfiguration configuration) => services.AddFinanceInfrastructure();

    public void MapEndpoints(IEndpointRouteBuilder e)
    {
        TreasuryEndpoints.Map(e);
        var f = e.MapApiGroup("/api/finance", "Finance", Policies.FinanceRead);
        f.MapGet("/orders/{orderId:guid}/summary", async (Guid orderId, CostService s, CancellationToken ct) => TypedResults.Ok(await s.OrderSummaryAsync(orderId, ct)))
            .WithName("getOrderFinance").WithSummary("Order finance summary (sales, costs by basis, contribution, invoices, payments)");
        f.MapGet("/orders/{orderId:guid}/revenue-allocations", async (Guid orderId, CostService s, CancellationToken ct) => TypedResults.Ok(await s.RevenueAllocationsAsync(orderId, ct)))
            .WithName("listRevenueAllocations");
        f.MapPut("/orders/{orderId:guid}/revenue-allocations", async (Guid orderId, SetRevenueAllocationsRequest r, CostService s, CancellationToken ct) =>
            TypedResults.Ok(await s.SetRevenueAllocationsAsync(orderId, r, ct))).WithName("setRevenueAllocations").RequireAuthorization(Policies.FinanceWrite);

        f.MapGet("/issuer-profile", async (InvoiceService s, CancellationToken ct) => TypedResults.Ok(await s.IssuerAsync(ct)))
            .WithName("getIssuerProfile").WithSummary("Company data printed on invoices, and the default document language (sr | en)");
        f.MapPut("/issuer-profile", async (IssuerProfileDto r, InvoiceService s, CancellationToken ct) => TypedResults.Ok(await s.SaveIssuerAsync(r, ct)))
            .WithName("updateIssuerProfile").RequireAuthorization(Policies.FinanceWrite);
        f.MapGet("/tax-rates", async (TaxService s, CancellationToken ct) => TypedResults.Ok(await s.ListAsync(ct)))
            .WithName("listTaxRates").WithSummary("Tax rules of the company (defaults must be confirmed by the accountant)");
        f.MapPost("/tax-rates", async (SaveTaxRateRequest r, TaxService s, CancellationToken ct) => TypedResults.Ok(await s.SaveAsync(null, r, ct)))
            .WithName("createTaxRate").RequireAuthorization(Policies.FinanceWrite);
        f.MapPut("/tax-rates/{code}", async (string code, SaveTaxRateRequest r, TaxService s, CancellationToken ct) => TypedResults.Ok(await s.SaveAsync(code, r, ct)))
            .WithName("updateTaxRate").RequireAuthorization(Policies.FinanceWrite);

        f.MapPost("/orders/{orderId:guid}/revenue-allocations/compute", async (Guid orderId, ComputeRevenueAllocationRequest r, CostService s, CancellationToken ct) =>
                TypedResults.Ok(await s.ComputeRevenueAllocationsAsync(orderId, r, ct)))
            .WithName("computeRevenueAllocations").WithSummary("Split the order's sales across trips by a rule (preview or apply); override manually with setRevenueAllocations")
            .RequireAuthorization(Policies.FinanceWrite);

        f.MapGet("/costs", async (Guid? orderId, Guid? tripId, CostService s, CancellationToken ct) => TypedResults.Ok(await s.ListAsync(orderId, tripId, ct)))
            .WithName("listCosts");
        f.MapPost("/costs", async (SaveCostRequest r, CostService s, CancellationToken ct) => TypedResults.Ok(await s.SaveAsync(null, r, ct)))
            .WithName("recordCost").RequireAuthorization(Policies.FinanceWrite).WithIdempotency();
        f.MapPut("/costs/{id:guid}", async (Guid id, SaveCostRequest r, CostService s, CancellationToken ct) => TypedResults.Ok(await s.SaveAsync(id, r, ct)))
            .WithName("updateCost").RequireAuthorization(Policies.FinanceWrite);
        f.MapPost("/costs/{id:guid}/incoming-invoice", async (Guid id, LinkIncomingInvoiceRequest r, CostService s, CancellationToken ct) =>
                TypedResults.Ok(await s.LinkIncomingInvoiceAsync(id, r, ct)))
            .WithName("linkIncomingInvoice").WithSummary("Link the supplier invoice to the existing cost (basis → Stvarno; never a second cost)")
            .RequireAuthorization(Policies.FinanceWrite);

        f.MapGet("/settlements", async (SettlementStatus? status, Guid? tripId, SettlementService s, CancellationToken ct) => TypedResults.Ok(await s.ListAsync(status, tripId, ct)))
            .WithName("listSettlements");
        f.MapGet("/settlements/{id:guid}", async (Guid id, SettlementService s, CancellationToken ct) => TypedResults.Ok(await s.GetAsync(id, ct)))
            .WithName("getSettlement").WithSummary("Trip settlement");
        f.MapPost("/settlements/{id:guid}/close", async (Guid id, CloseSettlementRequest? r, SettlementService s, CancellationToken ct) =>
            TypedResults.Ok(await s.CloseAsync(id, r?.Version, ct))).WithName("closeSettlement").RequireAuthorization(Policies.FinanceWrite);
        f.MapPost("/settlements/{id:guid}/incoming-invoice", async (Guid id, SettlementIncomingInvoiceRequest r, SettlementService s, CancellationToken ct) =>
                TypedResults.Ok(await s.LinkIncomingInvoiceAsync(id, r, ct)))
            .WithName("linkSettlementIncomingInvoice")
            .WithSummary("Attach the carrier's invoice to the trip settlement: uploaded document and/or number, amount, currency (fill in later is allowed)")
            .RequireAuthorization(Policies.FinanceWrite).WithIdempotency();
        f.MapPost("/trips/{tripId:guid}/settlement", async (Guid tripId, SettlementService s, CancellationToken ct) => TypedResults.Ok(await s.OpenForTripAsync(tripId, ct)))
            .WithName("openTripSettlement").WithSummary("Open the trip settlement (normally opened automatically when the trip completes)")
            .RequireAuthorization(Policies.FinanceWrite);

        var inv = e.MapApiGroup("/api/invoices", "Invoices", Policies.FinanceRead);
        inv.MapGet("/", async (Guid? orderId, Guid? clientId, InvoiceKind? kind, bool? overdue, bool? open, InvoiceService s, CancellationToken ct) =>
            TypedResults.Ok(await s.ListAsync(orderId, clientId, kind, overdue, open, ct))).WithName("listInvoices");
        inv.MapGet("/by-number/{number}", async (string number, InvoiceService s, CancellationToken ct) => TypedResults.Ok(await s.GetByNumberAsync(number, ct)))
            .WithName("getInvoiceByNumber");
        inv.MapGet("/{id:guid}", async (Guid id, InvoiceService s, CancellationToken ct) => TypedResults.Ok(await s.GetAsync(id, ct))).WithName("getInvoice");
        inv.MapGet("/{id:guid}/payments", async (Guid id, InvoiceService s, CancellationToken ct) => TypedResults.Ok(await s.PaymentsAsync(id, ct)))
            .WithName("getInvoicePayments").WithSummary("Collection: advance moved + payments applied, with running remainder");
        inv.MapGet("/final-preview", async (Guid orderId, string? taxRateCode, InvoiceService s, CancellationToken ct) =>
                TypedResults.Ok(await s.PreviewFinalAsync(orderId, ct, taxRateCode)))
            .WithName("previewFinalInvoice").WithSummary("Final invoice draft: lines, advances, preconditions and the number that will be assigned");
        inv.MapPost("/final", async (IssueFinalInvoiceRequest r, InvoiceService s, CancellationToken ct) => TypedResults.Ok(await s.IssueFinalAsync(r, ct)))
            .WithName("issueFinalInvoice").WithSummary("Issue the final invoice (one per order; number assigned now)")
            .RequireAuthorization(Policies.FinanceWrite).WithIdempotency();
        inv.MapPost("/advance", async (IssueAdvanceInvoiceRequest r, InvoiceService s, CancellationToken ct) => TypedResults.Ok(await s.IssueAdvanceAsync(r, InvoiceKind.Advance, ct)))
            .WithName("issueAdvanceInvoice").RequireAuthorization(Policies.FinanceWrite).WithIdempotency();
        inv.MapPost("/proforma", async (IssueAdvanceInvoiceRequest r, InvoiceService s, CancellationToken ct) => TypedResults.Ok(await s.IssueAdvanceAsync(r, InvoiceKind.Proforma, ct)))
            .WithName("issueProforma").WithSummary("Issue a proforma invoice (does not increase sales)").RequireAuthorization(Policies.FinanceWrite).WithIdempotency();

        var pay = e.MapApiGroup("/api/payments", "Payments", Policies.FinanceRead);
        pay.MapGet("/", async (Guid? clientId, bool? unallocated, PaymentService s, CancellationToken ct) => TypedResults.Ok(await s.ListAsync(clientId, unallocated, ct)))
            .WithName("listPayments");
        pay.MapGet("/{id:guid}", async (Guid id, PaymentService s, CancellationToken ct) => TypedResults.Ok(await s.GetAsync(id, ct))).WithName("getPayment");
        pay.MapPost("/", async (CreatePaymentRequest r, PaymentService s, CancellationToken ct) => TypedResults.Ok(await s.CreateAsync(r, ct)))
            .WithName("recordPayment").WithSummary("Record a payment").RequireAuthorization(Policies.FinanceWrite).WithIdempotency();
        pay.MapPost("/{id:guid}/allocations", async (Guid id, AllocatePaymentRequest r, PaymentService s, CancellationToken ct) => TypedResults.Ok(await s.AllocateAsync(id, r, ct)))
            .WithName("allocatePayment").WithSummary("Allocate a payment to an invoice (never more than open on the invoice or left on the payment)")
            .RequireAuthorization(Policies.FinanceWrite).WithIdempotency();
    }
}
