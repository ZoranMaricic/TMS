using Tms.Shared.Abstractions.Exceptions;

namespace Tms.Modules.Finance.Core;

public enum TaxKind { Standard, Reduced, Exempt }

/// <summary>
/// A tax rate of the tenant. Defaults (VAT 20 %, reduced 10 %, exemption for international transport) are seeded and must be
/// confirmed by the company's accountant. An exemption always carries a legal-basis code (translated by the UI).
/// </summary>
public sealed class TaxRate
{
    public string Code { get; set; } = "";
    public TaxKind Kind { get; set; }
    public decimal Percent { get; set; }
    public string? LegalBasisCode { get; set; }
    /// <summary>Used automatically for orders whose route crosses a border.</summary>
    public bool AppliesToInternationalTransport { get; set; }
    /// <summary>Used automatically for domestic orders.</summary>
    public bool IsDomesticDefault { get; set; }
    public bool IsActive { get; set; } = true;
    public uint Version { get; set; }

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(Code) || !Code.All(c => char.IsAsciiLetterOrDigit(c) || c == '_'))
            throw new ValidationException("invalid_tax_code", "A tax rate code uses letters, digits and underscores.").P("code", Code);
        if (Percent < 0 || Percent > 100)
            throw new ValidationException("invalid_tax_percent", "The tax percentage must be between 0 and 100.").P("percent", Percent);
        if (Kind == TaxKind.Exempt && (Percent != 0 || string.IsNullOrWhiteSpace(LegalBasisCode)))
            throw new ValidationException("exemption_requires_legal_basis", "An exemption has 0 % and needs a legal-basis code.").P("code", Code);
        if (Kind != TaxKind.Exempt && Percent == 0)
            throw new ValidationException("invalid_tax_percent", "A standard or reduced rate must be greater than 0 %.").P("percent", Percent);
    }
}

public sealed record TaxedAmount(decimal Net, decimal Tax, decimal Gross);

public static class TaxCalculator
{
    /// <summary>Tax per line, rounded half away from zero to 2 decimals.</summary>
    public static TaxedAmount Apply(decimal net, TaxRate rate)
    {
        var tax = decimal.Round(net * rate.Percent / 100m, 2, MidpointRounding.AwayFromZero);
        return new TaxedAmount(net, tax, net + tax);
    }

    /// <summary>Picks the rate: explicit override, else the international exemption for cross-border routes, else the domestic default.</summary>
    public static TaxRate Resolve(IReadOnlyList<TaxRate> rates, bool international, string? overrideCode)
    {
        var active = rates.Where(r => r.IsActive).ToList();
        if (overrideCode is not null)
            return active.SingleOrDefault(r => r.Code == overrideCode)
                   ?? throw new ValidationException("tax_rate_not_found", $"Tax rate '{overrideCode}' does not exist or is inactive.").P("code", overrideCode);
        var rate = international ? active.FirstOrDefault(r => r.AppliesToInternationalTransport) : active.FirstOrDefault(r => r.IsDomesticDefault);
        return rate ?? throw new ValidationException("tax_rate_not_configured",
            international ? "No tax rate is configured for international transport." : "No default domestic tax rate is configured.")
            .P("international", international);
    }

    /// <summary>Default rules seeded for a new tenant (the accountant must confirm them).</summary>
    public static IReadOnlyList<TaxRate> Defaults() =>
    [
        new() { Code = "vat_standard", Kind = TaxKind.Standard, Percent = 20m, IsDomesticDefault = true },
        new() { Code = "vat_reduced", Kind = TaxKind.Reduced, Percent = 10m },
        new()
        {
            Code = "exempt_international_transport", Kind = TaxKind.Exempt, Percent = 0m, AppliesToInternationalTransport = true,
            // Serbian VAT Act (ZPDV) art. 24 para. 1 item 7 — transport services connected with exports/imports. To be confirmed by the accountant.
            LegalBasisCode = "rs_vat_act_art_24_1_7",
        },
    ];
}
