using Tms.Shared.Abstractions.Exceptions;
using Tms.Shared.Abstractions.Kernel;

namespace Tms.Modules.Transport.Core.Domain;

public enum OrderStatus { Draft, Active, Completed, Cancelled }
public enum LegStatus { Unplanned, Planned, InTransit, Delivered }

public sealed record ReadinessItem(string Code, bool Ok, IReadOnlyDictionary<string, string> Params);

public sealed class Order
{
    public Guid Id { get; set; }
    public string Number { get; set; } = "";
    public OrderStatus Status { get; set; }
    public Guid ClientId { get; set; }
    public string ClientName { get; set; } = "";
    public string? ClientReference { get; set; }
    public string? Team { get; set; }
    public Guid? QuoteId { get; set; }
    public string? QuoteNumber { get; set; }
    public int? QuoteVersion { get; set; }
    public string Currency { get; set; } = "EUR";
    public Location? Pickup { get; set; }
    public DateTimeOffset? PickupFrom { get; set; }
    public DateTimeOffset? PickupTo { get; set; }
    public Location? Delivery { get; set; }
    public DateTimeOffset? DeliveryFrom { get; set; }
    public DateTimeOffset? DeliveryTo { get; set; }
    public string? Notes { get; set; }
    /// <summary>Person responsible for the order (office user); null = nobody assigned.</summary>
    public Guid? OwnerUserId { get; set; }
    public string? OwnerName { get; set; }
    public Guid CreatedById { get; set; }
    public string CreatedByName { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? HandedOverAt { get; set; }
    public DateTimeOffset? DeliveredAt { get; set; }
    public DateTimeOffset? CancelledAt { get; set; }
    public string? CancellationReason { get; set; }
    public uint Version { get; set; }

    public List<OrderSalesLine> SalesLines { get; set; } = [];
    public List<CargoLot> Lots { get; set; } = [];

    public decimal SalesTotal => SalesLines.Sum(l => l.Amount);
    public IEnumerable<Leg> Legs => Lots.SelectMany(l => l.Legs);

    public void EnsureDraft()
    {
        if (Status != OrderStatus.Draft)
            throw new ConflictException("order_not_draft", $"Order {Number} has been handed over to operations; commercial data can no longer be changed here.")
                .P("order", Number);
    }

    public IReadOnlyList<ReadinessItem> Readiness()
    {
        var pallets = Lots.Sum(l => l.Pallets ?? 0);
        var mass = Lots.All(l => l.MassKg is not null) ? Lots.Sum(l => l.MassKg ?? 0) : (decimal?)null;
        return
        [
            new("client_and_sales", ClientId != Guid.Empty && SalesLines.Count > 0, MessageDto.P(("salesLines", SalesLines.Count))),
            new("cargo", Lots.Count > 0 && Lots.All(l => l.Pallets is > 0),
                MessageDto.P(("lots", Lots.Count), ("pallets", pallets), ("massKg", mass), ("massUnknown", Lots.Count > 0 && mass is null))),
            new("stops", Pickup is not null && Delivery is not null, MessageDto.P(("pickup", Pickup?.City), ("delivery", Delivery?.City))),
            new("team", !string.IsNullOrWhiteSpace(Team), MessageDto.P(("team", Team))),
            new("pickup_window", PickupFrom is not null && PickupTo is not null, MessageDto.P(("from", PickupFrom), ("to", PickupTo))),
            new("delivery_window", DeliveryFrom is not null && DeliveryTo is not null, MessageDto.P(("from", DeliveryFrom), ("to", DeliveryTo))),
        ];
    }

    /// <summary>Hand over to operations: every lot gets one leg pickup → delivery and appears in the planner.</summary>
    public void HandOver(DateTimeOffset now)
    {
        EnsureDraft();
        var missing = Readiness().Where(r => !r.Ok).ToList();
        if (missing.Count > 0)
            throw new ValidationException("order_not_ready", "The order is not ready for handover: " + string.Join(", ", missing.Select(m => m.Code)) + ".")
                .P("missing", missing.Select(m => m.Code))
                .With("readiness", Readiness());
        foreach (var lot in Lots.Where(l => l.Legs.Count == 0))
            lot.Legs.Add(new Leg
            {
                Id = Guid.CreateVersion7(), LotId = lot.Id, Seq = 1, From = Pickup! with { }, To = Delivery! with { },
                ReadyFrom = PickupFrom, ReadyTo = PickupTo, DueFrom = DeliveryFrom, DueTo = DeliveryTo,
            });
        Status = OrderStatus.Active;
        HandedOverAt = now;
    }

    public CargoLot Lot(Guid lotId) => Lots.SingleOrDefault(l => l.Id == lotId) ?? throw new NotFoundException("lot", lotId);

    public string NextLotCode() => $"L-{Lots.Count + 1}";

    /// <summary>Marks legs delivered/in transit after a stop event; returns true when the whole order is delivered.</summary>
    public bool ApplyLegProgress(Guid legId, LegStatus status, DateTimeOffset at)
    {
        var leg = Legs.Single(l => l.Id == legId);
        if (leg.Status < status) leg.Status = status;
        if (status == LegStatus.Delivered) leg.DeliveredAt ??= at;
        // Lots are delivered when their last leg is delivered.
        if (Status == OrderStatus.Active && DeliveredAt is null && Lots.Count > 0 &&
            Lots.All(l => l.Legs.Count > 0 && l.Legs.OrderBy(x => x.Seq).Last().Status == LegStatus.Delivered))
        {
            DeliveredAt = at;
            return true;
        }
        return false;
    }

    public string Route()
    {
        var lot = Lots.OrderBy(l => l.Code).FirstOrDefault(l => l.Legs.Count > 0);
        if (lot is not null)
        {
            var legs = lot.Legs.OrderBy(l => l.Seq).ToList();
            return string.Join(" → ", legs.Select(l => l.From.City).Append(legs[^1].To.City));
        }
        return $"{Pickup?.City ?? "?"} → {Delivery?.City ?? "?"}";
    }
}

public sealed class OrderSalesLine
{
    public Guid Id { get; set; }
    public Guid OrderId { get; set; }
    public int Sort { get; set; }
    public string Description { get; set; } = "";
    public decimal Quantity { get; set; } = 1;
    public string Unit { get; set; } = "pcs";
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "EUR";
    public bool LockedFromQuote { get; set; }
}

public sealed class CargoLot
{
    public Guid Id { get; set; }
    public Guid OrderId { get; set; }
    public string Code { get; set; } = "";
    public string Description { get; set; } = "";
    /// <summary>Null = unknown (not zero).</summary>
    public int? Pallets { get; set; }
    /// <summary>Null = unknown (not zero).</summary>
    public decimal? MassKg { get; set; }
    public decimal? Ldm { get; set; }
    public bool Adr { get; set; }
    /// <summary>Code list goodsTypes (optional).</summary>
    public string? GoodsTypeCode { get; set; }
    /// <summary>Code list packaging (optional).</summary>
    public string? PackagingCode { get; set; }
    public Guid? ParentLotId { get; set; }
    public int? SplitFromPallets { get; set; }
    public List<Leg> Legs { get; set; } = [];

    /// <summary>
    /// Splits <paramref name="pallets"/> off this lot into a new lot with the same route.
    /// Allowed only while no leg is planned. Quantity and known mass are preserved in total.
    /// </summary>
    public CargoLot Split(int pallets, decimal? massKg, string newCode)
    {
        if (Legs.Any(l => l.Status != LegStatus.Unplanned))
            throw new ConflictException("lot_planned", $"Lot {Code} is already planned; remove it from the trip first.").P("lot", Code);
        if (Pallets is null)
            throw new ValidationException("pallets_unknown", "A lot with an unknown number of pallets cannot be split.").P("lot", Code);
        if (pallets <= 0 || pallets >= Pallets)
            throw new ValidationException("invalid_split", $"A split must leave goods in both lots (1–{Pallets - 1} pallets).").P("min", 1).P("max", Pallets - 1);

        decimal? newMass = null;
        if (MassKg is { } total)
        {
            newMass = massKg ?? decimal.Round(total * pallets / Pallets.Value, 3);
            if (newMass <= 0 || newMass >= total)
                throw new ValidationException("invalid_split_mass", $"The mass of the new lot must be between 0 and {total:0.###} kg.").P("maxKg", total);
            MassKg = total - newMass;
        }
        else if (massKg is not null)
            throw new ValidationException("mass_unknown", "The lot mass is unknown; fill it in before splitting by mass.").P("lot", Code);

        var original = Pallets.Value;
        var newLdm = Ldm is { } ldm ? decimal.Round(ldm * pallets / original, 3) : (decimal?)null;
        if (newLdm is not null) Ldm -= newLdm;
        Pallets = original - pallets;

        var lot = new CargoLot
        {
            Id = Guid.CreateVersion7(), OrderId = OrderId, Code = newCode, Description = Description,
            Pallets = pallets, MassKg = newMass, Ldm = newLdm, Adr = Adr, ParentLotId = Id, SplitFromPallets = original,
        };
        lot.Legs = Legs.OrderBy(l => l.Seq).Select(l => new Leg
        {
            Id = Guid.CreateVersion7(), LotId = lot.Id, Seq = l.Seq, From = l.From with { }, To = l.To with { },
            ReadyFrom = l.ReadyFrom, ReadyTo = l.ReadyTo, DueFrom = l.DueFrom, DueTo = l.DueTo,
        }).ToList();
        return lot;
    }

    /// <summary>Transshipment: splits an unplanned leg A→B into A→via and via→B.</summary>
    public Leg SplitLeg(Guid legId, Location via)
    {
        var leg = Legs.SingleOrDefault(l => l.Id == legId) ?? throw new NotFoundException("leg", legId);
        if (leg.Status != LegStatus.Unplanned)
            throw new ConflictException("leg_planned", "The leg is already planned; remove it from the trip first.");
        foreach (var later in Legs.Where(l => l.Seq > leg.Seq)) later.Seq++;
        var second = new Leg
        {
            Id = Guid.CreateVersion7(), LotId = Id, Seq = leg.Seq + 1, From = via with { }, To = leg.To with { },
            DueFrom = leg.DueFrom, DueTo = leg.DueTo,
        };
        leg.To = via;
        leg.DueFrom = null;
        leg.DueTo = null;
        Legs.Add(second);
        return second;
    }
}

/// <summary>Leg: one part of a lot's journey, carried by at most one current trip load.</summary>
public sealed class Leg
{
    public Guid Id { get; set; }
    public Guid LotId { get; set; }
    public int Seq { get; set; }
    public Location From { get; set; } = null!;
    public Location To { get; set; } = null!;
    public LegStatus Status { get; set; }
    public DateTimeOffset? ReadyFrom { get; set; }
    public DateTimeOffset? ReadyTo { get; set; }
    public DateTimeOffset? DueFrom { get; set; }
    public DateTimeOffset? DueTo { get; set; }
    public DateTimeOffset? DeliveredAt { get; set; }
    /// <summary>Road distance of the leg (entered by dispatch); used for pallet-km revenue allocation.</summary>
    public decimal? DistanceKm { get; set; }
}
