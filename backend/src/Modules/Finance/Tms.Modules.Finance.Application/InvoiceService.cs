using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tms.Modules.Finance.Core;
using Tms.Shared.Abstractions.Auth;
using Tms.Shared.Abstractions.Data;
using Tms.Shared.Abstractions.Exceptions;
using Tms.Shared.Abstractions.Kernel;
using Tms.Shared.Abstractions.Modules;

namespace Tms.Modules.Finance.Application;

public sealed class InvoiceService(IFinanceDb db, IModuleClient modules, ICurrentUser user, IClock clock, IUnitOfWork uow)
{
    internal static InvoiceLineDto LineDto(InvoiceLine l, string currency) =>
        new(l.OrderId, l.OrderNumber, l.Code is null ? l.Description : null, l.Code,
            JsonSerializer.Deserialize<Dictionary<string, string>>(l.Params) ?? [], MoneyDto.From(l.Amount, currency),
            l.TaxRateCode, l.TaxKind, l.TaxPercent, MoneyDto.From(l.TaxAmount, currency), l.LegalBasisCode);

    internal static IReadOnlyList<TaxBreakdownDto> Breakdown(IEnumerable<InvoiceLine> lines, string currency) =>
        lines.GroupBy(l => (l.TaxRateCode, l.TaxKind, l.TaxPercent, l.LegalBasisCode))
            .Select(g => new TaxBreakdownDto(g.Key.TaxRateCode, g.Key.TaxKind, g.Key.TaxPercent, g.Key.LegalBasisCode,
                MoneyDto.From(g.Sum(l => l.Amount), currency), MoneyDto.From(g.Sum(l => l.TaxAmount), currency))).ToList();

    private async Task<TaxRate> TaxRateAsync(bool international, string? overrideCode, CancellationToken ct) =>
        TaxCalculator.Resolve(await db.TaxRates.AsNoTracking().ToListAsync(ct), international, overrideCode);
    private static readonly TimeZoneInfo Belgrade = TimeZoneInfo.FindSystemTimeZoneById("Europe/Belgrade");
    internal DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.UtcNow, Belgrade).DateTime);
    internal static string S(decimal d) => d.ToString("0.00", CultureInfo.InvariantCulture);

    internal async Task<Dictionary<Guid, decimal>> AllocatedByInvoiceAsync(IReadOnlyCollection<Guid> invoiceIds, CancellationToken ct) =>
        await db.Allocations.AsNoTracking().Where(a => invoiceIds.Contains(a.InvoiceId)).GroupBy(a => a.InvoiceId)
            .Select(g => new { g.Key, Sum = g.Sum(x => x.Amount) }).ToDictionaryAsync(x => x.Key, x => x.Sum, ct);

    internal InvoiceSummaryDto Summary(Invoice i, decimal allocated)
    {
        var open = i.OpenAmount(allocated);
        var paid = i.Kind == InvoiceKind.Proforma ? 0m : allocated + i.AppliedAdvances;
        return new InvoiceSummaryDto(i.Id, i.Number, i.Kind, i.Status, i.ClientId, i.ClientName, i.Lines.Select(l => l.OrderNumber).Distinct().ToList(),
            i.IssueDate, i.DueDate, MoneyDto.From(i.Total, i.Currency), MoneyDto.From(paid, i.Currency), MoneyDto.From(open, i.Currency),
            i.DueDate is { } d && d < Today && open > 0 && i.Kind != InvoiceKind.Proforma);
    }

    private IQueryable<Invoice> Invoices => db.Invoices.Include(i => i.Lines).Include(i => i.AdvanceApplications);

    public async Task<IReadOnlyList<InvoiceSummaryDto>> ListAsync(Guid? orderId, Guid? clientId, InvoiceKind? kind, bool? overdue, bool? open, CancellationToken ct)
    {
        var q = Invoices.AsNoTracking().AsSplitQuery();
        if (orderId is not null) q = q.Where(i => i.Lines.Any(l => l.OrderId == orderId));
        if (clientId is not null) q = q.Where(i => i.ClientId == clientId);
        if (kind is not null) q = q.Where(i => i.Kind == kind);
        var list = await q.OrderByDescending(i => i.IssuedAt).Take(500).ToListAsync(ct);
        var alloc = await AllocatedByInvoiceAsync(list.Select(i => i.Id).ToList(), ct);
        var result = list.Select(i => Summary(i, alloc.GetValueOrDefault(i.Id))).ToList();
        if (overdue == true) result = result.Where(r => r.Overdue).ToList();
        if (open == true) result = result.Where(r => decimal.Parse(r.Open.Amount, CultureInfo.InvariantCulture) > 0).ToList();
        return result;
    }

    public async Task<InvoiceDetailDto> GetAsync(Guid id, CancellationToken ct)
    {
        var i = await Invoices.AsNoTracking().AsSplitQuery().SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("invoice", id);
        var allocated = (await AllocatedByInvoiceAsync([id], ct)).GetValueOrDefault(id);
        var s = Summary(i, allocated);
        return new InvoiceDetailDto(i.Id, i.Number, i.Kind, i.Status, i.IssuerName, i.IssuerAddress, i.IssuerTaxId, i.ClientId, i.ClientName,
            i.ClientAddress, i.ClientTaxId, i.Currency, i.IssueDate, i.SupplyDate, i.DueDate,
            i.Lines.OrderBy(l => l.Sort).Select(l => LineDto(l, i.Currency)).ToList(),
            MoneyDto.From(i.NetTotal, i.Currency), Breakdown(i.Lines, i.Currency), MoneyDto.From(i.TaxTotal, i.Currency),
            MoneyDto.From(i.Total, i.Currency),
            i.AdvanceApplications.Select(a => new AdvanceApplicationDto(a.AdvanceInvoiceId, a.AdvanceInvoiceNumber, MoneyDto.From(a.Amount, i.Currency), a.AppliedAt)).ToList(),
            MoneyDto.From(i.AmountDue, i.Currency), s.Paid, s.Open, i.IssuedAt, i.IssuedBy, i.Note, s.Overdue);
    }

    public async Task<InvoiceDetailDto> GetByNumberAsync(string number, CancellationToken ct)
    {
        var id = await db.Invoices.Where(i => i.Number == number).Select(i => (Guid?)i.Id).SingleOrDefaultAsync(ct) ?? throw new NotFoundException("invoice", number);
        return await GetAsync(id, ct);
    }

    public async Task<IReadOnlyList<(Guid Id, string Number, string Client)>> SearchAsync(string q, int limit, CancellationToken ct) =>
        (await db.Invoices.AsNoTracking().Where(i => EF.Functions.ILike(i.Number, $"%{q}%") || EF.Functions.ILike(i.ClientName, $"%{q}%"))
            .OrderByDescending(i => i.IssuedAt).Take(limit).Select(i => new { i.Id, i.Number, i.ClientName }).ToListAsync(ct))
        .Select(i => (i.Id, i.Number, i.ClientName)).ToList();

    public async Task<InvoicePrintData> PrintDataAsync(Guid invoiceId, CancellationToken ct)
    {
        var i = await Invoices.AsNoTracking().AsSplitQuery().SingleOrDefaultAsync(x => x.Id == invoiceId, ct) ?? throw new NotFoundException("invoice", invoiceId);
        var issuer = await db.Issuer.AsNoTracking().FirstOrDefaultAsync(ct) ?? new IssuerProfile();
        return new InvoicePrintData(i.Id, i.Number, MessageDto.Format(i.Kind), i.Currency, i.IssueDate, i.SupplyDate, i.DueDate,
            new PrintPartyBlock(i.IssuerName, i.IssuerAddress, i.IssuerTaxId, issuer.RegistrationNumber, issuer.BankAccount),
            new PrintPartyBlock(i.ClientName, i.ClientAddress, i.ClientTaxId, null, null),
            i.Lines.OrderBy(l => l.Sort).Select(l => new PrintLine(l.OrderNumber, l.Code is null ? l.Description : null, l.Code,
                JsonSerializer.Deserialize<Dictionary<string, string>>(l.Params) ?? [], S(l.Amount), l.TaxRateCode, MessageDto.Format(l.TaxKind),
                MessageDto.Format(l.TaxPercent), S(l.TaxAmount), l.LegalBasisCode)).ToList(),
            Breakdown(i.Lines, i.Currency).Select(b => new PrintTax(b.TaxRateCode, MessageDto.Format(b.Kind), MessageDto.Format(b.Percent), b.LegalBasisCode,
                b.Net.Amount, b.Tax.Amount)).ToList(),
            S(i.NetTotal), S(i.TaxTotal), S(i.Total), i.AdvanceApplications.Select(a => new PrintAdvance(a.AdvanceInvoiceNumber, S(a.Amount))).ToList(),
            S(i.AmountDue), issuer.DocumentLanguage, i.Note);
    }

    public async Task<IssuerProfileDto> IssuerAsync(CancellationToken ct)
    {
        var p = await db.Issuer.AsNoTracking().FirstOrDefaultAsync(ct) ?? new IssuerProfile();
        return new IssuerProfileDto(p.Name, p.Address, p.TaxId, p.RegistrationNumber, p.BankAccount, p.DocumentLanguage);
    }

    public async Task<IssuerProfileDto> SaveIssuerAsync(IssuerProfileDto req, CancellationToken ct)
    {
        if (req.DocumentLanguage is not ("sr" or "en"))
            throw new ValidationException("invalid_language", "Document language must be sr or en.").P("language", req.DocumentLanguage);
        var p = await db.Issuer.FirstOrDefaultAsync(ct);
        if (p is null) { p = new IssuerProfile { Id = 1 }; db.Issuer.Add(p); }
        p.Name = req.Name; p.Address = req.Address; p.TaxId = req.TaxId; p.RegistrationNumber = req.RegistrationNumber; p.BankAccount = req.BankAccount;
        p.DocumentLanguage = req.DocumentLanguage;
        await db.SaveChangesAsync(ct);
        return await IssuerAsync(ct);
    }

    private async Task<(OrderBillingSnapshot Snapshot, bool International)> SnapshotWithRouteAsync(Guid orderId, CancellationToken ct)
    {
        var info = await modules.SendAsync<OrderBillingInfoResponse>("transport/orders/billing-info", new OrderBillingInfoRequest(orderId), ct);
        return (await SnapshotAsync(info, ct), info.International);
    }

    private async Task<OrderBillingSnapshot> SnapshotAsync(OrderBillingInfoResponse info, CancellationToken ct)
    {
        var orderId = info.OrderId;
        var docs = (await modules.SendAsync<DocumentsOrderStatusResponse>("documents/orders/status", new DocumentsOrderStatusRequest([orderId]), ct))
            .Items.SingleOrDefault();
        return new OrderBillingSnapshot(info.OrderId, info.Number, info.ClientId, info.ClientName, info.Currency,
            info.SalesLines.Select(l => (l.Description, l.Amount)).ToList(), info.Delivered, info.DeliveredAt, docs?.Complete == true,
            docs?.Missing ?? ["cmr", "pod"], docs?.Pending ?? [], docs?.MissingLegs);
    }

    private async Task<IReadOnlyList<AdvanceCandidate>> AdvancesAsync(Guid orderId, CancellationToken ct)
    {
        var advances = await db.Invoices.AsNoTracking()
            .Where(i => i.Kind == InvoiceKind.Advance && i.Status == InvoiceStatus.Issued && i.Lines.Any(l => l.OrderId == orderId))
            .Select(i => new { i.Id, i.Number }).ToListAsync(ct);
        var ids = advances.Select(a => a.Id).ToList();
        var paid = await AllocatedByInvoiceAsync(ids, ct);
        var applied = await db.AdvanceApplications.AsNoTracking().Where(a => ids.Contains(a.AdvanceInvoiceId)).Select(a => a.AdvanceInvoiceId).ToListAsync(ct);
        return advances.Select(a => new AdvanceCandidate(a.Id, a.Number, paid.GetValueOrDefault(a.Id), applied.Contains(a.Id))).ToList();
    }

    private async Task<(PartyLookupResponse Client, IssuerProfile Issuer)> PartiesAsync(Guid clientId, CancellationToken ct)
    {
        var client = await modules.SendAsync<PartyLookupResponse?>("parties/get", new PartyLookupRequest(clientId), ct)
                     ?? throw new ValidationException("client_not_found", "The client does not exist.");
        var issuer = await db.Issuer.AsNoTracking().FirstOrDefaultAsync(ct) ?? new IssuerProfile { Name = "" };
        return (client, issuer);
    }

    private static string ClientAddress(PartyLookupResponse c) => string.Join(", ", new[] { c.Address, c.City }.Where(x => !string.IsNullOrWhiteSpace(x)));

    public async Task<FinalInvoicePreviewDto> PreviewFinalAsync(Guid orderId, CancellationToken ct, string? taxRateCode = null)
    {
        var (order, international) = await SnapshotWithRouteAsync(orderId, ct);
        var rate = await TaxRateAsync(international, taxRateCode, ct);
        var existing = await db.Finalizations.AsNoTracking().SingleOrDefaultAsync(f => f.OrderId == orderId, ct);
        var advances = await AdvancesAsync(orderId, ct);
        var (client, issuer) = await PartiesAsync(order.ClientId, ct);
        var pre = FinalInvoicePolicy.Preconditions(order, existing is not null);
        var lines = order.SalesLines.Select(l => { var line = new InvoiceLine { Amount = l.Amount, Description = l.Description, OrderId = order.OrderId, OrderNumber = order.Number }; line.ApplyTax(rate); return line; }).ToList();
        var net = lines.Sum(l => l.Amount);
        var tax = lines.Sum(l => l.TaxAmount);
        var usable = advances.Where(a => !a.AlreadyApplied && a.Paid > 0).ToList();
        var due = net + tax - usable.Sum(a => a.Paid);
        var year = Today.Year;
        return new FinalInvoicePreviewDto(order.OrderId, order.Number, issuer.Name, issuer.Address, issuer.TaxId, client.Id, client.Name,
            ClientAddress(client), client.TaxId, order.Currency, order.DeliveredAt is { } d ? DateOnly.FromDateTime(d.UtcDateTime) : Today,
            lines.Select(l => LineDto(l, order.Currency)).ToList(),
            MoneyDto.From(net, order.Currency), Breakdown(lines, order.Currency), MoneyDto.From(tax, order.Currency), MoneyDto.From(net + tax, order.Currency),
            usable.Select(a => new AdvanceApplicationDto(a.InvoiceId, a.Number, MoneyDto.From(a.Paid, order.Currency), clock.UtcNow)).ToList(),
            MoneyDto.From(due, order.Currency), pre, pre.All(p => p.Ok),
            $"F-{year}-{await db.PeekNumberAsync("F", year, ct):D4}", existing?.InvoiceId);
    }

    /// <summary>
    /// Issuing the final invoice: per-order advisory lock + unique order_finalizations (T19), number from the counter row
    /// locked FOR UPDATE (T20), paid advances moved onto the invoice exactly once (unique advance_applications).
    /// </summary>
    public async Task<InvoiceDetailDto> IssueFinalAsync(IssueFinalInvoiceRequest req, CancellationToken ct)
    {
        var id = await uow.ExecuteAsync(async () =>
        {
            await db.LockOrderAsync(req.OrderId, ct);
            var (order, international) = await SnapshotWithRouteAsync(req.OrderId, ct);
            var rate = await TaxRateAsync(international, req.TaxRateCode, ct);
            var finalized = await db.Finalizations.AnyAsync(f => f.OrderId == req.OrderId, ct);
            var advances = (await AdvancesAsync(req.OrderId, ct)).Where(a => !a.AlreadyApplied).ToList();
            var (client, issuer) = await PartiesAsync(order.ClientId, ct);
            var issueDate = req.IssueDate ?? Today;
            // Preconditions are checked before a number is consumed.
            if (finalized || FinalInvoicePolicy.Preconditions(order, finalized).Any(p => !p.Ok))
                FinalInvoicePolicy.Build(order, finalized, advances, Guid.Empty, "", issueDate, client.PaymentTermsDays, clock.UtcNow, user.Name, rate);
            var number = $"F-{issueDate.Year}-{await db.NextNumberAsync("F", issueDate.Year, ct):D4}";
            var invoice = FinalInvoicePolicy.Build(order, finalized, advances, Ids.New(), number, issueDate, client.PaymentTermsDays, clock.UtcNow, user.Name, rate);
            Snapshot(invoice, client, issuer);
            db.Invoices.Add(invoice);
            db.Finalizations.Add(new OrderFinalization { OrderId = req.OrderId, InvoiceId = invoice.Id, CreatedAt = clock.UtcNow });
            db.Publish(new InvoiceIssued(invoice.Id, invoice.Number, "final", [req.OrderId], user.Name, invoice.IssuedAt, S(invoice.Total), invoice.Currency));
            await db.SaveChangesAsync(ct);
            return invoice.Id;
        }, ct);
        return await GetAsync(id, ct);
    }

    /// <summary>Advance invoice (AF) or proforma (PF, does not increase sales nor create a receivable).</summary>
    public async Task<InvoiceDetailDto> IssueAdvanceAsync(IssueAdvanceInvoiceRequest req, InvoiceKind kind, CancellationToken ct)
    {
        if (kind == InvoiceKind.Final) throw new ArgumentOutOfRangeException(nameof(kind));
        var id = await uow.ExecuteAsync(async () =>
        {
            await db.LockOrderAsync(req.OrderId, ct);
            var info = await modules.SendAsync<OrderBillingInfoResponse>("transport/orders/billing-info", new OrderBillingInfoRequest(req.OrderId), ct);
            if (await db.Finalizations.AnyAsync(f => f.OrderId == req.OrderId, ct))
                throw new ConflictException("order_already_finalized", $"Order {info.Number} is already on a final invoice.").P("order", info.Number);
            var amount = new MoneyDto(req.Amount, info.Currency).ToMoney().Amount;
            var sales = info.SalesLines.Sum(l => l.Amount);
            if (amount <= 0) throw new ValidationException("invalid_amount", "The amount must be greater than 0.");
            if (kind == InvoiceKind.Advance)
            {
                var already = await db.Invoices.Where(i => i.Kind == InvoiceKind.Advance && i.Status == InvoiceStatus.Issued && i.Lines.Any(l => l.OrderId == req.OrderId))
                    .SumAsync(i => i.Total, ct);
                if (already + amount > sales)
                    throw new ValidationException("advance_exceeds_sales", $"Advances ({S(already + amount)}) would exceed the order value ({S(sales)} {info.Currency}).")
                        .P("advances", S(already + amount)).P("orderTotal", S(sales)).P("currency", info.Currency);
            }
            var (client, issuer) = await PartiesAsync(info.ClientId, ct);
            var issueDate = req.IssueDate ?? Today;
            var number = kind == InvoiceKind.Advance
                ? $"AF-{await db.NextNumberAsync("AF", 0, ct):D4}"
                : $"PF-{await db.NextNumberAsync("PF", 0, ct):D4}";
            var invoice = new Invoice
            {
                Id = Ids.New(), Number = number, Kind = kind, Status = InvoiceStatus.Issued, ClientId = info.ClientId, ClientName = info.ClientName,
                Currency = info.Currency, IssueDate = issueDate, DueDate = issueDate.AddDays(req.DueDays ?? 3),
                IssuedAt = clock.UtcNow, IssuedBy = user.Name, Note = req.Note,
            };
            invoice.Lines.Add(new InvoiceLine
            {
                Id = Ids.New(), InvoiceId = invoice.Id, OrderId = info.OrderId, OrderNumber = info.Number, Sort = 1,
                Description = "", Code = kind == InvoiceKind.Advance ? "advance_for_order" : "proforma_for_order",
                Params = JsonSerializer.Serialize(MessageDto.P(("order", info.Number), ("route", info.Route),
                    ("percent", sales > 0 ? decimal.Round(amount * 100 / sales, 2) : null))), Amount = amount,
            });
            var rate = await TaxRateAsync(info.International, req.TaxRateCode, ct);
            foreach (var line in invoice.Lines) line.ApplyTax(rate);
            invoice.RecalculateTotals();
            Snapshot(invoice, client, issuer);
            db.Invoices.Add(invoice);
            db.Publish(new InvoiceIssued(invoice.Id, invoice.Number, kind.ToString().ToLowerInvariant(), [info.OrderId], user.Name, invoice.IssuedAt, S(invoice.Total), invoice.Currency));
            await db.SaveChangesAsync(ct);
            return invoice.Id;
        }, ct);
        return await GetAsync(id, ct);
    }

    private static void Snapshot(Invoice invoice, PartyLookupResponse client, IssuerProfile issuer)
    {
        invoice.ClientName = client.Name; invoice.ClientAddress = ClientAddress(client); invoice.ClientTaxId = client.TaxId;
        invoice.IssuerName = issuer.Name; invoice.IssuerAddress = issuer.Address; invoice.IssuerTaxId = issuer.TaxId;
    }

    /// <summary>Collection table: advance moved from AF + each payment applied, with the running remainder.</summary>
    public async Task<InvoicePaymentsDto> PaymentsAsync(Guid invoiceId, CancellationToken ct)
    {
        var i = await Invoices.AsNoTracking().SingleOrDefaultAsync(x => x.Id == invoiceId, ct) ?? throw new NotFoundException("invoice", invoiceId);
        var rows = new List<InvoicePaymentRowDto>();
        var remaining = i.Kind == InvoiceKind.Proforma ? 0m : i.Total;
        foreach (var a in i.AdvanceApplications.OrderBy(a => a.AppliedAt))
        {
            var advAlloc = await db.Allocations.AsNoTracking().Where(x => x.InvoiceId == a.AdvanceInvoiceId)
                .Join(db.Payments, x => x.PaymentId, p => p.Id, (x, p) => p.ReceivedOn).OrderBy(d => d).FirstOrDefaultAsync(ct);
            remaining -= a.Amount;
            rows.Add(new("advance", a.AdvanceInvoiceNumber, advAlloc == default ? DateOnly.FromDateTime(a.AppliedAt.UtcDateTime) : advAlloc,
                MoneyDto.From(a.Amount, i.Currency), MoneyDto.From(remaining, i.Currency), null, a.AdvanceInvoiceId));
        }
        var allocations = await db.Allocations.AsNoTracking().Where(x => x.InvoiceId == invoiceId)
            .Join(db.Payments, x => x.PaymentId, p => p.Id, (x, p) => new { x, p }).OrderBy(z => z.p.ReceivedOn).ThenBy(z => z.x.AllocatedAt).ToListAsync(ct);
        foreach (var z in allocations)
        {
            remaining -= z.x.Amount;
            rows.Add(new("payment", z.p.Number, z.p.ReceivedOn, MoneyDto.From(z.x.Amount, i.Currency), MoneyDto.From(remaining, i.Currency), z.p.Id, null));
        }
        var payments = await db.Payments.AsNoTracking().Include(p => p.Allocations).Where(p => p.ClientId == i.ClientId && p.Currency == i.Currency).ToListAsync(ct);
        var credit = payments.Sum(p => p.Unallocated);
        var received = i.AppliedAdvances + allocations.Sum(z => z.x.Amount);
        return new InvoicePaymentsDto(i.Id, i.Number, MoneyDto.From(i.Total, i.Currency), rows, MoneyDto.From(received, i.Currency),
            MoneyDto.From(i.OpenAmount(allocations.Sum(z => z.x.Amount)), i.Currency), MoneyDto.From(credit, i.Currency));
    }
}
