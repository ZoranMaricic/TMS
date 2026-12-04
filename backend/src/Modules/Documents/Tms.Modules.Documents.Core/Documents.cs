using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tms.Shared.Abstractions.Auth;
using Tms.Shared.Abstractions.Exceptions;
using Tms.Shared.Abstractions.Kernel;
using Tms.Shared.Abstractions.Messaging;
using Tms.Shared.Abstractions.Modules;
using Tms.Shared.Infrastructure.Data;
using Tms.Shared.Infrastructure.Tenancy;
using static Tms.Shared.Infrastructure.Seed.Demo;

namespace Tms.Modules.Documents.Core;

public enum DocumentKind { Cmr, Pod, Receipt, Damage, IncomingInvoice, Other, InvoicePdf }
public enum DocumentStatus { Submitted, Accepted, Rejected }

public sealed class Document
{
    public Guid Id { get; set; }
    public Guid? OrderId { get; set; }
    public string? OrderNumber { get; set; }
    public Guid? TripId { get; set; }
    public string? TripNumber { get; set; }
    public Guid? StopId { get; set; }
    /// <summary>Legs this CMR/POD covers (documents are required per leg). Empty for other kinds.</summary>
    public List<Guid> LegIds { get; set; } = [];
    /// <summary>Generated invoice PDF: the invoice it renders and its language.</summary>
    public Guid? InvoiceId { get; set; }
    public string? Language { get; set; }
    public DocumentKind Kind { get; set; }
    public DocumentStatus Status { get; set; }
    public string FileName { get; set; } = "";
    public string ContentType { get; set; } = "application/octet-stream";
    public long SizeBytes { get; set; }
    public string? Note { get; set; }
    public Guid UploadedById { get; set; }
    public string UploadedByName { get; set; } = "";
    public string UploadedVia { get; set; } = "office";
    public DateTimeOffset UploadedAt { get; set; }
    public string? ReviewedByName { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
    public string? RejectionReason { get; set; }
    public uint Version { get; set; }
}

public sealed class DocumentFile
{
    public Guid DocumentId { get; set; }
    public byte[] Content { get; set; } = [];
}

public sealed class DocumentsDbContext(DbContextOptions<DocumentsDbContext> options, TenantDbSession? session = null)
    : ModuleDbContext(options, session)
{
    public const string SchemaName = "documents";
    public override string Schema => SchemaName;
    public DbSet<Document> Documents => Set<Document>();
    public DbSet<DocumentFile> Files => Set<DocumentFile>();

    protected override void ConfigureConventions(ModelConfigurationBuilder b)
    {
        base.ConfigureConventions(b);
        b.Properties<DocumentKind>().HaveConversion<string>().HaveMaxLength(30);
        b.Properties<DocumentStatus>().HaveConversion<string>().HaveMaxLength(20);
    }

    protected override void ConfigureModel(ModelBuilder b)
    {
        b.Entity<Document>(e =>
        {
            e.ToTable("documents");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.OrderId);
            e.HasIndex(x => x.TripId);
            e.HasIndex(x => x.Status);
            e.Property(x => x.LegIds).HasColumnType("uuid[]");
            e.HasIndex(x => new { x.InvoiceId, x.Language }).IsUnique().HasFilter("invoice_id IS NOT NULL");
            e.Property(x => x.Language).HasMaxLength(5);
            e.Property(x => x.Version).IsRowVersion();
        });
        b.Entity<DocumentFile>(e =>
        {
            e.ToTable("document_files");
            e.HasKey(x => x.DocumentId);
            e.HasOne<Document>().WithOne().HasForeignKey<DocumentFile>(x => x.DocumentId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}

public sealed class DocumentsDesignTimeFactory() : ModuleDesignTimeFactory<DocumentsDbContext>(DocumentsDbContext.SchemaName, o => new DocumentsDbContext(o));

// ---------- events ----------
public sealed record DocumentUploaded(Guid DocumentId, Guid? OrderId, Guid? TripId, string Kind, string UploadedBy, string UploadedVia, DateTimeOffset UploadedAt) : IEvent;
public sealed record InvoiceIssued(Guid InvoiceId, string Number, string Kind, IReadOnlyList<Guid> OrderIds, string IssuedBy,
    DateTimeOffset IssuedAt, string Total, string Currency) : IEvent;
public sealed record DocumentReviewed(Guid DocumentId, Guid? OrderId, Guid? TripId, string Kind, bool Accepted, string ReviewedBy,
    DateTimeOffset ReviewedAt, string? Reason) : IEvent;

// ---------- contracts ----------
public sealed record DocumentsOrderStatusRequest(IReadOnlyList<Guid> OrderIds);
/// <summary>CMR + POD are required for every leg.</summary>
public sealed record LegDocumentsStatus(Guid LegId, int Seq, string LotCode, bool Delivered, IReadOnlyList<string> Accepted, IReadOnlyList<string> Pending,
    IReadOnlyList<string> Rejected, IReadOnlyList<string> Missing);
public sealed record DocumentsOrderStatus(Guid OrderId, int RequiredCount, int AcceptedCount, IReadOnlyList<string> Pending,
    IReadOnlyList<string> Rejected, IReadOnlyList<string> Missing, IReadOnlyList<int> MissingLegs, bool Complete, IReadOnlyList<LegDocumentsStatus> Legs);
public sealed record DocumentsOrderStatusResponse(IReadOnlyList<DocumentsOrderStatus> Items);
public sealed record DocumentsWorkItemsRequest(DateOnly Today);
public sealed record DocumentsWorkItem(string Id, string Category, string Urgency, MessageDto Message, MessageDto? Due,
    DateTimeOffset? DueAt, string ActionKind, string TargetType, Guid TargetId, string? TargetNumber, IReadOnlyList<Guid>? OrderIds = null);
public sealed record DocumentsWorkItemsResponse(IReadOnlyList<DocumentsWorkItem> Items, int OrdersMissingDocuments);
// local copies (transport)
public sealed record OrderLookupRequest(IReadOnlyList<Guid> OrderIds);
public sealed record OrderLookupItem(Guid OrderId, string Number, string Route, Guid ClientId, string ClientName, string Status);
public sealed record TripInfoRequest(Guid TripId);
public sealed record TripInfoResponse(Guid TripId, string Number, string CarrierType, Guid? SubcontractorId, string? SubcontractorName,
    Guid? DriverId, string? VehicleLabel, IReadOnlyList<Guid> OrderIds, IReadOnlyList<string> OrderNumbers, string Route, bool Completed, DateTimeOffset? CompletedAt);
public sealed record DriverTripContextRequest(Guid TripId, Guid? StopId, Guid DriverId);
public sealed record DriverTripContextResponse(Guid TripId, string TripNumber, Guid? OrderId, IReadOnlyList<Guid> OrderIds,
    IReadOnlyList<Guid> PickupLegIds, IReadOnlyList<Guid> DropLegIds, IReadOnlyList<Guid> AllLegIds);
public sealed record OrderLegsRequest(IReadOnlyList<Guid> OrderIds);
public sealed record OrderLegContract(Guid OrderId, string OrderNumber, Guid LegId, string LotCode, int Seq, bool Delivered, DateTimeOffset? DeliveredAt,
    IReadOnlyList<Guid> TripIds);
public sealed record OrderLegsResponse(IReadOnlyList<OrderLegContract> Legs);
public sealed record DeliveredOrdersRequest(DateTimeOffset Since);
public sealed record DeliveredOrderContract(Guid OrderId, string Number, DateTimeOffset DeliveredAt, IReadOnlyList<int> LegSeqs);
public sealed record DeliveredOrdersResponse(IReadOnlyList<DeliveredOrderContract> Orders);
public sealed record FleetDriverByUserRequest(Guid UserId);
public sealed record FleetDriverByUserResponse(Guid? DriverId);

// ---------- DTOs ----------
public sealed record DocumentDto(Guid Id, DocumentKind Kind, DocumentStatus Status, Guid? InvoiceId, string? Language, Guid? OrderId, string? OrderNumber, Guid? TripId, string? TripNumber,
    Guid? StopId, IReadOnlyList<Guid> LegIds, string FileName, string ContentType, long SizeBytes, string? Note, string UploadedByName, string UploadedVia, DateTimeOffset UploadedAt,
    string? ReviewedByName, DateTimeOffset? ReviewedAt, string? RejectionReason, uint Version);
public sealed record RejectDocumentRequest(string Reason, uint? Version);
public sealed record ReviewDocumentRequest(uint? Version);
public sealed record UploadInput(Stream Content, string FileName, string ContentType, long Length, string Kind, Guid? OrderId, Guid? TripId, Guid? StopId,
    string? Note, Guid? LegId = null, IReadOnlyList<Guid>? LegIds = null);

public sealed class DocumentService(DocumentsDbContext db, IModuleClient modules, ICurrentUser user, IClock clock)
{
    public static readonly DocumentKind[] Required = [DocumentKind.Cmr, DocumentKind.Pod];
    private const long MaxBytes = 20 * 1024 * 1024;
    private static readonly string[] AllowedTypes = ["image/jpeg", "image/png", "image/heic", "image/webp", "application/pdf"];

    public static DocumentDto ToDto(Document d) => new(d.Id, d.Kind, d.Status, d.InvoiceId, d.Language, d.OrderId, d.OrderNumber, d.TripId, d.TripNumber, d.StopId, d.LegIds, d.FileName,
        d.ContentType, d.SizeBytes, d.Note, d.UploadedByName, d.UploadedVia, d.UploadedAt, d.ReviewedByName, d.ReviewedAt, d.RejectionReason, d.Version);

    public async Task<IReadOnlyList<DocumentDto>> ListAsync(Guid? orderId, Guid? tripId, DocumentStatus? status, DocumentKind? kind, CancellationToken ct,
        Guid? legId = null) =>
        (await db.Documents.AsNoTracking()
            .Where(d => (orderId == null || d.OrderId == orderId) && (tripId == null || d.TripId == tripId) && (legId == null || d.LegIds.Contains(legId.Value))
                        && (status == null || d.Status == status) && (kind == null || d.Kind == kind))
            .OrderByDescending(d => d.UploadedAt).Take(500).ToListAsync(ct)).Select(ToDto).ToList();

    public async Task<DocumentDto> GetAsync(Guid id, CancellationToken ct) =>
        ToDto(await db.Documents.AsNoTracking().SingleOrDefaultAsync(d => d.Id == id, ct) ?? throw new NotFoundException("document", id));

    public async Task<(byte[] Content, string ContentType, string FileName)> ContentAsync(Guid id, Guid? driverTripScope, CancellationToken ct)
    {
        var d = await db.Documents.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("document", id);
        if (driverTripScope is { } t && d.TripId != t) throw new NotFoundException("document", id);
        var f = await db.Files.AsNoTracking().SingleAsync(x => x.DocumentId == id, ct);
        return (f.Content, d.ContentType, d.FileName);
    }

    public static DocumentKind ParseKind(string kind) =>
        Enum.TryParse<DocumentKind>(kind.Replace("_", ""), ignoreCase: true, out var k)
            ? k : throw new ValidationException("invalid_kind", "Document kind must be one of: cmr, pod, receipt, damage, incomingInvoice, other.").P("kind", kind);

    public async Task<DocumentDto> UploadAsync(UploadInput input, string via, CancellationToken ct)
    {
        if (input.Length <= 0) throw new ValidationException("file_required", "The file is empty.");
        if (input.Length > MaxBytes) throw new ValidationException("file_too_large", "The file is larger than 20 MB.").P("maxMb", 20);
        var contentType = string.IsNullOrWhiteSpace(input.ContentType) ? "application/octet-stream" : input.ContentType.ToLowerInvariant();
        if (!AllowedTypes.Contains(contentType)) throw new ValidationException("file_type", "Allowed are photos (JPEG, PNG, HEIC, WebP) and PDF.").P("contentType", contentType);
        if (input.OrderId is null && input.TripId is null) throw new ValidationException("target_required", "A document must belong to an order or a trip.");

        string? orderNumber = null, tripNumber = null;
        if (input.TripId is { } tid)
            tripNumber = (await modules.SendAsync<TripInfoResponse>("transport/trips/info", new TripInfoRequest(tid), ct)).Number;
        if (input.OrderId is { } oid)
            orderNumber = (await modules.SendAsync<IReadOnlyList<OrderLookupItem>>("transport/orders/lookup", new OrderLookupRequest([oid]), ct))
                .SingleOrDefault()?.Number ?? throw new NotFoundException("order", oid);

        var kind = ParseKind(input.Kind);
        var legIds = Required.Contains(kind) ? await ResolveLegsAsync(input, ct) : [];

        using var ms = new MemoryStream();
        await input.Content.CopyToAsync(ms, ct);
        var d = new Document
        {
            Id = Ids.New(), OrderId = input.OrderId, OrderNumber = orderNumber, TripId = input.TripId, TripNumber = tripNumber, StopId = input.StopId,
            LegIds = legIds, Kind = kind, Status = DocumentStatus.Submitted, FileName = Path.GetFileName(input.FileName), ContentType = contentType,
            SizeBytes = ms.Length, Note = input.Note, UploadedById = user.Id, UploadedByName = user.Name, UploadedVia = via, UploadedAt = clock.UtcNow,
        };
        db.Documents.Add(d);
        db.Files.Add(new DocumentFile { DocumentId = d.Id, Content = ms.ToArray() });
        db.Publish(new DocumentUploaded(d.Id, d.OrderId, d.TripId, MessageDto.Format(d.Kind), user.Name, via, d.UploadedAt));
        await db.SaveChangesAsync(ct);
        return ToDto(d);
    }

    public async Task<DocumentDto> UploadForDriverAsync(Guid tripId, UploadInput input, CancellationToken ct)
    {
        var driverId = (await modules.SendAsync<FleetDriverByUserResponse>("fleet/drivers/by-user", new FleetDriverByUserRequest(user.Id), ct)).DriverId
                       ?? throw new ForbiddenException("driver_not_linked", "Your account is not linked to a driver in the fleet.");
        var context = await modules.SendAsync<DriverTripContextResponse>("transport/trips/driver-context",
            new DriverTripContextRequest(tripId, input.StopId, driverId), ct);
        var kind = ParseKind(input.Kind);
        var legs = kind switch
        {
            DocumentKind.Cmr => context.PickupLegIds.Count > 0 ? context.PickupLegIds : context.DropLegIds,
            DocumentKind.Pod => context.DropLegIds.Count > 0 ? context.DropLegIds : context.PickupLegIds,
            _ => context.AllLegIds,
        };
        if (legs.Count == 0) legs = context.AllLegIds;
        return await UploadAsync(input with { TripId = tripId, OrderId = context.OrderId, LegIds = legs }, "driver", ct);
    }

    /// <summary>Generated on InvoiceIssued (outbox) in the company's document language; stored as a document of kind invoicePdf.</summary>
    public async Task GenerateInvoicePdfAsync(Guid invoiceId, string? language, CancellationToken ct)
    {
        var data = await modules.SendAsync<Pdf.InvoicePrintData>("finance/invoices/print-data", new Pdf.InvoicePrintRequest(invoiceId), ct);
        var lang = language ?? data.DefaultLanguage;
        if (await db.Documents.AnyAsync(d => d.InvoiceId == invoiceId && d.Language == lang, ct)) return;
        var bytes = Pdf.InvoicePdfRenderer.Render(data, lang);
        var d = new Document
        {
            Id = Ids.New(), Kind = DocumentKind.InvoicePdf, Status = DocumentStatus.Accepted, InvoiceId = invoiceId, Language = lang,
            FileName = $"{data.Number}.{lang}.pdf", ContentType = "application/pdf", SizeBytes = bytes.Length,
            UploadedById = Guid.Empty, UploadedByName = "system", UploadedVia = "system", UploadedAt = clock.UtcNow,
        };
        db.Documents.Add(d);
        db.Files.Add(new DocumentFile { DocumentId = d.Id, Content = bytes });
        await db.SaveChangesAsync(ct);
    }

    /// <summary>The stored PDF in the requested language, or rendered on the fly (another language, or not generated yet).</summary>
    public async Task<(byte[] Content, string FileName)> InvoicePdfAsync(Guid invoiceId, string? language, CancellationToken ct)
    {
        if (language is not null && !Pdf.PdfLabels.Languages.Contains(language))
            throw new ValidationException("invalid_language", "Language must be sr or en.").P("language", language);
        var stored = await db.Documents.AsNoTracking()
            .Where(d => d.InvoiceId == invoiceId && (language == null || d.Language == language)).OrderBy(d => d.UploadedAt).FirstOrDefaultAsync(ct);
        if (stored is not null)
            return ((await db.Files.AsNoTracking().SingleAsync(f => f.DocumentId == stored.Id, ct)).Content, stored.FileName);
        var data = await modules.SendAsync<Pdf.InvoicePrintData>("finance/invoices/print-data", new Pdf.InvoicePrintRequest(invoiceId), ct);
        var lang = language ?? data.DefaultLanguage;
        return (Pdf.InvoicePdfRenderer.Render(data, lang), $"{data.Number}.{lang}.pdf");
    }

    public async Task<IReadOnlyList<DocumentDto>> ListForDriverAsync(Guid tripId, CancellationToken ct)
    {
        var driverId = (await modules.SendAsync<FleetDriverByUserResponse>("fleet/drivers/by-user", new FleetDriverByUserRequest(user.Id), ct)).DriverId
                       ?? throw new ForbiddenException("driver_not_linked", "Your account is not linked to a driver in the fleet.");
        await modules.SendAsync<DriverTripContextResponse>("transport/trips/driver-context", new DriverTripContextRequest(tripId, null, driverId), ct);
        return await ListAsync(null, tripId, null, null, ct);
    }

    public async Task<DocumentDto> ReviewAsync(Guid id, bool accept, string? reason, uint? version, CancellationToken ct)
    {
        var d = await db.Documents.FindAsync([id], ct) ?? throw new NotFoundException("document", id);
        if (version is { } v) db.Entry(d).Property(x => x.Version).OriginalValue = v;
        if (d.Status != DocumentStatus.Submitted)
            throw new ConflictException("already_reviewed", $"The document is already {d.Status.ToString().ToLowerInvariant()}.").P("status", d.Status);
        if (!accept && string.IsNullOrWhiteSpace(reason))
            throw new ValidationException("reason_required", "Enter the reason for rejection (the driver is asked to send it again).");
        d.Status = accept ? DocumentStatus.Accepted : DocumentStatus.Rejected;
        d.ReviewedByName = user.Name; d.ReviewedAt = clock.UtcNow; d.RejectionReason = accept ? null : reason;
        db.Publish(new DocumentReviewed(d.Id, d.OrderId, d.TripId, d.Kind.ToString().ToLowerInvariant(), accept, user.Name, d.ReviewedAt.Value, reason));
        await db.SaveChangesAsync(ct);
        return ToDto(d);
    }

    /// <summary>Which legs a CMR/POD covers: explicit legId, the only leg of the order, or the order's only leg on the trip.</summary>
    private async Task<List<Guid>> ResolveLegsAsync(UploadInput input, CancellationToken ct)
    {
        if (input.LegIds is { Count: > 0 } given) return [.. given];
        if (input.OrderId is null) return [];
        var legs = (await modules.SendAsync<OrderLegsResponse>("transport/orders/legs", new OrderLegsRequest([input.OrderId.Value]), ct)).Legs;
        if (input.LegId is { } legId)
            return legs.Any(l => l.LegId == legId) ? [legId] : throw new NotFoundException("leg", legId);
        if (legs.Count == 1) return [legs[0].LegId];
        if (input.TripId is { } tripId && legs.Where(l => l.TripIds.Contains(tripId)).ToList() is { Count: 1 } onTrip) return [onTrip[0].LegId];
        throw new ValidationException("leg_required", "The order has several legs; choose the leg the document belongs to.")
            .P("legs", legs.Count).With("legs", legs.Select(l => new { l.LegId, l.Seq, l.LotCode }).ToList());
    }

    public async Task<DocumentsOrderStatusResponse> OrderStatusAsync(IReadOnlyList<Guid> orderIds, CancellationToken ct)
    {
        var legs = (await modules.SendAsync<OrderLegsResponse>("transport/orders/legs", new OrderLegsRequest(orderIds), ct)).Legs;
        var docs = await db.Documents.AsNoTracking().Where(d => d.OrderId != null && orderIds.Contains(d.OrderId.Value))
            .Select(d => new { d.OrderId, d.Kind, d.Status, d.LegIds }).ToListAsync(ct);
        static string K(DocumentKind k) => MessageDto.Format(k);
        return new DocumentsOrderStatusResponse(orderIds.Select(id =>
        {
            var legStatus = legs.Where(l => l.OrderId == id).OrderBy(l => l.LotCode).ThenBy(l => l.Seq).Select(l =>
            {
                var mine = docs.Where(d => d.OrderId == id && (d.LegIds.Contains(l.LegId) || d.LegIds.Count == 0)).ToList();
                var accepted = Required.Where(k => mine.Any(d => d.Kind == k && d.Status == DocumentStatus.Accepted)).ToList();
                var pending = Required.Except(accepted).Where(k => mine.Any(d => d.Kind == k && d.Status == DocumentStatus.Submitted)).ToList();
                var rejected = Required.Except(accepted).Except(pending).Where(k => mine.Any(d => d.Kind == k && d.Status == DocumentStatus.Rejected)).ToList();
                var missing = Required.Except(accepted).Except(pending).ToList();
                return new LegDocumentsStatus(l.LegId, l.Seq, l.LotCode, l.Delivered, accepted.Select(K).ToList(), pending.Select(K).ToList(),
                    rejected.Select(K).ToList(), missing.Select(K).ToList());
            }).ToList();
            var required = legStatus.Count * Required.Length;
            var acceptedCount = legStatus.Sum(l => l.Accepted.Count);
            return new DocumentsOrderStatus(id, required, acceptedCount,
                legStatus.SelectMany(l => l.Pending).Distinct().ToList(), legStatus.SelectMany(l => l.Rejected).Distinct().ToList(),
                legStatus.SelectMany(l => l.Missing).Distinct().ToList(),
                legStatus.Where(l => l.Missing.Count > 0).Select(l => l.Seq).Distinct().OrderBy(x => x).ToList(),
                required > 0 && acceptedCount == required, legStatus);
        }).ToList());
    }

    public async Task<DocumentsWorkItemsResponse> WorkItemsAsync(DateOnly today, CancellationToken ct)
    {
        var items = new List<DocumentsWorkItem>();
        var delivered = await modules.SendAsync<DeliveredOrdersResponse>("transport/orders/delivered",
            new DeliveredOrdersRequest(clock.UtcNow.AddDays(-60)), ct);
        var status = (await OrderStatusAsync(delivered.Orders.Select(o => o.OrderId).ToList(), ct)).Items.ToDictionary(s => s.OrderId);
        var missingOrders = 0;
        foreach (var o in delivered.Orders.OrderBy(o => o.DeliveredAt))
        {
            var s = status[o.OrderId];
            if (s.Complete || s.Missing.Count == 0) continue;
            missingOrders++;
            var days = today.DayNumber - DateOnly.FromDateTime(o.DeliveredAt.UtcDateTime).DayNumber;
            items.Add(new($"docs-{o.OrderId}", "documents", days >= 7 ? "urgent" : "watch",
                MessageDto.Of("documents_missing", ("order", o.Number), ("kinds", s.Missing), ("legs", s.MissingLegs.Select(x => x.ToString())),
                    ("rejected", s.Rejected.Count > 0 ? s.Rejected : null),
                    ("deliveredAt", o.DeliveredAt)),
                MessageDto.Of("due_days_since_delivery", ("days", Math.Max(days, 0))), o.DeliveredAt, "request_document", "order", o.OrderId, o.Number, [o.OrderId]));
        }
        var pending = await db.Documents.AsNoTracking().Where(d => d.Status == DocumentStatus.Submitted).OrderBy(d => d.UploadedAt).Take(50).ToListAsync(ct);
        foreach (var d in pending)
            items.Add(new($"review-{d.Id}", "documents", "today",
                MessageDto.Of("document_pending_review", ("kind", d.Kind), ("order", d.OrderNumber), ("trip", d.TripNumber), ("uploadedBy", d.UploadedByName)),
                MessageDto.Of("due_uploaded_at", ("at", d.UploadedAt)), d.UploadedAt, "review_document", "document", d.Id, d.OrderNumber, d.OrderId is { } oid ? [oid] : []));
        return new DocumentsWorkItemsResponse(items, missingOrders);
    }
}

public sealed class InvoiceIssuedHandler(DocumentService documents) : IEventHandler<InvoiceIssued>
{
    public Task HandleAsync(InvoiceIssued e, CancellationToken ct) => documents.GenerateInvoicePdfAsync(e.InvoiceId, null, ct);
}

public sealed class DocumentsSeeder : ITenantSeeder
{
    public int Order => 60;

    // 1×1 PNG placeholder for demo photos.
    private static readonly byte[] Png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNkYAAAAAYAAjCB0C8AAAAASUVORK5CYII=");

    public async Task SeedAsync(IServiceProvider services, CancellationToken ct)
    {
        var db = services.GetRequiredService<DocumentsDbContext>();
        if (await db.Documents.AnyAsync(ct)) return;
        void Doc(Guid order, string orderNo, Guid? leg, Guid? trip, string? tripNo, DocumentKind kind, DateTimeOffset uploaded, DateTimeOffset? reviewed,
            string by = "M. Petrović")
        {
            var d = new Document
            {
                Id = Guid.CreateVersion7(), OrderId = order, OrderNumber = orderNo, TripId = trip, TripNumber = tripNo, Kind = kind,
                LegIds = leg is null ? [] : [leg.Value],
                Status = reviewed is null ? DocumentStatus.Submitted : DocumentStatus.Accepted, FileName = $"{kind.ToString().ToLowerInvariant()}-{orderNo}.png",
                ContentType = "image/png", SizeBytes = Png.Length, UploadedById = by == "M. Petrović" ? UserMilos : UserAna, UploadedByName = by,
                UploadedVia = by == "M. Petrović" ? "driver" : "office", UploadedAt = uploaded,
                ReviewedByName = reviewed is null ? null : "Jelena Ilić", ReviewedAt = reviewed,
            };
            db.Documents.Add(d);
            db.Files.Add(new DocumentFile { DocumentId = d.Id, Content = Png });
        }
        // N-2026-0184: leg 1 (T-0410) fully documented; leg 2 (T-0412) has CMR, POD missing ("POD missing for leg 2").
        Doc(Order0184, "N-2026-0184", Leg0184A, Trip0410, "T-0410", DocumentKind.Cmr, At(11, 30, 8, 30), At(11, 30, 17, 2));
        Doc(Order0184, "N-2026-0184", Leg0184A, Trip0410, "T-0410", DocumentKind.Pod, At(11, 30, 15, 45), At(11, 30, 17, 5));
        Doc(Order0184, "N-2026-0184", Leg0184B, Trip0412, "T-0412", DocumentKind.Cmr, At(12, 1, 8, 0), At(12, 1, 9, 30), "Ana Marković");
        Doc(Order0179, "N-2026-0179", Leg0179, Trip0398, "T-0398", DocumentKind.Cmr, At(11, 27, 9, 15), At(11, 27, 16));
        Doc(Order0179, "N-2026-0179", null, Trip0398, "T-0398", DocumentKind.Receipt, At(11, 28, 15), At(11, 29, 9));
        foreach (var (order, no, leg) in new[] { (Order0160, "N-2026-0160", Leg0160), (Order0165, "N-2026-0165", Leg0165), (Order0170, "N-2026-0170", Leg0170) })
        {
            Doc(order, no, leg, null, null, DocumentKind.Cmr, At(10, 28, 9), At(10, 28, 12), "Ana Marković");
            Doc(order, no, leg, null, null, DocumentKind.Pod, At(10, 28, 16), At(10, 29, 9), "Ana Marković");
        }
        // Partner-network history: CMR + POD per completed subcontracted trip (some missing on purpose).
        foreach (var h in CarrierTrips.Where(h => h.HasDocuments))
            foreach (var kind in new[] { DocumentKind.Cmr, DocumentKind.Pod })
            {
                var d = new Document
                {
                    Id = Guid.CreateVersion7(), TripId = h.TripId, TripNumber = h.Number, Kind = kind, Status = DocumentStatus.Accepted,
                    FileName = $"{kind.ToString().ToLowerInvariant()}-{h.Number}.png", ContentType = "image/png", SizeBytes = Png.Length,
                    UploadedById = UserAna, UploadedByName = "Ana Marković", UploadedVia = "office", UploadedAt = h.DeliveredAt.AddHours(20),
                    ReviewedByName = "Jelena Ilić", ReviewedAt = h.DeliveredAt.AddDays(1),
                };
                db.Documents.Add(d);
                db.Files.Add(new DocumentFile { DocumentId = d.Id, Content = Png });
            }
        await db.SaveChangesAsync(ct);
    }
}

public sealed record TripDocsRequest(IReadOnlyList<Guid> TripIds);
public sealed record TripDocsItem(Guid TripId, bool HasCmr, bool HasPod);
