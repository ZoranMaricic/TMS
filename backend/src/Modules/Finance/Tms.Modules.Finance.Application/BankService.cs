using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using Microsoft.EntityFrameworkCore;
using Tms.Modules.Finance.Core;
using Tms.Shared.Abstractions.Auth;
using Tms.Shared.Abstractions.Data;
using Tms.Shared.Abstractions.Exceptions;
using Tms.Shared.Abstractions.Kernel;
using Tms.Shared.Abstractions.Modules;

namespace Tms.Modules.Finance.Application;

/// <summary>One parsed statement line, before it is stored.</summary>
public sealed record ParsedBankLine(DateOnly Date, string? CounterpartyName, string? CounterpartyAccount, string? Reference, string? Description,
    decimal Amount, string Currency, string? BankReference);
public sealed record ParsedStatement(string? Number, DateOnly? Date, string? AccountNumber, decimal? OpeningBalance, decimal? ClosingBalance,
    IReadOnlyList<ParsedBankLine> Lines);

/// <summary>
/// Statement formats. Supported: ISO 20022 camt.053 XML (export of Serbian e-banking: Intesa, Raiffeisen, OTP, AIK, NLB …) and CSV with the
/// columns date, counterparty, counterpartyAccount, reference, description, amount (signed), currency. Not supported: Halcom/Asseco proprietary
/// XML and PDF statements (export camt.053 instead).
/// </summary>
public static class StatementParser
{
    public static ParsedStatement Parse(byte[] content, string? format, string? fileName)
    {
        var text = Encoding.UTF8.GetString(content).TrimStart('﻿');
        var kind = format ?? (text.TrimStart().StartsWith('<') ? "camt053" : "csv");
        return kind switch
        {
            "camt053" => Camt053(text),
            "csv" => FromCsv(text),
            _ => throw new ValidationException("statement_format_unsupported", $"Format '{format}' is not supported (csv, camt053).").P("format", format),
        };
    }

    private static IEnumerable<XElement> All(XElement e, string name) => e.Descendants().Where(x => x.Name.LocalName == name);
    private static XElement? One(XElement? e, params string[] path)
    {
        var cur = e;
        foreach (var p in path) cur = cur?.Elements().FirstOrDefault(x => x.Name.LocalName == p);
        return cur;
    }

    public static ParsedStatement Camt053(string xml)
    {
        XDocument doc;
        try { doc = XDocument.Parse(xml); }
        catch (Exception) { throw new ValidationException("statement_invalid", "The file is not valid XML."); }
        var stmt = All(doc.Root!, "Stmt").FirstOrDefault()
                   ?? throw new ValidationException("statement_invalid", "No camt.053 statement (BkToCstmrStmt/Stmt) found in the file.");
        var acct = One(stmt, "Acct", "Id", "IBAN")?.Value ?? One(stmt, "Acct", "Id", "Othr", "Id")?.Value;
        var number = One(stmt, "ElctrncSeqNb")?.Value ?? One(stmt, "LglSeqNb")?.Value ?? One(stmt, "Id")?.Value;
        DateOnly? date = DateTimeOffset.TryParse(One(stmt, "CreDtTm")?.Value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var cre)
            ? DateOnly.FromDateTime(cre.Date) : null;
        decimal? Bal(string code)
        {
            var b = stmt.Elements().Where(x => x.Name.LocalName == "Bal")
                .FirstOrDefault(x => One(x, "Tp", "CdOrPrtry", "Cd")?.Value == code);
            if (b is null) return null;
            var amt = decimal.Parse(One(b, "Amt")!.Value, CultureInfo.InvariantCulture);
            return One(b, "CdtDbtInd")?.Value == "DBIT" ? -amt : amt;
        }
        var lines = new List<ParsedBankLine>();
        foreach (var n in stmt.Elements().Where(x => x.Name.LocalName == "Ntry"))
        {
            var amtEl = One(n, "Amt")!;
            var amount = decimal.Parse(amtEl.Value, CultureInfo.InvariantCulture);
            var credit = One(n, "CdtDbtInd")?.Value != "DBIT";
            var bookDate = One(n, "BookgDt", "Dt")?.Value ?? One(n, "BookgDt", "DtTm")?.Value?[..10] ?? One(n, "ValDt", "Dt")?.Value;
            var tx = All(n, "TxDtls").FirstOrDefault();
            var party = credit ? "Dbtr" : "Cdtr";
            var name = One(tx, "RltdPties", party, "Nm")?.Value ?? One(tx, "RltdPties", party, "Pty", "Nm")?.Value;
            var account = One(tx, "RltdPties", party + "Acct", "Id", "IBAN")?.Value ?? One(tx, "RltdPties", party + "Acct", "Id", "Othr", "Id")?.Value;
            var reference = One(tx, "RmtInf", "Strd", "CdtrRefInf", "Ref")?.Value;
            var description = One(tx, "RmtInf", "Ustrd")?.Value ?? One(n, "AddtlNtryInf")?.Value;
            lines.Add(new ParsedBankLine(DateOnly.Parse(bookDate ?? date?.ToString("yyyy-MM-dd") ?? throw new ValidationException("statement_invalid", "An entry has no booking date."),
                    CultureInfo.InvariantCulture),
                name, account, reference, description, credit ? amount : -amount, amtEl.Attribute("Ccy")?.Value ?? "RSD",
                One(n, "AcctSvcrRef")?.Value ?? One(tx, "Refs", "AcctSvcrRef")?.Value));
        }
        return new ParsedStatement(number, date ?? lines.Select(l => (DateOnly?)l.Date).Max(), acct, Bal("OPBD"), Bal("CLBD"), lines);
    }

    public static ParsedStatement FromCsv(string text)
    {
        var rows = Csv.Read(text);
        var lines = new List<ParsedBankLine>();
        var rowNo = 1;
        foreach (var r in rows)
        {
            rowNo++;
            var date = Csv.Date(r.GetValueOrDefault("date"))
                       ?? throw new ValidationException("csv_invalid_value", $"Row {rowNo}: invalid date.").P("row", rowNo).P("column", "date");
            var amount = Csv.Decimal(r.GetValueOrDefault("amount"))
                         ?? throw new ValidationException("csv_invalid_value", $"Row {rowNo}: invalid amount.").P("row", rowNo).P("column", "amount");
            lines.Add(new ParsedBankLine(date, Empty(r.GetValueOrDefault("counterparty")), Empty(r.GetValueOrDefault("counterpartyaccount")),
                Empty(r.GetValueOrDefault("reference")), Empty(r.GetValueOrDefault("description")), amount,
                (Empty(r.GetValueOrDefault("currency")) ?? "RSD").ToUpperInvariant(), Empty(r.GetValueOrDefault("bankreference"))));
        }
        return new ParsedStatement(null, lines.Select(l => (DateOnly?)l.Date).Max(), null, null, null, lines);
    }

    private static string? Empty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    public static string Digits(string? s) => new((s ?? "").Where(char.IsAsciiDigit).ToArray());

    public static string ExternalId(ParsedBankLine l) => l.BankReference ?? Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
        string.Join('|', l.Date.ToString("yyyy-MM-dd"), l.Amount.ToString("0.00", CultureInfo.InvariantCulture), l.Currency, l.Reference, l.CounterpartyAccount,
            l.CounterpartyName, l.Description))))[..32];
}

public sealed class BankService(IFinanceDb db, ICurrentUser user, IClock clock, IUnitOfWork uow, PaymentService payments, InvoiceService invoices,
    IModuleClient modules)
{
    private static string S(decimal d) => InvoiceService.S(d);

    public async Task<IReadOnlyList<BankAccountDto>> AccountsAsync(CancellationToken ct)
    {
        var accounts = await db.BankAccounts.AsNoTracking().OrderByDescending(a => a.IsMain).ThenBy(a => a.Currency).ToListAsync(ct);
        var open = await db.BankTransactions.AsNoTracking().Where(t => t.Status == "open").GroupBy(t => t.AccountId)
            .Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N, ct);
        return accounts.Select(a => new BankAccountDto(a.Id, a.BankName, a.Currency, a.Number, a.IsMain, MoneyDto.From(a.Balance, a.Currency),
            a.LastStatementNumber is null ? null : new StatementRefDto(a.LastStatementNumber, a.LastStatementDate!.Value), open.GetValueOrDefault(a.Id), a.Version)).ToList();
    }

    public async Task<BankAccountDto> CreateAccountAsync(SaveBankAccountRequest req, CancellationToken ct, Guid? id = null)
    {
        if (string.IsNullOrWhiteSpace(req.BankName)) throw new ValidationException("bank_name_required", "Enter the bank name.");
        if (StatementParser.Digits(req.Number).Length < 8) throw new ValidationException("invalid_account_number", "Enter the account number.").P("number", req.Number);
        var currency = Money.Of(0, req.Currency).Currency;
        if (await db.BankAccounts.AnyAsync(a => a.Number == req.Number.Trim(), ct))
            throw new ConflictException("bank_account_exists", "This account already exists.").P("number", req.Number);
        if (req.IsMain)
            foreach (var other in await db.BankAccounts.Where(a => a.Currency == currency && a.IsMain).ToListAsync(ct)) other.IsMain = false;
        var a = new BankAccount
        {
            Id = id ?? Ids.New(), BankName = req.BankName.Trim(), Currency = currency, Number = req.Number.Trim(), IsMain = req.IsMain,
            Balance = req.OpeningBalance is null ? 0m : new MoneyDto(req.OpeningBalance, currency).ToMoney().Amount, CreatedAt = clock.UtcNow,
        };
        db.BankAccounts.Add(a);
        await db.SaveChangesAsync(ct);
        return (await AccountsAsync(ct)).Single(x => x.Id == a.Id);
    }

    public async Task<StatementImportResult> ImportAsync(Guid accountId, byte[] content, string? fileName, string? format, string? number, CancellationToken ct)
    {
        var account = await db.BankAccounts.SingleOrDefaultAsync(a => a.Id == accountId, ct) ?? throw new NotFoundException("bankAccount", accountId);
        if (format is not null and not ("csv" or "camt053"))
            throw new ValidationException("statement_format_unsupported", $"Format '{format}' is not supported (csv, camt053).").P("format", format);
        var parsed = StatementParser.Parse(content, format, fileName);
        if (parsed.AccountNumber is { } acct && StatementParser.Digits(acct) is var d && d.Length > 0
            && !StatementParser.Digits(account.Number).EndsWith(d[^Math.Min(d.Length, 10)..], StringComparison.Ordinal)
            && !d.EndsWith(StatementParser.Digits(account.Number)[^Math.Min(StatementParser.Digits(account.Number).Length, 10)..], StringComparison.Ordinal))
            throw new ValidationException("statement_account_mismatch", "The statement belongs to another account.")
                .P("statementAccount", acct).P("account", account.Number);
        if (parsed.Lines.Count == 0) throw new ValidationException("statement_empty", "The statement has no entries.");
        var wrong = parsed.Lines.FirstOrDefault(l => l.Currency != account.Currency);
        if (wrong is not null)
            throw new ValidationException("currency_mismatch", $"The statement has {wrong.Currency} entries; the account is in {account.Currency}.")
                .P("currency", wrong.Currency).P("accountCurrency", account.Currency);

        var result = await uow.ExecuteAsync(async () =>
        {
            var now = clock.UtcNow;
            var date = parsed.Date ?? DateOnly.FromDateTime(now.UtcDateTime);
            var stmt = new BankStatement
            {
                Id = Ids.New(), AccountId = accountId, Number = number ?? parsed.Number ?? $"{date:yyyyMMdd}", Date = date,
                Format = format ?? (parsed.AccountNumber is not null || parsed.ClosingBalance is not null ? "camt053" : "csv"), FileName = fileName,
                OpeningBalance = parsed.OpeningBalance, ClosingBalance = parsed.ClosingBalance, ImportedAt = now, ImportedBy = user.Name,
            };
            var ids = parsed.Lines.Select(StatementParser.ExternalId).ToList();
            var existing = (await db.BankTransactions.Where(t => t.AccountId == accountId && ids.Contains(t.ExternalId)).Select(t => t.ExternalId).ToListAsync(ct)).ToHashSet();
            var added = new List<BankTransaction>();
            foreach (var l in parsed.Lines)
            {
                var ext = StatementParser.ExternalId(l);
                if (!existing.Add(ext)) { stmt.SkippedDuplicates++; continue; }
                added.Add(new BankTransaction
                {
                    Id = Ids.New(), AccountId = accountId, StatementId = stmt.Id, Date = l.Date, CounterpartyName = l.CounterpartyName,
                    CounterpartyAccount = l.CounterpartyAccount, Reference = l.Reference, Description = l.Description, Amount = l.Amount,
                    Currency = l.Currency, ExternalId = ext,
                });
            }
            stmt.Lines = added.Count;
            db.BankStatements.Add(stmt);
            db.BankTransactions.AddRange(added);
            account.Balance = parsed.ClosingBalance ?? account.Balance + added.Sum(t => t.Amount);
            if (account.LastStatementDate is null || date >= account.LastStatementDate)
            {
                account.LastStatementNumber = stmt.Number; account.LastStatementDate = date;
            }
            await db.SaveChangesAsync(ct);
            return (stmt, added);
        }, ct);
        var suggestions = await SuggestAsync(result.added, ct);
        return new StatementImportResult(result.stmt.Id, result.stmt.Number, result.stmt.Date, result.stmt.Format, result.stmt.Lines,
            result.stmt.SkippedDuplicates, suggestions.Count(s => s.Value is not null),
            result.stmt.ClosingBalance is { } cb ? MoneyDto.From(cb, account.Currency) : null);
    }

    // ---------------- Matching suggestions ----------------

    private static readonly char[] Separators = [' ', '-', '/', '.', ',', ';', ':', '(', ')', '_'];

    private static bool PartyMatches(string? counterparty, string? party)
    {
        if (string.IsNullOrWhiteSpace(counterparty) || string.IsNullOrWhiteSpace(party)) return false;
        var stop = new HashSet<string>(["doo", "d.o.o", "d.o.o.", "ad", "a.d.", "trans", "logistik", "logistics"], StringComparer.OrdinalIgnoreCase);
        var words = party.Split(Separators, StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length > 2 && !stop.Contains(w)).ToList();
        return words.Count > 0 && words.All(w => counterparty.Contains(w, StringComparison.CurrentCultureIgnoreCase));
    }

    private static bool ReferenceContains(BankTransaction t, string number) =>
        $"{t.Reference} {t.Description}".Contains(number, StringComparison.OrdinalIgnoreCase);

    private static string Confidence(int score) => score >= 80 ? "high" : score >= 50 ? "medium" : "low";

    private async Task<Dictionary<Guid, MatchSuggestionDto?>> SuggestAsync(IReadOnlyList<BankTransaction> txs, CancellationToken ct)
    {
        var result = new Dictionary<Guid, MatchSuggestionDto?>();
        var open = txs.Where(t => t.Status == "open").ToList();
        if (open.Count == 0) return result;

        var invoiceList = await db.Invoices.AsNoTracking().Include(i => i.AdvanceApplications)
            .Where(i => i.Status == InvoiceStatus.Issued && i.Kind != InvoiceKind.Proforma).ToListAsync(ct);
        var applied = (await db.AdvanceApplications.AsNoTracking().Select(a => a.AdvanceInvoiceId).ToListAsync(ct)).ToHashSet();
        var alloc = await invoices.AllocatedByInvoiceAsync(invoiceList.Select(i => i.Id).ToList(), ct);
        var openInvoices = invoiceList.Where(i => !applied.Contains(i.Id)).Select(i => (Invoice: i, Open: i.OpenAmount(alloc.GetValueOrDefault(i.Id))))
            .Where(x => x.Open > 0).ToList();
        var costs = await db.Costs.AsNoTracking().ToListAsync(ct);
        var paidCostIds = (await db.BankTransactions.AsNoTracking().Where(t => t.MatchedKind == "cost" && t.MatchedId != null).Select(t => t.MatchedId!.Value)
            .ToListAsync(ct)).ToHashSet();
        var runs = await db.PayrollRuns.AsNoTracking().Include(r => r.Lines).Where(r => r.Status == "approved").ToListAsync(ct);

        foreach (var t in open)
        {
            MatchSuggestionDto? best = null;
            var bestScore = 0;
            if (t.Amount > 0)
            {
                foreach (var (inv, openAmount) in openInvoices.Where(x => x.Invoice.Currency == t.Currency))
                {
                    var reasons = new List<string>();
                    var score = 0;
                    if (ReferenceContains(t, inv.Number)) { score += 60; reasons.Add("referenceMatches"); }
                    if (t.Amount == openAmount) { score += 30; reasons.Add("amountEqualsOpen"); }
                    else if (t.Amount < openAmount && score > 0) { score += 10; reasons.Add("partialPayment"); }
                    if (PartyMatches(t.CounterpartyName, inv.ClientName)) { score += 20; reasons.Add("partyMatches"); }
                    // The party alone is not enough unless the amount also fits (open or a part of it).
                    if (reasons is ["partyMatches"] && t.Amount <= openAmount) { score += 15; reasons.Add("partialPayment"); }
                    if (score > bestScore && score >= 30)
                    {
                        bestScore = score;
                        best = new MatchSuggestionDto("invoice", inv.Id, inv.Number, inv.ClientName, MoneyDto.From(openAmount, inv.Currency), Confidence(score), reasons,
                            MoneyDto.From(Math.Max(openAmount - t.Amount, 0m), inv.Currency));
                    }
                }
            }
            else
            {
                var paid = -t.Amount;
                foreach (var c in costs.Where(c => c.Currency == t.Currency && !paidCostIds.Contains(c.Id)))
                {
                    var reasons = new List<string>();
                    var score = 0;
                    if (c.IncomingInvoiceNumber is { Length: > 0 } no && ReferenceContains(t, no)) { score += 60; reasons.Add("referenceMatches"); }
                    if (c.Amount == paid) { score += 30; reasons.Add("amountMatches"); }
                    if (PartyMatches(t.CounterpartyName, c.SupplierName)) { score += 20; reasons.Add("partyMatches"); }
                    if (score > bestScore && score >= 50)
                    {
                        bestScore = score;
                        best = new MatchSuggestionDto("cost", c.Id, c.IncomingInvoiceNumber ?? c.OrderNumber, c.SupplierName, MoneyDto.From(c.Amount, c.Currency),
                            Confidence(score), reasons, null);
                    }
                }
                foreach (var r in runs.Where(_ => t.Currency == "RSD"))
                {
                    var reasons = new List<string>();
                    var score = 0;
                    if (r.Total == paid) { score += 60; reasons.Add("amountMatches"); }
                    if (ReferenceContains(t, r.Number) || ReferenceContains(t, r.Period) || ReferenceContains(t, $"{r.Period[5..]}/{r.Period[..4]}")) { score += 30; reasons.Add("referenceMatches"); }
                    if (score > bestScore && score >= 60)
                    {
                        bestScore = score;
                        best = new MatchSuggestionDto("payroll", r.Id, r.Number, null, MoneyDto.From(r.Total, "RSD"), Confidence(score), reasons, null);
                    }
                }
            }
            result[t.Id] = best;
        }
        return result;
    }

    private BankTransactionDto ToDto(BankTransaction t, string accountNumber, MatchSuggestionDto? s) => new(t.Id, t.AccountId, accountNumber, t.Date,
        t.CounterpartyName, t.CounterpartyAccount, t.Reference, t.Description, MoneyDto.From(t.Amount, t.Currency), t.Status, s,
        t.Status == "open" ? null : new MatchedRefDto(t.MatchedKind ?? "cost", t.MatchedId ?? t.CostId, t.MatchedNumber, t.CostTypeCode),
        t.DecidedAt, t.DecidedBy, t.Version);

    public async Task<IReadOnlyList<BankTransactionDto>> TransactionsAsync(Guid? accountId, string? status, bool? unmatched, CancellationToken ct)
    {
        var q = db.BankTransactions.AsNoTracking().Where(t => accountId == null || t.AccountId == accountId);
        if (!string.IsNullOrWhiteSpace(status)) q = q.Where(t => t.Status == status);
        var list = await q.OrderByDescending(t => t.Date).ThenBy(t => t.CounterpartyName).Take(1000).ToListAsync(ct);
        var suggestions = await SuggestAsync(list, ct);
        if (unmatched == true) list = list.Where(t => t.Status == "open" && suggestions.GetValueOrDefault(t.Id) is null).ToList();
        var numbers = await db.BankAccounts.AsNoTracking().ToDictionaryAsync(a => a.Id, a => a.Number, ct);
        return list.Select(t => ToDto(t, numbers.GetValueOrDefault(t.AccountId, ""), suggestions.GetValueOrDefault(t.Id))).ToList();
    }

    public async Task<BankKpisDto> KpisAsync(CancellationToken ct)
    {
        var all = await db.BankTransactions.AsNoTracking().ToListAsync(ct);
        var open = all.Where(t => t.Status == "open").ToList();
        var suggestions = await SuggestAsync(open, ct);
        var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var accounts = await db.BankAccounts.AsNoTracking().ToListAsync(ct);
        return new BankKpisDto(open.Count, open.Count(t => t.Amount > 0), open.Count(t => t.Amount < 0), suggestions.Count(s => s.Value is not null),
            all.Count(t => t.Status != "open" && t.DecidedAt is { } d && DateOnly.FromDateTime(d.UtcDateTime) >= monthStart),
            accounts.GroupBy(a => a.Currency).Select(g => MoneyDto.From(g.Sum(a => a.Balance), g.Key)).ToList(),
            accounts.Max(a => a.LastStatementDate));
    }

    private async Task<BankTransaction> OpenTxAsync(Guid id, CancellationToken ct)
    {
        var t = await db.BankTransactions.SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("bankTransaction", id);
        if (t.Status != "open") throw new ConflictException("bank_transaction_closed", "The bank line is already resolved.").P("status", t.Status);
        return t;
    }

    private async Task<BankTransactionDto> GetAsync(Guid id, CancellationToken ct)
    {
        var t = await db.BankTransactions.AsNoTracking().SingleAsync(x => x.Id == id, ct);
        var number = await db.BankAccounts.AsNoTracking().Where(a => a.Id == t.AccountId).Select(a => a.Number).SingleAsync(ct);
        return ToDto(t, number, (await SuggestAsync([t], ct)).GetValueOrDefault(t.Id));
    }

    /// <summary>Incoming payment for an invoice: creates the Finance payment (full amount) and allocates up to the open amount.</summary>
    public async Task<BankTransactionDto> MatchInvoiceAsync(Guid id, MatchInvoiceRequest req, CancellationToken ct)
    {
        var t = await OpenTxAsync(id, ct);
        if (t.Amount <= 0) throw new ValidationException("bank_line_not_incoming", "Only incoming payments can be matched with an invoice.");
        var invoice = await db.Invoices.AsNoTracking().SingleOrDefaultAsync(i => i.Id == req.InvoiceId, ct) ?? throw new NotFoundException("invoice", req.InvoiceId);
        if (invoice.Currency != t.Currency)
            throw new ValidationException("currency_mismatch", $"The invoice is in {invoice.Currency}, the payment in {t.Currency}.")
                .P("currency", t.Currency).P("otherCurrency", invoice.Currency);
        var allocated = (await invoices.AllocatedByInvoiceAsync([invoice.Id], ct)).GetValueOrDefault(invoice.Id);
        var openAmount = invoice.OpenAmount(allocated);
        if (openAmount <= 0) throw new ConflictException("invoice_already_paid", $"Invoice {invoice.Number} is already paid.").P("invoice", invoice.Number);
        await uow.ExecuteAsync(async () =>
        {
            var payment = await payments.CreateAsync(new CreatePaymentRequest(invoice.ClientId, t.Date, MoneyDto.From(t.Amount, t.Currency),
                t.Reference ?? t.Description), ct);
            await payments.AllocateAsync(payment.Id, new AllocatePaymentRequest(invoice.Id, S(Math.Min(t.Amount, openAmount))), ct);
            t.Status = "matched"; t.MatchedKind = "invoice"; t.MatchedId = invoice.Id; t.MatchedNumber = invoice.Number; t.PaymentId = payment.Id;
            t.DecidedAt = clock.UtcNow; t.DecidedBy = user.Name;
            await db.SaveChangesAsync(ct);
        }, ct);
        return await GetAsync(id, ct);
    }

    public async Task<BankTransactionDto> MatchCostAsync(Guid id, MatchCostRequest req, CancellationToken ct)
    {
        var t = await OpenTxAsync(id, ct);
        if (t.Amount >= 0) throw new ValidationException("bank_line_not_outgoing", "Only outgoing payments can be matched with a cost.");
        var c = await db.Costs.AsNoTracking().SingleOrDefaultAsync(x => x.Id == req.CostId, ct) ?? throw new NotFoundException("cost", req.CostId);
        if (c.Currency != t.Currency)
            throw new ValidationException("currency_mismatch", $"The cost is in {c.Currency}, the payment in {t.Currency}.").P("currency", t.Currency).P("otherCurrency", c.Currency);
        t.Status = "matched"; t.MatchedKind = "cost"; t.MatchedId = c.Id; t.MatchedNumber = c.IncomingInvoiceNumber ?? c.OrderNumber; t.CostTypeCode = c.CostTypeCode;
        t.DecidedAt = clock.UtcNow; t.DecidedBy = user.Name;
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<BankTransactionDto> MatchPayrollAsync(Guid id, MatchPayrollRequest req, CancellationToken ct)
    {
        var t = await OpenTxAsync(id, ct);
        if (t.Amount >= 0) throw new ValidationException("bank_line_not_outgoing", "Only outgoing payments can be matched with a payroll.");
        var run = await db.PayrollRuns.Include(r => r.Lines).SingleOrDefaultAsync(r => r.Id == req.RunId, ct) ?? throw new NotFoundException("payrollRun", req.RunId);
        if (run.Status == "draft") throw new ConflictException("payroll_not_approved", "Approve the payroll first.").P("period", run.Period);
        t.Status = "matched"; t.MatchedKind = "payroll"; t.MatchedId = run.Id; t.MatchedNumber = run.Number; t.CostTypeCode = null;
        t.DecidedAt = clock.UtcNow; t.DecidedBy = user.Name;
        if (run.Status == "approved") { run.Status = "paid"; run.PaidAt = clock.UtcNow; }
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    /// <summary>Book the line as a cost: on an order (normal Finance cost, actual basis) or as an overhead cost on the bank line itself.</summary>
    public async Task<BankTransactionDto> RecordCostAsync(Guid id, RecordBankCostRequest req, CostService costs, CancellationToken ct)
    {
        var t = await OpenTxAsync(id, ct);
        if (string.IsNullOrWhiteSpace(req.CostTypeCode)) throw new ValidationException("cost_type_required", "Choose the cost type.");
        await CatalogCheck.EnsureOfferedAsync(modules, "costTypes", req.CostTypeCode, ct);
        await uow.ExecuteAsync(async () =>
        {
            Guid? costId = null;
            var description = req.Description ?? t.CounterpartyName ?? t.Reference ?? "";
            if (req.OrderId is { } orderId)
            {
                var cost = await costs.SaveAsync(null, new SaveCostRequest(orderId, req.TripId, description, null, CostBasis.Actual,
                    MoneyDto.From(Math.Abs(t.Amount), t.Currency), null, req.CostTypeCode), ct);
                costId = cost.Id;
            }
            t.Status = "recordedAsCost"; t.MatchedKind = "cost"; t.CostId = costId; t.MatchedId = costId; t.CostTypeCode = req.CostTypeCode;
            t.CostDescription = description; t.DecidedAt = clock.UtcNow; t.DecidedBy = user.Name;
            await db.SaveChangesAsync(ct);
        }, ct);
        return await GetAsync(id, ct);
    }
}
