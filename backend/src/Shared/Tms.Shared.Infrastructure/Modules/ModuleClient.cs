using System.Text.Json;
using Tms.Shared.Abstractions.Modules;
using Tms.Shared.Infrastructure.Messaging;

namespace Tms.Shared.Infrastructure.Modules;

public sealed class ModuleRegistry
{
    private readonly Dictionary<string, ModuleRequestRegistration> _requests;

    public ModuleRegistry(IEnumerable<ModuleRequestRegistration> registrations)
    {
        _requests = new(StringComparer.Ordinal);
        foreach (var r in registrations)
            if (!_requests.TryAdd(r.Path, r))
                throw new InvalidOperationException($"Module request path '{r.Path}' is registered twice.");
    }

    public ModuleRequestRegistration Get(string path) =>
        _requests.TryGetValue(path, out var r) ? r : throw new InvalidOperationException($"No module handles '{path}'.");
}

/// <summary>
/// In-process call into another module. The request and response are copied through JSON so that each module
/// keeps its own contract types. Runs in the caller's DI scope, i.e. on the same tenant connection and transaction.
/// </summary>
public sealed class ModuleClient(IServiceProvider services, ModuleRegistry registry) : IModuleClient
{
    public async Task<TResult> SendAsync<TResult>(string path, object request, CancellationToken cancellationToken = default)
    {
        var result = await InvokeAsync(path, request, cancellationToken);
        if (result is null) return default!;
        if (result is TResult direct) return direct;
        var json = JsonSerializer.Serialize(result, result.GetType(), ModuleJson.Options);
        return JsonSerializer.Deserialize<TResult>(json, ModuleJson.Options)!;
    }

    public Task SendAsync(string path, object request, CancellationToken cancellationToken = default) =>
        InvokeAsync(path, request, cancellationToken);

    private Task<object?> InvokeAsync(string path, object request, CancellationToken ct)
    {
        var reg = registry.Get(path);
        var json = JsonSerializer.Serialize(request, request.GetType(), ModuleJson.Options);
        var copy = JsonSerializer.Deserialize(json, reg.RequestType, ModuleJson.Options)!;
        return reg.Handler(services, copy, ct);
    }
}
