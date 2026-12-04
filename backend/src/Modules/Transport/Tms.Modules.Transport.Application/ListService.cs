using Microsoft.EntityFrameworkCore;
using Tms.Modules.Transport.Core.Domain;
using Tms.Shared.Abstractions.Kernel;
using Tms.Shared.Abstractions.Modules;

namespace Tms.Modules.Transport.Application;

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Total);

/// <summary>
/// Order and trip lists for the office screens. Own fields are filtered in the database; cross-module fields
/// (process state, documents, billing, problems) come in one batched call per module and are filtered in memory
/// over at most <see cref="MaxCandidates"/> newest matching orders.
/// </summary>
public sealed class ListService(ITransportDb db, IModuleClient modules, IClock clock, PlanningService planning)
{
    public const int MaxCandidates = 2000;
    private const string HomeCountry = "RS";
    private static readonly TimeZoneInfo Belgrade = TimeZoneInfo.FindSystemTimeZoneById("Europe/Belgrade");

    private static DateTimeOffset LocalMidnight(DateOnly d)
    {
        var local = d.ToDateTime(TimeOnly.MinValue);
        return new DateTimeOffset(local, Belgrade.GetUtcOffset(local)).ToUniversalTime();
    }

    public async Task<PagedResult<OrderListItemDto>> OrdersAsync(ListOrdersQuery q, CancellationToken ct)
    {
        var query = db.Orders.AsNoTracking().AsSplitQuery().Include(o => o.SalesLines).Include(o => o.Lots).ThenInclude(l => l.Legs).AsQueryable();
        if (q.Status is not null) query = query.Where(o => o.Status == q.Status);
        if (!string.IsNullOrWhiteSpace(q.Team)) query = query.Where(o => o.Team == q.Team);
        if (q.ClientId is not null) query = query.Where(o => o.ClientId == q.ClientId);
        if (q.OwnerUserId is not null) query = query.Where(o => o.OwnerUserId == q.OwnerUserId);
        if (!string.IsNullOrWhiteSpace(q.Search))
            query = query.Where(o => EF.Functions.ILike(o.Number, $"%{q.Search}%") || EF.Functions.ILike(o.ClientName, $"%{q.Search}%")
                                     || (o.ClientReference != null && EF.Functions.ILike(o.ClientReference, $"%{q.Search}%")));
        if (q.From is not null || q.To is not null)
        {
            var from = q.From is { } f ? LocalMidnight(f) : DateTimeOffset.MinValue;
            var to = q.To is { } t ? LocalMidnight(t.AddDays(1)) : DateTimeOffset.MaxValue;
            query = (q.DateField ?? OrderDateField.Loading) switch
            {
                OrderDateField.Created => query.Where(o => o.CreatedAt >= from && o.CreatedAt < to),
                OrderDateField.Unloading => query.Where(o => (o.DeliveryTo ?? o.DeliveryFrom) >= from && (o.DeliveryTo ?? o.DeliveryFrom) < to),
                _ => query.Where(o => (o.PickupFrom ?? o.PickupTo) >= from && (o.PickupFrom ?? o.PickupTo) < to),
            };
        }
        var orders = await query.OrderByDescending(o => o.Number).Take(MaxCandidates).ToListAsync(ct);
        var ids = orders.Select(o => o.Id).ToList();

        var loads = await db.TripLoads.AsNoTracking().Where(l => ids.Contains(l.OrderId)).Select(l => new { l.OrderId, l.TripId }).ToListAsync(ct);
        var tripIds = loads.Select(l => l.TripId).Distinct().ToList();
        var trips = await db.Trips.AsNoTracking().Where(t => tripIds.Contains(t.Id)).Select(t => new { t.Id, t.Number, t.CarrierType }).ToDictionaryAsync(t => t.Id, ct);

        var docs = new Dictionary<Guid, DocumentsOrderStatusItem>();
        var billing = new Dictionary<Guid, OrderBillingStateItem>();
        var states = new Dictionary<Guid, string>();
        var problems = new Dictionary<Guid, ProblemItem>();
        if (ids.Count > 0)
        {
            docs = (await modules.SendAsync<DocumentsOrderStatusResponse>("documents/orders/status", new DocumentsOrderStatusRequest(ids), ct)).Items.ToDictionary(x => x.OrderId);
            var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.UtcNow, Belgrade).DateTime);
            billing = (await modules.SendAsync<OrderBillingStatesResponse>("finance/reporting/order-billing", new OrderBillingStatesRequest(ids, today), ct)).Items.ToDictionary(x => x.OrderId);
            states = (await modules.SendAsync<IReadOnlyList<OrderProcessStateItem>>("saga/orders/states", new OrderProcessStatesRequest(ids), ct)).ToDictionary(x => x.OrderId, x => x.State);
            problems = (await modules.SendAsync<IReadOnlyList<ProblemItem>>("reporting/orders/problems", new ProblemsRequest(ids), ct)).ToDictionary(x => x.Id);
        }

        var rows = orders.Select(o =>
        {
            var legs = o.Lots.SelectMany(l => l.Legs).ToList();
            var firstLegs = o.Lots.Select(l => l.Legs.OrderBy(g => g.Seq).FirstOrDefault()).Where(g => g is not null).ToList();
            var lastLegs = o.Lots.Select(l => l.Legs.OrderBy(g => g.Seq).LastOrDefault()).Where(g => g is not null).ToList();
            var origin = firstLegs.FirstOrDefault()?.From.Country ?? o.Pickup?.Country;
            var destination = lastLegs.FirstOrDefault()?.To.Country ?? o.Delivery?.Country;
            TransportMode? mode = origin is null || destination is null ? null
                : origin == HomeCountry && destination == HomeCountry ? TransportMode.Domestic
                : origin == HomeCountry ? TransportMode.Export
                : destination == HomeCountry ? TransportMode.Import : TransportMode.Transit;
            var orderTrips = loads.Where(l => l.OrderId == o.Id).Select(l => trips[l.TripId]).DistinctBy(t => t.Id).ToList();
            Realization? realization = orderTrips.Count == 0 ? null
                : orderTrips.All(t => t.CarrierType == CarrierType.Own) ? Realization.Own
                : orderTrips.All(t => t.CarrierType == CarrierType.Subcontracted) ? Realization.Subcontracted : Realization.Mixed;
            var d = docs.GetValueOrDefault(o.Id);
            var b = billing.GetValueOrDefault(o.Id);
            InvoicingState invoicing = b?.FinalIssued == true ? InvoicingState.Invoiced
                : o.DeliveredAt is null ? InvoicingState.NotReady
                : d?.Complete == true ? InvoicingState.Ready : InvoicingState.AwaitingDocuments;
            PaymentState? payment = b?.Payment is { } p && Enum.TryParse<PaymentState>(p, true, out var ps) ? ps : null;
            ToCashState? toCash = states.TryGetValue(o.Id, out var st) && Enum.TryParse<ToCashState>(st, true, out var cs) ? cs : null;
            var problem = problems.GetValueOrDefault(o.Id);
            return o.ToListItem() with
            {
                ToCashState = toCash,
                TripNumbers = orderTrips.Select(t => t.Number).OrderBy(n => n).ToList(),
                Documents = d is null ? null : new DocumentsProgressDto(d.AcceptedCount, d.RequiredCount),
                Problem = problem?.Message,
                ProblemUrgency = problem is null ? null : Enum.Parse<ProblemUrgency>(problem.Urgency, true),
                DistanceKm = legs.Count > 0 && legs.All(g => g.DistanceKm is not null) ? legs.Sum(g => g.DistanceKm!.Value) : null,
                OriginCountry = origin, DestinationCountry = destination, TransportMode = mode, Realization = realization,
                Invoicing = invoicing, Payment = payment,
            };
        });
        if (q.ToCashState is { } fs) rows = rows.Where(r => r.ToCashState == fs);
        if (q.TransportMode is { } fm) rows = rows.Where(r => r.TransportMode == fm);
        if (q.Realization is { } fr) rows = rows.Where(r => r.Realization == fr);
        if (q.Invoicing is { } fi) rows = rows.Where(r => r.Invoicing == fi);
        if (q.Payment is { } fp) rows = rows.Where(r => r.Payment == fp);
        if (q.HasProblem is { } hp) rows = rows.Where(r => (r.Problem is not null) == hp);
        var all = rows.ToList();
        var pageSize = Math.Clamp(q.PageSize ?? 50, 1, 200);
        var page = Math.Max(q.Page ?? 1, 1);
        return new PagedResult<OrderListItemDto>(all.Skip((page - 1) * pageSize).Take(pageSize).ToList(), all.Count);
    }

    public async Task<IReadOnlyList<TripListItemDto>> TripsAsync(DateOnly? date, DateOnly? from, DateOnly? to, TripPlanState? state, bool? active,
        CarrierType? carrierType, bool? hasProblem, CancellationToken ct)
    {
        var list = await planning.ListTripsAsync(date, from, to, state, active, ct);
        if (carrierType is not null) list = list.Where(t => t.CarrierType == carrierType).ToList();
        var problems = list.Count == 0 ? new Dictionary<Guid, ProblemItem>()
            : (await modules.SendAsync<IReadOnlyList<ProblemItem>>("reporting/trips/problems", new ProblemsRequest(list.Select(t => t.Id).ToList()), ct))
              .ToDictionary(p => p.Id);
        var rows = list.Select(t => problems.TryGetValue(t.Id, out var p)
            ? t with { Problem = p.Message, ProblemUrgency = Enum.Parse<ProblemUrgency>(p.Urgency, true) } : t);
        if (hasProblem is { } hp) rows = rows.Where(r => (r.Problem is not null) == hp);
        return rows.ToList();
    }

    public async Task<IReadOnlyList<TripInRangeItem>> TripsInRangeAsync(DateOnly from, DateOnly to, CancellationToken ct) =>
        await db.Trips.AsNoTracking().Where(t => t.PlanDate >= from && t.PlanDate <= to)
            .Select(t => new TripInRangeItem(t.Id, t.Number, t.PlanDate, t.ExecutionState == TripExecutionState.Completed)).ToListAsync(ct);
}
