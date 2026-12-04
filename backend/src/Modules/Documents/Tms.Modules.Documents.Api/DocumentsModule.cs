using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Tms.Modules.Documents.Core;
using Tms.Shared.Abstractions.Auth;
using Tms.Shared.Abstractions.Modules;
using Tms.Shared.Infrastructure.Data;
using Tms.Shared.Infrastructure.Messaging;
using Tms.Shared.Infrastructure.Tenancy;
using Tms.Shared.Infrastructure.Web;

namespace Tms.Modules.Documents.Api;

public sealed class DocumentsModule : IModule
{
    public string Name => "documents";

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<DocumentsDbContext>(DocumentsDbContext.SchemaName);
        services.AddScoped<DocumentService>();
        services.AddScoped<ITenantSeeder, DocumentsSeeder>();
        services.AddEventHandler<InvoiceIssued, InvoiceIssuedHandler>(DocumentsDbContext.SchemaName);
        services.AddModuleRequest<TripDocsRequest, IReadOnlyList<TripDocsItem>>("documents/trips/completeness", async (sp, r, ct) =>
        {
            var db = sp.GetRequiredService<DocumentsDbContext>();
            var ids = r.TripIds.ToList();
            var docs = await db.Documents.AsNoTracking()
                .Where(d => d.TripId != null && ids.Contains(d.TripId.Value) && d.Status != DocumentStatus.Rejected && (d.Kind == DocumentKind.Cmr || d.Kind == DocumentKind.Pod))
                .Select(d => new { d.TripId, d.Kind }).ToListAsync(ct);
            return ids.Select(id => new TripDocsItem(id, docs.Any(d => d.TripId == id && d.Kind == DocumentKind.Cmr),
                docs.Any(d => d.TripId == id && d.Kind == DocumentKind.Pod))).ToList();
        });
        services.AddModuleRequest<DocumentsOrderStatusRequest, DocumentsOrderStatusResponse>("documents/orders/status",
            (sp, r, ct) => sp.GetRequiredService<DocumentService>().OrderStatusAsync(r.OrderIds, ct));
        services.AddModuleRequest<DocumentsWorkItemsRequest, DocumentsWorkItemsResponse>("documents/reporting/work-items",
            (sp, r, ct) => sp.GetRequiredService<DocumentService>().WorkItemsAsync(r.Today, ct));
    }

    public void MapEndpoints(IEndpointRouteBuilder e)
    {
        var g = e.MapApiGroup("/api/documents", "Documents", Policies.Office);
        g.MapGet("/", async (Guid? orderId, Guid? tripId, Guid? legId, DocumentStatus? status, DocumentKind? kind, DocumentService s, CancellationToken ct) =>
            TypedResults.Ok(await s.ListAsync(orderId, tripId, status, kind, ct, legId))).WithName("listDocuments");
        g.MapGet("/order-status/{orderId:guid}", async (Guid orderId, DocumentService s, CancellationToken ct) =>
                TypedResults.Ok((await s.OrderStatusAsync([orderId], ct)).Items[0]))
            .WithName("getOrderDocumentStatus").WithSummary("CMR/POD status per leg of an order");
        g.MapGet("/{id:guid}", async (Guid id, DocumentService s, CancellationToken ct) => TypedResults.Ok(await s.GetAsync(id, ct))).WithName("getDocument");
        g.MapGet("/{id:guid}/content", async (Guid id, DocumentService s, CancellationToken ct) =>
            {
                var (content, type, name) = await s.ContentAsync(id, null, ct);
                return TypedResults.File(content, type, name);
            }).WithName("getDocumentContent").Produces(200, contentType: "application/octet-stream");
        g.MapPost("/", async ([FromForm] UploadDocumentForm form, DocumentService s, CancellationToken ct) =>
            {
                await using var stream = form.File.OpenReadStream();
                var d = await s.UploadAsync(new UploadInput(stream, form.File.FileName, form.File.ContentType, form.File.Length, form.Kind,
                    form.OrderId, form.TripId, form.StopId, form.Note, form.LegId), "office", ct);
                return TypedResults.Created($"/api/documents/{d.Id}", d);
            }).WithName("uploadDocument").WithSummary("Upload a document (CMR, POD, receipt, damage...)").DisableAntiforgery()
            .RequireAuthorization(Policies.DocumentsUpload).WithIdempotency();
        g.MapPost("/{id:guid}/accept", async (Guid id, ReviewDocumentRequest? r, DocumentService s, CancellationToken ct) =>
            TypedResults.Ok(await s.ReviewAsync(id, true, null, r?.Version, ct))).WithName("acceptDocument").RequireAuthorization(Policies.DocumentsReview);
        g.MapPost("/{id:guid}/reject", async (Guid id, RejectDocumentRequest r, DocumentService s, CancellationToken ct) =>
            TypedResults.Ok(await s.ReviewAsync(id, false, r.Reason, r.Version, ct))).WithName("rejectDocument").RequireAuthorization(Policies.DocumentsReview);

        var inv = e.MapApiGroup("/api/invoices", "Invoices", Policies.FinanceRead);
        inv.MapGet("/{invoiceId:guid}/pdf", async (Guid invoiceId, string? language, DocumentService s, CancellationToken ct) =>
            {
                var (content, name) = await s.InvoicePdfAsync(invoiceId, language, ct);
                return TypedResults.File(content, "application/pdf", name);
            }).WithName("getInvoicePdf")
            .WithSummary("Invoice PDF (generated after issuing, in the company's document language; ?language=sr|en renders another language)")
            .Produces(200, contentType: "application/pdf");

        var d = e.MapApiGroup("/api/driver/trips", "Driver", Policies.Driver);
        d.MapPost("/{tripId:guid}/documents", async (Guid tripId, [FromForm] DriverUploadForm form, DocumentService s, CancellationToken ct) =>
            {
                await using var stream = form.File.OpenReadStream();
                return TypedResults.Ok(await s.UploadForDriverAsync(tripId, new UploadInput(stream, form.File.FileName, form.File.ContentType,
                    form.File.Length, form.Kind, null, tripId, form.StopId, form.Note), ct));
            }).WithName("uploadMyTripDocument").WithSummary("Upload a document from the driver app; show it as received only after this returns 200")
            .DisableAntiforgery().WithIdempotency(required: true);
        d.MapGet("/{tripId:guid}/documents", async (Guid tripId, DocumentService s, CancellationToken ct) =>
            TypedResults.Ok(await s.ListForDriverAsync(tripId, ct))).WithName("listMyTripDocuments");
    }
}

public sealed class UploadDocumentForm
{
    public required IFormFile File { get; set; }
    /// <summary>cmr | pod | receipt | damage | incomingInvoice | other</summary>
    public required string Kind { get; set; }
    public Guid? OrderId { get; set; }
    public Guid? TripId { get; set; }
    public Guid? StopId { get; set; }
    /// <summary>Required for CMR/POD when the order has more than one leg.</summary>
    public Guid? LegId { get; set; }
    public string? Note { get; set; }
}

public sealed class DriverUploadForm
{
    public required IFormFile File { get; set; }
    /// <summary>cmr | pod | receipt | damage</summary>
    public required string Kind { get; set; }
    public Guid? StopId { get; set; }
    public string? Note { get; set; }
}
