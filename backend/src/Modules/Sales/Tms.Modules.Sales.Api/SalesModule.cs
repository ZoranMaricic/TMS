using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Tms.Modules.Sales.Core;
using Tms.Shared.Abstractions.Auth;
using Tms.Shared.Abstractions.Modules;
using Tms.Shared.Infrastructure.Data;
using Tms.Shared.Infrastructure.Tenancy;
using Tms.Shared.Infrastructure.Web;

namespace Tms.Modules.Sales.Api;

public sealed class SalesModule : IModule
{
    public string Name => "sales";

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<SalesDbContext>(SalesDbContext.SchemaName);
        services.AddScoped<SalesService>();
        services.AddScoped<ITenantSeeder, SalesSeeder>();
    }

    public void MapEndpoints(IEndpointRouteBuilder e)
    {
        var inq = e.MapApiGroup("/api/inquiries", "Sales", Policies.Office);
        inq.MapGet("/", async (InquiryStatus? status, SalesService s, CancellationToken ct) => TypedResults.Ok(await s.InquiriesAsync(status, ct)))
            .WithName("listInquiries");
        inq.MapGet("/{id:guid}", async (Guid id, SalesService s, CancellationToken ct) => TypedResults.Ok(await s.InquiryAsync(id, ct)))
            .WithName("getInquiry");
        inq.MapPost("/", async (SaveInquiryRequest r, SalesService s, CancellationToken ct) =>
            {
                var i = await s.SaveInquiryAsync(null, r, ct);
                return TypedResults.Created($"/api/inquiries/{i.Id}", i);
            }).WithName("createInquiry").RequireAuthorization(Policies.SalesWrite);
        inq.MapPut("/{id:guid}", async (Guid id, SaveInquiryRequest r, SalesService s, CancellationToken ct) => TypedResults.Ok(await s.SaveInquiryAsync(id, r, ct)))
            .WithName("updateInquiry").RequireAuthorization(Policies.SalesWrite);

        var q = e.MapApiGroup("/api/quotes", "Sales", Policies.Office);
        q.MapGet("/", async (Guid? inquiryId, SalesService s, CancellationToken ct) => TypedResults.Ok(await s.QuotesAsync(inquiryId, ct)))
            .WithName("listQuotes");
        q.MapGet("/{id:guid}", async (Guid id, SalesService s, CancellationToken ct) => TypedResults.Ok(await s.QuoteAsync(id, ct)))
            .WithName("getQuote").WithSummary("Quote with all versions (each version is a locked snapshot once accepted or rejected)");
        q.MapPost("/", async (CreateQuoteRequest r, SalesService s, CancellationToken ct) =>
            {
                var x = await s.CreateQuoteAsync(r, ct);
                return TypedResults.Created($"/api/quotes/{x.Id}", x);
            }).WithName("createQuote").RequireAuthorization(Policies.SalesWrite);
        q.MapPost("/{id:guid}/versions", async (Guid id, SaveQuoteVersionRequest? r, SalesService s, CancellationToken ct) => TypedResults.Ok(await s.NewVersionAsync(id, r, ct)))
            .WithName("createQuoteVersion").WithSummary("Create a new version (copy of the latest when the body is empty)").RequireAuthorization(Policies.SalesWrite);
        q.MapPut("/{id:guid}/versions/{versionNo:int}", async (Guid id, int versionNo, SaveQuoteVersionRequest r, SalesService s, CancellationToken ct) =>
            TypedResults.Ok(await s.UpdateVersionAsync(id, versionNo, r, ct))).WithName("updateQuoteVersion").RequireAuthorization(Policies.SalesWrite);
        q.MapPost("/{id:guid}/versions/{versionNo:int}/send", async (Guid id, int versionNo, SalesService s, CancellationToken ct) =>
            TypedResults.Ok(await s.SendVersionAsync(id, versionNo, ct))).WithName("sendQuoteVersion").RequireAuthorization(Policies.SalesWrite);
        q.MapPost("/{id:guid}/versions/{versionNo:int}/accept", async (Guid id, int versionNo, SalesService s, CancellationToken ct) =>
            TypedResults.Ok(await s.AcceptVersionAsync(id, versionNo, ct))).WithName("acceptQuoteVersion").RequireAuthorization(Policies.SalesWrite);
        q.MapPost("/{id:guid}/versions/{versionNo:int}/reject", async (Guid id, int versionNo, RejectQuoteVersionRequest r, SalesService s, CancellationToken ct) =>
            TypedResults.Ok(await s.RejectVersionAsync(id, versionNo, r.Reason, ct))).WithName("rejectQuoteVersion").RequireAuthorization(Policies.SalesWrite);
        q.MapPost("/{id:guid}/versions/{versionNo:int}/create-order", async (Guid id, int versionNo, SalesService s, CancellationToken ct) =>
            TypedResults.Ok(await s.CreateOrderAsync(id, versionNo, ct)))
            .WithName("createOrderFromQuote").WithSummary("Create an order from the accepted quote version").RequireAuthorization(Policies.SalesWrite).WithIdempotency();
    }
}
