using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Tms.Shared.Abstractions.Auth;
using Tms.Shared.Abstractions.Data;
using Tms.Shared.Abstractions.Exceptions;
using Tms.Shared.Abstractions.Kernel;
using Tms.Shared.Abstractions.Messaging;
using Tms.Shared.Abstractions.Modules;
using Tms.Shared.Infrastructure.Data;
using Tms.Shared.Infrastructure.Messaging;
using Tms.Shared.Infrastructure.Tenancy;

namespace Tms.Modules.Reporting.Core;

// ---------------- Read-model tables (schema "reporting") ----------------
public sealed class OrderFlowRow
{
    public Guid OrderId { get; set; }
    public string Number { get; set; } = "";
    public string Status { get; set; } = "";
    public string? Team { get; set; }
    public string Json { get; set; } = "{}";
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class WorkItemRow
{
    public string Id { get; set; } = "";
    public string Source { get; set; } = "";
    public WorkCategory Category { get; set; }
    public WorkUrgency Urgency { get; set; }
    public DateTimeOffset? DueAt { get; set; }
    public string TargetType { get; set; } = "";
    public Guid TargetId { get; set; }
    /// <summary>Orders this item concerns (for the per-order "problem" in the order list).</summary>
    public List<Guid> OrderIds { get; set; } = [];
    public string Json { get; set; } = "{}";
}

/// <summary>When a source was last projected, and its counters.</summary>
public sealed class ProjectionMarker
{
    public string Source { get; set; } = "";
    public DateTimeOffset RefreshedAt { get; set; }
    public string Counters { get; set; } = "{}";
}

public sealed class ReportingDbContext(DbContextOptions<ReportingDbContext> options, TenantDbSession? session = null) : ModuleDbContext(options, session)
{
    public const string SchemaName = "reporting";
    public override string Schema => SchemaName;
    public DbSet<OrderFlowRow> OrderFlows => Set<OrderFlowRow>();
    public DbSet<WorkItemRow> WorkItems => Set<WorkItemRow>();
    public DbSet<ProjectionMarker> Markers => Set<ProjectionMarker>();
    public DbSet<NotificationRow> Notifications => Set<NotificationRow>();

    protected override void ConfigureConventions(ModelConfigurationBuilder b)
    {
        base.ConfigureConventions(b);
        b.Properties<WorkCategory>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<NotificationCategory>().HaveConversion<string>().HaveMaxLength(20);
    }

    protected override void ConfigureModel(ModelBuilder b)
    {
        b.Entity<OrderFlowRow>(e => { e.ToTable("order_flows"); e.HasKey(x => x.OrderId); e.Property(x => x.Json).HasColumnType("jsonb"); e.HasIndex(x => new { x.Status, x.Team }); });
        b.Entity<WorkItemRow>(e =>
        {
            e.ToTable("work_items");
            e.HasKey(x => x.Id);
            e.Property(x => x.Json).HasColumnType("jsonb");
            e.Property(x => x.OrderIds).HasColumnType("uuid[]");
            e.HasIndex(x => x.Source);
            e.HasIndex(x => new { x.TargetType, x.TargetId });
        });
        b.Entity<NotificationRow>(e =>
        {
            e.ToTable("notifications");
            e.HasKey(x => x.Id);
            e.Property(x => x.Params).HasColumnType("jsonb");
            e.HasIndex(x => new { x.UserId, x.At });
            e.HasIndex(x => new { x.UserId, x.SourceKey }).IsUnique();
        });
        b.Entity<ProjectionMarker>(e => { e.ToTable("projection_markers"); e.HasKey(x => x.Source); e.Property(x => x.Counters).HasColumnType("jsonb"); });
    }
}

public sealed class ReportingDesignTimeFactory() : ModuleDesignTimeFactory<ReportingDbContext>(ReportingDbContext.SchemaName, o => new ReportingDbContext(o));

/// <summary>
/// Maintains the read models. Fed by integration events through the inbox (each event refreshes the affected orders and
/// sources), by a periodic refresh (time-based items such as overdue invoices), and on read when the data is older than
/// Reporting:MaxStalenessSeconds.
/// </summary>
public sealed class ReportingProjector(ReportingDbContext db, ReportingComposer composer, IClock clock, IUnitOfWork uow, NotificationService notifications)
{
    public static readonly string[] Sources = ["transport", "documents", "fleet", "finance"];
    private const string OrdersMarker = "orders";
    internal static readonly JsonSerializerOptions Json = ModuleJson.Options;

    public async Task RefreshSourcesAsync(IEnumerable<string> sources, CancellationToken ct)
    {
        foreach (var source in sources.Distinct())
        {
            var (items, counters) = await composer.ComputeSourceAsync(source, ct);
            var before = (await db.WorkItems.AsNoTracking().Where(w => w.Source == source).Select(w => w.Id).ToListAsync(ct)).ToHashSet();
            await uow.ExecuteAsync(async () =>
            {
                db.WorkItems.RemoveRange(await db.WorkItems.Where(w => w.Source == source).ToListAsync(ct));
                db.WorkItems.AddRange(items.GroupBy(i => i.Item.Id).Select(g => g.First()).Select(x => new WorkItemRow
                {
                    Id = x.Item.Id, Source = source, Category = x.Item.Category, Urgency = x.Item.Urgency, DueAt = x.Item.DueAt,
                    TargetType = x.Item.Action.TargetType, TargetId = x.Item.Action.TargetId, OrderIds = [.. x.OrderIds],
                    Json = JsonSerializer.Serialize(x.Item, Json),
                }));
                await MarkAsync(source, JsonSerializer.Serialize(counters), ct);
                await db.SaveChangesAsync(ct);
            }, ct);
            // Newly overdue invoices → accountants and the orders' owners.
            foreach (var (item, orderIds) in items.Where(x => x.Item.Message.Code == "invoice_overdue" && !before.Contains(x.Item.Id)))
            {
                var p = item.Message.Params;
                await notifications.NotifyAsync(await notifications.RecipientsAsync([Roles.Accountant], orderIds, ct), $"overdue-{item.Id}",
                    "notify_invoice_overdue", NotificationCategory.Money, item.Urgency,
                    new NotificationTargetDto("invoice", item.Action.TargetId, item.Action.TargetNumber), ct,
                    ("invoice", p.GetValueOrDefault("invoice")), ("client", p.GetValueOrDefault("client")), ("open", p.GetValueOrDefault("open")),
                    ("currency", p.GetValueOrDefault("currency")));
            }
        }
    }

    /// <summary>Refresh given orders, or (null) rebuild the rows of all active orders.</summary>
    public async Task RefreshOrdersAsync(IReadOnlyList<Guid>? orderIds, CancellationToken ct)
    {
        if (orderIds is { Count: 0 }) return;
        var flows = await composer.ComputeFlowsAsync(orderIds, ct);
        await uow.ExecuteAsync(async () =>
        {
            var now = clock.UtcNow;
            var ids = flows.Select(f => f.Flow.OrderId).ToList();
            if (orderIds is null)
                db.OrderFlows.RemoveRange(await db.OrderFlows.Where(r => !ids.Contains(r.OrderId)).ToListAsync(ct));
            var existing = await db.OrderFlows.Where(r => ids.Contains(r.OrderId)).ToDictionaryAsync(r => r.OrderId, ct);
            foreach (var (flow, status, team) in flows)
            {
                if (!existing.TryGetValue(flow.OrderId, out var row)) { row = new OrderFlowRow { OrderId = flow.OrderId }; db.OrderFlows.Add(row); }
                row.Number = flow.Number; row.Status = status; row.Team = team; row.Json = JsonSerializer.Serialize(flow, Json); row.UpdatedAt = now;
            }
            if (orderIds is null) await MarkAsync(OrdersMarker, "{}", ct);
            await db.SaveChangesAsync(ct);
        }, ct);
    }

    public async Task RefreshAllAsync(CancellationToken ct)
    {
        await RefreshSourcesAsync(Sources, ct);
        await RefreshOrdersAsync(null, ct);
    }

    public async Task EnsureFreshAsync(TimeSpan maxAge, CancellationToken ct)
    {
        var markers = await db.Markers.AsNoTracking().ToListAsync(ct);
        var limit = clock.UtcNow - maxAge;
        var stale = Sources.Append(OrdersMarker).Where(s => markers.SingleOrDefault(m => m.Source == s) is not { } m || m.RefreshedAt < limit).ToList();
        if (stale.Count == 0) return;
        await RefreshSourcesAsync(stale.Where(s => s != OrdersMarker), ct);
        if (stale.Contains(OrdersMarker)) await RefreshOrdersAsync(null, ct);
    }

    public async Task<IReadOnlyDictionary<string, Dictionary<string, string>>> CountersAsync(CancellationToken ct) =>
        (await db.Markers.AsNoTracking().ToListAsync(ct)).ToDictionary(m => m.Source, m => JsonSerializer.Deserialize<Dictionary<string, string>>(m.Counters) ?? []);

    private async Task MarkAsync(string source, string counters, CancellationToken ct)
    {
        var marker = await db.Markers.FindAsync([source], ct);
        if (marker is null) db.Markers.Add(marker = new ProjectionMarker { Source = source });
        marker.RefreshedAt = clock.UtcNow;
        marker.Counters = counters;
    }
}

// ---------------- Events (local copies) and handlers ----------------
public sealed record OrderHandedOver(Guid OrderId, string Number, Guid ClientId) : IEvent;
public sealed record OrderFlowChanged(IReadOnlyList<Guid> OrderIds, Guid? TripId) : IEvent;
public sealed record TripPlanConfirmed(Guid TripId, string Number, int PlanVersion, IReadOnlyList<Guid> OrderIds) : IEvent;
public sealed record OrderDelivered(Guid OrderId, string Number, DateTimeOffset DeliveredAt) : IEvent;
public sealed record TripCompleted(Guid TripId, string Number, IReadOnlyList<Guid> OrderIds, DateTimeOffset CompletedAt,
    string CarrierType, Guid? SubcontractorId, string? SubcontractorName) : IEvent;
public sealed record OrderCancelled(Guid OrderId, string Number, string? Reason, DateTimeOffset CancelledAt) : IEvent;
public sealed record DocumentUploaded(Guid DocumentId, Guid? OrderId, Guid? TripId, string Kind, string UploadedBy, string UploadedVia, DateTimeOffset UploadedAt) : IEvent;
public sealed record DocumentReviewed(Guid DocumentId, Guid? OrderId, Guid? TripId, string Kind, bool Accepted, string ReviewedBy,
    DateTimeOffset ReviewedAt, string? Reason) : IEvent;
public sealed record InvoiceIssued(Guid InvoiceId, string Number, string Kind, IReadOnlyList<Guid> OrderIds, string IssuedBy,
    DateTimeOffset IssuedAt, string Total, string Currency) : IEvent;
public sealed record PaymentAllocated(Guid PaymentId, string PaymentNumber, Guid InvoiceId, string InvoiceNumber, string Amount, string Currency,
    DateTimeOffset AllocatedAt, IReadOnlyList<Guid> OrderIds) : IEvent;
public sealed record FleetScheduleChanged(string ResourceType, Guid ResourceId) : IEvent;

public sealed class ReportingEventHandlers(ReportingProjector projector) :
    IEventHandler<OrderHandedOver>, IEventHandler<OrderFlowChanged>, IEventHandler<TripPlanConfirmed>, IEventHandler<OrderDelivered>,
    IEventHandler<TripCompleted>, IEventHandler<OrderCancelled>, IEventHandler<DocumentUploaded>, IEventHandler<DocumentReviewed>,
    IEventHandler<InvoiceIssued>, IEventHandler<PaymentAllocated>, IEventHandler<FleetScheduleChanged>
{
    private async Task Refresh(IEnumerable<Guid> orders, CancellationToken ct, params string[] sources)
    {
        await projector.RefreshOrdersAsync(orders.Distinct().ToList(), ct);
        await projector.RefreshSourcesAsync(sources, ct);
    }

    public Task HandleAsync(OrderHandedOver e, CancellationToken ct) => Refresh([e.OrderId], ct, "transport");
    public Task HandleAsync(OrderFlowChanged e, CancellationToken ct) => Refresh(e.OrderIds, ct, "transport");
    public Task HandleAsync(TripPlanConfirmed e, CancellationToken ct) => Refresh(e.OrderIds, ct, "transport");
    public Task HandleAsync(OrderDelivered e, CancellationToken ct) => Refresh([e.OrderId], ct, "transport", "documents");
    public Task HandleAsync(TripCompleted e, CancellationToken ct) => Refresh(e.OrderIds, ct, "transport");
    public Task HandleAsync(OrderCancelled e, CancellationToken ct) => Refresh([e.OrderId], ct, "transport", "documents", "finance");
    public Task HandleAsync(DocumentUploaded e, CancellationToken ct) => Refresh(e.OrderId is { } o ? [o] : [], ct, "documents");
    public Task HandleAsync(DocumentReviewed e, CancellationToken ct) => Refresh(e.OrderId is { } o ? [o] : [], ct, "documents");
    public Task HandleAsync(InvoiceIssued e, CancellationToken ct) => Refresh(e.OrderIds, ct, "finance");
    public Task HandleAsync(PaymentAllocated e, CancellationToken ct) => Refresh(e.OrderIds, ct, "finance");
    public Task HandleAsync(FleetScheduleChanged e, CancellationToken ct) => Refresh([], ct, "fleet", "transport");
}

// ---------------- Problems for the order / trip lists (served to Transport) ----------------
public sealed record ProblemsRequest(IReadOnlyList<Guid> Ids);
public sealed record ProblemItem(Guid Id, MessageDto Message, string Urgency);

public sealed class ProblemLookup(ReportingDbContext db, ReportingProjector projector, IConfiguration configuration)
{
    private TimeSpan MaxAge => TimeSpan.FromSeconds(configuration.GetValue("Reporting:MaxStalenessSeconds", 300));

    private static IReadOnlyList<ProblemItem> MostUrgent(IEnumerable<(Guid Id, WorkItemRow Row)> pairs) =>
        pairs.GroupBy(p => p.Id).Select(g =>
        {
            var row = g.Select(p => p.Row).OrderBy(r => r.Urgency).ThenBy(r => r.DueAt ?? DateTimeOffset.MaxValue).First();
            var item = JsonSerializer.Deserialize<WorkItemDto>(row.Json, ReportingProjector.Json)!;
            return new ProblemItem(g.Key, item.Message, MessageDto.Format(item.Urgency));
        }).ToList();

    public async Task<IReadOnlyList<ProblemItem>> ForOrdersAsync(IReadOnlyList<Guid> orderIds, CancellationToken ct)
    {
        await projector.EnsureFreshAsync(MaxAge, ct);
        var rows = await db.WorkItems.AsNoTracking().Where(w => w.OrderIds.Any(id => orderIds.Contains(id))).ToListAsync(ct);
        return MostUrgent(rows.SelectMany(r => r.OrderIds.Where(orderIds.Contains).Select(id => (id, r))));
    }

    public async Task<IReadOnlyList<ProblemItem>> ForTripsAsync(IReadOnlyList<Guid> tripIds, CancellationToken ct)
    {
        await projector.EnsureFreshAsync(MaxAge, ct);
        var rows = await db.WorkItems.AsNoTracking().Where(w => w.TargetType == "trip" && tripIds.Contains(w.TargetId)).ToListAsync(ct);
        return MostUrgent(rows.Select(r => (r.TargetId, r)));
    }
}

// ---------------- Reader (API) ----------------
public sealed class ReportingService(ReportingDbContext db, ReportingProjector projector, IModuleClient modules, ICurrentUser user, IClock clock,
    IConfiguration configuration)
{
    private static readonly TimeZoneInfo Belgrade = TimeZoneInfo.FindSystemTimeZoneById("Europe/Belgrade");
    private TimeSpan MaxAge => TimeSpan.FromSeconds(configuration.GetValue("Reporting:MaxStalenessSeconds", 300));

    public async Task<WorkOverviewDto> WorkOverviewAsync(WorkCategory? category, CancellationToken ct)
    {
        await projector.EnsureFreshAsync(MaxAge, ct);
        var canSeeMoney = Policies.ForRoles(user.Roles).Contains(Policies.FinanceRead) || user.IsInRole(Roles.Dispatcher);
        var rows = await db.WorkItems.AsNoTracking().Where(w => canSeeMoney || w.Category != WorkCategory.Money).ToListAsync(ct);
        var all = rows.Select(r => JsonSerializer.Deserialize<WorkItemDto>(r.Json, ReportingProjector.Json)!)
            .OrderBy(i => i.Urgency).ThenBy(i => i.DueAt ?? DateTimeOffset.MaxValue).ToList();
        var c = await projector.CountersAsync(ct);
        int N(string source, string key) => int.TryParse(c.GetValueOrDefault(source)?.GetValueOrDefault(key), out var n) ? n : 0;
        var finance = c.GetValueOrDefault("finance") ?? [];
        var counters = new WorkCountersDto(N("transport", "unplannedLots"), N("transport", "unplannedLoadingTomorrow"), N("transport", "planConflicts"),
            N("transport", "driverAckMissing"), N("documents", "ordersMissingDocuments"), canSeeMoney ? N("finance", "overdueInvoices") : 0,
            new MoneyDto(canSeeMoney ? finance.GetValueOrDefault("overdueAmount", "0.00") : "0.00", finance.GetValueOrDefault("currency", "EUR")));
        var totals = new WorkTotalsDto(all.Count, all.Count(i => i.Category == WorkCategory.Plan), all.Count(i => i.Category == WorkCategory.Documents),
            all.Count(i => i.Category == WorkCategory.Money), all.Count(i => i.Category == WorkCategory.Fleet));
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.UtcNow, Belgrade).DateTime);
        return new WorkOverviewDto(clock.UtcNow, today, counters, totals, category is null ? all : all.Where(i => i.Category == category).ToList());
    }

    public async Task<WorkCountersDto> KpisAsync(CancellationToken ct) => (await WorkOverviewAsync(null, ct)).Counters;

    public async Task<IReadOnlyList<OrderFlowDto>> OrderFlowsAsync(string scope, CancellationToken ct)
    {
        await projector.EnsureFreshAsync(MaxAge, ct);
        string? team = null;
        if (scope == "team") team = (await modules.SendAsync<UserTeamResponse>("access/users/team", new UserTeamRequest(user.Id), ct)).Team;
        var rows = await db.OrderFlows.AsNoTracking().Where(r => r.Status == "active" && (team == null || r.Team == team))
            .OrderByDescending(r => r.Number).ToListAsync(ct);
        return rows.Select(r => JsonSerializer.Deserialize<OrderFlowDto>(r.Json, ReportingProjector.Json)!).ToList();
    }

    public async Task<OrderFlowDto> OrderFlowAsync(Guid orderId, CancellationToken ct)
    {
        var row = await db.OrderFlows.AsNoTracking().SingleOrDefaultAsync(r => r.OrderId == orderId, ct);
        if (row is null)
        {
            await projector.RefreshOrdersAsync([orderId], ct);
            row = await db.OrderFlows.AsNoTracking().SingleOrDefaultAsync(r => r.OrderId == orderId, ct) ?? throw new NotFoundException("order", orderId);
        }
        return JsonSerializer.Deserialize<OrderFlowDto>(row.Json, ReportingProjector.Json)!;
    }

    /// <summary>Ctrl+K: by order/trip number, registration, party, invoice number — grouped by object type (live search, not a read model).</summary>
    public async Task<SearchResultDto> SearchAsync(string q, CancellationToken ct)
    {
        q = (q ?? "").Trim();
        if (q.Length < 2) return new SearchResultDto(q, []);
        var paths = new List<string> { "transport/search", "fleet/search", "parties/search" };
        if (Policies.ForRoles(user.Roles).Contains(Policies.FinanceRead)) paths.Add("finance/search");
        var hits = new List<SearchHit>();
        foreach (var p in paths) hits.AddRange((await modules.SendAsync<SearchResponse>(p, new SearchRequest(q, 8), ct)).Hits);
        var groups = hits.GroupBy(h => Enum.Parse<SearchResultType>(h.Type, true))
            .OrderBy(g => g.Key)
            .Select(g => new SearchGroupDto(g.Key, g.Select(h => new SearchItemDto(h.Id, h.Title, h.Subtitle)).ToList())).ToList();
        return new SearchResultDto(q, groups);
    }
}

/// <summary>Demo tenant: build the read models after the other modules are seeded.</summary>
public sealed class ReportingSeeder : ITenantSeeder
{
    public int Order => 1000;
    public Task SeedAsync(IServiceProvider services, CancellationToken ct) => services.GetRequiredService<ReportingProjector>().RefreshAllAsync(ct);
}

/// <summary>Periodic refresh of every tenant's read models (time-based items: overdue, loading tomorrow, expiring documents).</summary>
public sealed class ReportingRefresher(IServiceScopeFactory scopes, PlatformStore platform, IConfiguration configuration, ILogger<ReportingRefresher> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromMinutes(configuration.GetValue("Reporting:RefreshMinutes", 5));
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await Task.Delay(interval, stoppingToken); } catch (OperationCanceledException) { break; }
            try
            {
                foreach (var tenant in await platform.ListActiveAsync(stoppingToken))
                {
                    await using var scope = scopes.CreateAsyncScope();
                    scope.ServiceProvider.GetRequiredService<TenantContext>().Set(tenant);
                    await scope.ServiceProvider.GetRequiredService<ReportingProjector>().RefreshAllAsync(stoppingToken);
                }
            }
            catch (Exception e) when (e is not OperationCanceledException) { logger.LogWarning(e, "Reporting refresh failed"); }
        }
    }
}
