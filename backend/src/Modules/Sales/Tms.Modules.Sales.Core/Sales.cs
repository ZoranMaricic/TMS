using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tms.Shared.Abstractions.Auth;
using Tms.Shared.Abstractions.Data;
using Tms.Shared.Abstractions.Exceptions;
using Tms.Shared.Abstractions.Kernel;
using Tms.Shared.Abstractions.Modules;
using Tms.Shared.Infrastructure.Data;
using Tms.Shared.Infrastructure.Tenancy;
using static Tms.Shared.Infrastructure.Seed.Demo;

namespace Tms.Modules.Sales.Core;

public enum InquiryStatus { Open, Quoted, Won, Lost }
public enum QuoteStatus { Draft, Sent, Accepted, Rejected }
public enum QuoteVersionStatus { Draft, Sent, Accepted, Rejected }

public sealed record Place(string? Name, string? Address, string City, string Country);

public sealed class Inquiry
{
    public Guid Id { get; set; }
    public string Number { get; set; } = "";
    public InquiryStatus Status { get; set; }
    public Guid ClientId { get; set; }
    public string ClientName { get; set; } = "";
    public DateTimeOffset ReceivedAt { get; set; }
    public Guid SalespersonId { get; set; }
    public string SalespersonName { get; set; } = "";
    public Place? Origin { get; set; }
    public Place? Destination { get; set; }
    public string? CargoDescription { get; set; }
    public int? Pallets { get; set; }
    public decimal? MassKg { get; set; }
    public DateTimeOffset? LoadingFrom { get; set; }
    public DateTimeOffset? LoadingTo { get; set; }
    public DateTimeOffset? UnloadingBy { get; set; }
    public string? SpecialRequirements { get; set; }
    public string? ClientNote { get; set; }
    public uint Version { get; set; }
}

public sealed class Quote
{
    public Guid Id { get; set; }
    public string Number { get; set; } = "";
    public Guid? InquiryId { get; set; }
    public Guid ClientId { get; set; }
    public string ClientName { get; set; } = "";
    public QuoteStatus Status { get; set; }
    public Guid? OrderId { get; set; }
    public string? OrderNumber { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public uint Version { get; set; }
    public List<QuoteVersion> Versions { get; set; } = [];

    public QuoteVersion VersionNo(int no) => Versions.SingleOrDefault(v => v.VersionNo == no) ?? throw new NotFoundException("quoteVersion", no);
}

public sealed class QuoteVersion
{
    public Guid Id { get; set; }
    public Guid QuoteId { get; set; }
    public int VersionNo { get; set; }
    public QuoteVersionStatus Status { get; set; }
    public string Currency { get; set; } = "EUR";
    public DateOnly? ValidUntil { get; set; }
    public decimal? AdvancePercent { get; set; }
    public string? Note { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? SentAt { get; set; }
    public DateTimeOffset? AcceptedAt { get; set; }
    public DateTimeOffset? RejectedAt { get; set; }
    public string? RejectionReason { get; set; }
    /// <summary>Set when the version was rejected automatically because another version was accepted.</summary>
    public int? SupersededByVersion { get; set; }
    public List<QuoteLine> Lines { get; set; } = [];

    public bool Locked => Status is QuoteVersionStatus.Accepted or QuoteVersionStatus.Rejected;
    public decimal Total => Lines.Sum(l => l.Amount);
}

public sealed class QuoteLine
{
    public Guid Id { get; set; }
    public Guid VersionId { get; set; }
    public int Sort { get; set; }
    public string Description { get; set; } = "";
    public decimal Quantity { get; set; } = 1;
    public string Unit { get; set; } = "pcs";
    public decimal Amount { get; set; }
}

public sealed class SalesDbContext(DbContextOptions<SalesDbContext> options, TenantDbSession? session = null)
    : ModuleDbContext(options, session)
{
    public const string SchemaName = "sales";
    public override string Schema => SchemaName;
    public DbSet<Inquiry> Inquiries => Set<Inquiry>();
    public DbSet<Quote> Quotes => Set<Quote>();

    protected override void ConfigureConventions(ModelConfigurationBuilder b)
    {
        base.ConfigureConventions(b);
        b.Properties<InquiryStatus>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<QuoteStatus>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<QuoteVersionStatus>().HaveConversion<string>().HaveMaxLength(20);
    }

    protected override void ConfigureModel(ModelBuilder b)
    {
        NumberSeriesRow.Configure(b);
        b.Entity<Inquiry>(e =>
        {
            e.ToTable("inquiries");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.Number).IsUnique();
            e.OwnsOne(x => x.Origin);
            e.OwnsOne(x => x.Destination);
            e.Property(x => x.MassKg).HasPrecision(18, 3);
            e.Property(x => x.Version).IsRowVersion();
        });
        b.Entity<Quote>(e =>
        {
            e.ToTable("quotes");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.Number).IsUnique();
            e.HasMany(x => x.Versions).WithOne().HasForeignKey(x => x.QuoteId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Version).IsRowVersion();
        });
        b.Entity<QuoteVersion>(e =>
        {
            e.ToTable("quote_versions");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.QuoteId, x.VersionNo }).IsUnique();
            // Only one accepted version per quote.
            e.HasIndex(x => x.QuoteId).IsUnique().HasFilter("status = 'Accepted'").HasDatabaseName("ux_quote_versions_accepted");
            e.Property(x => x.AdvancePercent).HasPrecision(5, 2);
            e.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.VersionId).OnDelete(DeleteBehavior.Cascade);
            e.Ignore(x => x.Locked);
            e.Ignore(x => x.Total);
        });
        b.Entity<QuoteLine>(e =>
        {
            e.ToTable("quote_lines");
            e.HasKey(x => x.Id);
            e.Property(x => x.Quantity).HasPrecision(18, 3);
        });
    }
}

public sealed class SalesDesignTimeFactory() : ModuleDesignTimeFactory<SalesDbContext>(SalesDbContext.SchemaName, o => new SalesDbContext(o));

// ---------------- DTOs ----------------
public sealed record PlaceDto(string? Name, string? Address, string City, string Country);
public sealed record InquiryDto(Guid Id, string Number, InquiryStatus Status, Guid ClientId, string ClientName, DateTimeOffset ReceivedAt,
    Guid SalespersonId, string SalespersonName, PlaceDto? Origin, PlaceDto? Destination, string? CargoDescription, int? Pallets, decimal? MassKg,
    DateTimeOffset? LoadingFrom, DateTimeOffset? LoadingTo, DateTimeOffset? UnloadingBy, string? SpecialRequirements, string? ClientNote,
    IReadOnlyList<QuoteSummaryDto> Quotes, uint Version);
public sealed record SaveInquiryRequest(Guid ClientId, DateTimeOffset? ReceivedAt, PlaceDto? Origin, PlaceDto? Destination, string? CargoDescription,
    int? Pallets, decimal? MassKg, DateTimeOffset? LoadingFrom, DateTimeOffset? LoadingTo, DateTimeOffset? UnloadingBy,
    string? SpecialRequirements, string? ClientNote, InquiryStatus? Status, uint? Version);
public sealed record QuoteLineDto(Guid Id, string Description, decimal Quantity, string Unit, MoneyDto Amount);
public sealed record QuoteLineInput(string Description, decimal Quantity, string? Unit, string Amount);
public sealed record QuoteVersionDto(int VersionNo, QuoteVersionStatus Status, bool Locked, string Currency, DateOnly? ValidUntil,
    decimal? AdvancePercent, string? Note, IReadOnlyList<QuoteLineDto> Lines, MoneyDto Total, DateTimeOffset CreatedAt,
    DateTimeOffset? SentAt, DateTimeOffset? AcceptedAt, DateTimeOffset? RejectedAt, string? RejectionReason, int? SupersededByVersion);
public sealed record QuoteSummaryDto(Guid Id, string Number, QuoteStatus Status, int LatestVersion, int? AcceptedVersion, MoneyDto? AcceptedTotal, string? OrderNumber);
public sealed record QuoteDto(Guid Id, string Number, Guid? InquiryId, string? InquiryNumber, Guid ClientId, string ClientName, QuoteStatus Status,
    Guid? OrderId, string? OrderNumber, IReadOnlyList<QuoteVersionDto> Versions, DateTimeOffset CreatedAt, uint Version);
public sealed record CreateQuoteRequest(Guid? InquiryId, Guid ClientId, string? Currency, DateOnly? ValidUntil, decimal? AdvancePercent,
    string? Note, IReadOnlyList<QuoteLineInput> Lines);
public sealed record SaveQuoteVersionRequest(string? Currency, DateOnly? ValidUntil, decimal? AdvancePercent, string? Note, IReadOnlyList<QuoteLineInput> Lines);
public sealed record RejectQuoteVersionRequest(string? Reason);
public sealed record CreateOrderFromQuoteResult(Guid OrderId, string OrderNumber);

// ---------------- Local contract copies ----------------
public sealed record PartyLookupRequest(Guid Id);
public sealed record PartyLookupResponse(Guid Id, string Name, bool IsBlocked, IReadOnlyList<string> Kinds);
public sealed record CreateOrderFromQuoteRequest(Guid QuoteId, string QuoteNumber, int QuoteVersion, Guid ClientId, string Currency,
    IReadOnlyList<QuoteLineContract> Lines, string? CargoDescription, int? Pallets, decimal? MassKg,
    LocationContract? Pickup, DateTimeOffset? PickupFrom, DateTimeOffset? PickupTo,
    LocationContract? Delivery, DateTimeOffset? DeliveryTo, string? Notes, Guid CreatedById, string CreatedByName, string? Team);
public sealed record QuoteLineContract(string Description, decimal Quantity, string Unit, decimal Amount);
public sealed record LocationContract(string? Name, string? Address, string City, string Country);
public sealed record CreateOrderFromQuoteResponse(Guid OrderId, string Number);

public sealed class SalesService(SalesDbContext db, IModuleClient modules, ICurrentUser user, IClock clock, IUnitOfWork uow)
{
    private IQueryable<Quote> Quotes => db.Quotes.Include(q => q.Versions).ThenInclude(v => v.Lines);

    private static PlaceDto? Dto(Place? p) => p is null ? null : new(p.Name, p.Address, p.City, p.Country);
    private static Place? FromDto(PlaceDto? p) => p is null || string.IsNullOrWhiteSpace(p.City) ? null : new(p.Name, p.Address, p.City, string.IsNullOrWhiteSpace(p.Country) ? "RS" : p.Country);

    private static QuoteSummaryDto Summary(Quote q)
    {
        var acc = q.Versions.SingleOrDefault(v => v.Status == QuoteVersionStatus.Accepted);
        return new(q.Id, q.Number, q.Status, q.Versions.Count == 0 ? 0 : q.Versions.Max(v => v.VersionNo), acc?.VersionNo,
            acc is null ? null : MoneyDto.From(acc.Total, acc.Currency), q.OrderNumber);
    }

    private async Task<InquiryDto> InquiryDtoAsync(Inquiry i, CancellationToken ct)
    {
        var quotes = await Quotes.AsNoTracking().Where(q => q.InquiryId == i.Id).ToListAsync(ct);
        return new(i.Id, i.Number, i.Status, i.ClientId, i.ClientName, i.ReceivedAt, i.SalespersonId, i.SalespersonName, Dto(i.Origin), Dto(i.Destination),
            i.CargoDescription, i.Pallets, i.MassKg, i.LoadingFrom, i.LoadingTo, i.UnloadingBy, i.SpecialRequirements, i.ClientNote,
            quotes.Select(Summary).ToList(), i.Version);
    }

    private async Task<QuoteDto> QuoteDtoAsync(Quote q, CancellationToken ct)
    {
        var inquiryNumber = q.InquiryId is { } iid ? await db.Inquiries.Where(i => i.Id == iid).Select(i => i.Number).SingleOrDefaultAsync(ct) : null;
        return new(q.Id, q.Number, q.InquiryId, inquiryNumber, q.ClientId, q.ClientName, q.Status, q.OrderId, q.OrderNumber,
            q.Versions.OrderBy(v => v.VersionNo).Select(v => new QuoteVersionDto(v.VersionNo, v.Status, v.Locked, v.Currency, v.ValidUntil,
                v.AdvancePercent, v.Note, v.Lines.OrderBy(l => l.Sort).Select(l => new QuoteLineDto(l.Id, l.Description, l.Quantity, l.Unit,
                    MoneyDto.From(l.Amount, v.Currency))).ToList(), MoneyDto.From(v.Total, v.Currency), v.CreatedAt, v.SentAt, v.AcceptedAt,
                v.RejectedAt, v.RejectionReason, v.SupersededByVersion)).ToList(), q.CreatedAt, q.Version);
    }

    private async Task<PartyLookupResponse> ClientAsync(Guid id, CancellationToken ct)
    {
        var p = await modules.SendAsync<PartyLookupResponse?>("parties/get", new PartyLookupRequest(id), ct)
                ?? throw new ValidationException("client_not_found", "The client does not exist.");
        if (p.IsBlocked) throw new ValidationException("client_blocked", $"Client {p.Name} is blocked.").P("client", p.Name);
        return p;
    }

    // ---- Inquiries ----
    public async Task<IReadOnlyList<InquiryDto>> InquiriesAsync(InquiryStatus? status, CancellationToken ct)
    {
        var list = await db.Inquiries.AsNoTracking().Where(i => status == null || i.Status == status).OrderByDescending(i => i.Number).Take(200).ToListAsync(ct);
        var result = new List<InquiryDto>();
        foreach (var i in list) result.Add(await InquiryDtoAsync(i, ct));
        return result;
    }

    public async Task<InquiryDto> InquiryAsync(Guid id, CancellationToken ct) =>
        await InquiryDtoAsync(await db.Inquiries.AsNoTracking().SingleOrDefaultAsync(i => i.Id == id, ct) ?? throw new NotFoundException("inquiry", id), ct);

    public async Task<InquiryDto> SaveInquiryAsync(Guid? id, SaveInquiryRequest r, CancellationToken ct, Guid? newId = null, string? number = null)
    {
        var resultId = await uow.ExecuteAsync(async () =>
        {
            var client = await ClientAsync(r.ClientId, ct);
            Inquiry i;
            if (id is null)
            {
                var now = clock.UtcNow;
                i = new Inquiry
                {
                    Id = newId ?? Ids.New(), Status = InquiryStatus.Open, ReceivedAt = r.ReceivedAt ?? now,
                    Number = number ?? $"U-{await NumberSeries.NextAsync(db, "U", 0, ct):D4}",
                    SalespersonId = user.Id, SalespersonName = user.Name,
                };
                db.Inquiries.Add(i);
            }
            else
            {
                i = await db.Inquiries.FindAsync([id.Value], ct) ?? throw new NotFoundException("inquiry", id);
                if (r.Version is { } v) db.Entry(i).Property(x => x.Version).OriginalValue = v;
                if (r.Status is { } s) i.Status = s;
            }
            i.ClientId = client.Id; i.ClientName = client.Name; i.Origin = FromDto(r.Origin); i.Destination = FromDto(r.Destination);
            i.CargoDescription = r.CargoDescription; i.Pallets = r.Pallets; i.MassKg = r.MassKg; i.LoadingFrom = r.LoadingFrom; i.LoadingTo = r.LoadingTo;
            i.UnloadingBy = r.UnloadingBy; i.SpecialRequirements = r.SpecialRequirements; i.ClientNote = r.ClientNote;
            await db.SaveChangesAsync(ct);
            return i.Id;
        }, ct);
        return await InquiryAsync(resultId, ct);
    }

    // ---- Quotes ----
    public async Task<IReadOnlyList<QuoteSummaryDto>> QuotesAsync(Guid? inquiryId, CancellationToken ct) =>
        (await Quotes.AsNoTracking().Where(q => inquiryId == null || q.InquiryId == inquiryId).OrderByDescending(q => q.Number).Take(200).ToListAsync(ct))
        .Select(Summary).ToList();

    public async Task<QuoteDto> QuoteAsync(Guid id, CancellationToken ct) =>
        await QuoteDtoAsync(await Quotes.AsNoTracking().SingleOrDefaultAsync(q => q.Id == id, ct) ?? throw new NotFoundException("quote", id), ct);

    private async Task<Quote> LoadAsync(Guid id, CancellationToken ct) =>
        await Quotes.SingleOrDefaultAsync(q => q.Id == id, ct) ?? throw new NotFoundException("quote", id);

    public async Task<QuoteDto> CreateQuoteAsync(CreateQuoteRequest r, CancellationToken ct, Guid? newId = null, string? number = null)
    {
        var id = await uow.ExecuteAsync(async () =>
        {
            var client = await ClientAsync(r.ClientId, ct);
            var now = clock.UtcNow;
            var q = new Quote
            {
                Id = newId ?? Ids.New(), Number = number ?? $"P-{await NumberSeries.NextAsync(db, "P", 0, ct):D4}", InquiryId = r.InquiryId,
                ClientId = client.Id, ClientName = client.Name, Status = QuoteStatus.Draft, CreatedAt = now,
            };
            var v = new QuoteVersion { Id = Ids.New(), QuoteId = q.Id, VersionNo = 1, Status = QuoteVersionStatus.Draft, CreatedAt = now };
            Apply(v, r.Currency, r.ValidUntil, r.AdvancePercent, r.Note, r.Lines);
            q.Versions.Add(v);
            db.Quotes.Add(q);
            if (r.InquiryId is { } iid && await db.Inquiries.FindAsync([iid], ct) is { } inquiry && inquiry.Status == InquiryStatus.Open)
                inquiry.Status = InquiryStatus.Quoted;
            await db.SaveChangesAsync(ct);
            return q.Id;
        }, ct);
        return await QuoteAsync(id, ct);
    }

    /// <summary>New version = copy of the latest; earlier versions stay untouched.</summary>
    public async Task<QuoteDto> NewVersionAsync(Guid quoteId, SaveQuoteVersionRequest? r, CancellationToken ct)
    {
        var q = await LoadAsync(quoteId, ct);
        if (q.OrderId is not null) throw new ConflictException("quote_has_order", $"Order {q.OrderNumber} was already created from this quote.").P("order", q.OrderNumber);
        if (q.Versions.Any(v => v.Status == QuoteVersionStatus.Draft))
            throw new ConflictException("draft_exists", "A draft version already exists; edit it instead.");
        var latest = q.Versions.OrderBy(v => v.VersionNo).Last();
        var v = new QuoteVersion { Id = Ids.New(), QuoteId = q.Id, VersionNo = latest.VersionNo + 1, Status = QuoteVersionStatus.Draft, CreatedAt = clock.UtcNow };
        if (r is null)
        {
            v.Currency = latest.Currency; v.ValidUntil = latest.ValidUntil; v.AdvancePercent = latest.AdvancePercent; v.Note = latest.Note;
            v.Lines = latest.Lines.Select(l => new QuoteLine { Id = Ids.New(), VersionId = v.Id, Sort = l.Sort, Description = l.Description, Quantity = l.Quantity, Unit = l.Unit, Amount = l.Amount }).ToList();
        }
        else Apply(v, r.Currency, r.ValidUntil, r.AdvancePercent, r.Note, r.Lines);
        q.Versions.Add(v);
        q.Status = QuoteStatus.Draft;
        await db.SaveChangesAsync(ct);
        return await QuoteAsync(quoteId, ct);
    }

    public async Task<QuoteDto> UpdateVersionAsync(Guid quoteId, int no, SaveQuoteVersionRequest r, CancellationToken ct)
    {
        var q = await LoadAsync(quoteId, ct);
        var v = q.VersionNo(no);
        if (v.Status != QuoteVersionStatus.Draft)
            throw new ConflictException("version_locked", $"Version {no} is {(v.Locked ? "locked" : "sent")}; a new change creates a new version.").P("version", no).P("status", v.Status);
        db.RemoveRange(v.Lines);
        v.Lines.Clear();
        Apply(v, r.Currency, r.ValidUntil, r.AdvancePercent, r.Note, r.Lines);
        await db.SaveChangesAsync(ct);
        return await QuoteAsync(quoteId, ct);
    }

    public async Task<QuoteDto> SendVersionAsync(Guid quoteId, int no, CancellationToken ct)
    {
        var q = await LoadAsync(quoteId, ct);
        var v = q.VersionNo(no);
        if (v.Status != QuoteVersionStatus.Draft) throw new ConflictException("version_not_draft", $"Version {no} is not a draft.").P("version", no);
        if (v.Lines.Count == 0) throw new ValidationException("lines_required", "A quote needs at least one line.");
        v.Status = QuoteVersionStatus.Sent; v.SentAt = clock.UtcNow;
        q.Status = QuoteStatus.Sent;
        await db.SaveChangesAsync(ct);
        return await QuoteAsync(quoteId, ct);
    }

    public async Task<QuoteDto> AcceptVersionAsync(Guid quoteId, int no, CancellationToken ct)
    {
        var q = await LoadAsync(quoteId, ct);
        var v = q.VersionNo(no);
        if (v.Status is not (QuoteVersionStatus.Sent or QuoteVersionStatus.Draft))
            throw new ConflictException("version_not_open", $"Version {no} is already {v.Status.ToString().ToLowerInvariant()}.").P("version", no).P("status", v.Status);
        if (q.Versions.Any(x => x.Status == QuoteVersionStatus.Accepted))
            throw new ConflictException("already_accepted", "Another version of this quote is already accepted.");
        if (v.Lines.Count == 0) throw new ValidationException("lines_required", "A quote needs at least one line.");
        var now = clock.UtcNow;
        v.Status = QuoteVersionStatus.Accepted; v.AcceptedAt = now;
        foreach (var other in q.Versions.Where(x => x != v && x.Status is QuoteVersionStatus.Sent or QuoteVersionStatus.Draft))
        { other.Status = QuoteVersionStatus.Rejected; other.RejectedAt = now; other.SupersededByVersion = no; }
        q.Status = QuoteStatus.Accepted;
        if (q.InquiryId is { } iid && await db.Inquiries.FindAsync([iid], ct) is { } inquiry) inquiry.Status = InquiryStatus.Won;
        await db.SaveChangesAsync(ct);
        return await QuoteAsync(quoteId, ct);
    }

    public async Task<QuoteDto> RejectVersionAsync(Guid quoteId, int no, string? reason, CancellationToken ct)
    {
        var q = await LoadAsync(quoteId, ct);
        var v = q.VersionNo(no);
        if (v.Locked) throw new ConflictException("version_locked", $"Version {no} is locked.").P("version", no).P("status", v.Status);
        v.Status = QuoteVersionStatus.Rejected; v.RejectedAt = clock.UtcNow; v.RejectionReason = reason;
        if (q.Versions.All(x => x.Status == QuoteVersionStatus.Rejected)) q.Status = QuoteStatus.Rejected;
        await db.SaveChangesAsync(ct);
        return await QuoteAsync(quoteId, ct);
    }

    /// <summary>Create the order from the accepted version: Transport creates the draft order in the same transaction.</summary>
    public async Task<CreateOrderFromQuoteResult> CreateOrderAsync(Guid quoteId, int no, CancellationToken ct)
    {
        return await uow.ExecuteAsync(async () =>
        {
            var q = await LoadAsync(quoteId, ct);
            var v = q.VersionNo(no);
            if (v.Status != QuoteVersionStatus.Accepted)
                throw new ConflictException("version_not_accepted", $"An order can only be created from an accepted version (v{no} is not accepted).").P("version", no);
            if (q.OrderId is not null) throw new ConflictException("quote_has_order", $"Order {q.OrderNumber} was already created from this quote.").P("order", q.OrderNumber);
            var i = q.InquiryId is { } iid ? await db.Inquiries.FindAsync([iid], ct) : null;
            LocationContract? Loc(Place? p) => p is null ? null : new(p.Name, p.Address, p.City, p.Country);
            var res = await modules.SendAsync<CreateOrderFromQuoteResponse>("transport/orders/create-from-quote",
                new CreateOrderFromQuoteRequest(q.Id, q.Number, v.VersionNo, q.ClientId, v.Currency,
                    v.Lines.OrderBy(l => l.Sort).Select(l => new QuoteLineContract(l.Description, l.Quantity, l.Unit, l.Amount)).ToList(),
                    i?.CargoDescription, i?.Pallets, i?.MassKg, Loc(i?.Origin), i?.LoadingFrom, i?.LoadingTo, Loc(i?.Destination), i?.UnloadingBy,
                    i?.ClientNote, user.Id, user.Name, null), ct);
            q.OrderId = res.OrderId; q.OrderNumber = res.Number;
            await db.SaveChangesAsync(ct);
            return new CreateOrderFromQuoteResult(res.OrderId, res.Number);
        }, ct);
    }

    private static void Apply(QuoteVersion v, string? currency, DateOnly? validUntil, decimal? advance, string? note, IReadOnlyList<QuoteLineInput> lines)
    {
        if (advance is < 0 or > 100) throw new ValidationException("invalid_advance", "The advance is a percentage between 0 and 100.");
        v.Currency = (currency ?? v.Currency ?? "EUR").ToUpperInvariant();
        v.ValidUntil = validUntil; v.AdvancePercent = advance; v.Note = note;
        var sort = 1;
        foreach (var l in lines)
        {
            if (string.IsNullOrWhiteSpace(l.Description)) throw new ValidationException("line_description_required", "A line needs a description.");
            var amount = new MoneyDto(l.Amount, v.Currency).ToMoney().Amount;
            v.Lines.Add(new QuoteLine { Id = Ids.New(), VersionId = v.Id, Sort = sort++, Description = l.Description, Quantity = l.Quantity, Unit = l.Unit ?? "pcs", Amount = amount });
        }
    }
}

public sealed class SalesSeeder : ITenantSeeder
{
    public int Order => 35;

    public async Task SeedAsync(IServiceProvider services, CancellationToken ct)
    {
        var db = services.GetRequiredService<SalesDbContext>();
        if (await db.Inquiries.AnyAsync(ct)) return;
        await services.GetRequiredService<IUnitOfWork>().ExecuteAsync(async () =>
        {
            var inquiry = new Inquiry
            {
                Id = Inquiry0093, Number = "U-0093", Status = InquiryStatus.Won, ClientId = ClientAlfa, ClientName = "Klijent Alfa d.o.o.",
                ReceivedAt = At(11, 20, 10), SalespersonId = UserStefan, SalespersonName = "Stefan Jovanović",
                Origin = new Place("Skladište Primer", "Autoput za Zagreb 18", "Beograd", "RS"),
                Destination = new Place("Plovdiv logistički centar", "ul. Kukush 2", "Plovdiv", "BG"),
                CargoDescription = "Paletizovana roba (prehrambeni proizvodi)", Pallets = 12, MassKg = 7200m,
                LoadingFrom = At(11, 30, 8), LoadingTo = At(11, 30, 10), UnloadingBy = At(12, 1, 20),
                SpecialRequirements = null, ClientNote = "Moguć pretovar u Nišu.",
            };
            var quote = new Quote
            {
                Id = Quote0211, Number = "P-0211", InquiryId = Inquiry0093, ClientId = ClientAlfa, ClientName = "Klijent Alfa d.o.o.",
                Status = QuoteStatus.Accepted, OrderId = Order0184, OrderNumber = "N-2026-0184", CreatedAt = At(11, 21, 9),
            };
            QuoteVersion V(int no, QuoteVersionStatus s, params (string d, decimal q, string u, decimal a)[] lines)
            {
                var v = new QuoteVersion
                {
                    Id = Guid.CreateVersion7(), QuoteId = quote.Id, VersionNo = no, Status = s, Currency = Currency,
                    ValidUntil = D(2026, 11, 28), AdvancePercent = 50m, CreatedAt = At(11, 20 + no, 9), SentAt = At(11, 20 + no, 10),
                };
                var i = 1;
                foreach (var l in lines)
                    v.Lines.Add(new QuoteLine { Id = Guid.CreateVersion7(), VersionId = v.Id, Sort = i++, Description = l.d, Quantity = l.q, Unit = l.u, Amount = l.a });
                return v;
            }
            var v1 = V(1, QuoteVersionStatus.Rejected, ("Prevoz Beograd → Plovdiv", 12, "pallet", 1350m), ("Pretovar u Nišu", 1, "pcs", 40m));
            v1.RejectedAt = At(11, 22, 14); v1.RejectionReason = "Klijent traži nižu cenu";
            var v2 = V(2, QuoteVersionStatus.Accepted, ("Prevoz Beograd → Plovdiv", 12, "pallet", 1200m), ("Pretovar u Nišu", 1, "pcs", 40m));
            v2.AcceptedAt = At(11, 24, 10);
            quote.Versions.AddRange([v1, v2]);
            db.Inquiries.Add(inquiry);
            db.Quotes.Add(quote);
            await db.SaveChangesAsync(ct);
            db.EnlistInSharedTransaction();
            await db.Database.ExecuteSqlRawAsync("""
                INSERT INTO sales.number_series (series, year, next_value) VALUES ('U', 0, 94), ('P', 0, 212)
                ON CONFLICT (series, year) DO UPDATE SET next_value = EXCLUDED.next_value
                """, ct);
        }, ct);
    }
}
