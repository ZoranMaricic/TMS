using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tms.Shared.Abstractions.Exceptions;
using Tms.Shared.Abstractions.Kernel;
using Tms.Shared.Abstractions.Modules;
using Tms.Shared.Infrastructure.Data;
using Tms.Shared.Infrastructure.Tenancy;

namespace Tms.Modules.Catalog.Core;

/// <summary>
/// Shared value lists offered in orders, trips, costs and documents. The list codes are fixed (the UI translates them);
/// items are company data. An inactive item is no longer offered but stays valid on old records.
/// </summary>
public static class CodeLists
{
    /// <summary>List code → code of its optional extra column (translated by the UI), or null.</summary>
    public static readonly IReadOnlyDictionary<string, string?> All = new Dictionary<string, string?>
    {
        ["goodsTypes"] = "handling",          // ADR class / temperature
        ["vehicleBodies"] = "capacity",
        ["costTypes"] = "ledgerAccount",
        ["delayReasons"] = "responsibility",
        ["documentTypes"] = "requiredFor",
        ["units"] = "symbol",
        ["borderCrossings"] = "border",
        ["currencies"] = "exchangeRate",
        ["packaging"] = null,
        ["equipment"] = null,
    };

    public static void EnsureList(string list)
    {
        if (!All.ContainsKey(list)) throw new NotFoundException("codeList", list);
    }
}

public sealed class CodeListItem
{
    public Guid Id { get; set; }
    public string List { get; set; } = "";
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Extra { get; set; }
    public bool Active { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
    public uint Version { get; set; }
}

public sealed class CatalogDbContext(DbContextOptions<CatalogDbContext> options, TenantDbSession? session = null) : ModuleDbContext(options, session)
{
    public const string SchemaName = "catalog";
    public override string Schema => SchemaName;
    public DbSet<CodeListItem> Items => Set<CodeListItem>();

    protected override void ConfigureModel(ModelBuilder b) => b.Entity<CodeListItem>(e =>
    {
        e.ToTable("code_list_items");
        e.HasKey(x => x.Id);
        e.HasIndex(x => new { x.List, x.Code }).IsUnique();
        e.Property(x => x.List).HasMaxLength(40);
        e.Property(x => x.Code).HasMaxLength(20);
        e.Property(x => x.Version).IsRowVersion();
    });
}

public sealed class CatalogDesignTimeFactory() : ModuleDesignTimeFactory<CatalogDbContext>(CatalogDbContext.SchemaName, o => new CatalogDbContext(o));

public sealed record CodeListDto(string Code, int ItemCount, int ActiveCount, string? ExtraLabelCode);
public sealed record CodeListItemDto(Guid Id, string List, string Code, string Name, string? Extra, bool Active, int UsageCount, uint Version);
public sealed record CreateCodeListItemRequest(string Code, string Name, string? Extra);
public sealed record UpdateCodeListItemRequest(string Name, string? Extra, bool Active, uint Version);

// Contracts served to other modules.
public sealed record CodeCheckRequest(string List, string Code);
public sealed record CodeCheckResponse(bool Exists, bool Active, string? Name);
// Usage providers (other modules answer for the lists they reference).
public sealed record CodeUsageRequest(string List);
public sealed record CodeUsageItem(string Code, int Count);

public sealed class CatalogService(CatalogDbContext db, IModuleClient modules, IClock clock)
{
    /// <summary>Modules that report how often a list's codes are used on their records.</summary>
    private static readonly IReadOnlyDictionary<string, string[]> UsageProviders = new Dictionary<string, string[]>
    {
        ["costTypes"] = ["finance/catalog/usage"],
        ["goodsTypes"] = ["transport/catalog/usage"],
        ["packaging"] = ["transport/catalog/usage"],
        ["delayReasons"] = ["transport/catalog/usage"],
        ["documentTypes"] = ["parties/catalog/usage"],
    };

    private async Task<Dictionary<string, int>> UsageAsync(string list, CancellationToken ct)
    {
        var usage = new Dictionary<string, int>();
        foreach (var path in UsageProviders.GetValueOrDefault(list) ?? [])
            foreach (var u in await modules.SendAsync<IReadOnlyList<CodeUsageItem>>(path, new CodeUsageRequest(list), ct))
                usage[u.Code] = usage.GetValueOrDefault(u.Code) + u.Count;
        return usage;
    }

    public async Task<IReadOnlyList<CodeListDto>> ListsAsync(CancellationToken ct)
    {
        var counts = await db.Items.AsNoTracking().GroupBy(i => i.List)
            .Select(g => new { g.Key, Total = g.Count(), Active = g.Count(i => i.Active) }).ToListAsync(ct);
        return CodeLists.All.Select(l =>
        {
            var c = counts.SingleOrDefault(x => x.Key == l.Key);
            return new CodeListDto(l.Key, c?.Total ?? 0, c?.Active ?? 0, l.Value);
        }).ToList();
    }

    public async Task<IReadOnlyList<CodeListItemDto>> ItemsAsync(string list, bool activeOnly, string? search, CancellationToken ct)
    {
        CodeLists.EnsureList(list);
        var q = db.Items.AsNoTracking().Where(i => i.List == list && (!activeOnly || i.Active));
        if (!string.IsNullOrWhiteSpace(search)) q = q.Where(i => EF.Functions.ILike(i.Name, $"%{search}%") || EF.Functions.ILike(i.Code, $"%{search}%"));
        var items = await q.OrderBy(i => i.Code).ToListAsync(ct);
        var usage = await UsageAsync(list, ct);
        return items.Select(i => new CodeListItemDto(i.Id, i.List, i.Code, i.Name, i.Extra, i.Active, usage.GetValueOrDefault(i.Code), i.Version)).ToList();
    }

    public async Task<CodeListItemDto> CreateAsync(string list, CreateCodeListItemRequest req, CancellationToken ct, Guid? id = null)
    {
        CodeLists.EnsureList(list);
        var code = (req.Code ?? "").Trim();
        if (code.Length is 0 or > 20 || !code.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.'))
            throw new ValidationException("invalid_code", "A code uses letters, digits, dash, dot and underscore (max 20).").P("code", code);
        if (string.IsNullOrWhiteSpace(req.Name)) throw new ValidationException("name_required", "A name is required.");
        if (await db.Items.AnyAsync(i => i.List == list && i.Code == code, ct))
            throw new ConflictException("code_exists", $"Code '{code}' already exists in {list}.").P("code", code).P("list", list);
        var item = new CodeListItem { Id = id ?? Ids.New(), List = list, Code = code, Name = req.Name.Trim(), Extra = req.Extra, CreatedAt = clock.UtcNow };
        db.Items.Add(item);
        await db.SaveChangesAsync(ct);
        return new CodeListItemDto(item.Id, list, item.Code, item.Name, item.Extra, true, 0, item.Version);
    }

    public async Task<CodeListItemDto> UpdateAsync(string list, Guid id, UpdateCodeListItemRequest req, CancellationToken ct)
    {
        CodeLists.EnsureList(list);
        var item = await db.Items.SingleOrDefaultAsync(i => i.Id == id && i.List == list, ct) ?? throw new NotFoundException("codeListItem", id);
        if (string.IsNullOrWhiteSpace(req.Name)) throw new ValidationException("name_required", "A name is required.");
        db.Entry(item).Property(x => x.Version).OriginalValue = req.Version;
        item.Name = req.Name.Trim(); item.Extra = req.Extra; item.Active = req.Active;
        await db.SaveChangesAsync(ct);
        var usage = await UsageAsync(list, ct);
        return new CodeListItemDto(item.Id, list, item.Code, item.Name, item.Extra, item.Active, usage.GetValueOrDefault(item.Code), item.Version);
    }

    public async Task<CodeCheckResponse> CheckAsync(CodeCheckRequest req, CancellationToken ct)
    {
        var item = await db.Items.AsNoTracking().SingleOrDefaultAsync(i => i.List == req.List && i.Code == req.Code, ct);
        return new CodeCheckResponse(item is not null, item?.Active == true, item?.Name);
    }
}

/// <summary>Every company starts with the code lists (demo data, editable by the admin).</summary>
public sealed class CatalogInitializer : ITenantInitializer
{
    public int Order => 5;

    private static readonly (string List, (string Code, string Name, string? Extra)[] Items)[] Defaults =
    [
        ("goodsTypes", [("R01", "Generalni teret na paletama", null), ("R02", "Prehrambeni proizvodi", "+2…+8 °C"), ("R03", "Smrznuta roba", "−25…−18 °C"),
            ("R04", "Građevinski materijal", null), ("R05", "Čelik i metalni profili", null), ("R06", "Hemikalije (ADR)", "ADR kl. 3, 8"),
            ("R07", "Ambalaža i plastika", null), ("R08", "Voće i povrće", "+4…+10 °C")]),
        ("vehicleBodies", [("V01", "Tegljač + cerada 13,6 m", "33 pal · 24 t"), ("V02", "Tegljač + mega cerada", "33 pal · 100 m³"),
            ("V03", "Tegljač + hladnjača", "33 pal · 22 t"), ("V04", "Solo cerada 7,2 m", "18 pal · 9 t"), ("V05", "Solo cerada 6,2 m", "15 pal · 7,5 t"),
            ("V06", "Kombi do 3,5 t", "8 pal · 1,2 t"), ("V07", "Tegljač + labudica", "do 40 t")]),
        ("costTypes", [("T01", "Gorivo", "5130"), ("T02", "Putarine", "5390"), ("T03", "Dnevnice vozača (inostranstvo)", "5290"),
            ("T04", "Prevoznik (podugovarač)", "5410"), ("T05", "Servis i održavanje", "5330"), ("T06", "Pretovar i skladištenje", "5390"),
            ("T07", "Carinsko posredovanje", "5390"), ("T08", "Parking i trajekt", "5390"), ("T09", "Kazne i penali", "5790"), ("T10", "Osiguranje tereta", "5850")]),
        ("delayReasons", [("K01", "Čekanje na graničnom prelazu", "Spoljni"), ("K02", "Kašnjenje utovara kod pošiljaoca", "Klijent"),
            ("K03", "Kvar vozila", "Prevoznik"), ("K04", "Saobraćajna gužva / nezgoda", "Spoljni"), ("K05", "Nepotpuna dokumentacija", "Interno"),
            ("K06", "Vremenski uslovi", "Spoljni"), ("K07", "Zabrana kretanja (praznik, vikend)", "Spoljni")]),
        ("documentTypes", [("D01", "CMR", "Međunarodni"), ("D02", "Potpisan CMR (POD)", "Sve ture"), ("D03", "Otpremnica", "Domaći"),
            ("D04", "Nalog klijenta", "Svi nalozi"), ("D05", "Izvozna deklaracija (EAD)", "Izvoz"), ("D06", "T1 tranzitni dokument", "Tranzit"),
            ("D07", "Termograf ispis", "Hladnjača"), ("D08", "Ulazna faktura prevoznika", "Podugovarač"), ("D09", "ADR uputstvo", "ADR"),
            ("D10", "CMR polisa osiguranja", "Prevoznik"), ("D11", "Licenca za prevoz (EU/CEMT)", "Prevoznik"), ("D12", "Rešenje o registraciji (APR)", "Prevoznik")]),
        ("units", [("pallet", "Paleta (EUR)", "pal"), ("kg", "Kilogram", "kg"), ("ldm", "Utovarni metar", "LDM"), ("m3", "Kubni metar", "m³"),
            ("pcs", "Komad", "kom"), ("km", "Kilometar", "km")]),
        ("borderCrossings", [("G01", "Horgoš", "RS – HU"), ("G02", "Kelebija", "RS – HU"), ("G03", "Batrovci", "RS – HR"), ("G04", "Vatin", "RS – RO"),
            ("G05", "Gradina", "RS – BG"), ("G06", "Preševo", "RS – MK"), ("G07", "Sremska Rača", "RS – BA"), ("G08", "Dobrakovo", "RS – ME")]),
        ("currencies", [("RSD", "Srpski dinar", "1,0000"), ("EUR", "Evro", "117,1520"), ("HUF", "Mađarska forinta", "0,3050"), ("BAM", "Konvertibilna marka", "59,8970")]),
        ("packaging", [("P01", "EUR paleta 120×80", null), ("P02", "Industrijska paleta 120×100", null), ("P03", "Kartonske kutije", null),
            ("P04", "Big-bag", null), ("P05", "Rinfuz (bez pakovanja)", null), ("P06", "Bubanj / burad", null)]),
        ("equipment", [("E01", "Trake za vezivanje", null), ("E02", "Protivklizne podloge", null), ("E03", "Termograf", null),
            ("E04", "ADR oprema", null), ("E05", "Viljuškar na vozilu", null), ("E06", "Podizna rampa", null)]),
    ];

    public async Task InitializeAsync(IServiceProvider services, CancellationToken ct)
    {
        var db = services.GetRequiredService<CatalogDbContext>();
        if (await db.Items.AnyAsync(ct)) return;
        foreach (var (list, items) in Defaults)
            foreach (var (code, name, extra) in items)
                db.Items.Add(new CodeListItem { Id = Ids.New(), List = list, Code = code, Name = name, Extra = extra, CreatedAt = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync(ct);
    }
}
