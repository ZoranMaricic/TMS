using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Tms.Shared.Abstractions.Modules;

/// <summary>Inflow-style module: a vertical slice loaded by the Bootstrapper.</summary>
public interface IModule
{
    /// <summary>Lowercase module name, also the default PostgreSQL schema.</summary>
    string Name { get; }
    void Register(IServiceCollection services, IConfiguration configuration);
    void MapEndpoints(IEndpointRouteBuilder endpoints);
}

/// <summary>Synchronous in-process call to another module through a path, with JSON contract copies on both sides.</summary>
public interface IModuleClient
{
    Task<TResult> SendAsync<TResult>(string path, object request, CancellationToken cancellationToken = default);
    Task SendAsync(string path, object request, CancellationToken cancellationToken = default);
}

/// <summary>Registration of a request handler that other modules may call via <see cref="IModuleClient"/>.</summary>
public sealed record ModuleRequestRegistration(
    string Path,
    Type RequestType,
    Func<IServiceProvider, object, CancellationToken, Task<object?>> Handler);

public static class ModuleRequestExtensions
{
    public static IServiceCollection AddModuleRequest<TRequest, TResponse>(
        this IServiceCollection services, string path,
        Func<IServiceProvider, TRequest, CancellationToken, Task<TResponse>> handler)
        where TRequest : class
    {
        services.AddSingleton(new ModuleRequestRegistration(path, typeof(TRequest),
            async (sp, req, ct) => await handler(sp, (TRequest)req, ct)));
        return services;
    }
}
