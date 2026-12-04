using System.Collections.Concurrent;
using System.Reflection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;

namespace Tms.Shared.Infrastructure.Web;

/// <summary>
/// The API documents enum values in camelCase (e.g. ?status=active), but minimal-API query binding of enums is case-sensitive.
/// This middleware rewrites enum query values of the matched endpoint to the exact enum member name before binding.
/// </summary>
public sealed class EnumQueryNormalizationMiddleware(RequestDelegate next)
{
    private static readonly ConcurrentDictionary<MethodInfo, IReadOnlyDictionary<string, Type>> Cache = new();

    public Task InvokeAsync(HttpContext context)
    {
        if (context.Request.QueryString.HasValue && context.GetEndpoint()?.Metadata.GetMetadata<MethodInfo>() is { } method)
        {
            var enums = Cache.GetOrAdd(method, m => m.GetParameters()
                .Select(p => (p.Name, Type: Nullable.GetUnderlyingType(p.ParameterType) ?? p.ParameterType))
                .Where(p => p.Name is not null && p.Type.IsEnum)
                .ToDictionary(p => p.Name!, p => p.Type, StringComparer.OrdinalIgnoreCase));
            if (enums.Count > 0)
            {
                var query = context.Request.Query.ToDictionary(q => q.Key, q => q.Value);
                var changed = false;
                foreach (var (key, value) in query.ToList())
                {
                    if (!enums.TryGetValue(key, out var type)) continue;
                    var names = value.Select(v => Enum.GetNames(type).FirstOrDefault(n => string.Equals(n, v, StringComparison.OrdinalIgnoreCase)) ?? v).ToArray();
                    if (!names.SequenceEqual(value.ToArray())) { query[key] = new StringValues(names); changed = true; }
                }
                if (changed) context.Request.QueryString = QueryString.Create(query.SelectMany(q => q.Value.Select(v => new KeyValuePair<string, string?>(q.Key, v))));
            }
        }
        return next(context);
    }
}
