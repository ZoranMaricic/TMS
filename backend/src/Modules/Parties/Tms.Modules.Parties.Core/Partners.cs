using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tms.Shared.Abstractions.Auth;
using Tms.Shared.Abstractions.Exceptions;
using Tms.Shared.Abstractions.Kernel;
using Tms.Shared.Abstractions.Modules;
using Tms.Shared.Infrastructure.Seed;

namespace Tms.Modules.Parties.Core;

// ============================================================================
// Partner network: carrier profile, documents with validity, document requests and trip offers.
// Statistics (trips, on-time, lanes, documents) are computed from completed subcontracted trips of the last 90 days.
// ============================================================================

/// <summary>A carrier document with validity (type = code from the documentTypes list, e.g. D10 CMR policy).</summary>
public sealed class CarrierDocument
{
    public Guid Id { get; set; }
    public Guid PartyId { get; set; }
    public string TypeCode { get; set; } = "";
    public DateOnly? ValidUntil { get; set; }
    /// <summary>Uploaded file in the Documents module (optional).</summary>
    public Guid? DocumentId { get; set; }
    public DateTimeOffset AddedAt { get; set; }
    public string AddedBy { get; set; } = "";
}

public sealed class CarrierDocumentRequest
{
    public Guid Id { get; set; }
    public Guid PartyId { get; set; }
    public List<string> TypeCodes { get; set; } = [];
    public string? Note { get; set; }
    /// <summary>open | fulfilled</summary>
    public string Status { get; set; } = "open";
    public DateTimeOffset RequestedAt { get; set; }
    public string RequestedBy { get; set; } = "";
    public DateTimeOffset? FulfilledAt { get; set; }
}

public sealed class PartnerOffer
{
    public Guid Id { get; set; }
    public Guid PartyId { get; set; }
    public Guid TripId { get; set; }
    public string TripNumber { get; set; } = "";
    public decimal Price { get; set; }
    public string Currency { get; set; } = "EUR";
    public string? Note { get; set; }
    /// <summary>offered | accepted | declined</summary>
    public string Status { get; set; } = "offered";
    public string? DeclineReason { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string CreatedBy { get; set; } = "";
    public DateTimeOffset? DecidedAt { get; set; }
}

internal static class PartnerModel
{
    public static void Configure(ModelBuilder b)
    {
        b.Entity<CarrierDocument>(e =>
        {
            e.ToTable("carrier_documents");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.PartyId);
            e.Property(x => x.TypeCode).HasMaxLength(20);
        });
        b.Entity<CarrierDocumentRequest>(e =>
        {
            e.ToTable("carrier_document_requests");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.PartyId);
            e.Property(x => x.TypeCodes).HasColumnType("text[]");
            e.Property(x => x.Status).HasMaxLength(20);
        });
        b.Entity<PartnerOffer>(e =>
        {
            e.ToTable("partner_offers", t => t.HasCheckConstraint("ck_partner_offers_price", "price > 0"));
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.PartyId);
            e.HasIndex(x => x.TripId);
            e.Property(x => x.Price).HasPrecision(18, 2);
            e.Property(x => x.Currency).HasMaxLength(3);
            e.Property(x => x.Status).HasMaxLength(20);
        });
    }
}

// ---------------- API shapes ----------------
public sealed record LaneDto(string FromCountry, string ToCountry, int Trips, MoneyDto? PriceMin, MoneyDto? PriceMax);
public sealed record CmrPolicyDto(DateOnly? ValidUntil, string? Note, bool ExpiringSoon);
public sealed record PartnerListItemDto(Guid Id, string Name, string? City, string Country, string? ContactName, string? Phone, string? Email,
    string? FleetDescription, string Status, string? StatusNote, int Trips90, decimal? OnTimePercent, decimal? DocumentsPercent, LaneDto? MainLane,
    IReadOnlyList<LaneDto> Lanes, CmrPolicyDto? CmrPolicy, DateOnly? LicenceValidUntil, int? Since, uint Version);
public sealed record RatingItemDto(string Code, decimal? Value);
public sealed record CarrierDocumentDto(Guid? Id, string TypeCode, DateOnly? ValidUntil, string Status, Guid? DocumentId, DateTimeOffset? AddedAt);
public sealed record DocumentRequestDto(Guid Id, IReadOnlyList<string> TypeCodes, string? Note, string Status, DateTimeOffset RequestedAt, string RequestedBy);
public sealed record PartnerTripDto(Guid TripId, string Number, string FromCountry, string ToCountry, DateTimeOffset CompletedAt, bool OnTime, bool? DocumentsComplete);
public sealed record PartnerOfferDto(Guid Id, Guid TripId, string TripNumber, MoneyDto Price, string? Note, string Status, string? DeclineReason,
    DateTimeOffset CreatedAt, string CreatedBy, DateTimeOffset? DecidedAt);
public sealed record PartnerDetailDto(PartnerListItemDto Partner, IReadOnlyList<RatingItemDto> Rating, IReadOnlyList<CarrierDocumentDto> Documents,
    IReadOnlyList<DocumentRequestDto> DocumentRequests, IReadOnlyList<PartnerTripDto> LastTrips, IReadOnlyList<PartnerOfferDto> Offers);
public sealed record PartnerKpisDto(int Approved, int PendingCheck, int Blocked, decimal? AvgOnTimePercent, int CmrExpiring30d, int Trips90);

public sealed record InvitePartnerRequest(string Name, string Country, string? City, string? ContactName, string Email, string? Phone,
    string? FleetDescription, string? TaxId);
public sealed record CmrPolicyInput(DateOnly? ValidUntil, string? Note);
public sealed record UpdatePartnerRequest(string? FleetDescription, string? ContactName, string? Phone, string? Email, CmrPolicyInput? CmrPolicy,
    DateOnly? LicenceValidUntil, uint Version);
public sealed record PartnerReasonRequest(string? Reason);
public sealed record AddCarrierDocumentRequest(string TypeCode, DateOnly? ValidUntil, Guid? DocumentId);
public sealed record CreateDocumentRequestRequest(IReadOnlyList<string> TypeCodes, string? Note);
public sealed record CreateOfferRequest(Guid TripId, MoneyDto Price, string? Note);

// ---------------- Contracts with other modules (local copies) ----------------
public sealed record CarrierStatsRequest(IReadOnlyList<Guid> CarrierIds, DateTimeOffset Since);
public sealed record CarrierTripStat(Guid CarrierId, Guid TripId, string Number, string FromCountry, string ToCountry, DateTimeOffset CompletedAt, bool OnTime);
public sealed record TripDocsRequest(IReadOnlyList<Guid> TripIds);
public sealed record TripDocsItem(Guid TripId, bool HasCmr, bool HasPod);
public sealed record TripAmountsRequest(IReadOnlyList<Guid> TripIds);
public sealed record TripAmountItem(Guid TripId, string Revenue, string Cost, bool CostIsActual, bool SettlementClosed, string Currency);
public sealed record TripInfoRequest(Guid TripId);
public sealed record TripInfoResponse(Guid TripId, string Number, string CarrierType, Guid? SubcontractorId, string? SubcontractorName,
    Guid? DriverId, string? VehicleLabel, IReadOnlyList<Guid> OrderIds, IReadOnlyList<string> OrderNumbers, string Route, bool Completed, DateTimeOffset? CompletedAt);
public sealed record AssignCarrierRequest(Guid TripId, Guid CarrierId);
public sealed record AssignCarrierResponse(Guid TripId, string Number);
public sealed record CodeUsageRequest(string List);
public sealed record CodeUsageItem(string Code, int Count);

public static class Partners
{
    /// <summary>Documents every carrier must keep valid: CMR policy, transport licence, business registration.</summary>
    public static readonly string[] RequiredDocuments = ["D10", "D11", "D12"];
    public const int StatsDays = 90;
    public const int ExpiringDays = 30;

    public static string StatusOf(Party p) => p.CarrierStatus ?? (p.IsBlocked ? "blocked" : "approved");

    public static string DocumentStatus(DateOnly? validUntil, DateOnly today) =>
        validUntil is null ? "valid" : validUntil < today ? "expired" : validUntil <= today.AddDays(ExpiringDays) ? "expiring" : "valid";
}

public sealed class PartnerService(PartiesDbContext db, IModuleClient modules, ICurrentUser user, IClock clock)
{
    private DateOnly Today => DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);

    private sealed record Stats(List<CarrierTripStat> Trips, Dictionary<Guid, bool> Docs, Dictionary<Guid, (decimal Price, string Currency)> Prices);

    private async Task<Stats> StatsAsync(IReadOnlyList<Guid> carrierIds, CancellationToken ct)
    {
        var since = clock.UtcNow.AddDays(-Partners.StatsDays);
        var trips = (await modules.SendAsync<IReadOnlyList<CarrierTripStat>>("transport/carriers/stats", new CarrierStatsRequest(carrierIds, since), ct)).ToList();
        var tripIds = trips.Select(t => t.TripId).ToList();
        var docs = new Dictionary<Guid, bool>();
        var prices = new Dictionary<Guid, (decimal, string)>();
        if (tripIds.Count > 0)
        {
            foreach (var d in await modules.SendAsync<IReadOnlyList<TripDocsItem>>("documents/trips/completeness", new TripDocsRequest(tripIds), ct))
                docs[d.TripId] = d.HasCmr && d.HasPod;
            // Price paid to the carrier: the accepted offer, else the trip cost booked in Finance.
            foreach (var o in await db.Offers.AsNoTracking().Where(o => o.Status == "accepted" && tripIds.Contains(o.TripId)).ToListAsync(ct))
                prices[o.TripId] = (o.Price, o.Currency);
            var missing = tripIds.Where(t => !prices.ContainsKey(t)).ToList();
            if (missing.Count > 0)
                foreach (var a in await modules.SendAsync<IReadOnlyList<TripAmountItem>>("finance/reporting/trip-amounts", new TripAmountsRequest(missing), ct))
                {
                    var cost = decimal.Parse(a.Cost, CultureInfo.InvariantCulture);
                    if (cost > 0) prices[a.TripId] = (cost, a.Currency);
                }
        }
        return new Stats(trips, docs, prices);
    }

    private PartnerListItemDto Item(Party p, Stats s)
    {
        var trips = s.Trips.Where(t => t.CarrierId == p.Id).ToList();
        var lanes = trips.GroupBy(t => (t.FromCountry, t.ToCountry)).Select(g =>
        {
            var priced = g.Where(t => s.Prices.ContainsKey(t.TripId)).Select(t => s.Prices[t.TripId]).ToList();
            var currency = priced.GroupBy(x => x.Currency).OrderByDescending(x => x.Count()).Select(x => x.Key).FirstOrDefault();
            var inCurrency = priced.Where(x => x.Currency == currency).Select(x => x.Price).ToList();
            return new LaneDto(g.Key.FromCountry, g.Key.ToCountry, g.Count(),
                inCurrency.Count > 0 ? MoneyDto.From(inCurrency.Min(), currency!) : null,
                inCurrency.Count > 0 ? MoneyDto.From(inCurrency.Max(), currency!) : null);
        }).OrderByDescending(l => l.Trips).ThenBy(l => l.FromCountry).ThenBy(l => l.ToCountry).ToList();
        decimal? onTime = trips.Count == 0 ? null : Math.Round(100m * trips.Count(t => t.OnTime) / trips.Count);
        var withDocs = trips.Where(t => s.Docs.ContainsKey(t.TripId)).ToList();
        decimal? docs = trips.Count == 0 ? null : Math.Round(100m * trips.Count(t => s.Docs.GetValueOrDefault(t.TripId)) / trips.Count);
        var cmr = p.CmrValidUntil is null && p.CmrNote is null ? null
            : new CmrPolicyDto(p.CmrValidUntil, p.CmrNote, p.CmrValidUntil is { } v && v <= Today.AddDays(Partners.ExpiringDays));
        return new PartnerListItemDto(p.Id, p.Name, p.City, p.Country, p.ContactName, p.Phone, p.Email, p.FleetDescription, Partners.StatusOf(p),
            p.StatusNote ?? (p.IsBlocked ? p.BlockReason : null), trips.Count, onTime, docs, lanes.FirstOrDefault(), lanes, cmr, p.LicenceValidUntil,
            p.PartnerSince, p.Version);
    }

    private IQueryable<Party> Carriers() => db.Parties.AsNoTracking();

    private async Task<List<Party>> CarrierListAsync(CancellationToken ct) =>
        (await Carriers().OrderBy(p => p.Name).ToListAsync(ct)).Where(p => p.Kinds.Contains(PartyKind.Carrier)).ToList();

    public async Task<IReadOnlyList<PartnerListItemDto>> ListAsync(string? status, string? search, CancellationToken ct)
    {
        var parties = await CarrierListAsync(ct);
        if (!string.IsNullOrWhiteSpace(status)) parties = parties.Where(p => Partners.StatusOf(p) == status).ToList();
        var stats = await StatsAsync(parties.Select(p => p.Id).ToList(), ct);
        var items = parties.Select(p => Item(p, stats)).ToList();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var q = search.Trim();
            bool Has(string? x) => x is not null && x.Contains(q, StringComparison.CurrentCultureIgnoreCase);
            items = items.Where(i => Has(i.Name) || Has(i.City) || Has(i.ContactName) || i.Lanes.Any(l => Has(l.FromCountry) || Has(l.ToCountry))).ToList();
        }
        return items;
    }

    public async Task<PartnerKpisDto> KpisAsync(CancellationToken ct)
    {
        var items = await ListAsync(null, null, ct);
        var rated = items.Where(i => i.Status != "blocked" && i.Trips90 > 0).ToList();
        decimal? avg = rated.Sum(i => i.Trips90) == 0 ? null
            : Math.Round(rated.Sum(i => (i.OnTimePercent ?? 0) * i.Trips90) / rated.Sum(i => i.Trips90));
        return new PartnerKpisDto(items.Count(i => i.Status == "approved"), items.Count(i => i.Status == "pendingCheck"), items.Count(i => i.Status == "blocked"),
            avg, items.Count(i => i.Status != "blocked" && i.CmrPolicy?.ExpiringSoon == true), items.Sum(i => i.Trips90));
    }

    private async Task<Party> CarrierAsync(Guid id, CancellationToken ct)
    {
        var p = await db.Parties.SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("partner", id);
        if (!p.Kinds.Contains(PartyKind.Carrier)) throw new ValidationException("not_a_carrier", $"{p.Name} is not a carrier.").P("party", p.Name);
        return p;
    }

    public async Task<PartnerDetailDto> GetAsync(Guid id, CancellationToken ct)
    {
        var p = await CarrierAsync(id, ct);
        var stats = await StatsAsync([id], ct);
        var item = Item(p, stats);
        var docs = await db.CarrierDocuments.AsNoTracking().Where(d => d.PartyId == id).OrderByDescending(d => d.AddedAt).ToListAsync(ct);
        var documents = new List<CarrierDocumentDto>();
        foreach (var type in Partners.RequiredDocuments.Concat(docs.Select(d => d.TypeCode)).Distinct())
        {
            var latest = docs.Where(d => d.TypeCode == type).OrderByDescending(d => d.ValidUntil ?? DateOnly.MaxValue).ThenByDescending(d => d.AddedAt).FirstOrDefault();
            documents.Add(latest is null
                ? new CarrierDocumentDto(null, type, null, "missing", null, null)
                : new CarrierDocumentDto(latest.Id, type, latest.ValidUntil, Partners.DocumentStatus(latest.ValidUntil, Today), latest.DocumentId, latest.AddedAt));
        }
        var requests = await db.DocumentRequests.AsNoTracking().Where(r => r.PartyId == id).OrderByDescending(r => r.RequestedAt).ToListAsync(ct);
        var offers = await db.Offers.AsNoTracking().Where(o => o.PartyId == id).OrderByDescending(o => o.CreatedAt).Take(20).ToListAsync(ct);
        var last = stats.Trips.OrderByDescending(t => t.CompletedAt).Take(10)
            .Select(t => new PartnerTripDto(t.TripId, t.Number, t.FromCountry, t.ToCountry, t.CompletedAt, t.OnTime,
                stats.Docs.TryGetValue(t.TripId, out var d) ? d : null)).ToList();
        var rating = new List<RatingItemDto>
        {
            new("onTime", item.OnTimePercent), new("documents", item.DocumentsPercent), new("trips90", item.Trips90),
            new("validDocuments", Math.Round(100m * documents.Count(d => d.Status is "valid" or "expiring") / Math.Max(documents.Count, 1))),
        };
        return new PartnerDetailDto(item, rating, documents,
            requests.Select(r => new DocumentRequestDto(r.Id, r.TypeCodes, r.Note, r.Status, r.RequestedAt, r.RequestedBy)).ToList(),
            last, offers.Select(ToDto).ToList());
    }

    private static PartnerOfferDto ToDto(PartnerOffer o) => new(o.Id, o.TripId, o.TripNumber, MoneyDto.From(o.Price, o.Currency), o.Note, o.Status,
        o.DeclineReason, o.CreatedAt, o.CreatedBy, o.DecidedAt);

    public async Task<PartnerDetailDto> InviteAsync(InvitePartnerRequest req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Name)) throw new ValidationException("name_required", "Party name is required.");
        if (string.IsNullOrWhiteSpace(req.Email) || !req.Email.Contains('@')) throw new ValidationException("email_required", "Enter the partner's e-mail address.");
        var country = (req.Country ?? "").Trim().ToUpperInvariant();
        if (country.Length != 2) throw new ValidationException("invalid_country", "Use a two-letter country code.").P("country", req.Country);
        var name = req.Name.Trim();
        var all = await db.Parties.AsNoTracking().Where(p => p.Name == name || (req.TaxId != null && p.TaxId == req.TaxId)).ToListAsync(ct);
        if (all.Count > 0) throw new ConflictException("partner_exists", $"{all[0].Name} is already in the address book.").P("party", all[0].Name).With("partyId", all[0].Id);
        var now = clock.UtcNow;
        var p = new Party
        {
            Id = Ids.New(), Name = name, Country = country, City = req.City, Email = req.Email.Trim(), Phone = req.Phone, TaxId = req.TaxId,
            ContactName = req.ContactName, FleetDescription = req.FleetDescription, Kinds = [PartyKind.Carrier, PartyKind.Supplier],
            CarrierStatus = "pendingCheck", PartnerSince = now.Year, CreatedAt = now,
        };
        db.Parties.Add(p);
        db.DocumentRequests.Add(new CarrierDocumentRequest
        {
            Id = Ids.New(), PartyId = p.Id, TypeCodes = [.. Partners.RequiredDocuments], RequestedAt = now, RequestedBy = user.Name,
        });
        await db.SaveChangesAsync(ct);
        return await GetAsync(p.Id, ct);
    }

    public async Task<PartnerDetailDto> UpdateAsync(Guid id, UpdatePartnerRequest req, CancellationToken ct)
    {
        var p = await CarrierAsync(id, ct);
        db.Entry(p).Property(x => x.Version).OriginalValue = req.Version;
        p.FleetDescription = req.FleetDescription; p.ContactName = req.ContactName; p.Phone = req.Phone; p.Email = req.Email;
        if (req.CmrPolicy is { } cmr) { p.CmrValidUntil = cmr.ValidUntil; p.CmrNote = cmr.Note; }
        p.LicenceValidUntil = req.LicenceValidUntil;
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<PartnerDetailDto> ApproveAsync(Guid id, CancellationToken ct)
    {
        var p = await CarrierAsync(id, ct);
        if (Partners.StatusOf(p) == "approved") throw new ConflictException("partner_already_approved", $"{p.Name} is already approved.").P("party", p.Name);
        // A carrier is approved only with a valid CMR insurance policy.
        if (p.CmrValidUntil is null || p.CmrValidUntil < Today)
            throw new ValidationException("cmr_policy_invalid", $"{p.Name} has no valid CMR policy.").P("party", p.Name)
                .P("validUntil", p.CmrValidUntil?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        p.CarrierStatus = "approved"; p.StatusNote = null; p.IsBlocked = false; p.BlockReason = null;
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<PartnerDetailDto> BlockAsync(Guid id, PartnerReasonRequest req, CancellationToken ct)
    {
        var p = await CarrierAsync(id, ct);
        if (string.IsNullOrWhiteSpace(req.Reason)) throw new ValidationException("reason_required", "Enter the reason.");
        p.CarrierStatus = "blocked"; p.StatusNote = req.Reason; p.IsBlocked = true; p.BlockReason = req.Reason;
        // Open offers lapse.
        foreach (var o in await db.Offers.Where(o => o.PartyId == id && o.Status == "offered").ToListAsync(ct))
        {
            o.Status = "declined"; o.DeclineReason = "partner_blocked"; o.DecidedAt = clock.UtcNow;
        }
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<PartnerDetailDto> SendToCheckAsync(Guid id, PartnerReasonRequest req, CancellationToken ct)
    {
        var p = await CarrierAsync(id, ct);
        if (string.IsNullOrWhiteSpace(req.Reason)) throw new ValidationException("reason_required", "Enter the reason.");
        p.CarrierStatus = "pendingCheck"; p.StatusNote = req.Reason; p.IsBlocked = false; p.BlockReason = null;
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<PartnerDetailDto> AddDocumentAsync(Guid id, AddCarrierDocumentRequest req, CancellationToken ct)
    {
        var p = await CarrierAsync(id, ct);
        await CatalogCheck.EnsureOfferedAsync(modules, "documentTypes", req.TypeCode, ct);
        if (string.IsNullOrWhiteSpace(req.TypeCode)) throw new ValidationException("type_required", "Choose the document type.");
        db.CarrierDocuments.Add(new CarrierDocument
        {
            Id = Ids.New(), PartyId = id, TypeCode = req.TypeCode, ValidUntil = req.ValidUntil, DocumentId = req.DocumentId,
            AddedAt = clock.UtcNow, AddedBy = user.Name,
        });
        // The profile shows the CMR policy and licence validity directly.
        if (req.TypeCode == "D10") p.CmrValidUntil = req.ValidUntil;
        if (req.TypeCode == "D11") p.LicenceValidUntil = req.ValidUntil;
        // Requests are fulfilled once every requested type has been received.
        var have = (await db.CarrierDocuments.Where(d => d.PartyId == id).Select(d => d.TypeCode).ToListAsync(ct)).Append(req.TypeCode).ToHashSet();
        foreach (var r in await db.DocumentRequests.Where(r => r.PartyId == id && r.Status == "open").ToListAsync(ct))
            if (r.TypeCodes.All(have.Contains)) { r.Status = "fulfilled"; r.FulfilledAt = clock.UtcNow; }
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<DocumentRequestDto> RequestDocumentsAsync(Guid id, CreateDocumentRequestRequest req, CancellationToken ct)
    {
        await CarrierAsync(id, ct);
        if (req.TypeCodes is null || req.TypeCodes.Count == 0) throw new ValidationException("type_required", "Choose at least one document type.");
        foreach (var t in req.TypeCodes.Distinct()) await CatalogCheck.EnsureOfferedAsync(modules, "documentTypes", t, ct);
        var r = new CarrierDocumentRequest
        {
            Id = Ids.New(), PartyId = id, TypeCodes = req.TypeCodes.Distinct().ToList(), Note = req.Note, RequestedAt = clock.UtcNow, RequestedBy = user.Name,
        };
        db.DocumentRequests.Add(r);
        await db.SaveChangesAsync(ct);
        return new DocumentRequestDto(r.Id, r.TypeCodes, r.Note, r.Status, r.RequestedAt, r.RequestedBy);
    }

    public async Task<PartnerOfferDto> OfferAsync(Guid id, CreateOfferRequest req, CancellationToken ct)
    {
        var p = await CarrierAsync(id, ct);
        if (Partners.StatusOf(p) != "approved")
            throw new ValidationException("carrier_not_approved", $"{p.Name} is not an approved partner.").P("party", p.Name).P("status", Partners.StatusOf(p));
        var money = req.Price.ToMoney();
        if (money.Amount <= 0) throw new ValidationException("invalid_amount", "The price must be greater than zero.");
        var trip = await modules.SendAsync<TripInfoResponse?>("transport/trips/info", new TripInfoRequest(req.TripId), ct)
                   ?? throw new NotFoundException("trip", req.TripId);
        if (trip.Completed) throw new ConflictException("trip_completed", $"Trip {trip.Number} is completed.").P("trip", trip.Number);
        if (await db.Offers.AnyAsync(o => o.PartyId == id && o.TripId == req.TripId && o.Status == "offered", ct))
            throw new ConflictException("offer_exists", $"{p.Name} already has an open offer for trip {trip.Number}.").P("party", p.Name).P("trip", trip.Number);
        var o = new PartnerOffer
        {
            Id = Ids.New(), PartyId = id, TripId = trip.TripId, TripNumber = trip.Number, Price = money.Amount, Currency = money.Currency,
            Note = req.Note, CreatedAt = clock.UtcNow, CreatedBy = user.Name,
        };
        db.Offers.Add(o);
        await db.SaveChangesAsync(ct);
        return ToDto(o);
    }

    public async Task<PartnerOfferDto> AcceptOfferAsync(Guid id, Guid offerId, CancellationToken ct)
    {
        var p = await CarrierAsync(id, ct);
        var o = await db.Offers.SingleOrDefaultAsync(x => x.Id == offerId && x.PartyId == id, ct) ?? throw new NotFoundException("offer", offerId);
        if (o.Status != "offered") throw new ConflictException("offer_closed", $"The offer is already {o.Status}.").P("status", o.Status);
        if (Partners.StatusOf(p) != "approved")
            throw new ValidationException("carrier_not_approved", $"{p.Name} is not an approved partner.").P("party", p.Name).P("status", Partners.StatusOf(p));
        await modules.SendAsync<AssignCarrierResponse>("transport/trips/assign-carrier", new AssignCarrierRequest(o.TripId, id), ct);
        var now = clock.UtcNow;
        o.Status = "accepted"; o.DecidedAt = now;
        foreach (var other in await db.Offers.Where(x => x.TripId == o.TripId && x.Id != o.Id && x.Status == "offered").ToListAsync(ct))
        {
            other.Status = "declined"; other.DeclineReason = "offer_superseded"; other.DecidedAt = now;
        }
        await db.SaveChangesAsync(ct);
        return ToDto(o);
    }

    public async Task<PartnerOfferDto> DeclineOfferAsync(Guid id, Guid offerId, PartnerReasonRequest req, CancellationToken ct)
    {
        await CarrierAsync(id, ct);
        var o = await db.Offers.SingleOrDefaultAsync(x => x.Id == offerId && x.PartyId == id, ct) ?? throw new NotFoundException("offer", offerId);
        if (o.Status != "offered") throw new ConflictException("offer_closed", $"The offer is already {o.Status}.").P("status", o.Status);
        o.Status = "declined"; o.DeclineReason = req.Reason; o.DecidedAt = clock.UtcNow;
        await db.SaveChangesAsync(ct);
        return ToDto(o);
    }

    public async Task<IReadOnlyList<CodeUsageItem>> UsageAsync(string list, CancellationToken ct) =>
        list != "documentTypes" ? []
            : (await db.CarrierDocuments.AsNoTracking().GroupBy(d => d.TypeCode).Select(g => new { g.Key, N = g.Count() }).ToListAsync(ct))
                .Select(x => new CodeUsageItem(x.Key, x.N)).ToList();
}

/// <summary>Demo carriers (design "Mreža partnera"), their documents, requests and the accepted offers that carry lane prices.</summary>
public static class PartnersSeed
{
    public static async Task SeedAsync(PartiesDbContext db, CancellationToken ct)
    {
        var created = Demo.Local(Demo.Today.AddDays(-120), 9);
        foreach (var c in Demo.Carriers)
        {
            db.Parties.Add(new Party
            {
                Id = c.Id, Name = c.Name, Country = c.Country, City = c.City, ContactName = c.Contact, Phone = c.Phone, Email = c.Email,
                FleetDescription = c.Fleet, TaxId = c.TaxId, Kinds = [PartyKind.Carrier, PartyKind.Supplier], CarrierStatus = c.Status,
                StatusNote = c.StatusNote, IsBlocked = c.Status == "blocked", BlockReason = c.Status == "blocked" ? c.StatusNote : null,
                CmrValidUntil = c.CmrValidUntil, LicenceValidUntil = c.LicenceValidUntil, PartnerSince = c.Since, CreatedAt = created,
                PaymentTermsDays = 45,
            });
            void Doc(string type, DateOnly? until) => db.CarrierDocuments.Add(new CarrierDocument
            {
                Id = Ids.New(), PartyId = c.Id, TypeCode = type, ValidUntil = until, AddedAt = created, AddedBy = "Ana Marković",
            });
            Doc("D10", c.CmrValidUntil);
            Doc("D11", c.LicenceValidUntil);
            if (c.Id != Demo.CarrierSava) Doc("D12", null);
        }
        db.DocumentRequests.Add(new CarrierDocumentRequest
        {
            Id = Ids.New(), PartyId = Demo.CarrierSava, TypeCodes = ["D12"], Note = "Potvrda o registraciji za ATP hladnjače.",
            RequestedAt = Demo.Local(Demo.Today.AddDays(-6), 10), RequestedBy = "Ana Marković",
        });
        db.DocumentRequests.Add(new CarrierDocumentRequest
        {
            Id = Ids.New(), PartyId = Demo.CarrierDunav, TypeCodes = ["D10"], Note = "CMR polisa ističe — pošaljite obnovljenu.",
            RequestedAt = Demo.Local(Demo.Today.AddDays(-2), 11), RequestedBy = "Ana Marković",
        });
        foreach (var t in Demo.CarrierTrips)
            db.Offers.Add(new PartnerOffer
            {
                Id = Ids.New(), PartyId = t.CarrierId, TripId = t.TripId, TripNumber = t.Number, Price = t.Price, Currency = t.Lane.Currency,
                Status = "accepted", CreatedAt = t.LoadFrom.AddDays(-2), CreatedBy = "Ana Marković", DecidedAt = t.LoadFrom.AddDays(-2).AddHours(3),
            });
        await db.SaveChangesAsync(ct);
    }
}
