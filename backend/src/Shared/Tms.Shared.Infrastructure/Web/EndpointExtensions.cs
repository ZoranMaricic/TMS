using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Tms.Shared.Infrastructure.Web;

public static class EndpointExtensions
{
    /// <summary>Route group under /api with a tag, an authorization policy and the common problem responses.</summary>
    public static RouteGroupBuilder MapApiGroup(this IEndpointRouteBuilder endpoints, string prefix, string tag, string? policy = null)
    {
        var group = endpoints.MapGroup(prefix).WithTags(tag);
        if (policy is not null) group.RequireAuthorization(policy);
        group.ProducesProblem(StatusCodes.Status400BadRequest)
             .ProducesProblem(StatusCodes.Status401Unauthorized)
             .ProducesProblem(StatusCodes.Status403Forbidden)
             .ProducesProblem(StatusCodes.Status404NotFound)
             .ProducesProblem(StatusCodes.Status409Conflict)
             .ProducesProblem(StatusCodes.Status422UnprocessableEntity);
        return group;
    }
}
