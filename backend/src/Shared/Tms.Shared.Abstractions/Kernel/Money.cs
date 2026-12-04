using System.Globalization;
using Tms.Shared.Abstractions.Exceptions;

namespace Tms.Shared.Abstractions.Kernel;

/// <summary>Money value: numeric(18,2) + ISO currency.</summary>
public readonly record struct Money(decimal Amount, string Currency)
{
    public static Money Zero(string currency) => new(0m, currency);

    public static Money Of(decimal amount, string currency)
    {
        if (string.IsNullOrWhiteSpace(currency) || currency.Length != 3)
            throw new ValidationException("invalid_currency", "Currency must be a 3-letter ISO code.").P("currency", currency);
        return new Money(decimal.Round(amount, 2, MidpointRounding.AwayFromZero), currency.ToUpperInvariant());
    }

    public Money Add(Money other) { EnsureSame(other); return new(Amount + other.Amount, Currency); }
    public Money Subtract(Money other) { EnsureSame(other); return new(Amount - other.Amount, Currency); }
    public static Money operator +(Money a, Money b) => a.Add(b);
    public static Money operator -(Money a, Money b) => a.Subtract(b);

    public void EnsureSame(Money other)
    {
        if (!string.Equals(Currency, other.Currency, StringComparison.Ordinal))
            throw new ValidationException("currency_mismatch", $"Currencies differ: {Currency} and {other.Currency}.").P("currency", Currency).P("otherCurrency", other.Currency);
    }

    public override string ToString() => $"{Amount.ToString("0.00", CultureInfo.InvariantCulture)} {Currency}";
}

/// <summary>Money as sent over the API: decimal string + currency, e.g. {"amount":"1240.00","currency":"EUR"}.</summary>
public sealed record MoneyDto(string Amount, string Currency)
{
    public static MoneyDto From(Money m) => new(m.Amount.ToString("0.00", CultureInfo.InvariantCulture), m.Currency);
    public static MoneyDto From(decimal amount, string currency) => From(new Money(amount, currency));

    public Money ToMoney()
    {
        if (!decimal.TryParse(Amount, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture, out var value))
            throw new ValidationException("invalid_amount", $"Amount '{Amount}' is not a valid decimal string (e.g. \"1240.00\").").P("amount", Amount);
        if (decimal.Round(value, 2) != value)
            throw new ValidationException("invalid_amount", "Amount may have at most 2 decimal places.").P("amount", Amount);
        return Money.Of(value, Currency);
    }
}
