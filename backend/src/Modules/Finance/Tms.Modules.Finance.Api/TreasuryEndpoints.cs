using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Tms.Modules.Finance.Application;
using Tms.Shared.Abstractions.Auth;
using Tms.Shared.Abstractions.Exceptions;
using Tms.Shared.Infrastructure.Web;

namespace Tms.Modules.Finance.Api;

public sealed class BankStatementForm
{
    public required IFormFile File { get; set; }
    public required Guid AccountId { get; set; }
    /// <summary>csv | camt053 (auto-detected when empty).</summary>
    public string? Format { get; set; }
    /// <summary>Statement number (CSV has none; defaults to the statement date).</summary>
    public string? Number { get; set; }
}

public sealed class CardImportForm
{
    public required IFormFile File { get; set; }
}

internal static class TreasuryEndpoints
{
    private const long MaxFile = 10 * 1024 * 1024;

    private static async Task<byte[]> ReadAsync(IFormFile file, CancellationToken ct)
    {
        if (file.Length == 0) throw new ValidationException("file_empty", "The file is empty.");
        if (file.Length > MaxFile) throw new ValidationException("file_too_large", "The file is larger than 10 MB.").P("maxBytes", MaxFile);
        using var ms = new MemoryStream();
        await file.CopyToAsync(ms, ct);
        return ms.ToArray();
    }

    private static IResult File(Tms.Modules.Finance.Application.FileResult f) => TypedResults.File(f.Content, f.ContentType, f.FileName);

    public static void Map(IEndpointRouteBuilder e)
    {
        var f = e.MapApiGroup("/api/finance", "Banks", Policies.FinanceRead);
        const string W = Policies.FinanceWrite;

        // ---- Banks ----
        f.MapGet("/bank-accounts", async (BankService s, CancellationToken ct) => TypedResults.Ok(await s.AccountsAsync(ct))).WithName("listBankAccounts");
        f.MapPost("/bank-accounts", async (SaveBankAccountRequest r, BankService s, CancellationToken ct) => TypedResults.Ok(await s.CreateAccountAsync(r, ct)))
            .WithName("createBankAccount").RequireAuthorization(W);
        f.MapPost("/bank-statements", async ([FromForm] BankStatementForm form, BankService s, CancellationToken ct) =>
                TypedResults.Ok(await s.ImportAsync(form.AccountId, await ReadAsync(form.File, ct), form.File.FileName, form.Format, form.Number, ct)))
            .WithName("importBankStatement")
            .WithSummary("Import a statement: ISO 20022 camt.053 XML (Serbian e-banking export) or CSV (date, counterparty, counterpartyAccount, reference, description, amount, currency). Lines already imported are skipped.")
            .DisableAntiforgery().RequireAuthorization(W);
        f.MapGet("/bank-transactions", async (Guid? accountId, string? status, bool? unmatched, BankService s, CancellationToken ct) =>
                TypedResults.Ok(await s.TransactionsAsync(accountId, status, unmatched, ct)))
            .WithName("listBankTransactions").WithSummary("Statement lines with a matching suggestion (status = open | matched | recordedAsCost; unmatched=true: open without a suggestion)");
        f.MapGet("/bank-transactions/kpis", async (BankService s, CancellationToken ct) => TypedResults.Ok(await s.KpisAsync(ct))).WithName("getBankKpis");
        f.MapPost("/bank-transactions/{id:guid}/match", async (Guid id, MatchInvoiceRequest r, BankService s, CancellationToken ct) =>
                TypedResults.Ok(await s.MatchInvoiceAsync(id, r, ct)))
            .WithName("matchBankTransactionInvoice").WithSummary("Match an incoming payment with an invoice (creates the payment and its allocation)").RequireAuthorization(W);
        f.MapPost("/bank-transactions/{id:guid}/match-cost", async (Guid id, MatchCostRequest r, BankService s, CancellationToken ct) =>
                TypedResults.Ok(await s.MatchCostAsync(id, r, ct)))
            .WithName("matchBankTransactionCost").RequireAuthorization(W);
        f.MapPost("/bank-transactions/{id:guid}/match-payroll", async (Guid id, MatchPayrollRequest r, BankService s, CancellationToken ct) =>
                TypedResults.Ok(await s.MatchPayrollAsync(id, r, ct)))
            .WithName("matchBankTransactionPayroll").WithSummary("Match a salaries payment with an approved payroll (marks the payroll paid)").RequireAuthorization(W);
        f.MapPost("/bank-transactions/{id:guid}/record-cost", async (Guid id, RecordBankCostRequest r, BankService s, CostService costs, CancellationToken ct) =>
                TypedResults.Ok(await s.RecordCostAsync(id, r, costs, ct)))
            .WithName("recordBankTransactionCost").WithSummary("Book the line as a cost (on an order when orderId is given, otherwise as an overhead cost)")
            .RequireAuthorization(W);

        // ---- Payroll ----
        var p = e.MapApiGroup("/api/finance/payroll", "Payroll", Policies.FinanceRead);
        p.MapGet("/runs", async (PayrollService s, CancellationToken ct) => TypedResults.Ok(await s.ListAsync(ct))).WithName("listPayrollRuns");
        p.MapPost("/runs", async (CreatePayrollRunRequest r, PayrollService s, CancellationToken ct) => TypedResults.Ok(await s.CreateAsync(r, ct)))
            .WithName("createPayrollRun").WithSummary("Create the monthly payroll (YYYY-MM); days abroad are computed from completed own trips").RequireAuthorization(W);
        p.MapGet("/runs/{id:guid}", async (Guid id, PayrollService s, CancellationToken ct) => TypedResults.Ok(await s.GetAsync(id, ct))).WithName("getPayrollRun");
        p.MapPut("/runs/{id:guid}/lines/{lineId:guid}", async (Guid id, Guid lineId, UpdatePayrollLineRequest r, PayrollService s, CancellationToken ct) =>
                TypedResults.Ok(await s.UpdateLineAsync(id, lineId, r, ct)))
            .WithName("updatePayrollLine").RequireAuthorization(W);
        p.MapPost("/runs/{id:guid}/recalculate", async (Guid id, PayrollService s, CancellationToken ct) => TypedResults.Ok(await s.RecalculateAsync(id, ct)))
            .WithName("recalculatePayrollRun").RequireAuthorization(W);
        p.MapPost("/runs/{id:guid}/approve", async (Guid id, PayrollService s, CancellationToken ct) => TypedResults.Ok(await s.ApproveAsync(id, ct)))
            .WithName("approvePayrollRun").WithSummary("422 payroll_has_blocking_warnings while blocking warnings remain").RequireAuthorization(W);
        p.MapPost("/runs/{id:guid}/mark-paid", async (Guid id, PayrollService s, CancellationToken ct) => TypedResults.Ok(await s.MarkPaidAsync(id, ct)))
            .WithName("markPayrollRunPaid").RequireAuthorization(W);
        p.MapGet("/runs/{id:guid}/export", async (Guid id, PayrollService s, CancellationToken ct) => File(await s.ExportAsync(id, ct)))
            .WithName("exportPayrollRun").WithSummary("CSV for the accountant (semicolon, UTF-8)").Produces(200, contentType: "text/csv");
        p.MapGet("/runs/{id:guid}/payment-order", async (Guid id, PayrollService s, CancellationToken ct) => File(await s.PaymentOrderAsync(id, ct)))
            .WithName("getPayrollPaymentOrder").WithSummary("Bulk payment order file (CSV, payment code 240)").Produces(200, contentType: "text/csv");
        p.MapGet("/settings", async (PayrollService s, CancellationToken ct) => TypedResults.Ok(await s.GetSettingsAsync(ct))).WithName("getPayrollSettings");
        p.MapPut("/settings", async (SavePayrollSettingsRequest r, PayrollService s, CancellationToken ct) => TypedResults.Ok(await s.SaveSettingsAsync(r, ct)))
            .WithName("updatePayrollSettings").RequireAuthorization(W);
        p.MapGet("/employees/{driverId:guid}", async (Guid driverId, PayrollService s, CancellationToken ct) => TypedResults.Ok(await s.GetEmployeeAsync(driverId, ct)))
            .WithName("getPayrollEmployee");
        p.MapPut("/employees/{driverId:guid}", async (Guid driverId, SavePayrollEmployeeRequest r, PayrollService s, CancellationToken ct) =>
                TypedResults.Ok(await s.SaveEmployeeAsync(driverId, r, ct)))
            .WithName("updatePayrollEmployee").RequireAuthorization(W);

        // ---- Foreign VAT refund + card transactions ----
        var v = e.MapApiGroup("/api/finance", "VatRefund", Policies.FinanceRead);
        v.MapGet("/vat-refunds", async (string? status, VatRefundService s, CancellationToken ct) => TypedResults.Ok(await s.ListAsync(status, ct))).WithName("listVatRefunds");
        v.MapGet("/vat-refunds/kpis", async (VatRefundService s, CancellationToken ct) => TypedResults.Ok(await s.KpisAsync(ct))).WithName("getVatRefundKpis");
        v.MapGet("/vat-refunds/{id:guid}", async (Guid id, VatRefundService s, CancellationToken ct) => TypedResults.Ok(await s.GetAsync(id, ct))).WithName("getVatRefund");
        v.MapPost("/vat-refunds", async (CreateVatRefundRequest r, VatRefundService s, CancellationToken ct) => TypedResults.Ok(await s.CreateAsync(r, ct)))
            .WithName("createVatRefund").WithSummary("New request for a country and an ended period (deadline 30 June of the next year)").RequireAuthorization(W);
        v.MapPut("/vat-refunds/{id:guid}", async (Guid id, UpdateVatRefundRequest r, VatRefundService s, CancellationToken ct) => TypedResults.Ok(await s.UpdateAsync(id, r, ct)))
            .WithName("updateVatRefund").WithSummary("Edit the note about missing documents").RequireAuthorization(W);
        v.MapPost("/vat-refunds/{id:guid}/add-card-receipts", async (Guid id, AddCardReceiptsRequest? r, VatRefundService s, CancellationToken ct) =>
                TypedResults.Ok(await s.AddReceiptsAsync(id, r ?? new(null), ct)))
            .WithName("addVatRefundReceipts").WithSummary("Add card receipts (without ids: every unassigned receipt of the country and period)").RequireAuthorization(W);
        v.MapDelete("/vat-refunds/{id:guid}/lines/{cardTransactionId:guid}", async (Guid id, Guid cardTransactionId, VatRefundService s, CancellationToken ct) =>
                TypedResults.Ok(await s.RemoveLineAsync(id, cardTransactionId, ct)))
            .WithName("removeVatRefundLine").RequireAuthorization(W);
        v.MapPost("/vat-refunds/{id:guid}/submit", async (Guid id, VatRefundService s, CancellationToken ct) => TypedResults.Ok(await s.SubmitAsync(id, ct)))
            .WithName("submitVatRefund").RequireAuthorization(W);
        v.MapPost("/vat-refunds/{id:guid}/decision", async (Guid id, VatRefundDecisionRequest r, VatRefundService s, CancellationToken ct) =>
                TypedResults.Ok(await s.DecisionAsync(id, r, ct)))
            .WithName("recordVatRefundDecision").WithSummary("Record the tax authority's decision (rejection opens a 60-day appeal window)").RequireAuthorization(W);
        v.MapPost("/vat-refunds/{id:guid}/appeal", async (Guid id, VatRefundAppealRequest r, VatRefundService s, CancellationToken ct) =>
                TypedResults.Ok(await s.AppealAsync(id, r, ct)))
            .WithName("appealVatRefund").RequireAuthorization(W);
        v.MapPost("/vat-refunds/{id:guid}/mark-paid", async (Guid id, VatRefundService s, CancellationToken ct) => TypedResults.Ok(await s.MarkPaidAsync(id, ct)))
            .WithName("markVatRefundPaid").RequireAuthorization(W);
        v.MapGet("/card-transactions", async (string? country, DateOnly? from, DateOnly? to, bool? unassigned, CardTransactionService s, CancellationToken ct) =>
                TypedResults.Ok(await s.ListAsync(country, from, to, unassigned, ct)))
            .WithName("listCardTransactions");
        v.MapPost("/card-transactions/import", async ([FromForm] CardImportForm form, CardTransactionService s, CancellationToken ct) =>
                TypedResults.Ok(await s.ImportAsync(await ReadAsync(form.File, ct), ct)))
            .WithName("importCardTransactions")
            .WithSummary("Fuel/toll card CSV: date, provider, country, description, category, vehicle, liters, gross, vat, vatRate, currency, plateOnReceipt")
            .DisableAntiforgery().RequireAuthorization(W);

        // ---- Excise refund ----
        var x = e.MapApiGroup("/api/finance", "ExciseRefund", Policies.FinanceRead);
        x.MapGet("/excise-refunds", async (int? year, ExciseService s, CancellationToken ct) => TypedResults.Ok(await s.ListAsync(year, ct))).WithName("listExciseRefunds");
        x.MapGet("/excise-refunds/{year:int}/{quarter:int}", async (int year, int quarter, ExciseService s, CancellationToken ct) =>
            TypedResults.Ok(await s.GetAsync(year, quarter, ct))).WithName("getExciseRefund");
        x.MapPost("/excise-refunds/{year:int}/{quarter:int}/confirm", async (int year, int quarter, ConfirmExciseRequest r, ExciseService s, CancellationToken ct) =>
                TypedResults.Ok(await s.ConfirmAsync(year, quarter, r, ct)))
            .WithName("confirmExciseConditions").WithSummary("Tick the manual conditions (mileage records kept, specification signed)").RequireAuthorization(W);
        x.MapPost("/excise-refunds/{year:int}/{quarter:int}/submit", async (int year, int quarter, ExciseService s, CancellationToken ct) =>
                TypedResults.Ok(await s.SubmitAsync(year, quarter, ct)))
            .WithName("submitExciseRefund").WithSummary("422 excise_conditions_not_met {failed} / excise_rate_unconfirmed; 409 excise_quarter_not_ended").RequireAuthorization(W);
        x.MapPost("/excise-refunds/{year:int}/{quarter:int}/decision", async (int year, int quarter, ExciseDecisionRequest r, ExciseService s, CancellationToken ct) =>
                TypedResults.Ok(await s.DecisionAsync(year, quarter, r, ct)))
            .WithName("recordExciseDecision").RequireAuthorization(W);
        x.MapPost("/excise-refunds/{year:int}/{quarter:int}/mark-paid", async (int year, int quarter, ExciseService s, CancellationToken ct) =>
                TypedResults.Ok(await s.MarkPaidAsync(year, quarter, ct)))
            .WithName("markExciseRefundPaid").RequireAuthorization(W);
        x.MapGet("/excise-refunds/{year:int}/{quarter:int}/specification", async (int year, int quarter, ExciseService s, CancellationToken ct) =>
                File(await s.SpecificationAsync(year, quarter, ct)))
            .WithName("getExciseSpecification").WithSummary("Receipt specification (CSV)").Produces(200, contentType: "text/csv");
        x.MapGet("/excise-settings", async (ExciseService s, CancellationToken ct) => TypedResults.Ok(await s.GetSettingsAsync(ct))).WithName("getExciseSettings");
        x.MapPut("/excise-settings", async (SaveExciseSettingsRequest r, ExciseService s, CancellationToken ct) => TypedResults.Ok(await s.SaveSettingsAsync(r, ct)))
            .WithName("updateExciseSettings").RequireAuthorization(W);
    }
}
