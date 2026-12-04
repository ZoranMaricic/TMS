using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Tms.Modules.Catalog.Core;
using Tms.Shared.Abstractions.Auth;
using Tms.Shared.Abstractions.Modules;
using Tms.Shared.Infrastructure.Data;
using Tms.Shared.Infrastructure.Tenancy;
using Tms.Shared.Infrastructure.Web;

namespace Tms.Modules.Catalog.Api;

public sealed class CatalogModule : IModule
{
    public string Name => "catalog";

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<CatalogDbContext>(CatalogDbContext.SchemaName);
        services.AddScoped<CatalogService>();
        services.AddScoped<ITenantInitializer, CatalogInitializer>();
        services.AddModuleRequest<CodeCheckRequest, CodeCheckResponse>("catalog/items/check", (sp, r, ct) => sp.GetRequiredService<CatalogService>().CheckAsync(r, ct));
    }

    public void MapEndpoints(IEndpointRouteBuilder e)
    {
        var g = e.MapApiGroup("/api/code-lists", "CodeLists", Policies.Office);
        g.MapGet("/", async (CatalogService s, CancellationToken ct) => TypedResults.Ok(await s.ListsAsync(ct)))
            .WithName("listCodeLists").WithSummary("Code lists (list code is translated by the UI; extraLabelCode names the optional extra column)");
        g.MapGet("/{list}/items", async (string list, bool? activeOnly, string? search, CatalogService s, CancellationToken ct) =>
                TypedResults.Ok(await s.ItemsAsync(list, activeOnly ?? false, search, ct)))
            .WithName("listCodeListItems").WithSummary("Items of a list with usage counts (activeOnly=true for pickers)");
        g.MapPost("/{list}/items", async (string list, CreateCodeListItemRequest r, CatalogService s, CancellationToken ct) =>
            {
                var item = await s.CreateAsync(list, r, ct);
                return TypedResults.Created($"/api/code-lists/{list}/items/{item.Id}", item);
            }).WithName("createCodeListItem").RequireAuthorization(Policies.UsersManage);
        g.MapPut("/{list}/items/{id:guid}", async (string list, Guid id, UpdateCodeListItemRequest r, CatalogService s, CancellationToken ct) =>
                TypedResults.Ok(await s.UpdateAsync(list, id, r, ct)))
            .WithName("updateCodeListItem").WithSummary("Rename, change the extra value or (de)activate an item").RequireAuthorization(Policies.UsersManage);
    }
}
