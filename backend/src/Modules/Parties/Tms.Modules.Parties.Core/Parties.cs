using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tms.Shared.Abstractions.Exceptions;
using Tms.Shared.Abstractions.Kernel;
using Tms.Shared.Infrastructure.Data;
using Tms.Shared.Infrastructure.Seed;
using Tms.Shared.Infrastructure.Tenancy;

namespace Tms.Modules.Parties.Core;

public enum PartyKind { Client, Carrier, Supplier }

public sealed class Party
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public string? TaxId { get; set; }
    public string? RegistrationNumber { get; set; }
    public string? Address { get; set; }
    public string? City { get; set; }
    public string? PostalCode { get; set; }
    public string Country { get; set; } = "RS";
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public List<PartyKind> Kinds { get; set; } = [];
    public bool IsBlocked { get; set; }
    public string? BlockReason { get; set; }
    public int PaymentTermsDays { get; set; } = 30;
    // ---- Carrier profile (partner network) ----
    /// <summary>pendingCheck | approved | blocked (carriers only; null = never profiled, treated as approved unless blocked).</summary>
    public string? CarrierStatus { get; set; }
    public string? StatusNote { get; set; }
    public string? ContactName { get; set; }
    public string? FleetDescription { get; set; }
    public DateOnly? CmrValidUntil { get; set; }
    public string? CmrNote { get; set; }
    public DateOnly? LicenceValidUntil { get; set; }
    public int? PartnerSince { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public uint Version { get; set; }
}

public sealed class PartiesDbContext(DbContextOptions<PartiesDbContext> options, TenantDbSession? session = null)
    : ModuleDbContext(options, session)
{
    public const string SchemaName = "parties";
    public override string Schema => SchemaName;
    public DbSet<Party> Parties => Set<Party>();
    public DbSet<CarrierDocument> CarrierDocuments => Set<CarrierDocument>();
    public DbSet<CarrierDocumentRequest> DocumentRequests => Set<CarrierDocumentRequest>();
    public DbSet<PartnerOffer> Offers => Set<PartnerOffer>();

    protected override void ConfigureModel(ModelBuilder b)
    {
        b.Entity<Party>(e =>
        {
            e.ToTable("parties");
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(300);
            e.Property(x => x.Country).HasMaxLength(2);
            e.Property(x => x.Kinds).HasConversion(
                v => v.Select(k => k.ToString().ToLowerInvariant()).ToArray(),
                v => v.Select(s => Enum.Parse<PartyKind>(s, true)).ToList(),
                new Microsoft.EntityFrameworkCore.ChangeTracking.ValueComparer<List<PartyKind>>(
                    (a, c) => a!.SequenceEqual(c!), v => v.Aggregate(0, (h, k) => HashCode.Combine(h, k)), v => v.ToList()))
                .HasColumnType("text[]");
            e.HasIndex(x => x.TaxId);
            e.Property(x => x.CarrierStatus).HasMaxLength(20);
            e.Property(x => x.Version).IsRowVersion();
        });
        PartnerModel.Configure(b);
    }
}

public sealed class PartiesDesignTimeFactory() : ModuleDesignTimeFactory<PartiesDbContext>(PartiesDbContext.SchemaName, o => new PartiesDbContext(o));

public sealed record PartyDto(Guid Id, string Name, string? TaxId, string? RegistrationNumber, string? Address, string? City,
    string? PostalCode, string Country, string? Email, string? Phone, IReadOnlyList<PartyKind> Kinds, bool IsBlocked,
    string? BlockReason, int PaymentTermsDays, uint Version);

public sealed record SavePartyRequest(string Name, string? TaxId, string? RegistrationNumber, string? Address, string? City,
    string? PostalCode, string? Country, string? Email, string? Phone, IReadOnlyList<PartyKind> Kinds, bool IsBlocked,
    string? BlockReason, int? PaymentTermsDays, uint? Version);

/// <summary>Contract served to other modules at "parties/get".</summary>
public sealed record PartyLookupRequest(Guid Id);
public sealed record PartyLookupResponse(Guid Id, string Name, string? TaxId, string? Address, string? City, string Country,
    bool IsBlocked, IReadOnlyList<PartyKind> Kinds, int PaymentTermsDays, string? CarrierStatus = null);

public sealed class PartyService(PartiesDbContext db, IClock clock)
{
    public static PartyDto ToDto(Party p) => new(p.Id, p.Name, p.TaxId, p.RegistrationNumber, p.Address, p.City, p.PostalCode,
        p.Country, p.Email, p.Phone, p.Kinds, p.IsBlocked, p.BlockReason, p.PaymentTermsDays, p.Version);

    public async Task<IReadOnlyList<PartyDto>> ListAsync(string? search, PartyKind? kind, CancellationToken ct)
    {
        var q = db.Parties.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
            q = q.Where(p => EF.Functions.ILike(p.Name, $"%{search}%") || p.TaxId == search);
        var list = await q.OrderBy(p => p.Name).Take(200).ToListAsync(ct);
        if (kind is not null) list = list.Where(p => p.Kinds.Contains(kind.Value)).ToList();
        return list.Select(ToDto).ToList();
    }

    public async Task<PartyDto> GetAsync(Guid id, CancellationToken ct) =>
        ToDto(await db.Parties.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id, ct) ?? throw new NotFoundException("party", id));

    public async Task<PartyDto> CreateAsync(SavePartyRequest req, CancellationToken ct, Guid? id = null)
    {
        Validate(req);
        var p = new Party { Id = id ?? Ids.New(), CreatedAt = clock.UtcNow };
        Apply(p, req);
        db.Parties.Add(p);
        await db.SaveChangesAsync(ct);
        return ToDto(p);
    }

    public async Task<PartyDto> UpdateAsync(Guid id, SavePartyRequest req, CancellationToken ct)
    {
        Validate(req);
        var p = await db.Parties.FindAsync([id], ct) ?? throw new NotFoundException("party", id);
        if (req.Version is { } v) db.Entry(p).Property(x => x.Version).OriginalValue = v;
        Apply(p, req);
        await db.SaveChangesAsync(ct);
        return ToDto(p);
    }

    public async Task<PartyLookupResponse?> LookupAsync(Guid id, CancellationToken ct)
    {
        var p = await db.Parties.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        return p is null ? null : new PartyLookupResponse(p.Id, p.Name, p.TaxId, p.Address, p.City, p.Country, p.IsBlocked, p.Kinds, p.PaymentTermsDays,
            p.Kinds.Contains(PartyKind.Carrier) ? Partners.StatusOf(p) : null);
    }

    private static void Validate(SavePartyRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Name)) throw new ValidationException("name_required", "Party name is required.");
        if (req.Kinds is null || req.Kinds.Count == 0) throw new ValidationException("kind_required", "Choose at least one party kind (client, carrier, supplier).");
        if (req.TaxId is { Length: > 0 } pib && (pib.Length != 9 || !pib.All(char.IsAsciiDigit)) && (req.Country ?? "RS") == "RS")
            throw new ValidationException("invalid_tax_id", "A Serbian tax ID (PIB) must have 9 digits.");
    }

    private static void Apply(Party p, SavePartyRequest r)
    {
        p.Name = r.Name.Trim();
        p.TaxId = r.TaxId; p.RegistrationNumber = r.RegistrationNumber; p.Address = r.Address; p.City = r.City;
        p.PostalCode = r.PostalCode; p.Country = (r.Country ?? "RS").ToUpperInvariant(); p.Email = r.Email; p.Phone = r.Phone;
        p.Kinds = r.Kinds.Distinct().ToList(); p.IsBlocked = r.IsBlocked; p.BlockReason = r.IsBlocked ? r.BlockReason : null;
        // Keep the carrier status in step with the generic block flag.
        if (p.Kinds.Contains(PartyKind.Carrier))
        {
            if (r.IsBlocked) p.CarrierStatus = "blocked";
            else if (p.CarrierStatus == "blocked") p.CarrierStatus = "approved";
        }
        p.PaymentTermsDays = r.PaymentTermsDays ?? 30;
    }
}

public sealed class PartiesSeeder : ITenantSeeder
{
    public int Order => 20;

    public async Task SeedAsync(IServiceProvider services, CancellationToken ct)
    {
        var db = services.GetRequiredService<PartiesDbContext>();
        if (await db.Parties.AnyAsync(ct)) return;
        var svc = services.GetRequiredService<PartyService>();
        await svc.CreateAsync(new("Klijent Alfa d.o.o.", "101234567", "20123456", "Bulevar oslobođenja 12", "Beograd", "11000", "RS",
            "nabavka@alfa.example", "+381 11 123 4567", [PartyKind.Client], false, null, 15, null), ct, Demo.ClientAlfa);
        await svc.CreateAsync(new("Beta Trade d.o.o.", "102345678", "20234567", "Futoška 5", "Novi Sad", "21000", "RS",
            "logistika@beta.example", "+381 21 555 010", [PartyKind.Client], false, null, 30, null), ct, Demo.ClientBeta);
        await svc.CreateAsync(new("Prevoznik Delta d.o.o.", "103456789", "20345678", "Bulevar Nemanjića 40", "Niš", "18000", "RS",
            "dispecer@delta.example", "+381 18 400 400", [PartyKind.Carrier, PartyKind.Supplier], false, null, 30, null), ct, Demo.CarrierDelta);
        var delta = await db.Parties.SingleAsync(p => p.Id == Demo.CarrierDelta, ct);
        delta.CarrierStatus = "approved"; delta.ContactName = "Dejan Stojković"; delta.FleetDescription = "10 tegljača · cerada";
        delta.CmrValidUntil = Demo.D(2027, 6, 30); delta.LicenceValidUntil = Demo.D(2027, 12, 31); delta.PartnerSince = 2019;
        await db.SaveChangesAsync(ct);
        await PartnersSeed.SeedAsync(db, ct);
        await svc.CreateAsync(new("Gama Logistik d.o.o.", "104567890", "20456789", "Industrijska zona bb", "Pančevo", "26000", "RS",
            "info@gama.example", "+381 13 300 300", [PartyKind.Client], false, null, 30, null), ct, Demo.ClientGama);
    }
}
