using System.Reflection;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Tms.Shared.Infrastructure;
using Tms.Shared.Infrastructure.Modules;
using Tms.Shared.Infrastructure.Tenancy;

var builder = WebApplication.CreateBuilder(args);

// Build-time OpenAPI generation (GetDocument.Insider) must not touch the database.
var generatingOpenApi = Assembly.GetEntryAssembly()?.GetName().Name == "GetDocument.Insider";

ModuleLoader.AddModuleConfiguration(builder.Configuration, builder.Environment.ContentRootPath);
var modules = ModuleLoader.Load(builder.Configuration);

builder.Services.AddTmsInfrastructure(builder.Configuration,
    runBackgroundWorkers: !generatingOpenApi && builder.Configuration.GetValue("Outbox:Enabled", true));
foreach (var module in modules) module.Register(builder.Services, builder.Configuration);

var keysPath = builder.Configuration["DataProtection:KeysPath"];
if (!string.IsNullOrEmpty(keysPath))
    builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(keysPath)).SetApplicationName("tms");

const string corsPolicy = "frontend";
builder.Services.AddCors(o => o.AddPolicy(corsPolicy, p => p
    .WithOrigins(builder.Configuration.GetSection("Cors:Origins").Get<string[]>() ?? ["http://localhost:5173", "http://localhost:5174"])
    .AllowAnyHeader()
    .AllowAnyMethod()
    .AllowCredentials()
    .WithExposedHeaders("X-Request-Id", "Idempotent-Replayed", "X-Total-Count", "Retry-After")));

// Behind a reverse proxy (Caddy in production): trust X-Forwarded-For/Proto so the login rate limit sees the
// client IP and cookies are marked Secure. Only enable it when the API is reachable through the proxy alone.
if (builder.Configuration.GetValue("ReverseProxy:Enabled", false))
{
    builder.Services.Configure<ForwardedHeadersOptions>(o =>
    {
        o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        o.KnownIPNetworks.Clear();
        o.KnownProxies.Clear();
    });
}

var app = builder.Build();

if (app.Configuration.GetValue("ReverseProxy:Enabled", false)) app.UseForwardedHeaders();

app.UseTmsInfrastructure(corsPolicy);

if (app.Configuration.GetValue("ApiDocs:Enabled", true))
{
    app.MapOpenApi("/openapi/{documentName}.json");
    app.UseSwaggerUI(o =>
    {
        o.SwaggerEndpoint("/openapi/v1.json", "TMS API v1");
        o.RoutePrefix = "swagger";
        o.DocumentTitle = "TMS API";
    });
    app.UseReDoc(o =>
    {
        o.SpecUrl = "/openapi/v1.json";
        o.RoutePrefix = "redoc";
        o.DocumentTitle = "TMS API";
    });
    app.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();
}
app.MapGet("/health", () => Results.Ok(new { status = "ok" })).ExcludeFromDescription();

foreach (var module in modules) module.MapEndpoints(app);
app.MapPlatformEndpoints(app.Configuration);

if (!generatingOpenApi)
{
    var provisioner = app.Services.GetRequiredService<TenantProvisioner>();
    await provisioner.InitializeAsync(app.Lifetime.ApplicationStopping);
}

app.Run();

public partial class Program;
