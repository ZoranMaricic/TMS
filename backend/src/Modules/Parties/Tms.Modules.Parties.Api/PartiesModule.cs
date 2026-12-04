using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Tms.Modules.Parties.Core;
using Tms.Shared.Abstractions.Auth;
using Tms.Shared.Abstractions.Modules;
using Tms.Shared.Infrastructure.Data;
using Tms.Shared.Infrastructure.Tenancy;
using Tms.Shared.Infrastructure.Web;

namespace Tms.Modules.Parties.Api;

public sealed class PartiesModule : IModule
{
    public string Name => "parties";

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<PartiesDbContext>(PartiesDbContext.SchemaName);
        services.AddScoped<PartyService>();
        services.AddScoped<PartnerService>();
        services.AddModuleRequest<CodeUsageRequest, IReadOnlyList<CodeUsageItem>>("parties/catalog/usage",
            (sp, r, ct) => sp.GetRequiredService<PartnerService>().UsageAsync(r.List, ct));
        services.AddScoped<ITenantSeeder, PartiesSeeder>();
        services.AddModuleRequest<PartyLookupRequest, PartyLookupResponse?>("parties/get",
            (sp, req, ct) => sp.GetRequiredService<PartyService>().LookupAsync(req.Id, ct));
        services.AddModuleRequest<SearchRequest, SearchResponse>("parties/search", async (sp, r, ct) =>
            new SearchResponse((await sp.GetRequiredService<PartyService>().ListAsync(r.Query, null, ct)).Take(r.Limit)
                .Select(p => new SearchHit("party", p.Id, p.Name, p.City ?? "")).ToList()));
    }

    public sealed record SearchRequest(string Query, int Limit);
    public sealed record SearchHit(string Type, Guid Id, string Title, string Subtitle);
    public sealed record SearchResponse(IReadOnlyList<SearchHit> Hits);

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        var g = endpoints.MapApiGroup("/api/parties", "Parties", Policies.Office);
        g.MapGet("/", async (string? search, PartyKind? kind, PartyService svc, CancellationToken ct) =>
                TypedResults.Ok(await svc.ListAsync(search, kind, ct)))
            .WithName("listParties");
        g.MapGet("/{id:guid}", async (Guid id, PartyService svc, CancellationToken ct) => TypedResults.Ok(await svc.GetAsync(id, ct)))
            .WithName("getParty");
        g.MapPost("/", async (SavePartyRequest req, PartyService svc, CancellationToken ct) =>
            {
                var p = await svc.CreateAsync(req, ct);
                return TypedResults.Created($"/api/parties/{p.Id}", p);
            })
            .WithName("createParty").RequireAuthorization(Policies.PartiesWrite);
        g.MapPut("/{id:guid}", async (Guid id, SavePartyRequest req, PartyService svc, CancellationToken ct) =>
                TypedResults.Ok(await svc.UpdateAsync(id, req, ct)))
            .WithName("updateParty").RequireAuthorization(Policies.PartiesWrite);
    
        var p = endpoints.MapApiGroup("/api/partners", "Partners", Policies.Office);
        p.MapGet("/", async (string? status, string? search, PartnerService s, CancellationToken ct) => TypedResults.Ok(await s.ListAsync(status, search, ct)))
            .WithName("listPartners").WithSummary("Carriers with 90-day statistics (status = pendingCheck | approved | blocked)");
        p.MapGet("/kpis", async (PartnerService s, CancellationToken ct) => TypedResults.Ok(await s.KpisAsync(ct))).WithName("getPartnerKpis");
        p.MapGet("/{id:guid}", async (Guid id, PartnerService s, CancellationToken ct) => TypedResults.Ok(await s.GetAsync(id, ct))).WithName("getPartner");
        p.MapPost("/invite", async (InvitePartnerRequest r, PartnerService s, CancellationToken ct) =>
            {
                var d = await s.InviteAsync(r, ct);
                return TypedResults.Created($"/api/partners/{d.Partner.Id}", d);
            }).WithName("invitePartner").WithSummary("Add a carrier in pendingCheck with an open request for the required documents")
            .RequireAuthorization(Policies.PartnersManage);
        p.MapPut("/{id:guid}", async (Guid id, UpdatePartnerRequest r, PartnerService s, CancellationToken ct) => TypedResults.Ok(await s.UpdateAsync(id, r, ct)))
            .WithName("updatePartner").RequireAuthorization(Policies.PartnersManage);
        p.MapPost("/{id:guid}/approve", async (Guid id, PartnerService s, CancellationToken ct) => TypedResults.Ok(await s.ApproveAsync(id, ct)))
            .WithName("approvePartner").WithSummary("Requires a valid CMR policy (422 cmr_policy_invalid)").RequireAuthorization(Policies.PartnersManage);
        p.MapPost("/{id:guid}/block", async (Guid id, PartnerReasonRequest r, PartnerService s, CancellationToken ct) => TypedResults.Ok(await s.BlockAsync(id, r, ct)))
            .WithName("blockPartner").RequireAuthorization(Policies.PartnersManage);
        p.MapPost("/{id:guid}/send-to-check", async (Guid id, PartnerReasonRequest r, PartnerService s, CancellationToken ct) =>
                TypedResults.Ok(await s.SendToCheckAsync(id, r, ct)))
            .WithName("sendPartnerToCheck").RequireAuthorization(Policies.PartnersManage);
        p.MapPost("/{id:guid}/documents", async (Guid id, AddCarrierDocumentRequest r, PartnerService s, CancellationToken ct) =>
                TypedResults.Ok(await s.AddDocumentAsync(id, r, ct)))
            .WithName("addPartnerDocument").WithSummary("Record a carrier document with validity (typeCode from the documentTypes list)")
            .RequireAuthorization(Policies.PartnersManage);
        p.MapPost("/{id:guid}/document-requests", async (Guid id, CreateDocumentRequestRequest r, PartnerService s, CancellationToken ct) =>
                TypedResults.Ok(await s.RequestDocumentsAsync(id, r, ct)))
            .WithName("requestPartnerDocuments").RequireAuthorization(Policies.PartnersManage);
        p.MapPost("/{id:guid}/offers", async (Guid id, CreateOfferRequest r, PartnerService s, CancellationToken ct) => TypedResults.Ok(await s.OfferAsync(id, r, ct)))
            .WithName("offerTripToPartner").WithSummary("Offer a trip to an approved carrier (422 carrier_not_approved)").RequireAuthorization(Policies.PartnersManage);
        p.MapPost("/{id:guid}/offers/{offerId:guid}/accept", async (Guid id, Guid offerId, PartnerService s, CancellationToken ct) =>
                TypedResults.Ok(await s.AcceptOfferAsync(id, offerId, ct)))
            .WithName("acceptPartnerOffer").WithSummary("The carrier accepted: assigns the trip to it and closes other open offers")
            .RequireAuthorization(Policies.PartnersManage);
        p.MapPost("/{id:guid}/offers/{offerId:guid}/decline", async (Guid id, Guid offerId, PartnerReasonRequest? r, PartnerService s, CancellationToken ct) =>
                TypedResults.Ok(await s.DeclineOfferAsync(id, offerId, r ?? new(null), ct)))
            .WithName("declinePartnerOffer").RequireAuthorization(Policies.PartnersManage);
    }
}
