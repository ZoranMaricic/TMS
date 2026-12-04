using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tms.Modules.Transport.Core.Domain;
using Tms.Shared.Abstractions.Auth;
using Tms.Shared.Abstractions.Data;
using Tms.Shared.Abstractions.Exceptions;
using Tms.Shared.Abstractions.Kernel;
using Tms.Shared.Abstractions.Modules;

namespace Tms.Modules.Transport.Application;

public sealed class OrderService(ITransportDb db, IModuleClient modules, ICurrentUser user, IClock clock, IUnitOfWork uow)
{
    private IQueryable<Order> Orders => db.Orders.Include(o => o.SalesLines).Include(o => o.Lots).ThenInclude(l => l.Legs);

    public async Task<Order> LoadAsync(Guid id, CancellationToken ct) =>
        await Orders.SingleOrDefaultAsync(o => o.Id == id, ct) ?? throw new NotFoundException("order", id);

    public async Task<IReadOnlyList<OrderListItemDto>> ListAsync(OrderStatus? status, string? search, string? team, CancellationToken ct)
    {
        var q = Orders.AsNoTracking().AsSplitQuery();
        if (status is not null) q = q.Where(o => o.Status == status);
        if (!string.IsNullOrWhiteSpace(team)) q = q.Where(o => o.Team == team);
        if (!string.IsNullOrWhiteSpace(search))
            q = q.Where(o => EF.Functions.ILike(o.Number, $"%{search}%") || EF.Functions.ILike(o.ClientName, $"%{search}%")
                             || (o.ClientReference != null && EF.Functions.ILike(o.ClientReference, $"%{search}%")));
        var list = await q.OrderByDescending(o => o.Number).Take(300).ToListAsync(ct);
        return list.Select(o => o.ToListItem()).ToList();
    }

    public async Task<OrderDetailDto> GetAsync(Guid id, CancellationToken ct)
    {
        var o = await Orders.AsNoTracking().AsSplitQuery().SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("order", id);
        return await ToDetailAsync(o, ct);
    }

    /// <summary>Bulk owner change. The owner must be an active office user; unknown orders are reported per item.</summary>
    public async Task<BulkOwnerResponse> BulkOwnerAsync(BulkOwnerRequest req, CancellationToken ct)
    {
        if (req.OrderIds.Count is 0 or > 500) throw new ValidationException("invalid_selection", "Select between 1 and 500 orders.").P("max", 500);
        var owner = (await modules.SendAsync<IReadOnlyList<UserLookupItem>>("access/users/lookup", new UserLookupRequest([req.OwnerUserId]), ct)).SingleOrDefault();
        if (owner is null || !owner.IsActive || !owner.Roles.Any(r => Tms.Shared.Abstractions.Auth.Roles.Office.Contains(r)))
            throw new ValidationException("owner_not_assignable", "The owner must be an active office user.").P("userId", req.OwnerUserId);
        return await uow.ExecuteAsync(async () =>
        {
            var orders = await db.Orders.Where(o => req.OrderIds.Contains(o.Id)).ToListAsync(ct);
            var failed = req.OrderIds.Distinct().Where(id => orders.All(o => o.Id != id))
                .Select(id => new BulkFailureDto(id, "not_found", MessageDto.P(("entity", "order"), ("id", id.ToString())))).ToList();
            var updated = 0;
            foreach (var o in orders.Where(o => o.OwnerUserId != owner.Id))
            {
                o.OwnerUserId = owner.Id;
                o.OwnerName = owner.DisplayName;
                Log(o.Id, null, "owner_changed", MessageDto.P(("owner", owner.DisplayName)));
                updated++;
            }
            if (updated > 0) db.Publish(new OrderFlowChanged(orders.Select(o => o.Id).ToList(), null));
            await db.SaveChangesAsync(ct);
            return new BulkOwnerResponse(orders.Count, failed);
        }, ct);
    }

    public async Task<OrderDetailDto> GetByNumberAsync(string number, CancellationToken ct)
    {
        var id = await db.Orders.Where(o => o.Number == number).Select(o => (Guid?)o.Id).SingleOrDefaultAsync(ct) ?? throw new NotFoundException("order", number);
        return await GetAsync(id, ct);
    }

    private async Task<OrderDetailDto> ToDetailAsync(Order o, CancellationToken ct)
    {
        var legIds = o.Legs.Select(l => l.Id).ToList();
        var loads = await db.TripLoads.AsNoTracking().Where(l => legIds.Contains(l.LegId)).ToListAsync(ct);
        var tripIds = loads.Select(l => l.TripId).Distinct().ToList();
        var trips = await db.Trips.AsNoTracking().Include(t => t.Stops).Include(t => t.Loads)
            .Where(t => tripIds.Contains(t.Id)).ToListAsync(ct);
        var tripNumbers = trips.ToDictionary(t => t.Id, t => t.Number);
        var legTrips = loads.GroupBy(l => l.LegId).ToDictionary(g => g.Key, g =>
        {
            var l = g.OrderByDescending(x => x.IsCurrent).First();
            return (l.TripId, tripNumbers.GetValueOrDefault(l.TripId, "?"), l.IsCurrent);
        });
        return new OrderDetailDto(o.Id, o.Number, o.Status, o.ClientId, o.ClientName, o.ClientReference, o.Team,
            o.QuoteId is null ? null : new QuoteRefDto(o.QuoteId.Value, o.QuoteNumber!, o.QuoteVersion ?? 1), o.Currency, o.Route(),
            LocationDto.From(o.Pickup), o.PickupFrom, o.PickupTo, LocationDto.From(o.Delivery), o.DeliveryFrom, o.DeliveryTo, o.Notes,
            o.SalesLines.OrderBy(l => l.Sort).Select(l => new SalesLineDto(l.Id, l.Description, l.Quantity, l.Unit,
                MoneyDto.From(l.Amount, l.Currency), l.LockedFromQuote)).ToList(),
            MoneyDto.From(o.SalesTotal, o.Currency),
            o.Lots.OrderBy(l => l.Code).Select(l => l.ToDto(legTrips)).ToList(),
            trips.OrderBy(t => t.Number).Select(t => new OrderTripDto(t.Id, t.Number, t.Stage, t.ExecutionState, t.CarrierType,
                t.CarrierType == CarrierType.Own ? $"{t.VehicleLabel} · {t.DriverName}" : t.SubcontractorName, t.PlanVersion)).ToList(),
            o.Readiness(), o.CreatedByName, o.CreatedAt, o.HandedOverAt, o.DeliveredAt, o.Version);
    }

    private async Task<PartyLookupResponse> RequireClientAsync(Guid clientId, CancellationToken ct)
    {
        var party = await modules.SendAsync<PartyLookupResponse?>("parties/get", new PartyLookupRequest(clientId), ct)
                    ?? throw new ValidationException("client_not_found", "The client does not exist.");
        if (party.IsBlocked) throw new ValidationException("client_blocked", $"Client {party.Name} is blocked.").P("client", party.Name);
        return party;
    }

    public async Task<OrderDetailDto> CreateAsync(CreateOrderRequest req, CancellationToken ct)
    {
        var id = await uow.ExecuteAsync(async () =>
        {
            var client = req.ClientId is { } cid ? await RequireClientAsync(cid, ct) : null;
            var now = clock.UtcNow;
            var order = new Order
            {
                Id = Ids.New(),
                Number = $"N-{now.Year}-{await db.NextNumberAsync("N", now.Year, ct):D4}",
                Status = OrderStatus.Draft,
                ClientId = client?.Id ?? Guid.Empty, ClientName = client?.Name ?? "", ClientReference = req.ClientReference, Team = req.Team,
                Currency = (req.Currency ?? "EUR").ToUpperInvariant(),
                Pickup = req.Pickup?.ToLocation(), PickupFrom = req.PickupFrom, PickupTo = req.PickupTo,
                Delivery = req.Delivery?.ToLocation(), DeliveryFrom = req.DeliveryFrom, DeliveryTo = req.DeliveryTo,
                Notes = req.Notes, CreatedById = user.Id, CreatedByName = user.Name, CreatedAt = now,
                OwnerUserId = user.IsAuthenticated ? user.Id : null, OwnerName = user.IsAuthenticated ? user.Name : null,
            };
            SetSalesLines(order, req.SalesLines ?? []);
            foreach (var lot in req.Lots ?? []) AddLotInternal(order, lot);
            db.Orders.Add(order);
            Log(order.Id, null, "order_created", MessageDto.P(("order", order.Number)));
            await db.SaveChangesAsync(ct);
            return order.Id;
        }, ct);
        return await GetAsync(id, ct);
    }

    /// <summary>Called by Sales inside its transaction when a quote version is accepted.</summary>
    public async Task<CreateOrderFromQuoteResponse> CreateFromQuoteAsync(CreateOrderFromQuoteRequest req, CancellationToken ct)
    {
        return await uow.ExecuteAsync(async () =>
        {
            if (await db.Orders.AnyAsync(o => o.QuoteId == req.QuoteId && o.Status != OrderStatus.Cancelled, ct))
                throw new ConflictException("order_exists_for_quote", $"An order already exists for quote {req.QuoteNumber}.").P("quote", req.QuoteNumber);
            var client = await RequireClientAsync(req.ClientId, ct);
            var now = clock.UtcNow;
            var order = new Order
            {
                Id = Ids.New(),
                Number = $"N-{now.Year}-{await db.NextNumberAsync("N", now.Year, ct):D4}",
                Status = OrderStatus.Draft, ClientId = client.Id, ClientName = client.Name, Team = req.Team,
                QuoteId = req.QuoteId, QuoteNumber = req.QuoteNumber, QuoteVersion = req.QuoteVersion, Currency = req.Currency,
                Pickup = req.Pickup?.ToLocation(), PickupFrom = req.PickupFrom, PickupTo = req.PickupTo,
                Delivery = req.Delivery?.ToLocation(), DeliveryTo = req.DeliveryTo, Notes = req.Notes,
                CreatedById = req.CreatedById, CreatedByName = req.CreatedByName, CreatedAt = now,
                OwnerUserId = req.CreatedById, OwnerName = req.CreatedByName,
            };
            var sort = 1;
            foreach (var l in req.Lines)
                order.SalesLines.Add(new OrderSalesLine
                {
                    Id = Ids.New(), OrderId = order.Id, Sort = sort++, Description = l.Description, Quantity = l.Quantity,
                    Unit = l.Unit, Amount = l.Amount, Currency = req.Currency, LockedFromQuote = true,
                });
            AddLotInternal(order, new LotInput(req.CargoDescription ?? "", req.Pallets, req.MassKg, null, false));
            db.Orders.Add(order);
            Log(order.Id, null, "order_created_from_quote", MessageDto.P(("order", order.Number), ("quote", req.QuoteNumber), ("version", req.QuoteVersion)), req.CreatedByName);
            await db.SaveChangesAsync(ct);
            return new CreateOrderFromQuoteResponse(order.Id, order.Number);
        }, ct);
    }

    public async Task<OrderDetailDto> UpdateAsync(Guid id, UpdateOrderRequest req, CancellationToken ct)
    {
        var order = await LoadAsync(id, ct);
        db.SetOriginalVersion(order, req.Version);
        order.EnsureDraft();
        if (req.ClientId is { } cid && cid != order.ClientId)
        {
            var client = await RequireClientAsync(cid, ct);
            order.ClientId = client.Id;
            order.ClientName = client.Name;
        }
        if (req.Currency is { Length: 3 } cur && cur.ToUpperInvariant() != order.Currency)
        {
            if (order.SalesLines.Any(l => l.LockedFromQuote))
                throw new ConflictException("sales_lines_locked", "Sales lines are locked from the quote; change them through a new quote version.");
            order.Currency = cur.ToUpperInvariant();
        }
        order.ClientReference = req.ClientReference;
        order.Team = req.Team;
        order.Pickup = req.Pickup?.ToLocation();
        order.PickupFrom = req.PickupFrom; order.PickupTo = req.PickupTo;
        order.Delivery = req.Delivery?.ToLocation();
        order.DeliveryFrom = req.DeliveryFrom; order.DeliveryTo = req.DeliveryTo;
        order.Notes = req.Notes;
        if (req.SalesLines is not null)
        {
            if (order.SalesLines.Any(l => l.LockedFromQuote))
                throw new ConflictException("sales_lines_locked", "Sales lines are locked from the quote; change them through a new quote version.");
            SetSalesLines(order, req.SalesLines);
        }
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<IReadOnlyList<ReadinessItem>> ReadinessAsync(Guid id, CancellationToken ct) => (await LoadAsync(id, ct)).Readiness();

    public async Task<OrderDetailDto> HandOverAsync(Guid id, CancellationToken ct)
    {
        await uow.ExecuteAsync(async () =>
        {
            var order = await LoadAsync(id, ct);
            order.HandOver(clock.UtcNow);
            Log(order.Id, null, "order_handed_over", MessageDto.P(("order", order.Number)));
            db.Publish(new OrderHandedOver(order.Id, order.Number, order.ClientId));
            await db.SaveChangesAsync(ct);
        }, ct);
        return await GetAsync(id, ct);
    }

    public async Task<LotDto> AddLotAsync(Guid orderId, LotInput input, CancellationToken ct)
    {
        var order = await LoadAsync(orderId, ct);
        if (order.Status is OrderStatus.Completed or OrderStatus.Cancelled)
            throw new ConflictException("order_closed", $"Order {order.Number} is closed.").P("order", order.Number);
        var lot = AddLotInternal(order, input);
        if (order.Status == OrderStatus.Active && order.Pickup is not null && order.Delivery is not null)
            lot.Legs.Add(new Leg
            {
                Id = Ids.New(), LotId = lot.Id, Seq = 1, From = order.Pickup with { }, To = order.Delivery with { },
                ReadyFrom = order.PickupFrom, ReadyTo = order.PickupTo, DueFrom = order.DeliveryFrom, DueTo = order.DeliveryTo,
            });
        await db.SaveChangesAsync(ct);
        return lot.ToDto(new Dictionary<Guid, (Guid, string, bool)>());
    }

    public async Task DeleteLotAsync(Guid lotId, CancellationToken ct)
    {
        var orderId = await db.Lots.Where(l => l.Id == lotId).Select(l => (Guid?)l.OrderId).SingleOrDefaultAsync(ct)
                      ?? throw new NotFoundException("lot", lotId);
        var order = await LoadAsync(orderId, ct);
        order.EnsureDraft();
        order.Lots.Remove(order.Lot(lotId));
        await db.SaveChangesAsync(ct);
    }

    public async Task<LotDto> UpdateLotAsync(Guid lotId, UpdateLotRequest req, CancellationToken ct)
    {
        var orderId = await db.Lots.Where(l => l.Id == lotId).Select(l => (Guid?)l.OrderId).SingleOrDefaultAsync(ct)
                      ?? throw new NotFoundException("lot", lotId);
        return await uow.ExecuteAsync(async () =>
        {
            var order = await LoadAsync(orderId, ct);
            var lot = order.Lot(lotId);
            if (lot.Legs.Any(l => l.Status is LegStatus.InTransit or LegStatus.Delivered))
                throw new ConflictException("lot_in_transit", "The goods are already loaded; lot data can no longer change.").P("lot", lot.Code);
            ValidateLot(req.Pallets, req.MassKg);
            if (req.GoodsTypeCode != lot.GoodsTypeCode) await CatalogCheck.EnsureOfferedAsync(modules, "goodsTypes", req.GoodsTypeCode, ct);
            if (req.PackagingCode != lot.PackagingCode) await CatalogCheck.EnsureOfferedAsync(modules, "packaging", req.PackagingCode, ct);
            lot.GoodsTypeCode = req.GoodsTypeCode; lot.PackagingCode = req.PackagingCode;
            lot.Description = req.Description; lot.Pallets = req.Pallets; lot.MassKg = req.MassKg; lot.Ldm = req.Ldm; lot.Adr = req.Adr;
            // Refresh load snapshots and send affected plans back to draft.
            var loads = await db.TripLoads.Where(l => l.LotId == lotId).ToListAsync(ct);
            foreach (var tripId in loads.Select(l => l.TripId).Distinct())
            {
                var trip = await db.Trips.Include(t => t.Stops).Include(t => t.Loads).SingleAsync(t => t.Id == tripId, ct);
                foreach (var l in trip.Loads.Where(l => l.LotId == lotId)) { l.Pallets = req.Pallets; l.MassKg = req.MassKg; }
                trip.MarkModified();
            }
            db.Publish(new OrderFlowChanged([orderId], null));
            await db.SaveChangesAsync(ct);
            return lot.ToDto(new Dictionary<Guid, (Guid, string, bool)>());
        }, ct);
    }

    public async Task<SplitLotResponse> SplitLotAsync(Guid lotId, SplitLotRequest req, CancellationToken ct)
    {
        var orderId = await db.Lots.Where(l => l.Id == lotId).Select(l => (Guid?)l.OrderId).SingleOrDefaultAsync(ct)
                      ?? throw new NotFoundException("lot", lotId);
        var order = await LoadAsync(orderId, ct);
        var lot = order.Lot(lotId);
        if (await db.TripLoads.AnyAsync(l => l.LotId == lotId, ct))
            throw new ConflictException("lot_on_trip", $"Lot {lot.Code} is on a trip (draft included); remove it from the trip first.").P("lot", lot.Code);
        var created = lot.Split(req.Pallets, req.MassKg, order.NextLotCode());
        order.Lots.Add(created);
        db.Publish(new OrderFlowChanged([order.Id], null));
        Log(order.Id, null, "lot_split", MessageDto.P(("lot", lot.Code), ("remainingPallets", lot.Pallets), ("newLot", created.Code), ("newPallets", created.Pallets)));
        await db.SaveChangesAsync(ct);
        var empty = new Dictionary<Guid, (Guid, string, bool)>();
        return new SplitLotResponse(lot.ToDto(empty), created.ToDto(empty));
    }

    public async Task<LotDto> SplitLegAsync(Guid legId, SplitLegRequest req, CancellationToken ct)
    {
        var order = await Orders.SingleOrDefaultAsync(o => o.Lots.Any(l => l.Legs.Any(x => x.Id == legId)), ct)
                    ?? throw new NotFoundException("leg", legId);
        if (await db.TripLoads.AnyAsync(l => l.LegId == legId, ct))
            throw new ConflictException("leg_on_trip", "The leg is on a trip; remove it from the trip first.");
        var lot = order.Lots.Single(l => l.Legs.Any(x => x.Id == legId));
        lot.SplitLeg(legId, req.Via.ToLocation());
        db.Publish(new OrderFlowChanged([order.Id], null));
        Log(order.Id, null, "leg_split", MessageDto.P(("via", req.Via.City), ("lot", lot.Code), ("legs", lot.Legs.Count)));
        await db.SaveChangesAsync(ct);
        return lot.ToDto(new Dictionary<Guid, (Guid, string, bool)>());
    }

    /// <summary>
    /// Saga step "transport.cancel" (O13): legs not yet loaded come off their trips (confirmed trips go back to draft; trips left
    /// empty release their reservations); goods already on a vehicle stay on it and are reported as legs in transit.
    /// Runs inside the saga's transaction.
    /// </summary>
    public async Task<CancelOrderStepResponse> CancelAsync(CancelOrderStepRequest req, PlanningService planning, CancellationToken ct)
    {
        var order = await LoadAsync(req.OrderId, ct);
        if (order.Status == OrderStatus.Cancelled)
            throw new ConflictException("order_cancelled", $"Order {order.Number} is already cancelled.").P("order", order.Number);
        if (order.Status == OrderStatus.Completed)
            throw new ConflictException("order_completed", $"Order {order.Number} is completed.").P("order", order.Number);
        var previous = MessageDto.Format(order.Status);
        var loads = await db.TripLoads.Where(l => l.OrderId == order.Id).ToListAsync(ct);
        var changed = new List<string>();
        var released = new List<string>();
        int removed = 0, inTransit = 0;
        foreach (var tripId in loads.Select(l => l.TripId).Distinct())
        {
            await db.LockTripAsync(tripId, ct);
            var trip = await planning.LoadTripAsync(tripId, ct);
            foreach (var load in trip.Loads.Where(l => l.OrderId == order.Id).ToList())
            {
                var leg = order.Legs.Single(g => g.Id == load.LegId);
                if (leg.Status == LegStatus.Delivered) continue;
                if (trip.Stop(load.PickupStopId).WorkDoneAt is not null) { inTransit++; continue; }
                var wasConfirmed = trip.PlanState == TripPlanState.Confirmed;
                trip.RemoveLoad(load.Id);
                leg.Status = LegStatus.Unplanned;
                removed++;
                if (trip.Loads.Count == 0 && wasConfirmed && trip.ExecutionState == TripExecutionState.NotStarted)
                {
                    await modules.SendAsync("fleet/reservations/release", new FleetReleaseRequest(trip.Id), ct);
                    released.Add(trip.Number);
                }
                else if (!changed.Contains(trip.Number)) changed.Add(trip.Number);
            }
        }
        order.Status = OrderStatus.Cancelled;
        order.CancelledAt = clock.UtcNow;
        order.CancellationReason = req.Reason;
        Log(order.Id, null, "order_cancelled", MessageDto.P(("order", order.Number), ("reason", req.Reason), ("removedLegs", removed), ("legsInTransit", inTransit)));
        db.Publish(new OrderCancelled(order.Id, order.Number, req.Reason, order.CancelledAt.Value));
        await db.SaveChangesAsync(ct);
        return new CancelOrderStepResponse(order.Id, order.Number, previous, removed, inTransit, order.Legs.Count(l => l.Status == LegStatus.Delivered),
            changed.Except(released).ToList(), released);
    }

    public async Task<LegDto> UpdateLegAsync(Guid legId, UpdateLegRequest req, CancellationToken ct)
    {
        if (req.DistanceKm is <= 0) throw new ValidationException("invalid_distance", "The distance must be greater than 0 km.");
        var order = await Orders.SingleOrDefaultAsync(o => o.Lots.Any(l => l.Legs.Any(x => x.Id == legId)), ct) ?? throw new NotFoundException("leg", legId);
        var lot = order.Lots.Single(l => l.Legs.Any(x => x.Id == legId));
        lot.Legs.Single(l => l.Id == legId).DistanceKm = req.DistanceKm;
        await db.SaveChangesAsync(ct);
        return lot.ToDto(new Dictionary<Guid, (Guid, string, bool)>()).Legs.Single(l => l.Id == legId);
    }

    public async Task<IReadOnlyList<ActivityDto>> HistoryAsync(Guid orderId, CancellationToken ct)
    {
        if (!await db.Orders.AnyAsync(o => o.Id == orderId, ct)) throw new NotFoundException("order", orderId);
        var tripIds = await db.TripLoads.Where(l => l.OrderId == orderId).Select(l => l.TripId).Distinct().ToListAsync(ct);
        var rows = await db.Activity.AsNoTracking()
            .Where(a => a.OrderId == orderId || (a.OrderId == null && a.TripId != null && tripIds.Contains(a.TripId.Value)))
            .OrderByDescending(a => a.OccurredAt).Take(200).ToListAsync(ct);
        return rows.Select(a => new ActivityDto(a.Id, a.OccurredAt, a.RecordedAt, a.ActorName, a.ActorKind, a.Code,
            JsonSerializer.Deserialize<Dictionary<string, string>>(a.Params) ?? [], a.TripId)).ToList();
    }

    /// <summary>Appends a history entry (code + params; the UI owns the wording).</summary>
    public void Log(Guid? orderId, Guid? tripId, string code, IReadOnlyDictionary<string, string> parameters, string? actor = null,
        string actorKind = "user", DateTimeOffset? occurredAt = null)
    {
        var now = clock.UtcNow;
        db.Activity.Add(new ActivityEntry
        {
            Id = Ids.New(), OrderId = orderId, TripId = tripId, Code = code, Params = JsonSerializer.Serialize(parameters),
            ActorName = actor ?? user.Name, ActorKind = actorKind, OccurredAt = occurredAt ?? now, RecordedAt = now,
        });
    }

    private static void ValidateLot(int? pallets, decimal? mass)
    {
        if (pallets is <= 0) throw new ValidationException("invalid_pallets", "Pallets must be greater than 0 (null = unknown).");
        if (mass is <= 0) throw new ValidationException("invalid_mass", "Mass must be greater than 0 (null = unknown, never zero).");
    }

    private static CargoLot AddLotInternal(Order order, LotInput input)
    {
        ValidateLot(input.Pallets, input.MassKg);
        var lot = new CargoLot
        {
            Id = Ids.New(), OrderId = order.Id, Code = order.NextLotCode(), Description = input.Description,
            Pallets = input.Pallets, MassKg = input.MassKg, Ldm = input.Ldm, Adr = input.Adr,
            GoodsTypeCode = input.GoodsTypeCode, PackagingCode = input.PackagingCode,
        };
        order.Lots.Add(lot);
        return lot;
    }

    private static void SetSalesLines(Order order, IReadOnlyList<SalesLineInput> lines)
    {
        order.SalesLines.Clear();
        var sort = 1;
        foreach (var l in lines)
        {
            var money = l.Amount.ToMoney();
            if (money.Currency != order.Currency)
                throw new ValidationException("currency_mismatch", $"The line is in {money.Currency} but the order is in {order.Currency}.")
                    .P("currency", money.Currency).P("orderCurrency", order.Currency);
            order.SalesLines.Add(new OrderSalesLine
            {
                Id = Ids.New(), OrderId = order.Id, Sort = sort++, Description = l.Description, Quantity = l.Quantity,
                Unit = l.Unit ?? "pcs", Amount = money.Amount, Currency = money.Currency,
            });
        }
    }
}
