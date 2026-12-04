using Tms.Modules.Transport.Core.Domain;
using Tms.Shared.Abstractions.Kernel;

namespace Tms.Modules.Transport.Application;

public sealed record LocationDto(string? Name, string? Address, string City, string Country, string TimeZone)
{
    public static LocationDto? From(Location? l) => l is null ? null : new(l.Name, l.Address, l.City, l.Country, l.TimeZone);
    public Location ToLocation() => Location.Create(Name, Address, City, Country, TimeZone);
}

public sealed record LocationInput(string? Name, string? Address, string City, string? Country, string? TimeZone)
{
    public Location ToLocation() => Location.Create(Name, Address, City, Country, TimeZone);
}

// ---------------- Orders ----------------
public enum TransportMode { Domestic, Export, Import, Transit }
public enum Realization { Own, Subcontracted, Mixed }
public enum InvoicingState { NotReady, AwaitingDocuments, Ready, Invoiced }
public enum PaymentState { NotDue, PartiallyPaid, Paid, Overdue }
public enum ProblemUrgency { Urgent, Today, Watch }
/// <summary>Order-to-cash process state (same values as the saga's OrderToCashState).</summary>
public enum ToCashState { Started, Planned, Delivered, Documented, Invoiced, Paid, Cancelled, CancellationFailed }
public enum OrderDateField { Loading, Unloading, Created }
public sealed record DocumentsProgressDto(int Done, int Total);

/// <summary>
/// Order list row. problem/problemUrgency = the most urgent open work item of the order (same codes as the work overview).
/// distanceKm is null when a leg has no distance; realization is null before any trip carries the order.
/// </summary>
public sealed record OrderListItemDto(Guid Id, string Number, OrderStatus Status, Guid ClientId, string ClientName, string Route,
    int Pallets, decimal? MassKg, string? Team, DateTimeOffset? PickupFrom, DateTimeOffset? DeliveryTo, MoneyDto SalesTotal,
    DateTimeOffset CreatedAt, uint Version,
    Guid? OwnerUserId = null, string? OwnerName = null, ToCashState? ToCashState = null, IReadOnlyList<string>? TripNumbers = null,
    DocumentsProgressDto? Documents = null, MessageDto? Problem = null, ProblemUrgency? ProblemUrgency = null, decimal? DistanceKm = null,
    string? OriginCountry = null, string? DestinationCountry = null, TransportMode? TransportMode = null, Realization? Realization = null,
    InvoicingState? Invoicing = null, PaymentState? Payment = null);

public sealed record ListOrdersQuery(OrderStatus? Status, string? Search, string? Team, Guid? ClientId, Guid? OwnerUserId, ToCashState? ToCashState,
    TransportMode? TransportMode, Realization? Realization, InvoicingState? Invoicing, PaymentState? Payment, OrderDateField? DateField,
    DateOnly? From, DateOnly? To, bool? HasProblem, int? Page, int? PageSize);

public sealed record BulkOwnerRequest(IReadOnlyList<Guid> OrderIds, Guid OwnerUserId);
public sealed record BulkFailureDto(Guid OrderId, string Code, IReadOnlyDictionary<string, string> Params);
public sealed record BulkOwnerResponse(int Updated, IReadOnlyList<BulkFailureDto> Failed);

public sealed record SalesLineDto(Guid Id, string Description, decimal Quantity, string Unit, MoneyDto Amount, bool LockedFromQuote);
public sealed record SalesLineInput(string Description, decimal Quantity, string? Unit, MoneyDto Amount);

public sealed record LegDto(Guid Id, int Seq, LocationDto From, LocationDto To, LegStatus Status, DateTimeOffset? ReadyFrom,
    DateTimeOffset? ReadyTo, DateTimeOffset? DueFrom, DateTimeOffset? DueTo, DateTimeOffset? DeliveredAt,
    Guid? TripId, string? TripNumber, bool IsCurrent, decimal? DistanceKm);

public sealed record LotDto(Guid Id, string Code, string Description, int? Pallets, decimal? MassKg, decimal? Ldm, bool Adr,
    Guid? ParentLotId, int? SplitFromPallets, IReadOnlyList<LegDto> Legs, string? GoodsTypeCode = null, string? PackagingCode = null);

public sealed record QuoteRefDto(Guid Id, string Number, int Version);
public sealed record OrderTripDto(Guid Id, string Number, TripPlanStage Stage, TripExecutionState ExecutionState, CarrierType CarrierType,
    string? ResourceLabel, int PlanVersion);

public sealed record OrderDetailDto(Guid Id, string Number, OrderStatus Status, Guid ClientId, string ClientName, string? ClientReference,
    string? Team, QuoteRefDto? Quote, string Currency, string Route,
    LocationDto? Pickup, DateTimeOffset? PickupFrom, DateTimeOffset? PickupTo,
    LocationDto? Delivery, DateTimeOffset? DeliveryFrom, DateTimeOffset? DeliveryTo,
    string? Notes, IReadOnlyList<SalesLineDto> SalesLines, MoneyDto SalesTotal, IReadOnlyList<LotDto> Lots,
    IReadOnlyList<OrderTripDto> Trips, IReadOnlyList<ReadinessItem> Readiness, string CreatedByName, DateTimeOffset CreatedAt,
    DateTimeOffset? HandedOverAt, DateTimeOffset? DeliveredAt, uint Version);

public sealed record LotInput(string Description, int? Pallets, decimal? MassKg, decimal? Ldm, bool Adr, string? GoodsTypeCode = null, string? PackagingCode = null);

/// <summary>Direct order (no quote). Every field is optional so a blank draft can be created and filled in later.</summary>
public sealed record CreateOrderRequest(Guid? ClientId, string? ClientReference, string? Team, string? Currency,
    IReadOnlyList<SalesLineInput>? SalesLines, IReadOnlyList<LotInput>? Lots,
    LocationInput? Pickup, DateTimeOffset? PickupFrom, DateTimeOffset? PickupTo,
    LocationInput? Delivery, DateTimeOffset? DeliveryFrom, DateTimeOffset? DeliveryTo, string? Notes);

public sealed record UpdateOrderRequest(Guid? ClientId, string? Currency, string? ClientReference, string? Team,
    IReadOnlyList<SalesLineInput>? SalesLines,
    LocationInput? Pickup, DateTimeOffset? PickupFrom, DateTimeOffset? PickupTo,
    LocationInput? Delivery, DateTimeOffset? DeliveryFrom, DateTimeOffset? DeliveryTo, string? Notes, uint Version);

public sealed record UpdateLotRequest(string Description, int? Pallets, decimal? MassKg, decimal? Ldm, bool Adr, string? GoodsTypeCode = null, string? PackagingCode = null);
public sealed record SplitLotRequest(int Pallets, decimal? MassKg);
public sealed record SplitLotResponse(LotDto Original, LotDto Created);
public sealed record SplitLegRequest(LocationInput Via);
public sealed record UpdateLegRequest(decimal? DistanceKm);

/// <summary>History entry: <c>code</c> + <c>params</c> are translated by the UI; actorKind = user | driver | dispatcherManual | system.</summary>
public sealed record ActivityDto(Guid Id, DateTimeOffset OccurredAt, DateTimeOffset RecordedAt, string ActorName, string ActorKind, string Code,
    IReadOnlyDictionary<string, string> Params, Guid? TripId);

// ---------------- Planning ----------------
public sealed record PlanningLegDto(Guid LegId, int LegSeq, int LegsInLot, Guid LotId, string LotCode, Guid OrderId, string OrderNumber,
    string ClientName, LocationDto From, LocationDto To, int? Pallets, decimal? MassKg, decimal? Ldm, bool Adr,
    DateTimeOffset? ReadyFrom, DateTimeOffset? ReadyTo, DateTimeOffset? DueFrom, DateTimeOffset? DueTo,
    int? SplitFromPallets, Guid? DraftTripId, string? DraftTripNumber, IReadOnlyList<string> WarningCodes);

public sealed record TripListItemDto(Guid Id, string Number, DateOnly PlanDate, CarrierType CarrierType, string? VehicleLabel,
    string? TrailerLabel, string? DriverName, string? SubcontractorName, int? CapacityPallets, decimal? CapacityKg,
    TripPlanState PlanState, TripExecutionState ExecutionState, TripPlanStage Stage, int PlanVersion, int? DriverAckVersion,
    bool DriverMustAcknowledge, int StopsCount, string Route, int MaxPallets, DateTimeOffset? PlannedStart,
    DateTimeOffset? PlannedEnd, DateTimeOffset? Eta, IReadOnlyList<string> ConflictCodes, uint Version,
    IReadOnlyList<string>? OrderNumbers = null, MessageDto? Problem = null, ProblemUrgency? ProblemUrgency = null, MessageDto? Now = null,
    MessageDto? Next = null);

public sealed record StopActionDto(Guid LoadId, Guid OrderId, string OrderNumber, string LotCode, string Kind, int? Pallets, decimal? MassKg);

public sealed record TripStopDto(Guid Id, int Seq, string Label, LocationDto Location, DateTimeOffset? PlannedArrival,
    DateTimeOffset? PlannedDeparture, DateTimeOffset? WindowFrom, DateTimeOffset? WindowTo, string? Instructions, string? ContactName,
    string? ContactPhone, DateTimeOffset? ArrivedAt, DateTimeOffset? WorkDoneAt, DateTimeOffset? DepartedAt,
    StopEventType? NextEvent, IReadOnlyList<StopActionDto> Actions);

public sealed record TripLoadDto(Guid Id, Guid LegId, Guid LotId, Guid OrderId, string OrderNumber, string LotCode, int? Pallets,
    decimal? MassKg, Guid PickupStopId, Guid DropStopId, bool IsCurrent);

public sealed record SegmentDto(string Label, Guid FromStopId, Guid ToStopId, int Pallets, decimal MassKg, bool MassUnknown,
    int? CapacityPallets, decimal? CapacityKg, bool OverCapacity);

public sealed record PlanProblemDto(string Code, IReadOnlyDictionary<string, string> Params, Guid? StopId, string? Segment, string? ResourceType, Guid? ResourceId);

public sealed record TripDetailDto(Guid Id, string Number, DateOnly PlanDate, CarrierType CarrierType,
    Guid? VehicleId, string? VehicleLabel, Guid? TrailerId, string? TrailerLabel, Guid? DriverId, string? DriverName,
    Guid? SubcontractorId, string? SubcontractorName, bool SubcontractorConfirmed, int? CapacityPallets, decimal? CapacityKg,
    TripPlanState PlanState, TripExecutionState ExecutionState, TripPlanStage Stage, int PlanVersion, int? DriverAckVersion,
    bool DriverMustAcknowledge, IReadOnlyList<string> ConflictCodes, string? LastChangeReason, DateTimeOffset? ConfirmedAt, DateTimeOffset? CompletedAt,
    DateTimeOffset? PlannedStart, DateTimeOffset? PlannedEnd, DateTimeOffset? Eta,
    IReadOnlyList<TripStopDto> Stops, IReadOnlyList<TripLoadDto> Loads, IReadOnlyList<SegmentDto> Segments,
    IReadOnlyList<PlanProblemDto> Problems, uint Version);

public sealed record CreateTripRequest(DateOnly PlanDate, CarrierType CarrierType, Guid? VehicleId, Guid? TrailerId, Guid? DriverId,
    Guid? SubcontractorId, int? CapacityPallets, decimal? CapacityKg);

public sealed record UpdateTripRequest(CarrierType CarrierType, Guid? VehicleId, Guid? TrailerId, Guid? DriverId,
    Guid? SubcontractorId, int? CapacityPallets, decimal? CapacityKg, bool? SubcontractorConfirmed, string? Reason, uint Version);

public sealed record AssignLegRequest(Guid LegId, Guid? PickupStopId, Guid? DropStopId);
public sealed record ReorderStopsRequest(IReadOnlyList<Guid> StopIds, string? Reason);
public sealed record UpdateStopRequest(DateTimeOffset? PlannedArrival, DateTimeOffset? PlannedDeparture, DateTimeOffset? WindowFrom,
    DateTimeOffset? WindowTo, string? Instructions, string? ContactName, string? ContactPhone);

public sealed record ValidatePlanResponse(TripPlanStage Stage, IReadOnlyList<PlanProblemDto> Problems, TripDetailDto Trip);
public sealed record ConfirmPlanRequest(uint Version, string? Reason);
public sealed record ConfirmPlanResponse(TripPlanStage Stage, int PlanVersion, TripDetailDto Trip);
public sealed record PlanVersionDto(int VersionNo, DateTimeOffset ConfirmedAt, string ConfirmedBy, string? Reason);

/// <summary><c>delayReasonCode</c>: optional code from the delayReasons list when the stop was late.</summary>
public sealed record StopEventRequest(StopEventType Type, DateTimeOffset? OccurredAt, string? Note, string? DelayReasonCode = null);
public sealed record StopEventResponse(Guid TripId, Guid StopId, StopEventType Type, bool AlreadyRecorded, DateTimeOffset RecordedAt,
    StopEventType? NextEvent, TripExecutionState ExecutionState);

// ---------------- Driver ----------------
public sealed record DriverNextStopDto(Guid StopId, int Seq, string Kind, string City, string? Name, DateTimeOffset? WindowFrom, DateTimeOffset? WindowTo);
public sealed record DriverTripCardDto(Guid TripId, string Number, DateOnly PlanDate, string? VehicleLabel, TripPlanStage Stage,
    DriverNextStopDto? NextStop, int StopIndex, int StopsCount, int PalletsOnBoard, bool PlanChanged, int PlanVersion,
    int? AcknowledgedVersion, string? ChangeReason, string Route, DateTimeOffset? CompletedAt);
public sealed record DriverTripsResponse(DriverTripCardDto? Current, IReadOnlyList<DriverTripCardDto> Upcoming, IReadOnlyList<DriverTripCardDto> Recent);

/// <summary>action = load | unload; handOverToTrip = the trip that takes the goods over at a transshipment stop.</summary>
public sealed record DriverGoodsDto(string OrderNumber, string LotCode, int? Pallets, decimal? MassKg, string Action, string? HandOverToTrip);
public sealed record DriverStopDto(Guid StopId, int Seq, string Kind, LocationDto Location, DateTimeOffset? WindowFrom,
    DateTimeOffset? WindowTo, DateTimeOffset? PlannedArrival, string? ContactName, string? ContactPhone, string? Instructions,
    IReadOnlyList<DriverGoodsDto> Goods, DateTimeOffset? ArrivedAt, DateTimeOffset? WorkDoneAt, DateTimeOffset? DepartedAt,
    StopEventType? NextEvent, bool IsCurrent);
public sealed record DriverTripDetailDto(Guid TripId, string Number, DateOnly PlanDate, string? VehicleLabel, string? TrailerLabel,
    TripPlanStage Stage, int PlanVersion, int? AcknowledgedVersion, bool PlanChanged, string? ChangeReason,
    IReadOnlyList<DriverStopDto> Stops);
public sealed record AcknowledgePlanRequest(int PlanVersion);
