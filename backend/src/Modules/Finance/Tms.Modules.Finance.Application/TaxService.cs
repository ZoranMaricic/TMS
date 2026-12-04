using Microsoft.EntityFrameworkCore;
using Tms.Modules.Finance.Core;
using Tms.Shared.Abstractions.Exceptions;

namespace Tms.Modules.Finance.Application;

/// <summary>Per-tenant tax rules (rates and exemptions with a legal-basis code).</summary>
public sealed class TaxService(IFinanceDb db)
{
    public static TaxRateDto ToDto(TaxRate r) => new(r.Code, r.Kind, r.Percent, r.LegalBasisCode, r.AppliesToInternationalTransport,
        r.IsDomesticDefault, r.IsActive, r.Version);

    public async Task<IReadOnlyList<TaxRateDto>> ListAsync(CancellationToken ct) =>
        (await db.TaxRates.AsNoTracking().OrderBy(r => r.Code).ToListAsync(ct)).Select(ToDto).ToList();

    public async Task<TaxRateDto> SaveAsync(string? code, SaveTaxRateRequest req, CancellationToken ct)
    {
        TaxRate rate;
        if (code is null)
        {
            if (await db.TaxRates.AnyAsync(r => r.Code == req.Code, ct))
                throw new ConflictException("tax_rate_exists", $"Tax rate '{req.Code}' already exists.").P("code", req.Code);
            rate = new TaxRate { Code = req.Code };
            db.TaxRates.Add(rate);
        }
        else
        {
            rate = await db.TaxRates.FindAsync([code], ct) ?? throw new NotFoundException("taxRate", code);
            if (req.Version is { } v) db.SetOriginalVersion(rate, v);
        }
        rate.Kind = req.Kind; rate.Percent = req.Percent; rate.LegalBasisCode = req.LegalBasisCode;
        rate.AppliesToInternationalTransport = req.AppliesToInternationalTransport; rate.IsDomesticDefault = req.IsDomesticDefault;
        rate.IsActive = req.IsActive;
        rate.Validate();
        // Only one automatic rate per case.
        if (rate.IsDomesticDefault)
            foreach (var other in await db.TaxRates.Where(r => r.Code != rate.Code && r.IsDomesticDefault).ToListAsync(ct)) other.IsDomesticDefault = false;
        if (rate.AppliesToInternationalTransport)
            foreach (var other in await db.TaxRates.Where(r => r.Code != rate.Code && r.AppliesToInternationalTransport).ToListAsync(ct))
                other.AppliesToInternationalTransport = false;
        await db.SaveChangesAsync(ct);
        return ToDto(rate);
    }
}
