using Tms.Modules.Transport.Application;
using Tms.Shared.Abstractions.Kernel;
using Tms.Shared.Abstractions.Messaging;

namespace Tms.Modules.Transport.Infrastructure;

/// <summary>Order history (side panel) gets document and invoice events from other modules via the outbox.</summary>
public sealed class DocumentReviewedHandler(OrderService orders, ITransportDb db) : IEventHandler<DocumentReviewed>
{
    public async Task HandleAsync(DocumentReviewed e, CancellationToken ct)
    {
        orders.Log(e.OrderId, e.TripId, e.Accepted ? "document_accepted" : "document_rejected",
            MessageDto.P(("kind", e.Kind), ("reason", e.Reason)), e.ReviewedBy, "user", e.ReviewedAt);
        await db.SaveChangesAsync(ct);
    }
}

public sealed class DocumentUploadedHandler(OrderService orders, ITransportDb db) : IEventHandler<DocumentUploaded>
{
    public async Task HandleAsync(DocumentUploaded e, CancellationToken ct)
    {
        orders.Log(e.OrderId, e.TripId, "document_uploaded", MessageDto.P(("kind", e.Kind)), e.UploadedBy, e.UploadedVia == "driver" ? "driver" : "user", e.UploadedAt);
        await db.SaveChangesAsync(ct);
    }
}

public sealed class InvoiceIssuedHandler(OrderService orders, ITransportDb db) : IEventHandler<InvoiceIssued>
{
    public async Task HandleAsync(InvoiceIssued e, CancellationToken ct)
    {
        foreach (var orderId in e.OrderIds)
            orders.Log(orderId, null, "invoice_issued", MessageDto.P(("invoiceKind", e.Kind), ("invoice", e.Number), ("total", e.Total), ("currency", e.Currency)),
                e.IssuedBy, "user", e.IssuedAt);
        await db.SaveChangesAsync(ct);
    }
}
