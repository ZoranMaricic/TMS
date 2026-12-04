using Tms.Shared.Abstractions.Exceptions;

namespace Tms.Shared.Abstractions.Modules;

/// <summary>Validates a code against the Catalog module's code lists (only new values are checked; old records keep inactive codes).</summary>
public static class CatalogCheck
{
    private sealed record CodeCheckRequest(string List, string Code);
    private sealed record CodeCheckResponse(bool Exists, bool Active, string? Name);

    public static async Task EnsureOfferedAsync(IModuleClient modules, string list, string? code, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(code)) return;
        var r = await modules.SendAsync<CodeCheckResponse>("catalog/items/check", new CodeCheckRequest(list, code), ct);
        if (!r.Exists) throw new ValidationException("code_not_found", $"Code '{code}' is not in the {list} list.").P("list", list).P("code", code);
        if (!r.Active) throw new ValidationException("code_inactive", $"Code '{code}' in {list} is no longer offered.").P("list", list).P("code", code);
    }
}
