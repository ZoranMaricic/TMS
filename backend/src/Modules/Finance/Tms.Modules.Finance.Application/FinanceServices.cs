using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tms.Modules.Finance.Core;
using Tms.Shared.Abstractions.Auth;
using Tms.Shared.Abstractions.Data;
using Tms.Shared.Abstractions.Exceptions;
using Tms.Shared.Abstractions.Kernel;
using Tms.Shared.Abstractions.Messaging;
using Tms.Shared.Abstractions.Modules;

namespace Tms.Modules.Finance.Application;

public sealed class PaymentService(IFinanceDb db, IModuleClient modules, ICurrentUser user, IClock clock, IUnitOfWork uow)
{
    private PaymentDto ToDto(Payment p, IReadOnlyDictionary<Guid, string> numbers) => new(p.Id, p.Number, p.ClientId, p.ClientName, p.ReceivedOn,
        MoneyDto.From(p.Amount, p.Currency), MoneyDto.From(p.Allocated, p.Currency), MoneyDto.From(p.Unallocated, p.Currency), p.Reference,
        p.Allocations.OrderBy(a => a.AllocatedAt).Select(a => new PaymentAllocationDto(a.Id, a.InvoiceId, numbers.GetValueOrDefault(a.InvoiceId, "?"),
            MoneyDto.From(a.Amount, p.Currency), a.AllocatedAt, a.AllocatedBy)).ToList(), p.Version);

    private async Task<IReadOnlyList<PaymentDto>> MapAsync(List<Payment> list, CancellationToken ct)
    {
        var ids = list.SelectMany(p => p.Allocations.Select(a => a.InvoiceId)).Distinct().ToList();
        var numbers = await db.Invoices.AsNoTracking().Where(i => ids.Contains(i.Id)).ToDictionaryAsync(i => i.Id, i => i.Number, ct);
        return list.Select(p => ToDto(p, numbers)).ToList();
    }

    public async Task<IReadOnlyList<PaymentDto>> ListAsync(Guid? clientId, bool? unallocated, CancellationToken ct)
    {
        var list = await db.Payments.AsNoTracking().Include(p => p.Allocations).Where(p => clientId == null || p.ClientId == clientId)
            .OrderByDescending(p => p.ReceivedOn).ThenByDescending(p => p.Number).Take(500).ToListAsync(ct);
        if (unallocated == true) list = list.Where(p => p.Unallocated > 0).ToList();
        return await MapAsync(list, ct);
    }

    public async Task<PaymentDto> GetAsync(Guid id, CancellationToken ct)
    {
        var p = await db.Payments.AsNoTracking().Include(x => x.Allocations).SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("payment", id);
        return (await MapAsync([p], ct))[0];
    }

    public async Task<PaymentDto> CreateAsync(CreatePaymentRequest req, CancellationToken ct)
    {
        var id = await uow.ExecuteAsync(async () =>
        {
            var client = await modules.SendAsync<PartyLookupResponse?>("parties/get", new PartyLookupRequest(req.ClientId), ct)
                         ?? throw new ValidationException("client_not_found", "The client does not exist.");
            var money = req.Amount.ToMoney();
            var p = Payment.Create(Ids.New(), $"U-{await db.NextNumberAsync("U", 0, ct):D4}", client.Id, client.Name, req.ReceivedOn,
                money.Amount, money.Currency, req.Reference, clock.UtcNow);
            db.Payments.Add(p);
            await db.SaveChangesAsync(ct);
            return p.Id;
        }, ct);
        return await GetAsync(id, ct);
    }

    /// <summary>T21: payment and invoice rows are locked FOR UPDATE; the sum is checked before commit.</summary>
    public async Task<PaymentDto> AllocateAsync(Guid paymentId, AllocatePaymentRequest req, CancellationToken ct)
    {
        await uow.ExecuteAsync(async () =>
        {
            await db.LockAsync("payments", paymentId, ct);
            await db.LockAsync("invoices", req.InvoiceId, ct);
            var payment = await db.Payments.Include(p => p.Allocations).SingleOrDefaultAsync(p => p.Id == paymentId, ct)
                          ?? throw new NotFoundException("payment", paymentId);
            var invoice = await db.Invoices.Include(i => i.AdvanceApplications).SingleOrDefaultAsync(i => i.Id == req.InvoiceId, ct)
                          ?? throw new NotFoundException("invoice", req.InvoiceId);
            var allocated = await db.Allocations.Where(a => a.InvoiceId == invoice.Id).SumAsync(a => (decimal?)a.Amount, ct) ?? 0m;
            var amount = new MoneyDto(req.Amount, payment.Currency).ToMoney().Amount;
            var allocation = payment.Allocate(invoice, amount, allocated, clock.UtcNow, user.Name);
            db.Allocations.Add(allocation);
            var orderIds = await db.Invoices.Where(i => i.Id == invoice.Id).SelectMany(i => i.Lines.Select(l => l.OrderId)).Distinct().ToListAsync(ct);
            db.Publish(new PaymentAllocated(payment.Id, payment.Number, invoice.Id, invoice.Number, InvoiceService.S(amount), payment.Currency,
                allocation.AllocatedAt, orderIds));
            await db.SaveChangesAsync(ct);
        }, ct);
        return await GetAsync(paymentId, ct);
    }
}

public sealed class CostService(IFinanceDb db, IModuleClient modules, IClock clock, IUnitOfWork uow, InvoiceService invoices, SettlementService settlements)
{
    public static CostDto ToDto(Cost c) => new(c.Id, c.OrderId, c.OrderNumber, c.TripId, c.TripNumber, c.Description, c.SupplierId, c.SupplierName,
        c.Basis, MoneyDto.From(c.Amount, c.Currency), c.IncomingInvoiceNumber, c.IncomingDocumentId,
        c.OriginalAmount is { } o ? MoneyDto.From(o, c.Currency) : null, c.AdjustmentReason, c.CreatedAt, c.Version, c.CostTypeCode);

    public async Task<IReadOnlyList<CostDto>> ListAsync(Guid? orderId, Guid? tripId, CancellationToken ct) =>
        (await db.Costs.AsNoTracking().Where(c => (orderId == null || c.OrderId == orderId) && (tripId == null || c.TripId == tripId))
            .OrderBy(c => c.CreatedAt).ToListAsync(ct)).Select(ToDto).ToList();

    public async Task<CostDto> SaveAsync(Guid? id, SaveCostRequest req, CancellationToken ct)
    {
        var costId = await uow.ExecuteAsync(async () =>
        {
            var info = await modules.SendAsync<OrderBillingInfoResponse>("transport/orders/billing-info", new OrderBillingInfoRequest(req.OrderId), ct);
            var money = req.Amount.ToMoney();
            if (money.Amount < 0) throw new ValidationException("invalid_amount", "A cost cannot be negative.");
            string? tripNumber = null;
            if (req.TripId is { } tid)
                tripNumber = info.Trips.SingleOrDefault(t => t.TripId == tid)?.Number
                             ?? throw new ValidationException("trip_not_on_order", "The trip does not carry goods of this order.");
            string? supplierName = null;
            if (req.SupplierId is { } sid)
                supplierName = (await modules.SendAsync<PartyLookupResponse?>("parties/get", new PartyLookupRequest(sid), ct))?.Name
                               ?? throw new ValidationException("supplier_not_found", "The supplier does not exist.");
            Cost c;
            if (id is null)
            {
                c = new Cost { Id = Ids.New(), CreatedAt = clock.UtcNow };
                db.Costs.Add(c);
            }
            else
            {
                c = await db.Costs.FindAsync([id.Value], ct) ?? throw new NotFoundException("cost", id);
                if (req.Version is { } v) db.SetOriginalVersion(c, v);
            }
            if (req.CostTypeCode != c.CostTypeCode) await CatalogCheck.EnsureOfferedAsync(modules, "costTypes", req.CostTypeCode, ct);
            c.CostTypeCode = req.CostTypeCode;
            var oldTrip = c.TripId;
            c.OrderId = info.OrderId; c.OrderNumber = info.Number; c.TripId = req.TripId; c.TripNumber = tripNumber; c.Description = req.Description;
            c.SupplierId = req.SupplierId; c.SupplierName = supplierName; c.Basis = req.Basis; c.Amount = money.Amount; c.Currency = money.Currency;
            await db.SaveChangesAsync(ct);
            foreach (var t in new[] { oldTrip, c.TripId }.Where(t => t is not null).Distinct())
                await settlements.RecalculateAsync(t!.Value, ct);
            return c.Id;
        }, ct);
        return ToDto(await db.Costs.AsNoTracking().SingleAsync(c => c.Id == costId, ct));
    }

    public async Task<CostDto> LinkIncomingInvoiceAsync(Guid costId, LinkIncomingInvoiceRequest req, CancellationToken ct)
    {
        await uow.ExecuteAsync(async () =>
        {
            var c = await db.Costs.FindAsync([costId], ct) ?? throw new NotFoundException("cost", costId);
            var money = new MoneyDto(req.Amount, req.Currency ?? c.Currency).ToMoney();
            if (money.Currency != c.Currency)
                throw new ValidationException("currency_mismatch", $"The supplier invoice is in {money.Currency}, the cost in {c.Currency}.")
                    .P("currency", money.Currency).P("costCurrency", c.Currency);
            c.LinkIncomingInvoice(req.InvoiceNumber, money.Amount, req.Reason);
            if (req.DocumentId is { } doc) c.IncomingDocumentId = doc;
            await db.SaveChangesAsync(ct);
            if (c.TripId is { } t) await settlements.RecalculateAsync(t, ct);
        }, ct);
        return ToDto(await db.Costs.AsNoTracking().SingleAsync(c => c.Id == costId, ct));
    }

    public async Task<IReadOnlyList<RevenueAllocationDto>> RevenueAllocationsAsync(Guid orderId, CancellationToken ct) =>
        await db.RevenueAllocations.AsNoTracking().Where(r => r.OrderId == orderId).OrderBy(r => r.TripNumber)
            .Select(r => new RevenueAllocationDto(r.TripId, r.TripNumber, MoneyDto.From(r.Amount, r.Currency))).ToListAsync(ct);

    /// <summary>Sales split per trip. The sum may not exceed the order's sales.</summary>
    public async Task<IReadOnlyList<RevenueAllocationDto>> SetRevenueAllocationsAsync(Guid orderId, SetRevenueAllocationsRequest req, CancellationToken ct)
    {
        await uow.ExecuteAsync(async () =>
        {
            var info = await modules.SendAsync<OrderBillingInfoResponse>("transport/orders/billing-info", new OrderBillingInfoRequest(orderId), ct);
            var sales = info.SalesLines.Sum(l => l.Amount);
            var items = req.Allocations.Select(a => (a.TripId, Amount: new MoneyDto(a.Amount, info.Currency).ToMoney().Amount)).ToList();
            if (items.Any(i => i.Amount < 0)) throw new ValidationException("invalid_amount", "An allocated amount cannot be negative.");
            if (items.Sum(i => i.Amount) > sales)
                throw new ValidationException("allocation_exceeds_sales", $"The split ({InvoiceService.S(items.Sum(i => i.Amount))}) exceeds the order sales ({InvoiceService.S(sales)} {info.Currency}).")
                    .P("allocated", InvoiceService.S(items.Sum(i => i.Amount))).P("orderTotal", InvoiceService.S(sales)).P("currency", info.Currency);
            if (items.GroupBy(i => i.TripId).Any(g => g.Count() > 1)) throw new ValidationException("duplicate_trip", "Each trip may appear only once.");
            var old = await db.RevenueAllocations.Where(r => r.OrderId == orderId).ToListAsync(ct);
            var affected = old.Select(o => o.TripId).Concat(items.Select(i => i.TripId)).Where(t => t is not null).Select(t => t!.Value).Distinct().ToList();
            db.RevenueAllocations.RemoveRange(old);
            foreach (var (tripId, amount) in items)
            {
                var trip = tripId is null ? null : info.Trips.SingleOrDefault(t => t.TripId == tripId)
                           ?? throw new ValidationException("trip_not_on_order", "The trip does not carry goods of this order.");
                db.RevenueAllocations.Add(new RevenueAllocation { Id = Ids.New(), OrderId = orderId, TripId = tripId, TripNumber = trip?.Number, Amount = amount, Currency = info.Currency });
            }
            await db.SaveChangesAsync(ct);
            foreach (var t in affected) await settlements.RecalculateAsync(t, ct);
        }, ct);
        return await RevenueAllocationsAsync(orderId, ct);
    }

    /// <summary>
    /// Computes the split of the order's sales across its trips by a rule; the rounding remainder goes to the last trip.
    /// The result can be saved (apply) and later overridden manually with setRevenueAllocations.
    /// </summary>
    public async Task<IReadOnlyList<RevenueAllocationDto>> ComputeRevenueAllocationsAsync(Guid orderId, ComputeRevenueAllocationRequest req, CancellationToken ct)
    {
        var info = await modules.SendAsync<OrderBillingInfoResponse>("transport/orders/billing-info", new OrderBillingInfoRequest(orderId), ct);
        var sales = info.SalesLines.Sum(l => l.Amount);
        var direct = req.DirectAmount is null ? 0m : new MoneyDto(req.DirectAmount, info.Currency).ToMoney().Amount;
        if (direct < 0 || direct > sales)
            throw new ValidationException("invalid_direct_amount", "The amount kept on the order must be between 0 and the order sales.")
                .P("orderTotal", InvoiceService.S(sales)).P("currency", info.Currency);
        var trips = info.Trips.OrderBy(t => t.Number).ToList();
        if (trips.Count == 0) throw new ValidationException("no_trips", "The order has no confirmed trips to allocate to.").P("order", info.Number);
        var toSplit = sales - direct;
        IReadOnlyList<decimal> weights = req.Rule switch
        {
            RevenueAllocationRule.EqualPerTrip => trips.Select(_ => 1m).ToList(),
            RevenueAllocationRule.PalletKm => trips.Select(t => t.PalletKm
                ?? throw new ValidationException("distance_missing", $"Trip {t.Number} has a leg without distance or pallets.").P("trip", t.Number)).ToList(),
            _ => await CostWeightsAsync(orderId, trips, ct),
        };
        var totalWeight = weights.Sum();
        if (totalWeight <= 0)
            throw new ValidationException(req.Rule == RevenueAllocationRule.ProportionalToCost ? "costs_missing" : "distance_missing",
                "The allocation weights are all zero.").P("rule", req.Rule);
        var result = new List<RevenueAllocationInput>();
        var allocated = 0m;
        for (var i = 0; i < trips.Count; i++)
        {
            var amount = i == trips.Count - 1 ? toSplit - allocated : decimal.Round(toSplit * weights[i] / totalWeight, 2, MidpointRounding.AwayFromZero);
            allocated += amount;
            result.Add(new RevenueAllocationInput(trips[i].TripId, InvoiceService.S(amount)));
        }
        if (direct > 0) result.Add(new RevenueAllocationInput(null, InvoiceService.S(direct)));
        if (req.Apply) return await SetRevenueAllocationsAsync(orderId, new SetRevenueAllocationsRequest(result), ct);
        return result.Select(r => new RevenueAllocationDto(r.TripId, trips.FirstOrDefault(t => t.TripId == r.TripId)?.Number,
            new MoneyDto(r.Amount, info.Currency))).ToList();
    }

    private async Task<IReadOnlyList<decimal>> CostWeightsAsync(Guid orderId, IReadOnlyList<TripRefContract> trips, CancellationToken ct)
    {
        var costs = await db.Costs.AsNoTracking().Where(c => c.OrderId == orderId && c.TripId != null).ToListAsync(ct);
        return trips.Select(t => costs.Where(c => c.TripId == t.TripId).Sum(c => c.Amount)).ToList();
    }

    /// <summary>Order finance summary: every amount with currency and basis (estimate / contracted / actual).</summary>
    public async Task<OrderFinanceDto> OrderSummaryAsync(Guid orderId, CancellationToken ct)
    {
        var info = await modules.SendAsync<OrderBillingInfoResponse>("transport/orders/billing-info", new OrderBillingInfoRequest(orderId), ct);
        var cur = info.Currency;
        var sales = info.SalesLines.Sum(l => l.Amount);
        var allocations = await db.RevenueAllocations.AsNoTracking().Where(r => r.OrderId == orderId).ToListAsync(ct);
        var breakdown = allocations.Count > 0
            ? allocations.OrderBy(a => a.TripId is null).ThenBy(a => a.TripNumber)
                .Select(a => new AmountBreakdownDto(a.TripId, a.TripNumber, null, MoneyDto.From(a.Amount, cur), CostBasis.Contracted)).ToList()
            : info.SalesLines.Select(l => new AmountBreakdownDto(null, null, l.Description, MoneyDto.From(l.Amount, cur), CostBasis.Contracted)).ToList();
        var costs = await db.Costs.AsNoTracking().Where(c => c.OrderId == orderId).OrderBy(c => c.CreatedAt).ToListAsync(ct);
        decimal Sum(CostBasis b) => costs.Where(c => c.Basis == b).Sum(c => c.Amount);
        var costTotal = costs.Sum(c => c.Amount);
        var list = await invoices.ListAsync(orderId, null, null, null, null, ct);
        var received = list.Where(i => i.Kind != InvoiceKind.Proforma).Sum(i => decimal.Parse(i.Paid.Amount, CultureInfo.InvariantCulture))
                       - list.Where(i => i.Kind == InvoiceKind.Final).Sum(i => 0m);
        // A transferred advance is counted once: on the advance invoice (its payment), not again on the final one.
        var transferred = await db.AdvanceApplications.AsNoTracking()
            .Where(a => db.Invoices.Any(i => i.Id == a.FinalInvoiceId && i.Lines.Any(l => l.OrderId == orderId))).SumAsync(a => (decimal?)a.Amount, ct) ?? 0m;
        received -= transferred;
        var final = await db.Finalizations.AsNoTracking().SingleOrDefaultAsync(f => f.OrderId == orderId, ct);
        return new OrderFinanceDto(orderId, info.Number, cur, MoneyDto.From(sales, cur), breakdown,
            MoneyDto.From(costTotal, cur), MoneyDto.From(Sum(CostBasis.Estimate), cur), MoneyDto.From(Sum(CostBasis.Contracted), cur),
            MoneyDto.From(Sum(CostBasis.Actual), cur), costs.Select(ToDto).ToList(),
            MoneyDto.From(sales - costTotal, cur), MoneyDto.From(Sum(CostBasis.Estimate), cur),
            list, MoneyDto.From(received, cur), MoneyDto.From(sales - received, cur), final is not null, final?.InvoiceId);
    }
}

public sealed class SettlementService(IFinanceDb db, IModuleClient modules, ICurrentUser user, IClock clock, IUnitOfWork uow)
{
    private static SettlementSummaryDto Summary(TripSettlement s) => new(s.Id, s.TripId, s.TripNumber, s.VersionNo, s.Status,
        MoneyDto.From(s.Revenue, s.Currency), MoneyDto.From(s.CostBasisTotal, s.Currency), MoneyDto.From(s.Contribution, s.Currency), s.OperationallyCompletedAt);

    public async Task<IReadOnlyList<SettlementSummaryDto>> ListAsync(SettlementStatus? status, Guid? tripId, CancellationToken ct) =>
        (await db.Settlements.AsNoTracking().Where(s => (status == null || s.Status == status) && (tripId == null || s.TripId == tripId))
            .OrderByDescending(s => s.CreatedAt).Take(300).ToListAsync(ct)).Select(Summary).ToList();

    public async Task<SettlementDto> GetAsync(Guid id, CancellationToken ct)
    {
        var s = await db.Settlements.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("settlement", id);
        var cur = s.Currency;
        var allocations = await db.RevenueAllocations.AsNoTracking().Where(r => s.OrderIds.Contains(r.OrderId)).ToListAsync(ct);
        var parts = new List<SettlementRevenuePartDto>();
        var orderNumbers = new List<string>();
        foreach (var orderId in s.OrderIds)
        {
            var info = await modules.SendAsync<OrderBillingInfoResponse>("transport/orders/billing-info", new OrderBillingInfoRequest(orderId), ct);
            orderNumbers.Add(info.Number);
            var mine = allocations.Where(a => a.OrderId == orderId).OrderBy(a => a.TripId is null).ThenBy(a => a.TripNumber)
                .Select(a => new RevenueAllocationDto(a.TripId, a.TripNumber, MoneyDto.From(a.Amount, cur))).ToList();
            parts.Add(new SettlementRevenuePartDto(orderId, info.Number, MoneyDto.From(info.SalesLines.Sum(l => l.Amount), cur), mine));
        }
        var costs = await db.Costs.AsNoTracking().Where(c => s.OrderIds.Contains(c.OrderId)).OrderBy(c => c.CreatedAt).ToListAsync(ct);
        var rows = costs.Select(c => new SettlementCostRowDto(c.Id, c.Description, c.Basis, MoneyDto.From(c.Amount, cur),
            c.TripId == s.TripId ? MoneyDto.From(c.Amount, cur) : null)).ToList();
        var onTrip = costs.Where(c => c.TripId == s.TripId).ToList();
        var bases = onTrip.Select(c => c.Basis).Distinct().OrderBy(b => b).ToList();
        var awaitingInvoice = onTrip.Any(c => c.Basis == CostBasis.Contracted && c.IncomingInvoiceNumber is null);
        var ready = false;
        foreach (var orderId in s.OrderIds)
        {
            var info = await modules.SendAsync<OrderBillingInfoResponse>("transport/orders/billing-info", new OrderBillingInfoRequest(orderId), ct);
            ready |= info.Delivered && !await db.Finalizations.AnyAsync(f => f.OrderId == orderId, ct);
        }
        return new SettlementDto(s.Id, s.TripId, s.TripNumber, s.VersionNo, s.Status, cur, s.Route, s.CarrierType, s.CarrierName, orderNumbers,
            MoneyDto.From(s.Revenue, cur), parts, MoneyDto.From(s.CostBasisTotal, cur), bases, awaitingInvoice,
            MoneyDto.From(s.Contribution, cur), rows, MoneyDto.From(onTrip.Sum(c => c.Amount), cur), MoneyDto.From(0m, cur),
            s.OperationallyCompletedAt, s.ClosedAt, s.ClosedBy, ready, s.Version);
    }

    /// <summary>Supplier (carrier) invoice for a trip settlement: link to the open cost of the trip, or create an actual cost.</summary>
    public async Task<SettlementDto> LinkIncomingInvoiceAsync(Guid settlementId, SettlementIncomingInvoiceRequest req, CancellationToken ct)
    {
        await uow.ExecuteAsync(async () =>
        {
            var s = await db.Settlements.FindAsync([settlementId], ct) ?? throw new NotFoundException("settlement", settlementId);
            if (s.Status == SettlementStatus.Closed)
                throw new ConflictException("settlement_closed", $"Settlement {s.TripNumber} v{s.VersionNo} is closed.").P("trip", s.TripNumber).P("version", s.VersionNo);
            Cost? cost;
            if (req.CostId is { } cid)
                cost = await db.Costs.SingleOrDefaultAsync(c => c.Id == cid && c.TripId == s.TripId, ct) ?? throw new NotFoundException("cost", cid);
            else
            {
                var open = await db.Costs.Where(c => c.TripId == s.TripId && c.IncomingInvoiceNumber == null).ToListAsync(ct);
                var pending = req.DocumentId is { } d ? open.Where(c => c.IncomingDocumentId == d).ToList() : [];
                cost = pending.Count == 1 ? pending[0]
                    : open.Count(c => c.Basis != CostBasis.Actual) == 1 ? open.Single(c => c.Basis != CostBasis.Actual)
                    : open.Count == 1 ? open[0]
                    : open.Count == 0 ? null
                    : throw new ValidationException("cost_required", "The trip has several open costs; choose which one the invoice belongs to.")
                        .P("count", open.Count).With("costs", open.Select(CostService.ToDto).ToList());
            }
            var complete = req.InvoiceNumber is not null && req.Amount is not null;
            if (cost is null)
            {
                if (!complete)
                    throw new ValidationException("invoice_fields_required", "There is no open cost on this trip; enter the invoice number and amount.");
                var money = new MoneyDto(req.Amount!, req.Currency ?? s.Currency).ToMoney();
                if (money.Currency != s.Currency)
                    throw new ValidationException("currency_mismatch", $"The supplier invoice is in {money.Currency}, the settlement in {s.Currency}.")
                        .P("currency", money.Currency).P("settlementCurrency", s.Currency);
                string? supplier = null;
                if (req.SupplierId is { } sid)
                    supplier = (await modules.SendAsync<PartyLookupResponse?>("parties/get", new PartyLookupRequest(sid), ct))?.Name
                               ?? throw new ValidationException("supplier_not_found", "The supplier does not exist.");
                var orderId = s.OrderIds.FirstOrDefault();
                var info = await modules.SendAsync<OrderBillingInfoResponse>("transport/orders/billing-info", new OrderBillingInfoRequest(orderId), ct);
                db.Costs.Add(new Cost
                {
                    Id = Ids.New(), OrderId = orderId, OrderNumber = info.Number, TripId = s.TripId, TripNumber = s.TripNumber,
                    Description = req.InvoiceNumber!, SupplierId = req.SupplierId, SupplierName = supplier, Basis = CostBasis.Actual,
                    Amount = money.Amount, Currency = money.Currency, IncomingInvoiceNumber = req.InvoiceNumber, IncomingDocumentId = req.DocumentId,
                    CreatedAt = clock.UtcNow,
                });
            }
            else
            {
                if (req.DocumentId is { } doc) cost.IncomingDocumentId = doc;
                if (complete)
                {
                    var money = new MoneyDto(req.Amount!, req.Currency ?? cost.Currency).ToMoney();
                    if (money.Currency != cost.Currency)
                        throw new ValidationException("currency_mismatch", $"The supplier invoice is in {money.Currency}, the cost in {cost.Currency}.")
                            .P("currency", money.Currency).P("costCurrency", cost.Currency);
                    cost.LinkIncomingInvoice(req.InvoiceNumber!, money.Amount, req.Reason);
                }
                else if (req.DocumentId is null)
                    throw new ValidationException("invoice_fields_required", "Send the uploaded document, or the invoice number and amount.");
            }
            await db.SaveChangesAsync(ct);
            await RecalculateAsync(s.TripId, ct);
        }, ct);
        return await GetAsync(settlementId, ct);
    }

    public async Task<SettlementDto> CloseAsync(Guid id, uint? version, CancellationToken ct)
    {
        var s = await db.Settlements.FindAsync([id], ct) ?? throw new NotFoundException("settlement", id);
        if (version is { } v) db.SetOriginalVersion(s, v);
        s.Close(clock.UtcNow, user.Name);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    /// <summary>Called on TripCompleted (outbox) and manually: opens the draft settlement of a trip.</summary>
    public async Task<SettlementDto> OpenForTripAsync(Guid tripId, CancellationToken ct)
    {
        var id = await uow.ExecuteAsync(async () =>
        {
            var existing = await db.Settlements.Where(s => s.TripId == tripId).OrderByDescending(s => s.VersionNo).FirstOrDefaultAsync(ct);
            if (existing is not null) return existing.Id;
            var trip = await modules.SendAsync<TripInfoResponse>("transport/trips/info", new TripInfoRequest(tripId), ct);
            var s = new TripSettlement
            {
                Id = Ids.New(), TripId = tripId, TripNumber = trip.Number, Status = SettlementStatus.Open, Route = trip.Route,
                CarrierType = trip.CarrierType, CarrierName = trip.CarrierType == "subcontracted" ? trip.SubcontractorName : trip.VehicleLabel,
                OrderIds = [.. trip.OrderIds], OperationallyCompletedAt = trip.CompletedAt, CreatedAt = clock.UtcNow,
            };
            db.Settlements.Add(s);
            await db.SaveChangesAsync(ct);
            await RecalculateAsync(tripId, ct);
            return s.Id;
        }, ct);
        return await GetAsync(id, ct);
    }

    /// <summary>Revenue/cost change on a trip: recalc the open settlement, or open a corrective version when the last one is closed.</summary>
    public async Task RecalculateAsync(Guid tripId, CancellationToken ct)
    {
        var s = await db.Settlements.Where(x => x.TripId == tripId).OrderByDescending(x => x.VersionNo).FirstOrDefaultAsync(ct);
        if (s is null) return;
        var revenue = await db.RevenueAllocations.Where(r => r.TripId == tripId).SumAsync(r => (decimal?)r.Amount, ct) ?? 0m;
        var costs = await db.Costs.Where(c => c.TripId == tripId).SumAsync(c => (decimal?)c.Amount, ct) ?? 0m;
        if (s.Status == SettlementStatus.Closed)
        {
            if (s.Revenue == revenue && s.CostBasisTotal == costs) return;
            s = s.Corrective(clock.UtcNow);
            db.Settlements.Add(s);
        }
        s.Recalculate(revenue, costs);
        await db.SaveChangesAsync(ct);
    }
}

public sealed class TripCompletedHandler(SettlementService settlements) : IEventHandler<TripCompleted>
{
    public async Task HandleAsync(TripCompleted e, CancellationToken ct) => await settlements.OpenForTripAsync(e.TripId, ct);
}

public sealed class FinanceReporting(IFinanceDb db, InvoiceService invoices)
{
    public async Task<FinanceWorkItemsResponse> WorkItemsAsync(DateOnly today, CancellationToken ct)
    {
        var list = await db.Invoices.AsNoTracking().Include(i => i.Lines).Include(i => i.AdvanceApplications)
            .Where(i => i.Status == InvoiceStatus.Issued && i.Kind != InvoiceKind.Proforma && i.DueDate != null && i.DueDate < today).ToListAsync(ct);
        var alloc = await invoices.AllocatedByInvoiceAsync(list.Select(i => i.Id).ToList(), ct);
        var applied = await db.AdvanceApplications.AsNoTracking().Select(a => a.AdvanceInvoiceId).ToListAsync(ct);
        var overdue = list.Where(i => !applied.Contains(i.Id)).Select(i => (i, open: i.OpenAmount(alloc.GetValueOrDefault(i.Id)))).Where(x => x.open > 0).ToList();
        var items = overdue.OrderBy(x => x.i.DueDate).Select(x =>
        {
            var days = today.DayNumber - x.i.DueDate!.Value.DayNumber;
            return new FinanceWorkItem($"invoice-{x.i.Id}", "money", days > 30 ? "urgent" : "watch",
                MessageDto.Of("invoice_overdue", ("invoice", x.i.Number), ("client", x.i.ClientName), ("open", MessageDto.Money(x.open)),
                    ("total", MessageDto.Money(x.i.Total)), ("currency", x.i.Currency)),
                MessageDto.Of("due_overdue_days", ("dueDate", x.i.DueDate.Value), ("days", days)),
                new DateTimeOffset(x.i.DueDate.Value.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero),
                "record_payment", "invoice", x.i.Id, x.i.Number, x.i.Lines.Select(l => l.OrderId).Distinct().ToList());
        }).ToList();
        var currency = overdue.Select(x => x.i.Currency).FirstOrDefault() ?? "EUR";
        return new FinanceWorkItemsResponse(items, new FinanceCounters(overdue.Count,
            InvoiceService.S(overdue.Where(x => x.i.Currency == currency).Sum(x => x.open)), currency));
    }

    public async Task<OrderBillingStatesResponse> OrderStatesAsync(IReadOnlyList<Guid> orderIds, DateOnly today, IReadOnlyDictionary<Guid, (decimal Sales, string Currency)> sales, CancellationToken ct)
    {
        var all = await db.Invoices.AsNoTracking().Include(i => i.Lines).Include(i => i.AdvanceApplications)
            .Where(i => i.Status == InvoiceStatus.Issued && i.Lines.Any(l => orderIds.Contains(l.OrderId))).ToListAsync(ct);
        var alloc = await invoices.AllocatedByInvoiceAsync(all.Select(i => i.Id).ToList(), ct);
        var result = new List<OrderBillingState>();
        foreach (var orderId in orderIds)
        {
            var (total, cur) = sales.TryGetValue(orderId, out var s) ? s : (0m, "EUR");
            var mine = all.Where(i => i.Lines.Any(l => l.OrderId == orderId)).ToList();
            var final = mine.FirstOrDefault(i => i.Kind == InvoiceKind.Final);
            var received = mine.Where(i => i.Kind != InvoiceKind.Proforma).Sum(i => alloc.GetValueOrDefault(i.Id));
            var overdue = mine.Any(i => i.Kind != InvoiceKind.Proforma && i.DueDate < today && i.OpenAmount(alloc.GetValueOrDefault(i.Id)) > 0
                                        && !(i.Kind == InvoiceKind.Advance && final is not null));
            string state, code;
            var closed = false;
            if (final is not null && final.OpenAmount(alloc.GetValueOrDefault(final.Id)) <= 0) { state = "done"; code = "billing_paid"; closed = true; }
            else if (overdue) { state = "problem"; code = "billing_overdue"; }
            else if (final is not null) { state = "in_progress"; code = "billing_invoiced"; }
            else if (received > 0) { state = "in_progress"; code = "billing_advance_received"; }
            else if (mine.Any()) { state = "in_progress"; code = "billing_advance_invoiced"; }
            else { state = "not_started"; code = "billing_not_invoiced"; }
            var message = MessageDto.Of(code, ("received", MessageDto.Money(received)), ("total", MessageDto.Money(final?.Total ?? total)), ("currency", cur));
            var invoiced = mine.Any(i => i.Kind != InvoiceKind.Proforma);
            string? payment = !invoiced ? null : closed ? "paid" : overdue ? "overdue" : received > 0 ? "partiallyPaid" : "notDue";
            result.Add(new OrderBillingState(orderId, state, message, InvoiceService.S(received), InvoiceService.S(total), cur, final is not null, closed, payment));
        }
        return new OrderBillingStatesResponse(result);
    }
}

/// <summary>OrderToCash saga steps on the finance side (O13: cancelling a started job).</summary>
public sealed class FinanceCancellation(IFinanceDb db)
{
    public async Task<OrderCancelCheckResponse> CheckAsync(Guid orderId, CancellationToken ct)
    {
        var final = await db.Finalizations.AsNoTracking().Where(f => f.OrderId == orderId)
            .Join(db.Invoices, f => f.InvoiceId, i => i.Id, (f, i) => i.Number).FirstOrDefaultAsync(ct);
        return new OrderCancelCheckResponse(final is null, final);
    }

    /// <summary>
    /// Compensation: advance and proforma invoices of the order are voided; payments allocated to them return to the client's
    /// free credit (to be refunded or used later). Costs already incurred stay (they are the cost of the cancellation).
    /// </summary>
    public async Task<CancelOrderFinanceResponse> CancelAsync(Guid orderId, CancellationToken ct)
    {
        await db.LockOrderAsync(orderId, ct);
        if (await db.Finalizations.AnyAsync(f => f.OrderId == orderId, ct))
            throw new ConflictException("order_already_invoiced", "The order is on a final invoice; cancel it with a credit note instead.");
        var invoices = await db.Invoices.Where(i => i.Status == InvoiceStatus.Issued && i.Kind != InvoiceKind.Final && i.Lines.Any(l => l.OrderId == orderId))
            .ToListAsync(ct);
        var ids = invoices.Select(i => i.Id).ToList();
        var allocations = await db.Allocations.Where(a => ids.Contains(a.InvoiceId)).ToListAsync(ct);
        db.Allocations.RemoveRange(allocations);
        foreach (var i in invoices) i.Status = InvoiceStatus.Cancelled;
        var costs = await db.Costs.Where(c => c.OrderId == orderId).ToListAsync(ct);
        await db.SaveChangesAsync(ct);
        var currency = invoices.FirstOrDefault()?.Currency ?? costs.FirstOrDefault()?.Currency ?? "EUR";
        return new CancelOrderFinanceResponse(invoices.Select(i => i.Number).ToList(), InvoiceService.S(allocations.Sum(a => a.Amount)),
            InvoiceService.S(costs.Sum(c => c.Amount)), currency);
    }
}

/// <summary>Amounts for the results views (weekly results, month summary).</summary>
public sealed class FinanceResults(IFinanceDb db, InvoiceService invoices)
{
    public async Task<IReadOnlyList<TripAmountItem>> TripAmountsAsync(IReadOnlyList<Guid> tripIds, CancellationToken ct)
    {
        var revenue = await db.RevenueAllocations.AsNoTracking().Where(r => r.TripId != null && tripIds.Contains(r.TripId.Value)).ToListAsync(ct);
        var costs = await db.Costs.AsNoTracking().Where(c => c.TripId != null && tripIds.Contains(c.TripId.Value)).ToListAsync(ct);
        var settlements = await db.Settlements.AsNoTracking().Where(s => tripIds.Contains(s.TripId)).ToListAsync(ct);
        return tripIds.Select(id =>
        {
            var r = revenue.Where(x => x.TripId == id).ToList();
            var c = costs.Where(x => x.TripId == id).ToList();
            var last = settlements.Where(s => s.TripId == id).OrderByDescending(s => s.VersionNo).FirstOrDefault();
            var currency = r.Select(x => x.Currency).Concat(c.Select(x => x.Currency)).FirstOrDefault() ?? "EUR";
            return new TripAmountItem(id, InvoiceService.S(r.Sum(x => x.Amount)), InvoiceService.S(c.Sum(x => x.Amount)),
                c.Count > 0 && c.All(x => x.Basis == CostBasis.Actual), last?.Status == SettlementStatus.Closed, currency);
        }).ToList();
    }

    /// <summary>Open receivables now: issued advance and final invoices (an advance already moved onto a final invoice counts once).</summary>
    public async Task<ReceivablesResponse> ReceivablesAsync(DateOnly today, CancellationToken ct)
    {
        var list = await db.Invoices.AsNoTracking().Include(i => i.AdvanceApplications)
            .Where(i => i.Status == InvoiceStatus.Issued && i.Kind != InvoiceKind.Proforma).ToListAsync(ct);
        var applied = await db.AdvanceApplications.AsNoTracking().Select(a => a.AdvanceInvoiceId).ToListAsync(ct);
        var alloc = await invoices.AllocatedByInvoiceAsync(list.Select(i => i.Id).ToList(), ct);
        var open = list.Where(i => !applied.Contains(i.Id)).Select(i => (i, open: i.OpenAmount(alloc.GetValueOrDefault(i.Id)))).Where(x => x.open > 0).ToList();
        var currency = open.Select(x => x.i.Currency).FirstOrDefault() ?? "EUR";
        var mine = open.Where(x => x.i.Currency == currency).ToList();
        return new ReceivablesResponse(InvoiceService.S(mine.Sum(x => x.open)), InvoiceService.S(mine.Where(x => x.i.DueDate < today).Sum(x => x.open)),
            open.Count, currency);
    }
}
