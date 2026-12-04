using System.Globalization;

namespace Tms.Shared.Abstractions.Kernel;

/// <summary>
/// A user-facing message as a stable code plus parameters. The API never returns ready-made sentences;
/// the frontend owns the wording (sr / en). Parameter values are invariant strings:
/// numbers "14" / "7200.5", money amounts "1240.00", dates "2026-12-01", timestamps ISO-8601 UTC "2026-12-02T07:00:00Z", enums camelCase.
/// </summary>
public sealed record MessageDto(string Code, IReadOnlyDictionary<string, string> Params)
{
    public static MessageDto Of(string code, params (string Key, object? Value)[] parameters) => new(code, P(parameters));

    public static IReadOnlyDictionary<string, string> P(params (string Key, object? Value)[] parameters) =>
        parameters.Where(p => p.Value is not null).ToDictionary(p => p.Key, p => Format(p.Value!));

    public static string Format(object value) => value switch
    {
        string s => s,
        DateTimeOffset d => d.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
        DateTime d => d.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
        DateOnly d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        decimal m => m.ToString("0.###", CultureInfo.InvariantCulture),
        bool b => b ? "true" : "false",
        Enum e => CamelCase(e.ToString()),
        IEnumerable<string> list => string.Join(",", list),
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? "",
    };

    public static string Money(decimal amount) => amount.ToString("0.00", CultureInfo.InvariantCulture);

    public static string CamelCase(string s) => s.Length == 0 ? s : char.ToLowerInvariant(s[0]) + s[1..];
}
