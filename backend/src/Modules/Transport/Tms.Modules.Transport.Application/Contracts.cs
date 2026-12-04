using Tms.Modules.Transport.Core.Domain;
using Tms.Shared.Abstractions.Kernel;

namespace Tms.Modules.Transport.Application;

// ---- Events published by Transport (subscribers keep copies with the same name) ----
public sealed record OrderHandedOver(Guid OrderId, string Number, Guid ClientId) : Tms.Shared.Abstractions.Messaging.IEvent;
public sealed record TripPlanConfirmed(Guid TripId, string Number, int PlanVersion, IReadOnlyList<Guid> OrderIds) : Tms.Shared.Abstractions.Messaging.IEvent;
public sealed record TripCompleted(Guid TripId, string Number, IReadOnlyList<Guid> OrderIds, DateTimeOffset CompletedAt,
    string CarrierType, Guid? SubcontractorId, string? SubcontractorName) : Tms.Shared.Abstractions.Messaging.IEvent;
public sealed record OrderDelivered(Guid OrderId, string Number, DateTimeOffset DeliveredAt) : Tms.Shared.Abstractions.Messaging.IEvent;
public sealed record OrderCancelled(Guid OrderId, string Number, string? Reason, DateTimeOffset CancelledAt) : Tms.Shared.Abstractions.Messaging.IEvent;
/// <summary>Plan or cargo of these orders changed (read models refresh).</summary>
public sealed record OrderFlowChanged(IReadOnlyList<Guid> OrderIds, Guid? TripId) : Tms.Shared.Abstractions.Messaging.IEvent;

// ---- Served to the OrderToCash saga: cancellation step (O13) ----
public sealed record CancelOrderStepRequest(Guid OrderId, string? Reason);
/// <summary>removedLegs: taken off trips not yet loaded; legsInTransit: goods already loaded (return handled operationally); releasedTrips: trips left empty.</summary>
public sealed record CancelOrderStepResponse(Guid OrderId, string Number, string PreviousStatus, int RemovedLegs, int LegsInTransit, int DeliveredLegs,
    IReadOnlyList<string> ChangedTrips, IReadOnlyList<string> ReleasedTrips);

// ---- Events consumed (local copies) ----
public sealed record DocumentReviewed(Guid DocumentId, Guid? OrderId, Guid? TripId, string Kind, bool Accepted, string ReviewedBy,
    DateTimeOffset ReviewedAt, string? Reason) : Tms.Shared.Abstractions.Messaging.IEvent;
public sealed record DocumentUploaded(Guid DocumentId, Guid? OrderId, Guid? TripId, string Kind, string UploadedBy, string UploadedVia,
    DateTimeOffset UploadedAt) : Tms.Shared.Abstractions.Messaging.IEvent;
public sealed record InvoiceIssued(Guid InvoiceId, string Number, string Kind, IReadOnlyList<Guid> OrderIds, string IssuedBy,
    DateTimeOffset IssuedAt, string Total, string Currency) : Tms.Shared.Abstractions.Messaging.IEvent;

// ---- Calls into Parties (local copy of parties/get) ----
public sealed record PartyLookupRequest(Guid Id);
public sealed record PartyLookupResponse(Guid Id, string Name, bool IsBlocked, IReadOnlyList<string> Kinds, string? CarrierStatus = null);

// ---- Calls into Fleet (local copies) ----
public sealed record FleetResourcesRequest(Guid? VehicleId, Guid? TrailerId, Guid? DriverId);
public sealed record FleetResourcesResponse(string? VehicleLabel, int? VehicleCapacityPallets, decimal? VehicleCapacityKg,
    string? TrailerLabel, int? TrailerCapacityPallets, decimal? TrailerCapacityKg, string? DriverName, bool VehicleFound, bool TrailerFound, bool DriverFound);
public sealed record FleetResourceRef(string ResourceType, Guid ResourceId, string Label);
public sealed record FleetAvailabilityRequest(Guid TripId, IReadOnlyList<FleetResourceRef> Resources, DateTimeOffset From, DateTimeOffset To);
public sealed record FleetConflictDto(string ResourceType, Guid ResourceId, string Label, string Kind, string? ConflictLabel, DateTimeOffset From, DateTimeOffset To);
public sealed record FleetAvailabilityResponse(IReadOnlyList<FleetConflictDto> Conflicts);
public sealed record FleetReserveRequest(Guid TripId, string TripNumber, IReadOnlyList<FleetResourceRef> Resources, DateTimeOffset From, DateTimeOffset To);
public sealed record FleetReleaseRequest(Guid TripId);
public sealed record FleetDriverByUserRequest(Guid UserId);
public sealed record FleetDriverByUserResponse(Guid? DriverId);

// ---- Served to Sales: transport/orders/create-from-quote ----
public sealed record CreateOrderFromQuoteRequest(Guid QuoteId, string QuoteNumber, int QuoteVersion, Guid ClientId, string Currency,
    IReadOnlyList<QuoteLineContract> Lines, string? CargoDescription, int? Pallets, decimal? MassKg,
    LocationContract? Pickup, DateTimeOffset? PickupFrom, DateTimeOffset? PickupTo,
    LocationContract? Delivery, DateTimeOffset? DeliveryTo, string? Notes, Guid CreatedById, string CreatedByName, string? Team);
public sealed record QuoteLineContract(string Description, decimal Quantity, string Unit, decimal Amount);
public sealed record LocationContract(string? Name, string? Address, string City, string Country);
public sealed record CreateOrderFromQuoteResponse(Guid OrderId, string Number);

// ---- Served to Finance / Documents / Reporting ----
public sealed record OrderBillingInfoRequest(Guid OrderId);
public sealed record OrderBillingInfoResponse(Guid OrderId, string Number, string Status, Guid ClientId, string ClientName, string Currency,
    IReadOnlyList<SalesLineContract> SalesLines, bool Delivered, DateTimeOffset? DeliveredAt, string Route,
    IReadOnlyList<TripRefContract> Trips, string? ClientReference, bool International);
public sealed record SalesLineContract(string Description, decimal Quantity, string Unit, decimal Amount, string Currency);
/// <summary>PalletKm = Σ pallets × leg distance of this order's goods on the trip (null when a distance or pallet count is unknown).</summary>
public sealed record TripRefContract(Guid TripId, string Number, string CarrierType, Guid? SubcontractorId, string? SubcontractorName, bool Completed,
    decimal? PalletKm = null);

public sealed record TripInfoRequest(Guid TripId);
public sealed record TripInfoResponse(Guid TripId, string Number, string CarrierType, Guid? SubcontractorId, string? SubcontractorName,
    Guid? DriverId, string? VehicleLabel, IReadOnlyList<Guid> OrderIds, IReadOnlyList<string> OrderNumbers, string Route,
    bool Completed, DateTimeOffset? CompletedAt);

public sealed record DriverTripContextRequest(Guid TripId, Guid? StopId, Guid DriverId);
public sealed record DriverTripContextResponse(Guid TripId, string TripNumber, Guid? OrderId, IReadOnlyList<Guid> OrderIds,
    IReadOnlyList<Guid> PickupLegIds, IReadOnlyList<Guid> DropLegIds, IReadOnlyList<Guid> AllLegIds);

/// <summary>Served to Documents: the legs of orders (documents are required per leg).</summary>
public sealed record OrderLegsRequest(IReadOnlyList<Guid> OrderIds);
public sealed record OrderLegContract(Guid OrderId, string OrderNumber, Guid LegId, string LotCode, int Seq, bool Delivered, DateTimeOffset? DeliveredAt,
    IReadOnlyList<Guid> TripIds);
public sealed record OrderLegsResponse(IReadOnlyList<OrderLegContract> Legs);

public sealed record OrderLookupRequest(IReadOnlyList<Guid> OrderIds);
public sealed record OrderLookupItem(Guid OrderId, string Number, string Route, Guid ClientId, string ClientName, string Status, Guid? OwnerUserId = null);

public sealed record WorkItemsRequest(DateOnly Today);
public sealed record WorkItemContract(string Id, string Category, string Urgency, MessageDto Message, MessageDto? Due,
    DateTimeOffset? DueAt, string ActionKind, string TargetType, Guid TargetId, string? TargetNumber, IReadOnlyList<Guid>? OrderIds = null);
public sealed record TransportCounters(int UnplannedLots, int UnplannedLoadingTomorrow, int PlanConflicts, int DriverAckMissing);
public sealed record WorkItemsResponse(IReadOnlyList<WorkItemContract> Items, TransportCounters Counters);

public sealed record ActiveOrdersRequest(string? Team, IReadOnlyList<Guid>? OrderIds, bool IncludeCompleted);
public sealed record OrderFlowContract(Guid OrderId, string Number, string Route, string ClientName, string Status,
    string PlanState, MessageDto Plan, string ExecutionState, MessageDto Execution, int LegsTotal, int LegsDelivered,
    int LegsPlanned, DateTimeOffset? DeliveredAt, int TripsCount, int? PlanVersion, int PalletsTotal, decimal? MassTotalKg, string? Team = null);
public sealed record ActiveOrdersResponse(IReadOnlyList<OrderFlowContract> Orders);

public sealed record DeliveredOrdersRequest(DateTimeOffset Since);
public sealed record DeliveredOrderContract(Guid OrderId, string Number, DateTimeOffset DeliveredAt, IReadOnlyList<int> LegSeqs);
public sealed record DeliveredOrdersResponse(IReadOnlyList<DeliveredOrderContract> Orders);

public sealed record SearchRequest(string Query, int Limit);
public sealed record SearchHit(string Type, Guid Id, string Title, string Subtitle);
public sealed record SearchResponse(IReadOnlyList<SearchHit> Hits);

// ---- Calls into Access ----
public sealed record UserLookupRequest(IReadOnlyList<Guid> UserIds);
public sealed record UserLookupItem(Guid Id, string DisplayName, bool IsActive, IReadOnlyList<string> Roles, string? Team);

// ---- Annotations for the order/trip lists (Documents, Finance, Saga, Reporting) ----
public sealed record DocumentsOrderStatusRequest(IReadOnlyList<Guid> OrderIds);
public sealed record DocumentsOrderStatusItem(Guid OrderId, int RequiredCount, int AcceptedCount, bool Complete);
public sealed record DocumentsOrderStatusResponse(IReadOnlyList<DocumentsOrderStatusItem> Items);
public sealed record OrderBillingStatesRequest(IReadOnlyList<Guid> OrderIds, DateOnly Today);
public sealed record OrderBillingStateItem(Guid OrderId, string State, bool FinalIssued, bool Closed, string? Payment);
public sealed record OrderBillingStatesResponse(IReadOnlyList<OrderBillingStateItem> Items);
public sealed record OrderProcessStatesRequest(IReadOnlyList<Guid> OrderIds);
public sealed record OrderProcessStateItem(Guid OrderId, string State);
public sealed record ProblemsRequest(IReadOnlyList<Guid> Ids);
public sealed record ProblemItem(Guid Id, MessageDto Message, string Urgency);

// ---- Served to Reporting: trips of a period (weekly results) ----
public sealed record TripsInRangeRequest(DateOnly From, DateOnly To);
public sealed record TripInRangeItem(Guid TripId, string Number, DateOnly PlanDate, bool Completed);

// ---- Notifications ----
public sealed record TripPlanRejected(Guid TripId, string Number, IReadOnlyList<string> Problems, IReadOnlyList<Guid> OrderIds) : Tms.Shared.Abstractions.Messaging.IEvent;
public sealed record TripPlanAcknowledged(Guid TripId, string Number, int PlanVersion, string? DriverName, IReadOnlyList<Guid> OrderIds) : Tms.Shared.Abstractions.Messaging.IEvent;

public static class ContractMapping
{
    public static Location ToLocation(this LocationContract c) => Location.Create(c.Name, c.Address, c.City, c.Country, null);
}

// ---- Served to Parties (partner network) and Finance (payroll) ----
public sealed record CarrierStatsRequest(IReadOnlyList<Guid> CarrierIds, DateTimeOffset Since);
public sealed record CarrierTripStat(Guid CarrierId, Guid TripId, string Number, string FromCountry, string ToCountry, DateTimeOffset CompletedAt, bool OnTime);
public sealed record AssignCarrierRequest(Guid TripId, Guid CarrierId);
public sealed record AssignCarrierResponse(Guid TripId, string Number);
public sealed record DriverDaysAbroadRequest(DateOnly From, DateOnly To);
/// <summary>Per driver: distinct calendar days abroad (from completed own trips), open trips in the period and the vehicle used most.</summary>
public sealed record DriverDaysAbroadItem(Guid DriverId, int DaysAbroad, IReadOnlyList<string> OpenTrips, string? VehicleLabel, int CompletedTrips);
