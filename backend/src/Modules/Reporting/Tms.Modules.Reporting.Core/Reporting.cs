using System.Globalization;
using Tms.Shared.Abstractions.Auth;
using Tms.Shared.Abstractions.Exceptions;
using Tms.Shared.Abstractions.Kernel;
using Tms.Shared.Abstractions.Modules;

namespace Tms.Modules.Reporting.Core;

// ---------- API DTOs ----------
public enum WorkCategory { Plan, Documents, Money, Fleet }
public enum WorkUrgency { Urgent, Today, Watch }
public enum FlowState { Done, InProgress, Problem, NotStarted }

/// <summary>kind: open_plan | replace_vehicle | replace_driver | plan | call_driver | request_document | review_document | record_payment | schedule_service | open_driver.</summary>
public sealed record WorkActionDto(string Kind, string TargetType, Guid TargetId, string? TargetNumber);
/// <summary>One "needs action" item: <c>message</c> and <c>due</c> are code + params, translated by the UI.</summary>
public sealed record WorkItemDto(string Id, WorkCategory Category, WorkUrgency Urgency, MessageDto Message, MessageDto? Due,
    DateTimeOffset? DueAt, WorkActionDto Action);
public sealed record WorkCountersDto(int UnplannedLots, int UnplannedLoadingTomorrow, int PlanConflicts, int DriverAckMissing,
    int OrdersMissingDocuments, int OverdueInvoices, MoneyDto OverdueAmount);
public sealed record WorkTotalsDto(int All, int Plan, int Documents, int Money, int Fleet);
public sealed record WorkOverviewDto(DateTimeOffset GeneratedAt, DateOnly Today, WorkCountersDto Counters, WorkTotalsDto Totals, IReadOnlyList<WorkItemDto> Items);

public sealed record FlowSegmentDto(FlowState State, MessageDto Message);
public sealed record OrderFlowDto(Guid OrderId, string Number, string Route, string ClientName, MessageDto Summary, FlowSegmentDto Plan,
    FlowSegmentDto Execution, FlowSegmentDto Documents, FlowSegmentDto Billing, bool Closed, int? PlanVersion);

public enum SearchResultType { Order, Trip, Vehicle, Driver, Party, Invoice }
public sealed record SearchItemDto(Guid Id, string Title, string Subtitle);
public sealed record SearchGroupDto(SearchResultType Type, IReadOnlyList<SearchItemDto> Items);
public sealed record SearchResultDto(string Query, IReadOnlyList<SearchGroupDto> Groups);

// ---------- local copies of other modules' contracts ----------
internal sealed record SearchRequest(string Query, int Limit);
internal sealed record SearchHit(string Type, Guid Id, string Title, string Subtitle);
internal sealed record SearchResponse(IReadOnlyList<SearchHit> Hits);
internal sealed record WorkItemContract(string Id, string Category, string Urgency, MessageDto Message, MessageDto? Due,
    DateTimeOffset? DueAt, string ActionKind, string TargetType, Guid TargetId, string? TargetNumber, IReadOnlyList<Guid>? OrderIds = null);
internal sealed record TransportCounters(int UnplannedLots, int UnplannedLoadingTomorrow, int PlanConflicts, int DriverAckMissing);
internal sealed record TransportWorkItemsRequest(DateOnly Today);
internal sealed record TransportWorkItemsResponse(IReadOnlyList<WorkItemContract> Items, TransportCounters Counters);
internal sealed record FleetWorkItemsRequest(DateOnly Today, int Days);
internal sealed record FleetWorkItemsResponse(IReadOnlyList<WorkItemContract> Items);
internal sealed record FinanceWorkItemsRequest(DateOnly Today);
internal sealed record FinanceCounters(int OverdueInvoices, string OverdueAmount, string Currency);
internal sealed record FinanceWorkItemsResponse(IReadOnlyList<WorkItemContract> Items, FinanceCounters Counters);
internal sealed record DocumentsWorkItemsRequest(DateOnly Today);
internal sealed record DocumentsWorkItemsResponse(IReadOnlyList<WorkItemContract> Items, int OrdersMissingDocuments);

internal sealed record ActiveOrdersRequest(string? Team, IReadOnlyList<Guid>? OrderIds, bool IncludeCompleted);
internal sealed record OrderFlowContract(Guid OrderId, string Number, string Route, string ClientName, string Status,
    string PlanState, MessageDto Plan, string ExecutionState, MessageDto Execution, int LegsTotal, int LegsDelivered,
    int LegsPlanned, DateTimeOffset? DeliveredAt, int TripsCount, int? PlanVersion, int PalletsTotal, decimal? MassTotalKg, string? Team = null);
internal sealed record ActiveOrdersResponse(IReadOnlyList<OrderFlowContract> Orders);
internal sealed record DocumentsOrderStatusRequest(IReadOnlyList<Guid> OrderIds);
internal sealed record LegDocumentsStatus(Guid LegId, int Seq, string LotCode, bool Delivered, IReadOnlyList<string> Accepted, IReadOnlyList<string> Pending,
    IReadOnlyList<string> Rejected, IReadOnlyList<string> Missing);
internal sealed record DocumentsOrderStatus(Guid OrderId, int RequiredCount, int AcceptedCount, IReadOnlyList<string> Pending,
    IReadOnlyList<string> Rejected, IReadOnlyList<string> Missing, IReadOnlyList<int> MissingLegs, bool Complete, IReadOnlyList<LegDocumentsStatus> Legs);
internal sealed record DocumentsOrderStatusResponse(IReadOnlyList<DocumentsOrderStatus> Items);
internal sealed record OrderBillingStatesRequest(IReadOnlyList<Guid> OrderIds, DateOnly Today);
internal sealed record OrderBillingState(Guid OrderId, string State, MessageDto Message, string Received, string SalesTotal, string Currency, bool FinalIssued, bool Closed);
internal sealed record OrderBillingStatesResponse(IReadOnlyList<OrderBillingState> Items);
internal sealed record UserTeamRequest(Guid UserId);
internal sealed record UserTeamResponse(string? Team);

/// <summary>Computes read-model content from the other modules' read contracts (used only by the projector).</summary>
public sealed class ReportingComposer(IModuleClient modules, IClock clock)
{
    private static readonly TimeZoneInfo Belgrade = TimeZoneInfo.FindSystemTimeZoneById("Europe/Belgrade");
    private DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.UtcNow, Belgrade).DateTime);

    private static WorkCategory Cat(string c) => c switch
    {
        "documents" => WorkCategory.Documents,
        "money" => WorkCategory.Money,
        "fleet" => WorkCategory.Fleet,
        _ => WorkCategory.Plan,
    };

    private static WorkUrgency Urg(string u) => u switch { "urgent" => WorkUrgency.Urgent, "today" => WorkUrgency.Today, _ => WorkUrgency.Watch };

    private static (WorkItemDto Item, IReadOnlyList<Guid> OrderIds) Map(WorkItemContract i) => (new(i.Id, Cat(i.Category), Urg(i.Urgency), i.Message, i.Due, i.DueAt,
        new WorkActionDto(i.ActionKind, i.TargetType, i.TargetId, i.TargetNumber)), i.OrderIds ?? []);

    /// <summary>Work items and counters of one source module: transport | documents | fleet | finance.</summary>
    public async Task<(List<(WorkItemDto Item, IReadOnlyList<Guid> OrderIds)> Items, Dictionary<string, string> Counters)> ComputeSourceAsync(string source, CancellationToken ct)
    {
        var today = Today;
        switch (source)
        {
            case "transport":
            {
                var r = await modules.SendAsync<TransportWorkItemsResponse>("transport/reporting/work-items", new TransportWorkItemsRequest(today), ct);
                return (r.Items.Select(Map).ToList(), new()
                {
                    ["unplannedLots"] = r.Counters.UnplannedLots.ToString(), ["unplannedLoadingTomorrow"] = r.Counters.UnplannedLoadingTomorrow.ToString(),
                    ["planConflicts"] = r.Counters.PlanConflicts.ToString(), ["driverAckMissing"] = r.Counters.DriverAckMissing.ToString(),
                });
            }
            case "documents":
            {
                var r = await modules.SendAsync<DocumentsWorkItemsResponse>("documents/reporting/work-items", new DocumentsWorkItemsRequest(today), ct);
                return (r.Items.Select(Map).ToList(), new() { ["ordersMissingDocuments"] = r.OrdersMissingDocuments.ToString() });
            }
            case "fleet":
            {
                var r = await modules.SendAsync<FleetWorkItemsResponse>("fleet/reporting/work-items", new FleetWorkItemsRequest(today, 30), ct);
                return (r.Items.Select(Map).ToList(), new());
            }
            default:
            {
                var r = await modules.SendAsync<FinanceWorkItemsResponse>("finance/reporting/work-items", new FinanceWorkItemsRequest(today), ct);
                return (r.Items.Select(Map).ToList(), new()
                {
                    ["overdueInvoices"] = r.Counters.OverdueInvoices.ToString(), ["overdueAmount"] = r.Counters.OverdueAmount, ["currency"] = r.Counters.Currency,
                });
            }
        }
    }

    private static FlowState State(string s) => s switch
    {
        "done" => FlowState.Done,
        "in_progress" => FlowState.InProgress,
        "problem" => FlowState.Problem,
        _ => FlowState.NotStarted,
    };

    /// <summary>Flow bar: four independent segments plan · execution · documents · billing (never merged into one status).</summary>
    public async Task<IReadOnlyList<(OrderFlowDto Flow, string Status, string? Team)>> ComputeFlowsAsync(IReadOnlyList<Guid>? orderIds, CancellationToken ct)
    {
        var orders = (await modules.SendAsync<ActiveOrdersResponse>("transport/reporting/order-flows",
            new ActiveOrdersRequest(null, orderIds, orderIds is not null), ct)).Orders;
        if (orders.Count == 0) return [];
        var ids = orders.Select(o => o.OrderId).ToList();
        var docs = (await modules.SendAsync<DocumentsOrderStatusResponse>("documents/orders/status", new DocumentsOrderStatusRequest(ids), ct))
            .Items.ToDictionary(d => d.OrderId);
        var billing = (await modules.SendAsync<OrderBillingStatesResponse>("finance/reporting/order-billing", new OrderBillingStatesRequest(ids, Today), ct))
            .Items.ToDictionary(b => b.OrderId);

        var result = new List<(OrderFlowDto, string, string?)>();
        foreach (var o in orders)
        {
            var d = docs[o.OrderId];
            var delivered = o.ExecutionState == "done";
            var counts = new (string, object?)[] { ("accepted", d.AcceptedCount), ("required", d.RequiredCount), ("legs", d.MissingLegs.Select(x => x.ToString())) };
            FlowSegmentDto docSeg;
            if (d.Complete) docSeg = new(FlowState.Done, MessageDto.Of("documents_complete", counts));
            else if (d.Rejected.Count > 0) docSeg = new(FlowState.Problem, MessageDto.Of("documents_rejected", [.. counts, ("kinds", d.Rejected)]));
            else if (delivered && d.Missing.Count > 0) docSeg = new(FlowState.Problem, MessageDto.Of("documents_missing", [.. counts, ("kinds", d.Missing)]));
            else if (d.Pending.Count > 0) docSeg = new(FlowState.InProgress, MessageDto.Of("documents_pending_review", [.. counts, ("kinds", d.Pending)]));
            else if (d.AcceptedCount > 0) docSeg = new(FlowState.InProgress, MessageDto.Of("documents_partial", [.. counts, ("missing", d.Missing)]));
            else docSeg = new(FlowState.NotStarted, MessageDto.Of("documents_not_started", counts));

            var b = billing[o.OrderId];
            var billSeg = new FlowSegmentDto(State(b.State), b.Message);
            var plan = new FlowSegmentDto(State(o.PlanState), o.Plan);
            var exec = new FlowSegmentDto(State(o.ExecutionState), o.Execution);
            var closed = plan.State == FlowState.Done && exec.State == FlowState.Done && docSeg.State == FlowState.Done && b.Closed;
            var summary = closed ? MessageDto.Of("order_closed")
                : exec.State == FlowState.Done && docSeg.State == FlowState.Problem
                    ? MessageDto.Of("order_delivered_documents_missing", ("kinds", d.Missing.Concat(d.Rejected).Distinct()), ("legs", d.MissingLegs.Select(x => x.ToString())))
                : exec.State == FlowState.InProgress ? exec.Message
                : plan.Message;
            result.Add((new OrderFlowDto(o.OrderId, o.Number, o.Route, o.ClientName, summary, plan, exec, docSeg, billSeg, closed, o.PlanVersion), o.Status, o.Team));
        }
        return result;
    }

}
